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
/// craft skill, materials or abode asked; and spirit flames of any grade and nature, taken into
/// the body or set burning in the wild.
/// </summary>
internal sealed class ForgePage : IPage
{
    public int Order => 53;
    public string Id => "meridian.heavendefier.forge";
    public string Title => "Heaven's Forge";
    public string Subtitle => "Pieces made to order, and spirit flames of any grade.";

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
