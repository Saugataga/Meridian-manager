using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Items;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;

namespace Meridian;

/// <summary>
/// Per-save data for mods: values tied to one journey and to the people, items, sects and places in
/// it, kept in a file next to the game's save (&lt;save&gt;.meridian.json) and loaded with it. Each mod
/// sees only its own values (they are filed under its id), so two mods can use the same key.
///
/// <code>
/// DataBag hero = ModData.Of(Game.Player!);
/// hero.Set("slay", true);
/// bool slay = hero.Get("slay", false);
/// int visits = ModData.Of(Game.World!).Get("visits", 0);
/// </code>
///
/// Values are anything System.Text.Json can write (numbers, strings, lists, small classes). The
/// object you Set, or got from Get, is the one written at the next save, so changing a list you got
/// from Get is enough. Data is kept per object id: when the game removes a person, sect, abode or
/// prison from the world, its data goes at the next save. Items have no registry, so item data stays
/// until the mod removes it. Data of mods that are not installed or turned off is kept untouched.
/// See docs/save-data.md.
/// </summary>
public static class ModData
{
    /// <summary>Added to the save file's path: "Name-2026.save" -> "Name-2026.save.meridian.json".</summary>
    public const string FileSuffix = ".meridian.json";

    /// <summary>
    /// The game is about to save this world. Put anything you keep elsewhere into ModData now.
    /// Main thread. Also <see cref="Mod.OnSaving"/>.
    /// </summary>
    public static event Action<World>? Saving;

    /// <summary>
    /// A world became the current journey (loaded, new, or back from a slot) and its mod data is
    /// ready: empty for a new world or a save made without Meridian. Main thread. Also <see cref="Mod.OnLoaded"/>.
    /// </summary>
    public static event Action<World>? Loaded;

    /// <summary>The calling mod's data for the whole world.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DataBag Of(World world) => For(Assembly.GetCallingAssembly()).Of(world);

    /// <summary>The calling mod's data for a character of the current journey.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DataBag Of(Character character) => For(Assembly.GetCallingAssembly()).Of(character);

    /// <summary>The calling mod's data for a character of the given world.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DataBag Of(Character character, World world) => For(Assembly.GetCallingAssembly()).Of(character, world);

    /// <summary>The calling mod's data for an item of the current journey.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DataBag Of(Item item) => For(Assembly.GetCallingAssembly()).Of(item);

    /// <summary>The calling mod's data for a sect or other faction of the current journey.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DataBag Of(Faction faction) => For(Assembly.GetCallingAssembly()).Of(faction);

    /// <summary>The calling mod's data for a place on the map of the current journey.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DataBag Of(Location location) => For(Assembly.GetCallingAssembly()).Of(location);

    /// <summary>The calling mod's data for an abode (kept by the place it stands on).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DataBag Of(Abode abode) => For(Assembly.GetCallingAssembly()).Of(abode);

    /// <summary>The calling mod's data for a prison of the current journey.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DataBag Of(Prison prison) => For(Assembly.GetCallingAssembly()).Of(prison);

    /// <summary>
    /// Data filed under a given mod id. For helper libraries called from several mods, or to read
    /// another mod's data on purpose. A mod's own code can use <see cref="Mod.Data"/> or the
    /// static Of methods.
    /// </summary>
    public static ModDataScope For(string modId)
    {
        if (string.IsNullOrWhiteSpace(modId))
            throw new ArgumentException("A mod id is needed.", nameof(modId));
        lock (scopes)
        {
            if (!scopes.TryGetValue(modId, out ModDataScope? scope))
                scopes[modId] = scope = new ModDataScope(modId);
            return scope;
        }
    }

    private static readonly Dictionary<string, ModDataScope> scopes = new(StringComparer.OrdinalIgnoreCase);

    private static ModDataScope For(Assembly caller) =>
        Loader.ModLoader.ModIdOf(caller) is { } id
            ? For(id)
            : throw new InvalidOperationException(
                $"ModData.Of was called from {caller.GetName().Name}, which is not a loaded mod. Use ModData.For(\"<mod id>\") or your mod's Data property.");

    internal static void RaiseSaving(World world)
    {
        RaiseGuarded(Saving, world, nameof(Saving));
        Loader.ModLoader.ForEachLoaded("OnSaving", m => m.OnSaving(world));
    }

    internal static void RaiseLoaded(World world)
    {
        RaiseGuarded(Loaded, world, nameof(Loaded));
        Loader.ModLoader.ForEachLoaded("OnLoaded", m => m.OnLoaded(world));
    }

    private static void RaiseGuarded(Action<World>? handlers, World world, string name)
    {
        if (handlers == null)
            return;
        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<World>)handler)(world);
            }
            catch (Exception e)
            {
                Log.Error($"A ModData.{name} handler from {handler.Method.DeclaringType?.Assembly.GetName().Name} failed.", e);
            }
        }
    }
}

/// <summary>One mod's data, from <see cref="ModData.For(string)"/> or <see cref="Mod.Data"/>.</summary>
public sealed class ModDataScope
{
    internal ModDataScope(string modId) => ModId = modId;

    /// <summary>The id the data is filed under.</summary>
    public string ModId { get; }

    public DataBag Of(World world) => Store(world).Mod(ModId).World;

    public DataBag Of(Character character) => Of(character, CurrentWorld());

    public DataBag Of(Character character, World world) =>
        character.Id == 0 ? Transient("a character not yet in the world") : Store(world).Mod(ModId).Get(SaveStore.Characters, character.Id.ToString());

    public DataBag Of(Item item) => Of(item, CurrentWorld());

    public DataBag Of(Item item, World world) =>
        item.Id == 0 ? Transient("an item without an id (not yet owned by anyone)") : Store(world).Mod(ModId).Get(SaveStore.Items, item.Id.ToString());

    public DataBag Of(Faction faction) => Store(CurrentWorld()).Mod(ModId).Get(SaveStore.Factions, faction.Id.ToString());

    public DataBag Of(Location location) => Store(CurrentWorld()).Mod(ModId).Get(SaveStore.Locations, location.Id.ToString());

    public DataBag Of(Abode abode) => Store(CurrentWorld()).Mod(ModId).Get(SaveStore.Abodes, abode.LocationId.ToString());

    public DataBag Of(Prison prison) => Store(CurrentWorld()).Mod(ModId).Get(SaveStore.Prisons, prison.Id.ToString());

    /// <summary>Drops this mod's data for an item now (item data is never dropped on its own).</summary>
    public void Forget(Item item) => Store(CurrentWorld()).Mod(ModId).Remove(SaveStore.Items, item.Id.ToString());

    private static WorldData Store(World world) => SaveStore.For(world ?? throw new ArgumentNullException(nameof(world)));

    private static World CurrentWorld() =>
        Game.World ?? throw new InvalidOperationException("No journey is loaded, so there is no save to keep mod data in.");

    private readonly HashSet<string> warned = new();

    /// <summary>A bag that works but is never saved, for objects the game has not numbered yet.</summary>
    private DataBag Transient(string what)
    {
        lock (warned)
            if (warned.Add(what))
                Log.Warn($"{ModId} keeps mod data on {what}; it is not saved.");
        return new DataBag(new object());
    }
}

/// <summary>
/// A set of named values for one mod and one object. Thread-safe. Don't keep a bag across journeys:
/// ask ModData for it again after <see cref="ModData.Loaded"/>.
/// </summary>
public sealed class DataBag
{
    private sealed class Slot
    {
        public JsonNode? Raw;
        public object? Value;
    }

    private readonly object gate;
    private readonly Dictionary<string, Slot> values = new(StringComparer.Ordinal);

    internal DataBag(object gate) => this.gate = gate;

    /// <summary>The value under <paramref name="key"/>, or <paramref name="fallback"/> when there is none or it can't be read as T.</summary>
    public T Get<T>(string key, T fallback = default!) => TryGet(key, out T value) ? value : fallback;

    public bool TryGet<T>(string key, out T value)
    {
        lock (gate)
        {
            value = default!;
            if (!values.TryGetValue(key, out Slot? slot))
                return false;
            if (slot.Value is T typed)
            {
                value = typed;
                return true;
            }
            try
            {
                JsonNode? node = slot.Raw ?? (slot.Value == null ? null : JsonSerializer.SerializeToNode(slot.Value, slot.Value.GetType(), SaveStore.Json));
                if (node == null)
                    return false;
                T? read = node.Deserialize<T>(SaveStore.Json);
                if (read == null)
                    return false;
                if (slot.Value == null)
                    slot.Value = read; // reference values stay live: changes to them are saved
                value = read;
                return true;
            }
            catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
            {
                return false;
            }
        }
    }

    /// <summary>Stores a value (null removes the key). It is written at the next save.</summary>
    public void Set<T>(string key, T value)
    {
        lock (gate)
        {
            if (value == null)
                values.Remove(key);
            else
                values[key] = new Slot { Value = value };
        }
    }

    public bool Has(string key)
    {
        lock (gate)
            return values.ContainsKey(key);
    }

    public bool Remove(string key)
    {
        lock (gate)
            return values.Remove(key);
    }

    public void Clear()
    {
        lock (gate)
            values.Clear();
    }

    public IReadOnlyList<string> Keys
    {
        get
        {
            lock (gate)
                return values.Keys.ToList();
        }
    }

    public int Count
    {
        get
        {
            lock (gate)
                return values.Count;
        }
    }

    internal void Load(JsonObject obj)
    {
        foreach (var (key, node) in obj)
            values[key] = new Slot { Raw = node?.DeepClone() };
    }

    /// <summary>Writes every value; one that can't be written keeps its last saved form and is reported.</summary>
    internal JsonObject ToJson(string modId)
    {
        var obj = new JsonObject();
        foreach (var (key, slot) in values)
        {
            JsonNode? node = slot.Raw?.DeepClone();
            if (slot.Value != null)
            {
                try
                {
                    node = JsonSerializer.SerializeToNode(slot.Value, slot.Value.GetType(), SaveStore.Json);
                }
                catch (Exception e)
                {
                    Log.Error($"{modId}: the mod data \"{key}\" ({slot.Value.GetType().Name}) could not be saved: {e.Message}");
                }
            }
            if (node != null)
                obj[key] = node;
        }
        return obj;
    }
}
