using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace Duet
{
    /// <summary>Keep duet runs from changing the solo profile or its achievements.</summary>
    [HarmonyPatch]
    internal static class SoloRecords
    {
        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets()
        {
            Type i = typeof(int), f = typeof(float), b = typeof(bool), s = typeof(string);
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetBestPercentAccuracy), new[] { i, f, b });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetBestPercentXAccuracy), new[] { i, f, b });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetBestXScore), new[] { i, i, b });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetBestSpeedTrial), new[] { i, f, b });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetWorldAttempts), new[] { i, i, b });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetWorldAttemptsWithoutNewBest), new[] { i, i, b });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetCustomWorldAttempts), new[] { s, i });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetCustomWorldCompletion), new[] { s, f });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetCustomWorldAccuracy), new[] { s, f });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetCustomWorldXAccuracy), new[] { s, f });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetCustomWorldSpeedTrial), new[] { s, f });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetCustomWorldMinDeaths), new[] { s, i });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetCustomWorldIsHighestPossibleAcc), new[] { s, b });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetCustomWorldBestXScore), new[] { s, i });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetLevelTutorialProgress), new[] { i, i });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetLevelTutorialProgress), new[] { s, i });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetMedalsForDLCLevel), new[] { s, typeof(int[]) });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetMedalsForDLCLevel), new[] { s, s });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SaveMaxLevel), new[] { i });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.SetOverallProgressStage), new[] { i });
            yield return AccessTools.PropertySetter(typeof(Persistence), nameof(Persistence.taroStoryProgress));
            yield return AccessTools.PropertySetter(typeof(Persistence), nameof(Persistence.taroEXProgress));
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.UnlockAchievementWithName), new[] { s });
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.GiveAchievements), Type.EmptyTypes);
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.GiveAchievementsAndSave), Type.EmptyTypes);
            yield return AccessTools.Method(typeof(scrMistakesManager), nameof(scrMistakesManager.SaveCheckpointProgress), new[] { b });
        }

        [HarmonyPrefix]
        private static bool Prefix() => !Plugin.Owned;
    }
}
