using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ADOFAI;
using ADOFAI.SteamIntegration;
using Steamworks;
using Steamworks.Ugc;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Duet
{
    /// <summary>Identifies the loaded level and prepares a host-selected level for playback.</summary>
    internal sealed class Songs
    {
        private const uint GameAppId = 977950;
        private Task<Item?> _lookup;
        private Task<bool> _download;
        private Item? _pendingItem;
        private string _requested, _file;
        // Items opened in this session. The game's list only has subscribed ones, so a shared level
        // would otherwise go back to Steam before every retry.
        private static readonly Dictionary<ulong, Item> Opened = new Dictionary<ulong, Item>();
        private string _localPath;
        private string _failure;
        private bool _loadWhenReady;
        private float _downloadDeadline;

        public string Status { get; private set; } = "";
        public bool Loading => _loadWhenReady;
        public bool Failed => _failure != null;
        public Action BeforeLoad { get; set; }

        /// <summary>Returns b:<official scene ID> or w:<Workshop ID>; menu and unsupported custom maps return null.</summary>
        public string Current()
        {
            // Screens ask for this several times per frame.
            if (_currentFrame == Time.frameCount) return _current;
            _currentFrame = Time.frameCount;
            return _current = Find();
        }
        private int _currentFrame = -1;
        private string _current;

        private static string Find()
        {
            string internalName = GCS.internalLevelName;
            if (IsOfficialId(internalName)) return "b:" + internalName;

            string scene = SceneManager.GetActiveScene().name;
            if (IsOfficialPlayable(scene))
                return "b:" + scene;

            if (ulong.TryParse(GCS.customLevelId, NumberStyles.None, CultureInfo.InvariantCulture, out ulong workshopId) && workshopId > 0)
                return "w:" + workshopId.ToString(CultureInfo.InvariantCulture);
            if (GCS.customLevelPaths != null)
                foreach (string path in GCS.customLevelPaths)
                    if (TryWorkshopIdFromPath(path, out workshopId)) return "w:" + workshopId.ToString(CultureInfo.InvariantCulture);
            return null;
        }

        /// <summary>Marks the open chart when a Workshop item holds several and this is not the main one.</summary>
        public string CurrentFile()
        {
            string key = Current();
            var paths = GCS.customLevelPaths;
            if (key == null || key[0] != 'w' || paths == null || paths.Length == 0) return null;
            string path = paths[Mathf.Clamp(GCS.customLevelIndex, 0, paths.Length - 1)];
            if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || !path.EndsWith(".adofai", StringComparison.OrdinalIgnoreCase)) return null;
            path = Path.GetFullPath(path);
            string main = FindLevelFile(Path.GetDirectoryName(path), null);
            return main == null || string.Equals(main, path, StringComparison.OrdinalIgnoreCase) ? null : LevelFile.Mark(Path.GetFileName(path));
        }

        public string Title()
        {
            string key = Current();
            if (key == null) return "";
            if (key.StartsWith("b:", StringComparison.Ordinal)) return ADOBase.GetLocalizedLevelName(key.Substring(2));
            var song = ADOBase.customLevel?.levelData?.song;
            return string.IsNullOrWhiteSpace(song) ? "창작마당 곡 " + key.Substring(2) : song;
        }

        /// <summary>Starts a request; Poll must run on Unity's main thread to finish and change scenes.</summary>
        public void Request(string key, string file = null)
        {
            Cancel();
            if (!TryParseKey(key, out bool official, out string id)) { Fail("지원하지 않는 곡입니다."); return; }
            _requested = key;
            _file = file;
            _loadWhenReady = true;
            _downloadDeadline = Time.realtimeSinceStartup + 120f;
            if (official)
            {
                if (!IsOfficialPlayable(id)) { Fail("잠금 해제되지 않았거나 사용할 수 없는 기본곡입니다."); return; }
                Status = "곡을 불러오는 중…";
                return;
            }
            ulong workshopId = ulong.Parse(id, CultureInfo.InvariantCulture);
            string directory = FindWorkshopDirectory(workshopId);
            if (directory != null)
            {
                _localPath = FindLevelFile(directory, _file);
                if (_localPath != null) { Status = "곡을 불러오는 중…"; return; }
                if (_file == null) { Fail("창작마당 곡 파일을 찾지 못했습니다."); return; }
            }
            if (!SteamClient.IsValid) { Fail("Steam 창작마당을 사용할 수 없습니다."); return; }
            _lookup = Item.GetAsync(workshopId);
            Status = "창작마당 곡 정보를 확인하는 중…";
        }

        public void Poll()
        {
            if (!_loadWhenReady || _failure != null) return;
            if (_requested.StartsWith("w:", StringComparison.Ordinal))
            {
                if (Time.realtimeSinceStartup >= _downloadDeadline) { Fail("창작마당 다운로드 시간이 초과되었습니다."); return; }
                if (_lookup != null)
                {
                    if (!_lookup.IsCompleted) return;
                    if (_lookup.IsFaulted) { Fail("Steam에서 곡 정보를 가져오지 못했습니다: " + _lookup.Exception?.GetBaseException().Message); return; }
                    if (_lookup.IsCanceled) { Fail("Steam 곡 정보 요청이 취소되었습니다."); return; }
                    Item? found = _lookup.Result;
                    _lookup = null;
                    if (!found.HasValue) { Fail("Steam 창작마당에서 곡을 찾지 못했습니다."); return; }
                    Item item = found.Value;
                    if (item.ConsumerApp.Value != GameAppId || (ulong)item.Id != ulong.Parse(_requested.Substring(2), CultureInfo.InvariantCulture)) { Fail("다른 게임용 창작마당 항목은 불러올 수 없습니다."); return; }
                    _pendingItem = item;
                    _download = SteamUGC.DownloadAsync(item.Id, null, 100);
                    Status = "Steam에서 창작마당 곡을 다운로드하는 중…";
                    return;
                }
                if (_download != null)
                {
                    if (!_download.IsCompleted) return;
                    if (_download.IsFaulted) { Fail("Steam 다운로드에 실패했습니다: " + _download.Exception?.GetBaseException().Message); return; }
                    if (_download.IsCanceled || !_download.Result) { Fail("Steam 다운로드가 완료되지 않았습니다."); return; }
                    _download = null;
                }
                if (_pendingItem.HasValue)
                {
                    Item item = _pendingItem.Value;
                    if (item.IsInstalled && !item.NeedsUpdate && !item.IsDownloading && !item.IsDownloadPending)
                    {
                        if (!IsSafeWorkshopDirectory(item.Directory, item.Id)) { Fail("Steam이 안전하지 않은 창작마당 경로를 반환했습니다."); return; }
                        _localPath = FindLevelFile(item.Directory, _file);
                        if (_localPath == null) { Fail("다운로드는 끝났지만 곡 파일을 찾지 못했습니다."); return; }
                        Opened[item.Id] = item;
                    }
                    else { Status = "Steam 창작마당 다운로드를 기다리는 중…"; return; }
                }
                if (_localPath == null) { Fail("창작마당 곡 경로를 확인하지 못했습니다."); return; }
            }
            try
            {
                Load(_requested, _localPath);
                _loadWhenReady = false;
                Status = "곡을 불러왔습니다.";
            }
            catch (Exception e) { Fail("곡을 불러오지 못했습니다: " + e.GetBaseException().Message); }
        }

        public void Cancel()
        {
            _requested = _file = null;
            _localPath = null;
            _lookup = null;
            _download = null;
            _pendingItem = null;
            _failure = null;
            _loadWhenReady = false;
            Status = "";
        }

        private void Load(string key, string path)
        {
            bool official = key.StartsWith("b:", StringComparison.Ordinal);
            string id = key.Substring(2);
            _currentFrame = -1;
            GCS.practiceMode = false;
            GCS.checkpointNum = 0;
            GCS.savedCheckpointNum = 0;
            GCS.wasInCalibration = false;
            GCS.useUnlockKeyLimiter = false;
            GCS.loadCustomFromBundle = false;
            GCS.customLevelIndex = 0;
            if (official)
            {
                bool inGameScene = scrController.IsWorldAndLevelInternalLevel(id);
                GCS.customLevelPaths = null;
                GCS.customLevelId = null;
                GCS.internalLevelName = inGameScene ? id : null;
                GCS.sceneToLoad = inGameScene ? "scnGame" : id;
            }
            else
            {
                if (path == null || !File.Exists(path)) throw new FileNotFoundException("Workshop level file is missing.");
                GCS.internalLevelName = null;
                GCS.customLevelPaths = new[] { path };
                GCS.customLevelId = id;
                GCS.sceneToLoad = "scnGame";
            }
            ADOBase.audioManager.StopLoadingMP3File();
            BeforeLoad?.Invoke();
            ADOBase.loader.LoadSceneWithTransition(WipeDirection.StartsFromRight);
        }

        private static bool IsOfficialPlayable(string id)
        {
            if (!IsOfficialId(id)) return false;
            string world = id.Substring(0, id.IndexOf('-', StringComparison.Ordinal));
            bool knownWorld = WorldData.allWorlds.Contains(world);
            if (!knownWorld || !RDUtils.CheckDLCLevelPlayable(id)) return false;

            // Internal tutorial stages are validated by the game's own level registry.
            if (scrController.IsWorldAndLevelInternalLevel(id)) return true;
            // Main stages are scenes named <world>-X; WorldData is the game's available-world list.
            return id.EndsWith("-X", StringComparison.Ordinal);
        }

        private static bool IsOfficialId(string id) => LevelFile.IsOfficialId(id);

        private static bool TryParseKey(string key, out bool official, out string id)
        {
            official = false;
            id = null;
            if (key == null || key.Length < 3 || key[1] != ':') return false;
            id = key.Substring(2);
            if (key[0] == 'b' && IsOfficialId(id)) { official = true; return true; }
            return key[0] == 'w' && ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out ulong value) && value > 0;
        }

        public static bool NeedsDownload(string key, string file = null)
        {
            if (!TryParseKey(key, out bool official, out string id) || official) return false;
            string directory = FindWorkshopDirectory(ulong.Parse(id, CultureInfo.InvariantCulture));
            // A chart the host has and we do not means our copy is older.
            return directory == null || (file != null && FindLevelFile(directory, file) == null);
        }

        private static string FindWorkshopDirectory(ulong id)
        {
            // Item reads its state from the local Steam client on every call, so an update is noticed.
            if (SteamClient.IsValid && Opened.TryGetValue(id, out Item opened) && ReadyDirectory(opened, id) is string known) return known;
            if (SteamWorkshop.items == null) return null;
            foreach (var item in SteamWorkshop.items)
            {
                if ((ulong)item.Id == id && ReadyDirectory(item, id) is string directory) return directory;
            }
            return null;
        }

        private static string ReadyDirectory(Item item, ulong id)
        {
            if (!item.IsInstalled || item.NeedsUpdate || item.IsDownloading || item.IsDownloadPending) return null;
            string directory = item.Directory;
            return IsSafeWorkshopDirectory(directory, id) && Directory.Exists(directory) ? directory : null;
        }

        private static bool TryWorkshopIdFromPath(string path, out ulong id)
        {
            id = 0;
            if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path)) return false;
            return LevelFile.TryWorkshopId(Path.GetFullPath(path), out id);
        }

        private static bool IsSafeWorkshopDirectory(string directory, ulong id)
        {
            if (string.IsNullOrEmpty(directory) || !Path.IsPathRooted(directory)) return false;
            string full = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string tail = Path.Combine("steamapps", "workshop", "content", GameAppId.ToString(CultureInfo.InvariantCulture), id.ToString(CultureInfo.InvariantCulture));
            return full.EndsWith(Path.DirectorySeparatorChar + tail, StringComparison.OrdinalIgnoreCase);
        }

        private static string FindLevelFile(string directory, string mark)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return null;
            if (mark != null)
            {
                foreach (string file in Directory.GetFiles(directory, "*.adofai", SearchOption.TopDirectoryOnly))
                    if (LevelFile.Mark(Path.GetFileName(file)) == mark) return file;
                return null;
            }
            string main = Path.Combine(directory, "main.adofai");
            if (File.Exists(main)) return main;
            foreach (string file in Directory.GetFiles(directory, "*.adofai", SearchOption.TopDirectoryOnly))
                if (!Path.GetFileName(file).StartsWith(".", StringComparison.Ordinal) && Path.GetFileNameWithoutExtension(file) != "backup") return file;
            return null;
        }

        private void Fail(string message)
        {
            _failure = message;
            _loadWhenReady = false;
            Status = message;
        }
    }
}
