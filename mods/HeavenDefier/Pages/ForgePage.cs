using Cultivation.Sim;
using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Core;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Items;
using Cultivation.Sim.Professions;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// Things made for you rather than by you: a piece designed to order by the game's own master
/// designer (as its legends and masters design theirs) and finished as a masterpiece, with no
/// craft skill, materials or abode asked; an item put together by hand from the virtues the
/// crafts can give; and spirit flames of any grade and nature, taken into the body or set burning
/// in the wild.
/// </summary>
internal sealed class ForgePage : IPage
{
    public int Order => 53;
    public string Id => "meridian.heavendefier.forge";
    public string Title => "Heaven's Forge";
    public string Subtitle => "Pieces made to order, items put together by hand, and spirit flames of any grade.";

    private static Character? Who => Target.Current;

    // --- Made to order ----------------------------------------------------------------------------

    private sealed record Craft(string Name, Profession Profession, ItemKind Output, ItemKind? Shape);

    private static readonly Craft[] Crafts =
    {
        new("Weapon", Profession.Forging, ItemKind.Weapon, ItemKind.Weapon),
        new("Armour", Profession.Forging, ItemKind.Armor, ItemKind.Armor),
        new("Accessory", Profession.Forging, ItemKind.Accessory, ItemKind.Accessory),
        new("Crafting tool", Profession.Forging, ItemKind.Tool, ItemKind.Tool),
        new("Pill", Profession.Alchemy, ItemKind.Pill, null),
        new("Poison", Profession.Alchemy, ItemKind.Poison, ItemKind.Poison),
        new("Talisman", Profession.Talismans, ItemKind.Talisman, null),
        new("Formation disk", Profession.Formations, ItemKind.FormationDisk, null),
        new("Puppet", Profession.Puppetry, ItemKind.Puppet, null),
    };

    private static readonly Element[] AllElements = Elements.Basic.Concat(Elements.Variant).ToArray();

    private static int craft, form, slot, serves, element, aim;
    private static int grade = 7;
    private static bool masterpiece = true, learn = true, tempered;
    private static int maker; // 0 you, 1 none
    private static string pieceName = "";

    private static List<GearSlot> Slots(Craft c) => c.Output switch
    {
        ItemKind.Armor => GearSlots.Armour.ToList(),
        ItemKind.Accessory => GearSlots.Accessories.ToList(),
        _ => new List<GearSlot>(),
    };

    private static List<EffectType> AimList = new();

    public void Build(PageBuilder page)
    {
        AimList = Crafts
            .SelectMany(c => SafeAims(c))
            .Distinct()
            .OrderBy(t => t.ToString(), StringComparer.Ordinal)
            .ToList();

        BuildOrder(page);
        BuildCustom(page);
        BuildFlames(page);
    }

    private static IEnumerable<EffectType> SafeAims(Craft c)
    {
        try { return DesignOptimizer.Aims(c.Profession, c.Output, c.Output == ItemKind.Tool); }
        catch { return Array.Empty<EffectType>(); }
    }

    private static void BuildOrder(PageBuilder page)
    {
        List<GearSlot> allSlots = GearSlots.Armour.Concat(GearSlots.Accessories).ToList();

        page.Section("Made to order", "Say what you want and heaven's forge designs it as the world's legendary masters design theirs: the best materials for the grade, nine of them, worked. No craft, skill, materials, abode or time are asked.").RequiresJourney()
            .Choice("Piece", "What is made.", Crafts.Select(c => $"{c.Name} ({c.Profession})").ToArray(), () => craft, i => craft = i)
            .Choice("Grade", "Primordial is the highest the world knows.", Enumerable.Range(1, 7).Select(Item.GradeName).ToArray(), () => grade - 1, i => grade = i + 1)
            .Choice("Weapon form", "For a weapon: the form it takes, which the arts it serves follow.",
                WeaponForms.All.Select(f => WeaponForms.Name(f)).Prepend("As heaven sees fit").ToArray(), () => form, i => form = i)
            .Choice("Worn on", "For armour or an accessory: where it is worn.",
                allSlots.Select(s => GearSlots.Name(s)).Prepend("As heaven sees fit").ToArray(), () => slot, i => slot = i)
            .Choice("Serves", "For a crafting tool: the craft it serves.",
                CraftingRules.ServedProfessions.Select(p => p.ToString()).Prepend("As heaven sees fit").ToArray(), () => serves, i => serves = i)
            .Choice("Element", "The element it is attuned to.",
                AllElements.Select(e => e.ToString()).Prepend("As heaven sees fit").ToArray(), () => element, i => element = i)
            .Choice("Main virtue", "What the design reaches for first. A virtue the piece cannot have is set aside for its usual one.",
                AimList.Select(t => Fields.Spaced(t)).Prepend("Its usual one").ToArray(), () => aim, i => aim = i)
            .Toggle("Masterpiece", "Finished as a masterpiece: perfect work, every virtue half again as strong, and a name of its own. Off: made at the quality chosen on the Items page.",
                () => masterpiece, v => masterpiece = v)
            .Toggle("Heaven-tempered", "As if it had stood through heaven's tribulation over the work: a masterpiece, every virtue ×1.2 more, and heaven's name on it. No lightning falls.",
                () => tempered, v => tempered = v)
            .Choice("Maker's seal", "Whose name it bears.", new[] { "The one it is made for", "None, a relic of a bygone age" }, () => maker, i => maker = i)
            .Toggle("Learn the recipe", "The design is also written into the memory of the one it is made for, so they can craft it again in the game.",
                () => learn, v => learn = v)
            .TextField("Name", "Leave empty for the name the game gives its designs.", "As the game names it", () => pieceName, t => pieceName = t)
            .Button("Forge it", "Made for the one the pages edit, into their bag.", "Forge", () => Fields.OnTarget(Forge))
            .Text(() => $"Slot choices apply to armour and accessories only; a weapon form to weapons; a served craft to tools. Pieces made: {made}.");
    }

    private static int made;

    private static void Forge(World w, Character c)
    {
        Craft k = Crafts[craft];
        TechniqueForm? wantForm = k.Output == ItemKind.Weapon && form > 0 ? WeaponForms.All[form - 1] : null;
        List<GearSlot> allSlots = GearSlots.Armour.Concat(GearSlots.Accessories).ToList();
        GearSlot? wantSlot = slot > 0 && Slots(k).Contains(allSlots[slot - 1]) ? allSlots[slot - 1] : null;
        Profession? wantServes = k.Output == ItemKind.Tool ? (serves > 0 ? CraftingRules.ServedProfessions[serves - 1] : Profession.Forging) : null;
        Element? wantElement = element > 0 ? AllElements[element - 1] : null;

        var choice = new CraftingRules.ForgeChoice(k.Shape, wantElement, wantServes, wantForm, wantSlot);
        int? creator = maker == 0 ? c.Id : null;
        var rng = new Rng(w.Seed ^ (ulong)w.Date.TotalMonths ^ (ulong)(made + 1) * 0x9E3779B97F4A7C15UL, 54uL);

        EffectType? want = aim > 0 ? AimList[aim - 1] : null;
        if (want is { } a && !SafeAims(k).Contains(a))
            want = null;

        Design? design = null;
        string? problem = null;
        try
        {
            design = DesignOptimizer.Design(w, rng, k.Profession, grade, creator, DesignOptimizer.Hand.Ancient9, choice, want)
                     ?? DesignOptimizer.Design(w, rng, k.Profession, grade, creator, DesignOptimizer.Hand.Ancient9, choice);
        }
        catch (Exception e)
        {
            problem = e.Message;
        }
        if (design == null)
        {
            Ui.Toast($"Heaven's forge found no {k.Name.ToLowerInvariant()} of the {Item.GradeName(grade)} grade to make that way{(problem != null ? $": {problem}" : "")}. Try another element or form.", ToastKind.Warning);
            return;
        }

        if (!string.IsNullOrWhiteSpace(pieceName))
            design.Name = CraftingRules.DistinctName(w, pieceName.Trim(), c);

        Item item = CraftingRules.MakeItem(design, masterpiece || tempered ? 1.0 : ItemEdits.Quality, creator);
        if (masterpiece || tempered)
            Masterpieces.Make(rng, item, maker == 0 ? c.FullName : null);
        if (tempered)
        {
            foreach (Effect e in item.Effects)
                e.Magnitude = Math.Round(e.Magnitude * 1.2, 1);
            item.Name = "Heaven-Tempered " + item.Name;
            item.HeavenTempered = true;
        }
        Inventory.Add(w, c.Inventory, item);
        if (learn)
            c.KnownDesigns.Add(design.Id);
        made++;

        string bag = Target.IsPlayer ? "your bag" : $"{c.FullName}'s bag";
        Ui.Toast($"Into {bag}: {item.Name}, {Item.GradeName(item.Grade)} grade. {item.Summary}", ToastKind.Success);
    }

    // --- Custom item -----------------------------------------------------------------------------

    /// <summary>
    /// A kind the custom section makes, and the crafts whose virtues it may carry. An item is a
    /// kind, a grade, a quality and a list of effects (type, magnitude, element, and for an
    /// attribute boost the attribute in Param); the game reads these, not the recipe, when the item
    /// is used or worn, and saves them with the item. So only what a craft of the game can put on
    /// that kind is offered: the aspect virtues and paired virtues of each craft (DesignOptimizer).
    /// </summary>
    private sealed record CustomKind(string Name, ItemKind Kind, (Profession Craft, ItemKind Output)[] Crafts);

    private static readonly CustomKind[] CustomKinds =
    {
        new("Pill", ItemKind.Pill, new[] { (Profession.Alchemy, ItemKind.Pill) }),
        new("Talisman", ItemKind.Talisman, new[] { (Profession.Talismans, ItemKind.Talisman) }),
        new("Poison", ItemKind.Poison, new[] { (Profession.Alchemy, ItemKind.Poison) }),
        new("Weapon", ItemKind.Weapon, new[] { (Profession.Forging, ItemKind.Weapon) }),
        new("Armour", ItemKind.Armor, new[] { (Profession.Forging, ItemKind.Armor) }),
        new("Accessory", ItemKind.Accessory, new[] { (Profession.Forging, ItemKind.Accessory), (Profession.Alchemy, ItemKind.Accessory), (Profession.Divination, ItemKind.Accessory) }),
    };

    /// <summary>The attributes the crafts boost (CraftingRules picks one of these by element).</summary>
    private static readonly string[] BoostedAttributes = { "Strength", "Agility", "Constitution", "Spirit", "Comprehension" };

    private sealed record Virtue(EffectType Type, string? Param, string Label);

    private const int VirtueRows = 4;

    private static List<Virtue> Virtues = new();
    private static readonly Dictionary<ItemKind, HashSet<EffectType>> Carries = new();

    private static int customKind, customGrade = 7, customQuality = 4, customElement, customForm, customSlot;
    private static string customName = "";
    private static readonly int[] virtue = new int[VirtueRows];
    private static readonly double[] power = { 100, 100, 100, 100 };
    private static int custom;

    private static HashSet<EffectType> CarriedBy(CustomKind k)
    {
        if (Carries.TryGetValue(k.Kind, out var set))
            return set;
        set = new HashSet<EffectType>();
        foreach ((Profession craft, ItemKind output) in k.Crafts)
        {
            try
            {
                set.UnionWith(DesignOptimizer.Aims(craft, output));
                set.UnionWith(DesignOptimizer.PairAims(craft, output));
            }
            catch (Exception e)
            {
                HeavenDefierMod.Instance.Log.Warn($"could not read the virtues of a {k.Name.ToLowerInvariant()}: {e.Message}");
            }
        }
        return Carries[k.Kind] = set;
    }

    private static List<Virtue> GatherVirtues()
    {
        var list = new List<Virtue>();
        foreach (EffectType t in CustomKinds.SelectMany(CarriedBy).Distinct().OrderBy(t => Fields.Spaced(t), StringComparer.Ordinal))
        {
            if (t == EffectType.AttributeBoost)
                list.AddRange(BoostedAttributes.Select(a => new Virtue(t, a, $"{a} boost")));
            else
                list.Add(new Virtue(t, null, Fields.Spaced(t)));
        }
        return list.OrderBy(v => v.Label, StringComparer.Ordinal).ToList();
    }

    private static void BuildCustom(PageBuilder page)
    {
        Virtues = GatherVirtues();
        List<GearSlot> allSlots = GearSlots.Armour.Concat(GearSlots.Accessories).ToList();
        string[] virtueNames = Virtues.Select(v => v.Label).Prepend("None").ToArray();

        SectionBuilder section = page.Section("Custom item", "Put an item together by hand: its kind, name, grade and the virtues it carries, each as strong as you say. Only virtues the game's crafts can give that kind are kept.").RequiresJourney()
            .Choice("Kind", "What is made.", CustomKinds.Select(k => k.Name).ToArray(), () => customKind, i => customKind = i)
            .TextField("Name", "Its name in the bag.", "Heaven-made", () => customName, t => customName = t)
            .Choice("Grade", "Primordial is the highest the world knows. Worn attribute boosts are held to what a piece of its grade can carry.", Enumerable.Range(1, 7).Select(Item.GradeName).ToArray(), () => customGrade - 1, i => customGrade = i + 1)
            .Choice("Quality", "Its work. Better work leaves less pill toxin and sells for more.", ItemEdits.Qualities.Select(q => q.Name).ToArray(), () => customQuality, i => customQuality = i)
            .Choice("Element", "The element of the item and its virtues.", AllElements.Select(e => e.ToString()).Prepend("None").ToArray(), () => customElement, i => customElement = i)
            .Choice("Weapon form", "For a weapon: the form it takes, which the arts it serves follow.",
                WeaponForms.All.Select(f => WeaponForms.Name(f)).Prepend("As its name says").ToArray(), () => customForm, i => customForm = i)
            .Choice("Worn on", "For armour or an accessory: where it is worn.",
                allSlots.Select(s => GearSlots.Name(s)).Prepend("The usual place").ToArray(), () => customSlot, i => customSlot = i);

        for (int row = 0; row < VirtueRows; row++)
        {
            int r = row;
            section
                .Choice($"Virtue {r + 1}", r == 0 ? "What it does when used or worn." : "", virtueNames, () => virtue[r], i => virtue[r] = i)
                .Number($"Strength {r + 1}", r == 0 ? "How strong the virtue is, in the game's own measure: e.g. the healing a pill gives or the damage a weapon adds." : "",
                    1, 1_000_000, () => power[r], v => power[r] = v);
        }

        section
            .Text(() => $"{A(CustomKinds[customKind].Name)} can carry: {CarryText(CustomKinds[customKind])}.")
            .Text(() => Game.World is { } w ? HintText(w) : "")
            .Button("Make it", "Made for the one the pages edit, into their bag. What stacks comes in the amount set on the Items page.", "Make", () => Fields.OnTarget(MakeCustom))
            .Text(() => $"Items made: {custom}.");
    }

    private static string CarryText(CustomKind k)
    {
        HashSet<EffectType> set = CarriedBy(k);
        if (k.Kind == ItemKind.Talisman)
            return string.Join(", ", Virtues.Where(v => set.Contains(v.Type)).Select(v => v.Label.ToLowerInvariant())) + $", at most {CraftingRules.TalismanEffects}";
        return string.Join(", ", Virtues.Where(v => set.Contains(v.Type)).Select(v => v.Label.ToLowerInvariant()));
    }

    /// <summary>"A pill", "An accessory".</summary>
    private static string A(string kind) => ("aeiou".Contains(char.ToLowerInvariant(kind[0])) ? "An " : "A ") + kind.ToLowerInvariant();

    /// <summary>What the world's recipes of each kind make at flawless work: the grade the item comes out at, and its effects.</summary>
    private static readonly Dictionary<ItemKind, List<(int Grade, List<Effect> Effects)>> recipeItems = new();
    private static (WeakReference<World>? World, int Designs) madeFrom; // weak: a world left behind is not kept alive

    private static List<(int Grade, List<Effect> Effects)> MadeOf(World w, ItemKind kind)
    {
        if (madeFrom.World is null || !madeFrom.World.TryGetTarget(out World? was) || !ReferenceEquals(was, w) || madeFrom.Designs != w.Designs.Count)
        {
            recipeItems.Clear();
            madeFrom = (new WeakReference<World>(w), w.Designs.Count);
        }
        if (recipeItems.TryGetValue(kind, out var list))
            return list;
        list = new List<(int, List<Effect>)>();
        foreach (Design d in w.Designs.Values.Where(d => d.Output == kind && ItemEdits.Makeable(d)))
        {
            try
            {
                // The item's grade can differ from the recipe's: the game regrades it by what it carries.
                Item i = CraftingRules.MakeItem(d, 1.0, null);
                list.Add((i.Grade, i.Effects));
            }
            catch
            {
                // a recipe the game cannot make now is no guide
            }
        }
        return recipeItems[kind] = list;
    }

    /// <summary>"The best Immortal armour of this world's recipes gives defense about 80." Made flawless.</summary>
    private static string HintText(World w)
    {
        CustomKind k = CustomKinds[customKind];
        var chosen = virtue.Where(v => v > 0).Select(v => Virtues[v - 1]).Where(v => CarriedBy(k).Contains(v.Type)).Distinct().ToList();
        if (chosen.Count == 0)
            return "";
        var items = MadeOf(w, k.Kind).Where(m => m.Grade == customGrade).ToList();
        var parts = new List<string>();
        foreach (Virtue v in chosen)
        {
            double best = items
                .SelectMany(m => m.Effects)
                .Where(e => e.Type == v.Type && (v.Param == null || e.Param == v.Param))
                .Select(e => e.Magnitude)
                .DefaultIfEmpty(0)
                .Max();
            if (best > 0)
                parts.Add($"{v.Label.ToLowerInvariant()} {best:0.#}");
        }
        string what = $"{Item.GradeName(customGrade)} {k.Name.ToLowerInvariant()}";
        return parts.Count == 0
            ? $"No {what} made from this world's recipes carries these, to compare with."
            : $"The best {what} made from this world's recipes, at flawless work, carries {string.Join(", ", parts)}.";
    }

    private static void MakeCustom(World w, Character c)
    {
        CustomKind k = CustomKinds[customKind];
        HashSet<EffectType> carries = CarriedBy(k);
        Element? elem = customElement > 0 ? AllElements[customElement - 1] : null;

        var effects = new List<Effect>();
        var setAside = new List<string>();
        for (int r = 0; r < VirtueRows; r++)
        {
            if (virtue[r] <= 0)
                continue;
            Virtue v = Virtues[virtue[r] - 1];
            if (!carries.Contains(v.Type))
            {
                setAside.Add(v.Label.ToLowerInvariant());
                continue;
            }
            double magnitude = Math.Clamp(Math.Round(power[r], 1), 1, 1_000_000);
            // The same virtue twice is one virtue, as strong as both.
            if (effects.FirstOrDefault(e => e.Type == v.Type && e.Param == v.Param) is { } same)
            {
                same.Magnitude = Math.Min(1_000_000, same.Magnitude + magnitude);
                continue;
            }
            if (k.Kind == ItemKind.Talisman && effects.Count >= CraftingRules.TalismanEffects)
            {
                setAside.Add(v.Label.ToLowerInvariant());
                continue;
            }
            effects.Add(new Effect { Type = v.Type, Magnitude = magnitude, Element = elem, Param = v.Param });
        }
        if (effects.Count == 0)
        {
            Ui.Toast($"Choose at least one virtue a {k.Name.ToLowerInvariant()} can carry.", ToastKind.Warning);
            return;
        }

        string name = string.IsNullOrWhiteSpace(customName) ? $"Heaven-made {k.Name}" : customName.Trim();
        if (name.Length > Inventory.NameLimit)
            name = name[..Inventory.NameLimit].Trim();

        var item = new Item
        {
            Name = name,
            Kind = k.Kind,
            Grade = customGrade,
            Quality = ItemEdits.Qualities[Math.Clamp(customQuality, 0, ItemEdits.Qualities.Length - 1)].Value,
            Element = elem,
            Effects = effects,
            Description = "Made at heaven's forge.",
        };
        if (k.Kind == ItemKind.Weapon)
            item.WeaponForm = customForm > 0 ? WeaponForms.All[customForm - 1] : WeaponForms.Infer(name);
        if (k.Kind is ItemKind.Armor or ItemKind.Accessory)
        {
            List<GearSlot> allSlots = GearSlots.Armour.Concat(GearSlots.Accessories).ToList();
            GearSlot? want = customSlot > 0 ? allSlots[customSlot - 1] : null;
            item.Slot = want is { } s && GearSlots.IsArmour(s) == (k.Kind == ItemKind.Armor) ? s : GearSlots.Default(k.Kind);
        }

        // Things that stack join a stack of the same name: never let one with other virtues swallow it.
        if (item.Stackable && c.Inventory.FirstOrDefault(i => Inventory.SameStack(i, item)) is { } stack && !SameVirtues(stack, item))
        {
            Ui.Toast($"Something called {name} is already in the bag with other virtues. Give this one another name.", ToastKind.Warning);
            return;
        }
        if (item.Stackable)
            item.Count = ItemEdits.Amount;

        Item put = Inventory.Add(w, c.Inventory, item);
        custom++;

        string bag = Target.IsPlayer ? "your bag" : $"{c.FullName}'s bag";
        string count = item.Stackable ? $"{item.Count:N0}× " : "";
        string aside = setAside.Count > 0 ? $" Set aside, as a {k.Name.ToLowerInvariant()} cannot carry them: {string.Join(", ", setAside)}." : "";
        Ui.Toast($"Into {bag}: {count}{put.Name}, {Item.GradeName(put.Grade)} grade. {put.Summary}{aside}", ToastKind.Success);
    }

    private static bool SameVirtues(Item a, Item b) =>
        a.Effects.Count == b.Effects.Count
        && a.Effects.Zip(b.Effects).All(p => p.First.Type == p.Second.Type && p.First.Param == p.Second.Param && Math.Abs(p.First.Magnitude - p.Second.Magnitude) < 0.05);

    // --- Spirit flames ----------------------------------------------------------------------------

    private static int flameGrade = 7;
    private static int nature1, nature2, nature3; // 0: as heaven sees fit (first) or none
    private static double flameQuality = 100;
    private static string flameName = "";

    private static readonly FlameNature[] Natures = Enum.GetValues<FlameNature>();

    private static void BuildFlames(PageBuilder page)
    {
        string[] natureNames = Natures.Select(n => SpiritFlames.Def(n).Name).ToArray();

        page.Section("Spirit flames", "A flame of heaven and earth, refined into the dantian: it wreathes arts, steadies crafts and quickens cultivation by its natures. Up to three natures, as the game allows.").RequiresJourney()
            .Text(() => Who is { } c ? HeldText(c) : "")
            .Choice("Grade", "Higher grades burn hotter in everything a flame does.", Enumerable.Range(1, 7).Select(Item.GradeName).ToArray(), () => flameGrade - 1, i => flameGrade = i + 1)
            .Choice("First nature", "The flame's main nature, which also shapes its art.", natureNames.Prepend("As heaven sees fit").ToArray(), () => nature1, i => nature1 = i)
            .Choice("Second nature", "", natureNames.Prepend("None").ToArray(), () => nature2, i => nature2 = i)
            .Choice("Third nature", "", natureNames.Prepend("None").ToArray(), () => nature3, i => nature3 = i)
            .Number("Quality", "How pure it burns, 30 to 100. It sets the strength of the flame's own art.", 30, 100, () => flameQuality, v => flameQuality = v)
            .TextField("Name", "Leave empty for a name the game gives flames.", "As the game names it", () => flameName, t => flameName = t)
            .Button("Take into the body", "Made and refined at once, with no trial or battle. A flame already held is replaced.", "Take", () => Fields.OnTarget(TakeNew))
            .Button("Remake the held flame", "The flame already held takes the grade, natures and quality above, and its art is learned anew.", "Remake", () => Fields.OnTarget(Remake))
            .Button("Set it burning here", "Made wild where the one the pages edit stands, for them or others to subdue.", "Plant", () => Fields.OnTarget(Plant))
            .Button("Put out the held flame", "The flame leaves the body, and its art with it.", "Put out", () => Fields.OnTarget(PutOut))
            .Text(() => "Burning wild in the world, to take with no trial:")
            .Items(WildList, "Take", key => Fields.OnTarget((w, c) => TakeWild(w, c, key)), "No flame burns wild in the world now.");
    }

    private static string HeldText(Character c)
    {
        string who = Target.IsPlayer ? "You hold" : $"{c.FullName} holds";
        return c.Flame is { } f ? $"{who} the {SpiritFlames.Title(f)}: {SpiritFlames.NatureWords(f)}, quality {f.Quality:P0}." : $"{(Target.IsPlayer ? "You hold" : c.FullName + " holds")} no spirit flame.";
    }

    private static List<FlameNature> ChosenNatures()
    {
        var list = new List<FlameNature>();
        foreach (int i in new[] { nature1, nature2, nature3 })
            if (i > 0 && !list.Contains(Natures[i - 1]))
                list.Add(Natures[i - 1]);
        return list;
    }

    private static SpiritFlame MakeFlame(World w, Character c, string origin)
    {
        List<FlameNature> natures = ChosenNatures();
        Element? lean = natures.Count > 0 ? SpiritFlames.Def(natures[0]).Element : null;
        var rng = new Rng(w.Seed ^ (ulong)w.Date.TotalMonths ^ 0x5EA7F1A3UL ^ (ulong)Environment.TickCount64, 54uL);
        SpiritFlame f = SpiritFlames.Make(w, rng, flameGrade, lean, origin, c.LocationId);
        Shape(f, w, rng);
        return f;
    }

    /// <summary>Gives a flame the grade, natures, quality and name chosen on the page.</summary>
    private static void Shape(SpiritFlame f, World w, Rng rng)
    {
        f.Grade = flameGrade;
        f.Quality = Math.Round(flameQuality / 100.0, 2);
        List<FlameNature> natures = ChosenNatures();
        if (natures.Count > 0)
        {
            f.Natures = natures.Take(SpiritFlames.MostNatures).ToList();
            f.Kindling = f.Kindling.Where(id => GameData.Materials.FirstOrDefault(m => m.Id == id) is { } m && f.Natures.Contains(SpiritFlames.NatureOf(m))).ToList();
        }
        if (!string.IsNullOrWhiteSpace(flameName))
            f.Name = flameName.Trim();
        else if (natures.Count > 0)
            f.Name = NameForge.Flame(rng, f.Grade, f.Natures[0]);
    }

    private static void TakeNew(World w, Character c)
    {
        if (Refusal(c) is { } why)
        {
            Ui.Toast(why, ToastKind.Warning);
            return;
        }
        SpiritFlame f = MakeFlame(w, c, Target.IsPlayer ? "for you" : "for " + c.FullName);
        w.SpiritFlames.Add(f);
        SpiritFlames.Refine(w, c, f);
        Ui.Toast($"{c.FullName} takes the {SpiritFlames.Title(f)} into the dantian.", ToastKind.Success);
    }

    private static void Remake(World w, Character c)
    {
        if (c.Flame is not { } f)
        {
            Ui.Toast("No flame is held to remake. Take one first.", ToastKind.Warning);
            return;
        }
        Shape(f, w, new Rng(w.Seed ^ (ulong)Environment.TickCount64, 54uL));
        int fame = c.Fame;
        SpiritFlames.Refine(w, c, f); // learns its art anew
        c.Fame = fame;
        Ui.Toast($"The flame burns anew as the {SpiritFlames.Title(f)}: {SpiritFlames.NatureWords(f)}, quality {f.Quality:P0}.", ToastKind.Success);
    }

    private static void Plant(World w, Character c)
    {
        SpiritFlame f = MakeFlame(w, c, "at " + w.Map.Get(c.LocationId).Name);
        w.SpiritFlames.Add(f);
        Ui.Toast($"The {SpiritFlames.Title(f)} burns wild at {w.Map.Get(c.LocationId).Name}.", ToastKind.Success);
    }

    private static void PutOut(World w, Character c)
    {
        if (c.Flame is not { } f)
        {
            Ui.Toast("No flame is held.", ToastKind.Info);
            return;
        }
        c.Flame = null;
        c.Techniques.RemoveAll(k => w.Techniques.GetValueOrDefault(k.TechniqueId)?.FlameBorn ?? false);
        Ui.Toast($"The {f.Name} goes out.", ToastKind.Success);
    }

    private static IReadOnlyList<ListItem> WildList()
    {
        if (Game.World is not { } w)
            return Array.Empty<ListItem>();
        return w.SpiritFlames
            .OrderByDescending(f => f.Grade).ThenBy(f => f.Name, StringComparer.Ordinal)
            .Select(f => new ListItem(f.Name, SpiritFlames.Title(f),
                $"Quality {f.Quality:P0}, burning at {(f.LocationId >= 0 && f.LocationId < w.Map.Locations.Count ? w.Map.Get(f.LocationId).Name : "no place")}."))
            .ToList();
    }

    private static void TakeWild(World w, Character c, string name)
    {
        if (w.SpiritFlames.FirstOrDefault(f => f.Name == name) is not { } f)
        {
            Ui.Toast("That flame is gone.", ToastKind.Info);
            return;
        }
        if (Refusal(c) is { } why)
        {
            Ui.Toast(why, ToastKind.Warning);
            return;
        }
        SpiritFlames.Refine(w, c, f);
        Ui.Toast($"{c.FullName} takes the {SpiritFlames.Title(f)} with no trial.", ToastKind.Success);
    }

    /// <summary>Bodies that cannot hold a flame at all (the game's own reasons), not realm or skill.</summary>
    private static string? Refusal(Character c)
    {
        if (c.IsArtifactSpirit && !c.Manifested)
            return "A spirit in its vessel has no body for a flame to live in.";
        if (c.IsGhost)
            return "A ghost has no dantian to hold a flame.";
        return null;
    }
}
