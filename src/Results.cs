using System;
using UnityEngine;
using ADOFAI;

namespace Duet
{
    public sealed partial class Plugin
    {
        private static Color Readable(Color c) => c.grayscale < .39f ? Color.Lerp(c, Color.white, .43f) : c;
        private string LoadingText(Session r)
        {
            if (r.State == Phase.Waiting) return r.LongWait ? T("완주 확인 중…","Confirming finish…","正在确认成绩…") : "";
            if (r.State == Phase.Countdown) return r.Retry ? "" :
                T("함께 시작   ","Starting in   ","即将开始   ")+Math.Max(1,r.CountdownSeconds);
            return r.Ready ? T("상대 준비 중…","Waiting for partner…","等待搭档…") : StatusText(_songs.Status);
        }

        private void DrawHud(Session r,float width,float height)
        {
            if (_leaving) return;
            if (r == null)
            {
                if (_rooms.Active && Selected() != null)
                    Centered(height*.84f,T("상대 입장 대기 중", "Waiting for a partner", "等待搭档加入"),Gold,26,width/2);
                return;
            }
            var c=ADOBase.controller;
            if (r.State==Phase.Lobby)
            {
                if (r.Host && Selected()!=null)
                {
                    string msg=_pendingSong!=null ? T("상대 준비 대기 중","Waiting for ready","等待搭档准备"):
                        _rooms.Active && !_guestReady ? T("상대 준비 중","Partner not ready","搭档尚未准备") : "";
                    Centered(height*.84f,msg,Gold,26,width/2);
                }
                return;
            }
            if (r.State==Phase.Waiting || r.State==Phase.Loading || r.State==Phase.Countdown)
            {
                Centered(height*.79f,LoadingText(r),Paper,25,width/2);
                return;
            }
            if (r.State!=Phase.Playing || c==null || r.Paused) return;
            if (c.currentState==States.Countdown)
            {
                var p=c.playerOne;
                string turn=PlanetName(r.Red);
                if (p?.currFloor!=null && p.planetarySystem?.chosenPlanet!=null && Ordinary(p.currFloor.nextfloor))
                    turn+="     "+(Mine(p)?T("내가 먼저!","I start!","我先！"):T("상대가 먼저!","Partner starts!","搭档先！"));
                Centered(height*.793f,turn,Readable(PlanetTint(r.Red)),32,width/2);
                return;
            }
            if(c.currentState!=States.PlayerControl) return;
            DrawPartnerMarks();
            Corner(0,height,true,r.Red,r.Red?r.Fire:r.Ice);
            Corner(width,height,false,!r.Red,r.Red?r.Ice:r.Fire);
        }

        private static string Accuracy(Score score) => score.Count==0 ? "—" :
            (100d*score.Exact/score.Count).ToString("0.#")+"%";

        // Build the corner numbers again only when they change.
        private struct CornerText { public int Tally, Count, Exact; public string Tallied, Percent; }
        private CornerText _mineText, _partnerText;
        private static void Refresh(ref CornerText text, Score score, int tally)
        {
            if (text.Tallied == null || text.Tally != tally) text.Tallied = tally.ToString();
            if (text.Percent == null || text.Count != score.Count || text.Exact != score.Exact) text.Percent = Accuracy(score);
            text.Tally = tally; text.Count = score.Count; text.Exact = score.Exact;
        }

        private void Corner(float edge,float bottom,bool mine,bool red,Score score)
        {
            float dir=mine?1:-1;
            float x=edge+dir*68;
            DrawNativePlanet(new Rect(edge+dir*10-172,bottom-162,344,344),red);
            Centered(bottom-108,mine?Me:Other,Paper,19,x,119);
            ref CornerText text = ref (mine ? ref _mineText : ref _partnerText);
            Refresh(ref text,score,_room.NoFail?score.Misses:score.Deaths);
            Centered(bottom-66,text.Tallied,Paper,41,x,120);
            Centered(bottom-23,text.Percent,Paper,20,x,125);
        }

        private static void Retry(Session r, bool checkpoint)
        {
            r.Offer(r.Song, r.Speed, r.Practice, r.PracticeFirst, r.PracticeLength, r.NoFail,
                checkpoint && r.State == Phase.Lost ? r.Checkpoint : 0, r.File);
        }

        private string Headline(Session r)
        {
            if (r.State==Phase.Won)
            {
                if(r.NoFail && r.Fire.Misses+r.Ice.Misses>0) return T("실패 방지로 완주!", "Finished with no-fail!", "无失败模式完成！");
                if(r.CleanDuet) return T("완벽한 호흡!", "In perfect sync!", "默契十足！");
                return r.Practice?T("연습 구간 완주!","Practice complete!","练习完成！"):T("듀엣 클리어!","Duet clear!","合奏成功！");
            }
            bool mine=r.Red==r.FailedRed;
            string who=mine ? T("내가","I","我") : T("상대가","Partner","搭档");
            int count=ADOBase.lm?.listFloors?.Count??0;
            bool last=count>1 && r.FailedAt==(r.Practice?r.PracticeEnd:count-1);
            if (last) return T(who+" 마지막 박자에서 실패!",who+" missed the last beat!",who+"在最后一拍失误了！");
            string percent=count<=1?"":Math.Min(99,Mathf.FloorToInt(100f*r.FailedAt/count))+"%";
            return r.Overloaded ? T(who+" "+percent+"에서 과부하!",mine?"I overloaded at "+percent+"!":"Partner overloaded at "+percent+"!",who+"在 "+percent+" 触发过载！") :
                T(who+" "+percent+"에서 실패!",mine?"I missed at "+percent+"!":"Partner missed at "+percent+"!",who+"在 "+percent+" 失误了！");
        }

        // Averages are only meaningful to about a tenth of a millisecond.
        private static string Millis(int units) => (units/100m).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+"ms";

        // Who kept better time, measured on each player's own machine. Under 1 ms apart is a draw.
        private string Verdict(Session r, Score mine, Score partner)
        {
            if (!mine.Rated || !partner.Rated) return "";
            string friend=string.IsNullOrEmpty(_friend)?Other:_friend;
            int gap=Math.Abs(mine.AverageError-partner.AverageError);
            string text=r.Verdict==0 ? T("막상막하! 둘 다 잘했어요!","Too close to call. You both nailed it!","不相上下，两人都很棒！") :
                r.Verdict>0 ? T("내가 "+Millis(gap)+" 더 정확했어요. 내가 잘했어요!","I was "+Millis(gap)+" tighter. I win!","我更准 "+Millis(gap)+"，我赢了！") :
                T(friend+" 쪽이 "+Millis(gap)+" 더 정확했어요. 상대가 잘했어요!",friend+" was "+Millis(gap)+" tighter and wins!",friend+" 更准 "+Millis(gap)+"，搭档赢了！");
            return r.LocalWins+r.RemoteWins==0 ? text : text+"     "+r.LocalWins+" : "+r.RemoteWins;
        }

        private void DrawResults(Session r)
        {
            bool won=r.State==Phase.Won, cp=!won && r.Checkpoint>0;
            string title=_songs.Title();
            if (r.Practice) title+="   ·   "+r.PracticeFirst+" – "+r.PracticeEnd;
            else if (r.Resume>0 && won) title+="   ·   "+T("체크포인트 ", "Checkpoint ", "检查点 ")+r.Resume;
            Centered(94,title,Dim,21);
            Centered(191,Headline(r),won?Gold:Paper,55);
            Score left=r.Red?r.Fire:r.Ice, right=r.Red?r.Ice:r.Fire;
            if (won) Centered(249,Verdict(r,left,right),Paper,26);
            if (_details)
            {
                DetailSide(465,true,r.Red,left);
                DetailSide(975,false,!r.Red,right);
            }
            else
            {
                ResultSide(467,true,r.Red,left);
                ResultSide(973,false,!r.Red,right);
                Centered(452,T("비겁하게 상대 차례에도 누른 횟수","Sneaky taps on the other turn","偷偷抢按搭档节拍的次数"),Dim,23);
                Centered(502,Extras(left,true),Readable(PlanetTint(r.Red)),24,467,433);
                Centered(502,Extras(right,r.PeerCountsPresses),Readable(PlanetTint(!r.Red)),24,973,433);
            }
            if (r.Host)
            {
                string retry=cp?T("체크포인트 "+r.Checkpoint+"번부터","Retry from "+r.Checkpoint,"从检查点 "+r.Checkpoint+" 重试"):
                    r.Practice?T("다시 연습","Practice again","再次练习"):T("다시 도전","Retry","重试");
                if(ActionAt(720,608,retry+"    R",Gold,660,32))Retry(r,true);
                if(cp && ActionAt(720,672,T("처음부터","Restart level","从头开始"),Paper,260,22))Retry(r,false);
            }
            else Centered(608,T("방장 대기 중","Waiting for host","等待房主"),Dim,23);
            if (ActionAt(399,733,_details?T("결과","Results","结果"):T("상세 기록","Details","详细记录"),Dim,276,21))_details=!_details;
            if (ActionAt(1040,733,ChooseSong,Dim,276,21))r.Return();
        }

        private void ResultSide(float x,bool mine,bool red,Score score)
        {
            Glow(x-104,341,245,PlanetTint(red),.56f);
            DrawNativePlanet(new Rect(x-157,288,106,106),red);
            Label(new Rect(x-22,270,259,50),mine?Me:Other,Readable(PlanetTint(red)),23);
            Label(new Rect(x-22,318,262,75),Accuracy(score),Paper,42);
            if(score.Rated) Label(new Rect(x-22,384,300,38),T("평균 오차  ","Avg error  ","平均误差  ")+Millis(score.AverageError),Dim,21);
        }

        private string Extras(Score score,bool detailed)
        {
            string beats=score.Overlaps+T("박자"," beats"," 拍");
            if(!detailed)return beats;
            return score.ExtraPresses+T("회"," taps"," 次")+(score.Overlaps>0?"  ·  "+beats:"");
        }

        private void DetailSide(float x,bool mine,bool red,Score s)
        {
            Centered(299,mine?Me:Other,Readable(PlanetTint(red)),29,x,420);
            Centered(360,Accuracy(s)+"     "+s.Count+T("타"," hits"," 次击打"),Paper,27,x,420);
            Centered(426,T("실패  ","Fails  ","失败  ")+s.Deaths+(_room.NoFail?"    "+T("놓침  ","Misses  ","漏拍  ")+s.Misses:""),Paper,23,x,440);
            Centered(489,s.Count==0?"":T("마지막 판정   ","Last hit   ","最后一拍   ")+s.Offset.ToString("+0;-0;0")+" ms",Dim,21,x,455);
            if(s.Count>0) Centered(541,T("치우침   ","Leaning   ","偏向   ")+Millis(Math.Abs(s.AverageOffset))+
                (Math.Abs(s.AverageOffset)<5?"":s.AverageOffset>0?T(" 늦음"," late"," 偏晚"):T(" 빠름"," early"," 偏早")),Dim,21,x,455);
        }
    }
}
