using System.Collections.Generic;
using ADOFAI;
using UnityEngine;

namespace Duet
{
    public sealed partial class Plugin
    {
        private struct PartnerMark
        {
            public int Tile;
            public string Text;
            public bool Overload;
            public long Until;
        }

        private readonly List<PartnerMark> _partnerMarks = new List<PartnerMark>();

        // Stable wire positions. The game's enum order may change across builds.
        private static readonly HitMargin[] WireMargins =
        {
            HitMargin.TooEarly, HitMargin.VeryEarly, HitMargin.EarlyPerfect, HitMargin.PerfectMinus,
            HitMargin.XPerfect, HitMargin.PerfectPlus, HitMargin.LatePerfect, HitMargin.VeryLate,
            HitMargin.TooLate, HitMargin.Multipress, HitMargin.FailMiss, HitMargin.FailOverload,
            HitMargin.Auto, HitMargin.OverPress
        };
        private static int WireGrade(HitMargin margin) => System.Array.IndexOf(WireMargins, margin);

        private void ReceivePartnerMark(int tile, int marginValue, int offsetMs)
        {
            if (!Owned || tile < 1 || tile > 10000000 || marginValue < 1 || marginValue >= WireMargins.Length) return;
            var margin = WireMargins[marginValue];
            bool overload = margin == HitMargin.Multipress || margin == HitMargin.FailOverload || margin == HitMargin.OverPress;
            // Several keys on one beat still occupy a single spot on screen.
            for (int i = _partnerMarks.Count - 1; i >= 0; i--)
                if (_partnerMarks[i].Tile == tile && _partnerMarks[i].Overload == overload)
                    _partnerMarks.RemoveAt(i);
            _partnerMarks.Add(new PartnerMark
            {
                Tile = tile,
                Text = overload ? "×" : MarkText(margin),
                Overload = overload,
                Until = Now() + 650
            });
            if (_partnerMarks.Count > 24) _partnerMarks.RemoveAt(0);
        }

        private void ResetPartnerMarks() => _partnerMarks.Clear();

        private void DrawPartnerMarks()
        {
            if (_partnerMarks.Count == 0) return;
            var c = ADOBase.controller;
            var floors = ADOBase.lm?.listFloors;
            var cam = scrCamera.instance?.camobj;
            if (c == null || c.paused || cam == null || floors == null) return;
            int current = c.playerOne?.currFloor?.seqID ?? -1;
            long now = Now();
            for (int i = _partnerMarks.Count - 1; i >= 0; i--)
            {
                var mark = _partnerMarks[i];
                if (now >= mark.Until) { _partnerMarks.RemoveAt(i); continue; }
                int index = mark.Tile;
                if (current < 0 || index < current - 1 || index > current + (mark.Overload ? 1 : 0))
                {
                    if (index < current - 1) _partnerMarks.RemoveAt(i);
                    continue;
                }
                if (index < 0 || index >= floors.Count || floors[index] == null) continue;
                Vector3 point = cam.WorldToScreenPoint(floors[index].transform.position);
                if (point.z <= 0) continue;
                float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 810f);
                if (scale <= 0) continue;
                float life = Mathf.Clamp01((mark.Until - now) / 650f);
                float x = point.x / scale, y = (Screen.height - point.y) / scale - (mark.Overload ? 13 : 53) - 14 * (1 - life);
                Color color = mark.Overload ? Dim : new Color(.72f, .75f, .79f, 1f);
                Color old = GUI.color;
                GUI.color = new Color(old.r, old.g, old.b, old.a * Mathf.Clamp01(life * 4));
                Label(new Rect(x - 58, y - 24, 116, 48), mark.Text, color, mark.Overload ? 30 : 20, TextAnchor.MiddleCenter);
                GUI.color = old;
            }
        }

        private static string MarkText(HitMargin margin)
        {
            // Use exactly the vocabulary of the active game translation.
            if (margin == HitMargin.PerfectMinus || margin == HitMargin.PerfectPlus) margin = HitMargin.XPerfect;
            string text = RDString.GetWithCheck("HitMargin." + margin, out bool found, null);
            return found ? text : "";
        }
    }
}
