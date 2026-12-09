using Cultivation.Sim;
using Cultivation.Sim.Arts;
using Cultivation.Sim.Bodies;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Worlds;
using HarmonyLib;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// A body and a blood of one's own design. The game lets a cultivator compose a body from bodies
/// they have discovered (PhysiqueCompose) and found a bloodline of their house (HouseBlood), each
/// once, slowly, within limits. Here both are drafted freely: from any body or beast line, folded
/// together and edited number by number, then taken at once. The results are the game's own kinds
/// (a forged physique kept in the world, a founded bloodline), so they save, show and pass to
/// descendants as the game's do.
/// </summary>
internal sealed class RemakingPage : IPage
{
    public int Order => 13;
    public string Id => "meridian.heavendefier.remaking";
    public string Title => "Remaking";
    public string Subtitle => "Compose a physique and found a bloodline of your own design.";

    private static Character? Who => Target.Current;

    private static readonly string[] Attrs = Attributes.Names;
    private static readonly Element[] AllElements = Elements.Basic.Concat(Elements.Variant).ToArray();

    private static List<PhysiqueDef> Bodies = new();
    private static List<string> Gifts = new();

    public void Build(PageBuilder page)
    {
        Bodies = GameData.Physiques
            .Where(p => p.Id != "ordinary")
            .OrderByDescending(p => FateLeanings.RarityRank(p.Rarity)).ThenBy(p => p.Name).ToList(); // rarest first
        Gifts = GameData.Physiques.SelectMany(p => p.Tags)
            .Where(t => t is not ("secret" or "lapsed"))
            .Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();

        BuildPhysique(page);
        BuildBloodline(page);
    }

    private static string BodyLabel(PhysiqueDef p) => $"{p.Name} ({p.Rarity}{(SecretBodies.IsSecret(p.Id) ? ", secret" : "")})";

    // --- Physique ---------------------------------------------------------------------------------

    private static PhysiqueDef body = Blank();
    private static string bodyName = "";

    private static PhysiqueDef Blank() => new() { Id = "draft", Name = "", Rarity = "Forged", Weight = 0 };

    private static PhysiqueDef Copy(PhysiqueDef p) => new()
    {
        Id = "draft", Name = p.Name, Rarity = "Forged", Weight = 0, Description = p.Description,
        CultivationMultiplier = p.CultivationMultiplier,
        Strength = p.Strength, Agility = p.Agility, Constitution = p.Constitution, Spirit = p.Spirit,
        Comprehension = p.Comprehension, Luck = p.Luck, Charm = p.Charm,
        LifespanYears = p.LifespanYears, BreakthroughBonus = p.BreakthroughBonus, TribulationBonus = p.TribulationBonus,
        Affinity = p.Affinity,
        Tags = p.Tags.Where(t => t is not ("secret" or "lapsed")).ToList(),
    };

    /// <summary>The draft's value for one attribute.</summary>
    private static int BodyAttr(string name) => name switch
    {
        "Strength" => body.Strength, "Agility" => body.Agility, "Constitution" => body.Constitution,
        "Spirit" => body.Spirit, "Comprehension" => body.Comprehension, "Luck" => body.Luck, "Charm" => body.Charm, _ => 0,
    };

    private static void SetBodyAttr(string name, int v)
    {
        switch (name)
        {
            case "Strength": body.Strength = v; break;
            case "Agility": body.Agility = v; break;
            case "Constitution": body.Constitution = v; break;
            case "Spirit": body.Spirit = v; break;
            case "Comprehension": body.Comprehension = v; break;
            case "Luck": body.Luck = v; break;
            case "Charm": body.Charm = v; break;
        }
    }

    private static void BuildPhysique(PageBuilder page)
    {
        SectionBuilder s = page.Section("Compose a physique", "Draft a body, then take it. Start from any body heaven gives (secret ones too), fold in others to keep the best of each, and set every number yourself. No realm, materials, years or once-in-a-life limit. The body is kept in the world like the bodies the game lets you forge, so descendants and saves carry it.").RequiresJourney()
            .ChoiceAction("Start from", "Replaces the draft.", Bodies.Select(BodyLabel).Prepend("A blank body").Prepend("Their own body").ToList(), "Load", i => Fields.OnTarget((w, c) =>
            {
                body = i switch { 0 => Copy(c.BornPhysique), 1 => Blank(), _ => Copy(Bodies[i - 2]) };
                bodyName = "";
                Ui.Toast(i == 1 ? "A blank body." : $"Drafting from the {(i == 0 ? c.BornPhysique.Name : Bodies[i - 2].Name)}.", ToastKind.Info);
            }))
            .ChoiceAction("Fold in", "Keeps the higher of each number and every gift of the body chosen.", Bodies.Select(BodyLabel).ToList(), "Fold in", i =>
            {
                FoldBody(Bodies[i]);
                Ui.Toast($"The {Bodies[i].Name} folded into the draft.", ToastKind.Info);
            })
            .TextField("Name", "Leave empty to keep the name of the body it started from (or the family's name).", "Name of the body", () => bodyName, t => bodyName = t)
            .Number("Cultivation speed (%)", "100 is an ordinary body's pace.", 10, 100_000, () => Math.Round(body.CultivationMultiplier * 100), v => body.CultivationMultiplier = v / 100.0, ("+50", 50), ("+500", 500));

        foreach (string a in Attrs)
        {
            string attr = a;
            s.Number(attr, "Added to the attribute while this is the body.", -100, 100_000, () => BodyAttr(attr), v => SetBodyAttr(attr, (int)v), ("+10", 10), ("+100", 100));
        }

        s.Number("Years of life", "Added to the lifespan.", 0, 10_000_000, () => body.LifespanYears, v => body.LifespanYears = (int)v, ("+100", 100), ("+1000", 1000))
            .Number("Breakthrough chance (%)", "Added to every breakthrough's chance.", 0, 100, () => Math.Round(body.BreakthroughBonus * 100), v => body.BreakthroughBonus = v / 100.0)
            .Number("Tribulation (%)", "Added to the chance of weathering a tribulation.", 0, 100, () => Math.Round(body.TribulationBonus * 100), v => body.TribulationBonus = v / 100.0)
            .Choice("Element", "An elemental body brings its element's root when taken (the game's own attunement) and sleeps without it.",
                AllElements.Select(e => e.ToString()).Prepend("None").ToArray(),
                () => body.Affinity is { } e ? Array.IndexOf(AllElements, e) + 1 : 0,
                i => body.Affinity = i == 0 ? null : AllElements[i - 1])
            .ChoiceAction("Add a gift", "The gifts of heaven's bodies: fast healing, a vast sea, crafting talents and the rest.", Gifts.Select(Fields.Tag).ToList(), "Add", i =>
            {
                if (!body.Tags.Contains(Gifts[i]))
                    body.Tags.Add(Gifts[i]);
            })
            .Items(() => body.Tags.Select(t => new ListItem(t, Fields.Tag(t))).ToList(), "Remove", t => body.Tags.Remove(t), "No gifts yet.")
            .Text(() => "Draft: " + Describe(Finished(Who)))
            .Button("Take this body", "The one the pages edit becomes it now, as the game's remaking does: attributes shift by the difference.", "Take", () => Fields.OnTarget(TakeBody));
    }

    private static void FoldBody(PhysiqueDef p)
    {
        body.CultivationMultiplier = Math.Max(body.CultivationMultiplier, p.CultivationMultiplier);
        foreach (string a in Attrs)
        {
            int theirs = a switch
            {
                "Strength" => p.Strength, "Agility" => p.Agility, "Constitution" => p.Constitution, "Spirit" => p.Spirit,
                "Comprehension" => p.Comprehension, "Luck" => p.Luck, "Charm" => p.Charm, _ => 0,
            };
            SetBodyAttr(a, Math.Max(BodyAttr(a), theirs));
        }
        body.LifespanYears = Math.Max(body.LifespanYears, p.LifespanYears);
        body.BreakthroughBonus = Math.Max(body.BreakthroughBonus, p.BreakthroughBonus);
        body.TribulationBonus = Math.Max(body.TribulationBonus, p.TribulationBonus);
        body.Affinity ??= p.Affinity;
        foreach (string t in p.Tags.Where(t => t is not ("secret" or "lapsed")))
            if (!body.Tags.Contains(t))
                body.Tags.Add(t);
        body.Description = string.IsNullOrEmpty(body.Description) ? $"Of the {p.Name}." : body.Description;
    }

    /// <summary>The draft as it would be taken: its own id, name and words.</summary>
    private static PhysiqueDef Finished(Character? c)
    {
        PhysiqueDef d = Copy(body);
        d.Id = "meridian_" + Guid.NewGuid().ToString("N")[..12];
        d.Name = !string.IsNullOrWhiteSpace(bodyName) ? bodyName.Trim()
            : !string.IsNullOrWhiteSpace(body.Name) ? body.Name
            : (c?.Surname ?? "Nameless") + " Heaven-Defying Body";
        d.Description = $"A body composed beyond heaven's measure{(c != null ? " by " + c.FullName : "")}.";
        return d;
    }

    private static string Describe(PhysiqueDef d)
    {
        List<string> effects;
        try { effects = d.Effects(); }
        catch { effects = new List<string>(); }
        return $"{d.Name}: {(effects.Count == 0 ? "no special effects" : string.Join(", ", effects))}.";
    }

    private static void TakeBody(World w, Character c)
    {
        PhysiqueDef d = Finished(c);
        if (c.AllPaths.Select(x => x.Path).Any(d.Closes))
        {
            Ui.Toast($"The {d.Name} closes a path {c.FullName} walks.", ToastKind.Warning);
            return;
        }
        w.ForgedPhysiques = w.ForgedPhysiques.Append(d).ToList(); // registers it with the game, as forging does
        Features.RemakingFeature.BecomeInFull(w, c, d);
        PhysiqueCompose.Discover(c, d.Id);
        Ui.Toast($"{c.FullName}'s flesh is remade as the {d.Name}.", ToastKind.Success);
    }

    // --- Bloodline --------------------------------------------------------------------------------

    private static FoundedBloodline blood = new();
    private static string bloodName = "";

    /// <summary>Bloodlines.Recompute is internal: the step that moves attributes as the blood changes.</summary>
    internal static readonly Action<Character>? RecomputeBlood = MakeRecompute();

    private static Action<Character>? MakeRecompute()
    {
        try
        {
            var m = AccessTools.Method(typeof(Bloodlines), "Recompute", new[] { typeof(Character) });
            return m == null ? null : AccessTools.MethodDelegate<Action<Character>>(m);
        }
        catch
        {
            return null;
        }
    }

    private static readonly DaoPath[] Daos = Enum.GetValues<DaoPath>();

    private static FoundedBloodline FromBeast(BloodlineDef d) => new()
    {
        Name = d.Name,
        Attributes = new Dictionary<string, int>(d.Attributes),
        ArtElement = d.ArtElement,
        ArtPower = d.ArtPower,
        Healing = d.Healing,
        Lifespan = d.Lifespan,
        Travel = d.Travel,
        InheritedDao = d.Dao,
        InheritedDaoInsight = d.DaoInsight,
        Folded = new List<string> { d.Species },
    };

    private static void BuildBloodline(PageBuilder page)
    {
        string? why = RecomputeBlood == null ? "Unavailable in this game version (the game changed Bloodlines.Recompute). Check for a Heaven Defier update." : null;
        BloodlineDef[] beasts = Bloodlines.All;

        SectionBuilder s = page.Section("Found a bloodline", "Draft a blood of your own and take it as its founder: a house blood your descendants are born with and you may grant your house, as the game's founding gives. Combine beast lines, carry a body's traits, and set every number. No realm, years or once-in-a-life limit.").RequiresJourney()
            .ChoiceAction("Start from", "Replaces the draft.", beasts.Select(b => b.Name).Prepend("A blank blood").Prepend("Their own blood").ToList(), "Load", i => Fields.OnTarget((w, c) =>
            {
                if (i == 0)
                    blood = c.FoundedLine?.Clone() ?? (Bloodlines.Of(c) is { } own ? FromBeast(own) : new FoundedBloodline());
                else if (i == 1)
                    blood = new FoundedBloodline();
                else
                    blood = FromBeast(beasts[i - 2]);
                bloodName = "";
                Ui.Toast("Draft loaded.", ToastKind.Info);
            }))
            .Unavailable(why)
            .ChoiceAction("Combine with", "Adds the beast line's attributes to the draft and keeps the stronger of its healing, life, travel and arts. Its element and Dao are taken if the draft has none.",
                beasts.Select(b => b.Name).ToList(), "Combine", i =>
                {
                    CombineBeast(beasts[i]);
                    Ui.Toast($"The {beasts[i].Name} combined into the draft.", ToastKind.Info);
                })
            .Unavailable(why)
            .ChoiceAction("Carry a body's traits", "Adds the body's attributes and years of life to the blood, and those born of pure blood may be born with that body (the game's own inheritance).",
                Bodies.Select(BodyLabel).Prepend("Their own body").ToList(), "Carry", i => Fields.OnTarget((w, c) =>
                {
                    PhysiqueDef p = i == 0 ? c.BornPhysique : Bodies[i - 1];
                    CarryBody(p);
                    Ui.Toast($"The blood carries the {p.Name}.", ToastKind.Info);
                }))
            .Unavailable(why)
            .TextField("Name", "Leave empty for the family's name (\"Wang Blood\").", "Name of the blood", () => bloodName, t => bloodName = t);

        foreach (string a in Attrs)
        {
            string attr = a;
            s.Number(attr, "Given at full purity.", 0, 100_000, () => blood.Attributes.GetValueOrDefault(attr), v =>
            {
                if (v == 0) blood.Attributes.Remove(attr);
                else blood.Attributes[attr] = (int)v;
            }, ("+10", 10), ("+100", 100));
        }

        s.Number("Healing (%)", "How fast wounds mend. 100 is ordinary.", 100, 10_000, () => Math.Round(blood.Healing * 100), v => blood.Healing = v / 100.0, ("+50", 50))
            .Number("Years of life", "Added to the lifespan at full purity.", 0, 10_000_000, () => blood.Lifespan, v => blood.Lifespan = (int)v, ("+100", 100), ("+1000", 1000))
            .Number("Travel (%)", "Speed on the road. 100 is ordinary.", 100, 1000, () => Math.Round(blood.Travel * 100), v => blood.Travel = v / 100.0, ("+10", 10))
            .Choice("Arts element", "Arts of this element strike harder.", AllElements.Select(e => e.ToString()).Prepend("None").ToArray(),
                () => blood.ArtElement is { } e ? Array.IndexOf(AllElements, e) + 1 : 0,
                i => blood.ArtElement = i == 0 ? null : AllElements[i - 1])
            .Number("Arts power (%)", "How much harder those arts strike.", 0, 1000, () => Math.Round(blood.ArtPower * 100), v => blood.ArtPower = v / 100.0, ("+10", 10))
            .Choice("Dao", "A Dao the blood understands.", Daos.Select(d => d.ToString()).Prepend("None").ToArray(),
                () => blood.InheritedDao is { } d ? Array.IndexOf(Daos, d) + 1 : 0,
                i => blood.InheritedDao = i == 0 ? null : Daos[i - 1])
            .Number("Dao insight (%)", "Insight gained faster into that Dao.", 0, 1000, () => Math.Round(blood.InheritedDaoInsight * 100), v => blood.InheritedDaoInsight = v / 100.0, ("+10", 10))
            .Choice("Body of the pure", "A body those born of pure blood may be born with.",
                Bodies.Select(BodyLabel).Prepend("Their own body").Prepend("None").ToArray(),
                () => blood.PhysiqueId is not { } id ? 0 : Bodies.FindIndex(p => p.Id == id) is >= 0 and var at ? at + 2 : 1,
                i => blood.PhysiqueId = i switch { 0 => null, 1 => Who is { } c && c.PhysiqueId != "ordinary" ? c.PhysiqueId : null, _ => Bodies[i - 2].Id })
            .Text(() => "Draft: " + Gift(blood))
            .Button("Take this blood", "The one the pages edit becomes its founder, at full purity. Tempering or reforging it later in the game reshapes it by the game's own rules.", "Take", () => Fields.OnTarget(TakeBlood))
            .Unavailable(why);
    }

    private static void CombineBeast(BloodlineDef d)
    {
        foreach (var (attr, v) in d.Attributes)
            blood.Attributes[attr] = blood.Attributes.GetValueOrDefault(attr) + v;
        blood.Healing = Math.Max(blood.Healing, d.Healing);
        blood.Lifespan = Math.Max(blood.Lifespan, d.Lifespan);
        blood.Travel = Math.Max(blood.Travel, d.Travel);
        blood.ArtElement ??= d.ArtElement;
        blood.ArtPower = Math.Max(blood.ArtPower, d.ArtPower);
        if (blood.InheritedDao == null && d.Dao != null)
        {
            blood.InheritedDao = d.Dao;
            blood.InheritedDaoInsight = d.DaoInsight;
        }
        else if (blood.InheritedDao == d.Dao)
            blood.InheritedDaoInsight = Math.Max(blood.InheritedDaoInsight, d.DaoInsight);
        if (!blood.Folded.Contains(d.Species))
            blood.Folded.Add(d.Species);
    }

    private static void CarryBody(PhysiqueDef p)
    {
        foreach (string a in Attrs)
        {
            int v = a switch
            {
                "Strength" => p.Strength, "Agility" => p.Agility, "Constitution" => p.Constitution, "Spirit" => p.Spirit,
                "Comprehension" => p.Comprehension, "Luck" => p.Luck, "Charm" => p.Charm, _ => 0,
            };
            if (v > 0)
                blood.Attributes[a] = blood.Attributes.GetValueOrDefault(a) + v;
        }
        blood.Lifespan += Math.Max(0, p.LifespanYears);
        if (p.Id != "ordinary")
            blood.PhysiqueId = p.Id;
    }

    /// <summary>The blood's gifts in words, as the game writes a founded line's.</summary>
    private static string Gift(FoundedBloodline line)
    {
        var parts = new List<string>();
        if (line.Attributes.Count > 0)
            parts.Add(string.Join(", ", line.Attributes.OrderByDescending(kv => kv.Value).Select(kv => $"+{kv.Value} {kv.Key}")));
        if (line.ArtElement is { } e && line.ArtPower > 0)
            parts.Add($"{e} arts +{line.ArtPower:P0}");
        if (line.Healing > 1.0)
            parts.Add($"wounds mend {line.Healing - 1:P0} faster");
        if (line.Travel > 1.0)
            parts.Add($"travel {line.Travel - 1:P0} faster");
        if (line.InheritedDao is { } d && line.InheritedDaoInsight > 0)
            parts.Add($"+{line.InheritedDaoInsight:P0} insight into the Dao of {d}");
        if (line.Lifespan > 0)
            parts.Add($"+{line.Lifespan} years of life");
        if (line.PhysiqueId != null)
        {
            try { parts.Add("the pure may be born with the " + GameData.Physique(line.PhysiqueId).Name); }
            catch { }
        }
        var folded = line.Folded.Where(f => Bloodlines.For(f) != null).ToList();
        if (folded.Count > 0)
            parts.Add("the " + string.Join(" and ", folded) + " folded in");
        return parts.Count == 0 ? "nothing yet" : string.Join("; ", parts);
    }

    private static void TakeBlood(World w, Character c)
    {
        if (c.IsBeast)
        {
            Ui.Toast("A beast's blood is its own line.", ToastKind.Warning);
            return;
        }
        FoundedBloodline line = blood.Clone();
        line.Name = !string.IsNullOrWhiteSpace(bloodName) ? bloodName.Trim()
            : !string.IsNullOrWhiteSpace(line.Name) && Bloodlines.All.All(b => b.Name != line.Name) ? line.Name
            : c.Surname + " Blood";
        line.FounderId = c.Id;
        line.FounderName = c.FullName;
        line.Tier = Math.Max(1, (int)c.Realm - 3); // the game's tier for the founder's realm
        line.Craft = 1.1;
        line.InheritedFrom = null;
        line.InheritedAttributes = new Dictionary<string, int>();
        line.InheritedElement = null;
        line.InheritedArtPower = 0;
        line.InheritedHealing = 0;
        line.InheritedLifespan = 0;
        line.InheritedTravel = 0;
        // The two strongest attributes are the line's core, as the game settles them; tempering grows them.
        line.CoreAttributes = line.Attributes.OrderByDescending(kv => kv.Value).Select(kv => kv.Key)
            .Concat(Attrs.Where(a => a != "Charm")).Distinct().Take(2).ToList();
        line.CoreElement = line.ArtElement;
        line.Gift = Gift(line);

        c.FoundedLine = line;
        c.Bloodline = line.Name;
        c.BloodlinePurity = 100.0;
        c.Deeds[Features.RemakingFeature.BloodDeed] = 1; // its attributes raise their own cap (RemakingFeature)
        MethodTraits.Refresh(w, c); // moves the cap before the blood's attributes are given
        RecomputeBlood!(c);
        Ui.Toast($"{c.FullName} founds the {line.Name}: {line.Gift}.", ToastKind.Success);
    }
}
