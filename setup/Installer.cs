using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace DuetSetup
{
    internal static class Installer
    {
        private const string GameExe = "A Dance of Fire and Ice.exe";
        private const string PlayUrl = "steam://rungameid/977950";
        private const string AppManifest = "appmanifest_977950.acf";
        private const string PluginPrefix = "plugin:Duet.dll:";
        private const string OwnershipFile = ".duet-setup-owned";
        private static readonly string[] LoaderFiles = { "winhttp.dll", "doorstop_config.ini", ".doorstop_version" };
        private static readonly string[] BepInExFiles = {
            "core/0Harmony.dll", "core/0Harmony.xml", "core/0Harmony20.dll", "core/BepInEx.dll",
            "core/BepInEx.Harmony.dll", "core/BepInEx.Harmony.xml", "core/BepInEx.Preloader.dll", "core/BepInEx.Preloader.xml",
            "core/HarmonyXInterop.dll", "core/Mono.Cecil.dll", "core/Mono.Cecil.Mdb.dll", "core/Mono.Cecil.Pdb.dll",
            "core/Mono.Cecil.Rocks.dll", "core/MonoMod.RuntimeDetour.dll", "core/MonoMod.RuntimeDetour.xml",
            "core/MonoMod.Utils.dll", "core/MonoMod.Utils.xml"
        };

        // SHA-256 of every released Duet.dll. Add the last release here when making a new one.
        // A missing entry is safe: that file is kept instead of deleted.
        private static readonly string[] ReleasedPlugins = {
            "74791B05540D88FBEBA476207028C3F6ABD80210C76DD699E05965D08799B8EF", // 0.1.0
            "7E789BF2C3B6AED09C1C4A966035896557DE2E8C545C1E35A2AC0F29F0E25D46", // 0.2.0
            "63B9001DD1792A74D434A46F01C3712BA084210E59A5153BD37A97D81DCF0021", // 0.3.0
            "416556B13F3C4681D2F1B213AC73784BA600326D14C336E4EA4881DE14834C4B", // 0.4.0
            "AA84F446AF8F600BB1CAB84FF9D93E22B578651F89C9AF8D19A9791C8C7CAE6D", // 0.5.0
            "91D6751272CAD530D07262995464160B34BB15C3DB8FE110E699E9A26A164440", // 0.6.0
            "23B18004335BC836F6E7156F5E9F2F60EF9EE02E473861F78C6E1BD16464D79B", // 0.6.1
            "C617698954A6D2193DFE0287DDDC77DA4D25E765852A888B04B6033ADDE0B5B6"  // 0.7.0
        };

        [STAThread]
        private static int Main(string[] args)
        {
#if FIXTURE
            if ((args.Length == 2 || args.Length == 3) && args[0] == "--game") return TestMode(args[1], args.Length == 3 ? args[2] : "roundtrip");
#endif
            if (args.Length != 0) return 2;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(null));
            return 0;
        }

#if FIXTURE
        private static int TestMode(string gameRoot, string operation)
        {
            try
            {
                string testRoot = Path.GetFullPath(gameRoot);
                string fixtureBase = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures")) + Path.DirectorySeparatorChar;
                if (!testRoot.StartsWith(fixtureBase, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("--game은 설치 도구 옆 fixtures 안의 임시 시험 폴더에서만 사용할 수 있습니다.");
                if (operation == "roundtrip")
                {
                    Install(gameRoot);
                    Console.WriteLine(Uninstall(gameRoot));
                    Console.WriteLine("PASS: installed and removed only unchanged fixture files");
                }
                else if (operation == "--install") { Console.WriteLine("PASS: fixture installed " + Install(gameRoot)); }
                else if (operation == "--show") { Application.EnableVisualStyles(); Application.Run(new MainForm(gameRoot)); }
                else if (operation == "--state") { Version version; string problem; Found found = Inspect(gameRoot, out version, out problem); Console.WriteLine(found + " " + version); }
                else if (operation == "--uninstall") { Console.WriteLine(Uninstall(gameRoot)); }
                else throw new InvalidOperationException("시험 작업을 알 수 없습니다.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }

#endif
        // Everything to install travels inside this program, so there is nothing to unzip or misplace.
        private static byte[] Bundled(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null) throw new InvalidOperationException("설치 도구에 빠진 파일이 있습니다. 다시 받아 주세요: " + name);
                using (MemoryStream copy = new MemoryStream()) { stream.CopyTo(copy); return copy.ToArray(); }
            }
        }
        private static string LoaderSource(string name) { return "loader/" + name; }
        private static string CoreSource(string name) { return "loader/BepInEx/" + name; }
        private const string PluginSource = "payload/Duet.dll";
        private const string NoticePrefix = "notices/";
        private static IEnumerable<string> Notices()
        {
            foreach (string name in Assembly.GetExecutingAssembly().GetManifestResourceNames())
                if (name.StartsWith(NoticePrefix, StringComparison.Ordinal)) yield return name;
        }

        private static string Combine(string root, params string[] parts)
        {
            foreach (string part in parts) root = Path.Combine(root, part.Replace('/', Path.DirectorySeparatorChar));
            return root;
        }
        // The installer keeps the plugin in its own folder. Copying the ZIP by hand puts it one level up.
        private static string ToolPlugin(string root) { return Combine(root, "BepInEx/plugins/Duet/Duet.dll"); }
        private static string CopiedPlugin(string root) { return Combine(root, "BepInEx/plugins/Duet.dll"); }

        /// <summary>Reads the version from the BepInPlugin attribute without loading the file. Null means it is not Duet.</summary>
        private static Version DuetVersion(byte[] dll)
        {
            // The attribute stores each string after its length. The name is always "Duet".
            Match match = Regex.Match(Encoding.GetEncoding(28591).GetString(dll), @"\x04Duet[\x05-\x0B]([0-9]+\.[0-9]+\.[0-9]+)");
            return match.Success ? new Version(match.Groups[1].Value) : null;
        }
        private static Version InstalledVersion(string path) { return File.Exists(path) ? DuetVersion(File.ReadAllBytes(path)) : null; }

        /// <summary>True only for a file this tool installed or a release shipped. A readable version proves nothing: an edited file keeps it.</summary>
        private static bool IsReplaceable(string path, List<string> owned)
        {
            string hash = Hash(path);
            return owned.Contains(PluginPrefix + hash) || hash == Hash(Bundled(PluginSource)) || Array.IndexOf(ReleasedPlugins, hash) >= 0;
        }

        // Outside plugins, so the loader never starts it. The hash in the name keeps different edits apart.
        private static void BackUp(string root, string path)
        {
            byte[] content = File.ReadAllBytes(path);
            Write(Combine(root, "BepInEx/Duet-Backup", "Duet-" + Hash(content).Substring(0, 16) + ".dll"), content);
        }

        internal enum Found { NoGame, Blocked, None, Older, Same, Newer }

        // Without these BepInEx 5 does not start. Other versions may lack some of the remaining files.
        private static readonly string[] LoaderNeeds = {
            "winhttp.dll", "doorstop_config.ini", "BepInEx/core/BepInEx.dll", "BepInEx/core/BepInEx.Preloader.dll", "BepInEx/core/0Harmony.dll"
        };

        /// <summary>Why this tool cannot give the game a working loader, or null. It never repairs a loader it did not install.</summary>
        private static string LoaderProblem(string root, List<string> owned)
        {
            if (HasLoaderOwnership(owned)) return null;
            if (!File.Exists(Combine(root, "BepInEx/core/BepInEx.dll")))
            {
                // BepInEx leaves logs, caches and config after removal. Those are fine.
                string core = Combine(root, "BepInEx/core");
                bool foreign = (Directory.Exists(core) && Directory.GetFiles(core).Length != 0) || HasOtherPlugins(root);
                foreach (string name in LoaderFiles) foreign |= File.Exists(Path.Combine(root, name));
                return foreign ? "다른 모드 로더가 있어 설치할 수 없습니다.\r\n아무 파일도 바꾸지 않았습니다.\r\nNeoUMM을 쓴다면 Duet-BepInEx.zip을 NeoUMM에 끌어 놓으세요." : null;
            }
            foreach (string name in LoaderNeeds)
                if (!File.Exists(Combine(root, name)))
                    return "BepInEx에 빠진 파일이 있습니다: " + name + "\r\nBepInEx를 설치한 방법으로 다시 설치해 주세요.\r\n아무 파일도 바꾸지 않았습니다.";
            return null;
        }

        private static bool LoaderComplete(string root, List<string> owned)
        {
            if (!HasLoaderOwnership(owned)) return File.Exists(Combine(root, "BepInEx/core/BepInEx.dll")) && LoaderProblem(root, owned) == null;
            // Installing again restores every one of these.
            foreach (string name in LoaderFiles) if (!File.Exists(Path.Combine(root, name))) return false;
            foreach (string name in BepInExFiles) if (!File.Exists(Combine(root, "BepInEx", name))) return false;
            return true;
        }

        /// <summary>What is installed now. Changes nothing. Install stops for the same loader problem that is reported here.</summary>
        private static Found Inspect(string input, out Version version, out string problem)
        {
            version = null; problem = null;
            string root;
            try { root = ValidateGame(input); } catch { return Found.NoGame; }
            string tool = ToolPlugin(root), copied = CopiedPlugin(root);
            Version first = InstalledVersion(tool), second = InstalledVersion(copied);
            version = first == null || (second != null && second > first) ? second : first;
            List<string> owned;
            try { owned = ReadOwnership(Path.Combine(root, OwnershipFile)); }
            catch (InvalidOperationException ex) { problem = ex.Message; return Found.Blocked; }
            problem = LoaderProblem(root, owned);
            if (problem != null) return Found.Blocked;
            if (version == null) return Found.None;
            Version ours = DuetVersion(Bundled(PluginSource));
            if (version > ours) return Found.Newer;
            bool single = File.Exists(tool) != File.Exists(copied);
            return LoaderComplete(root, owned) && single && IsSame(File.Exists(tool) ? tool : copied, PluginSource) ? Found.Same : Found.Older;
        }

        private static string ValidateGame(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) throw new InvalidOperationException("게임 폴더를 선택해 주세요.");
            string root = Path.GetFullPath(input);
            if (!File.Exists(Path.Combine(root, GameExe)) || !Directory.Exists(Path.Combine(root, "A Dance of Fire and Ice_Data")))
                throw new InvalidOperationException("A Dance of Fire and Ice 설치 폴더가 아닙니다.");
            return root;
        }

        private static string Install(string input)
        {
            string root = ValidateGame(input);
            if (IsGameRunning(root)) throw new InvalidOperationException("게임이 실행 중입니다. 게임을 종료한 뒤 다시 눌러 주세요.");
            string bepinex = Path.Combine(root, "BepInEx");
            string plugin = ToolPlugin(root), copied = CopiedPlugin(root);
            string ownership = Path.Combine(root, OwnershipFile);
            List<string> owned = ReadOwnership(ownership);

            // Every reason to stop comes before the first change.
            string mods = Path.Combine(root, "Mods");
            if (Directory.Exists(mods) && Directory.GetFiles(mods, "Duet.dll", SearchOption.AllDirectories).Length != 0)
                throw new InvalidOperationException("NeoUMM으로 설치한 듀엣이 있습니다. NeoUMM에서 업데이트하거나, 그쪽 듀엣을 제거한 뒤 다시 눌러 주세요.");
            Version ours = DuetVersion(Bundled(PluginSource));
            foreach (string path in new[] { plugin, copied })
            {
                if (!File.Exists(path) || IsSame(path, PluginSource) || (path == plugin && owned.Contains(PluginPrefix + Hash(path)))) continue;
                Version version = InstalledVersion(path);
                if (version == null) throw new InvalidOperationException("듀엣이 아닌 Duet.dll이 있어 설치를 중단했습니다. 아무 파일도 바꾸지 않았습니다.\r\n" + path);
                if (version > ours) throw new InvalidOperationException("이 설치 도구보다 최신 버전이 이미 설치되어 있습니다. (" + version + ")");
            }
            string problem = LoaderProblem(root, owned);
            if (problem != null) throw new InvalidOperationException(problem);
            bool addLoader = HasLoaderOwnership(owned) || !File.Exists(Combine(bepinex, "core/BepInEx.dll"));
            foreach (string name in LoaderFiles) Bundled(LoaderSource(name));
            foreach (string name in BepInExFiles) Bundled(CoreSource(name));

            if (addLoader)
            {
                // The licences have to stay with the loader.
                foreach (string name in Notices())
                {
                    string target = Combine(bepinex, "Duet-Notices", name.Substring(NoticePrefix.Length));
                    if (!File.Exists(target)) Write(target, Bundled(name));
                }
                foreach (string name in BepInExFiles) AddLoaderFile(CoreSource(name), Combine(bepinex, name), "bep:" + name, owned, ownership);
                // winhttp.dll switches the loader on, so the files it needs go first.
                for (int i = LoaderFiles.Length - 1; i >= 0; i--)
                    AddLoaderFile(LoaderSource(LoaderFiles[i]), Path.Combine(root, LoaderFiles[i]), "root:" + LoaderFiles[i], owned, ownership);
            }

            bool backedUp = false;
            foreach (string path in new[] { plugin, copied })
                if (File.Exists(path) && !IsReplaceable(path, owned)) { BackUp(root, path); backedUp = true; }

            // Two copies must never load together. A set-aside copy does not end in .dll, so BepInEx skips it.
            // The name is new each time, so only a file moved here in this run is ever restored or deleted.
            string aside = null;
            byte[] previous = File.Exists(plugin) ? File.ReadAllBytes(plugin) : null;
            if (File.Exists(copied))
            {
                string unused = copied + "." + Guid.NewGuid().ToString("N") + ".old";
                File.Move(copied, unused);
                aside = unused;
            }
            try
            {
                if (!IsSame(plugin, PluginSource)) Write(plugin, Bundled(PluginSource));
                owned.RemoveAll(IsPluginToken);
                owned.Add(PluginPrefix + Hash(plugin));
                SaveOwnership(ownership, owned);
            }
            catch
            {
                try
                {
                    if (previous == null)
                    {
                        if (File.Exists(plugin)) File.Delete(plugin);
                        RemoveIfEmpty(Path.GetDirectoryName(plugin));
                    }
                    // Another program may hold the file open. If it never changed, there is nothing to write back.
                    else if (!File.Exists(plugin) || Hash(plugin) != Hash(previous)) Write(plugin, previous);
                }
                finally { if (aside != null) File.Move(aside, copied); }
                throw;
            }
            if (aside != null) File.Delete(aside);
            return backedUp ? "배포본과 다른 이전 파일은 BepInEx\\Duet-Backup에 두었습니다." : "";
        }

        private static string Uninstall(string input)
        {
            string root = ValidateGame(input);
            if (IsGameRunning(root)) throw new InvalidOperationException("게임을 종료한 뒤 다시 제거해 주세요.");
            string ownership = Path.Combine(root, OwnershipFile);
            List<string> owned = ReadOwnership(ownership);
            List<string> remaining = new List<string>();
            List<string> notices = new List<string>();
            string pluginToken = owned.Find(IsPluginToken);
            bool kept = false;
            foreach (string path in new[] { ToolPlugin(root), CopiedPlugin(root) })
            {
                if (!File.Exists(path)) continue;
                if (IsReplaceable(path, owned)) File.Delete(path);
                else
                {
                    if (pluginToken != null && !remaining.Contains(pluginToken)) remaining.Add(pluginToken);
                    kept = true;
                    notices.Add("배포본과 내용이 다른 파일은 남겨 두었습니다.\r\n" + path.Substring(root.Length).TrimStart('\\', '/'));
                }
            }
            RemoveIfEmpty(Path.GetDirectoryName(ToolPlugin(root)));

            bool hasLoaderTokens = HasLoaderOwnership(owned);
            bool changedLoader = hasLoaderTokens && HasChangedOwnedLoader(root, owned);
            bool otherPlugins = hasLoaderTokens && HasOtherPlugins(root);
            bool keepLoader = changedLoader || otherPlugins;
            if (keepLoader)
            {
                remaining.AddRange(owned.FindAll(IsLoaderToken));
                if (otherPlugins && !kept) notices.Add("다른 플러그인이 있어 BepInEx 로더를 보존했습니다.");
                if (changedLoader) notices.Add("내용이 바뀐 로더 파일이 있어 BepInEx 로더를 보존했습니다.");
            }
            else if (!hasLoaderTokens)
            {
                if (File.Exists(Combine(root, "BepInEx/core/BepInEx.dll"))) notices.Add("이 도구가 설치하지 않은 BepInEx 로더는 그대로 두었습니다.");
            }
            else
            {
                foreach (string name in LoaderFiles)
                {
                    string token = "root:" + name;
                    if (owned.Contains(token)) RemoveOwned(Path.Combine(root, name), LoaderSource(name));
                }
                foreach (string name in BepInExFiles)
                {
                    string token = "bep:" + name;
                    if (owned.Contains(token)) RemoveOwned(Combine(root, "BepInEx", name), CoreSource(name));
                }
                string licences = Combine(root, "BepInEx/Duet-Notices");
                foreach (string name in Notices()) RemoveOwned(Combine(licences, name.Substring(NoticePrefix.Length)), name);
                RemoveIfEmpty(licences);
            }

            if (remaining.Count == 0)
            {
                if (File.Exists(ownership)) File.Delete(ownership);
            }
            else SaveOwnership(ownership, remaining);
            notices.Insert(0, kept ? "듀엣을 모두 제거하지는 못했습니다." : "듀엣을 제거했습니다.");
            return String.Join("\r\n", notices.ToArray());
        }

        private static bool IsGameRunning(string root)
        {
            foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameExe)))
            {
                try
                {
                    string executable = Path.GetFullPath(process.MainModule.FileName);
                    if (String.Equals(Path.GetDirectoryName(executable).TrimEnd(Path.DirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch { return true; }
                finally { process.Dispose(); }
            }
            return false;
        }

        private static bool HasOtherPlugins(string root)
        {
            foreach (string kind in new[] { "plugins", "patchers" })
            {
                string path = Path.Combine(root, "BepInEx", kind);
                if (Directory.Exists(path) && Directory.GetFiles(path, "*", SearchOption.AllDirectories).Length > 0)
                    return true;
            }
            return false;
        }

        private static void RemoveIfEmpty(string directory)
        {
            if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length == 0) Directory.Delete(directory);
        }

        private static bool IsPluginToken(string token) { return token.StartsWith(PluginPrefix, StringComparison.Ordinal); }

        private static bool HasLoaderOwnership(List<string> owned) { return owned.Exists(IsLoaderToken); }

        private static bool IsLoaderToken(string token) { return token.StartsWith("root:", StringComparison.Ordinal) || token.StartsWith("bep:", StringComparison.Ordinal); }

        private static bool HasChangedOwnedLoader(string root, List<string> owned)
        {
            foreach (string name in LoaderFiles)
                if (owned.Contains("root:" + name) && IsChanged(Path.Combine(root, name), LoaderSource(name))) return true;
            foreach (string name in BepInExFiles)
            {
                if (owned.Contains("bep:" + name) && IsChanged(Combine(root, "BepInEx", name), CoreSource(name))) return true;
            }
            return false;
        }

        private static List<string> ReadOwnership(string path)
        {
            List<string> result = new List<string>();
            if (!File.Exists(path)) return result;
            foreach (string line in File.ReadAllLines(path))
                if (IsOwnedToken(line)) result.Add(line);
                else throw new InvalidOperationException("설치 기록이 변경되어 작업을 중단했습니다.");
            return result;
        }

        private static bool IsOwnedToken(string line)
        {
            if (line.StartsWith(PluginPrefix, StringComparison.Ordinal) && Regex.IsMatch(line.Substring(PluginPrefix.Length), "^[A-F0-9]{64}$")) return true;
            foreach (string name in LoaderFiles) if (line == "root:" + name) return true;
            foreach (string name in BepInExFiles) if (line == "bep:" + name) return true;
            return false;
        }

        private static void AddLoaderFile(string source, string destination, string token, List<string> owned, string ownershipPath)
        {
            // A loader file already there may carry the player's own settings. Leave it.
            if (File.Exists(destination)) return;
            if (!owned.Contains(token)) { owned.Add(token); SaveOwnership(ownershipPath, owned); }
            Write(destination, Bundled(source));
        }

        // Finish the whole file elsewhere first, so an interrupted install never leaves half of one in place.
        private static void Write(string destination, byte[] content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, content);
                if (File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static void RemoveOwned(string installed, string source)
        {
            if (IsSame(installed, source)) File.Delete(installed);
        }

        private static bool IsSame(string installed, string source) { return File.Exists(installed) && Hash(installed) == Hash(Bundled(source)); }

        private static bool IsChanged(string installed, string source) { return File.Exists(installed) && !IsSame(installed, source); }

        private static void SaveOwnership(string path, List<string> owned)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temporary, owned.ToArray());
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static string Hash(string path) { return Hash(File.ReadAllBytes(path)); }
        private static string Hash(byte[] content)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(content)).Replace("-", "");
        }

        private static List<string> FindGames()
        {
            List<string> roots = new List<string>();
            List<string> libraries = new List<string>();
            string steam = null;
            try { steam = (string)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null); } catch { }
            if (String.IsNullOrEmpty(steam))
            {
                try { steam = (string)Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null); } catch { }
            }
            if (!String.IsNullOrEmpty(steam)) libraries.Add(Path.Combine(steam, "steamapps"));
            foreach (string basePath in libraries.ToArray())
            {
                string vdf = Path.Combine(basePath, "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                string text = File.ReadAllText(vdf);
                MatchCollection matches = Regex.Matches(text, "\\\"path\\\"\\s+\\\"([^\\\"]+)\\\"", RegexOptions.IgnoreCase);
                foreach (Match match in matches) libraries.Add(Path.Combine(match.Groups[1].Value.Replace("\\\\", "\\"), "steamapps"));
            }
            foreach (string library in libraries)
            {
                string manifest = Path.Combine(library, AppManifest);
                if (!File.Exists(manifest)) continue;
                Match match = Regex.Match(File.ReadAllText(manifest), "\\\"installdir\\\"\\s+\\\"([^\\\"]+)\\\"", RegexOptions.IgnoreCase);
                if (!match.Success) continue;
                string root = Path.Combine(library, "common", match.Groups[1].Value);
                if (File.Exists(Path.Combine(root, GameExe))) roots.Add(root);
            }
            return roots;
        }

        // One main button that always names the next step: install, update, then play.
        private sealed class MainForm : Form
        {
            private readonly Label status = new Label();
            private readonly Label folder = new Label();
            private readonly Button main = new Button();
            private readonly LinkLabel remove = new LinkLabel();
            private readonly LinkLabel browse = new LinkLabel();
            private string game;
            private Found found;

            public MainForm(string start)
            {
                Text = "듀엣 " + DuetVersion(Bundled(PluginSource)) + " 설치";
                Font = new Font("Malgun Gothic", 10F);
                AutoScaleMode = AutoScaleMode.None;
                ClientSize = new Size(460, 262);
                FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
                BackColor = Color.White;
                status.SetBounds(24, 6, 412, 84); status.TextAlign = ContentAlignment.MiddleCenter;
                main.SetBounds(80, 94, 300, 60); main.Font = new Font(Font.FontFamily, 15F, FontStyle.Bold);
                folder.SetBounds(24, 168, 412, 40); folder.ForeColor = Color.DimGray; folder.TextAlign = ContentAlignment.MiddleCenter; folder.AutoEllipsis = true;
                browse.Text = "게임 폴더 바꾸기"; browse.SetBounds(24, 222, 200, 24);
                remove.Text = "듀엣 제거"; remove.SetBounds(356, 222, 80, 24);
                main.Click += delegate { Next(); };
                browse.LinkClicked += delegate { Browse(); };
                remove.LinkClicked += delegate
                {
                    if (MessageBox.Show(this, "듀엣을 제거할까요?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        RunAction(delegate { return Uninstall(game); });
                };
                Controls.AddRange(new Control[] { main, status, folder, browse, remove });
                AcceptButton = main;
                List<string> games = start == null ? FindGames() : new List<string> { start };
                game = games.Count > 0 ? games[0] : null;
                Refresh(null);
            }

            private void Refresh(string message)
            {
                Version version;
                string problem;
                found = Inspect(game, out version, out problem);
                folder.Text = found == Found.NoGame ? "" : game;
                remove.Visible = version != null;
                browse.Visible = found != Found.NoGame;
                switch (found)
                {
                    case Found.NoGame: main.Text = "게임 폴더 찾기"; status.Text = "얼불춤을 찾지 못했어요.\r\nA Dance of Fire and Ice 폴더를 골라 주세요."; break;
                    case Found.Blocked: main.Text = "다시 확인"; status.Text = problem; break;
                    case Found.None: main.Text = "설치"; status.Text = "얼불춤을 찾았어요.\r\n게임을 끄고 설치를 누르세요."; break;
                    case Found.Older: main.Text = "업데이트"; status.Text = "지금 버전은 " + version + "입니다.\r\n게임을 끄고 업데이트를 누르세요."; break;
                    case Found.Same: main.Text = "게임 실행"; status.Text = "듀엣 " + version + " 설치 완료!\r\n곡 선택 화면에서 F8을 누르세요."; break;
                    case Found.Newer: main.Text = "게임 실행"; status.Text = "이 설치 도구보다 최신 버전이 이미 있어요. (" + version + ")"; break;
                }
                if (found == Found.Older && version >= DuetVersion(Bundled(PluginSource)))
                {
                    main.Text = "복구"; status.Text = "듀엣 " + version + "에 빠졌거나 달라진 파일이 있어요.\r\n게임을 끄고 복구를 누르세요.";
                }
                if (message != null) status.Text = message;
            }

            private void Next()
            {
                if (found == Found.NoGame) Browse();
                else if (found == Found.Blocked) Refresh(null);
                else if (found == Found.Same || found == Found.Newer)
                    RunAction(delegate { using (Process.Start(PlayUrl)) { } Close(); return null; });
                else RunAction(delegate { return ("준비됐어요!\r\n곡 선택 화면에서 F8을 누르세요.\r\n" + Install(game)).TrimEnd(); });
            }

            private void Browse()
            {
                using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "A Dance of Fire and Ice 게임 폴더를 선택하세요.";
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    game = dialog.SelectedPath;
                    Refresh(null);
                }
            }

            private void RunAction(Func<string> action)
            {
                string message = null;
                UseWaitCursor = true;
                try { message = action(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                finally { UseWaitCursor = false; }
                if (!IsDisposed) Refresh(message);
            }
        }
    }
}
