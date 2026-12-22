using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace Duet
{
    internal enum Phase { Pairing, Lobby, Loading, Countdown, Playing, Waiting, Lost, Won, Error, Closed }

    internal sealed class Score
    {
        private readonly List<(int tile, int offset, bool exact)> _events = new List<(int, int, bool)>();
        private readonly Dictionary<int, int> _overlapTiles = new Dictionary<int, int>();
        private readonly HashSet<int> _missTiles = new HashSet<int>();
        public int Count => _events.Count;
        public int Overlaps => _overlapTiles.Count;
        public long ExtraPresses { get; private set; }
        public int Misses => _missTiles.Count;
        public int Exact, Deaths, Wins;
        // Compare timing in whole milliseconds: both peers hold the same integers and reach the
        // same verdict. A dropped beat weighs as much as the widest error that counts.
        private const int WorstError = 200;
        public int AverageError => Count + Misses == 0 ? 0 : (int)Math.Round((_events.Sum(e => (long)Math.Min(WorstError, Math.Abs(e.offset))) +
            (long)WorstError * Misses) / (double)(Count + Misses), MidpointRounding.AwayFromZero);
        // Positive is late. Shows whether a player leans early or late over the whole run.
        public int AverageOffset => Count == 0 ? 0 : (int)Math.Round(_events.Sum(e => (long)e.offset) / (double)Count, MidpointRounding.AwayFromZero);
        public int Offset => Count == 0 ? 0 : _events[Count - 1].offset;
        public int Tile => Count == 0 ? 0 : _events[Count - 1].tile;
        public void Add(int tile, int offset, bool exact)
        {
            if (tile <= Tile) return;
            _events.Add((tile, offset, exact));
            if (exact) Exact++;
        }
        // The total for each tile makes repeated or stale reports idempotent.
        public bool Overlap(int tile, int total)
        {
            if (tile <= 0 || total < 1 || total > 256) return false;
            _overlapTiles.TryGetValue(tile, out int previous);
            if (total <= previous) return false;
            _overlapTiles[tile] = total;
            ExtraPresses += total - previous;
            return true;
        }
        public bool Miss(int tile) => tile > 0 && _missTiles.Add(tile);
        public void TruncateAfter(int pivot, bool keepLastOverlap = false)
        {
            while (Count > 0 && Tile > pivot)
            {
                if (_events[Count - 1].exact) Exact--;
                _events.RemoveAt(Count - 1);
            }
            foreach (int tile in _overlapTiles.Keys.Where(t => t > pivot + (keepLastOverlap ? 1 : 0)).ToArray())
            {
                ExtraPresses -= _overlapTiles[tile];
                _overlapTiles.Remove(tile);
            }
            _missTiles.RemoveWhere(t => t > pivot);
        }
        public void Clear(bool newSong)
        {
            _events.Clear();
            Exact = 0;
            _overlapTiles.Clear();
            ExtraPresses = 0;
            _missTiles.Clear();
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
        /// <summary>Mark of the chosen chart when it is not the Workshop item's main file.</summary>
        public string File { get; private set; }
        public int Speed { get; private set; }
        public bool Practice { get; private set; }
        public int PracticeFirst { get; private set; } = 1;
        public int PracticeLength { get; private set; } = 20;
        public int PracticeEnd => PracticeFirst + PracticeLength - 1;
        public bool NoFail { get; private set; }
        public int Resume { get; private set; }
        public int Checkpoint { get; private set; }
        public bool CleanDuet => State == Phase.Won && Resume == 0 && Fire.Count > 0 && Ice.Count > 0 &&
            Fire.Overlaps == 0 && Ice.Overlaps == 0 && Fire.Misses == 0 && Ice.Misses == 0;
        /// <summary>1 when the local player kept better time, -1 for the partner, 0 for an exact tie.</summary>
        public int Verdict => State != Phase.Won || _local.Count == 0 || _remote.Count == 0 ? 0 :
            Math.Sign(_remote.AverageError - _local.AverageError);
        public int LocalWins => _local.Wins;
        public int RemoteWins => _remote.Wins;
        public string Error { get; private set; }
        public int Rtt => _peerClock.Rtt;
        public long StartAt { get; private set; }
        public int FailedAt { get; private set; }
        public bool Overloaded { get; private set; }
        public bool FailedRed { get; private set; }
        public bool Paused { get; private set; }
        public bool TimedPause => _myChart != null && _peerChart != null;
        public bool Active => State == Phase.Playing || State == Phase.Waiting;
        public bool Busy => Active || State == Phase.Loading || State == Phase.Countdown;
        public bool Paired => State != Phase.Pairing && State != Phase.Closed;
        public bool LocalFinish => _finished;
        public bool Ready => _mine != null;
        public bool PeerCountsPresses { get; private set; }
        public bool PeerMarks { get; private set; }
        public Action<int, int, int> PartnerMark;
        public bool Retry { get; private set; }
        public int IdleSeconds { get; private set; }
        public string Preview { get; private set; }
        public bool PeerIsPicking { get; private set; }
        private long _waitingSince;
        public bool LongWait => State == Phase.Waiting && _clock() - _waitingSince >= 1200;
        public int CountdownSeconds => Math.Max(0, (int)((StartAt - _clock() + 999) / 1000));
        private readonly Action<string> _send;
        private readonly Func<long> _clock;
        private readonly string _nonce = Guid.NewGuid().ToString("N");
        private string _peer, _key, _mine, _theirs, _myChart, _peerChart;
        private bool ChartsMatch => _mine == _theirs && (!TimedPause || _myChart == _peerChart);
        private int _pauseId;
        private long _pausedAt, _pausedMs, _resumeTotal;
        private readonly PeerClock _peerClock = new PeerClock();
        private long _heard, _nextPing, _ping = -1, _deadline;
        // A loss is final once the partner has answered a ping sent after it.
        private long _settlePing = -1;
        private bool _settled = true;
        private Action _retry;
        private string _offeredFile;
        private bool _finished, _otherFinished, _synced;
        private int _localCheckpoint, _remoteCheckpoint;
        private readonly HashSet<int> _localCheckpoints = new HashSet<int>();
        private readonly HashSet<int> _remoteCheckpoints = new HashSet<int>();
        private const string Hello = "DUET4";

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
            if (State == Phase.Pairing && now - _heard >= 15000)
            {
                Close("친구의 응답이 없어요. 방에 다시 들어가 주세요.");
                return;
            }
            if (Paired && now - _heard > (State == Phase.Loading ? 60000 : 8000)) { Close("친구와 연결이 끊겼어요."); return; }
            if (now >= _nextPing)
            {
                _nextPing = now + (Rtt < 0 || State == Phase.Pairing || State == Phase.Loading ? 300 : 1000);
                if (!Paired) Greet();
                else if (_ping < 0 || now - _ping > 2000) { _ping = now; Send("p|" + now); }
            }
            if (State != Phase.Lost) _retry = null;
            else if (!_settled && _settlePing < 0 && now > _ping)
            {
                _settlePing = _ping = now;
                Send("p|" + now);
            }
            else if (_settled && _retry != null)
            {
                var retry = _retry;
                _retry = null;
                retry();
            }
            if (State == Phase.Loading)
            {
                if (now > _deadline) { Abort("곡 준비 시간이 초과됐어요."); return; }
                if (Host && _mine != null && _theirs != null && Rtt >= 0 && _synced)
                {
                    if (!ChartsMatch) { Abort("두 채보나 게임 설정이 달라요."); return; }
                    StartAt = now + Math.Max(Retry && PeerMarks ? 650 : 1800, 4 * _peerClock.Slowest + 500);
                    State = Phase.Countdown;
                    Send("go|" + StartAt);
                }
            }
            if (State == Phase.Countdown && now >= StartAt)
            {
                if (now - StartAt > 300) { Abort("출발 시각을 놓쳤어요. 다시 시작해 주세요."); return; }
                State = Phase.Playing;
            }
            if (Active && Paused && _resumeTotal != 0 && _pausedMs + now - _pausedAt >= _resumeTotal)
                EndPause(now);
            if (State == Phase.Waiting && !Paused && now > _deadline) Abort("친구의 완주를 확인하지 못했어요.");
        }

        public void ShowSelection(string key, int idle, bool picking)
        {
            if (!Host || State != Phase.Lobby || (key != null && !ValidSong(key))) return;
            Send("view|" + (key ?? "") + "|" + Math.Min(86400, Math.Max(0, idle)) + "|" + (picking ? "1" : "0"));
        }

        public void ChooseColor(bool red)
        {
            if (!Host || State != Phase.Lobby || Red == red) return;
            Red = red;
            Send("color|" + (red ? "r" : "b"));
        }

        public void Offer(string song, int percent, bool practice, int first = 1, int length = 20, bool noFail = false, int resume = 0, string file = null)
        {
            if (!Host || !Paired || Busy || !ValidSong(song) || !ValidSpeed(percent) || (file != null && !LevelFile.ValidMark(file))) return;
            if (!practice) { first = 1; length = 20; }
            if (!ValidRange(first, length)) return;
            if (!ValidResume(song, file, percent, practice, noFail, resume)) return;
            if (State == Phase.Lost && !_settled)
            {
                // The partner may have failed earlier. Agree on that before the next attempt.
                _retry = () => Offer(song, percent, practice, first, length, noFail,
                    ValidResume(song, file, percent, practice, noFail, resume) ? resume : Checkpoint, file);
                return;
            }
            // Precedes the offer on the ordered channel. Older peers ignore it and open the main chart.
            if (file != null) Send("file|" + file);
            Begin(Round + 1, song, file, percent, practice, first, length, noFail, resume);
            Send("song|" + song + "|" + percent + "|" + (practice ? "1" : "0") + "|" + (Red ? "r" : "b") + "|" + first + "|" + length + "|" + (noFail ? "1" : "0") + "|" + resume);
        }
        private bool ValidResume(string song, string file, int speed, bool practice, bool noFail, int resume) => resume >= 0 &&
            (resume == 0 || (State == Phase.Lost && !practice && !Practice && Song == song && File == file && Speed == speed && NoFail == noFail &&
                resume < FailedAt && _localCheckpoints.Contains(resume) && _remoteCheckpoints.Contains(resume)));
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

        private void Begin(int round, string song, string file, int speed, bool practice, int first, int length, bool noFail, int resume)
        {
            bool sameSong = song == Song && file == File;
            Retry = (State == Phase.Lost || State == Phase.Won) && sameSong;
            _retry = null;
            _settled = true;
            _settlePing = -1;
            _offeredFile = null;
            Preview = null;
            IdleSeconds = 0;
            PeerIsPicking = false;
            bool retry = resume > 0 && sameSong && !Practice && !practice;
            if (retry)
            {
                Fire.TruncateAfter(resume);
                Ice.TruncateAfter(resume);
            }
            else
            {
                Fire.Clear(!sameSong);
                Ice.Clear(!sameSong);
            }
            ResetCheckpoints(resume);
            Round = round;
            Song = song;
            File = file;
            Speed = speed;
            Practice = practice;
            PracticeFirst = first;
            PracticeLength = length;
            NoFail = noFail;
            Resume = resume;
            _finished = _otherFinished = _synced = Paused = false;
            _pauseId = 0;
            _pausedAt = _pausedMs = _resumeTotal = 0;
            FailedAt = 0;
            Overloaded = false;
            _mine = _theirs = _myChart = _peerChart = Error = null;
            _deadline = _clock() + 150000;
            State = Phase.Loading;
        }
        public void Loaded(string signature, string chart = null)
        {
            if (State != Phase.Loading || Ready) return;
            _mine = signature;
            _myChart = chart;
            // 0.4.0 peers ignore this capability and only know distinct overlapped beats.
            Send("press-counts");
            Send("visuals");
            // Reliable ordered delivery makes the extended check available before ready.
            // Older peers ignore this packet and keep the original signature and pause rules.
            if (chart != null) Send("timing|" + chart);
            Send("ready|" + signature);
            if (Rtt >= 0) Send("sync");
        }
        public void Hit(int tile, int offset, bool exact) => Judge(tile, offset, exact, 0);
        public void Judge(int tile, int offset, bool exact, int margin)
        {
            if (State != Phase.Playing || tile < 1 || tile <= _local.Tile || Math.Abs((long)offset) > 10000) return;
            _local.Add(tile, offset, exact);
            Send("hit|" + tile + "|" + offset + "|" + (exact ? "1" : "0") +
                (PeerMarks && margin >= 1 && margin <= 7 ? "|" + margin : ""));
        }
        public void Overpress(int tile, int margin)
        {
            if (PeerMarks && State == Phase.Playing && tile > 0 && tile < 10000000 &&
                (margin == 9 || margin == 11 || margin == 13)) Send("x|" + tile + "|" + margin);
        }
        public void Miss(int tile)
        {
            if (State != Phase.Playing || tile < 1) return;
            if (NoFail)
            {
                if (_local.Miss(tile)) Send("miss|" + tile);
                return;
            }
            Lose(tile, Red);
            Send("miss|" + tile);
        }
        public void Overload(int tile)
        {
            if (State != Phase.Playing || tile < 1 || tile >= 10000000) return;
            if (NoFail || !PeerMarks) { Miss(tile); return; }
            Lose(tile, Red, true);
            Send("overload|" + tile);
        }

        public void Overlap(int tile, int total = 1)
        {
            if (State != Phase.Playing || tile < 1 || tile >= 10000000 || !_local.Overlap(tile, total)) return;
            Send("overlap|" + tile + (PeerCountsPresses ? "|" + total : ""));
        }
        public void CheckpointReached(int tile)
        {
            if (State != Phase.Playing || Practice || tile < 1 || tile > 10000000 || tile <= _localCheckpoint) return;
            _localCheckpoint = tile;
            _localCheckpoints.Add(tile);
            RecomputeCheckpoint();
            Send("cp|" + tile);
        }
        private void ResetCheckpoints(int resume = 0)
        {
            _localCheckpoints.Clear();
            _remoteCheckpoints.Clear();
            _localCheckpoint = _remoteCheckpoint = Checkpoint = resume;
            if (resume == 0) return;
            _localCheckpoints.Add(resume);
            _remoteCheckpoints.Add(resume);
        }
        private void RecomputeCheckpoint()
        {
            Checkpoint = 0;
            foreach (int tile in _localCheckpoints)
                if (tile <= _remoteCheckpoint && _remoteCheckpoints.Contains(tile) && (FailedAt == 0 || tile < FailedAt)) Checkpoint = Math.Max(Checkpoint, tile);
        }
        private void Lose(int tile, bool red, bool overload = false)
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
            Overloaded = overload;
            Fire.TruncateAfter(tile - 1, overload && red);
            Ice.TruncateAfter(tile - 1, overload && !red);
            _localCheckpoints.RemoveWhere(t => t >= tile); _remoteCheckpoints.RemoveWhere(t => t >= tile);
            _localCheckpoint = _localCheckpoints.Count == 0 ? 0 : _localCheckpoints.Max();
            _remoteCheckpoint = _remoteCheckpoints.Count == 0 ? 0 : _remoteCheckpoints.Max();
            RecomputeCheckpoint();
            (red ? Fire : Ice).Deaths++;
            if (Host && State != Phase.Lost) { _settled = false; _settlePing = -1; }
            State = Phase.Lost;
        }
        public void Finish()
        {
            if (State != Phase.Playing) return;
            _finished = true;
            _waitingSince = _clock();
            if (_otherFinished) Win();
            else State = Phase.Waiting;
            _deadline = _clock() + 15000;
            Send("end");
        }
        private void Win()
        {
            State = Phase.Won;
            if (Practice) return;
            if (Verdict > 0) _local.Wins++;
            else if (Verdict < 0) _remote.Wins++;
        }
        public void Pause(bool paused)
        {
            if (State != Phase.Playing || paused == Paused) return;
            long now = _clock();
            if (!TimedPause)
            {
                Paused = paused;
                Send(paused ? "pause" : "resume");
            }
            else if (paused)
            {
                BeginPause(now);
                Send("pause|" + _pauseId);
            }
            else if (_resumeTotal == 0)
            {
                // Stop immediately. Equal cumulative downtime brings the two playheads
                // back together even when the other player resumes, without seeking audio.
                _resumeTotal = _pausedMs + now - _pausedAt + Math.Min(2000, _peerClock.Slowest) + 150;
                Send("resume|" + _pauseId + "|" + _resumeTotal);
            }
        }
        private void BeginPause(long now)
        {
            _pauseId++;
            if (!Paused) _pausedAt = now;
            Paused = true;
            _resumeTotal = 0;
        }
        private void EndPause(long now)
        {
            _pausedMs += now - _pausedAt;
            _resumeTotal = 0;
            Paused = false;
            if (State == Phase.Waiting) _deadline = now + 15000;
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
            ResetCheckpoints();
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
            if (State == Phase.Pairing && a.Length == 4 && (a[0] == "DUET1" || a[0] == "DUET2" || a[0] == "DUET3") && Guid.TryParseExact(a[2], "N", out _))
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
            if (op == "q" && a.Length == 5 && _settlePing >= 0 && Number(a[3], out var settled) && settled >= _settlePing) _settled = true;
            if (op == "q" && a.Length == 5 && Number(a[3], out var echo) && echo == _ping && Number(a[4], out var remote) && now - echo <= 2000)
            {
                _ping = -1;
                _peerClock.Add(echo, remote, now);
                if (State == Phase.Loading && Ready) Send("sync");
                return;
            }
            if (op == "color" && !Host && State == Phase.Lobby && round == Round && a.Length == 4 &&
                (a[3] == "r" || a[3] == "b"))
            {
                Red = a[3] == "b";
                return;
            }
            if (op == "view" && !Host && State == Phase.Lobby && round == Round && a.Length == 6 &&
                (a[3].Length == 0 || ValidSong(a[3])) && int.TryParse(a[4], out int idle) && idle >= 0 && idle <= 86400)
            {
                Preview = a[3].Length == 0 ? null : a[3];
                IdleSeconds = idle;
                PeerIsPicking = a[5] == "1";
                return;
            }
            if (op == "file" && !Host && !Busy && round == Round && a.Length == 4 && LevelFile.ValidMark(a[3]))
            {
                _offeredFile = a[3];
                return;
            }
            // The offer includes the final selection even if the lobby preview has not arrived yet.
            if (op == "song" && !Host && !Busy && round == Round + 1 && a.Length == 11 && ValidSong(a[3])
                && int.TryParse(a[4], out int speed) && ValidSpeed(speed) && (a[5] == "0" || a[5] == "1")
                && (a[6] == "r" || a[6] == "b")
                && int.TryParse(a[7], NumberStyles.None, CultureInfo.InvariantCulture, out int first)
                && int.TryParse(a[8], NumberStyles.None, CultureInfo.InvariantCulture, out int length)
                && ValidRange(first, length) && (a[5] == "1" || (first == 1 && length == 20))
                && (a[9] == "0" || a[9] == "1") && int.TryParse(a[10], NumberStyles.None, CultureInfo.InvariantCulture, out int resume)
                && resume >= 0)
            {
                string file = _offeredFile;
                if (!ValidResume(a[3], file, speed, a[5] == "1", a[9] == "1", resume) || (resume != 0 && Red != (a[6] == "b")))
                {
                    // We already left for the lobby while the retry was in flight. Without an answer
                    // the host would wait on a round we never joined, and later offers would not match.
                    if (State == Phase.Lobby)
                    {
                        Round = round;
                        _offeredFile = null;
                        Send("lobby");
                    }
                    return;
                }
                Red = a[6] == "b";
                Begin(round, a[3], file, speed, a[5] == "1", first, length, a[9] == "1", resume);
                return;
            }
            // The host decides the round. Its return to the lobby also repairs a round we missed.
            if (op == "lobby" && !Host && !Busy && round > Round) Round = round;
            if (round != Round || round == 0) return;
            if (op == "lobby") { State = Phase.Lobby; ResetCheckpoints(); return; }
            if (op == "abort" && Busy) { Error = "친구 쪽에서 플레이를 중단했어요."; State = Phase.Error; return; }
            if (State == Phase.Loading)
            {
                if (op == "visuals" && a.Length == 3) PeerMarks = true;
                if (op == "press-counts" && a.Length == 3) PeerCountsPresses = true;
                if (op == "sync") _synced = true;
                if (op == "timing" && a.Length == 4 && a[3].Length > 0 && _theirs == null) _peerChart = a[3];
                if (op == "ready" && a.Length == 4) _theirs = a[3];
                if (op == "go" && !Host && Ready && ChartsMatch && Rtt >= 0 && a.Length == 4 && Number(a[3], out long hostTime))
                {
                    StartAt = hostTime - _peerClock.Offset;
                    if (StartAt < now - 50 || StartAt > now + 10000) Abort("출발 시간을 맞추지 못했어요.");
                    else State = Phase.Countdown;
                }
                return;
            }
            if (!Active && State != Phase.Countdown && State != Phase.Lost) return;
            // A failure or local finish can overtake an earlier remote event.
            if (op == "cp" && !Practice && a.Length == 4 && int.TryParse(a[3], out int cp) &&
                cp > _remoteCheckpoint && cp < 10000000 && (FailedAt == 0 || cp < FailedAt))
            {
                _remoteCheckpoint = cp;
                _remoteCheckpoints.Add(cp);
                RecomputeCheckpoint();
                return;
            }
            if ((op == "miss" || (op == "overload" && PeerMarks)) && a.Length == 4 && int.TryParse(a[3], out int lost) && lost > 0 && lost < 10000000)
            {
                if (NoFail) _remote.Miss(lost);
                else Lose(lost, !Red, op == "overload");
                return;
            }
            // A received judgement changes statistics only. Never replay a key press or a sound.
            if (op == "hit" && (a.Length == 6 || (PeerMarks && a.Length == 7)) && int.TryParse(a[3], out int tile) && tile > 0 && tile < 10000000 && (FailedAt == 0 || tile < FailedAt) &&
                int.TryParse(a[4], out int ms) && Math.Abs((long)ms) <= 10000 && (a[5] == "1" || a[5] == "0"))
            {
                if (tile <= _remote.Tile) return;
                _remote.Add(tile, ms, a[5] == "1");
                if (Active && a.Length == 7 && int.TryParse(a[6], out var grade) && grade >= 1 && grade <= 7)
                    PartnerMark?.Invoke(tile, grade, ms);
            }
            if (op == "x" && Active && PeerMarks && a.Length == 5 &&
                int.TryParse(a[3], out int markTile) && markTile > 0 && markTile < 10000000 &&
                int.TryParse(a[4], out int mark) && (mark == 9 || mark == 11 || mark == 13))
                PartnerMark?.Invoke(markTile, mark, 0);
            if (op == "overlap" && (a.Length == 4 || a.Length == 5) &&
                int.TryParse(a[3], out int overlapTile) && overlapTile > 0 && overlapTile < 10000000 &&
                (FailedAt == 0 || overlapTile < FailedAt))
            {
                if (a.Length == 4) _remote.Overlap(overlapTile, 1);
                else if (int.TryParse(a[4], out int total)) _remote.Overlap(overlapTile, total);
            }
            if (State == Phase.Lost) return;
            if (op == "end")
            {
                _otherFinished = true;
                if (_finished) Win();
            }
            if (op != "pause" && op != "resume") return;
            if (TimedPause)
            {
                if (op == "pause" && a.Length == 4 && Number(a[3], out long id) && id == _pauseId + 1)
                    BeginPause(now);
                if (op == "resume" && Paused && a.Length == 5 && Number(a[3], out long resumed) && resumed == _pauseId &&
                    Number(a[4], out long total) && total > 0 && total <= _pausedMs + now - _pausedAt + 8000)
                    _resumeTotal = _resumeTotal == 0 ? total : Math.Min(_resumeTotal, total);
            }
            else if (a.Length == 3)
            {
                if (op == "resume" && Paused && State == Phase.Waiting) _deadline = now + 15000;
                Paused = op == "pause";
            }
        }
    }
}
