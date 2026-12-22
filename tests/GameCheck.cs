using Mono.Cecil;

// Compares the plugin with an installed game, so a build made without game files can be trusted.
internal static class GameCheck
{
    /// <summary>Lists what the plugin expects and the game does not have. Empty means it fits.</summary>
    internal static List<string> Problems(string pluginFile, string declarationsFile, string declarationsText, params string[] folders)
    {
        using var resolver = new DefaultAssemblyResolver();
        foreach (string old in resolver.GetSearchDirectories()) resolver.RemoveSearchDirectory(old);
        foreach (string folder in folders) resolver.AddSearchDirectory(folder);
        var problems = new List<string>();
        using var plugin = ModuleDefinition.ReadModule(pluginFile, new ReaderParameters { AssemblyResolver = resolver });
        // The enum numbers inside the plugin cannot be read back, so it carries the declarations it was built with.
        // They must be the ones compared with the game below.
        var carried = plugin.Resources.OfType<EmbeddedResource>().FirstOrDefault(r => r.Name == "game-declarations");
        if (carried == null) problems.Add("this Duet.dll does not say which game declarations it was built with");
        else if (Lines(System.Text.Encoding.UTF8.GetString(carried.GetResourceData())) != Lines(declarationsText))
            problems.Add("this Duet.dll was built with other game declarations than compile/game/Game.cs here");
        // A struct declared as a class still resolves by name, then fails when the game runs the method.
        foreach (var type in SignatureTypes(plugin).Where(t => t.MetadataType is MetadataType.Class or MetadataType.ValueType && t.Scope is AssemblyNameReference).GroupBy(t => t.FullName).Select(g => g.First()))
        {
            TypeDefinition real = null;
            try { real = type.Resolve(); } catch (AssemblyResolutionException) { }
            if (real != null && real.IsValueType != type.IsValueType) problems.Add("the plugin mistakes a struct for a class or the reverse: " + type.FullName);
        }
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

    private static string Lines(string text) => text.TrimStart('\uFEFF').Replace("\r\n", "\n");

    /// <summary>Every plain type named in a signature, where the plugin records struct or class.</summary>
    private static IEnumerable<TypeReference> SignatureTypes(ModuleDefinition module)
    {
        IEnumerable<TypeReference> Plain(TypeReference type) => type switch
        {
            null or GenericParameter => [],
            GenericInstanceType generic => Plain(generic.ElementType).Concat(generic.GenericArguments.SelectMany(Plain)),
            TypeSpecification wrapped => Plain(wrapped.ElementType),
            _ => [type],
        };
        IEnumerable<TypeReference> Method(MethodReference m) => m.Parameters.Select(p => p.ParameterType).Append(m.ReturnType);
        var all = new List<TypeReference>();
        foreach (var member in module.GetMemberReferences())
        {
            if (member is MethodReference method) all.AddRange(Method(method)); else all.Add(((FieldReference)member).FieldType);
            if (member.DeclaringType is GenericInstanceType) all.Add(member.DeclaringType);
        }
        foreach (var type in module.GetTypes())
        {
            all.AddRange(type.Fields.Select(f => f.FieldType));
            foreach (var method in type.Methods)
            {
                all.AddRange(Method(method));
                if (!method.HasBody) continue;
                all.AddRange(method.Body.Variables.Select(v => v.VariableType));
                all.AddRange(method.Body.Instructions.Select(i => i.Operand).OfType<GenericInstanceMethod>().SelectMany(g => g.GenericArguments));
            }
        }
        return all.SelectMany(Plain);
    }

    /// <summary>--game "game folder" "Duet.dll" ["BepInEx folder"]</summary>
    internal static int Run(string[] args)
    {
        if (args.Length is < 3 or > 4) { Console.Error.WriteLine("Usage: --game \"game folder\" \"Duet.dll\" [\"BepInEx folder\"]"); return 2; }
        string bepinex = args.Length == 4 ? args[3] : Path.Combine(args[1], "BepInEx");
        var problems = Problems(args[2], Declarations(), DeclarationsText(), Path.Combine(args[1], "A Dance of Fire and Ice_Data", "Managed"), Path.Combine(bepinex, "core"));
        foreach (string problem in problems) Console.WriteLine(problem);
        Console.WriteLine(problems.Count == 0 ? "PASS: this Duet.dll fits the installed game" : $"FAIL: {problems.Count} differences");
        return problems.Count == 0 ? 0 : 1;
    }

    internal static string Declarations() => Built("game", "Assembly-CSharp.dll");
    private static string DeclarationsText() => File.ReadAllText(Path.Combine(Root(), "compile", "game", "Game.cs"));
    internal static string Built(string project, string file) =>
        Directory.GetFiles(Path.Combine(Root(), "compile", project, "bin"), file, SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).First();
    private static string Root()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "compile", "Compile.csproj"))) root = Path.GetDirectoryName(root) ?? throw new Exception("repository not found");
        return root;
    }

    internal static void FindsDifferences()
    {
        string plugin = Built("", "Duet.dll"), declarations = Declarations();
        string work = Path.Combine(Path.GetTempPath(), "duet-game-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            // The same game with one member renamed, one enum number moved and one struct turned into a class.
            using (var game = ModuleDefinition.ReadModule(declarations))
            {
                game.GetType("scrFloor").Fields.Single(f => f.Name == "midSpin").Name = "gone";
                game.GetType("States").Fields.Single(f => f.Name == "Fail").Constant = 9;
                game.GetType("FontData").BaseType = game.TypeSystem.Object;
                game.Write(Path.Combine(work, "Assembly-CSharp.dll"));
            }
            // Unity and .NET come from the packages the plugin was compiled with. Steam and the loader are left out.
            string packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            string Newest(string package) => Directory.GetDirectories(Path.Combine(packages, package)).OrderBy(d => d, StringComparer.Ordinal).Last();
            var problems = Problems(plugin, declarations, DeclarationsText(), work, Path.Combine(Newest("unityengine.modules"), "lib", "net45"),
                Path.Combine(Newest("microsoft.netframework.referenceassemblies.net472"), "build", ".NETFramework", "v4.7.2")).Where(p => !p.StartsWith("assembly missing")).ToArray();
            Check.Is(problems.Length == 4 && problems.Contains("class or struct differs: FontData") &&
                problems.Contains("the plugin mistakes a struct for a class or the reverse: FontData") && problems.Contains("enum number differs: States.Fail") &&
                problems.Contains("missing: System.Boolean scrFloor::midSpin"), "wrong differences: " + string.Join(", ", problems));
            Check.Is(Problems(plugin, declarations, "older declarations", work).Any(p => p.Contains("other game declarations")), "a plugin built with other declarations was accepted");
            Check.Is(Problems(declarations, declarations, DeclarationsText(), work).Any(p => p.Contains("does not say")), "a plugin without declarations was accepted");
        }
        finally { Directory.Delete(work, true); }
    }
}
