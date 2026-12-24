using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Meridian.Patcher;

public enum PatchState
{
    Unpatched,
    Patched,
}

/// <summary>What a Patch run did.</summary>
/// <param name="Changed">False when every file already matched (nothing written).</param>
/// <param name="Applied">Mod patchers now in the game, in the order they ran.</param>
/// <param name="Failed">Enabled mod patchers that are not in the game, with the reason.</param>
public sealed record PatchResult(bool Changed, IReadOnlyList<ModPatcher> Applied, IReadOnlyList<FailedPatcher> Failed);

/// <summary>
/// Adds one call to the game's .NET entry point so Meridian starts with the game, and runs the
/// install-time patchers of enabled mods (see <see cref="ModPatchers"/>).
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
///
/// Every Patch starts again from the game's original files (the *.meridian-original backups),
/// applies Meridian's hook and the mod patchers in one pass, and writes each changed file once.
/// So turning a mod off and repairing removes its changes, and Restore always puts back the exact
/// original bytes. What was written is recorded in <see cref="PatchRecord"/>.
/// </summary>
public static class GamePatcher
{
    /// <summary>Unique string in the injected IL; its presence means the assembly is patched.</summary>
    public const string Marker = "Meridian.Bootstrap";

    private const string EntryType = "GodotPlugins.Game.Main";
    private const string EntryMethod = "InitializeFromGameProject";
    private const string BackupSuffix = ".meridian-original";

    /// <summary>The game's other assemblies that Heaven Defier and other mods hook at run time.</summary>
    private static readonly string[] HookedNames = ["Cultivation.Sim.dll"];

    public static PatchState GetState(GameInstall game)
    {
        using var module = ReadModule(game, File.ReadAllBytes(game.GameAssemblyPath));
        return IsPatched(module) ? PatchState.Patched : PatchState.Unpatched;
    }

    /// <summary>
    /// Patches the game (install, repair, after a game update, after a mod with a patcher is turned
    /// on or off). Safe to run at any time. A mod patcher that throws, or whose changes can't be
    /// written, is left out and reported in <see cref="PatchResult.Failed"/>; the game is then
    /// patched without it. If anything goes wrong while writing, the files are put back as they were.
    /// </summary>
    public static PatchResult Patch(GameInstall game)
    {
        var skipped = new List<SkippedPatcher>();
        List<ModPatcher> active = ModPatchers.Discover(game, skipped);
        PatchRecord? record = PatchRecord.Read(game);

        var names = new List<string> { GameInstall.GameAssemblyName };
        names.AddRange(HookedNames.Where(n => File.Exists(Path.Combine(game.DataDir, n))));
        foreach (string target in active.SelectMany(p => p.Targets))
            if (!names.Contains(target, StringComparer.OrdinalIgnoreCase))
                names.Add(target);
        if (record != null)
            foreach (string name in record.Files.Keys)
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase) && File.Exists(Path.Combine(game.DataDir, name)))
                    names.Add(name); // patched by a mod that is now off or gone: restored below

        foreach (string name in names)
            EnsureWritable(Path.Combine(game.DataDir, name));

        Dictionary<string, Source> sources = names.ToDictionary(n => n, n => ReadSource(game, n, record), StringComparer.OrdinalIgnoreCase);

        var failed = skipped.Select(s => new FailedPatcher { Id = s.ModId, Version = s.Version, Error = s.Reason }).ToList();
        Build build;
        while (true)
        {
            try
            {
                build = BuildChecked(game, sources, active);
                break;
            }
            catch (PatcherFailure f)
            {
                failed.Add(new FailedPatcher { Id = f.Patcher.ModId, Version = f.Patcher.Version, Hash = f.Patcher.Hash, Error = f.Message });
                active.Remove(f.Patcher);
            }
        }

        bool changed = Commit(game, sources, build, record, active, failed);
        return new PatchResult(changed, active, failed);
    }

    /// <summary>
    /// Why the game needs patching again for its mods (a mod with a patcher was added, changed,
    /// turned on or off since the last Patch), or null if it doesn't.
    /// </summary>
    public static string? PendingModPatches(GameInstall game)
    {
        var skipped = new List<SkippedPatcher>();
        List<ModPatcher> wanted = ModPatchers.Discover(game, skipped);
        PatchRecord? record = PatchRecord.Read(game);
        var applied = record?.Mods ?? new List<AppliedPatcher>();
        var failed = record?.Failed ?? new List<FailedPatcher>();

        foreach (ModPatcher p in wanted)
        {
            bool done = applied.Any(a => Same(a.Id, a.Version, a.Hash, p)) || failed.Any(f => Same(f.Id, f.Version, f.Hash, p));
            if (!done)
                return $"{p.ModName} {p.Version} changes the game's files, and that change is not applied yet.";
        }
        foreach (AppliedPatcher a in applied)
            if (!wanted.Any(p => p.ModId.Equals(a.Id, StringComparison.OrdinalIgnoreCase)))
                return $"The changes of {a.Id}, which is now off or removed, are still in the game's files.";
        return null;

        static bool Same(string id, string version, string hash, ModPatcher p) =>
            id.Equals(p.ModId, StringComparison.OrdinalIgnoreCase) && version == p.Version && (hash.Length == 0 || hash == p.Hash);
    }

    /// <summary>Puts every original game file back, byte for byte. Returns false if there was nothing to restore.</summary>
    public static bool Restore(GameInstall game)
    {
        PatchRecord? record = PatchRecord.Read(game);
        var names = new List<string> { GameInstall.GameAssemblyName };
        names.AddRange(HookedNames);
        if (record != null)
            names.AddRange(record.Files.Keys.Where(k => !names.Contains(k, StringComparer.OrdinalIgnoreCase)));
        names = names.Where(n => File.Exists(Path.Combine(game.DataDir, n))).ToList();

        if (GetState(game) == PatchState.Patched && !File.Exists(game.BackupPath))
            throw new PatcherException("The game is patched but the backup is missing. Verify the game files in your launcher to restore it.");
        foreach (string name in names)
            EnsureWritable(Path.Combine(game.DataDir, name));

        bool restored = false;
        foreach (string name in names)
        {
            string path = Path.Combine(game.DataDir, name);
            string backup = path + BackupSuffix;
            if (!File.Exists(backup))
                continue;
            byte[] current = File.ReadAllBytes(path);
            if (IsOurs(game, name, current, record))
            {
                byte[] original = File.ReadAllBytes(backup);
                WriteReplacing(path, original);
                restored = true;
            }
            // Otherwise a game update replaced our file: the file on disk is the game's own and
            // the backup is stale.
            File.Delete(backup);
        }
        PatchRecord.Delete(game);
        return restored;
    }

    // ------------------------------------------------------------------ sources

    /// <summary>A file's bytes on disk now, and the game's original bytes for it.</summary>
    private sealed record Source(string Name, byte[] Current, byte[] Original, bool FromBackup);

    private static Source ReadSource(GameInstall game, string name, PatchRecord? record)
    {
        string path = Path.Combine(game.DataDir, name);
        string backup = path + BackupSuffix;
        byte[] current = File.ReadAllBytes(path);
        if (File.Exists(backup) && IsOurs(game, name, current, record))
        {
            byte[] original = File.ReadAllBytes(backup);
            if (record?.Files.GetValueOrDefault(name) is { Original.Length: > 0 } entry && entry.Original != PatchRecord.Hash(original))
                throw new PatcherException($"The backup of {name} is not the file Meridian saved. Verify the game files in your launcher, then repair.");
            return new Source(name, current, original, FromBackup: true);
        }
        // A fresh install, or a game update replaced the file: what is on disk is the original.
        return new Source(name, current, current, FromBackup: false);
    }

    /// <summary>
    /// Whether the file on disk is one Meridian wrote. From the record when there is one; files
    /// patched by Meridian 0.3.3 and older (no record) are recognised as before: the bootstrap marker
    /// in the game assembly, and plain IL with the backup's module id for the hooked assemblies.
    /// </summary>
    private static bool IsOurs(GameInstall game, string name, byte[] current, PatchRecord? record)
    {
        if (record?.Files.GetValueOrDefault(name) is { } entry)
        {
            string hash = PatchRecord.Hash(current);
            if (hash == entry.Patched || hash == entry.Previous)
                return true;
        }
        try
        {
            if (name.Equals(GameInstall.GameAssemblyName, StringComparison.OrdinalIgnoreCase))
            {
                using var module = ReadModule(game, current);
                return IsPatched(module);
            }
            if (HookedNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                string backup = Path.Combine(game.DataDir, name) + BackupSuffix;
                using var now = ReadModule(game, current);
                using var saved = ReadModule(game, File.ReadAllBytes(backup));
                return now.Mvid == saved.Mvid && !ReadyToRun.IsOn(current);
            }
        }
        catch (BadImageFormatException)
        {
        }
        return false;
    }

    // ------------------------------------------------------------------ build

    /// <summary>File name -> new bytes (null: leave the original), and what went into each.</summary>
    private sealed record Build(Dictionary<string, byte[]?> Output, Dictionary<string, List<string>> Changes);

    /// <summary>
    /// Builds, and when writing fails finds which mod patcher caused it by building again with one
    /// more patcher each time. A failure with no mod patchers at all is Meridian's own.
    /// </summary>
    private static Build BuildChecked(GameInstall game, Dictionary<string, Source> sources, List<ModPatcher> active)
    {
        try
        {
            return BuildOnce(game, sources, active);
        }
        catch (PatcherFailure)
        {
            throw;
        }
        catch (Exception e) when (e is not PatcherException)
        {
            if (active.Count == 0)
                throw new PatcherException($"The patched game files could not be written ({e.Message}). Meridian needs an update for this game version.");
            for (int i = 1; i <= active.Count; i++)
            {
                try
                {
                    BuildOnce(game, sources, active.Take(i).ToList());
                }
                catch (PatcherFailure)
                {
                    throw;
                }
                catch (Exception inner) when (inner is not PatcherException)
                {
                    throw new PatcherFailure(active[i - 1], $"the game files it changed can't be written: {inner.Message}", inner);
                }
            }
            throw new PatcherException($"The patched game files could not be written ({e.Message}).");
        }
    }

    private static Build BuildOnce(GameInstall game, Dictionary<string, Source> sources, List<ModPatcher> patchers)
    {
        var changes = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var output = new Dictionary<string, byte[]?>(StringComparer.OrdinalIgnoreCase);
        var targets = patchers.SelectMany(p => p.Targets).ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var resolver = new GameResolver(game.DataDir);
        var modules = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (Source s in sources.Values)
            {
                bool plainIl = ReadyToRun.IsOn(s.Original);
                bool touched = s.Name.Equals(GameInstall.GameAssemblyName, StringComparison.OrdinalIgnoreCase) || targets.Contains(s.Name)
                    || plainIl && HookedNames.Contains(s.Name, StringComparer.OrdinalIgnoreCase);
                if (!touched)
                {
                    output[s.Name] = null;
                    continue;
                }
                ModuleDefinition module = ReadModule(s.Original, resolver);
                resolver.Add(module.Assembly);
                modules[s.Name] = module;
                changes[s.Name] = new List<string>();
                if (plainIl)
                {
                    DropReadyToRun(module);
                    changes[s.Name].Add("plain-il");
                }
            }

            Inject(modules[GameInstall.GameAssemblyName]);
            changes[GameInstall.GameAssemblyName].Insert(0, "meridian");

            foreach (ModPatcher patcher in patchers)
            {
                ModPatchers.Run(patcher, modules, game);
                foreach (string target in patcher.Targets)
                    changes[target].Add("mod:" + patcher.ModId);
            }

            foreach (var (name, module) in modules)
            {
                var stream = new MemoryStream();
                module.Write(stream);
                byte[] bytes = stream.ToArray();
                using (var check = new GameResolver(game.DataDir))
                using (ReadModule(bytes, check)) { } // what we wrote must read back
                output[name] = bytes;
            }
        }
        finally
        {
            foreach (ModuleDefinition module in modules.Values)
                module.Dispose();
        }
        return new Build(output, changes);
    }

    // ------------------------------------------------------------------ commit

    /// <summary>
    /// Writes backups for files that are still the game's own, replaces the changed files, puts
    /// back files no longer changed, then the record. If a file can't be replaced, the ones
    /// already replaced are put back as they were. Returns whether any game file changed.
    /// </summary>
    private static bool Commit(GameInstall game, Dictionary<string, Source> sources, Build build, PatchRecord? old,
        List<ModPatcher> applied, List<FailedPatcher> failed)
    {
        var writes = new List<(string Path, byte[] Bytes, byte[] Previous)>();
        var dropBackups = new List<string>();
        foreach (Source s in sources.Values)
        {
            string path = Path.Combine(game.DataDir, s.Name);
            byte[] wanted = build.Output[s.Name] ?? s.Original;
            // Not changed any more: the backup goes (it is either the original just put back, or
            // stale after a game update replaced the patched file).
            if (build.Output[s.Name] == null && File.Exists(path + BackupSuffix))
                dropBackups.Add(path + BackupSuffix);
            if (!wanted.AsSpan().SequenceEqual(s.Current))
                writes.Add((path, wanted, s.Current));
        }

        // Backups first: a file that is still the game's own is the original to keep.
        foreach (Source s in sources.Values)
            if (build.Output[s.Name] != null && !s.FromBackup)
                WriteReplacing(Path.Combine(game.DataDir, s.Name) + BackupSuffix, s.Original);

        var record = new PatchRecord
        {
            Meridian = typeof(GamePatcher).Assembly.GetName().Version?.ToString(3) ?? "",
            Written = DateTime.UtcNow,
            Mods = applied.Select(p => new AppliedPatcher { Id = p.ModId, Version = p.Version, Hash = p.Hash, Targets = p.Targets.ToList() }).ToList(),
            Failed = failed,
        };
        foreach (Source s in sources.Values)
        {
            if (build.Output[s.Name] is not { } bytes)
                continue;
            string? previous = old?.Files.GetValueOrDefault(s.Name)?.Patched;
            record.Files[s.Name] = new PatchedFile
            {
                Original = PatchRecord.Hash(s.Original),
                Patched = PatchRecord.Hash(bytes),
                Previous = previous != null && previous != PatchRecord.Hash(bytes) ? previous : null,
                Changes = build.Changes[s.Name],
            };
        }
        // The record goes first, naming both the new and the previous patched file, so a run cut
        // short still recognises whichever one is on disk.
        record.Write(game);

        var done = new List<(string Path, byte[] Previous)>();
        try
        {
            foreach (var (path, bytes, previous) in writes)
            {
                WriteReplacing(path, bytes);
                done.Add((path, previous));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (var (path, previous) in done)
            {
                try { WriteReplacing(path, previous); } catch { }
            }
            if (old != null)
                old.Write(game);
            else
                PatchRecord.Delete(game);
            throw new PatcherException($"{Path.GetFileName(writes[done.Count].Path)} could not be written ({e.Message}). The game files were left as they were.");
        }

        foreach (string backup in dropBackups)
            if (File.Exists(backup))
                File.Delete(backup);
        return writes.Count > 0;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Fails early, with a clear message, when the game (or anything else) holds a file open.</summary>
    private static void EnsureWritable(string path)
    {
        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PatcherException("The game's files are in use. Close Ascension Sandbox and try again.");
        }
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

    private static ModuleDefinition ReadModule(GameInstall game, byte[] data) => ReadModule(data, new GameResolver(game.DataDir));

    private static ModuleDefinition ReadModule(byte[] data, IAssemblyResolver resolver) =>
        ModuleDefinition.ReadModule(new MemoryStream(data), new ReaderParameters { ReadSymbols = false, InMemory = true, AssemblyResolver = resolver });

    /// <summary>
    /// Resolves references from the game's data folder, reading each file into memory so no file
    /// stays open, and hands out the modules being patched so patchers see each other's changes.
    /// </summary>
    private sealed class GameResolver(string dataDir) : IAssemblyResolver
    {
        private readonly Dictionary<string, AssemblyDefinition> cache = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> owned = new(StringComparer.OrdinalIgnoreCase);

        public void Add(AssemblyDefinition assembly) => cache[assembly.Name.Name] = assembly;

        public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name, new ReaderParameters());

        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
        {
            if (cache.TryGetValue(name.Name, out AssemblyDefinition? hit))
                return hit;
            string path = Path.Combine(dataDir, name.Name + ".dll");
            if (!File.Exists(path))
                throw new AssemblyResolutionException(name);
            AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path)),
                new ReaderParameters { ReadSymbols = false, InMemory = true, AssemblyResolver = this });
            cache[name.Name] = assembly;
            owned.Add(name.Name);
            return assembly;
        }

        public void Dispose()
        {
            foreach (string name in owned)
                cache[name].Dispose();
            cache.Clear();
        }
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
