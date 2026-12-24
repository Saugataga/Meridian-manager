using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cultivation.Sim.Worlds;

namespace Meridian;

/// <summary>
/// The mod data of one world, held beside the World object (so a save being read in the
/// background, a mirror of another world and the current journey each have their own).
/// </summary>
internal sealed class WorldData
{
    public readonly object Gate = new();

    /// <summary>Mods whose data was read from the file but not asked for this run: written back exactly as read.</summary>
    private readonly Dictionary<string, JsonObject> untouched = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, ModEntry> mods = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The file this data came from could not be used (damaged, or from a newer Meridian); kept aside before it is overwritten.</summary>
    public string? SetAsideOnSave;

    public ModEntry Mod(string id)
    {
        lock (Gate)
        {
            if (mods.TryGetValue(id, out ModEntry? entry))
                return entry;
            entry = new ModEntry(Gate);
            if (untouched.Remove(id, out JsonObject? raw))
                entry.Load(raw);
            mods[id] = entry;
            return entry;
        }
    }

    public bool IsEmpty
    {
        get
        {
            lock (Gate)
                return untouched.Count == 0 && mods.Values.All(m => m.IsEmpty);
        }
    }

    public void Load(JsonObject root)
    {
        if (root["mods"] is not JsonObject list)
            return;
        foreach (var (id, node) in list)
            if (node is JsonObject obj)
                untouched[id] = (JsonObject)obj.DeepClone();
    }

    public JsonObject ToJson(World world)
    {
        lock (Gate)
        {
            var list = new JsonObject();
            foreach (var (id, raw) in untouched.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
                list[id] = raw.DeepClone();
            foreach (var (id, entry) in mods.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            {
                entry.Prune(world);
                if (!entry.IsEmpty)
                    list[id] = entry.ToJson(id);
            }
            return new JsonObject
            {
                ["format"] = SaveStore.Format,
                ["meridian"] = MeridianInfo.VersionText,
                ["game"] = Game.Version,
                ["seed"] = world.Seed.ToString(),
                ["year"] = world.Date.Year,
                ["saved"] = DateTime.UtcNow.ToString("o"),
                ["mods"] = list,
            };
        }
    }
}

/// <summary>One mod's data in one world: a bag for the world, and bags per object kind and id.</summary>
internal sealed class ModEntry
{
    private readonly object gate;
    private readonly Dictionary<string, Dictionary<string, DataBag>> kinds = new(StringComparer.Ordinal);

    public ModEntry(object gate)
    {
        this.gate = gate;
        World = new DataBag(gate);
    }

    public DataBag World { get; }

    public DataBag Get(string kind, string id)
    {
        lock (gate)
        {
            if (!kinds.TryGetValue(kind, out var bags))
                kinds[kind] = bags = new Dictionary<string, DataBag>(StringComparer.Ordinal);
            if (!bags.TryGetValue(id, out DataBag? bag))
                bags[id] = bag = new DataBag(gate);
            return bag;
        }
    }

    public void Remove(string kind, string id)
    {
        lock (gate)
            if (kinds.TryGetValue(kind, out var bags))
                bags.Remove(id);
    }

    public bool IsEmpty => World.Count == 0 && kinds.Values.All(b => b.Values.All(x => x.Count == 0));

    public void Load(JsonObject obj)
    {
        foreach (var (kind, node) in obj)
        {
            if (node is not JsonObject inner)
                continue;
            if (kind == SaveStore.WorldKey)
            {
                World.Load(inner);
                continue;
            }
            foreach (var (id, bagNode) in inner)
                if (bagNode is JsonObject bagObj)
                    Get(kind, id).Load(bagObj);
        }
    }

    /// <summary>
    /// Drops the data of people, sects, places, abodes and prisons the game has removed from the
    /// world. Ids are never reused by the game (they count up), so stale data can't attach to a
    /// newcomer; this only keeps the file from growing over a long journey.
    /// </summary>
    public void Prune(World world)
    {
        foreach (var (kind, bags) in kinds)
        {
            Func<string, bool>? alive = kind switch
            {
                SaveStore.Characters => id => int.TryParse(id, out int n) && world.Characters.ContainsKey(n),
                SaveStore.Factions => id => int.TryParse(id, out int n) && world.Factions.ContainsKey(n),
                SaveStore.Locations => id => int.TryParse(id, out int n) && n >= 0 && n < world.Map.Locations.Count,
                SaveStore.Abodes => id => int.TryParse(id, out int n) && world.Abodes.ContainsKey(n),
                SaveStore.Prisons => id => int.TryParse(id, out int n) && world.Prisons.Any(p => p.Id == n),
                _ => null, // items and kinds from a newer Meridian: kept
            };
            foreach (string id in bags.Keys.ToList())
                if (bags[id].Count == 0 || alive != null && !alive(id))
                    bags.Remove(id);
        }
    }

    public JsonObject ToJson(string modId)
    {
        var obj = new JsonObject();
        if (World.Count > 0)
            obj[SaveStore.WorldKey] = World.ToJson(modId);
        foreach (var (kind, bags) in kinds.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var inner = new JsonObject();
            foreach (var (id, bag) in bags.OrderBy(kv => kv.Key.Length).ThenBy(kv => kv.Key, StringComparer.Ordinal))
                if (bag.Count > 0)
                    inner[id] = bag.ToJson(modId);
            if (inner.Count > 0)
                obj[kind] = inner;
        }
        return obj;
    }
}

/// <summary>
/// Reads and writes the sidecar files. Format (version 1):
/// <code>
/// { "format": 1, "meridian": "0.3.4", "game": "0.14.11", "seed": "123", "year": 40, "saved": "...",
///   "mods": { "&lt;mod id&gt;": { "world": { key: value },
///                              "characters": { "&lt;id&gt;": { key: value } },
///                              "items": {...}, "factions": {...}, "locations": {...}, "abodes": {...}, "prisons": {...} } } }
/// </code>
/// </summary>
internal static class SaveStore
{
    public const int Format = 1;
    public const string WorldKey = "world";
    public const string Characters = "characters";
    public const string Items = "items";
    public const string Factions = "factions";
    public const string Locations = "locations";
    public const string Abodes = "abodes";
    public const string Prisons = "prisons";

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly ConditionalWeakTable<World, WorldData> table = new();

    public static WorldData For(World world) => table.GetValue(world, _ => new WorldData());

    public static string SidecarOf(string savePath) => savePath + ModData.FileSuffix;

    /// <summary>After the game read a save: attach the data from its sidecar, if any. Never writes.</summary>
    public static void Loaded(World world, string savePath)
    {
        string path = SidecarOf(savePath);
        if (!File.Exists(path))
        {
            table.AddOrUpdate(world, new WorldData());
            return;
        }
        var data = new WorldData();
        try
        {
            JsonNode? root = JsonNode.Parse(File.ReadAllText(path));
            if (root is not JsonObject obj)
                throw new JsonException("it is not a JSON object");
            int format = obj["format"]?.GetValue<int>() ?? 0;
            string? seed = obj["seed"]?.GetValue<string>();
            if (format > Format)
            {
                Log.Warn($"{Path.GetFileName(path)} was written by a newer Meridian (format {format}); mod data starts empty and the file is kept as {Path.GetFileName(path)}.newer at the next save.");
                data.SetAsideOnSave = ".newer";
            }
            else if (seed != null && seed != world.Seed.ToString())
            {
                Log.Warn($"{Path.GetFileName(path)} belongs to another world (seed {seed}); mod data starts empty and the file is kept as {Path.GetFileName(path)}.other at the next save.");
                data.SetAsideOnSave = ".other";
            }
            else
            {
                data.Load(obj);
            }
        }
        catch (Exception e)
        {
            Log.Warn($"{Path.GetFileName(path)} could not be read ({e.Message}); mod data starts empty and the file is kept as {Path.GetFileName(path)}.bad at the next save.");
            data = new WorldData { SetAsideOnSave = ".bad" };
        }
        table.AddOrUpdate(world, data);
    }

    /// <summary>When the game writes a world to <paramref name="savePath"/>: write its mod data beside it, or remove a stale sidecar.</summary>
    public static void Saving(World world, string savePath)
    {
        string path = SidecarOf(savePath);
        table.TryGetValue(world, out WorldData? data);
        if (data?.SetAsideOnSave is { } suffix && File.Exists(path))
        {
            File.Copy(path, path + suffix, overwrite: true);
            data.SetAsideOnSave = null;
        }
        if (data == null || data.IsEmpty)
        {
            if (File.Exists(path))
                File.Delete(path); // a save of this world without mod data must not pick up an older file's
            return;
        }
        WriteDurably(path, data.ToJson(world).ToJsonString());
    }

    /// <summary>The game copied a save (to a slot, or a journey into its world's record): the sidecar goes along.</summary>
    public static void Copied(string src, string dest)
    {
        string from = SidecarOf(src), to = SidecarOf(dest);
        if (File.Exists(from))
            WriteDurably(to, File.ReadAllText(from));
        else if (File.Exists(to))
            File.Delete(to);
    }

    public static void Deleted(string savePath)
    {
        string path = SidecarOf(savePath);
        if (File.Exists(path))
            File.Delete(path);
    }

    /// <summary>Written to a temporary file, flushed to disk, then moved over the old one, as the game writes its saves.</summary>
    private static void WriteDurably(string path, string text)
    {
        string temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }
}
