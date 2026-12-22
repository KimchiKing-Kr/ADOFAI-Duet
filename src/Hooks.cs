using System;
using ADOFAI;
using UnityEngine;
using HarmonyLib;

namespace Duet
{
    [HarmonyPatch]
    public sealed partial class Plugin
    {
        internal static bool Owned => _self != null && _self._owned;
        private static bool Live => Owned && _self._room?.State == Phase.Playing && _self._go;
        private bool Mine(scrPlayer player)
        {
            var pivot = player.planetarySystem.chosenPlanet;
            var landing = pivot.next ?? pivot.other;
            return landing.isRed == _room.Red;
        }

        private static bool MenuInput => _self != null && !Live && (_self._open || (Owned &&
            (_self._room?.State == Phase.Won || _self._room?.State == Phase.Waiting ||
             _self._room?.State == Phase.Error || _self._room?.State == Phase.Lost)));

        [HarmonyPrefix, HarmonyPatch(typeof(RDInput), "GetState")]
        private static bool MenuState(ref bool __result)
        {
            if (!MenuInput) return true;
            __result = false;
            return false;
        }
        [HarmonyPrefix, HarmonyPatch(typeof(RDInput), "GetMain")]
        private static bool MenuKey(ref int __result)
        {
            if (!MenuInput) return true;
            __result = 0;
            return false;
        }
        [HarmonyPrefix, HarmonyPatch(typeof(RDInput), "GetStateKeys")]
        private static bool MenuKeys(System.Collections.Generic.List<AnyKeyCode> keys)
        {
            if (!MenuInput) return true;
            keys.Clear();
            return false;
        }
        [HarmonyPrefix, HarmonyPatch(typeof(scnLevelSelect), "JumpAndWipeWithKey")]
        private static bool MenuJump() => !MenuInput;

        [HarmonyPrefix, HarmonyPatch(typeof(scrController), "WaitForStartCo")]
        private static void ChooseStart(scrController __instance, ref int seqID)
        {
            if (!Owned || _self._room?.State != Phase.Loading || !__instance.gameworld) return;
            var r = _self._room;
            __instance.noFail = r.NoFail;
            var floors = ADOBase.lm?.listFloors;
            if (!r.Practice)
            {
                if (r.Resume == 0)
                {
                    GCS.checkpointNum = seqID = 0;
                    return;
                }
                if (floors == null || r.Resume >= floors.Count - 1 || floors[r.Resume].freeroam || floors[r.Resume].midSpin)
                {
                    r.Abort("체크포인트에서 다시 시작할 수 없어요.");
                    return;
                }
                GCS.checkpointNum = seqID = r.Resume;
                return;
            }
            if (!GCS.practiceMode) return;
            if (floors == null || r.PracticeEnd >= floors.Count)
            {
                r.Abort("연습 구간이 곡의 길이를 벗어났어요.");
                return;
            }
            int pivot = r.PracticeFirst - 1;
            if (floors[pivot].freeroam || floors[pivot].midSpin ||
                floors[r.PracticeEnd].freeroam || floors[r.PracticeEnd].midSpin)
            {
                r.Abort("일반 타일에서 연습을 시작하고 끝내 주세요.");
                return;
            }
            seqID = pivot;
            GCS.checkpointNum = pivot;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(scrPlayerManager), "AnyValidInputWasTriggered")]
        private static bool StartTogether(ref bool __result, out bool __state)
        {
            __state = false;
            var c = ADOBase.controller;
            if (_self == null || c == null || !c.gameworld || c.isCutscene || c.currentState != States.Start) return true;
            if (!Owned && !_self._open)
            {
                if (!_self._rooms.Active && _self._room == null) return true;
                if (_self._room != null && _self._room.State != Phase.Lobby)
                {
                    __result = false;
                    return false;
                }
                // Observe the original key binding, but consume it until both clocks agree.
                __state = true;
                return true;
            }
            var r = _self._room;
            if (Owned && r?.State == Phase.Countdown)
            {
                HoldForEdge(r);
                if (r.UntilEdge <= 0) r.Tick();
            }
            __result = Owned && r?.State == Phase.Playing && !_self._go;
            if (__result) _self._go = true;
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(scrPlayerManager), "AnyValidInputWasTriggered")]
        private static void StartRequest(bool __state, ref bool __result)
        {
            if (!__state || !__result) return;
            __result = false;
            if (_self != null && !_self._open && !Input.GetKey(KeyCode.F8) && _self.Now() >= _self._inputAfter)
                _self.BeginSelected();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(scrPlayer), "get_auto")]
        private static void PartnerMotion(scrPlayer __instance, ref bool __result)
        {
            if (!Live || __instance.currFloor == null || __instance.planetarySystem?.chosenPlanet == null) return;
            if (__instance == ADOBase.controller.playerOne) __result = !_self.Mine(__instance);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(scrPlayer), "Hit")]
        private static bool FilterInput(scrPlayer __instance, bool isAuto)
        {
            if (!Live || isAuto || __instance != ADOBase.controller.playerOne || __instance.currFloor == null) return true;
            if (_self.NotePartnerTap(__instance, RDInput.mainPressCount, true)) return false;
            return _self.Mine(__instance);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(scrMarginTracker), "AddHit")]
        private static void Judged(scrMarginTracker __instance, HitMargin hit)
        {
            if (!Live) return;
            var p = ADOBase.controller.playerOne;
            if (p.marginTracker != __instance || p.currFloor == null || !_self.Mine(p)) return;
            if (hit == HitMargin.Multipress || hit == HitMargin.FailOverload || hit == HitMargin.OverPress)
                _self._room.Overpress(p.currFloor.seqID + 1, WireGrade(hit));
            if (_self._room.NoFail && (hit == HitMargin.FailMiss || hit == HitMargin.FailOverload ||
                hit == HitMargin.FailedFloor))
            {
                _self._room.Miss(p.currFloor.seqID + 1);
                return;
            }
            if (hit != HitMargin.VeryEarly && hit != HitMargin.EarlyPerfect && hit != HitMargin.PerfectMinus &&
                hit != HitMargin.XPerfect && hit != HitMargin.PerfectPlus && hit != HitMargin.LatePerfect && hit != HitMargin.VeryLate) return;
            if (p.currFloor.nextfloor != null && (p.currFloor.nextfloor.midSpin || p.currFloor.nextfloor.auto)) return;
            var orbit = p.planetarySystem;
            var planet = orbit.chosenPlanet;
            double rate = Math.PI * ADOBase.conductor.bpm * orbit.speed * ADOBase.conductor.song.pitch / 60000;
            double ms = (planet.cachedAngle - planet.targetExitAngle) * (orbit.isCW ? 1 : -1) / rate;
            if (double.IsNaN(ms) || Math.Abs(ms) > 10000) return;
            bool exact = hit == HitMargin.XPerfect || hit == HitMargin.PerfectMinus || hit == HitMargin.PerfectPlus;
            _self._room.JudgeFine(p.currFloor.seqID + 1, (long)Math.Round(ms * 1000), exact, WireGrade(hit));
        }

        [HarmonyPrefix, HarmonyPatch(typeof(scrHitTextManager), "ShowHitText")]
        private static bool HidePredictedText()
        {
            return !Live || _self.Mine(ADOBase.controller.playerOne);
        }

        // Keep native playback frozen until the shared pause duration has elapsed.
        [HarmonyPrefix, HarmonyPatch(typeof(scrController), "TogglePauseGame")]
        private static bool ScheduleResume(scrController __instance, ref bool __result)
        {
            if (!Live || _self._enforcedPause || !__instance.paused || !_self._room.Paused || !_self._room.TimedPause)
                return true;
            _self._room.Pause(false);
            __result = true;
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(scrController), "TogglePauseGame")]
        private static void Paused(scrController __instance)
        {
            if (Live && !_self._enforcedPause) _self._room.Pause(__instance.paused);
        }
        [HarmonyPrefix, HarmonyPatch(typeof(scrController), "FailAction")]
        private static void Died()
        {
            if (Live) _self.Fail();
        }
        [HarmonyPostfix, HarmonyPatch(typeof(ffxCheckpoint), "StartEffect")]
        private static void Reached(ffxCheckpoint __instance)
        {
            if (!Live || _self._room.Practice || ADOBase.controller.currentState != States.PlayerControl) return;
            // Effects run just before currFloor is updated. Speed trials can leave the native save at zero.
            var floor = __instance.GetComponentInParent<scrFloor>();
            if (floor == null || floor.nextfloor == null) return;
            int tile = floor.seqID;
            int pivot = GCS.checkpointNum;
            if (pivot <= _self._room.Checkpoint || pivot <= _self._room.Resume || pivot > tile)
                pivot = (int)Math.Max(0, tile - Math.Abs((long)__instance.checkpointTileOffset));
            if (pivot > _self._room.Resume) _self._room.CheckpointReached(pivot);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(scrController), "OnLandOnPortal")]
        private static bool FinishTogether(scrController __instance, scrPlanet planetThatWon,
            Portal portalDestination, string portalArguments)
        {
            if (!Owned || _self._showingClear) return true;
            if (!Live) return false;
            var r = _self._room;
            if (r.Practice)
            {
                // Mid-song practice portals must stop before the next playable tile.
                __instance.paused = __instance.audioPaused = true;
            }
            else
            {
                // Let the song continue. Only enter the native end sequence after both finish.
                _self._clearPlanet = planetThatWon;
                _self._clearArgs = portalArguments;
            }
            r.Finish();
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(scrController), "PortalTravelAction")]
        private static bool StayTogether() => !Owned || _self._leaving;

        [HarmonyPrefix, HarmonyPatch(typeof(scrController), "SaveProgress")]
        private static bool Save() => !Owned;
        [HarmonyPrefix, HarmonyPatch(typeof(scrMistakesManager), "LoadCheckpointProgress")]
        private static bool Checkpoint() => !Owned;
        [HarmonyPrefix, HarmonyPatch(typeof(Persistence), "DeleteSavedProgress")]
        private static bool Delete() => !Owned;
        [HarmonyPrefix, HarmonyPatch(typeof(Persistence), "IncrementWorldAttempts")]
        private static bool Attempts() => !Owned;
        [HarmonyPrefix, HarmonyPatch(typeof(Persistence), "IncrementWorldAttemptsWithoutNewBest")]
        private static bool Best() => !Owned;
        [HarmonyPrefix, HarmonyPatch(typeof(Persistence), "IncrementCustomWorldAttempts")]
        private static bool CustomAttempts() => !Owned;
    }
}
