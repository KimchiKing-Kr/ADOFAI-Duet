// Just enough of the game, Unity and Steam to run Songs.cs for real, with files on disk.
#pragma warning disable CS0649
namespace Steamworks
{
    public static class SteamClient { public static bool IsValid = true; }
    public struct AppId { public uint Value; }
    public struct PublishedFileId { public ulong Value; public static implicit operator ulong(PublishedFileId id) => id.Value; }
    public static class SteamUGC
    {
        public static int Downloads;
        public static Action OnDownload;
        public static Task<bool> DownloadAsync(PublishedFileId id, Action<float> progress, int interval)
        {
            Downloads++;
            OnDownload?.Invoke();
            return Task.FromResult(true);
        }
    }
}
namespace Steamworks.Ugc
{
    // Reads live state on every call, like the real one.
    public struct Item
    {
        public sealed class State { public bool Installed, NeedsUpdate; public string Directory; }
        public static readonly Dictionary<ulong, State> Steam = [];
        public PublishedFileId Id;
        public AppId ConsumerApp => new AppId { Value = 977950 };
        public bool IsInstalled => Steam[Id].Installed;
        public bool NeedsUpdate => Steam[Id].NeedsUpdate;
        public bool IsDownloading => false;
        public bool IsDownloadPending => false;
        public string Directory => Steam[Id].Directory;
        public static Task<Item?> GetAsync(ulong id) => Task.FromResult<Item?>(new Item { Id = new PublishedFileId { Value = id } });
    }
}
namespace ADOFAI { internal static class Unused { } }
namespace ADOFAI.SteamIntegration { public static class SteamWorkshop { public static List<Steamworks.Ugc.Item> items = []; } }
namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; public static int frameCount; }
    public static class Mathf { public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max); }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene { public string name => "scnGame"; }
    public static class SceneManager { public static Scene GetActiveScene() => default; }
}
public enum WipeDirection { StartsFromRight }
public static class GCS
{
    public static bool practiceMode, wasInCalibration, useUnlockKeyLimiter, loadCustomFromBundle;
    public static int checkpointNum, savedCheckpointNum, customLevelIndex;
    public static string internalLevelName, customLevelId, sceneToLoad;
    public static string[] customLevelPaths;
}
public static class ADOBase
{
    public sealed class Audio { public void StopLoadingMP3File() { } }
    public sealed class Loader { public void LoadSceneWithTransition(WipeDirection direction) { } }
    public sealed class LevelData { public string song; }
    public sealed class CustomLevel { public LevelData levelData; }
    public static Audio audioManager = new();
    public static Loader loader = new();
    public static CustomLevel customLevel;
    public static string GetLocalizedLevelName(string id) => id;
}
public static class scrController { public static bool IsWorldAndLevelInternalLevel(string id) => true; }
public static class WorldData { public static HashSet<string> allWorlds = ["1"]; }
public static class RDUtils { public static bool CheckDLCLevelPlayable(string id) => true; }
