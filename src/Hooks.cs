using System;
using ADOFAI;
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

        private static bool MenuInput => _self != null && _self._open && !Live;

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
        private static void PracticeStart(scrController __instance, ref int seqID)
        {
            if (!Owned || _self._room?.State != Phase.Loading || !_self._room.Practice ||
                !__instance.gameworld || !GCS.practiceMode) return;
            var r = _self._room;
            var floors = ADOBase.lm?.listFloors;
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
        private static bool StartTogether(ref bool __result)
        {
            var c = ADOBase.controller;
            if (_self == null || c == null || !c.gameworld || c.isCutscene || c.currentState != States.Start) return true;
            if (!Owned && !_self._open && _self._room?.State != Phase.Lobby) return true;
            __result = Owned && _self._room?.State == Phase.Playing && !_self._go;
            if (__result) _self._go = true;
            return false;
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
            return _self.Mine(__instance);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(scrMarginTracker), "AddHit")]
        private static void Judged(scrMarginTracker __instance, HitMargin hit)
        {
            if (!Live) return;
            var p = ADOBase.controller.playerOne;
            if (p.marginTracker != __instance || p.currFloor == null || !_self.Mine(p)) return;
            if (hit != HitMargin.VeryEarly && hit != HitMargin.EarlyPerfect && hit != HitMargin.PerfectMinus &&
                hit != HitMargin.XPerfect && hit != HitMargin.PerfectPlus && hit != HitMargin.LatePerfect && hit != HitMargin.VeryLate) return;
            if (p.currFloor.nextfloor != null && (p.currFloor.nextfloor.midSpin || p.currFloor.nextfloor.auto)) return;
            var orbit = p.planetarySystem;
            var planet = orbit.chosenPlanet;
            double rate = Math.PI * ADOBase.conductor.bpm * orbit.speed * ADOBase.conductor.song.pitch / 60000;
            double ms = (planet.cachedAngle - planet.targetExitAngle) * (orbit.isCW ? 1 : -1) / rate;
            if (double.IsNaN(ms) || Math.Abs(ms) > 10000) return;
            bool exact = hit == HitMargin.XPerfect || hit == HitMargin.PerfectMinus || hit == HitMargin.PerfectPlus;
            _self._room.Hit(p.currFloor.seqID + 1, (int)Math.Round(ms), exact);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(scrHitTextManager), "ShowHitText")]
        private static bool HidePredictedText()
        {
            return !Live || _self.Mine(ADOBase.controller.playerOne);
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
        [HarmonyPrefix, HarmonyPatch(typeof(scrController), "OnLandOnPortal")]
        private static bool FinishTogether(scrController __instance)
        {
            if (!Owned) return true;
            if (Live)
            {
                _self._room.Finish();
                // A practice portal can precede more playable tiles. Stop before the next miss.
                __instance.paused = true;
                __instance.audioPaused = true;
            }
            return false;
        }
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