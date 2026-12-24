using Cultivation.Sim;
using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Core;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Items;
using Cultivation.Sim.Professions;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;

namespace HeavenDefier;

/// <summary>
/// Puts things in a character's bag the way the game does: every item is made by the game's own
/// factory (<see cref="MaterialDef.CreateItem"/>, <see cref="CraftingRules.MakeItem"/>,
/// <see cref="ItemUse.MakeManual"/>, <see cref="HeavenTreasures"/>) and goes in through
/// <see cref="Inventory.Add"/>, so a stack of the same thing and quality merges as it would in play.
/// </summary>
internal static class ItemEdits
{
    /// <summary>The most one Add gives of a thing that stacks.</summary>
    public const int MaxStack = 1_000_000;

    /// <summary>Things that do not stack (gear, manuals, treasures) are added one by one, at most this many at a time.</summary>
    public const int MaxPieces = 100;

    /// <summary>The work an added material or crafted good is of; each value names itself through Item.QualityName.</summary>
    public static readonly (string Name, double Value)[] Qualities =
    {
        ("Crude", 0.2), ("Common", 0.45), ("Fine", 0.7), ("Superior", 0.9), ("Flawless", 1.0),
    };

    /// <summary>What a recipe may make here: the kinds the crafts turn out as items in their own right.</summary>
    private static readonly HashSet<ItemKind> MadeKinds = new()
    {
        ItemKind.Pill, ItemKind.Talisman, ItemKind.Poison, ItemKind.Weapon, ItemKind.Armor,
        ItemKind.Accessory, ItemKind.FormationDisk, ItemKind.Puppet, ItemKind.Tool,
    };

    private static Settings S => HeavenDefierMod.Settings;

    public static int Amount => Math.Clamp(S.ItemAmount, 1, MaxStack);

    public static double Quality => Qualities[Math.Clamp(S.ItemQuality, 0, Qualities.Length - 1)].Value;

    public static string QualityText => Qualities[Math.Clamp(S.ItemQuality, 0, Qualities.Length - 1)].Name;

    /// <summary>Every material in the game's catalog (worked and mortal-refined materials are made by crafts, not listed).</summary>
    public static IEnumerable<MaterialDef> Catalog => GameData.Materials.Where(m => !m.Id.Contains('~'));

    /// <summary>A recipe whose output is a whole item <see cref="CraftingRules.MakeItem"/> makes as the crafts do.</summary>
    public static bool Makeable(Design d) => MadeKinds.Contains(d.Output) && d.ProductMaterialId == null;

    public static string KindName(ItemKind k) => k switch
    {
        ItemKind.FormationDisk => "Formation disk",
        ItemKind.TradeGood => "Trade good",
        ItemKind.EssenceBlood => "Essence blood",
        ItemKind.HeavenTreasure => "Heaven treasure",
        ItemKind.BeastEgg => "Beast egg",
        _ => k.ToString(),
    };

    // --- Adding -----------------------------------------------------------------------------------

    /// <summary>
    /// Makes <paramref name="amount"/> of something with <paramref name="make"/> (given a count) and
    /// puts it in the bag. Returns the item it landed in and how many were added.
    /// </summary>
    private static (Item Item, int Added) Give(World w, Character c, Func<int, Item> make, int amount)
    {
        amount = Math.Clamp(amount, 1, MaxStack);
        Item first = make(1);
        if (first.Stackable)
        {
            Item lot = make(amount);
            // A stack's count is an int: never push one past it.
            Item? stack = c.Inventory.FirstOrDefault(i => Inventory.SameStack(i, lot));
            if (stack != null)
            {
                lot.Count = (int)Math.Min(lot.Count, Math.Max(0L, int.MaxValue - (long)stack.Count));
                if (lot.Count == 0)
                    return (stack, 0);
            }
            return (Inventory.Add(w, c.Inventory, lot), lot.Count);
        }

        int pieces = Math.Min(amount, MaxPieces);
        Item last = Inventory.Add(w, c.Inventory, first);
        for (int i = 1; i < pieces; i++)
            last = Inventory.Add(w, c.Inventory, make(1));
        return (last, pieces);
    }

    public static string AddMaterial(World w, Character c, MaterialDef m) =>
        Said(c, Give(w, c, n => m.CreateItem(n, Quality), Amount));

    public static string AddMade(World w, Character c, Design d) =>
        Said(c, Give(w, c, n => CraftingRules.MakeItem(d, Quality, d.CreatorId, n), Amount));

    /// <summary>One manual: a manual teaches its art, so copies would only fill the bag. The Amount is not used.</summary>
    public static string AddManual(World w, Character c, Technique t) =>
        Said(c, Give(w, c, _ => ItemUse.MakeManual(t), 1));

    public static string AddRootTreasure(World w, Character c, int elements, Element? single) =>
        Said(c, Give(w, c, _ => HeavenTreasures.MakeRoot(w.Rng, elements, single), Amount));

    public static string AddBodyTreasure(World w, Character c, PhysiqueDef def) =>
        Said(c, Give(w, c, _ => HeavenTreasures.MakePhysique(w.Rng, def), Amount));

    /// <summary>Every material of one grade, the amount of each. Returns how many kinds were added.</summary>
    public static int AddGrade(World w, Character c, int grade)
    {
        int kinds = 0;
        foreach (MaterialDef m in Catalog.Where(m => m.Grade == grade).ToList())
        {
            Give(w, c, n => m.CreateItem(n, Quality), Amount);
            kinds++;
        }
        return kinds;
    }

    /// <summary>Every material in the catalog, the amount of each. Returns how many kinds were added.</summary>
    public static int AddAllMaterials(World w, Character c)
    {
        int kinds = 0;
        foreach (MaterialDef m in Catalog.ToList())
        {
            Give(w, c, n => m.CreateItem(n, Quality), Amount);
            kinds++;
        }
        return kinds;
    }

    /// <summary>
    /// One of every recipe of the world whose output passes <paramref name="kinds"/>: the amount of
    /// what stacks, a single piece of gear, disks and puppets (a hundred of each recipe would bury
    /// the bag). Returns how many recipes were made.
    /// </summary>
    public static int AddAllMade(World w, Character c, Func<ItemKind, bool> kinds)
    {
        int made = 0;
        foreach (Design d in w.Designs.Values.Where(d => Makeable(d) && kinds(d.Output)).ToList())
        {
            try
            {
                Item one = CraftingRules.MakeItem(d, Quality, d.CreatorId);
                Give(w, c, n => CraftingRules.MakeItem(d, Quality, d.CreatorId, n), one.Stackable ? Amount : 1);
                made++;
            }
            catch (Exception e)
            {
                HeavenDefierMod.Instance.Log.Warn($"could not make {d.Name}: {e.Message}");
            }
        }
        return made;
    }

    /// <summary>
    /// A manual of every art that can be handed on, of one grade (or all when null), skipping those
    /// whose manual is already in the bag. Returns how many were added.
    /// </summary>
    public static int AddAllManuals(World w, Character c, int? grade)
    {
        var held = c.Inventory.Where(i => i.Kind == ItemKind.Manual && i.TechniqueId != null).Select(i => i.TechniqueId!.Value).ToHashSet();
        int added = 0;
        foreach (Technique t in w.Techniques.Values.Where(t => TechniqueForge.Passable(t) && (grade == null || t.Grade == grade) && !held.Contains(t.Id)).ToList())
        {
            Inventory.Add(w, c.Inventory, ItemUse.MakeManual(t));
            added++;
        }
        return added;
    }

    private static string Said(Character c, (Item Item, int Added) r)
    {
        string bag = ReferenceEquals(c, Meridian.Game.Player) ? "your bag" : $"{c.FullName}'s bag";
        if (r.Added == 0)
            return $"The {r.Item.Name} in {bag} cannot hold more.";
        string what = r.Item.Stackable ? $"{r.Added:N0}× {r.Item.Name}" : r.Added > 1 ? $"{r.Added} × {r.Item.Name}" : r.Item.Name;
        return $"Added to {bag}: {what}.";
    }

    // --- The bag ----------------------------------------------------------------------------------

    /// <summary>Takes a whole stack out of the bag, as the Inventory tab's Discard does; null if done, else why not.</summary>
    public static string? Remove(Character c, Item item)
    {
        if (!c.Inventory.Contains(item))
            return "It is no longer there.";
        if (c.NatalItemId == item.Id)
            return $"The {item.Name} is a natal treasure, bound to its owner: it stays.";
        if (item.Locked)
            return $"The {item.Name} is locked: unlock it in the Inventory tab first.";
        c.Inventory.Remove(item);
        c.Unequip(item);
        return null;
    }

    /// <summary>"Material, Primordial grade, fine. Equipped."</summary>
    public static string Facts(Character c, Item i)
    {
        string text = $"{KindName(i.Kind)}, {Item.GradeName(i.Grade)} grade";
        if (i.Kind is not (ItemKind.Manual or ItemKind.HeavenTreasure or ItemKind.TradeGood))
            text += ", " + Item.QualityName(i.Quality).ToLowerInvariant();
        text += ".";
        if (c.NatalItemId == i.Id)
            text += " Natal treasure.";
        else if (c.IsEquipped(i))
            text += " Equipped.";
        if (i.Locked)
            text += " Locked.";
        return text;
    }

    // --- Heaven treasures -------------------------------------------------------------------------

    /// <summary>The root treasures: one per element, then the many-element ones (2 to 5).</summary>
    public static IReadOnlyList<(string Label, int Elements, Element? Single)> RootTreasures { get; } = MakeRootList();

    private static List<(string, int, Element?)> MakeRootList()
    {
        var list = new List<(string, int, Element?)>();
        try
        {
            var rng = new Rng();
            foreach (Element e in Elements.Basic.Concat(Elements.Variant))
                list.Add(($"{HeavenTreasures.MakeRoot(rng, 1, e).Name} ({e})", 1, e));
            for (int n = 2; n <= 5; n++)
                list.Add(($"{HeavenTreasures.MakeRoot(rng, n).Name} ({n} elements)", n, null));
        }
        catch (Exception ex)
        {
            HeavenDefierMod.Instance.Log.Warn($"could not list root treasures: {ex.Message}");
        }
        return list;
    }

    /// <summary>The bodies a heaven treasure may carry, rarest first.</summary>
    public static IReadOnlyList<PhysiqueDef> BodyTreasures { get; } = MakeBodyList();

    private static List<PhysiqueDef> MakeBodyList()
    {
        try
        {
            return HeavenTreasures.GiftedBodies()
                .OrderByDescending(p => HeavenTreasures.RarityRank(p.Rarity))
                .ThenBy(p => p.Name, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception ex)
        {
            HeavenDefierMod.Instance.Log.Warn($"could not list body treasures: {ex.Message}");
            return new List<PhysiqueDef>();
        }
    }
}
