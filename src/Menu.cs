using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Duet
{
    public sealed partial class Plugin
    {
        private bool _open, _host = true, _practice, _noFail;
        private string _friend;
        private int _speed = 100, _page, _first = 1, _length = 20;
        private string _rangeSong;
        private Font _font, _script;
        private GUIStyle _type, _thumb;
        private long _refresh;
        private KeyValuePair<ulong, string>[] _friends = Array.Empty<KeyValuePair<ulong, string>>();

        private static readonly Color Red = new Color(1f, .30f, .27f);
        private static readonly Color Blue = new Color(.27f, .70f, 1f);
        private static readonly Color Paper = new Color(1f, .96f, .87f);
        private static readonly Color Gold = new Color(1f, .75f, .34f);
        private static readonly Color Dim = new Color(.72f, .72f, .73f);
        private static readonly Color Ink = new Color(.018f, .025f, .05f);
        private static Texture2D _glow, _orb;

        private static void Fill(Rect r, Color tint)
        {
            Color old = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static void EnsureGlow()
        {
            if (_glow != null) return;
            const int side = 96;
            _glow = new Texture2D(side, side, TextureFormat.RGBA32, false, true)
            {
                name = "Duet procedural glow",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[side * side];
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float dx = (x + .5f - side * .5f) / (side * .5f);
                float dy = (y + .5f - side * .5f) / (side * .5f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.8f);
                pixels[y * side + x] = new Color(1, 1, 1, a);
            }
            _glow.SetPixels(pixels);
            _glow.Apply(false, true);
            _orb = new Texture2D(side, side, TextureFormat.RGBA32, false, true)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float dx = (2*x + 1f) / side - 1f, dy = (2*y + 1f) / side - 1f;
                float d = Mathf.Sqrt(dx*dx + dy*dy);
                float shade = .97f + .15f*dy - .12f*d;
                pixels[y*side+x] = new Color(shade, shade, shade, Mathf.Clamp01((1f-d)*32));
            }
            _orb.SetPixels(pixels);
            _orb.Apply(false, true);
        }

        private void Label(Rect r, string value, Color color, int size = 20, TextAnchor align = TextAnchor.MiddleLeft, bool shadow = true)
        {
            bool script = size >= 28 && _script != null;
            _type.font = script ? _script : _font;
            _type.fontSize = script ? Mathf.RoundToInt(size * (size >= 80 ? 1.5f : 1.74f)) : size;
            _type.fontStyle = script ? FontStyle.Normal : FontStyle.Bold;
            _type.alignment = align;
            _type.normal.textColor = color;
            if (shadow)
            {
                _type.normal.textColor = new Color(0, 0, 0, .88f);
                GUI.Label(new Rect(r.x + 1.5f, r.y + 2f, r.width, r.height), value, _type);
            }
            _type.normal.textColor = color;
            GUI.Label(r, value, _type);
        }

        private void Small(Rect r, string value, Color color, int size = 16, TextAnchor align = TextAnchor.MiddleLeft)
        {
            _type.font = _font;
            _type.fontSize = size;
            _type.fontStyle = FontStyle.Normal;
            _type.alignment = align;
            _type.normal.textColor = new Color(0, 0, 0, .78f);
            GUI.Label(new Rect(r.x + 1f, r.y + 1.5f, r.width, r.height), value, _type);
            _type.normal.textColor = color;
            GUI.Label(r, value, _type);
        }

        private static void Disk(float x, float y, float radius, Color color)
        {
            EnsureGlow();
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(x - radius, y - radius, radius * 2, radius * 2), _orb);
            GUI.color = old;
        }

        private bool Choice(Rect r, string title, bool selected = false, Color? accent = null, int size = 22)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            var mark = accent ?? Gold;
            bool tiny = r.width < 70;
            if (!tiny && (selected || hover))
            {
                Disk(r.x - 13, r.center.y, 5, mark);
                if (hover) Glow(r.x - 13, r.center.y, 50, mark, .6f);
            }
            Label(r, title, hover || selected ? mark : Paper, size, tiny ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private void Glow(float x, float y, float size, Color color, float alpha = 1f)
        {
            EnsureGlow();
            Color old = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, alpha);
            GUI.DrawTexture(new Rect(x - size * .5f, y - size * .5f, size, size), _glow);
            GUI.color = old;
        }

        private void Segment(float x1, float y1, float x2, float y2, Color color, float thickness = 1.5f)
        {
            float dx = x2 - x1, dy = y2 - y1;
            float length = Mathf.Sqrt(dx * dx + dy * dy);
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = old * Matrix4x4.TRS(new Vector3(x1, y1, 0), Quaternion.Euler(0, 0,
                Mathf.Atan2(dy, dx) * Mathf.Rad2Deg), Vector3.one);
            Fill(new Rect(0, -thickness * .5f, length, thickness), color);
            GUI.matrix = old;
        }

        private void DrawOrbit(float x, float y)
        {
            const float radius = 169;
            Glow(x, y, 870, new Color(.22f, .33f, .65f), .30f);
            float t = Time.realtimeSinceStartup * .46f;
            for (int i = 0; i < 68; i++)
            {
                float a = i * Mathf.PI / 34;
                Disk(x + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius, 2.3f, new Color(1, .96f, .86f, .37f));
            }
            for (int side = 0; side < 2; side++)
            {
                float angle = t + side * Mathf.PI;
                var color = side == 0 ? Red : Blue;
                for (int j = 42; j >= 1; j--)
                {
                    float a = angle - j * .018f;
                    var tail = color;
                    tail.a = (43 - j) * .0048f;
                    Disk(x + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius, 1 + (43-j)*.4f, tail);
                }
                float u = x + Mathf.Cos(angle) * radius, v = y + Mathf.Sin(angle) * radius;
                Glow(u, v, 200, color, .63f);
                Disk(u, v, 27, color);
                Glow(u - 8, v - 10, 38, Color.white, .74f);
                Disk(u - 9, v - 11, 4, new Color(1, 1, 1, .85f));
            }
            var room = _room;
            if (room != null && room.CleanDuet)
            {
                Label(new Rect(x-147, y-100, 294, 96), "완벽한", Paper, 63, TextAnchor.MiddleCenter);
                Label(new Rect(x-147, y-25, 294, 116), "호흡!", Gold, 81, TextAnchor.MiddleCenter);
            }
            else
            {
                var title = new Rect(x - 150, y - 69, 300, 121);
                Label(new Rect(title.x, title.y + 5, 300, 121), "듀엣", new Color(.49f, .23f, .085f), 90, TextAnchor.MiddleCenter);
                Label(title, "듀엣", Gold, 90, TextAnchor.MiddleCenter, false);
            }
            if (room != null && (room.State == Phase.Won || room.State == Phase.Lost))
            {
                Label(new Rect(x-310, y+202, 620, 54), "비겁하게 상대 차례에도 누른 횟수", Paper, 30, TextAnchor.MiddleCenter);
                DrawExtraPresses(x-134, y+266, room.Fire, room.Red, Red);
                DrawExtraPresses(x+134, y+266, room.Ice, !room.Red, Blue);
            }
            else if (room != null && room.Paired)
            {
                Label(new Rect(x-210, y+216, 420, 41), room.Red ? "내 공은 빨강" : "내 공은 파랑", room.Red ? Red : Blue, 25, TextAnchor.MiddleCenter);
                Small(new Rect(x-260, y+258, 520, 38), "내 공이 타일에 닿을 때만 누르세요", Paper, 19, TextAnchor.MiddleCenter);
            }
        }

        private void DrawExtraPresses(float x, float y, Score score, bool mine, Color color)
        {
            string count = mine || _room.PeerCountsPresses
                ? score.ExtraPresses + "회" + (score.Overlaps > 0 ? " · " + score.Overlaps + "박자" : "")
                : score.Overlaps + "박자";
            Label(new Rect(x-133, y, 266, 39), (mine ? "나   " : "친구   ") + count, color, 21, TextAnchor.MiddleCenter);
            if (!mine && !_room.PeerCountsPresses)
                Small(new Rect(x-133, y+42, 266, 30), "이전 버전은 박자만 표시", Dim, 16, TextAnchor.MiddleCenter);
        }

        private void OnGUI()
        {
            if (!_open && (_room == null || Event.current.type != EventType.Repaint)) return;
            if (_type == null)
            {
                _font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 24);
                // Use the game's already loaded Korean display face when available.
                _script = Resources.FindObjectsOfTypeAll<Font>().FirstOrDefault(f => f.name == "godoMaum" && f.dynamic);
                _thumb = new GUIStyle { fixedWidth = 16, fixedHeight = 22 };
                _type = new GUIStyle(GUI.skin.label) { font = _font, richText = false, clipping = TextClipping.Clip, wordWrap = false, padding = new RectOffset() };
            }
            var previous = GUI.matrix;
            int depth = GUI.depth;
            GUI.depth = -500;
            float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 810f);
            float width = Screen.width / scale, height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            try
            {
                if (!_open)
                {
                    DrawHud(_room, width, height);
                    DrawTurn(width, height);
                    return;
                }
                Fill(new Rect(0, 0, width, height), new Color(.014f, .022f, .06f, .951f));
                GUI.BeginGroup(new Rect((width - 1440) * .5f, (height - 810) * .5f, 1440, 810));
                try
                {
                    DrawOrbit(397, 372);
                    if (Choice(new Rect(1262, 32, 142, 48), "닫기  F8", size: 19)) ToggleMenu();
                    if (_room != null && _room.Paired && Choice(new Rect(1100, 32, 142, 48), "연결 종료", size: 19))
                    {
                        Disconnect();
                        return;
                    }
                    if (_room == null) SelectFriend(754, 560);
                    else Room(_room, 754, 560);
                }
                finally { GUI.EndGroup(); }
            }
            finally { GUI.matrix = previous; GUI.depth = depth; }
        }

        private void DrawHud(Session r, float width, float height)
        {
            if (r == null || _leaving) return;
            if (r.State == Phase.Won && _resultsAt > 0 && !r.Practice)
            {
                Label(new Rect(width * .5f - 360, height * .69f, 720, 96),
                    "듀엣 클리어!", Gold, 56, TextAnchor.MiddleCenter);
                return;
            }
            var c = ADOBase.controller;
            if (r.State == Phase.Countdown || (r.State == Phase.Playing && c != null && c.currentState == States.Countdown))
            {
                var p = c?.playerOne;
                string turn = r.Red ? "내 공은 빨강" : "내 공은 파랑";
                if (p?.currFloor != null && p.planetarySystem?.chosenPlanet != null && Ordinary(p.currFloor.nextfloor))
                    turn += Mine(p) ? "    내가 먼저!" : "    친구가 먼저!";
                Label(new Rect(width * .5f - 410, height * .76f, 820, 60), turn, r.Red ? Red : Blue, 32, TextAnchor.MiddleCenter);
                return;
            }
            if (r.State == Phase.Loading || r.State == Phase.Waiting)
            {
                string status = r.State == Phase.Waiting ? "친구의 마지막 박자를 기다리는 중" :
                    r.Ready ? "친구의 준비를 기다리는 중" : _songs.Status;
                Label(new Rect(width * .5f - 450, height * .76f, 900, 46), status, Paper, 23, TextAnchor.MiddleCenter);
                return;
            }
            if (r.State == Phase.Lobby && r.Host && Selected() != null)
                Label(new Rect(width * .5f - 300, height * .84f, 600, 40), "F8   듀엣 시작", Gold, 23, TextAnchor.MiddleCenter);
            if (r.State != Phase.Playing || r.Paused) return;
            HudPlayer(34, height-65, r.Fire, "불", Red, r.Red, TextAnchor.MiddleLeft);
            HudPlayer(width-334, height-65, r.Ice, "얼음", Blue, !r.Red, TextAnchor.MiddleRight);
        }

        private void HudPlayer(float x, float y, Score s, string name, Color color, bool mine, TextAnchor align)
        {
            string time = s.Count == 0 ? "" : "    " + s.Offset.ToString("+0;-0;0") + " ms";
            Label(new Rect(x, y, 300, 28), name + (mine ? "  ·  나" : "") + time, color, 18, align);
            Small(new Rect(x, y + 26, 300, 24), s.Count + "타    " + (_room.NoFail ? s.Misses + "번 놓침" : s.Deaths + "회 실패"), Paper, 15, align);
        }

        private void SelectFriend(float x, float w)
        {
            Label(new Rect(x, 133, w, 64), "친구와 연결", Gold, 39);
            Small(new Rect(x, 199, w, 42), "한 명은 방장, 한 명은 참가를 고르세요.", Paper, 20);
            if (Choice(new Rect(x, 256, 140, 54), "방장", _host, size: 26)) _host = true;
            if (Choice(new Rect(x + 155, 256, 140, 54), "참가", !_host, size: 26)) _host = false;
            if (!string.IsNullOrEmpty(_message)) Small(new Rect(x, 720, w, 44), _message, Gold, 17);
            if (!_link.Available)
            {
                Small(new Rect(x, 384, w, 48), "Steam에서 게임을 실행해 주세요.", Paper, 20);
                return;
            }
            if (Now() >= _refresh)
            {
                _refresh = Now() + 3000;
                _friends = _link.Friends().OrderBy(f => f.Value).ToArray();
                _page = Math.Min(_page, Math.Max(0, (_friends.Length - 1) / 5));
            }
            Small(new Rect(x, 342, w, 32), "서로의 Steam 이름을 선택하세요", Dim, 19);
            if (_friends.Length == 0) Small(new Rect(x, 397, w, 45), "온라인인 친구가 없어요.", Paper, 21);
            for (int n = 0; n < 5 && _page * 5 + n < _friends.Length; n++)
            {
                var f = _friends[_page * 5 + n];
                if (Choice(new Rect(x, 386 + n * 49, w, 46), f.Value))
                {
                    Connect(f.Key, f.Value);
                    return;
                }
            }
            if (_page > 0 && Choice(new Rect(x, 648, 120, 45), "이전", size: 19)) _page--;
            if ((_page + 1) * 5 < _friends.Length && Choice(new Rect(x+160, 648, 120, 45), "다음", size: 19)) _page++;
        }

        private int RangeRow(float x, float y, float w, string label, int value, int max)
        {
            value = Mathf.Clamp(value, 1, max);
            Small(new Rect(x, y, 110, 42), label, Dim, 20);
            if (Choice(new Rect(x+110, y, 50, 42), "−", size: 24)) value = Math.Max(1, value - 1);
            if (max > 1)
            {
                var track = new Rect(x+168, y+10, w-310, 22);
                value = Mathf.RoundToInt(GUI.HorizontalSlider(track, value, 1, max, GUIStyle.none, _thumb));
                float dx = _thumb.fixedWidth * .5f;
                float length = track.width - dx*2;
                float progress = length * (value-1) / (max-1);
                Fill(new Rect(track.x+dx, track.center.y-1, length, 2), Dim);
                Fill(new Rect(track.x+dx, track.center.y-1, progress, 2), Gold);
                Disk(track.x+dx+progress, track.center.y, 8, Gold);
            }
            if (Choice(new Rect(x+w-134, y, 50, 42), "+", size: 24)) value = Math.Min(max, value + 1);
            Label(new Rect(x+w-84, y, 84, 42), value.ToString(), Paper, 20, TextAnchor.MiddleRight);
            return value;
        }

        private string Selected()
        {
            var c = ADOBase.controller;
            return c != null && c.gameworld && c.currentState == States.Start ? _songs.Current() : null;
        }

        private void Room(Session r, float x, float w)
        {
            if (r.State == Phase.Won || r.State == Phase.Lost || r.State == Phase.Error)
            {
                DrawResults(r, x, w);
                return;
            }
            if (r.State == Phase.Lobby && r.Host && !_leaving)
            {
                string key = Selected();
                Small(new Rect(x, 110, w, 36), "함께 연주할 친구    " + _friend, Dim, 19);
                Label(new Rect(x, 151, w, 60), key == null ? "곡 선택" : _songs.Title(), Gold, 34);
                Small(new Rect(x, 212, w, 36), key == null ? "F8로 닫고 곡을 연 뒤, 출발 전에 F8을 누르세요." :
                    "친구에게 없는 창작마당 곡은 Steam에서 받아요.", Paper, 18);

                Small(new Rect(x, 278, 126, 48), "내 공", Dim, 20);
                if (Choice(new Rect(x+151, 278, 177, 48), "빨강 · 불", r.Red, Red)) r.ChooseColor(true);
                if (Choice(new Rect(x+348, 278, 193, 48), "파랑 · 얼음", !r.Red, Blue)) r.ChooseColor(false);
                Small(new Rect(x, 337, 126, 48), "배속", Dim, 20);
                if (Choice(new Rect(x+125, 337, 52, 48), "−", size: 26)) _speed = Math.Max(25, _speed - 5);
                Label(new Rect(x+182, 337, 112, 48), (_speed / 100f).ToString("0.00") + "×", Paper, 23, TextAnchor.MiddleCenter);
                if (Choice(new Rect(x+298, 337, 52, 48), "+", size: 26)) _speed = Math.Min(300, _speed + 5);
                if (_speed != 100 && Choice(new Rect(x+390, 337, 160, 48), "원래 속도", size: 18)) _speed = 100;
                if (Choice(new Rect(x, 405, 242, 50), "실패 방지    " + (_noFail ? "켬" : "끔"), _noFail)) _noFail = !_noFail;
                if (Choice(new Rect(x+295, 405, 252, 50), "구간 연습    " + (_practice ? "켬" : "끔"), _practice)) _practice = !_practice;
                int last = Math.Max(1, (ADOBase.lm?.listFloors?.Count ?? 2) - 1);
                if (key != null && key != _rangeSong)
                {
                    _rangeSong = key;
                    _first = 1;
                    _length = Math.Min(20, last);
                }
                if (_practice && key != null)
                {
                    _first = RangeRow(x, 476, w, "시작 타일", _first, last);
                    _length = RangeRow(x, 525, w, "연습 길이", _length, last - _first + 1);
                    Small(new Rect(x, 578, w, 32), _first + "번부터 " + (_first + _length - 1) + "번까지 연습", Gold, 18);
                }
                else Small(new Rect(x, 475, w, 42), _noFail ? "놓친 박자를 세고 끝까지 이어가요." : "놓치면 함께 밟은 체크포인트부터 다시 칠 수 있어요.", Dim, 18);
                if (key != null)
                {
                    if (Choice(new Rect(x, 640, w, 62), "둘이서 시작", true, size: 32))
                        r.Offer(key, _speed, _practice, _first, _length, _noFail);
                }
                else if (Choice(new Rect(x, 629, w, 62), "곡 고르러 가기", true, size: 30)) ToggleMenu();
                return;
            }

            bool pairing = r.State == Phase.Pairing;
            string heading = pairing ? "친구와 연결 중" : r.State == Phase.Lobby ? "방장이 곡을 고르는 중" :
                r.State == Phase.Playing ? (r.Paused ? "일시 정지" : "연주 중") :
                r.State == Phase.Waiting ? "친구의 완주를 기다리는 중" : "출발 준비";
            Label(new Rect(x, 253, w, 64), heading, Gold, 34);
            Small(new Rect(x, 325, w, 49), (r.Host ? "참가자    " : "방장    ") + _friend, Paper, 22);
            if (pairing)
            {
                Small(new Rect(x, 386, w, 55), "서로 다른 역할로 상대의 이름을 선택하세요.", Dim, 19);
                if (Choice(new Rect(x, 496, 210, 53), "취소")) Disconnect();
            }
            else if (r.State == Phase.Lobby)
                Small(new Rect(x, 387, w, 45), "준비가 끝나면 두 사람 모두 자동으로 출발해요.", Dim, 19);
            else if (r.State == Phase.Playing)
            {
                if (Choice(new Rect(x, 422, w, 56), r.Paused ? "계속하기" : "일시 정지", true, size: 28))
                {
                    r.Pause(!r.Paused);
                    _open = false;
                }
            }
            else Small(new Rect(x, 387, w, 45), r.State == Phase.Loading ? _songs.Status : _songs.Title(), Dim, 19);
        }

        private static void Retry(Session r, bool checkpoint)
        {
            r.Offer(r.Song, r.Speed, r.Practice, r.PracticeFirst, r.PracticeLength, r.NoFail,
                checkpoint && r.State == Phase.Lost ? r.Checkpoint : 0);
        }

        private void DrawResults(Session r, float x, float w)
        {
            if (r.State == Phase.Error)
            {
                Label(new Rect(x, 270, w, 59), "연주 중단", Gold, 36);
                _type.wordWrap = true;
                Small(new Rect(x, 340, w, 110), r.Error, Paper, 20);
                _type.wordWrap = false;
            }
            else
            {
                bool won = r.State == Phase.Won;
                string headline = won ? (r.Practice ? "연습 구간 완주!" : "듀엣 클리어!") :
                    r.FailedAt + "번에서 " + (r.FailedRed ? "불" : "얼음") + "이 놓쳤어요";
                Small(new Rect(x, 109, w, 34), _songs.Title() + "    " + r.Speed + "%" + (r.NoFail ? "    실패 방지" : ""), Dim, 19);
                Label(new Rect(x, 151, w, 64), headline, won ? Gold : Paper, 36);
                string note = r.CleanDuet ? "서로의 박자를 지키고 한 번도 놓치지 않았어요." :
                    !won && r.Checkpoint > 0 ? "둘 다 밟은 체크포인트    " + r.Checkpoint + "번" :
                    won && r.Resume > 0 ? r.Resume + "번 체크포인트부터 이어서 완주했어요." :
                    r.Practice ? "연습 구간    " + r.PracticeFirst + "–" + r.PracticeEnd + "번" :
                    r.Fire.Overlaps + r.Ice.Overlaps > 0 ? "친구 차례에 누른 횟수는 정확도에 영향을 주지 않아요." :
                    r.NoFail && r.Fire.Misses + r.Ice.Misses != 0 ? "놓친 박자도 끝까지 함께 넘겼어요." : "내 공이 닿을 때만 눌러 보세요.";
                Small(new Rect(x, 219, w, 40), note, r.CleanDuet ? Gold : Dim, 18);
                DrawResultScore(x, 295, r.Fire, "불", Red, r.Red);
                DrawResultScore(x+291, 295, r.Ice, "얼음", Blue, !r.Red);
                bool cp = !won && r.Checkpoint > 0;
                if (r.Host)
                {
                    var retry = cp ? "체크포인트 " + r.Checkpoint + "번부터" : r.Practice ? "구간 다시 연습" : "다시 도전";
                    if (Choice(new Rect(x, 534, w, 59), retry + "    R", true, size: 28)) Retry(r, cp);
                    if (cp && Choice(new Rect(x, 600, w, 48), "처음부터 다시")) Retry(r, false);
                }
                else Small(new Rect(x, 549, w, 50), "방장이 다시 시작할 수 있어요.", Paper, 20);
            }
            float backY = r.Host && r.State == Phase.Lost && r.Checkpoint > 0 ? 660 : 602;
            if (Choice(new Rect(x, backY, w, 54), "곡 선택으로")) r.Return();
        }

        private void DrawResultScore(float x, float y, Score s, string orb, Color color, bool mine)
        {
            Label(new Rect(x, y, 263, 36), orb + (mine ? "  ·  나" : "  ·  친구"), color, 23);
            string accuracy = s.Count == 0 ? "—" : (100d * s.Exact / s.Count).ToString("0.#") + "%";
            Label(new Rect(x, y+46, 263, 47), "정확도  " + accuracy, Paper, 27);
            Small(new Rect(x, y+97, 263, 35), s.Count + "타    실패 " + s.Deaths + "회", Dim, 19);
            if (_room.NoFail) Small(new Rect(x, y+134, 263, 35), "놓친 박자  " + s.Misses, Dim, 19);
        }
    }
}
