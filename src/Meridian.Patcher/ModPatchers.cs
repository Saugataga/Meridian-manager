using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using Mono.Cecil;

namespace Meridian.Patcher;

/// <summary>
/// A mod's install-time patcher, declared in its manifest.json:
/// <code>
/// "patcher": {
///   "assembly": "patcher/MyMod.Patcher.dll",
///   "targets": [ "Cultivation.Sim.dll" ],
///   "type": "MyMod.Patcher.GamePatch"      (optional)
/// },
/// "priority": 0                            (optional; lower runs first)
/// </code>
/// The patcher DLL exposes one public static method
/// <c>Patch(ModuleDefinition module)</c> or
/// <c>Patch(ModuleDefinition module, IReadOnlyDictionary&lt;string, string&gt; info)</c>,
/// called once per target, in the order the targets are listed, on the game's original assembly
/// (never on an already patched one). See docs/patchers.md.
/// </summary>
public sealed record ModPatcher(
    string ModId,
    string ModName,
    string Version,
    string ModDir,
    string AssemblyPath,
    string? TypeName,
    IReadOnlyList<string> Targets,
    int Priority,
    IReadOnlyList<string> Dependencies)
{
    /// <summary>SHA-256 of the patcher DLL, recorded so a changed patcher is re-applied.</summary>
    public string Hash => hash ??= File.Exists(AssemblyPath) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(AssemblyPath))) : "";

    private string? hash;
}

/// <summary>A mod with a patcher that is not run, and why.</summary>
public sealed record SkippedPatcher(string ModId, string Version, string Reason);

/// <summary>Finds enabled mods with patchers, orders them, and runs them.</summary>
public static class ModPatchers
{
    private static readonly JsonDocumentOptions DocOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>
    /// Enabled mods with a patcher, in the order they run: a mod after the mods it depends on
    /// (optional dependencies too), then by "priority" (lower first), then by id. Mods that the
    /// loader would skip (missing or turned-off requirement, dependency cycle, bad patcher entry)
    /// are returned in <paramref name="skipped"/> and not run.
    /// </summary>
    public static List<ModPatcher> Discover(GameInstall game, List<SkippedPatcher> skipped)
    {
        string modsDir = Path.Combine(game.MeridianDir, "mods");
        if (!Directory.Exists(modsDir))
            return new List<ModPatcher>();

        HashSet<string> disabled = DisabledIds(game);
        var all = new Dictionary<string, (string Version, bool Enabled)>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<(ModPatcher Patcher, List<(string Id, string? Version, bool Optional)> Deps)>();

        foreach (string dir in Directory.GetDirectories(modsDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            if (Path.GetFileName(dir).StartsWith('.'))
                continue;
            string manifestPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifestPath))
                continue;
            JsonElement root;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifestPath), DocOptions);
                root = doc.RootElement.Clone();
            }
            catch (Exception)
            {
                continue; // the Manager and the loader report broken manifests
            }
            if (root.ValueKind != JsonValueKind.Object || Str(root, "id") is not { Length: > 0 } id || all.ContainsKey(id))
                continue; // duplicates: the first folder wins, as in the loader

            string version = Str(root, "version") ?? "0.0.0";
            bool enabled = !disabled.Contains(id);
            all[id] = (version, enabled);
            if (!enabled || Prop(root, "patcher") is not { } patcher)
                continue;

            var deps = new List<(string, string?, bool)>();
            if (Prop(root, "dependencies") is { ValueKind: JsonValueKind.Array } depArray)
                foreach (JsonElement dep in depArray.EnumerateArray())
                    if (dep.ValueKind == JsonValueKind.Object && Str(dep, "id") is { Length: > 0 } depId)
                        deps.Add((depId, Str(dep, "version"), Prop(dep, "optional") is { ValueKind: JsonValueKind.True }));

            string? problem = ReadPatcher(game, dir, patcher, out string assembly, out string? type, out List<string> targets);
            if (problem != null)
            {
                skipped.Add(new SkippedPatcher(id, version, problem));
                continue;
            }
            int priority = Prop(root, "priority") is { ValueKind: JsonValueKind.Number } p && p.TryGetInt32(out int pr) ? pr : 0;
            candidates.Add((new ModPatcher(id, Str(root, "name") ?? id, version, dir, assembly, type, targets, priority,
                deps.Select(d => d.Item1).ToList()), deps));
        }

        // Requirements, as the loader checks them: a patch for a mod that won't load would be dead weight.
        var usable = new List<ModPatcher>();
        foreach (var (patcher, deps) in candidates)
        {
            string? problem = null;
            foreach (var (depId, depVersion, optional) in deps.Where(d => !d.Optional))
            {
                if (!all.TryGetValue(depId, out var target))
                    problem ??= $"needs mod {depId}, which is not installed";
                else if (!target.Enabled)
                    problem ??= $"needs mod {depId}, which is turned off";
                else if (!AtLeast(target.Version, depVersion))
                    problem ??= $"needs {depId} {depVersion} or newer (installed: {target.Version})";
            }
            if (problem != null)
                skipped.Add(new SkippedPatcher(patcher.ModId, patcher.Version, problem));
            else
                usable.Add(patcher);
        }

        return Order(usable, skipped);
    }

    /// <summary>Kahn's algorithm; among the mods that are free to run, the lowest priority, then id, goes first.</summary>
    private static List<ModPatcher> Order(List<ModPatcher> patchers, List<SkippedPatcher> skipped)
    {
        var byId = patchers.ToDictionary(p => p.ModId, StringComparer.OrdinalIgnoreCase);
        var waitingOn = patchers.ToDictionary(p => p, p => p.Dependencies.Where(byId.ContainsKey).Select(d => byId[d]).Distinct().ToHashSet());
        var ordered = new List<ModPatcher>();
        while (waitingOn.Count > 0)
        {
            ModPatcher? next = waitingOn.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key)
                .OrderBy(p => p.Priority).ThenBy(p => p.ModId, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (next == null)
            {
                foreach (ModPatcher stuck in waitingOn.Keys)
                    skipped.Add(new SkippedPatcher(stuck.ModId, stuck.Version, "dependency cycle"));
                break;
            }
            ordered.Add(next);
            waitingOn.Remove(next);
            foreach (HashSet<ModPatcher> set in waitingOn.Values)
                set.Remove(next);
        }
        return ordered;
    }

    private static string? ReadPatcher(GameInstall game, string modDir, JsonElement patcher, out string assembly, out string? type, out List<string> targets)
    {
        assembly = "";
        type = null;
        targets = new List<string>();
        if (patcher.ValueKind != JsonValueKind.Object)
            return "its \"patcher\" entry is not an object";
        if (Str(patcher, "assembly") is not { Length: > 0 } relative)
            return "its \"patcher\" entry has no \"assembly\"";
        string full = Path.GetFullPath(Path.Combine(modDir, relative));
        if (!full.StartsWith(Path.GetFullPath(modDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return "its patcher assembly points outside the mod's folder";
        if (!File.Exists(full))
            return $"its patcher assembly {relative} is missing";
        assembly = full;
        type = Str(patcher, "type");

        if (Prop(patcher, "targets") is not { ValueKind: JsonValueKind.Array } array || array.GetArrayLength() == 0)
            return "its \"patcher\" entry lists no \"targets\"";
        foreach (JsonElement t in array.EnumerateArray())
        {
            string name = t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
            if (CheckTarget(game, name) is { } why)
                return why;
            if (!targets.Contains(name, StringComparer.OrdinalIgnoreCase))
                targets.Add(name);
        }
        return null;
    }

    /// <summary>Only the game's own assemblies can be patched: not the .NET runtime, Godot's interop or Meridian.</summary>
    internal static string? CheckTarget(GameInstall game, string name)
    {
        if (name.Length == 0 || name != Path.GetFileName(name) || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            return $"patcher target \"{name}\" is not a .dll file name";
        string[] refused = ["System.", "Microsoft.", "mscorlib", "netstandard", "GodotSharp", "GodotPlugins", "Meridian", "0Harmony", "Mono.Cecil"];
        if (refused.Any(r => name.StartsWith(r, StringComparison.OrdinalIgnoreCase)))
            return $"patcher target {name} is not one of the game's own assemblies";
        if (!File.Exists(Path.Combine(game.DataDir, name)))
            return $"patcher target {name} is not in the game's data folder";
        return null;
    }

    /// <summary>
    /// Runs one mod's patcher on the modules it asked for. The patcher is loaded in its own load
    /// context (unloaded afterwards, so its DLL is never locked); Mono.Cecil is shared with this
    /// process so the modules it receives are the ones that get written.
    /// </summary>
    internal static void Run(ModPatcher patcher, IReadOnlyDictionary<string, ModuleDefinition> modules, GameInstall game)
    {
        var context = new PatcherLoadContext(patcher.AssemblyPath);
        try
        {
            Assembly assembly = context.LoadFromStream(new MemoryStream(File.ReadAllBytes(patcher.AssemblyPath)));
            MethodInfo entry = FindEntry(assembly, patcher);
            foreach (string target in patcher.Targets)
            {
                var info = new Dictionary<string, string>
                {
                    ["target"] = target,
                    ["modId"] = patcher.ModId,
                    ["modVersion"] = patcher.Version,
                    ["modDir"] = patcher.ModDir,
                    ["gameDir"] = game.GameDir,
                    ["dataDir"] = game.DataDir,
                    ["meridian"] = typeof(ModPatchers).Assembly.GetName().Version?.ToString(3) ?? "",
                };
                object?[] args = entry.GetParameters().Length == 1 ? [modules[target]] : [modules[target], info];
                try
                {
                    entry.Invoke(null, args);
                }
                catch (TargetInvocationException e) when (e.InnerException != null)
                {
                    throw new PatcherFailure(patcher, $"{e.InnerException.GetType().Name} while patching {target}: {e.InnerException.Message}", e.InnerException);
                }
            }
        }
        catch (PatcherFailure)
        {
            throw;
        }
        catch (Exception e)
        {
            throw new PatcherFailure(patcher, e.Message, e);
        }
        finally
        {
            context.Unload();
        }
    }

    private static MethodInfo FindEntry(Assembly assembly, ModPatcher patcher)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            types = e.Types.OfType<Type>().ToArray();
        }
        if (patcher.TypeName != null)
        {
            types = types.Where(t => t.FullName == patcher.TypeName).ToArray();
            if (types.Length == 0)
                throw new InvalidOperationException($"the patcher type {patcher.TypeName} was not found in {Path.GetFileName(patcher.AssemblyPath)}");
        }
        List<MethodInfo> entries = types
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(IsEntry)
            .ToList();
        return entries.Count switch
        {
            1 => entries[0],
            0 => throw new InvalidOperationException($"{Path.GetFileName(patcher.AssemblyPath)} has no public static Patch(ModuleDefinition) method"),
            _ => throw new InvalidOperationException($"{Path.GetFileName(patcher.AssemblyPath)} has {entries.Count} Patch methods; set \"type\" in the manifest's patcher entry"),
        };
    }

    private static bool IsEntry(MethodInfo m)
    {
        if (m.Name != "Patch" || m.ReturnType != typeof(void))
            return false;
        ParameterInfo[] p = m.GetParameters();
        return (p.Length == 1 || p.Length == 2 && p[1].ParameterType.IsAssignableFrom(typeof(Dictionary<string, string>)))
            && p[0].ParameterType == typeof(ModuleDefinition);
    }

    /// <summary>The ids in config/meridian.json DisabledMods (what the Manager's switches write).</summary>
    public static HashSet<string> DisabledIds(GameInstall game)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string path = Path.Combine(game.MeridianDir, "config", "meridian.json");
        try
        {
            if (!File.Exists(path))
                return set;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path), DocOptions);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && Prop(doc.RootElement, "DisabledMods") is { ValueKind: JsonValueKind.Array } arr)
                foreach (JsonElement item in arr.EnumerateArray())
                    if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } id)
                        set.Add(id);
        }
        catch (Exception)
        {
            // A broken config turns nothing off, as in the loader.
        }
        return set;
    }

    private static JsonElement? Prop(JsonElement obj, string name)
    {
        foreach (JsonProperty p in obj.EnumerateObject())
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return p.Value;
        return null;
    }

    private static string? Str(JsonElement obj, string name) =>
        Prop(obj, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static bool AtLeast(string? actual, string? minimum)
    {
        Version? min = Parse(minimum);
        if (min == null)
            return true;
        Version? act = Parse(actual);
        return act != null && act >= min;
    }

    private static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        string core = text.Split('-', '+')[0].Trim().TrimStart('v', 'V');
        if (!Version.TryParse(core.Contains('.') ? core : core + ".0", out Version? v))
            return null;
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
    }

    /// <summary>Loads a patcher and its own dependencies from its folder; Mono.Cecil and the framework come from this process.</summary>
    private sealed class PatcherLoadContext(string patcherPath) : AssemblyLoadContext("meridian-patcher", isCollectible: true)
    {
        private readonly string dir = Path.GetDirectoryName(patcherPath)!;

        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == null || name.Name.StartsWith("Mono.Cecil", StringComparison.OrdinalIgnoreCase))
                return null; // shared with the patcher host
            string candidate = Path.Combine(dir, name.Name + ".dll");
            if (File.Exists(candidate) && Default.Assemblies.All(a => a.GetName().Name != name.Name))
                return LoadFromStream(new MemoryStream(File.ReadAllBytes(candidate)));
            return null;
        }
    }
}

/// <summary>A mod's patcher threw, or produced an assembly that can't be written.</summary>
public sealed class PatcherFailure(ModPatcher patcher, string message, Exception? inner = null) : Exception(message, inner)
{
    public ModPatcher Patcher { get; } = patcher;
}
