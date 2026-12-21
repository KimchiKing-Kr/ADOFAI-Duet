using System;
using UnityEngine;
using ADOFAI;

namespace Duet
{
    public sealed partial class Plugin
    {
        private scrPlanet _clearPlanet;
        private string _clearArgs;
        private bool _showingClear;
        private scrFloor _partnerBeat;
        private PartnerPresses _presses;
        private int _damageTile, _damageCount;


        private void ResetRoundEffects()
        {
            _clearPlanet = null;
            _clearArgs = null;
            _partnerBeat = null;
            ResetPartnerMarks();
            _presses = default;
            _damageTile = _damageCount = 0;
            _resultsAt = 0;
        }

        private void ShowClear()
        {
            if (_clearPlanet == null || !_owned || _room.Practice) return;
            _showingClear = true;
            try
            {
                ADOBase.controller.OnLandOnPortal(_clearPlanet, Portal.EndOfLevel, _clearArgs);
            }
            finally
            {
                _showingClear = false;
                _clearPlanet = null;
            }
        }

        private static bool Ordinary(scrFloor f) =>
            f != null && !f.midSpin && !f.auto && !f.freeroam && f.holdLength <= 0;

        private void WatchTurn(scrPlayer player)
        {
            if (player?.currFloor == null || player.planetarySystem?.chosenPlanet == null) return;
            // Auto motion can bypass scrPlayer.Hit for a physical press.
            // Keep the last partner tile for presses just after that automatic landing.
            if (!Mine(player)) _partnerBeat = player.currFloor.nextfloor;
            int pressed = RDInput.mainPressCount;
            if (pressed > 0) NotePartnerTap(player, pressed, false);
        }

        // True only when this press belongs unambiguously to the partner's beat.
        private bool NotePartnerTap(scrPlayer player, int polled, bool fromHit)
        {
            var c = ADOBase.controller;
            if (!Live || _open || c.paused || _room.Paused || c.currentState != States.PlayerControl ||
                player.planetarySystem?.chosenPlanet == null) return false;
            var current = player.currFloor;
            bool afterLanding = Mine(player);
            var target = afterLanding ? _partnerBeat : current.nextfloor;
            if (!Ordinary(target) || (afterLanding && target != current)) return false;
            var floors = ADOBase.lm.listFloors;
            int tile = target.seqID;
            if (tile < 1 || tile >= floors.Count || !Ordinary(floors[tile - 1])) return false;
            var conductor = ADOBase.conductor;
            float pitch = conductor.song.pitch;
            double before = target.entryTime - floors[tile - 1].entryTime;
            double after = target.nextfloor == null ? before : target.nextfloor.entryTime - target.entryTime;
            double diff = conductor.songposition_minusi - target.entryTime;
            if (!Timing.SharedPress(diff, before, after, pitch)) return false;
            if (afterLanding)
            {
                // The pivot has just changed. Keep playable early hits on the next note.
                if (!Ordinary(target.nextfloor) || target.checkIsPortal ||
                    scrMisc.GetHitMarginInSec(GCS.difficulty, diff - after,
                        (float)(conductor.bpm * player.planetarySystem.speed), pitch, 1) != HitMargin.TooEarly)
                    return false;
            }
            int total = _presses.Observe(tile, Time.frameCount, polled, fromHit);
            if (total == 0) return true;
            _room.Overlap(tile, total);
            if (_damageTile != tile) { _damageTile = tile; _damageCount = 0; }
            // Native damage owns both the overload threshold and its per-frame recovery.
            while (_damageCount < total && Live)
            {
                _damageCount++;
                _room.Overpress(tile, WireGrade(HitMargin.OverPress));
                if (!player.OnDamage(false, false, false, HitMargin.OverPress)) continue;
                _room.Overload(tile);
                if (!_room.NoFail)
                {
                    _killed = true;
                    player.Die(true, false, null, false);
                    break;
                }
            }
            return true;
        }

        private void DrawTurn(float width, float height)
        {
            var c = ADOBase.controller;
            if (!Live || c == null || c.paused || _room.Paused ||
                (c.currentState != States.PlayerControl && c.currentState != States.Countdown)) return;
            var player = c.playerOne;
            if (player?.currFloor == null || player.planetarySystem?.chosenPlanet == null) return;
            var next = player.currFloor.nextfloor;
            var cam = scrCamera.instance?.camobj;
            if (cam == null || !Ordinary(next)) return;
            // On a normal two-planet sequence, show my upcoming tile one beat early.
            bool now = Mine(player);
            if (!now)
            {
                var pivot = player.planetarySystem.chosenPlanet;
                if (pivot.next?.next != pivot || !Ordinary(next.nextfloor) || next.checkIsPortal) return;
                next = next.nextfloor;
            }
            var point = cam.WorldToViewportPoint(next.transform.position);
            if (point.z <= 0 || point.x < 0 || point.x > 1 || point.y < 0 || point.y > 1) return;
            float x = point.x * width, y = (1f - point.y) * height;
            float offset = Mathf.Clamp(height / Mathf.Max(1f, cam.orthographicSize) * .32f, 16f, 64f);
            y -= offset;
            var color = Readable(PlanetTint(_room.Red));
            if (!now)
            {
                Disk(x, y - 5, 10, Ink);
                Disk(x, y - 5, 8, color);
                Disk(x, y - 5, 4, Ink);
                return;
            }
            // A small open chevron leaves speed, direction and checkpoint icons visible.
            Segment(x - 11, y - 6, x, y + 1, Ink, 7);
            Segment(x, y + 1, x + 11, y - 6, Ink, 7);
            Segment(x - 11, y - 7, x, y, color, 3.5f);
            Segment(x, y, x + 11, y - 7, color, 3.5f);
        }
    }
}
