using System;
using System.Linq;
using UnityEngine;

namespace Duet
{
    public sealed partial class Plugin
    {
        private int _chatOffset;
        private string _chatLast;
        private bool _confirmKick;

        private void DrawLobby()
        {
            var r=_room;
            bool host=r?.Host ?? _host, red=r?.Red ?? _wantedRed;
            string key=host ? Selected() : r?.Preview;
            bool paired=r!=null && r.Paired;
            string level=host ? _songs.Title() : key?.StartsWith("b:")==true ? key.Substring(2) :
                key==null ? "" : T("창작마당 ", "Workshop ", "创意工坊 ")+key.Substring(2);
            string heading;
            if (!paired) heading = r==null ? T("둘이서 연주","Play together","双人合奏") : T("연결 중…","Connecting…","连接中…");
            else if (!string.IsNullOrEmpty(level)) heading=level;
            else if (host) heading=DuetName;
            else if (r.IdleSeconds >= 10) heading=T("방장 쉬는 중  ", "Host idle  ", "房主暂离  ")+r.IdleSeconds+T("초","s","秒");
            else heading=r.PeerIsPicking?T("방장이 곡 고르는 중","Choosing a level","房主正在选曲"):T("방에서 대기 중","In the room","房间内等待");
            Centered(135,heading,Gold,46,720,1130);
            DrawSeat(435,red,Me,host?T("방장","Host","房主"):_rooms.Ready?ReadyName:T("대기","Waiting","等待"));
            DrawSeat(1005,!red,string.IsNullOrEmpty(_friend)?Other:_friend,
                !paired?T("빈자리","Open slot","空位"):!host?T("방장","Host","房主"):_guestReady||!_rooms.Active?ReadyName:T("대기","Waiting","等待"));

            if (_rooms.Active)
            {
                var code=Now()<_copiedUntil?T("복사됨","Copied","已复制"):_rooms.RoomCode;
                if (Choice(new Rect(65,30,365,49),code,size:22))
                { GUIUtility.systemCopyBuffer=_rooms.RoomCode; _copiedUntil=Now()+1400; }
                if (host && _rooms.PeerId!=0 && Choice(new Rect(955,374,240,45),_confirmKick ?
                    T("정말 내보내기","Confirm removal","确认移出"):T("내보내기","Remove","移出"),size:18))
                {
                    if (_confirmKick) { _rooms.Kick(); _confirmKick=false; _nextRoster=0; return; }
                    _confirmKick=true;
                }
                if (host && _confirmKick && Choice(new Rect(1190,374,120,45),T("취소","Cancel","取消"),size:18))_confirmKick=false;
                if (host && _rooms.PeerId==0 && ActionAt(1005,398,T("Steam 초대","Invite on Steam","Steam 邀请"),Gold,355,24)) _rooms.Invite();
                Chat();
            }
            if (host)
            {
                if (ActionAt(442,693,T("연주 설정","Play options","演奏设置"),Paper,360,29)) _showOptions=true;
                string action=key==null ? ChooseSong : paired && _rooms.Active && !_guestReady ?
                    T("준비 기다리기","Wait for partner","等待准备") : T("시작","Start","开始");
                if (!paired && key!=null) action=T("상대 대기 중","Waiting for partner","等待搭档");
                if(ActionAt(989,693,action,Gold,385,33))
                {
                    if(key==null)ToggleMenu();
                    else if(paired) BeginSelected();
                }
            }
            else if (_rooms.Active && paired)
            {
                if(ActionAt(720,693,_rooms.Ready?T("준비 취소","Cancel ready","取消准备"):ReadyName,
                     _rooms.Ready?Paper:Gold,460,35)) _rooms.SetReady(!_rooms.Ready);
            }
            if (!string.IsNullOrEmpty(_message)) Centered(761,StatusText(_message),Gold,19);
            if (!paired && !_rooms.Active && ActionAt(720,555,T("취소","Cancel","取消"),Paper)) Disconnect();
        }

        private void DrawSeat(float x, bool red, string name, string status)
        {
            Color tint=PlanetTint(red);
            Glow(x-105,272,276,tint,.44f);
            DrawNativePlanet(new Rect(x-159,218,108,108),red);
            Label(new Rect(x-25,212,284,62),name,Paper,32);
            Label(new Rect(x-25,274,307,55),PlanetName(red)+"   "+status,Readable(tint),23);
        }

        private void Chat()
        {
            var history=_rooms.ChatHistory;
            string last=history.LastOrDefault();
            if(last!=_chatLast) { _chatLast=last; _chatOffset=0; }
            if (history.Count>0)
            {
                _chatOffset=Math.Min(_chatOffset,Math.Max(0,history.Count-3));
                int stop=history.Count-_chatOffset;
                for(int n=0;n<3 && stop-n>0;n++)
                {
                    string line=history[stop-1-n];
                    if(line.StartsWith("나: ",StringComparison.Ordinal))line=Me+"  "+line.Substring(3);
                    var row=new Rect(334,516-42*n,744,41);
                    Label(row,line,Paper,21);
                    if (row.Contains(Event.current.mousePosition))
                    {
                        Label(new Rect(1088,row.y,120,41),T("복사","Copy","复制"),Gold,18);
                        if (GUI.Button(row,GUIContent.none,GUIStyle.none)) GUIUtility.systemCopyBuffer=line;
                    }
                }
                if(stop>3 && Choice(new Rect(228,430,80,42),T("이전","Older","上页"),size:17)) _chatOffset+=3;
                if(_chatOffset>0 && Choice(new Rect(228,514,80,42),T("다음","Newer","下页"),size:17)) _chatOffset=Math.Max(0,_chatOffset-3);
            }
            var box=new Rect(320,568,685,54);
            GUI.SetNextControlName("duet_chat");
            bool enter=GUI.GetNameOfFocusedControl()=="duet_chat" && Enter();
            _chat=GUI.TextField(box,_chat,280,_field);
            if(string.IsNullOrEmpty(_chat) && GUI.GetNameOfFocusedControl()!="duet_chat")
                Label(new Rect(339,568,500,54),T("채팅","Chat","聊天"),Dim,20);
            if(Choice(new Rect(1040,566,154,58),T("보내기","Send","发送"),size:23) || enter)
            {
                if (!_rooms.Busy && !string.IsNullOrWhiteSpace(_chat)) { _rooms.SendChat(_chat); _chat=""; }
                GUI.FocusControl("duet_chat");
            }
        }

        private void DrawOptions()
        {
            var r=_room;
            string key=Selected();
            ResetRange(key);
            int last=Math.Max(1,(ADOBase.lm?.listFloors?.Count ?? 1)-1);
            bool red=r?.Red ?? _wantedRed;
            const float x=698,w=584;
            DrawOrbit(344,376);
            Label(new Rect(x,109,w,76),T("연주 설정","Play options","演奏设置"),Gold,43);
            Label(new Rect(x,206,142,55),T("내 공","My planet","我的星球"),Dim,23);
            if(Choice(new Rect(x+175,206,174,55),PlanetName(true),red,Readable(PlanetTint(true)),25)) { _wantedRed=true;r?.ChooseColor(true); }
            if(Choice(new Rect(x+390,206,180,55),PlanetName(false),!red,Readable(PlanetTint(false)),25)) { _wantedRed=false;r?.ChooseColor(false); }
            Label(new Rect(x,273,138,52),T("배속","Speed","倍速"),Dim,23);
            if(Choice(new Rect(x+135,270,53,54),"-",size:30)) _speed=Math.Max(25,_speed-5);
            Label(new Rect(x+195,270,136,54),(_speed/100f).ToString("0.00")+"×",Paper,25,Center);
            if(Choice(new Rect(x+335,270,55,54),"+",size:30)) _speed=Math.Min(300,_speed+5);
            if(_speed!=100 && Choice(new Rect(x+422,270,152,54),T("원래 속도","Reset","原速"),size:20)) _speed=100;
            if(Choice(new Rect(x,357,276,58),NoFailName+"    "+OnOff(_noFail),_noFail,Gold,24)) _noFail=!_noFail;
            if(Choice(new Rect(x+302,357,279,58),T("구간 연습","Practice","分段练习")+"    "+OnOff(_practice),_practice,Gold,24)) _practice=!_practice;
            if(_practice && key!=null)
            {
                _first=RangeRow(x,455,w,T("시작","Start","起点"),_first,last);
                _length=RangeRow(x,512,w,T("길이","Length","长度"),_length,last-_first+1);
                Label(new Rect(x,579,w,44),T("연습 구간   ","Tiles   ","练习区间   ")+_first+" – "+(_first+_length-1),Gold,21);
            }
            else if (_practice) Label(new Rect(x,471,w,56),T("곡을 고른 뒤 구간 설정","Select a level to set the range","选曲后设置区间"),Dim,20);
            if (Choice(new Rect(x,659,w,63),T("완료","Done","完成"),true,Gold,30)) _showOptions=false;
        }

        private static string OnOff(bool on) => on?T("켬","On","开"):T("끔","Off","关");

        private void DownloadPrompt()
        {
            Centered(260,T("창작마당 곡 받기","Download from Workshop","下载创意工坊关卡"),Gold,42);
            Centered(354,"Steam Workshop  ·  "+_room.Song.Substring(2),Paper,25);
            if (ActionAt(475,514,T("거절","Decline","拒绝"),Dim))
            { _waitingApproval=false; _rooms.SetReady(false); _room.Return(); }
            if (ActionAt(966,514,T("받고 연주","Download & play","下载并演奏"),Gold))
            { _approvedSong=_room.Song; _waitingApproval=_open=false; }
        }
    }
}
