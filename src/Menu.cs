using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Duet
{
    public sealed partial class Plugin
    {
        private bool _open, _host = true, _practice;
        private string _friend;
        private int _speed = 100, _page, _first = 1, _length = 20;
        private string _rangeSong;
        private Font _font;
        private GUIStyle _type;
        private long _refresh;
        private KeyValuePair<ulong, string>[] _friends = Array.Empty<KeyValuePair<ulong, string>>();
        private static readonly Color Red = new Color(1f, .35f, .32f);
        private static readonly Color Blue = new Color(.26f, .77f, 1f);
        private static readonly Color Paper = new Color(.96f, .96f, .96f);
        private static readonly Color Dim = new Color(.72f, .74f, .78f);
        private static readonly Color Ink = new Color(.045f, .047f, .065f, .96f);
        private static void Fill(Rect r, Color tint)
        {
            var old = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }
        private void Text(float x, float y, float w, string value, Color color, int size = 16, bool center = false)
        {
            _type.fontSize = size;
            _type.normal.textColor = color;
            _type.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            GUI.Label(new Rect(x, y, w, size + 13), value, _type);
        }
        private bool Button(float x, float y, float w, string label, Color color, bool solid = false)
        {
            var r = new Rect(x, y, w, 35);
            bool hover = r.Contains(Event.current.mousePosition);
            Fill(r, solid || hover ? color : new Color(.12f,.13f,.16f));
            Text(x, y + 3, w, label, solid || hover ? Ink : color, 16, true);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }
        private void OnGUI()
        {
            if (!_open && _room == null) return;
            if (_type == null)
            {
                _font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 18);
                _type = new GUIStyle(GUI.skin.label) { font = _font, richText = false, clipping = TextClipping.Clip, wordWrap = false };
            }
            GUI.depth = -500;
            float scale = Mathf.Clamp(Mathf.Min(Screen.height / 640f, Screen.width / 760f), .5f, 2f);
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            if (_open)
            {
                bool showRange = _room?.State == Phase.Lobby && _room.Host && !_leaving && _practice;
                int panelHeight = showRange ? 534 : 408;
                GUI.BeginGroup(new Rect((width - 468) / 2, (height - panelHeight) / 2, 468, panelHeight));
                Fill(new Rect(0,0,468,panelHeight), Ink);
                Fill(new Rect(0,0,234,3), Red);
                Fill(new Rect(234,0,234,3), Blue);
                Text(24,16,235,"듀엣  /  두 사람의 박자",Paper,21);
                if (Button(360,16,84,"닫기  F8",Dim)) _open = false;
                if (_room == null) SelectFriend();
                else Room(_room, panelHeight);
                GUI.EndGroup();
            }
            else if (_room != null)
            {
                var r = _room;
                GUI.BeginGroup(new Rect((width - 424) / 2, height - 62, 424, 50));
                Fill(new Rect(0,0,424,50), Ink);
                if (r.Active)
                {
                    ScoreLine(12, 1, r.Fire, true, r.Red);
                    ScoreLine(218, 1, r.Ice, false, !r.Red);
                    Fill(new Rect(211,7,1,36),Dim);
                }
                else if (r.State == Phase.Lobby || r.State == Phase.Countdown)
                {
                    Text(14,9,106,r.Red ? "나 · 빨강" : "나 · 파랑",r.Red ? Red : Blue,16);
                    Text(115,9,296,Status(r) + "    F8",Paper,15,true);
                }
                else Text(6,9,412,Status(r) + "    F8",Paper,16,true);
                GUI.EndGroup();
            }
            GUI.matrix = previous;
        }
        private void ScoreLine(int x, int y, Score s, bool fire, bool mine)
        {
            string time = s.Count == 0 ? "—" : s.Offset.ToString("+0;-0;0") + " ms";
            string ratio = s.Count == 0 ? "—" : (100.0 * s.Exact / s.Count).ToString("0.#") + "%";
            Text(x,y,194,(fire ? "불" : "얼음") + (mine ? " · 나    " : "        ") + time,fire ? Red : Blue,15);
            Text(x,y+20,196,"정확 " + ratio + "    실패 " + s.Deaths + "회", Dim,13);
        }
        private void SelectFriend()
        {
            if (Button(24,65,205,"방장",Paper,_host)) _host = true;
            if (Button(239,65,205,"참가",Paper,!_host)) _host = false;
            Text(24,111,420,"한 명은 방장, 한 명은 참가를 고르고 상대 이름을 누르세요.",Paper,15);
            if (!_link.Available) { Text(24,157,420,"Steam에서 게임을 실행해 주세요.",Dim); return; }
            if (Now() >= _refresh)
            {
                _refresh = Now() + 3000;
                _friends = _link.Friends().OrderBy(f => f.Value).ToArray();
                _page = Math.Min(_page, Math.Max(0, (_friends.Length - 1) / 4));
            }
            if (_friends.Length == 0) Text(24,168,420,"온라인 친구를 기다리는 중",Dim);
            for (int n=0; n<4 && _page*4+n < _friends.Length; n++)
            {
                var f = _friends[_page*4+n];
                if (Button(24,148+40*n,420,f.Value,Paper)) { Connect(f.Key,f.Value); return; }
            }
            if (_page > 0 && Button(24,311,84,"이전",Dim)) _page--;
            if ((_page+1)*4 < _friends.Length && Button(360,311,84,"다음",Dim)) _page++;
            Text(24,355,420,string.IsNullOrEmpty(_message) ? "참가하면 방장이 고른 창작마당 곡을 자동으로 받아요." : _message,Dim,14);
        }
        private string Status(Session r)
        {
            switch (r.State)
            {
                case Phase.Pairing: return "친구가 반대 역할로 나를 선택하면 연결돼요.";
                case Phase.Lobby: return r.Host ? "곡 시작 화면에서 F8로 열어 주세요." : "방장이 곡을 고르는 중";
                case Phase.Loading: return r.Ready ? "친구의 곡 준비를 기다리는 중" : _songs.Status;
                case Phase.Countdown: return (r.Practice ? r.PracticeFirst + "–" + r.PracticeEnd + "번  " : "") + "출발까지 " + Math.Max(0, (r.StartAt - Now()) / 1000d).ToString("0.0") + "초";
                case Phase.Playing: return r.Paused ? "일시 정지" : "함께 연주하는 중";
                case Phase.Waiting: return "친구의 완주를 확인하는 중";
                case Phase.Won: return "두 사람 모두 완주!";
                case Phase.Lost: return r.FailedAt + "번째 타일    /    " + (r.FailedRed ? "불" : "얼음") + "이 놓쳤어요.";
                default: return r.Error ?? "연결 종료";
            }
        }
        private int RangeRow(int y, string label, int value, int max)
        {
            value = Mathf.Clamp(value, 1, max);
            Text(24,y+2,80,label,Dim,15);
            if (Button(103,y,34,"−",Dim)) value = Math.Max(1, value - 1);
            if (max > 1)
                value = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(148,y+10,158,18),value,1,max));
            if (Button(317,y,34,"+",Dim)) value = Math.Min(max, value + 1);
            Text(354,y+2,90,value.ToString(),Paper,16,true);
            return value;
        }
        private void Room(Session r, int panelHeight)
        {
            string role = r.Host ? "방장" : "참가";
            string mine = r.Paired ? (r.Red ? "  ·  빨강" : "  ·  파랑") : "";
            Text(24,62,420,role + mine + "    +    " + _friend + (r.Rtt >= 0 ? "    " + r.Rtt + " ms" : ""),r.Paired ? (r.Red ? Red : Blue) : Paper);
            if (r.State == Phase.Lobby && r.Host && !_leaving)
            {
                string key = ADOBase.controller != null && ADOBase.controller.gameworld && ADOBase.controller.currentState == States.Start ? _songs.Current() : null;
                Text(24,108,84,"내 공",Paper);
                if (Button(108,105,163,"빨강  ·  불",Red,r.Red)) r.ChooseColor(true);
                if (Button(281,105,163,"파랑  ·  얼음",Blue,!r.Red)) r.ChooseColor(false);
                Text(24,153,420,r.Red ? "친구는 파란 공을 맡아요." : "친구는 빨간 공을 맡아요.",r.Red ? Blue : Red,15);
                Text(24,195,420,key == null ? "창을 닫고 곡을 고른 뒤 시작 화면에서 F8을 누르세요." : _songs.Title(),Paper,15);
                if (Button(24,236,44,"−",Dim)) _speed = Math.Max(25, _speed - 5);
                Text(69,239,91,(_speed / 100f).ToString("0.00") + "×",Paper,17,true);
                if (Button(161,236,44,"+",Dim)) _speed = Math.Min(300, _speed + 5);
                if (Button(223,236,221,_practice ? "연습 모드  켬" : "연습 모드  끔",Blue,_practice)) _practice = !_practice;
                int last = Math.Max(0,(ADOBase.lm?.listFloors?.Count ?? 1)-1);
                if (key != null && key != _rangeSong)
                {
                    _rangeSong = key;
                    _first = 1;
                    _length = 20;
                }
                if (panelHeight > 408 && _practice)
                {
                    if (key != null && last > 0)
                    {
                        _first = RangeRow(282,"시작 타일",_first,last);
                        _length = RangeRow(326,"길이",_length,last-_first+1);
                        Text(24,369,420,$"{_first}번부터 {_first+_length-1}번까지    /    전체 {last}타일",Paper,15,true);
                    }
                    else Text(24,325,420,"곡을 고르면 연습할 구간을 지정할 수 있어요.",Dim,15,true);
                }
                if (key != null && last > 0 && Button(24,panelHeight-119,420,"둘이서 시작",Paper,true))
                    r.Offer(key,_speed,_practice,_first,_length);
            }
            else if (r.State != Phase.Pairing && r.State != Phase.Lobby)
            {
                Text(24,105,422,Status(r),Paper,18);
                ScoreLine(24,155,r.Fire,true,r.Red);
                ScoreLine(240,155,r.Ice,false,!r.Red);
                Text(24,210,420,"불  " + r.Fire.Count + "타      얼음  " + r.Ice.Count + "타      배속  " + r.Speed + "%",Dim,15);
                if (r.Practice) Text(24,232,420,$"연습 구간    {r.PracticeFirst}–{r.PracticeEnd}번",Dim,14);
                if (!r.Busy && r.Host && Button(24,274,200,"다시 도전",Paper,true))
                    r.Offer(r.Song,r.Speed,r.Practice,r.PracticeFirst,r.PracticeLength);
                if (Button(240,274,204,"곡 선택으로",Dim)) r.Return();
            }
            else
            {
                Text(24,105,422,Status(r),Paper,17);
                if (r.Paired)
                {
                    Text(24,168,420,r.Red ? "내 공은 빨강" : "내 공은 파랑",r.Red ? Red : Blue,26);
                    Text(24,222,420,r.Red ? "빨간 공이 다음 타일에 닿을 때 쳐요." : "파란 공이 다음 타일에 닿을 때 쳐요.",Paper);
                    Text(24,261,420,"방장이 공을 바꾸면 여기에도 바로 표시돼요.",Dim,15);
                }
            }
            if (Button(24,panelHeight-59,420,r.Paired ? "연결 종료" : "취소",Dim)) Disconnect();
        }
    }
}