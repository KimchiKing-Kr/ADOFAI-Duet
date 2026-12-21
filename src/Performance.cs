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
        private int _lastOverlap;
        private int _shownCheckpoint;
        private long _checkpointUntil;

        private void ResetRoundEffects()
        {
            _clearPlanet = null;
            _clearArgs = null;
            _partnerBeat = null;
            _shownCheckpoint = _lastOverlap = 0;
            _checkpointUntil = _resultsAt = 0;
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
            if (_room.Checkpoint > _shownCheckpoint)
            {
                _shownCheckpoint = _room.Checkpoint;
                if (_shownCheckpoint > _room.Resume) _checkpointUntil = Now() + 1350;
            }
            // Auto motion can bypass scrPlayer.Hit for a physical press.
            // Keep the last partner tile for presses just after that automatic landing.
            if (!Mine(player)) _partnerBeat = player.currFloor.nextfloor;
            if (RDInput.mainPress) NotePartnerTap(player);
        }

        private void NotePartnerTap(scrPlayer player)
        {
            var c = ADOBase.controller;
            if (!Live || _open || c.paused || c.currentState != States.PlayerControl ||
                player.planetarySystem?.chosenPlanet == null) return;
            var current = player.currFloor;
            var target = Mine(player) ? _partnerBeat : current.nextfloor;
            if (!Ordinary(target) || target.seqID <= _lastOverlap ||
                (target != current && target != current.nextfloor)) return;
            var floors = ADOBase.lm.listFloors;
            int tile = target.seqID;
            if (tile < 1 || tile >= floors.Count || !Ordinary(floors[tile - 1])) return;
            var conductor = ADOBase.conductor;
            double rate = conductor.song.pitch;
            double before = target.entryTime - floors[tile - 1].entryTime;
            double after = target.nextfloor == null ? before : target.nextfloor.entryTime - target.entryTime;
            double diff = conductor.songposition_minusi - target.entryTime;
            if (!Timing.SharedPress(diff, before, after, rate)) return;
            _lastOverlap = tile;
            _room.Overlap(tile);
        }

        private void DrawTurn(float width, float height)
        {
            var c = ADOBase.controller;
            if (!Live || c == null || c.paused || c.currentState != States.PlayerControl || Event.current.type != EventType.Repaint) return;
            if (Now() < _checkpointUntil)
                Label(new Rect(width * .5f - 190, height * .80f, 380, 34), "체크포인트  " + _shownCheckpoint, Gold, 20, TextAnchor.MiddleCenter);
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
            var color = _room.Red ? Red : Blue;
            if (!now)
            {
                Disk(x, y - 4, 6, Ink);
                Disk(x, y - 4, 4, color);
                return;
            }
            // A small open chevron leaves speed, direction and checkpoint icons visible.
            Segment(x - 11, y - 6, x, y + 1, Ink, 7);
            Segment(x, y + 1, x + 11, y - 6, Ink, 7);
            Segment(x - 9, y - 7, x, y, color, 3.5f);
            Segment(x, y, x + 11, y - 7, color, 3.5f);
        }
    }
}
