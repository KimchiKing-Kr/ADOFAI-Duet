// Reference declarations of the game members the plugin uses. No game code: every body is empty and is
// never run. Shapes match the real assembly exactly, so the plugin built against this file is the same
// as one built against the game. Check it against an installed game with: dotnet run --project tests -- --game
#pragma warning disable CS0649, CS0067
using System.Collections.Generic;
using UnityEngine;

// Enum numbers are compiled into the plugin. A wrong one builds fine and misbehaves in play.
public enum States { Start = 1, Countdown = 2, PlayerControl = 4, Fail = 5, Fail2 = 6 }
public enum Portal { EndOfLevel = 1 }
public enum WipeDirection { StartsFromRight = 1 }
public enum Difficulty { }
public enum HitMarginLimit { }
public enum HitMargin { TooEarly, VeryEarly, EarlyPerfect, PerfectMinus, XPerfect, PerfectPlus, LatePerfect, VeryLate, TooLate, Multipress, FailMiss, FailOverload, Auto, OverPress, FailedFloor = 15 }
public enum PlanetColorPreset { DefaultRed, CoopRed, DefaultBlue, CoopBlue, Orange, CoopOrange, LightBlue, Green, Grass, Jungle, Vine, CoopGreen, Pink, PastelPink, TransPink, CoopPink, Purple, Violet, NBPurple, CoopPurple, PastelBlue, TransBlue, CoopCyan, Cyan, Aqua, Teal, Black, White, Gold, Rainbow, Crimson, Maroon, CoopYellow, NBYellow, Stone, Rust, Metal, Overseer, Jester, Custom }
public struct AnyKeyCode { }

public static class GCNS { public static string sceneLevelSelect => null; }
public static class GCS
{
    public static bool practiceMode, wasInCalibration, useUnlockKeyLimiter, loadCustomFromBundle, speedTrialMode, useNoFail;
    public static int savedCheckpointNum, customLevelIndex, practiceLength;
    public static int checkpointNum { get; set; }
    public static string internalLevelName, customLevelId, sceneToLoad;
    public static string[] customLevelPaths;
    public static float practiceSpeed, nextSpeedRun, currentSpeedTrial;
    public static Difficulty difficulty;
    public static HitMarginLimit hitMarginLimit;
}
public static class RDC { public static bool auto { get; set; } public static bool useOldAuto { get; set; } }
public class AudioManager : MonoBehaviour { public void StopLoadingMP3File() { } }
public class scrLoader : MonoBehaviour { public void LoadSceneWithTransition(WipeDirection direction, string scene = null) { } }
namespace ADOFAI { public class LevelData { public string song => null; } }
namespace ADOFAI.SteamIntegration { public static class SteamWorkshop { public static IEnumerable<Steamworks.Ugc.Item> items => null; } }
public class ADOBase : MonoBehaviour
{
    public static scrController controller => null;
    public static scrLevelMaker lm => null;
    public static scrConductor conductor => null;
    public static AudioManager audioManager => null;
    public static scrLoader loader => null;
    public static scnGame customLevel => null;
    public static string GetLocalizedLevelName(string id) => null;
}
public class scnGame : ADOBase { public ADOFAI.LevelData levelData; }
public class scrLevelMaker : ADOBase { public List<scrFloor> listFloors; }
public class scrConductor : ADOBase { public float bpm; public AudioSource song; public double songposition_minusi => 0; }
public class scrFloor : ADOBase
{
    public int seqID, holdLength, numPlanets;
    public bool midSpin, auto, freeroam;
    public bool checkIsPortal => false;
    public double entryTime;
    public scrFloor nextfloor;
}
public struct PlanetColor { public PlanetColorPreset preset; public Color ToRealColor() => default; }
public class PlanetSprite : MonoBehaviour { public Texture sprite => null; }
public class PlanetRenderer : MonoBehaviour
{
    public static float rainbowHue => 0;
    public PlanetSprite sprite;
    public PlanetColor planetColor => default;
    public bool rainbow => false;
    public Color GetPlanetColor() => default;
}
public class scrPlanet : ADOBase
{
    public scrPlanet next, other;
    public bool isRed;
    public double cachedAngle;
    public double targetExitAngle => 0;
    public PlanetRenderer planetRenderer;
}
public class PlanetarySystem : MonoBehaviour { public scrPlanet chosenPlanet, planetRed, planetBlue; public double speed; public bool isCW; }
public class scrMarginTracker { public void AddHit(HitMargin hit) { } }
public class scrPlayer : ADOBase
{
    public scrFloor currFloor => null;
    public PlanetarySystem planetarySystem;
    public scrMarginTracker marginTracker => null;
    public bool OnDamage(bool multipress, bool applyMultipressDamage, bool failbar, HitMargin hit) => true;
    public void Die(bool a, bool b, string reason, bool c) { }
}
public class scrController : ADOBase
{
    public bool gameworld, isCutscene, noFail, exitingToMainMenu;
    public bool paused { get; set; }
    public bool audioPaused { get; set; }
    public States currentState;
    public scrPlayer playerOne => null;
    public bool TogglePauseGame() => true;
    public void OnLandOnPortal(scrPlanet planet, Portal destination, string arguments) { }
    public static bool IsWorldAndLevelInternalLevel(string id) => true;
}
public class scrPlayerManager : ADOBase { public static void SetPlayerCount(int count) { } }
public class scrHitTextManager : ADOBase { }
public class scnLevelSelect : ADOBase { }
public class scrMistakesManager { public void SaveCheckpointProgress(bool force) { } }
public class ffxCheckpoint : MonoBehaviour { public int checkpointTileOffset; }
public class scrCamera : ADOBase { public static scrCamera instance => null; public Camera camobj; }
public static class scrMisc { public static HitMargin GetHitMarginInSec(Difficulty difficulty, double seconds, float a, float b, double c) => 0; }
public static class RDInput { public static int mainPressCount => 0; }
public static class RDUtils { public static bool CheckDLCLevelPlayable(string id) => true; }
public static class WorldData { public static string[] allWorlds => null; }
public class FontData { public Font font; }
public static class RDString
{
    public static SystemLanguage language;
    public static bool initialized;
    public static FontData GetFontDataForLanguage(SystemLanguage language) => null;
    public static string GetWithCheck(string key, out bool exists, Dictionary<string, object> parameters = null) { exists = false; return null; }
}
// The plugin looks these up by name and checks their parameters while the game runs.
public static class Persistence
{
    public static void SetBestPercentAccuracy() { }
    public static void SetBestPercentXAccuracy() { }
    public static void SetBestXScore() { }
    public static void SetBestSpeedTrial() { }
    public static void SetWorldAttempts() { }
    public static void SetWorldAttemptsWithoutNewBest() { }
    public static void SetCustomWorldAttempts() { }
    public static void SetCustomWorldCompletion() { }
    public static void SetCustomWorldAccuracy() { }
    public static void SetCustomWorldXAccuracy() { }
    public static void SetCustomWorldSpeedTrial() { }
    public static void SetCustomWorldMinDeaths() { }
    public static void SetCustomWorldIsHighestPossibleAcc() { }
    public static void SetCustomWorldBestXScore() { }
    public static void SetLevelTutorialProgress() { }
    public static void SetMedalsForDLCLevel() { }
    public static void SaveMaxLevel() { }
    public static void SetOverallProgressStage() { }
    public static void UnlockAchievementWithName() { }
    public static void GiveAchievements() { }
    public static void GiveAchievementsAndSave() { }
    public static int taroStoryProgress { get; set; }
    public static int taroEXProgress { get; set; }
}
