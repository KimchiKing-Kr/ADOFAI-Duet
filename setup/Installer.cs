using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace DuetSetup
{
    internal static class Installer
    {
        private const string GameExe = "A Dance of Fire and Ice.exe";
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

        [STAThread]
        private static int Main(string[] args)
        {
#if FIXTURE
            if ((args.Length == 2 || args.Length == 3) && args[0] == "--game") return TestMode(args[1], args.Length == 3 ? args[2] : "roundtrip");
#endif
            if (args.Length != 0) return 2;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

#if FIXTURE
        private static int TestMode(string gameRoot, string operation)
        {
            try
            {
                string testRoot = Path.GetFullPath(gameRoot);
                string fixtureBase = Path.GetFullPath(Path.Combine(SetupRoot, "fixtures")) + Path.DirectorySeparatorChar;
                if (!testRoot.StartsWith(fixtureBase, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("--game은 work\\setup 안의 임시 시험 폴더에서만 사용할 수 있습니다.");
                if (operation == "roundtrip")
                {
                    Install(gameRoot);
                    Console.WriteLine(Uninstall(gameRoot));
                    Console.WriteLine("PASS: installed and removed only unchanged fixture files");
                }
                else if (operation == "--install") { Install(gameRoot); Console.WriteLine("PASS: fixture installed"); }
                else if (operation == "--uninstall") { Console.WriteLine(Uninstall(gameRoot)); }
                else throw new InvalidOperationException("시험 작업을 알 수 없습니다.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }

#endif
        private static string SetupRoot { get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); } }
        private static string SourceLoader(string name) { return Path.Combine(SetupRoot, "loader", name); }
        private static string SourcePlugin { get { return Path.Combine(SetupRoot, "payload", "Duet.dll"); } }

        private static string ValidateGame(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) throw new InvalidOperationException("게임 폴더를 선택해 주세요.");
            string root = Path.GetFullPath(input);
            if (!File.Exists(Path.Combine(root, GameExe)) || !Directory.Exists(Path.Combine(root, "A Dance of Fire and Ice_Data")))
                throw new InvalidOperationException("A Dance of Fire and Ice 설치 폴더가 아닙니다.");
            return root;
        }

        private static void Install(string input)
        {
            string root = ValidateGame(input);
            if (IsGameRunning(root)) throw new InvalidOperationException("게임이 실행 중입니다. 게임을 종료한 뒤 다시 설치해 주세요.");
            foreach (string name in LoaderFiles) RequireSource(SourceLoader(name));
            foreach (string name in BepInExFiles) RequireSource(Path.Combine(SetupRoot, "loader", "BepInEx", name.Replace('/', Path.DirectorySeparatorChar)));
            RequireSource(SourcePlugin);
            string bepinex = Path.Combine(root, "BepInEx");
            string pluginDir = Path.Combine(bepinex, "plugins", "Duet");
            string ownership = Path.Combine(root, OwnershipFile);
            List<string> owned = ReadOwnership(ownership);
            bool hasBepInEx = Directory.Exists(Path.Combine(bepinex, "core")) && File.Exists(Path.Combine(bepinex, "core", "BepInEx.dll"));
            bool ownsLoader = HasLoaderOwnership(owned);
            bool anyLoaderTarget = File.Exists(Path.Combine(root, "winhttp.dll")) || File.Exists(Path.Combine(root, "doorstop_config.ini")) || File.Exists(Path.Combine(root, ".doorstop_version"));
            // BepInEx leaves logs, caches and config after removal. Never modify these.
            string core = Path.Combine(bepinex, "core");
            bool hasUnknownBepInExFiles = (Directory.Exists(core) && Directory.GetFiles(core).Length != 0) || HasOtherPlugins(root);
            string plugin = Path.Combine(pluginDir, "Duet.dll");
            if (File.Exists(Path.Combine(bepinex, "plugins", "Duet.dll")))
                throw new InvalidOperationException("직접 복사한 BepInEx\\plugins\\Duet.dll이 있습니다. 이 파일을 지운 뒤 다시 설치해 주세요.");
            if (IsChanged(plugin, SourcePlugin))
                throw new InvalidOperationException("기존 Duet.dll과 버전이 다릅니다. 제거 후 다시 설치해 주세요.");
            if (!ownsLoader && !hasBepInEx && (anyLoaderTarget || hasUnknownBepInExFiles))
                throw new InvalidOperationException("기존 로더 파일이 발견되어 설치를 중단했습니다. 게임 파일을 바꾸지 않았습니다.");

            Directory.CreateDirectory(bepinex);
            Directory.CreateDirectory(Path.Combine(bepinex, "plugins"));
            Directory.CreateDirectory(pluginDir);
            if (!hasBepInEx || ownsLoader)
            {
                foreach (string name in LoaderFiles) CopyIfMissing(SourceLoader(name), Path.Combine(root, name), "root:" + name, owned, ownership);
                foreach (string name in BepInExFiles)
                {
                    string relative = name.Replace('/', Path.DirectorySeparatorChar);
                    CopyIfMissing(Path.Combine(SetupRoot, "loader", "BepInEx", relative), Path.Combine(bepinex, relative), "bep:" + name, owned, ownership);
                }
            }
            CopyIfMissing(SourcePlugin, plugin, PluginPrefix + Hash(SourcePlugin), owned, ownership);
        }

        private static string Uninstall(string input)
        {
            string root = ValidateGame(input);
            if (IsGameRunning(root)) throw new InvalidOperationException("게임을 종료한 뒤 다시 제거해 주세요.");
            string pluginDir = Path.Combine(root, "BepInEx", "plugins", "Duet");
            string ownership = Path.Combine(root, OwnershipFile);
            List<string> owned = ReadOwnership(ownership);
            List<string> remaining = new List<string>();
            List<string> notices = new List<string>();
            string pluginPath = Path.Combine(pluginDir, "Duet.dll");
            string pluginToken = owned.Find(token => token.StartsWith(PluginPrefix, StringComparison.Ordinal));
            if (pluginToken != null && File.Exists(pluginPath))
            {
                if (pluginToken == PluginPrefix + Hash(pluginPath)) File.Delete(pluginPath);
                else { remaining.Add(pluginToken); notices.Add("내용이 바뀐 Duet.dll은 보존했습니다."); }
            }

            bool hasLoaderTokens = HasLoaderOwnership(owned);
            bool changedLoader = hasLoaderTokens && HasChangedOwnedLoader(root, owned);
            bool otherPlugins = hasLoaderTokens && HasOtherPlugins(root);
            bool keepLoader = changedLoader || otherPlugins;
            if (keepLoader)
            {
                remaining.AddRange(owned.FindAll(IsLoaderToken));
                if (otherPlugins) notices.Add("다른 플러그인이 있어 BepInEx 로더를 보존했습니다.");
                if (changedLoader) notices.Add("내용이 바뀐 로더 파일이 있어 BepInEx 로더를 보존했습니다.");
            }
            else
            {
                foreach (string name in LoaderFiles)
                {
                    string token = "root:" + name;
                    if (owned.Contains(token)) RemoveOwned(Path.Combine(root, name), SourceLoader(name));
                }
                foreach (string name in BepInExFiles)
                {
                    string token = "bep:" + name;
                    string relative = name.Replace('/', Path.DirectorySeparatorChar);
                    if (owned.Contains(token)) RemoveOwned(Path.Combine(root, "BepInEx", relative), Path.Combine(SetupRoot, "loader", "BepInEx", relative));
                }
            }

            if (remaining.Count == 0)
            {
                if (File.Exists(ownership)) File.Delete(ownership);
            }
            else SaveOwnership(ownership, remaining);
            return notices.Count == 0 ? "Duet 파일 제거를 마쳤습니다." : String.Join("\r\n", notices.ToArray());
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

        private static bool HasLoaderOwnership(List<string> owned) { return owned.Exists(IsLoaderToken); }

        private static bool IsLoaderToken(string token) { return token.StartsWith("root:", StringComparison.Ordinal) || token.StartsWith("bep:", StringComparison.Ordinal); }

        private static bool HasChangedOwnedLoader(string root, List<string> owned)
        {
            foreach (string name in LoaderFiles)
                if (owned.Contains("root:" + name) && IsChanged(Path.Combine(root, name), SourceLoader(name))) return true;
            foreach (string name in BepInExFiles)
            {
                string token = "bep:" + name;
                string relative = name.Replace('/', Path.DirectorySeparatorChar);
                if (owned.Contains(token) && IsChanged(Path.Combine(root, "BepInEx", relative), Path.Combine(SetupRoot, "loader", "BepInEx", relative))) return true;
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

        private static void CopyIfMissing(string source, string destination, string token, List<string> owned, string ownershipPath)
        {
            if (File.Exists(destination))
            {
                if (CanRemove(destination, source)) return;
                throw new InvalidOperationException("기존 파일과 충돌하여 설치를 중단했습니다. 파일을 덮어쓰지 않았습니다: " + Path.GetFileName(destination));
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if (token.StartsWith(PluginPrefix, StringComparison.Ordinal))
                owned.RemoveAll(entry => entry.StartsWith(PluginPrefix, StringComparison.Ordinal));
            if (!owned.Contains(token)) owned.Add(token);
            SaveOwnership(ownershipPath, owned);
            try { File.Copy(source, destination, false); }
            catch
            {
                owned.Remove(token);
                SaveOwnership(ownershipPath, owned);
                throw;
            }
        }

        private static void RemoveOwned(string installed, string source)
        {
            if (File.Exists(installed) && CanRemove(installed, source)) File.Delete(installed);
        }

        private static bool CanRemove(string installed, string source)
        {
            return File.Exists(installed) && File.Exists(source) && String.Equals(Hash(installed), Hash(source), StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsChanged(string installed, string source)
        {
            return File.Exists(installed) && (!File.Exists(source) || !String.Equals(Hash(installed), Hash(source), StringComparison.OrdinalIgnoreCase));
        }

        private static void SaveOwnership(string path, List<string> owned)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllLines(temporary, owned.ToArray());
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }

        private static string Hash(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        private static void RequireSource(string source)
        {
            if (!File.Exists(source)) throw new InvalidOperationException("설치 파일이 없습니다: " + Path.GetFileName(source));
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
                if (match.Success) roots.Add(Path.Combine(library, "common", match.Groups[1].Value));
            }
            return roots;
        }

        private sealed class MainForm : Form
        {
            private readonly TextBox path = new TextBox();
            private readonly Label status = new Label();

            public MainForm()
            {
                Text = "ADOFAI Duet 설치"; Width = 560; Height = 220; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
                Label intro = new Label { Left = 18, Top = 18, Width = 510, Height = 38, Text = "게임 폴더를 찾은 뒤 설치 또는 제거를 선택하세요.\r\n기존 파일은 덮어쓰지 않으며, 바뀐 파일은 제거하지 않습니다." };
                path.SetBounds(18, 68, 390, 25);
                Button browse = new Button { Left = 418, Top = 66, Width = 110, Text = "폴더 찾기…" };
                Button install = new Button { Left = 18, Top = 105, Width = 150, Height = 32, Text = "설치" };
                Button uninstall = new Button { Left = 178, Top = 105, Width = 150, Height = 32, Text = "제거" };
                status.SetBounds(18, 150, 510, 28); status.Text = "Steam 라이브러리를 확인했습니다.";
                browse.Click += delegate { using (FolderBrowserDialog d = new FolderBrowserDialog()) { d.Description = "A Dance of Fire and Ice 게임 폴더를 선택하세요."; if (d.ShowDialog(this) == DialogResult.OK) path.Text = d.SelectedPath; } };
                install.Click += delegate { RunAction(delegate { Install(path.Text); return "설치가 완료되었습니다."; }); };
                uninstall.Click += delegate { RunAction(delegate { return Uninstall(path.Text); }); };
                Controls.AddRange(new Control[] { intro, path, browse, install, uninstall, status });
                List<string> games = FindGames();
                if (games.Count > 0) { path.Text = games[0]; status.Text = "Steam에서 게임을 찾았습니다."; }
            }

            private void RunAction(Func<string> action)
            {
                try { string message = action(); status.Text = message; MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
                catch (Exception ex) { status.Text = "작업을 완료하지 못했습니다."; MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
    }
}
