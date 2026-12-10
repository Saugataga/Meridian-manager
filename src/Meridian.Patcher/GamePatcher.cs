using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Meridian.Patcher;

public enum PatchState
{
    Unpatched,
    Patched,
}

/// <summary>
/// Adds one call to the game's .NET entry point so Meridian starts with the game.
///
/// The hook goes into GodotPlugins.Game.Main.InitializeFromGameProject, which Godot generates for
/// every C# game and which stays the same across game updates. The inserted code is equivalent to:
///
///   try {
///       Assembly game = typeof(Main).Assembly;
///       var alc = AssemblyLoadContext.GetLoadContext(game);
///       string loc = game.Location, path = null;
///       if (File.Exists(loc)) {   // on Android loc is the bare name, or empty
///           path = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(loc)), "Meridian", "Meridian.dll");
///           if (!File.Exists(path)) {
///               path = Path.Combine(Path.GetDirectoryName(loc), "Meridian.dll");
///               if (!File.Exists(path)) path = null;
///           }
///       }
///       Assembly meridian = path != null ? alc.LoadFromAssemblyPath(path)
///                                        : alc.LoadFromAssemblyName(new AssemblyName("Meridian"));
///       meridian.GetType("Meridian.Bootstrap").GetMethod("Start").Invoke(null, null);
///   } catch { }
///
/// On desktop the game assembly is a real file and Meridian sits in &lt;game&gt;/Meridian. On Android,
/// Godot loads assemblies from memory (Assembly.Location is empty) through a Mono preload hook that
/// reads res://.godot/mono/publish/&lt;arch&gt;/&lt;name&gt;.dll, so Meridian is loaded by name from that
/// same folder (see Godot's modules/mono/mono_gd/gd_mono.cpp, load_assembly_from_pck).
///
/// Everything is late-bound and wrapped in try/catch, so a missing or broken Meridian can never stop
/// the game from starting. Meridian is loaded into the same load context as the game, so mods see
/// the real game types rather than a second copy.
/// </summary>
public static class GamePatcher
{
    /// <summary>Unique string in the injected IL; its presence means the assembly is patched.</summary>
    public const string Marker = "Meridian.Bootstrap";

    private const string EntryType = "GodotPlugins.Game.Main";
    private const string EntryMethod = "InitializeFromGameProject";

    public static PatchState GetState(GameInstall game) => GetState(game.GameAssemblyPath, game.DataDir);

    /// <summary>State of a game assembly file; <paramref name="referenceDir"/> holds its dependencies (default: its own folder).</summary>
    public static PatchState GetState(string assemblyPath, string? referenceDir = null)
    {
        using var module = ReadModule(referenceDir ?? DirOf(assemblyPath), new MemoryStream(File.ReadAllBytes(assemblyPath)));
        return IsPatched(module) ? PatchState.Patched : PatchState.Unpatched;
    }

    /// <summary>Patches the game. Returns false if it was already patched.</summary>
    public static bool Patch(GameInstall game)
    {
        byte[] original = File.ReadAllBytes(game.GameAssemblyPath);
        byte[]? patched = PatchBytes(original, game.DataDir);
        if (patched == null)
            return false;

        EnsureWritable(game);

        // The file on disk is the game's own, unpatched build (fresh install or a game update):
        // it becomes the backup that Restore puts back.
        File.WriteAllBytes(game.BackupPath, original);

        string temp = game.GameAssemblyPath + ".meridian-tmp";
        try
        {
            File.WriteAllBytes(temp, patched);
            File.Move(temp, game.GameAssemblyPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
        return true;
    }

    /// <summary>
    /// Patches a game assembly taken out of an Android APK and writes the result to
    /// <paramref name="outputPath"/>. <paramref name="referenceDir"/> holds the assemblies it references
    /// (default: the input's folder). Returns false, writing nothing, if the input is already patched.
    /// Adds the Android engine-ready call (see <see cref="InjectEngineReady"/>).
    /// </summary>
    public static bool PatchFile(string inputPath, string outputPath, string? referenceDir = null)
    {
        byte[]? patched = PatchBytes(File.ReadAllBytes(inputPath), referenceDir ?? DirOf(inputPath), android: true);
        if (patched == null)
            return false;
        File.WriteAllBytes(outputPath, patched);
        return true;
    }

    /// <summary>Returns the patched assembly, or null if <paramref name="original"/> is already patched.</summary>
    public static byte[]? PatchBytes(byte[] original, string referenceDir, bool android = false)
    {
        using (var probe = ReadModule(referenceDir, new MemoryStream(original)))
        {
            if (IsPatched(probe))
                return null;
        }

        using var module = ReadModule(referenceDir, new MemoryStream(original));
        Inject(module);
        if (android)
            InjectEngineReady(module);
        var patched = new MemoryStream();
        module.Write(patched);
        return patched.ToArray();
    }

    private static string DirOf(string path) => Path.GetDirectoryName(Path.GetFullPath(path))!;

    /// <summary>Fails early, with a clear message, when the game (or anything else) holds the assembly open.</summary>
    private static void EnsureWritable(GameInstall game)
    {
        try
        {
            using var _ = new FileStream(game.GameAssemblyPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PatcherException("The game's files are in use. Close Ascension Sandbox and try again.");
        }
    }

    /// <summary>Puts the original game assembly back. Returns false if there was nothing to restore.</summary>
    public static bool Restore(GameInstall game)
    {
        if (GetState(game) == PatchState.Unpatched)
            return false;
        if (!File.Exists(game.BackupPath))
            throw new PatcherException("The game is patched but the backup is missing. Verify the game files in your launcher to restore it.");

        EnsureWritable(game);
        File.Copy(game.BackupPath, game.GameAssemblyPath, overwrite: true);
        return true;
    }

    /// <summary>Reads a game assembly, resolving its references from the game's own data folder.</summary>
    private static ModuleDefinition ReadModule(string referenceDir, Stream stream)
    {
        var resolver = new DefaultAssemblyResolver();
        foreach (string dir in resolver.GetSearchDirectories())
            resolver.RemoveSearchDirectory(dir);
        resolver.AddSearchDirectory(referenceDir);
        return ModuleDefinition.ReadModule(stream, new ReaderParameters { ReadSymbols = false, InMemory = true, AssemblyResolver = resolver });
    }

    private static MethodDefinition FindEntry(ModuleDefinition module)
    {
        TypeDefinition type = module.GetType(EntryType)
            ?? throw new PatcherException($"Entry type {EntryType} not found. Godot's C# entry point has changed; Meridian needs an update.");
        return type.Methods.FirstOrDefault(m => m.Name == EntryMethod && m.HasBody)
            ?? throw new PatcherException($"Entry method {EntryType}.{EntryMethod} not found. Meridian needs an update.");
    }

    private static bool IsPatched(ModuleDefinition module) =>
        FindEntry(module).Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == Marker);

    private static void Inject(ModuleDefinition module)
    {
        MethodDefinition entry = FindEntry(module);
        var refs = new References(module);
        TypeReference entryType = entry.DeclaringType;

        MethodBody body = entry.Body;
        body.SimplifyMacros();
        ILProcessor il = body.GetILProcessor();

        // Run after Godot has finished wiring up its interop (after LookupScriptsInAssembly), so the
        // loader can safely touch Godot types. If Godot ever changes that call, fall back to the start.
        Instruction? lookup = body.Instructions.FirstOrDefault(i =>
            i.OpCode == OpCodes.Call && i.Operand is MethodReference m && m.Name == "LookupScriptsInAssembly");
        Instruction insertBefore = lookup?.Next ?? body.Instructions[0];

        var game = new VariableDefinition(refs.Assembly);
        var alc = new VariableDefinition(refs.LoadContext);
        var loc = new VariableDefinition(module.TypeSystem.String);
        var path = new VariableDefinition(module.TypeSystem.String);
        foreach (VariableDefinition v in new[] { game, alc, loc, path })
            body.Variables.Add(v);
        body.InitLocals = true;

        Instruction load = il.Create(OpCodes.Ldloc, path);
        Instruction byName = il.Create(OpCodes.Ldloc, alc);
        Instruction start = il.Create(OpCodes.Ldstr, Marker);

        var code = new List<Instruction>
        {
            // game = typeof(Main).Assembly; alc = AssemblyLoadContext.GetLoadContext(game); loc = game.Location; path = null
            il.Create(OpCodes.Ldtoken, entryType),
            il.Create(OpCodes.Call, refs.GetTypeFromHandle),
            il.Create(OpCodes.Callvirt, refs.TypeGetAssembly),
            il.Create(OpCodes.Stloc, game),
            il.Create(OpCodes.Ldloc, game),
            il.Create(OpCodes.Call, refs.GetLoadContext),
            il.Create(OpCodes.Stloc, alc),
            il.Create(OpCodes.Ldloc, game),
            il.Create(OpCodes.Callvirt, refs.AssemblyGetLocation),
            il.Create(OpCodes.Stloc, loc),
            il.Create(OpCodes.Ldnull),
            il.Create(OpCodes.Stloc, path),

            // if (File.Exists(loc)) {
            // On Android, Mono reports the bare name ("SandboxCultivation.dll") for an assembly Godot
            // loaded from memory, not an empty string: only a real file counts as a location.
            il.Create(OpCodes.Ldloc, loc),
            il.Create(OpCodes.Call, refs.FileExists),
            il.Create(OpCodes.Brfalse, load),

            //   path = Path.Combine(GetDirectoryName(GetDirectoryName(loc)), "Meridian", "Meridian.dll")   (desktop: <game>/Meridian)
            il.Create(OpCodes.Ldloc, loc),
            il.Create(OpCodes.Call, refs.GetDirectoryName),
            il.Create(OpCodes.Call, refs.GetDirectoryName),
            il.Create(OpCodes.Ldstr, "Meridian"),
            il.Create(OpCodes.Ldstr, "Meridian.dll"),
            il.Create(OpCodes.Call, refs.PathCombine3),
            il.Create(OpCodes.Stloc, path),
            il.Create(OpCodes.Ldloc, path),
            il.Create(OpCodes.Call, refs.FileExists),
            il.Create(OpCodes.Brtrue, load),

            //   path = Path.Combine(GetDirectoryName(loc), "Meridian.dll"); if (!File.Exists(path)) path = null;   (next to the game assembly)
            il.Create(OpCodes.Ldloc, loc),
            il.Create(OpCodes.Call, refs.GetDirectoryName),
            il.Create(OpCodes.Ldstr, "Meridian.dll"),
            il.Create(OpCodes.Call, refs.PathCombine2),
            il.Create(OpCodes.Stloc, path),
            il.Create(OpCodes.Ldloc, path),
            il.Create(OpCodes.Call, refs.FileExists),
            il.Create(OpCodes.Brtrue, load),
            il.Create(OpCodes.Ldnull),
            il.Create(OpCodes.Stloc, path),
            // }

            // meridian = path != null ? alc.LoadFromAssemblyPath(path) : alc.LoadFromAssemblyName(new AssemblyName("Meridian"))
            load,
            il.Create(OpCodes.Brfalse, byName),
            il.Create(OpCodes.Ldloc, alc),
            il.Create(OpCodes.Ldloc, path),
            il.Create(OpCodes.Callvirt, refs.LoadFromAssemblyPath),
            il.Create(OpCodes.Br, start),
            byName,
            il.Create(OpCodes.Ldstr, "Meridian"),
            il.Create(OpCodes.Newobj, refs.AssemblyNameCtor),
            il.Create(OpCodes.Callvirt, refs.LoadFromAssemblyName),

            // meridian.GetType("Meridian.Bootstrap").GetMethod("Start").Invoke(null, null)
            start,
            il.Create(OpCodes.Callvirt, refs.AssemblyGetType),
            il.Create(OpCodes.Ldstr, "Start"),
            il.Create(OpCodes.Callvirt, refs.TypeGetMethod),
            il.Create(OpCodes.Ldnull),
            il.Create(OpCodes.Ldnull),
            il.Create(OpCodes.Callvirt, refs.MethodBaseInvoke),
            il.Create(OpCodes.Pop),
            il.Create(OpCodes.Leave, insertBefore),
        };
        Instruction tryStart = code[0];
        Instruction tryEnd = il.Create(OpCodes.Pop); // catch (Exception) { } : discard the exception
        code.Add(tryEnd);
        code.Add(il.Create(OpCodes.Leave, insertBefore));

        foreach (Instruction instruction in code)
            il.InsertBefore(insertBefore, instruction);

        // Our try/catch sits inside the generated method's own try block, so it goes first in the
        // handler table (inner handlers must precede outer ones).
        body.ExceptionHandlers.Insert(0, new ExceptionHandler(ExceptionHandlerType.Catch)
        {
            TryStart = tryStart,
            TryEnd = tryEnd,
            HandlerStart = tryEnd,
            HandlerEnd = insertBefore,
            CatchType = refs.Exception,
        });

        body.OptimizeMacros();
    }

    /// <summary>The game's main scene script; its constructor runs once the engine is up.</summary>
    private const string MainSceneType = "SandboxCultivation.Main";

    /// <summary>
    /// Android: on Android the entry point runs before the Godot engine is up, too early to patch
    /// game code (see Meridian.Bootstrap.EngineReady). This adds, right after the base constructor
    /// call in each constructor of the main scene script:
    ///
    ///   try { Type.GetType("Meridian.Bootstrap, Meridian")?.GetMethod("EngineReady")?.Invoke(null, null); } catch { }
    /// </summary>
    private static void InjectEngineReady(ModuleDefinition module)
    {
        TypeDefinition main = module.GetType(MainSceneType)
            ?? throw new PatcherException($"{MainSceneType} not found. The game's main scene has changed; Meridian needs an update.");
        var refs = new References(module);
        var ctors = main.Methods.Where(m => m.IsConstructor && !m.IsStatic && m.HasBody).ToList();
        if (ctors.Count == 0)
            throw new PatcherException($"{MainSceneType} has no constructor to hook.");

        foreach (MethodDefinition ctor in ctors)
        {
            MethodBody body = ctor.Body;
            body.SimplifyMacros();
            ILProcessor il = body.GetILProcessor();

            // After the call to the base (or another own) constructor.
            Instruction? baseCall = body.Instructions.FirstOrDefault(i =>
                i.OpCode == OpCodes.Call && i.Operand is MethodReference m && m.Name == ".ctor" && m.HasThis);
            Instruction after = baseCall?.Next ?? body.Instructions[0];

            Instruction skip = il.Create(OpCodes.Pop);
            var code = new List<Instruction>
            {
                il.Create(OpCodes.Ldstr, "Meridian.Bootstrap, Meridian"),
                il.Create(OpCodes.Call, refs.TypeGetTypeByName),
                il.Create(OpCodes.Dup),
                il.Create(OpCodes.Brfalse, skip),
                il.Create(OpCodes.Ldstr, "EngineReady"),
                il.Create(OpCodes.Callvirt, refs.TypeGetMethod),
                il.Create(OpCodes.Dup),
                il.Create(OpCodes.Brfalse, skip),
                il.Create(OpCodes.Ldnull),
                il.Create(OpCodes.Ldnull),
                il.Create(OpCodes.Callvirt, refs.MethodBaseInvoke),
                il.Create(OpCodes.Pop),
                il.Create(OpCodes.Leave, after),
                skip,
                il.Create(OpCodes.Leave, after),
            };
            Instruction tryStart = code[0];
            Instruction handler = il.Create(OpCodes.Pop);
            code.Add(handler);
            code.Add(il.Create(OpCodes.Leave, after));
            foreach (Instruction instruction in code)
                il.InsertBefore(after, instruction);

            body.ExceptionHandlers.Insert(0, new ExceptionHandler(ExceptionHandlerType.Catch)
            {
                TryStart = tryStart,
                TryEnd = handler,
                HandlerStart = handler,
                HandlerEnd = after,
                CatchType = refs.Exception,
            });
            body.OptimizeMacros();
        }
    }

    /// <summary>
    /// Framework references built against the assemblies the game already targets (its System.Runtime),
    /// never against whatever runtime the patcher itself happens to run on.
    /// </summary>
    private sealed class References
    {
        public readonly TypeReference Exception, Assembly, LoadContext;
        public readonly MethodReference GetTypeFromHandle, TypeGetAssembly, AssemblyGetLocation, GetLoadContext,
            GetDirectoryName, PathCombine2, PathCombine3, FileExists, IsNullOrEmpty, LoadFromAssemblyPath,
            LoadFromAssemblyName, AssemblyNameCtor, AssemblyGetType, TypeGetMethod, MethodBaseInvoke, TypeGetTypeByName;

        public References(ModuleDefinition module)
        {
            AssemblyNameReference runtime = module.AssemblyReferences.FirstOrDefault(a => a.Name == "System.Runtime")
                ?? throw new PatcherException("The game does not reference System.Runtime; unexpected build.");
            AssemblyNameReference loader = module.AssemblyReferences.FirstOrDefault(a => a.Name == "System.Runtime.Loader")
                ?? AddReference(module, "System.Runtime.Loader", runtime);

            TypeSystem ts = module.TypeSystem;
            TypeReference T(string ns, string name, IMetadataScope scope) => new(ns, name, module, scope);

            TypeReference type = T("System", "Type", runtime);
            TypeReference handle = T("System", "RuntimeTypeHandle", runtime);
            handle.IsValueType = true;
            TypeReference assembly = T("System.Reflection", "Assembly", runtime);
            TypeReference assemblyName = T("System.Reflection", "AssemblyName", runtime);
            TypeReference methodInfo = T("System.Reflection", "MethodInfo", runtime);
            TypeReference methodBase = T("System.Reflection", "MethodBase", runtime);
            TypeReference path = T("System.IO", "Path", runtime);
            TypeReference file = T("System.IO", "File", runtime);
            TypeReference alc = T("System.Runtime.Loader", "AssemblyLoadContext", loader);
            Exception = T("System", "Exception", runtime);
            Assembly = module.ImportReference(assembly);
            LoadContext = module.ImportReference(alc);

            MethodReference M(TypeReference owner, string name, TypeReference ret, bool instance, params TypeReference[] args)
            {
                var m = new MethodReference(name, ret, owner) { HasThis = instance };
                foreach (TypeReference a in args)
                    m.Parameters.Add(new ParameterDefinition(a));
                return module.ImportReference(m);
            }

            GetTypeFromHandle = M(type, "GetTypeFromHandle", type, false, handle);
            TypeGetAssembly = M(type, "get_Assembly", assembly, true);
            AssemblyGetLocation = M(assembly, "get_Location", ts.String, true);
            GetLoadContext = M(alc, "GetLoadContext", alc, false, assembly);
            GetDirectoryName = M(path, "GetDirectoryName", ts.String, false, ts.String);
            PathCombine2 = M(path, "Combine", ts.String, false, ts.String, ts.String);
            PathCombine3 = M(path, "Combine", ts.String, false, ts.String, ts.String, ts.String);
            FileExists = M(file, "Exists", ts.Boolean, false, ts.String);
            IsNullOrEmpty = M(ts.String, "IsNullOrEmpty", ts.Boolean, false, ts.String);
            LoadFromAssemblyPath = M(alc, "LoadFromAssemblyPath", assembly, true, ts.String);
            LoadFromAssemblyName = M(alc, "LoadFromAssemblyName", assembly, true, assemblyName);
            AssemblyNameCtor = M(assemblyName, ".ctor", ts.Void, true, ts.String);
            AssemblyGetType = M(assembly, "GetType", type, true, ts.String);
            TypeGetMethod = M(type, "GetMethod", methodInfo, true, ts.String);
            MethodBaseInvoke = M(methodBase, "Invoke", ts.Object, true, ts.Object, new ArrayType(ts.Object));
            TypeGetTypeByName = M(type, "GetType", type, false, ts.String);
        }

        private static AssemblyNameReference AddReference(ModuleDefinition module, string name, AssemblyNameReference like)
        {
            var reference = new AssemblyNameReference(name, like.Version) { PublicKeyToken = like.PublicKeyToken };
            module.AssemblyReferences.Add(reference);
            return reference;
        }
    }
}
