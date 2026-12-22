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
        private Font _font;
        private SystemLanguage _fontLanguage;
        private const TextAnchor Center = TextAnchor.MiddleCenter;
        private const TextAnchor Right = TextAnchor.MiddleRight;
        private GUIStyle _field;

        private string DuetName => T("듀엣", "Duet", "双人合奏");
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

        private readonly Dictionary<(string, int, float), int> _fitted = new Dictionary<(string, int, float), int>();
        private readonly GUIContent _measure = new GUIContent();

        private void Label(Rect r, string value, Color color, int size = 20, TextAnchor align = TextAnchor.MiddleLeft, bool shadow = true)
        {
            if (string.IsNullOrEmpty(value)) return;
            _type.font = _font;
            _type.fontStyle = FontStyle.Normal;
            _type.fontSize = FontSize(size);
            if (value.Length >= 3 && r.width > 0)
            {
                // Measuring text costs more than drawing it, and most labels repeat every frame.
                var key = (value, size, r.width);
                if (!_fitted.TryGetValue(key, out int fitted))
                {
                    if (_fitted.Count >= 512) _fitted.Clear();
                    _measure.text = value;
                    float need = _type.CalcSize(_measure).x;
                    fitted = need > r.width ? Math.Max(14, Mathf.FloorToInt(_type.fontSize * r.width / need)) : _type.fontSize;
                    _fitted[key] = fitted;
                }
                _type.fontSize = fitted;
            }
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

        private int FontSize(int size) => Mathf.RoundToInt(size * (_font != null && _font.name == "godoMaum" ? 1.69f : 1f));

        private void Small(Rect r, string value, Color color, int size = 18, TextAnchor align = TextAnchor.MiddleLeft)
            => Label(r, value, color, size, align);

        private void Centered(float y, string text, Color color, int size, float x = 720, float width = 1120)
        {
            Label(new Rect(x-width/2, y-size, width, 2*size), text, color, size, Center);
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
            const float radius = 158;
            Glow(x,y,780,new Color(.2f,.28f,.52f),.24f);
            float t = Time.realtimeSinceStartup * .44f;
            for (int i=0;i<64;i++)
            {
                float a=i*Mathf.PI/32;
                Disk(x+Mathf.Cos(a)*radius, y+Mathf.Sin(a)*radius, 2, new Color(1,1,1,.35f));
            }
            for (int i=0;i<2;i++)
            {
                float a=t+Mathf.PI*i;
                float cx=x+Mathf.Cos(a)*radius, cy=y+Mathf.Sin(a)*radius;
                Glow(cx,cy,190,PlanetTint(i==0),.72f);
                DrawNativePlanet(new Rect(cx-32,cy-32,64,64),i==0);
            }
            Centered(y,DuetName,Gold,73,x,285);
        }

        private void OnGUI()
        {
            var c = ADOBase.controller;
            bool home = !_open && _room == null && !_rooms.Active && c != null && !c.gameworld &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "scnLevelSelect";
            if (!_open && !home && ((_room == null && !_rooms.Active) || Event.current.type != EventType.Repaint)) return;
            if (_type == null)
            {
                _thumb = new GUIStyle { fixedWidth = 16, fixedHeight = 22 };
                _type = new GUIStyle(GUI.skin.label) { richText = false, clipping = TextClipping.Clip, wordWrap = false, padding = new RectOffset() };
                _field = new GUIStyle(GUI.skin.textField) { richText=false, alignment=TextAnchor.MiddleLeft, padding=new RectOffset(12,8,2,2) };
                _field.normal.textColor = _field.focused.textColor = Paper;
            }
            if (!RDString.initialized)
            {
                if (_font != GUI.skin.font) _fitted.Clear();
                _font = GUI.skin.font;
            }
            else if (_font == null || _fontLanguage != RDString.language || _font == GUI.skin.font)
            {
                _fontLanguage = RDString.language;
                _font = RDString.GetFontDataForLanguage(_fontLanguage).font ?? GUI.skin.font;
                _planetNames.Clear();
                _redFrame = _blueFrame = -1;
                _fitted.Clear();
            }
            _field.font = _font;
            _field.fontSize = FontSize(23);
            var previous = GUI.matrix;
            int depth = GUI.depth;
            GUI.depth = -500;
            float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 810f);
            float width = Screen.width / scale, height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            try
            {
                if (home)
                {
                    if (Choice(new Rect(width-186,24,166,48),DuetName+"   F8",false,Gold,23)) ToggleMenu();
                    return;
                }
                if (!_open)
                {
                    DrawHud(_room,width,height);
                    DrawTurn(width,height);
                    return;
                }
                bool result = _room != null && (_room.State == Phase.Lost || _room.State == Phase.Won);
                Fill(new Rect(0,0,width,height),new Color(.008f,.012f,.027f,result ? .83f : .925f));
                GUI.BeginGroup(new Rect((width-1440)*.5f,(height-810)*.5f,1440,810));
                try
                {
                    if (result) { DrawResults(_room); return; }
                    if (_waitingApproval) { DownloadPrompt(); return; }
                    if (_room?.State == Phase.Error)
                    {
                        Centered(337,StatusText(_room.Error),Paper,34);
                        if (ActionAt(720,481,ChooseSong,Gold)) _room.Return();
                        return;
                    }
                    if (_room != null && _room.Busy)
                    {
                        if (_room.State == Phase.Playing)
                        {
                            Centered(264,T("일시 정지","Paused","已暂停"),Gold,55);
                            if (ActionAt(720,401,T("계속하기","Resume","继续"),Paper)) ToggleMenu();
                        }
                        else Centered(340,LoadingText(_room),Paper,34);
                        if (ActionAt(720,514,ChooseSong,Dim)) _room.Return();
                        return;
                    }
                    if (Choice(new Rect(1280,30,140,49),T("닫기","Close","关闭")+"  F8",size:20)) ToggleMenu();
                    if (_room != null || _rooms.Active)
                    {
                        if (Choice(new Rect(1070,30,178,49),T("방 나가기","Leave","离开房间"),size:20))
                        { Disconnect(); return; }
                        if (_showOptions && (_room?.Host ?? _host)) DrawOptions();
                        else DrawLobby();
                    }
                    else DrawHome();
                }
                finally { GUI.EndGroup(); }
            }
            finally { GUI.matrix=previous; GUI.depth=depth; }
        }

        private bool ActionAt(float x,float y,string title,Color tint,float width=350,int size=29)
        {
            var r = new Rect(x-width/2,y-31,width,62);
            bool hover=r.Contains(Event.current.mousePosition);
            if (hover) Glow(x,y,260,Gold,.25f);
            Label(r,title,hover?Gold:tint,size,Center);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        private string ChooseSong => T("곡 선택","Choose level","选择关卡");

        private void DrawHome()
        {
            DrawOrbit(393,391);
            const float x=770, w=516;
            if (!_link.Available)
            {
                Label(new Rect(x,338,w,87),T("Steam에서 실행해 주세요","Launch from Steam","请从 Steam 启动"),Paper,31);
                return;
            }
            if (_pageMode != Page.Home && Choice(new Rect(x,103,w,50),T("‹ 돌아가기","‹ Back","‹ 返回"),size:22))
            { _pageMode=Page.Home;_page=0;_message="";return; }
            if (_pageMode == Page.Legacy) { LegacyFriends(x,w);return; }
            if (_pageMode == Page.Public)
            {
                Label(new Rect(x,172,335,72),T("공개방","Open rooms","公开房间"),Gold,38);
                if (Choice(new Rect(x+348,175,156,60),T("새로고침","Refresh","刷新"),size:20)) { _page=0; _rooms.Refresh(); }
                var list=_rooms.PublicRooms;
                if(list.Count==0) Label(new Rect(x,334,w,55),_rooms.Busy?T("찾는 중…","Searching…","正在搜索…"):T("빈 방이 없어","No rooms found","暂无房间"),Dim,24);
                for(int n=0;n<5 && 5*_page+n<list.Count;n++)
                {
                    var row=list[5*_page+n];
                    if(Choice(new Rect(x,271+n*56,430,53),row.HostName)) _rooms.Join(row.Code);
                    Label(new Rect(x+434,271+n*56,82,53),row.Members+" / 2",Dim,20,Right);
                }
                Pages(x,list.Count);
                if(Choice(new Rect(x,641,w,60),T("공개방 만들기","Create public room","创建公开房间"),true,Gold,26))_rooms.Create(true);
            }
            else if (_pageMode == Page.Code)
            {
                Label(new Rect(x,238,w,74),T("방 코드","Room code","房间代码"),Gold,39);
                _code=GUI.TextField(new Rect(x,333,w,58),_code,32,_field);
                if(Choice(new Rect(x,417,225,60),T("붙여넣기","Paste","粘贴"))) _code=GUIUtility.systemCopyBuffer?.Trim()??"";
                if(Choice(new Rect(x+308,415,195,60),T("참가","Join","加入"),true,Gold,28)||Enter()) _rooms.Join(_code.Trim());
            }
            else
            {
                if (Choice(new Rect(x,204,w,82),T("친구 방 만들기","Create friends room","创建好友房间"),true,Gold,39)) _rooms.Create(false);
                if (Choice(new Rect(x,312,w,65),T("코드로 참가","Join by code","输入代码加入"),size:31)) _pageMode=Page.Code;
                if (Choice(new Rect(x,400,w,65),T("공개방 찾기","Find public rooms","查找公开房间"),size:31)) { _pageMode=Page.Public;_page=0;_rooms.Refresh(); }
                if (Choice(new Rect(x,560,w,46),T("이전 버전과 연결","Legacy connection","连接旧版本"),size:20)) {_pageMode=Page.Legacy;_page=0;}
            }
            Label(new Rect(x,721,w,48),StatusText(string.IsNullOrEmpty(_message)?_rooms.Status:_message),Dim,20);
        }

        private static bool Enter()
        {
            var e=Event.current;
            if (e.type!=EventType.KeyDown || (e.keyCode!=KeyCode.Return && e.keyCode!=KeyCode.KeypadEnter) ||
                !string.IsNullOrEmpty(Input.compositionString))return false;
            e.Use();return true;
        }

        private void Pages(float x,int count)
        {
            if (_page>0 && Choice(new Rect(x,574,180,46),T("이전","Previous","上一页"))) _page--;
            if ((_page+1)*5<count && Choice(new Rect(x+256,574,186,46),T("다음","Next","下一页"))) _page++;
        }

        private void LegacyFriends(float x,float w)
        {
            if (Choice(new Rect(x,188,188,56),T("방장","Host","房主"),_host)) _host=true;
            if (Choice(new Rect(x+218,188,180,56),T("참가","Join","加入"),!_host)) _host=false;
            if (Now()>=_refresh)
            {
                _refresh=Now()+3000;
                _friends=_link.Friends().OrderBy(f=>f.Value).ToArray();
                _page=Math.Min(_page,Math.Max(0,(_friends.Length-1)/5));
            }
            if(_friends.Length==0) Label(new Rect(x,315,w,52),T("온라인 친구 없음","No friends online","无在线好友"),Dim,22);
            for(int n=0;n<5 && 5*_page+n<_friends.Length;n++)
            {
                var f=_friends[5*_page+n];
                if(Choice(new Rect(x,270+n*55,w,50),f.Value)) {Connect(f.Key,f.Value);return;}
            }
            Pages(x,_friends.Length);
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

    }
}
