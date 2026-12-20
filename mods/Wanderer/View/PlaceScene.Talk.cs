using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Social;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HarmonyLib;
using SandboxCultivation.Ui;
using SandboxCultivation.Ui.Overlays;
using SandboxCultivation.Ui.Tabs;

namespace Wanderer.View;

// Dealing with the people of a place (roadmap item 5). Owned by the talk work.
//
// Someone of the game's in front of you: E (or a click) opens the game's own chooser with the very dealings its
// "People here" rows offer (PersonQuick.All: Drink, Talk, Interact, Gift, Trade, Company, Guidance, Spar) and their
// sheet, each checked, explained and charged exactly as the game's buttons do it. While you deal with them they stop
// and turn to you. The ordinary folk only pass the time of day, and now and then, in a town, point you at something
// that is really there.
internal sealed partial class PlaceScene
{
    private static readonly AccessTools.FieldRef<GameScreen, Overlay?> overlayOf = AccessTools.FieldRefAccess<GameScreen, Overlay?>("overlay");

    /// <summary>The one who has stopped to deal with you, while the game's chooser (or what it led to) is open.</summary>
    private Walker2? held;

    /// <summary>Someone of the game's in front of you.</summary>
    private (string Text, Action Do)? PersonAhead(World world, Character player, Character who)
    {
        KeepHeld();
        Walker2? o = others.FirstOrDefault(x => x.Who == who);
        if (o != null)
            Hold(o, 0.6f); // they stop and look at you while you stand before them
        string seen = DivineSense.DescribeCultivation(player, who);
        if (seen == "Mortal")
            seen = "mortal";
        return ($"{who.FullName}, {seen}  [E]", () => Deal(world, player, who, o));
    }

    /// <summary>One of the ordinary folk in front of you.</summary>
    private (string Text, Action Do)? FolkAhead(World world, Character player, Walker2 f)
    {
        KeepHeld();
        Hold(f, 0.6f);
        return ("Talk  [E]", () =>
        {
            Hold(f, 2.5f);
            Say(Loc.Type is LocationType.MortalTown or LocationType.City && Random.Shared.Next(3) == 0 && Hint(world, f) is { } hint ? hint : f.Words);
        });
    }

    // --- Real people -----------------------------------------------------------------------------

    /// <summary>
    /// The game's own dealings with someone, as its People-here rows have them (PersonQuick.All, in its order) and
    /// their sheet (RelationsTab.SheetButton), in the game's chooser. What cannot be done now stays on the list with
    /// the game's reason, and picking it only tells you that reason.
    /// </summary>
    private void Deal(World world, Character player, Character who, Walker2? o)
    {
        var g = GameMap.ScreenOf(view);
        if (g == null || Busy(world))
            return;
        if (who.IsBeast)
        {
            // The game's people list leaves beasts out; their sheet is all it offers here.
            g.ShowSheet(who);
            return;
        }
        if (o != null)
        {
            held = o;
            Hold(o, 600f);
        }

        var options = new List<(string Label, string Hint, Action Pick)>();
        void Add(string label, string what, string? why, Action act) =>
            options.Add((label, why ?? what, () =>
            {
                Release();
                if (why != null)
                    Say(why);
                else
                    act();
            }));

        // As PersonQuick.All builds each button: the same reasons, the same calls.
        Add("Drink", "share a jar of wine",
            Beastly(g, who, "share a jar of wine") ?? global::Cultivation.Sim.Social.People.CannotDrink(g.World, g.Player, who),
            () => Tell(global::Cultivation.Sim.Social.People.Drink(g.World, g.Player, who)));
        Add("Talk", "talk of the dao, of life, rumours...: how it lands depends on who they are (once a month each)",
            RelationsTab.CannotTalk(g, who),
            () => RelationsTab.Talk(g, who));
        Add("Interact...", "every way of dealing with them",
            who.Alive ? null : "They are dead.",
            () => RelationsTab.Interact(g, who));
        Add("Gift", "give them something from your bag, or spirit stones",
            Beastly(g, who, "hand over a gift") ?? Beings.Cannot(g.Player, Deed.Gift),
            () => RelationsTab.GiftMenu(g, who));
        Add("Trade", "buy what they carry, or sell them what they can use",
            Beastly(g, who, "trade") ?? Bartering.CannotTrade(g.World, g.Player, who),
            () => TradeMenus.Person(g, who));
        Add("Company", "spend 2 months in their company: they warm to you",
            Beastly(g, who, "keep company with people") ?? Interactions.CannotKeepCompany(g.World, g.Player, who),
            () => g.Passing("Company", () => Interactions.KeepCompany(g.World, g.Player, who)));
        Add("Guidance", "ask for guidance: insight, mastery, perhaps an art (a month)",
            Beastly(g, who, "ask people for guidance") ?? Interactions.CannotAskGuidance(g.World, g.Player, who),
            () => g.Passing("Guidance", () => Interactions.AskGuidance(g.World, g.Player, who)));
        Add("Spar", "a friendly duel",
            Beastly(g, who, "spar with people") ?? (Vessels.Bound(g.Player) ? "A voice in a vessel has no hands to spar with." : Interactions.CannotSpar(g.World, g.Player, who)),
            () => g.StartCombat(who, null, spar: true));
        Add("Their sheet", "their sheet: roots, physique, blood, gifts, daos and arts",
            Sheets.CannotView(g.World, g.Player, who),
            () => g.ShowSheet(who));

        g.Choose(who.FullName, About(world, player, who), options, onCancel: Release);
    }

    /// <summary>The game's own line on them, as its People-here row and Interact page put it.</summary>
    private static string About(World world, Character player, Character who)
    {
        string calling = NpcTalent.Calling(who) is { } c ? ", " + c : "";
        string side = Leadership.Affiliation(world, who, who.Visitor ? "from the world of " + who.OriginWorld : "rogue");
        string bond = Interactions.Describe(world, player, who);
        return $"{who.FullName} ({who.SexWord}), {DivineSense.DescribeCultivation(player, who)}{calling}, {side}, age {who.AgeYears(world.Date)}."
            + $"\nTraits: {string.Join(", ", who.Traits)}. Opinion of you: {who.OpinionOf(player.Id):+0;-0;0}." + (bond.Length > 0 ? " Bond: " + bond + "." : "");
    }

    /// <summary>PersonQuick's own check (private there): one playing a beast cannot deal with people.</summary>
    private static string? Beastly(GameScreen g, Character n, string what)
    {
        if (!BeastPlay.Playing(g.World, g.Player) || n.IsBeast)
            return null;
        return BeastPlay.CannotHandle(g.Player, what) ?? "A beast has no words for people.";
    }

    /// <summary>They stand where they are for a while, turned to you.</summary>
    private void Hold(Walker2 o, float seconds)
    {
        o.Wait = Math.Max(o.Wait, seconds);
        int dx = Math.Sign(me.X - o.T.X);
        if (dx != 0 && o.Prog >= 1f)
            o.Face = dx;
    }

    /// <summary>The one you dealt with goes about again.</summary>
    private void Release()
    {
        if (held != null)
            held.Wait = 0.8f;
        held = null;
    }

    /// <summary>Lets the one held go when nothing of the game's is open any more (closed some other way).</summary>
    private void KeepHeld()
    {
        if (held == null)
            return;
        var g = GameMap.ScreenOf(view);
        if (g == null || overlayOf(g) == null)
            Release();
    }

    // --- The ordinary folk ------------------------------------------------------------------------

    /// <summary>
    /// A townsman's pointer to something really in the place: where the market square is, or someone of note who is
    /// here (by the game's own people of the place, where they are and what the game has them doing). Null if
    /// there is nothing to tell.
    /// </summary>
    private string? Hint(World world, Walker2 f)
    {
        var tips = new List<string>();
        if (f.Block >= 0 && f.Block < grid.Count)
        {
            Tile at = grid.Tiles[f.Block];
            Tile? market = grid.Tiles.FirstOrDefault(t => t.Feature == TileFeature.Market);
            if (market != null)
                tips.Add(market.Index == at.Index
                    ? "\"Looking to buy? You're standing in the market square.\""
                    : $"\"The stalls? In the market square, {Way(at, market)}.\"");
        }
        if (People.ByPlace(world).TryGetValue(Loc.Id, out var here))
        {
            var noted = here.Where(c => !c.IsBeast && c.Alive).Take(6).ToList();
            if (noted.Count > 0)
            {
                Character who = noted[Random.Shared.Next(noted.Count)];
                int tile = Math.Clamp(LocalMap.TileOf(world, who), 0, grid.Count - 1);
                Tile spot = grid.Tiles[tile];
                string where = (spot.Feature == TileFeature.Gate || (spot.Index == 0 && spot.Feature == TileFeature.Open) ? "at " : "in ") + LocalMap.Name(Loc, spot);
                // What a townsman sees of them: as a mortal's eye takes them.
                bool immortal = Suppression.RealmSeen(MajorRealm.Mortal, who) > MajorRealm.Mortal;
                string doing = global::Cultivation.Sim.Social.People.Doing(world, who);
                tips.Add(immortal
                    ? $"\"An immortal is in town: {who.FullName}. Over {where}, {doing}, last I saw.\""
                    : $"\"{who.FullName}? {Cap(where)}, {doing}, last I saw.\"");
            }
        }
        return tips.Count == 0 ? null : tips[Random.Shared.Next(tips.Count)];
    }

    /// <summary>Which way one spot of the place lies from another, as a townsman would point.</summary>
    private static string Way(Tile from, Tile to)
    {
        int dx = to.X - from.X, dy = to.Y - from.Y;
        string ns = dy < 0 ? "north" : dy > 0 ? "south" : "";
        string ew = dx < 0 ? "west" : dx > 0 ? "east" : "";
        if (Math.Abs(dy) > 2 * Math.Abs(dx))
            ew = "";
        else if (Math.Abs(dx) > 2 * Math.Abs(dy))
            ns = "";
        return "off to the " + ns + ew;
    }
}
