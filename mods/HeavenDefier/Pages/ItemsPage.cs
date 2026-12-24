using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Items;
using Cultivation.Sim.Professions;
using Cultivation.Sim.Worlds;
using Godot;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class ItemsPage : IPage
{
    public int Order => 52;
    public string Id => "meridian.heavendefier.items";
    public string Title => "Items";
    public string Subtitle => "Put materials, crafted goods, manuals and heaven treasures in the bag of the one you are editing, made as the game makes them.";

    /// <summary>The most bag rows shown at once.</summary>
    private const int MaxBagRows = 40;

    private static Settings S => HeavenDefierMod.Settings;

    private static readonly (string Label, Func<Item, bool> Has)[] BagFilters =
    {
        ("Everything", _ => true),
        ("Materials and seeds", i => i.Kind is ItemKind.Material or ItemKind.Seed),
        ("Pills, talismans and poisons", i => i.Kind is ItemKind.Pill or ItemKind.Talisman or ItemKind.Poison),
        ("Gear and tools", i => i.Kind is ItemKind.Weapon or ItemKind.Armor or ItemKind.Accessory or ItemKind.Prosthetic or ItemKind.Tool or ItemKind.FormationDisk or ItemKind.Puppet),
        ("Manuals", i => i.Kind == ItemKind.Manual),
        ("Everything else", i => i.Kind is not (ItemKind.Material or ItemKind.Seed or ItemKind.Pill or ItemKind.Talisman or ItemKind.Poison
            or ItemKind.Weapon or ItemKind.Armor or ItemKind.Accessory or ItemKind.Prosthetic or ItemKind.Tool or ItemKind.FormationDisk
            or ItemKind.Puppet or ItemKind.Manual)),
    };

    private static int bagFilter;

    public void Build(PageBuilder page)
    {
        page.RequiresJourney();
        BuildAmount(page);
        BuildMaterials(page);
        BuildMade(page);
        BuildTreasures(page);
        BuildEndless(page);
        BuildBag(page);
    }

    /// <summary>"Adds 100 at a time, Fine work, to Li Wei."</summary>
    private static string Note()
    {
        string to = Target.Current is { } c ? Target.Describe(c) : "you";
        return $"Each Add gives {ItemEdits.Amount:N0} ({ItemEdits.QualityText} work where it has one), to {to}.";
    }

    /// <summary>A manual always comes alone: one teaches the art, so the Amount does not apply.</summary>
    private static string ManualNote()
    {
        string to = Target.Current is { } c ? Target.Describe(c) : "you";
        return $"Each Add gives one manual, to {to}.";
    }

    /// <summary>Runs an add on the current target and says what came of it.</summary>
    private static bool Add(Func<World, Character, string> add)
    {
        if (Game.World is not { } w || Target.Current is null)
        {
            Ui.Toast("Load a journey first.", ToastKind.Warning);
            return false;
        }
        bool done = false;
        Target.WithTarget(c =>
        {
            Ui.Toast(add(w, c), ToastKind.Success);
            done = true;
        });
        return done;
    }

    /// <summary>A "Choose…" button that opens <paramref name="picker"/>, with the picker's window kept beside it.</summary>
    private static Control Opener(ItemPicker picker)
    {
        var open = new Button { Text = "Choose…", FocusMode = Control.FocusModeEnum.None };
        open.Pressed += picker.Open;
        var box = new HBoxContainer();
        box.AddChild(open);
        box.AddChild(picker.Window);
        return box;
    }

    // --- Amount and quality -----------------------------------------------------------------------

    private static void BuildAmount(PageBuilder page)
    {
        page.Section("How much", "Read by every Add below.")
            .Text(() => Target.Current is { } c ? $"For {Target.Describe(c)}." : "")
            .Number("Amount", $"How many each Add gives. Things that do not stack (gear, treasures) come one by one; a manual always comes alone, at most {ItemEdits.MaxPieces} at a time.",
                1, ItemEdits.MaxStack,
                () => ItemEdits.Amount,
                v => { S.ItemAmount = (int)v; HeavenDefierMod.Save(); },
                ("+10", 10), ("+100", 100), ("+1000", 1000))
            .Choice("Quality", "The work of materials and crafted goods. The same thing at the same quality joins the stack already in the bag.",
                ItemEdits.Qualities.Select(q => q.Name).ToList(),
                () => Math.Clamp(S.ItemQuality, 0, ItemEdits.Qualities.Length - 1),
                i => { S.ItemQuality = i; HeavenDefierMod.Save(); });
    }

    // --- Endless stock ----------------------------------------------------------------------------

    private static void BuildEndless(PageBuilder page)
    {
        page.Section("Using things up", "A setting: it holds for every journey until you change it. It helps your own character only.")
            .Toggle("Endless stock", "What you swallow, throw, sow, craft with, sell or hand over of anything that stacks (materials, seeds, pills, talismans, poisons, trade goods) stays in your bag. The buyer or the one you give to still gets it. Putting things in your abode's storehouse still moves them. Gear and manuals are not touched.",
                () => S.EndlessStock,
                on => HeavenDefierMod.Set(() => S.EndlessStock = on, $"Endless stock {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(EndlessStockFeature.EndlessFeature));
    }

    // --- Materials --------------------------------------------------------------------------------

    private static void BuildMaterials(PageBuilder page)
    {
        var picker = new ItemPicker("Add a material",
            "Every material in the world's catalog: herbs, ores, jades, woods, papers, inks and beast cores. A material's grade is its own; the quality is the one chosen on the page.",
            "Add", "No material matches.",
            (_, _) => GatherMaterials(),
            e => Add((w, c) => ItemEdits.AddMaterial(w, c, (MaterialDef)e.Value)),
            Note);

        int[] counts = new int[Item.TopGrade + 1];
        foreach (MaterialDef m in ItemEdits.Catalog)
            if (m.Grade >= 1 && m.Grade <= Item.TopGrade)
                counts[m.Grade]++;
        var grades = Enumerable.Range(1, Item.TopGrade)
            .Select(g => $"{Item.GradeName(g)} grade ({counts[g]})")
            .Prepend($"Every grade ({ItemEdits.Catalog.Count()})")
            .ToList();

        page.Section("Materials")
            .Row("Add a material", "Search the catalog by name, kind, element or grade.", Opener(picker))
            .ChoiceAction("Every material", "The amount of each one in the catalog, of one grade or of all of them, e.g. every Primordial material.",
                grades, "Add all",
                i => Add((w, c) =>
                {
                    string bag = Target.IsPlayer ? "your bag" : $"{c.FullName}'s bag";
                    if (i == 0)
                        return $"Added to {bag}: {ItemEdits.Amount:N0} of each of {ItemEdits.AddAllMaterials(w, c)} materials.";
                    int grade = i;
                    int kinds = ItemEdits.AddGrade(w, c, grade);
                    return $"Added to {bag}: {ItemEdits.Amount:N0} of each of {kinds} {Item.GradeName(grade)}-grade materials.";
                }));
    }

    private static List<ItemPicker.Entry> GatherMaterials()
    {
        return ItemEdits.Catalog
            .OrderByDescending(m => m.Grade)
            .ThenBy(m => m.Name, StringComparer.Ordinal)
            .Select(m =>
            {
                string kind = m.KindName;
                string search = $"{m.Name} {kind} {m.Element} {Item.GradeName(m.Grade)}".ToLowerInvariant();
                return new ItemPicker.Entry(m, m.Name, kind, m.Grade, search, () =>
                {
                    string text = $"{m.Element}. {(m.Aspects.Count > 0 ? m.AspectSummary : "No aspects")}.";
                    if (m.Hidden)
                        text += " Rare: not found in the wild.";
                    return text;
                });
            })
            .ToList();
    }

    // --- Crafted goods and manuals ----------------------------------------------------------------

    private static void BuildMade(PageBuilder page)
    {
        var made = new ItemPicker("Add a crafted good",
            "Every recipe known in this world that makes pills, talismans, poisons, gear, formation disks or puppets, made as its craftsman would at the quality chosen on the page. No maker's seal, flame or masterpiece.",
            "Add", "No recipe matches.",
            GatherDesigns,
            e => Add((w, c) => ItemEdits.AddMade(w, c, (Design)e.Value)),
            Note);

        var manuals = new ItemPicker("Add a manual",
            "Every art in the world that can be handed on, written as a manual the game would give. Reading it teaches the art as any manual does.",
            "Add", "No art matches.",
            (w, _) => GatherManuals(w),
            e => Add((w, c) => ItemEdits.AddManual(w, c, (Technique)e.Value)),
            ManualNote);

        page.Section("Crafted goods and manuals")
            .Row("Add a crafted good", "From the world's recipes: pills by recipe, talismans, weapons, armour and the rest. The world gains recipes as its craftsmen work.", Opener(made))
            .ChoiceAction("Every crafted good", "One of each recipe known in the world: the amount of what stacks, a single piece of gear, disks and puppets.",
                MadeGroups.Select(g => g.Label).ToList(), "Add all",
                i => Add((w, c) =>
                {
                    int n = ItemEdits.AddAllMade(w, c, MadeGroups[i].Has);
                    string bag = Target.IsPlayer ? "your bag" : $"{c.FullName}'s bag";
                    return n == 0 ? "The world knows no such recipe yet." : $"Added to {bag}: the goods of {n} recipes.";
                }))
            .Row("Add a manual", "Any art that can be handed on, known or not.", Opener(manuals))
            .ChoiceAction("Every manual", "One manual of each art that can be handed on, of one grade or of all. A manual already in the bag is not added again.",
                Enumerable.Range(1, Item.TopGrade).Reverse().Select(g => $"{Item.GradeName(g)} grade").Prepend("Every grade").ToList(), "Add all",
                i => Add((w, c) =>
                {
                    int? grade = i == 0 ? null : Item.TopGrade + 1 - i;
                    int n = ItemEdits.AddAllManuals(w, c, grade);
                    string bag = Target.IsPlayer ? "your bag" : $"{c.FullName}'s bag";
                    return n == 0 ? $"No new manual to add to {bag}." : $"Added to {bag}: {n} manual{(n == 1 ? "" : "s")}.";
                }));
    }

    /// <summary>The groups "Every crafted good" offers, by what the recipe makes.</summary>
    private static readonly (string Label, Func<ItemKind, bool> Has)[] MadeGroups =
    {
        ("Pills", k => k == ItemKind.Pill),
        ("Talismans", k => k == ItemKind.Talisman),
        ("Poisons", k => k == ItemKind.Poison),
        ("Weapons, armour and accessories", k => k is ItemKind.Weapon or ItemKind.Armor or ItemKind.Accessory),
        ("Crafting tools", k => k == ItemKind.Tool),
        ("Formation disks and puppets", k => k is ItemKind.FormationDisk or ItemKind.Puppet),
        ("Everything", _ => true),
    };

    private static List<ItemPicker.Entry> GatherDesigns(World w, Character _)
    {
        return w.Designs.Values
            .Where(ItemEdits.Makeable)
            .OrderByDescending(d => d.Grade)
            .ThenBy(d => d.Name, StringComparer.Ordinal)
            .Select(d =>
            {
                string kind = ItemEdits.KindName(d.Output);
                string maker = d.CreatorId is int id && w.Find(id) is { } by ? by.FullName : "";
                string search = $"{d.Name} {kind} {d.Profession} {d.Element} {Item.GradeName(d.Grade)} {maker}".ToLowerInvariant();
                return new ItemPicker.Entry(d, d.Name, kind, d.Grade, search, () =>
                {
                    string text = d.Profession.ToString();
                    if (d.Element is Element e)
                        text += $", {e}";
                    if (maker.Length > 0)
                        text += $", recipe of {maker}";
                    string summary;
                    try { summary = CraftingRules.MakeItem(d, ItemEdits.Quality, d.CreatorId).Summary; }
                    catch { summary = ""; }
                    return summary.Length > 0 ? $"{text}. {summary}" : text + ".";
                });
            })
            .ToList();
    }

    private static List<ItemPicker.Entry> GatherManuals(World w)
    {
        return w.Techniques.Values
            .Where(TechniqueForge.Passable)
            .OrderByDescending(t => t.Grade)
            .ThenByDescending(t => t.Quality)
            .ThenBy(t => t.Name, StringComparer.Ordinal)
            .Select(t =>
            {
                string kind = t.KindName;
                string search = $"{t.Name} {kind} {t.Element} {Item.GradeName(t.Grade)}".ToLowerInvariant();
                return new ItemPicker.Entry(t, t.Name, kind, t.Grade, search, () =>
                {
                    string text = $"Quality {t.Quality:P0}";
                    if (t.Demonic)
                        text += ", demonic";
                    if (t.Forbidden != ForbiddenCost.None)
                        text += ", forbidden";
                    return $"{text}. {t.Summary}.";
                });
            })
            .ToList();
    }

    // --- Heaven treasures -------------------------------------------------------------------------

    private static void BuildTreasures(PageBuilder page)
    {
        var roots = ItemEdits.RootTreasures;
        var bodies = ItemEdits.BodyTreasures;
        SectionBuilder section = page.Section("Heaven treasures", "Refined, they remake the spiritual root or the body. Their purity rolls as the game rolls it.");

        if (roots.Count > 0)
            section.ChoiceAction("Root treasure", "Leaves a spiritual root of the element, or of that many elements, when refined.",
                roots.Select(r => r.Label).ToList(), "Add",
                i => Add((w, c) => ItemEdits.AddRootTreasure(w, c, roots[i].Elements, roots[i].Single)));
        else
            section.Button("Root treasure", "", "Add", () => { }).Unavailable("Could not read the root treasures in this game version.");

        if (bodies.Count > 0)
            section.ChoiceAction("Body treasure", "An origin essence: refined, it makes the physique its owner's. Rarest first.",
                bodies.Select(b => $"{b.Name} ({b.Rarity})").ToList(), "Add",
                i => Add((w, c) => ItemEdits.AddBodyTreasure(w, c, bodies[i])));
        else
            section.Button("Body treasure", "", "Add", () => { }).Unavailable("Could not read the body treasures in this game version.");
    }

    // --- The bag ----------------------------------------------------------------------------------

    private static IEnumerable<Item> Bag()
    {
        if (Target.Current is not { } c)
            return Enumerable.Empty<Item>();
        Func<Item, bool> has = BagFilters[Math.Clamp(bagFilter, 0, BagFilters.Length - 1)].Has;
        return c.Inventory.Where(has).OrderByDescending(i => i.AcquiredOrder);
    }

    private static void BuildBag(PageBuilder page)
    {
        page.Section(() => $"{Target.Whose} bag", "Newest first. Remove takes the whole stack, as Discard does in the Inventory tab.")
            .Choice("Show", "", BagFilters.Select(f => f.Label).ToList(),
                () => bagFilter,
                i => bagFilter = i)
            .Items(() =>
                {
                    if (Target.Current is not { } c)
                        return Array.Empty<ListItem>();
                    return Bag().Take(MaxBagRows)
                        .Select(i => new ListItem(i.Id.ToString(),
                            (i.Count > 1 ? $"{i.Count:N0}× " : "") + i.Name,
                            ItemEdits.Facts(c, i)))
                        .ToList();
                },
                "Remove",
                key => Target.WithTarget(c =>
                {
                    if (!long.TryParse(key, out long id) || c.Inventory.FirstOrDefault(i => i.Id == id) is not { } item)
                    {
                        Ui.Toast("It is no longer there.", ToastKind.Warning);
                        return;
                    }
                    string name = item.Count > 1 ? $"{item.Count:N0}× {item.Name}" : item.Name;
                    if (ItemEdits.Remove(c, item) is { } why)
                        Ui.Toast(why, ToastKind.Warning);
                    else
                        Ui.Toast($"Removed: {name}.", ToastKind.Success);
                }),
                "Nothing here.")
            .Text(() =>
            {
                int total = Bag().Count();
                return total > MaxBagRows ? $"{total - MaxBagRows} more." : "";
            });
    }
}
