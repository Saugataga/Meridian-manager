using Cultivation.Sim.Items;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Meridian;

namespace HeavenDefier.Features;

/// <summary>
/// Endless stock: what the player uses, spends or hands over of a stacking item (materials, seeds,
/// pills, talismans, poisons, trade goods) stays in the bag.
///
/// Nearly everything that takes from a bag goes through Inventory.Take (pills swallowed, talismans
/// thrown, seeds sown, goods sold, gifts, quest hand-ins, offerings) or Inventory.ConsumeMaterial
/// (materials a craft eats). For the player's own bag:
/// - Take still runs as the game wrote it, so whatever was taken goes where the game sends it (the
///   buyer, the quest giver, the furnace); then the same units are put back. When a whole stack
///   left, a copy takes its place and keeps its id (the one that left gets a new one), so belts and
///   loadouts that name the stack still find it.
/// - ConsumeMaterial is answered with the quality the game would have worked out, and nothing leaves.
///
/// Sales and give-aways: the other side gets the goods and pays as usual; the player keeps them.
/// The one move that is not a give-away is the abode's storehouse: what the player puts there is
/// taken back out of the bag once the move is done, so storing never makes copies.
///
/// Gear, manuals, gu, disks and other things that do not stack are never touched: crafts take
/// them to change them and give them back. Losses that do not take from the bag (gu dying of wear,
/// a disk breaking, Discard, theft by raiders) are not held back either.
/// </summary>
[Feature]
internal static class EndlessStockFeature
{
    public const string EndlessFeature = "items.endless-stock";

    private static Settings S => HeavenDefierMod.Settings;

    /// <summary>The stack's place in the bag before Take ran; Active false when the bag is not the player's.</summary>
    private readonly record struct Held(bool Active, int At);

    /// <summary>Put back after a Take: what left, the id of the stack it was put back into, and how many.</summary>
    private readonly record struct Returned(Item Moved, long StackId, int Count);

    private static readonly List<Returned> watched = new();
    private static readonly object gate = new();
    private static bool checkQueued;

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, EndlessFeature, "Cultivation.Sim.Items.Inventory:Take", typeof(EndlessStockFeature),
            prefix: nameof(TakePrefix), postfix: nameof(TakePostfix),
            args: new[] { typeof(World), typeof(List<Item>), typeof(Item), typeof(int) });
        Hooks.Patch(harmony, EndlessFeature, "Cultivation.Sim.Items.Inventory:ConsumeMaterial", typeof(EndlessStockFeature),
            prefix: nameof(ConsumePrefix),
            args: new[] { typeof(List<Item>), typeof(string), typeof(int) });
    }

    private static bool PlayerBag(List<Item> bag) => S.EndlessStock && Game.Player is { } p && ReferenceEquals(bag, p.Inventory);

    private static void TakePrefix(List<Item> bag, Item item, int count, out Held __state)
    {
        __state = default;
        if (count <= 0 || !item.Stackable || !PlayerBag(bag))
            return;
        int at = bag.IndexOf(item);
        if (at >= 0)
            __state = new Held(true, at);
    }

    private static void TakePostfix(World world, List<Item> bag, Item item, Item? __result, Held __state)
    {
        if (!__state.Active || __result == null || __result.Count <= 0)
            return;
        int taken = __result.Count;
        Item stack;
        if (ReferenceEquals(__result, item))
        {
            // The whole stack left the bag: a copy stands in its place under the same id.
            stack = item.CloneUnits(taken);
            stack.Id = item.Id;
            item.Id = world.NextItemId++;
            bag.Insert(Math.Min(__state.At, bag.Count), stack);
        }
        else
        {
            item.Count += taken;
            stack = item;
        }
        Watch(new Returned(__result, stack.Id, taken));
    }

    private static bool ConsumePrefix(List<Item> bag, string materialId, int count, ref double? __result)
    {
        if (count <= 0 || !PlayerBag(bag))
            return true;
        // The game's own reckoning, lowest quality first, with nothing taken away.
        List<Item> stacks = bag.Where(i => i.MaterialId == materialId && i.Kind == ItemKind.Material).OrderBy(i => i.Quality).ToList();
        if (stacks.Sum(i => (long)i.Count) < count)
        {
            __result = null;
            return false;
        }
        double sum = 0;
        int left = count;
        foreach (Item i in stacks)
        {
            int n = Math.Min(left, i.Count);
            sum += n * i.Quality;
            left -= n;
            if (left == 0)
                break;
        }
        __result = sum / count;
        return false;
    }

    /// <summary>Looks once the current action is over at where the taken units went.</summary>
    private static void Watch(Returned r)
    {
        lock (gate)
        {
            watched.Add(r);
            if (checkQueued)
                return;
            checkQueued = true;
        }
        Callable.From(Check).CallDeferred();
    }

    /// <summary>Units that went into the player's own storehouse were a move, not a use: they leave the bag after all.</summary>
    private static void Check()
    {
        List<Returned> list;
        lock (gate)
        {
            list = watched.ToList();
            watched.Clear();
            checkQueued = false;
        }
        if (Game.World is not { } w || Game.Player is not { } p)
            return;
        List<List<Item>> stores = w.Abodes.Values.Where(a => a.OwnerId == p.Id).Select(a => a.Storage).ToList();
        if (stores.Count == 0)
            return;
        bool changed = false;
        foreach (Returned r in list)
        {
            if (stores.FirstOrDefault(s => s.Contains(r.Moved)) is not { } store)
                continue;
            // Take the units back out of the bag. If part of them was already stored again by a
            // later take in the same action, the storehouse gives back that part instead.
            int owed = r.Count;
            if (p.Inventory.FirstOrDefault(i => i.Id == r.StackId) is { } stack)
            {
                int n = Math.Min(owed, stack.Count);
                stack.Count -= n;
                owed -= n;
                if (stack.Count <= 0)
                    p.Inventory.Remove(stack);
            }
            if (owed > 0)
            {
                r.Moved.Count -= Math.Min(owed, r.Moved.Count);
                if (r.Moved.Count <= 0)
                    store.Remove(r.Moved);
            }
            changed = true;
        }
        if (changed)
            Game.RefreshScreen();
    }
}
