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
///       var alc  = AssemblyLoadContext.GetLoadContext(typeof(Main).Assembly);
///       var path = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(Main).Assembly.Location)),
///                               "Meridian", "Meridian.dll");
///       alc.LoadFromAssemblyPath(path).GetType("Meridian.Bootstrap").GetMethod("Start").Invoke(null, null);
///   } catch { }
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

    public static PatchState GetState(GameInstall game)
    {
        using var module = ReadModule(game, game.GameAssemblyPath);
        return IsPatched(module) ? PatchState.Patched : PatchState.Unpatched;
    }

    /// <summary>Patches the game. Returns false if it was already patched.</summary>
    public static bool Patch(GameInstall game)
    {
        byte[] original = File.ReadAllBytes(game.GameAssemblyPath);

        using (var probe = ReadModule(game, new MemoryStream(original)))
        {
            if (IsPatched(probe))
            {
                EnsureWritable(game);
                return TurnOffReadyToRun(game);
            }
        }

        EnsureWritable(game);
        TurnOffReadyToRun(game);

        using var module = ReadModule(game, new MemoryStream(original));
        Inject(module);
        DropReadyToRun(module);
        var patched = new MemoryStream();
        module.Write(patched);

        // The file on disk is the game's own, unpatched build (fresh install or a game update):
        // it becomes the backup that Restore puts back.
        File.WriteAllBytes(game.BackupPath, original);

        string temp = game.GameAssemblyPath + ".meridian-tmp";
        try
        {
            File.WriteAllBytes(temp, patched.ToArray());
            File.Move(temp, game.GameAssemblyPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
        return true;
    }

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
        foreach (string path in HookedAssemblies(game))
            RestorePlainIl(game, path);
        return true;
    }

    /// <summary>The game's other assemblies that Heaven Defier and other mods hook.</summary>
    private static IEnumerable<string> HookedAssemblies(GameInstall game) =>
        new[] { "Cultivation.Sim.dll" }.Select(n => Path.Combine(game.DataDir, n)).Where(File.Exists);

    /// <summary>
    /// Rewrites the hooked assemblies that carry ReadyToRun code as plain IL, unchanged otherwise
    /// (see <see cref="ReadyToRun"/>), keeping each original next to it. Returns whether any changed.
    /// </summary>
    private static bool TurnOffReadyToRun(GameInstall game)
    {
        bool changed = false;
        foreach (string path in HookedAssemblies(game))
        {
            string backup = path + ".meridian-original";
            byte[] original = File.ReadAllBytes(path);
            if (!ReadyToRun.IsOn(original))
                continue;
            using var module = ReadModule(game, new MemoryStream(original));
            DropReadyToRun(module);
            var plain = new MemoryStream();
            module.Write(plain);
            File.WriteAllBytes(backup, original);
            WriteReplacing(path, plain.ToArray());
            changed = true;
        }
        return changed;
    }

    /// <summary>Puts back an original that <see cref="TurnOffReadyToRun"/> replaced (same module id), then drops the backup.</summary>
    private static void RestorePlainIl(GameInstall game, string path)
    {
        string backup = path + ".meridian-original";
        if (!File.Exists(backup))
            return;
        bool ours;
        using (var current = ReadModule(game, path))
        using (var saved = ReadModule(game, backup))
            ours = current.Mvid == saved.Mvid && !ReadyToRun.IsOn(path);
        if (ours)
            File.Copy(backup, path, overwrite: true);
        File.Delete(backup);
    }

    private static void WriteReplacing(string path, byte[] data)
    {
        string temp = path + ".meridian-tmp";
        try
        {
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    /// <summary>
    /// From 0.14.9 the game ships ReadyToRun assemblies: IL plus precompiled native code, flagged
    /// IL_LIBRARY instead of ILONLY, which Cecil refuses to write ("Writing mixed-mode assemblies is
    /// not supported"). Cecil writes IL only, so the patched file is marked ILONLY again and the
    /// runtime compiles it as it did before 0.14.9. The native code was only a faster start.
    /// </summary>
    private static void DropReadyToRun(ModuleDefinition module)
    {
        if ((module.Attributes & ModuleAttributes.ILLibrary) != 0)
            module.Attributes = (module.Attributes | ModuleAttributes.ILOnly) & ~ModuleAttributes.ILLibrary;
    }

    private static ModuleDefinition ReadModule(GameInstall game, string path) =>
        ReadModule(game, new MemoryStream(File.ReadAllBytes(path)));

    /// <summary>Reads a game assembly, resolving its references from the game's own data folder.</summary>
    private static ModuleDefinition ReadModule(GameInstall game, Stream stream)
    {
        var resolver = new DefaultAssemblyResolver();
        foreach (string dir in resolver.GetSearchDirectories())
            resolver.RemoveSearchDirectory(dir);
        resolver.AddSearchDirectory(game.DataDir);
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

        var code = new List<Instruction>
        {
            // alc = AssemblyLoadContext.GetLoadContext(typeof(Main).Assembly)
            il.Create(OpCodes.Ldtoken, entryType),
            il.Create(OpCodes.Call, refs.GetTypeFromHandle),
            il.Create(OpCodes.Callvirt, refs.TypeGetAssembly),
            il.Create(OpCodes.Call, refs.GetLoadContext),

            // path = Path.Combine(GetDirectoryName(GetDirectoryName(typeof(Main).Assembly.Location)), "Meridian", "Meridian.dll")
            il.Create(OpCodes.Ldtoken, entryType),
            il.Create(OpCodes.Call, refs.GetTypeFromHandle),
            il.Create(OpCodes.Callvirt, refs.TypeGetAssembly),
            il.Create(OpCodes.Callvirt, refs.AssemblyGetLocation),
            il.Create(OpCodes.Call, refs.GetDirectoryName),
            il.Create(OpCodes.Call, refs.GetDirectoryName),
            il.Create(OpCodes.Ldstr, "Meridian"),
            il.Create(OpCodes.Ldstr, "Meridian.dll"),
            il.Create(OpCodes.Call, refs.PathCombine3),

            // alc.LoadFromAssemblyPath(path).GetType("Meridian.Bootstrap").GetMethod("Start").Invoke(null, null)
            il.Create(OpCodes.Callvirt, refs.LoadFromAssemblyPath),
            il.Create(OpCodes.Ldstr, Marker),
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

    /// <summary>
    /// Framework references built against the assemblies the game already targets (System.Runtime 8.0),
    /// never against whatever runtime the patcher itself happens to run on.
    /// </summary>
    private sealed class References
    {
        public readonly TypeReference Exception;
        public readonly MethodReference GetTypeFromHandle, TypeGetAssembly, AssemblyGetLocation, GetLoadContext,
            GetDirectoryName, PathCombine3, LoadFromAssemblyPath, AssemblyGetType, TypeGetMethod, MethodBaseInvoke;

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
            TypeReference methodInfo = T("System.Reflection", "MethodInfo", runtime);
            TypeReference methodBase = T("System.Reflection", "MethodBase", runtime);
            TypeReference path = T("System.IO", "Path", runtime);
            TypeReference alc = T("System.Runtime.Loader", "AssemblyLoadContext", loader);
            Exception = T("System", "Exception", runtime);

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
            PathCombine3 = M(path, "Combine", ts.String, false, ts.String, ts.String, ts.String);
            LoadFromAssemblyPath = M(alc, "LoadFromAssemblyPath", assembly, true, ts.String);
            AssemblyGetType = M(assembly, "GetType", type, true, ts.String);
            TypeGetMethod = M(type, "GetMethod", methodInfo, true, ts.String);
            MethodBaseInvoke = M(methodBase, "Invoke", ts.Object, true, ts.Object, new ArrayType(ts.Object));
        }

        private static AssemblyNameReference AddReference(ModuleDefinition module, string name, AssemblyNameReference like)
        {
            var reference = new AssemblyNameReference(name, like.Version) { PublicKeyToken = like.PublicKeyToken };
            module.AssemblyReferences.Add(reference);
            return reference;
        }
    }
}
