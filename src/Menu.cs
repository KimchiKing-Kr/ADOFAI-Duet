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
        private int _speed = 100, _page;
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
                GUI.BeginGroup(new Rect((width - 468) / 2, (height - 408) / 2, 468, 408));
                Fill(new Rect(0,0,468,408), Ink);
                Fill(new Rect(0,0,234,3), Red);
                Fill(new Rect(234,0,234,3), Blue);
                Text(24,16,235,"듀엣  /  두 사람의 박자",Paper,21);
                if (Button(360,16,84,"닫기  F8",Dim)) _open = false;
                if (_room == null) SelectFriend();
                else Room(_room);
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
            if (Button(24,65,205,"불    /    방장",Red,_host)) _host = true;
            if (Button(239,65,205,"얼음    /    참가",Blue,!_host)) _host = false;
            Text(24,111,420,"서로 다른 공을 고른 뒤 상대 이름을 눌러 주세요.",Paper,15);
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
                case Phase.Pairing: return "친구가 반대쪽 공을 선택하면 연결돼요.";
                case Phase.Lobby: return r.Red ? "곡의 시작 화면에서 F8을 누르세요." : "방장이 곡을 고르는 중";
                case Phase.Loading: return r.Ready ? "친구의 곡 준비를 기다리는 중" : _songs.Status;
                case Phase.Countdown: return "출발까지 " + Math.Max(0, (r.StartAt - Now()) / 1000d).ToString("0.0") + "초";
                case Phase.Playing: return r.Paused ? "일시 정지" : "함께 연주하는 중";
                case Phase.Waiting: return "친구의 완주를 확인하는 중";
                case Phase.Won: return "두 사람 모두 완주!";
                case Phase.Lost: return r.FailedAt + "번째 타일    /    " + (r.FailedRed ? "불" : "얼음") + "이 놓쳤어요.";
                default: return r.Error ?? "연결 종료";
            }
        }
        private void Room(Session r)
        {
            Text(24,64,420,(r.Red ? "불  /  방장" : "얼음  /  참가") + "    +    " + _friend + (r.Rtt >= 0 ? "    " + r.Rtt + " ms" : ""),r.Red ? Red : Blue);
            Text(24,105,422,Status(r),Paper,18);
            if (r.State == Phase.Lobby && r.Red && !_leaving)
            {
                string key = ADOBase.controller != null && ADOBase.controller.gameworld && ADOBase.controller.currentState == States.Start ? _songs.Current() : null;
                Text(24,155,420,key == null ? "창을 닫고 게임에서 곡을 골라 주세요." : _songs.Title(),Paper);
                if (Button(24,204,44,"−",Dim)) _speed = Math.Max(25, _speed - 5);
                Text(69,207,91,(_speed / 100f).ToString("0.00") + "×",Paper,17,true);
                if (Button(161,204,44,"+",Dim)) _speed = Math.Min(300, _speed + 5);
                if (Button(223,204,221,_practice ? "연습 모드  켬" : "연습 모드  끔",Blue,_practice)) _practice = !_practice;
                if (key != null && Button(24,269,420,"둘이서 시작",Paper,true)) r.Offer(key,_speed,_practice);
            }
            else if (r.State != Phase.Pairing && r.State != Phase.Lobby)
            {
                ScoreLine(24,155,r.Fire,true,r.Red);
                ScoreLine(240,155,r.Ice,false,!r.Red);
                Text(24,210,420,"불  " + r.Fire.Count + "타      얼음  " + r.Ice.Count + "타      배속  " + r.Speed + "%",Dim,15);
                if (!r.Busy && r.Red && Button(24,263,200,"다시 도전",Paper,true)) r.Offer(r.Song,r.Speed,r.Practice);
                if (Button(240,263,204,"곡 선택으로",Dim)) r.Return();
            }
            else Text(24,168,420,"불은 빨간 공이, 얼음은 파란 공이 닿을 때 쳐요.",Dim,15);
            if (Button(24,349,420,r.Paired ? "연결 종료" : "취소",Dim)) Disconnect();
        }
    }
}