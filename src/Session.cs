using System;
using System.Globalization;
using System.Collections.Generic;

namespace Duet
{
    internal enum Phase { Pairing, Lobby, Loading, Countdown, Playing, Waiting, Lost, Won, Error, Closed }

    internal sealed class Score
    {
        private readonly List<(int tile, int offset, bool exact)> _events = new List<(int, int, bool)>();
        public int Count => _events.Count;
        public int Exact, Deaths;
        public int Offset => Count == 0 ? 0 : _events[Count - 1].offset;
        public int Tile => Count == 0 ? 0 : _events[Count - 1].tile;
        public void Add(int tile, int offset, bool exact)
        {
            if (tile <= Tile) return;
            _events.Add((tile, offset, exact));
            if (exact) Exact++;
        }
        // Later hits may have been predicted while the failure was in flight.
        public void Truncate(int firstMiss)
        {
            while (Tile >= firstMiss)
            {
                if (_events[Count - 1].exact) Exact--;
                _events.RemoveAt(Count - 1);
            }
        }
        public void Clear(bool newSong)
        {
            _events.Clear();
            Exact = 0;
            if (newSong) Deaths = 0;
        }
    }

    // The clock is local, monotonic milliseconds. Only the guest converts a remote timestamp.
    internal sealed class Session
    {
        public readonly bool Host;
        public bool Red { get; private set; }
        // Scores belong to people. The HUD and failure rules address them by the current color.
        private readonly Score _local = new Score(), _remote = new Score();
        public Score Fire => Red ? _local : _remote;
        public Score Ice => Red ? _remote : _local;
        public Phase State { get; private set; } = Phase.Pairing;
        public int Round { get; private set; }
        public string Song { get; private set; }
        public int Speed { get; private set; }
        public bool Practice { get; private set; }
        public int PracticeFirst { get; private set; } = 1;
        public int PracticeLength { get; private set; } = 20;
        public int PracticeEnd => PracticeFirst + PracticeLength - 1;
        public string Error { get; private set; }
        public int Rtt { get; private set; } = -1;
        public long StartAt { get; private set; }
        public int FailedAt { get; private set; }
        public bool FailedRed { get; private set; }
        public bool Paused { get; private set; }
        public bool Active => State == Phase.Playing || State == Phase.Waiting;
        public bool Busy => Active || State == Phase.Loading || State == Phase.Countdown;
        public bool Paired => State != Phase.Pairing && State != Phase.Closed;
        public bool LocalFinish => _finished;
        public bool Ready => _mine != null;
        private readonly Action<string> _send;
        private readonly Func<long> _clock;
        private readonly string _nonce = Guid.NewGuid().ToString("N");
        private string _peer, _key, _mine, _theirs;
        private long _heard, _nextPing, _ping = -1, _offset, _bestTime, _deadline;
        private bool _finished, _otherFinished, _synced;
        private int _best = int.MaxValue;
        private const string Hello = "DUET3";

        public Session(bool host, Action<string> send, Func<long> clock)
        {
            Host = host;
            Red = host;
            _send = send;
            _clock = clock;
            _heard = clock();
        }

        private void Send(string payload) => _send(_key + "|" + Round + "|" + payload);
        private void Greet() => _send(Hello + "|" + (Host ? "host" : "guest") + "|" + _nonce + "|" + _peer);

        public void Tick()
        {
            if (State == Phase.Closed) return;
            long now = _clock();
            if (Paired && now - _heard > (State == Phase.Loading ? 60000 : 8000)) { Close("친구와 연결이 끊겼어요."); return; }
            if (now >= _nextPing)
            {
                _nextPing = now + (Rtt < 0 || State == Phase.Pairing || State == Phase.Loading ? 300 : 1000);
                if (!Paired) Greet();
                else if (_ping < 0 || now - _ping > 2000) { _ping = now; Send("p|" + now); }
            }
            if (State == Phase.Loading)
            {
                if (now > _deadline) { Abort("곡 준비 시간이 초과됐어요."); return; }
                if (Host && _mine != null && _theirs != null && Rtt >= 0 && _synced)
                {
                    if (_mine != _theirs) { Abort("두 채보나 게임 설정이 달라요."); return; }
                    StartAt = now + Math.Max(1800, 4 * Rtt + 500);
                    State = Phase.Countdown;
                    Send("go|" + StartAt);
                }
            }
            if (State == Phase.Countdown && now >= StartAt)
            {
                if (now - StartAt > 300) { Abort("출발 시각을 놓쳤어요. 다시 시작해 주세요."); return; }
                State = Phase.Playing;
            }
            if (State == Phase.Waiting && !Paused && now > _deadline) Abort("친구의 완주를 확인하지 못했어요.");
        }

        public void ChooseColor(bool red)
        {
            if (!Host || State != Phase.Lobby || Red == red) return;
            Red = red;
            Send("color|" + (red ? "r" : "b"));
        }

        public void Offer(string song, int percent, bool practice, int first = 1, int length = 20)
        {
            if (!Host || !Paired || Busy || !ValidSong(song) || !ValidSpeed(percent)) return;
            if (!practice) { first = 1; length = 20; }
            if (!ValidRange(first, length)) return;
            Begin(Round + 1, song, percent, practice, first, length);
            Send("song|" + song + "|" + percent + "|" + (practice ? "1" : "0") + "|" + (Red ? "r" : "b") + "|" + first + "|" + length);
        }
        private static bool ValidSong(string song)
        {
            if (song == null || song.Length < 3 || song.Length > 24 || song[1] != ':') return false;
            if (song[0] == 'w') return ulong.TryParse(song.Substring(2), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;
            if (song[0] != 'b') return false;
            for (int i = 2; i < song.Length; i++)
            {
                char c = song[i];
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-')) return false;
            }
            return true;
        }
        private static bool ValidSpeed(int speed) => speed >= 25 && speed <= 300;

        private static bool ValidRange(int first, int length) =>
            first >= 1 && length >= 1 && first + (long)length - 1 <= 1000000;

        private void Begin(int round, string song, int speed, bool practice, int first, int length)
        {
            Fire.Clear(Song != song);
            Ice.Clear(Song != song);
            Round = round;
            Song = song;
            Speed = speed;
            Practice = practice;
            PracticeFirst = first;
            PracticeLength = length;
            _finished = _otherFinished = _synced = Paused = false;
            FailedAt = 0;
            _mine = _theirs = Error = null;
            _deadline = _clock() + 150000;
            State = Phase.Loading;
        }
        public void Loaded(string signature)
        {
            if (State != Phase.Loading || Ready) return;
            _mine = signature;
            Send("ready|" + signature);
            if (Rtt >= 0) Send("sync");
        }
        public void Hit(int tile, int offset, bool exact)
        {
            if (State != Phase.Playing || tile < 1 || tile <= _local.Tile || Math.Abs((long)offset) > 10000) return;
            _local.Add(tile, offset, exact);
            Send("hit|" + tile + "|" + offset + "|" + (exact ? "1" : "0"));
        }
        public void Miss(int tile)
        {
            if (State != Phase.Playing || tile < 1) return;
            Lose(tile, Red);
            Send("miss|" + tile);
        }
        private void Lose(int tile, bool red)
        {
            // Simultaneous losses converge on the earlier tile. Red breaks a tie.
            if (State == Phase.Lost)
            {
                if (FailedAt < tile || (FailedAt == tile && (FailedRed || !red))) return;
                (FailedRed ? Fire : Ice).Deaths--;
            }
            else if (!Active && State != Phase.Countdown) return;
            FailedRed = red;
            FailedAt = tile;
            Fire.Truncate(tile);
            Ice.Truncate(tile);
            (red ? Fire : Ice).Deaths++;
            State = Phase.Lost;
        }
        public void Finish()
        {
            if (State != Phase.Playing) return;
            _finished = true;
            State = _otherFinished ? Phase.Won : Phase.Waiting;
            _deadline = _clock() + 15000;
            Send("end");
        }
        public void Pause(bool paused)
        {
            if (State != Phase.Playing || paused == Paused) return;
            Paused = paused;
            Send(paused ? "pause" : "resume");
        }
        public void Abort(string reason)
        {
            if (!Busy) return;
            State = Phase.Error;
            Error = reason;
            Send("abort");
        }
        public void Return()
        {
            if (!Paired || State == Phase.Lobby) return;
            State = Phase.Lobby;
            Send("lobby");
        }
        public void Close(string reason = null)
        {
            if (Paired) Send("bye");
            State = Phase.Closed;
            Error = reason;
        }
        private static bool Number(string s, out long value) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= 100000000000000L;
        public void Receive(string message)
        {
            if (State == Phase.Closed || string.IsNullOrEmpty(message) || message.Length > 170) return;
            var a = message.Split('|');
            long now = _clock();
            if (State == Phase.Pairing && a.Length == 4 && (a[0] == "DUET1" || a[0] == "DUET2") && Guid.TryParseExact(a[2], "N", out _))
            {
                Close("친구와 듀엣 버전이 달라요. 둘 다 최신 버전으로 설치해 주세요.");
                return;
            }
            if (a.Length == 4 && a[0] == Hello)
            {
                if (a[1] != (Host ? "guest" : "host") || !Guid.TryParseExact(a[2], "N", out _) || a[2] == _nonce) return;
                if (Paired && _peer != a[2]) return;
                bool changed = _peer != a[2];
                _peer = a[2];
                if (!Paired && a[3] == _nonce)
                {
                    _key = Host ? _nonce + _peer : _peer + _nonce;
                    State = Phase.Lobby;
                    _heard = now;
                    Greet();
                }
                else if (changed || a[3] != _nonce) Greet();
                return;
            }
            if (!Paired || a.Length < 3 || a[0] != _key || !int.TryParse(a[1], out int round)) return;
            _heard = now;
            string op = a[2];
            if (op == "bye") { Error = "친구가 나갔어요."; State = Phase.Closed; return; }
            if (op == "p" && a.Length == 4 && Number(a[3], out var sent)) { Send("q|" + sent + "|" + now); return; }
            if (op == "q" && a.Length == 5 && Number(a[3], out var echo) && echo == _ping && Number(a[4], out var remote) && now - echo <= 2000)
            {
                _ping = -1;
                Rtt = (int)(now - echo);
                if (Rtt <= _best || now - _bestTime > 10000)
                {
                    _bestTime = now;
                    _best = Rtt;
                    _offset = remote - echo - Rtt / 2;
                }
                if (State == Phase.Loading && Ready) Send("sync");
                return;
            }
            if (op == "color" && !Host && State == Phase.Lobby && round == Round && a.Length == 4 &&
                (a[3] == "r" || a[3] == "b"))
            {
                Red = a[3] == "b";
                return;
            }
            // The offer includes the final selection even if the lobby preview has not arrived yet.
            if (op == "song" && !Host && !Busy && round == Round + 1 && a.Length == 9 && ValidSong(a[3])
                && int.TryParse(a[4], out int speed) && ValidSpeed(speed) && (a[5] == "0" || a[5] == "1")
                && (a[6] == "r" || a[6] == "b")
                && int.TryParse(a[7], NumberStyles.None, CultureInfo.InvariantCulture, out int first)
                && int.TryParse(a[8], NumberStyles.None, CultureInfo.InvariantCulture, out int length)
                && ValidRange(first, length) && (a[5] == "1" || (first == 1 && length == 20)))
            {
                Red = a[6] == "b";
                Begin(round, a[3], speed, a[5] == "1", first, length);
                return;
            }
            if (round != Round || round == 0) return;
            if (op == "lobby") { State = Phase.Lobby; return; }
            if (op == "abort" && Busy) { Error = "친구 쪽에서 플레이를 중단했어요."; State = Phase.Error; return; }
            if (State == Phase.Loading)
            {
                if (op == "sync") _synced = true;
                if (op == "ready" && a.Length == 4) _theirs = a[3];
                if (op == "go" && !Host && Ready && _mine == _theirs && Rtt >= 0 && a.Length == 4 && Number(a[3], out long hostTime))
                {
                    StartAt = hostTime - _offset;
                    if (StartAt < now - 50 || StartAt > now + 10000) Abort("출발 시간을 맞추지 못했어요.");
                    else State = Phase.Countdown;
                }
                return;
            }
            if (op == "miss" && a.Length == 4 && int.TryParse(a[3], out int lost) && lost > 0 && lost < 10000000) Lose(lost, !Red);
            if (!Active && State != Phase.Countdown && State != Phase.Lost) return;
            // A received judgement changes statistics only. Never replay a key press or a sound.
            if (op == "hit" && a.Length == 6 && int.TryParse(a[3], out int tile) && tile > 0 && tile < 10000000 && (FailedAt == 0 || tile < FailedAt) &&
                int.TryParse(a[4], out int ms) && Math.Abs((long)ms) <= 10000 && (a[5] == "1" || a[5] == "0"))
                _remote.Add(tile, ms, a[5] == "1");
            if (State == Phase.Lost) return;
            if (op == "end")
            {
                _otherFinished = true;
                if (_finished) State = Phase.Won;
            }
            if (op == "pause" || op == "resume")
            {
                if (op == "resume" && Paused && State == Phase.Waiting) _deadline = now + 15000;
                Paused = op == "pause";
            }
        }
    }
}