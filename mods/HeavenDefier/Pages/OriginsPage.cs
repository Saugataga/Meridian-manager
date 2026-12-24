using System.Text.RegularExpressions;
using Cultivation.Sim;
using Cultivation.Sim.Arts;
using Cultivation.Sim.Bodies;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Social;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Meridian;
using Meridian.UI;
using CharacterText = SandboxCultivation.Ui.CharacterText;
using Glossary = SandboxCultivation.Ui.Glossary;

namespace HeavenDefier.Pages;

/// <summary>
/// What a character was given at birth: attributes, spiritual root, body, blood, nature, destinies,
/// name and vows. Every change goes through the game's own steps where it has them
/// (<see cref="Constitutions.Become"/> for a new body, the bloodline's own recompute, the arts'
/// refresh), so lifespan, caps and the rest follow.
/// </summary>
internal sealed class OriginsPage : IPage
{
    public int Order => 12;
    public string Id => "meridian.heavendefier.origins";
    public string Title => "Origins";
    public string Subtitle => "What birth gave: attributes, root, body, blood, nature and name.";

    private static Character? Who => Target.Current;

    // --- Catalogs, from the game's own lists ------------------------------------------------------
    // Read when the page is first built, not when Heaven Defier loads: the game's data is ready by then.

    private static readonly RootGrade[] Grades = Enum.GetValues<RootGrade>();

    private static readonly Element[] RootElements = Elements.Basic.Concat(Elements.Variant).ToArray();

    private static readonly Trait[] AllTraits = Enum.GetValues<Trait>();

    private static readonly string[] OtherTitles = { "Bloody Hand", "Black Wind", "Rising Star", "Wandering Sword" };

    private static List<PhysiqueDef> PhysiqueList = new();

    /// <summary>The constitutions the game lets sleep in the blood (<see cref="Constitutions.RollDormant"/>).</summary>
    private static List<PhysiqueDef> DormantList = new();

    private static string[] EpithetNames = Array.Empty<string>();

    /// <summary>Bloodlines.Recompute is internal: the step that moves attributes as the blood changes.</summary>
    private static Action<Character>? RecomputeBlood;

    private static readonly Regex Tags = new(@"\[[^\[\]]*\]", RegexOptions.Compiled);

    private static void LoadCatalogs()
    {
        PhysiqueList = GameData.Physiques
            .OrderBy(p => FateLeanings.RarityRank(p.Rarity)).ThenBy(p => p.Name).ToList();
        DormantList = GameData.Physiques
            .Where(p => p.Rarity is "Rare" or "Legendary" && !p.Tags.Contains("heaven_jealous") && p.ClosedPaths.Count == 0)
            .OrderBy(p => FateLeanings.RarityRank(p.Rarity)).ThenBy(p => p.Name).ToList();
        EpithetNames = Epithets.All.Select(e => e.Name).Concat(OtherTitles).ToArray();
        RecomputeBlood = FindRecompute();
    }

    public void Build(PageBuilder page)
    {
        LoadCatalogs();
        BuildAttributes(page);
        BuildRoot(page);
        BuildBody(page);
        BuildBlood(page);
        BuildGifts(page);
        BuildNature(page);
        BuildDestinies(page);
        BuildIdentity(page);
        BuildVows(page);
    }

    // --- Attributes -------------------------------------------------------------------------------

    private static void BuildAttributes(PageBuilder page)
    {
        SectionBuilder s = page.Section(() => $"{Target.Whose} attributes",
                "What birth and training gave, before methods and gear add theirs. 50 is ordinary; birth gives 1 to 100. Nothing raises one past 150, a limit the body can move.")
            .RequiresJourney();

        foreach (string name in Attributes.Names)
        {
            string n = name;
            s.Number(n, AttributeText(n), 1, Ceiling(n),
                () => Who?.Attributes.Own(n) ?? 0,
                v => Target.WithTarget(c => SetOwn(c, n, (int)v)),
                ("+10", 10));
        }

        s.Button("Max all", "Every attribute to the highest the body allows.", "Max all", () => Target.WithTarget(c =>
            {
                foreach (string n in Attributes.Names)
                    SetOwn(c, n, c.Attributes.Max(n));
                Ui.Toast(Target.IsPlayer ? "Every attribute at its limit." : $"{c.FullName}: every attribute at its limit.", ToastKind.Success);
            }))
            .Text(() => Who is { } c ? Totals(c) : "")
            .Number("Dao foundation", "How solid the base of cultivation is (50 is ordinary), rolled at birth. It shapes how well each breakthrough forms, and so how strong each realm makes them.", 0, 100,
                () => Math.Round(Who?.Foundation ?? 0),
                v => Target.WithTarget(c => c.Foundation = v),
                ("Max", 100));
    }

    private static void SetOwn(Character c, string name, int value)
    {
        // Attributes.Add keeps the game's bounds: never below 1, never past the body's limit.
        c.Attributes.Add(name, value - c.Attributes.Own(name));
    }

    /// <summary>The highest any body lets this attribute go: the field's limit. The game clamps to the character's own.</summary>
    private static double Ceiling(string name) =>
        150 + Math.Max(0, PhysiqueList.Count == 0 ? 0 : PhysiqueList.Max(p => PhysiqueBonus(p, name)));

    private static int PhysiqueBonus(PhysiqueDef p, string name) => name switch
    {
        "Strength" => p.Strength,
        "Agility" => p.Agility,
        "Constitution" => p.Constitution,
        "Spirit" => p.Spirit,
        "Comprehension" => p.Comprehension,
        "Luck" => p.Luck,
        _ => p.Charm,
    };

    private static string AttributeText(string name)
    {
        string? text = Glossary.Get(name.ToLowerInvariant())?.Text;
        if (string.IsNullOrEmpty(text))
            text = CharacterText.AttributeHints.GetValueOrDefault(name, "").Split('\n')[0];
        return Plain(text);
    }

    private static string Totals(Character c)
    {
        Attributes a = c.Attributes;
        var parts = Attributes.Names.Select(n => a.Get(n) != a.Own(n) ? $"{n} {a.Get(n)}" : null).OfType<string>().ToList();
        var moved = Attributes.Names.Where(n => a.Max(n) != 150).Select(n => $"{n} {a.Max(n)}").ToList();
        string text = parts.Count == 0 ? "No method or gear adds to them now." : $"With methods and gear: {string.Join(", ", parts)}.";
        text += moved.Count == 0 ? " Limit 150 each." : $" Limit 150, moved by the body: {string.Join(", ", moved)}.";
        return text;
    }

    // --- Spiritual root ---------------------------------------------------------------------------

    private static void BuildRoot(PageBuilder page)
    {
        SectionBuilder s = page.Section("Spiritual root", Plain(Glossary.Get("root")?.Text ?? "")).RequiresJourney()
            .Text(() => Who is { } c ? RootText(c) : "")
            .Choice("Grade", "Pseudo holds five elements, True three, Earth two, Heavenly one. A Variant root is one of wind, lightning or ice.",
                Grades.Select(GradeLabel).ToArray(),
                () => Who is { } c ? Array.IndexOf(Grades, c.Root.Grade) : 0,
                i => OnTarget((w, c) => SetGrade(w, c, Grades[i])));

        foreach (Element element in RootElements)
        {
            Element e = element;
            s.Toggle(e.ToString(), e.IsVariant()
                    ? "A variant element stands alone: taking it makes a Variant root of it."
                    : "One of the five phases. Adding or dropping one changes the grade.",
                () => Who?.Root.Has(e) ?? false,
                on => OnTarget((w, c) => ToggleElement(w, c, e, on)));
        }

        s.Number("Purity", "How pure the root runs, 1 to 100: every element is set to it. Purer roots cultivate faster.", 1, 100,
            () => Who is { } c ? Math.Round(c.Root.AveragePurity) : 0,
            v => OnTarget((w, c) =>
            {
                if (c.Root.Affinities.Count == 0)
                {
                    Ui.Toast("There is no root to purify. Choose a grade first.", ToastKind.Warning);
                    return;
                }
                var affinities = c.Root.Affinities.Select(a => new RootAffinity { Element = a.Element, Purity = (int)v }).ToList();
                SetRoot(w, c, affinities);
            }),
            ("+10", 10), ("Max", 100));
    }

    private static string GradeLabel(RootGrade g) => g switch
    {
        RootGrade.None => "None",
        RootGrade.Pseudo => "Pseudo (five)",
        RootGrade.True => "True (three)",
        RootGrade.Earth => "Earth (two)",
        RootGrade.Heavenly => "Heavenly (one)",
        _ => "Variant (one)",
    };

    private static string RootText(Character c)
    {
        SpiritualRoot r = c.Root;
        string text = r.Describe() + ".";
        if (r.Grade != RootGrade.None)
            text += $" Cultivation ×{r.CultivationMultiplier:0.00} from the root.";
        if (c.PhysiqueAsleep)
            text += $" The {c.BornPhysique.Name} sleeps: it needs {c.BornPhysique.NeedsText()}.";
        return text;
    }

    /// <summary>As the game's point buy does: keep the elements that fit the grade, fill with the rest in order.</summary>
    private static void SetGrade(World w, Character c, RootGrade grade)
    {
        if (grade == c.Root.Grade)
            return;
        Element[] pool = grade == RootGrade.Variant ? Elements.Variant : Elements.Basic;
        List<Element> elements = c.Root.Affinities.Select(a => a.Element).Where(pool.Contains)
            .Concat(pool).Distinct().Take(PointBuy.ElementsOf(grade)).ToList();
        SetRoot(w, c, elements.Select(e => new RootAffinity { Element = e, Purity = PurityFor(c, e) }).ToList());
    }

    private static void ToggleElement(World w, Character c, Element e, bool on)
    {
        if (on == c.Root.Has(e))
            return;
        List<RootAffinity> affinities;
        if (!on)
            affinities = c.Root.Affinities.Where(a => a.Element != e).Select(Copy).ToList();
        else if (e.IsVariant())
            affinities = new List<RootAffinity> { new() { Element = e, Purity = PurityFor(c, e) } };
        else
        {
            affinities = c.Root.Affinities.Where(a => !a.Element.IsVariant()).Select(Copy).ToList();
            affinities.Add(new RootAffinity { Element = e, Purity = PurityFor(c, e) });
        }
        SetRoot(w, c, affinities);
    }

    private static RootAffinity Copy(RootAffinity a) => new() { Element = a.Element, Purity = a.Purity };

    private static int PurityFor(Character c, Element e) =>
        c.Root.Affinities.FirstOrDefault(a => a.Element == e)?.Purity
        ?? (c.Root.Affinities.Count > 0 ? (int)Math.Round(c.Root.AveragePurity) : 50);

    /// <summary>Puts in a new root, if the body and path allow it, then lets the arts re-read it.</summary>
    private static void SetRoot(World w, Character c, List<RootAffinity> affinities)
    {
        if (affinities.Count > 0 && c.BornPhysique.Closes(CultivationPath.Qi))
        {
            Ui.Toast($"The {c.BornPhysique.Name} swallows any spiritual root. Change the physique first.", ToastKind.Warning);
            return;
        }
        if (affinities.Count == 0 && c.Walks(CultivationPath.Qi))
        {
            Ui.Toast($"{(Target.IsPlayer ? "You walk" : c.FullName + " walks")} the Qi path, which needs a spiritual root.", ToastKind.Warning);
            return;
        }
        foreach (RootAffinity a in affinities)
            a.Purity = Math.Clamp(a.Purity, 1, 100);
        affinities.Sort((x, y) => y.Purity.CompareTo(x.Purity));
        c.Root = new SpiritualRoot { Affinities = affinities };
        MethodTraits.Refresh(w, c);
        Ui.Toast($"{c.FullName}: {c.Root.Describe()}." + (c.PhysiqueAsleep ? $" The {c.BornPhysique.Name} sleeps without {c.BornPhysique.NeedsText()}." : ""), ToastKind.Success);
    }

    // --- Body: physique, sleeping constitution, born without --------------------------------------

    private static void BuildBody(PageBuilder page)
    {
        page.Section("Physique", Plain(Glossary.Get("physique")?.Text ?? "")).RequiresJourney()
            .Choice("Physique", "The body they were born in, secret bodies too. The game's own remaking: attributes shift by the difference, and an elemental body brings its element's root.",
                PhysiqueList.Select(p => $"{p.Name} ({p.Rarity}{(SecretBodies.IsSecret(p.Id) ? ", secret" : "")})").ToArray(),
                () => Who is { } c ? PhysiqueList.FindIndex(p => p.Id == c.PhysiqueId) : 0,
                i => OnTarget((w, c) => Become(w, c, PhysiqueList[i])))
            .Text(() => Who is { } c ? PhysiqueText(c) : "")
            .Choice("Sleeping constitution", "A rare body asleep in the blood. It may wake near death, in a tribulation, at a breakthrough, or with deep insight into its dao.",
                DormantList.Select(p => p.Name).Prepend("None").ToArray(),
                () => Who is { } c ? (c.DormantPhysiqueId == null ? 0 : DormantList.FindIndex(p => p.Id == c.DormantPhysiqueId) + 1) : 0,
                i => OnTarget((w, c) =>
                {
                    c.DormantPhysiqueId = i == 0 ? null : DormantList[i - 1].Id;
                    Ui.Toast(i == 0 ? "Nothing sleeps in the blood now." : $"The {DormantList[i - 1].Name} sleeps in {c.FullName}'s blood.", ToastKind.Success);
                }))
            .Button("Wake it", "The sleeping constitution wakes now and becomes the body.", "Wake", () => OnTarget((w, c) =>
            {
                if (c.DormantPhysiqueId == null)
                    Ui.Toast("Nothing sleeps in the blood.", ToastKind.Info);
                else
                    Become(w, c, GameData.Physique(c.DormantPhysiqueId));
            }))
            .Text(() => Who is { } c ? BornWithout(c) : "")
            .Button("Born without", "Grow what the body was born without, as remaking the flesh does, with no realm asked and no years spent.", "Make whole", () => OnTarget((w, c) =>
            {
                if (c.Body.Missing.Count == 0)
                {
                    Ui.Toast($"{c.FullName}'s body lacks nothing it was born to have.", ToastKind.Info);
                    return;
                }
                MakeWhole(w, c);
            }));
    }

    private static void Become(World w, Character c, PhysiqueDef p)
    {
        if (p.Id == c.PhysiqueId)
            return;
        if (c.AllPaths.Select(x => x.Path).Where(p.Closes).Select(x => (CultivationPath?)x).FirstOrDefault() is { } path)
        {
            Ui.Toast($"The {p.Name} closes the {Paths.Get(path).Name} path {(Target.IsPlayer ? "you walk" : c.FullName + " walks")}.", ToastKind.Warning);
            return;
        }
        string root = c.Root.Describe();
        Features.RemakingFeature.BecomeInFull(w, c, p); // the game's remaking, with the attributes the old cap would cut
        Ui.Toast($"{c.FullName}'s flesh knits again as the {p.Name}." + (c.Root.Describe() != root ? $" The root reshapes around it: {c.Root.Describe()}." : ""), ToastKind.Success);
    }

    private static string PhysiqueText(Character c)
    {
        PhysiqueDef p = c.BornPhysique;
        List<string> effects = p.Effects();
        string text = $"{p.Name} ({p.Rarity}): {(effects.Count == 0 ? "no special effects" : string.Join(", ", effects))}.";
        if (c.PhysiqueAsleep)
            text += $" Asleep: without {p.NeedsText()} this body gives nothing.";
        else if (SecretBodies.LapsedInto(c) is { } lapsed)
            text += $" Lapsed into a {lapsed.Name} until its upkeep is met.";
        return text;
    }

    private static string BornWithout(Character c)
    {
        List<CongenitalDef> without = Congenital.Of(c.Body);
        return without.Count == 0 ? "Whole in body: born lacking nothing." : $"Born without: {string.Join(", ", without.Select(d => d.Name))}.";
    }

    /// <summary>The game's remaking of the flesh (Congenital.Remake) without its realm check and three years.</summary>
    private static void MakeWhole(World w, Character c)
    {
        foreach (string id in c.Body.Missing)
        {
            if (c.Body.Find(id) is { } part)
            {
                part.Lost = false;
                part.Integrity = 100;
            }
        }
        c.Body.Missing.Clear();
        Prosthetics.Tidy(c.Body);
        Prosthetics.Collect(w, c);
        bool vow = c.LifeVows?.Remove(LifeVow.EternalNugget) ?? false;
        if (c.LifeVows is { Count: 0 })
            c.LifeVows = null;
        Ui.Toast($"{c.FullName} has what they were born without." + (vow ? " The Eternal Nugget's vow, sworn for it, is gone." : ""), ToastKind.Success);
    }

    // --- Bloodline and battle talent --------------------------------------------------------------

    private static void BuildBlood(PageBuilder page)
    {
        string? why = RecomputeBlood == null ? "Unavailable in this game version (the game changed Bloodlines.Recompute). Check for a Heaven Defier update." : null;

        page.Section("Blood and talent").RequiresJourney()
            .Choice("Bloodline", Plain(Glossary.Get("bloodline")?.Text ?? "A beast's line in the blood."),
                Bloodlines.All.Select(d => d.Name).Prepend("No beast blood").ToArray(),
                () => Who is { } c ? Array.IndexOf(Bloodlines.All, Bloodlines.For(c.Bloodline)) + 1 : 0,
                i => OnTarget((w, c) => SetBloodline(c, i == 0 ? null : Bloodlines.All[i - 1])))
            .Unavailable(why)
            .Number("Blood purity", Plain(Glossary.Get("purity")?.Text ?? "How strong the bloodline runs, 0 to 100."), 0, 100,
                () => Math.Round(Who?.BloodlinePurity ?? 0),
                v => OnTarget((w, c) =>
                {
                    if (BloodProblem(c) is { } problem)
                    {
                        Ui.Toast(problem, ToastKind.Warning);
                        return;
                    }
                    if (c.Bloodline == null)
                    {
                        Ui.Toast("No beast blood to purify. Choose a bloodline first.", ToastKind.Warning);
                        return;
                    }
                    c.BloodlinePurity = v;
                    RecomputeBlood!(c);
                }),
                ("+10", 10), ("Max", 100))
            .Unavailable(why)
            .Text(() => Who is { } c ? BloodText(c) : "")
            .Choice("Battle talent", "A gift for fighting above one's realm: Gifted, Prodigy, Heaven-Defying. Battles against equals and betters can temper it higher.",
                BattleTalents.Names,
                () => Math.Clamp(Who?.BattleTalent ?? 0, 0, BattleTalents.Names.Length - 1),
                i => OnTarget((w, c) =>
                {
                    c.BattleTalent = i;
                    Ui.Toast($"{c.FullName}: {BattleTalents.Name(i)} battle talent.", ToastKind.Success);
                }))
            .Text(() => Who is { } c ? (BattleTalents.Describe(c) is { } d ? $"Fights at ×{BattleTalents.CombatFactor(c):0.0} the strength of the realm: {d}." : "Fights at the strength of the realm.") : "");
    }

    private static string? BloodProblem(Character c)
    {
        if (c.IsBeast)
            return "A beast's blood is its own line.";
        if (c.FoundedLine != null)
            return "A founder's house blood is shaped by its own rites.";
        return null;
    }

    private static void SetBloodline(Character c, BloodlineDef? d)
    {
        if (BloodProblem(c) is { } problem)
        {
            Ui.Toast(problem, ToastKind.Warning);
            return;
        }
        if (d?.Species == c.Bloodline || (d == null && c.Bloodline == null))
            return;
        c.Bloodline = d?.Species;
        if (d == null)
            c.BloodlinePurity = 0;
        else if (c.BloodlinePurity <= 0)
            c.BloodlinePurity = PointBuy.BloodlinePurities[0];
        RecomputeBlood!(c);
        Ui.Toast(d == null ? $"{c.FullName} carries no beast blood." : $"{c.FullName} carries the {d.Name}, purity {c.BloodlinePurity:0}.", ToastKind.Success);
    }

    private static string BloodText(Character c)
    {
        if (Bloodlines.Of(c) is not { } d)
            return "No beast blood.";
        List<string> effects = Bloodlines.Effects(d, Math.Min(200, c.BloodlinePurity * (c.PlayableBeast ? 2 : 1)), !c.IsBeast);
        return $"{d.Name}, {Bloodlines.Stage(c.BloodlinePurity).ToLowerInvariant()} (purity {c.BloodlinePurity:0}): {string.Join(", ", effects)}. Awakens further at 30, 60 and 90.";
    }

    private static Action<Character>? FindRecompute()
    {
        try
        {
            return AccessTools.Method(typeof(Bloodlines), "Recompute", new[] { typeof(Character) }) is { } m
                ? AccessTools.MethodDelegate<Action<Character>>(m)
                : null;
        }
        catch
        {
            return null;
        }
    }

    // --- Inborn gifts: eyes, dao bone, soul nature ------------------------------------------------

    private static readonly SpecialEyes[] EyeKinds = Enum.GetValues<SpecialEyes>();
    private static readonly DaoBone[] BoneKinds = Enum.GetValues<DaoBone>();
    private static readonly SoulNature[] SoulKinds = Enum.GetValues<SoulNature>();
    private static readonly DaoPath[] DaoKinds = Enum.GetValues<DaoPath>();

    /// <summary>The bones to add: each kind, and the plain Dao Bone once for every dao.</summary>
    private static readonly (DaoBone Bone, DaoPath? Dao)[] BoneChoices = BoneKinds.Skip(1).Where(b => b != DaoBone.Plain).Select(b => (b, (DaoPath?)null))
        .Concat(DaoKinds.Select(d => (DaoBone.Plain, (DaoPath?)d))).ToArray();

    private static void BuildGifts(PageBuilder page)
    {
        page.Section("Inborn gifts", "Special eyes, a dao bone and a soul nature, each in its own place: one of each, as birth gives them. Eyes and bones can be torn out by a rite; a soul's nature passes on to a reborn soul.")
            .RequiresJourney()
            .Choice("Eyes", "Written into the eyes the character was born with.",
                EyeKinds.Select(e => InbornGifts.Of(e).Name).ToArray(),
                () => Who is { } c ? Array.IndexOf(EyeKinds, c.Eyes) : 0,
                i => OnTarget((w, c) =>
                {
                    Features.InbornFeature.SetEyes(c, EyeKinds[i]);
                    Ui.Toast(EyeKinds[i] == SpecialEyes.None ? $"{c.FullName} has ordinary eyes." : $"{c.FullName} has {InbornGifts.Of(EyeKinds[i]).Name}.", ToastKind.Success);
                }))
            .Text(() => Who is { } c ? GiftText(InbornGifts.Of(c.Eyes), "Ordinary eyes: they see what is there.") : "")
            .Choice("Dao bone", "Set as birth sets it: the bone's daos open whole, all five concepts. Daos an old bone opened stay open, as when a rite takes a bone.",
                BoneKinds.Select(b => b == DaoBone.Plain ? "Dao Bone (choose its dao)" : InbornGifts.Of(b).Name).ToArray(),
                () => Who is { } c ? Array.IndexOf(BoneKinds, c.Bone) : 0,
                i => OnTarget((w, c) =>
                {
                    Features.InbornFeature.SetBone(c, BoneKinds[i], null);
                    Ui.Toast(c.Bone == DaoBone.None ? $"{c.FullName} has no dao bone." : $"{c.FullName} carries the {InbornGifts.BoneName(c)}.", ToastKind.Success);
                }))
            .Choice("Dao of the bone", "The dao written on a plain Dao Bone. Choosing one opens it whole, as at birth.",
                DaoKinds.Select(d => d.ToString()).ToArray(),
                () => Who is { BoneDao: { } d } ? Array.IndexOf(DaoKinds, d) : 0,
                i => OnTarget((w, c) =>
                {
                    if (c.Bone != DaoBone.Plain)
                    {
                        Ui.Toast("Only the plain Dao Bone has a dao of its own. Choose it first.", ToastKind.Warning);
                        return;
                    }
                    Features.InbornFeature.SetBone(c, DaoBone.Plain, DaoKinds[i]);
                    Ui.Toast($"{c.FullName} carries the {InbornGifts.BoneName(c)}.", ToastKind.Success);
                }))
            .Text(() => Who is { } c ? GiftText(InbornGifts.Of(c.Bone), "No dao bone.", InbornGifts.BoneEffect(c.Bone, c.BoneDao)) : "")
            .Choice("Soul nature", "The nature of the soul. The Heavy Soul and the Dull Soul take as well as give.",
                SoulKinds.Select(s => InbornGifts.Of(s).Name).ToArray(),
                () => Who is { } c ? Array.IndexOf(SoulKinds, c.SoulNature) : 0,
                i => OnTarget((w, c) =>
                {
                    Features.InbornFeature.SetSoul(c, SoulKinds[i]);
                    Ui.Toast(SoulKinds[i] == SoulNature.None ? $"{c.FullName} has an ordinary soul." : $"{c.FullName} has a {InbornGifts.Of(SoulKinds[i]).Name}.", ToastKind.Success);
                }))
            .Text(() => Who is { } c ? GiftText(InbornGifts.Of(c.SoulNature), "An ordinary soul.") : "");

        string? why = Hooks.Why(Features.InbornFeature.StackFeature);
        page.Section("Also carries", "More gifts on top of the chosen ones, each working as if born with it: the game asks of every gift whether one is held. A carried bone opens its daos as at birth. The gaze in a fight is still the chosen eyes' own, once a fight. Kept with this journey's save; a reborn soul does not take them along.")
            .RequiresJourney()
            .ChoiceAction("Add eyes", "Eyes carried beside the chosen ones.",
                EyeKinds.Skip(1).Select(e => InbornGifts.Of(e).Name).ToArray(), "Add",
                i => OnTarget((w, c) => Added(c, Features.InbornFeature.AddEyes(c, EyeKinds[i + 1]), InbornGifts.Of(EyeKinds[i + 1]).Name)))
            .Unavailable(why)
            .ChoiceAction("Add a bone", "A bone carried beside the chosen one. Its daos open whole.",
                BoneChoices.Select(b => InbornGifts.BoneName(b.Bone, b.Dao)).ToArray(), "Add",
                i => OnTarget((w, c) => Added(c, Features.InbornFeature.AddBone(c, BoneChoices[i].Bone, BoneChoices[i].Dao), InbornGifts.BoneName(BoneChoices[i].Bone, BoneChoices[i].Dao))))
            .Unavailable(why)
            .ChoiceAction("Add a soul", "A soul nature carried beside the chosen one. The Heavy Soul makes soul arts dearer; the Dull Soul halves insight.",
                SoulKinds.Skip(1).Select(s => InbornGifts.Of(s).Name).ToArray(), "Add",
                i => OnTarget((w, c) => Added(c, Features.InbornFeature.AddSoul(c, SoulKinds[i + 1]), InbornGifts.Of(SoulKinds[i + 1]).Name)))
            .Unavailable(why)
            .Button("Every gift but the drawbacks", "Adds every eye, every bone but the plain Dao Bone (it needs a dao: add it above), and every soul but the Heavy Soul and the Dull Soul.", "Add all", () => OnTarget((w, c) =>
            {
                int n = Features.InbornFeature.AddAllButDrawbacks(c);
                Ui.Toast(n == 0 ? $"{c.FullName} already carries them all." : $"{c.FullName} carries {n} more gift{(n == 1 ? "" : "s")}.", ToastKind.Success);
            }))
            .Unavailable(why)
            .Items(() => Who is { } c
                    ? Features.InbornFeature.Rows(c).Select(r => new ListItem(r.Key, r.Name, Cap(r.Effect) + ".")).ToList()
                    : Array.Empty<ListItem>(),
                "Remove", key => OnTarget((w, c) =>
                {
                    if (Features.InbornFeature.Remove(c, key) is { } name)
                        Ui.Toast($"{c.FullName} no longer carries the {name}." + (key.StartsWith("bone") ? " Its daos stay open." : ""), ToastKind.Success);
                }), "Carries nothing beyond the chosen gifts.")
            .Button("Carry none", "Drops every carried gift. Daos a carried bone opened stay open.", "Clear", () => OnTarget((w, c) =>
            {
                Features.InbornFeature.Clear(c);
                Ui.Toast($"{c.FullName} carries only the chosen gifts.", ToastKind.Success);
            }))
            .Unavailable(why);
    }

    private static void Added(Character c, string? problem, string name)
    {
        if (problem != null)
            Ui.Toast(problem, ToastKind.Info);
        else
            Ui.Toast($"{c.FullName} also carries the {name}.", ToastKind.Success);
    }

    /// <summary>The game's words and effect for a gift, as the character sheet shows them.</summary>
    private static string GiftText(InbornGifts.Row row, string none, string? effect = null)
    {
        effect ??= row.Effect;
        return effect.Length == 0 ? none : $"{row.Words} {Cap(effect)}.";
    }

    // --- Nature (traits) --------------------------------------------------------------------------

    private static void BuildNature(PageBuilder page)
    {
        page.Section(() => $"{Target.Whose} nature",
                "At most three traits, and some pull against each other: Ambitious and Lazy or Cautious, Diligent and Lazy, Compassionate and Ruthless or Vengeful, Arrogant and Humble, Honorable and Greedy or Treacherous.")
            .RequiresJourney()
            .ChoiceAction("Add a trait", "Acting against a trait unsettles the heart; acting by it steadies it.",
                AllTraits.Select(t => t.ToString()).ToArray(), "Add", i => OnTarget((w, c) => AddTrait(c, AllTraits[i])))
            .Items(() => Who is { } c
                    ? c.Traits.Select(t => new ListItem(t.ToString(), t.ToString(), $"{Cap(TraitInfo.Describe(t))}. For them: {Natures.Gift(t)}.")).ToList()
                    : Array.Empty<ListItem>(),
                "Remove", key => OnTarget((w, c) =>
                {
                    if (Enum.TryParse(key, out Trait t) && c.Traits.Remove(t))
                        Ui.Toast($"{c.FullName} is no longer {t.ToString().ToLowerInvariant()}.", ToastKind.Success);
                }), "No traits.");
    }

    private static void AddTrait(Character c, Trait t)
    {
        if (c.Has(t))
        {
            Ui.Toast($"Already {t.ToString().ToLowerInvariant()}.", ToastKind.Info);
            return;
        }
        if (c.Traits.Count >= 3)
        {
            Ui.Toast("A nature has at most three traits. Remove one first.", ToastKind.Warning);
            return;
        }
        if (c.Traits.Where(u => CharacterFactory.Opposed(t, u)).Select(u => (Trait?)u).FirstOrDefault() is { } other)
        {
            Ui.Toast($"{t} pulls against {other}. Remove {other} first.", ToastKind.Warning);
            return;
        }
        c.Traits.Add(t);
        Ui.Toast($"{c.FullName} is {t.ToString().ToLowerInvariant()} now.", ToastKind.Success);
    }

    // --- Destinies --------------------------------------------------------------------------------

    private static void BuildDestinies(PageBuilder page)
    {
        page.Section("Destinies", "Marks of a life, each earned by a deed. One removed comes back once its deed is done again (the game checks at each breakthrough and journey).")
            .RequiresJourney()
            .ChoiceAction("Grant a destiny", "Given without the deed.",
                Destinies.All.Select(d => d.Name).ToArray(), "Grant", i => OnTarget((w, c) =>
                {
                    Destiny d = Destinies.All[i];
                    if (c.Destinies.Contains(d.Id))
                    {
                        Ui.Toast($"{c.FullName} already holds {d.Name}.", ToastKind.Info);
                        return;
                    }
                    c.Destinies.Add(d.Id);
                    Ui.Toast($"A new destiny: {d.Name}! ({d.Effect})", ToastKind.Success);
                }))
            .Items(() => Who is { } c
                    ? c.Destinies.Select(id => Destinies.All.FirstOrDefault(d => d.Id == id) is { } d
                        ? new ListItem(id, d.Name, $"{Cap(d.Effect)}. Earned by: {d.Requirement}.")
                        : new ListItem(id, id)).ToList()
                    : Array.Empty<ListItem>(),
                "Remove", id => OnTarget((w, c) =>
                {
                    if (c.Destinies.Remove(id))
                        Ui.Toast($"{c.FullName} no longer holds {Destinies.All.FirstOrDefault(d => d.Id == id)?.Name ?? id}.", ToastKind.Success);
                }), "No destinies yet.");
    }

    // --- Identity ---------------------------------------------------------------------------------

    private static void BuildIdentity(PageBuilder page)
    {
        // Name: two fields and a Set button.
        var surname = new LineEdit { PlaceholderText = "Surname", CustomMinimumSize = new Vector2(150, 0), SelectAllOnFocus = true };
        var given = new LineEdit { PlaceholderText = "Given name", CustomMinimumSize = new Vector2(150, 0), SelectAllOnFocus = true };
        var setName = new Button { Text = "Set", FocusMode = Control.FocusModeEnum.None };
        void CommitName()
        {
            OnTarget((w, c) =>
            {
                string s = surname.Text.Trim(), g = given.Text.Trim();
                if (c.IsBeast)
                    c.BeastName = g.Length == 0 ? null : g;
                else if (g.Length == 0)
                {
                    Ui.Toast("A given name is needed.", ToastKind.Warning);
                    return;
                }
                else
                {
                    c.Surname = s;
                    c.GivenName = g;
                }
                Ui.Toast($"Now known as {c.FullName}.", ToastKind.Success);
            });
            surname.ReleaseFocus();
            given.ReleaseFocus();
        }
        setName.Pressed += CommitName;
        surname.TextSubmitted += _ => CommitName();
        given.TextSubmitted += _ => CommitName();

        // Title: free text, or one of the names the world gives.
        var title = new LineEdit { PlaceholderText = "No title", CustomMinimumSize = new Vector2(220, 0), SelectAllOnFocus = true };
        var setTitle = new Button { Text = "Set", FocusMode = Control.FocusModeEnum.None };
        void CommitTitle()
        {
            OnTarget((w, c) =>
            {
                string t = title.Text.Trim();
                c.Title = t.Length == 0 ? null : t;
                Ui.Toast(c.Title == null ? $"{c.FullName} bears no title." : $"Known as {c.StyledName}.", ToastKind.Success);
            });
            title.ReleaseFocus();
        }
        setTitle.Pressed += CommitTitle;
        title.TextSubmitted += _ => CommitTitle();

        page.Section("Identity").RequiresJourney()
            .Row("Name", "For a beast, the given name is the name it answers to.", Box(surname, given, setName))
            .Row("Title", "How the world calls them, after the name. Leave empty for none.", Box(title, setTitle))
            .ChoiceAction("Epithet", "One of the titles the world gives.", EpithetNames, "Give", i => OnTarget((w, c) =>
            {
                c.Title = EpithetNames[i];
                Ui.Toast($"Known as {c.StyledName}.", ToastKind.Success);
            }))
            .Choice("Sex", "The face follows: a beard only for a man, hair styled to suit.",
                new[] { "Male", "Female" },
                () => Who?.Sex == Sex.Female ? 1 : 0,
                i => OnTarget((w, c) => SetSex(w, c, i == 1 ? Sex.Female : Sex.Male)))
            .Choice("Difficulty", "The record of how hard this life began: shown on the death screen and in the legacy record. A reborn soul's points move by it.",
                Difficulties.All.Select(d => $"{d.Name} ({d.Words})").ToArray(),
                () => Who is { } c ? Array.FindIndex(Difficulties.All, d => d.Id == c.Difficulty) : 0,
                i => OnTarget((w, c) =>
                {
                    c.Difficulty = Difficulties.All[i].Id;
                    Ui.Toast($"Difficulty: {Difficulties.All[i].Name}.", ToastKind.Success);
                }));

        page.OnRefresh(() =>
        {
            Character? c = Who;
            if (!surname.HasFocus() && !given.HasFocus())
            {
                surname.Text = c == null || c.IsBeast ? "" : c.Surname;
                given.Text = c == null ? "" : c.IsBeast ? c.BeastName ?? "" : c.GivenName;
                surname.Editable = c is { IsBeast: false };
            }
            if (!title.HasFocus())
                title.Text = c?.Title ?? "";
        });
    }

    private static HBoxContainer Box(params Control[] children)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        foreach (Control child in children)
            box.AddChild(child);
        return box;
    }

    private static void SetSex(World w, Character c, Sex sex)
    {
        if (c.Sex == sex)
            return;
        if (Pregnancy.Involving(w, c) != null)
        {
            Ui.Toast("Not while a child is on the way.", ToastKind.Warning);
            return;
        }
        c.Sex = sex;
        c.Face = c.Face?.Fitted(sex);
        Ui.Toast($"{c.FullName} is a {c.SexWord} now.", ToastKind.Success);
    }

    // --- Life vows --------------------------------------------------------------------------------

    private static void BuildVows(PageBuilder page)
    {
        SectionBuilder s = page.Section("Life vows", "Sworn at birth for points: each forbids something for the whole life. A Saint's vow and a Devil's cannot be sworn together.")
            .RequiresJourney();
        foreach (LifeVows.Row row in LifeVows.All)
        {
            LifeVows.Row r = row;
            s.Toggle(r.Name, $"{Cap(r.Forbids)}. Worth {r.Points} points at birth.",
                () => Who is { } c && LifeVows.Holds(c, r.Id),
                on => OnTarget((w, c) => SetVow(c, r, on)));
        }
    }

    private static void SetVow(Character c, LifeVows.Row r, bool on)
    {
        if (on == LifeVows.Holds(c, r.Id))
            return;
        if (on)
        {
            List<LifeVow> vows = (c.LifeVows ?? new List<LifeVow>()).Append(r.Id).ToList();
            // The game asks the Eternal Nugget's vow of one born without something.
            string? congenital = Congenital.Of(c.Body).Count > 0 ? "born-without" : null;
            if (LifeVows.Problem(vows, congenital) is { } problem)
            {
                Ui.Toast(problem.Contains("hardship") ? "The Eternal Nugget's vow is sworn by one born without something." : problem, ToastKind.Warning);
                return;
            }
            c.LifeVows = vows;
            Ui.Toast($"Sworn: {r.Name}.", ToastKind.Success);
        }
        else
        {
            c.LifeVows!.Remove(r.Id);
            if (c.LifeVows.Count == 0)
                c.LifeVows = null;
            Ui.Toast($"Released from the vow: {r.Name}.", ToastKind.Success);
        }
    }

    // --- Helpers ----------------------------------------------------------------------------------

    /// <summary>Runs a one-shot edit on the character the pages edit, then redraws the game.</summary>
    private static void OnTarget(Action<World, Character> action)
    {
        if (Game.World is { } w)
            Target.WithTarget(c => action(w, c));
        else
            Ui.Toast("Load a journey first.", ToastKind.Warning);
    }

    /// <summary>Game text without its BBCode tags.</summary>
    private static string Plain(string text) => Tags.Replace(text, "");

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
