using Mono.Cecil;

// Compares the plugin with an installed game, so a build made without game files can be trusted.
internal static class GameCheck
{
    /// <summary>Lists what the plugin expects and the game does not have. Empty means it fits.</summary>
    internal static List<string> Problems(string pluginFile, string declarationsFile, params string[] folders)
    {
        using var resolver = new DefaultAssemblyResolver();
        foreach (string old in resolver.GetSearchDirectories()) resolver.RemoveSearchDirectory(old);
        foreach (string folder in folders) resolver.AddSearchDirectory(folder);
        var problems = new List<string>();
        using var plugin = ModuleDefinition.ReadModule(pluginFile, new ReaderParameters { AssemblyResolver = resolver });
        foreach (var member in plugin.GetMemberReferences())
        {
            bool found;
            // Array methods are made by the runtime and are in no assembly.
            if (member.DeclaringType is ArrayType) continue;
            try { found = member is MethodReference method ? method.Resolve() != null : ((FieldReference)member).Resolve() != null; }
            catch (AssemblyResolutionException e) { string missing = "assembly missing: " + e.AssemblyReference.Name; if (!problems.Contains(missing)) problems.Add(missing); continue; }
            if (!found) problems.Add("missing: " + member.FullName);
        }
        using var declared = ModuleDefinition.ReadModule(declarationsFile, new ReaderParameters { AssemblyResolver = resolver });
        using var game = ModuleDefinition.ReadModule(folders.Select(f => Path.Combine(f, "Assembly-CSharp.dll")).First(File.Exists));
        foreach (var type in declared.Types.Where(t => t.IsPublic))
        {
            var real = game.GetType(type.FullName);
            if (real == null) { problems.Add("type missing: " + type.FullName); continue; }
            if (real.IsValueType != type.IsValueType) problems.Add("class or struct differs: " + type.FullName);
            // Enum numbers are copied into the plugin, so a changed one gives no error of its own.
            if (type.IsEnum)
                foreach (var field in type.Fields.Where(f => f.HasConstant))
                    if (!Equals(real.Fields.FirstOrDefault(f => f.Name == field.Name)?.Constant, field.Constant))
                        problems.Add($"enum number differs: {type.FullName}.{field.Name}");
            // Some methods are only looked up by name while the game runs.
            foreach (var method in type.Methods.Where(m => !m.IsConstructor))
                if (!real.Methods.Any(m => m.Name == method.Name)) problems.Add($"method missing: {type.FullName}.{method.Name}");
        }
        return problems;
    }

    /// <summary>--game "game folder" "Duet.dll" ["BepInEx folder"]</summary>
    internal static int Run(string[] args)
    {
        if (args.Length is < 3 or > 4) { Console.Error.WriteLine("Usage: --game \"game folder\" \"Duet.dll\" [\"BepInEx folder\"]"); return 2; }
        string bepinex = args.Length == 4 ? args[3] : Path.Combine(args[1], "BepInEx");
        var problems = Problems(args[2], Declarations(), Path.Combine(args[1], "A Dance of Fire and Ice_Data", "Managed"), Path.Combine(bepinex, "core"));
        foreach (string problem in problems) Console.WriteLine(problem);
        Console.WriteLine(problems.Count == 0 ? "PASS: this Duet.dll fits the installed game" : $"FAIL: {problems.Count} differences");
        return problems.Count == 0 ? 0 : 1;
    }

    internal static string Declarations() => Built("game", "Assembly-CSharp.dll");
    internal static string Built(string project, string file)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "compile", "Compile.csproj"))) root = Path.GetDirectoryName(root) ?? throw new Exception("repository not found");
        return Directory.GetFiles(Path.Combine(root, "compile", project, "bin"), file, SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).First();
    }

    internal static void FindsDifferences()
    {
        string plugin = Built("", "Duet.dll"), declarations = Declarations();
        string work = Path.Combine(Path.GetTempPath(), "duet-game-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            // The same game with one member renamed and one enum number moved.
            using (var game = ModuleDefinition.ReadModule(declarations))
            {
                game.GetType("scrFloor").Fields.Single(f => f.Name == "midSpin").Name = "gone";
                game.GetType("States").Fields.Single(f => f.Name == "Fail").Constant = 9;
                game.Write(Path.Combine(work, "Assembly-CSharp.dll"));
            }
            // Unity and .NET come from the packages the plugin was compiled with. Steam and the loader are left out.
            string packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            string Newest(string package) => Directory.GetDirectories(Path.Combine(packages, package)).OrderBy(d => d, StringComparer.Ordinal).Last();
            var problems = Problems(plugin, declarations, work, Path.Combine(Newest("unityengine.modules"), "lib", "net45"),
                Path.Combine(Newest("microsoft.netframework.referenceassemblies.net472"), "build", ".NETFramework", "v4.7.2")).Where(p => !p.StartsWith("assembly missing")).ToArray();
            Check.Is(problems.Length == 2 && problems.Contains("enum number differs: States.Fail") &&
                problems.Contains("missing: System.Boolean scrFloor::midSpin"), "wrong differences: " + string.Join(", ", problems));
        }
        finally { Directory.Delete(work, true); }
    }
}
