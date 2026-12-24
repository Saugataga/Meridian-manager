using System.Reflection;
using System.Reflection.Emit;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Core;
using Cultivation.Sim.Events;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Meridian;
using SandboxCultivation.Ui;
using SandboxCultivation.Ui.Overlays;

namespace HeavenDefier.Features;

/// <summary>
/// Fate: how often the game's rare events come to the player.
///
/// How the game picks them: once a month of time passing (not in seclusion), PlayerActions calls
/// EventCatalog.MaybeTrigger for the player. It builds a list of (event id, weight) for everything
/// whose conditions hold right now (encounters come from Encounters.Options via SocietyEvents.Options,
/// with the "more:" prefix), then rolls one gate, rng.Chance(probability) (11% a month travelling,
/// 6% in the wilds, 1.5% in a settlement, less with concealment), and if it passes picks one entry
/// by weight. A blank entry ("", 2.5) means "nothing happens".
///
/// The hook replaces that gate call with <see cref="Gate"/>, which sees the list. It rescales the
/// weights of the events on the Fate page and scales the gate by (new total / old total), so each
/// event's real monthly chance is multiplied by exactly its factor while every other event keeps its
/// own (until the gate reaches 100%). Only events already in the list are touched, so an event whose
/// conditions do not hold can never be forced.
/// </summary>
[Feature]
internal static class FateFeature
{
    public const string OddsFeature = "fate.odds";
    public const string RingFeature = "fate.ring";
    public const string NowFeature = "fate.now";

    public const string Ring = "remnant_soul";
    public const double Always = -1;

    private const string Target = "Cultivation.Sim.Events.EventCatalog:MaybeTrigger";

    public static void Install(Harmony harmony)
    {
        try
        {
            MethodInfo method = AccessTools.Method(Target) ?? throw new MissingMethodException(Target);
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(FateFeature), nameof(GateTranspiler)));
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(OddsFeature, Target, e);
        }

        Hooks.Patch(harmony, RingFeature, Target, typeof(FateFeature), prefix: nameof(RingPrefix), finalizer: nameof(RingFinalizer));

        try
        {
            screenField = AccessTools.FieldRefAccess<SandboxCultivation.Main, Control?>("currentScreen");
            overlayField = AccessTools.FieldRefAccess<GameScreen, Overlay?>("overlay");
            _ = AccessTools.Method(typeof(EventCatalog), nameof(EventCatalog.Trigger)) ?? throw new MissingMethodException("EventCatalog.Trigger");
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(NowFeature, "SandboxCultivation.Ui.GameScreen", e);
        }
    }

    // --- The monthly roll ------------------------------------------------------------------------

    /// <summary>
    /// In MaybeTrigger, finds <c>rng.Chance(probability)</c> immediately followed by a test of the
    /// event list's Count (<c>if (!rng.Chance(probability) || list.Count == 0) return false;</c>)
    /// and turns it into <c>Gate(rng, probability, list, p)</c>.
    /// </summary>
    private static IEnumerable<CodeInstruction> GateTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> code = instructions.ToList();
        MethodInfo chance = AccessTools.Method(typeof(Rng), nameof(Rng.Chance), new[] { typeof(double) });
        MethodInfo count = AccessTools.PropertyGetter(typeof(List<(string, double)>), "Count");
        MethodInfo gate = AccessTools.Method(typeof(FateFeature), nameof(Gate));

        int found = -1;
        CodeInstruction? loadList = null;
        for (int i = 0; i < code.Count - 3; i++)
        {
            if (!code[i].Calls(chance) || !code[i + 1].Branches(out _) || !code[i + 2].IsLdloc() || !code[i + 3].Calls(count))
                continue;
            if (found >= 0)
                throw new InvalidOperationException("the event roll appears more than once");
            found = i;
            loadList = code[i + 2];
        }
        if (found < 0 || loadList == null)
            throw new InvalidOperationException("the event roll was not found");

        code[found] = new CodeInstruction(OpCodes.Call, gate).MoveLabelsFrom(code[found]).MoveBlocksFrom(code[found]);
        code.InsertRange(found, new[]
        {
            new CodeInstruction(loadList.opcode, loadList.operand),
            new CodeInstruction(OpCodes.Ldarg_1),
        });
        return code;
    }

    /// <summary>Stands in for the game's monthly event roll. Returns whether an event comes.</summary>
    public static bool Gate(Rng rng, double probability, List<(string Id, double Weight)> list, Character p)
    {
        if (!HeavenDefierMod.IsPlayer(p) || list.Count == 0)
            return rng.Chance(probability);
        Settings s = HeavenDefierMod.Settings;
        if (s.FateOverall == 1 && s.FateOdds.Count == 0)
            return rng.Chance(probability);

        try
        {
            if (list.Any(o => Factor(o.Id) == Always))
            {
                list.RemoveAll(o => Factor(o.Id) != Always);
                for (int i = 0; i < list.Count; i++)
                    if (list[i].Weight <= 0)
                        list[i] = (list[i].Id, 1);
                return true;
            }

            double before = list.Sum(o => Math.Max(0, o.Weight));
            if (before <= 0)
                return rng.Chance(probability);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                double f = Factor(list[i].Id);
                if (f == 1)
                    continue;
                if (f <= 0)
                    list.RemoveAt(i);
                else
                    list[i] = (list[i].Id, list[i].Weight * f);
            }
            double after = list.Sum(o => Math.Max(0, o.Weight));
            if (after <= 0)
                return false;
            return rng.Chance(Math.Min(1.0, probability * after / before));
        }
        catch (Exception e)
        {
            HeavenDefierMod.Instance.Log.Warn($"Fate: the event roll failed, using the game's own: {e.Message}");
            return rng.Chance(probability);
        }
    }

    /// <summary>The factor for one event: 1 for events not on the Fate page, 0 never, -1 always.</summary>
    public static double Factor(string id)
    {
        if (!FateEvents.ById.ContainsKey(id))
            return 1;
        Settings s = HeavenDefierMod.Settings;
        double v = s.FateOdds.TryGetValue(id, out double odds) ? odds : 1;
        if (v < 0)
            return Always;
        return v * Math.Max(0, s.FateOverall);
    }

    // --- The voice in the ring, again ------------------------------------------------------------

    /// <summary>
    /// The game offers the ring only while p.Fortunes lacks "remnant_soul" (it adds it when the ring
    /// is found). With "Again in this life" the marker is lifted for the length of the monthly roll
    /// and put back after, so nothing else ever sees it missing.
    /// </summary>
    private static void RingPrefix(Character p, out bool __state)
    {
        __state = HeavenDefierMod.Settings.RingAgain && HeavenDefierMod.IsPlayer(p) && p.Fortunes.Remove(Ring);
    }

    private static void RingFinalizer(Character p, bool __state)
    {
        if (__state)
            p.Fortunes.Add(Ring);
    }

    // --- Happen now --------------------------------------------------------------------------------

    private static AccessTools.FieldRef<SandboxCultivation.Main, Control?>? screenField;
    private static AccessTools.FieldRef<GameScreen, Overlay?>? overlayField;

    private static GameScreen? Screen()
    {
        if (screenField == null || Game.Root is not SandboxCultivation.Main main)
            return null;
        return screenField(main) is GameScreen screen && GodotObject.IsInstanceValid(screen) ? screen : null;
    }

    /// <summary>Why no event can be started now, or null if one can.</summary>
    public static string? Blocked(World w, Character p)
    {
        if (!p.Alive)
            return "The dead meet no one.";
        if (w.PendingEvent != null)
            return "Answer the event already waiting first.";
        if (SecretRealms.Inside(w, p))
            return "Not inside a secret realm.";
        if (w.PlayerSecluded || InnerWorld.InPocket(w, p))
            return "Nothing finds you in seclusion.";
        GameScreen? screen = Screen();
        if (screen == null)
            return "Return to the game screen first.";
        if (overlayField != null && overlayField(screen) != null)
            return "Finish what is on screen first.";
        return null;
    }

    private static List<string> cached = new();
    private static ulong cachedAt;
    private static (int Months, int Location, int Player) cachedFor;

    /// <summary>
    /// The page's events whose conditions hold right now, by the game's own lists of what may come:
    /// SocietyEvents.Options (sect events, the hidden master, every encounter), the ring, and the
    /// hidden cave in the wilds. Re-read at most every two seconds.
    /// </summary>
    public static IReadOnlyList<string> PossibleNow(World w, Character p)
    {
        ulong now = Time.GetTicksMsec();
        var key = (w.Date.TotalMonths, p.LocationId, p.Id);
        if (key == cachedFor && now - cachedAt < 2000)
            return cached;
        cachedFor = key;
        cachedAt = now;

        var ids = new List<string>();
        if (Blocked(w, p) == null)
        {
            ids.AddRange(SocietyEvents.Options(w, p).Select(o => o.Id).Where(id => FateEvents.ById.TryGetValue(id, out FateEvent? e) && e.Now));
            if (!p.Fortunes.Contains(Ring) || (HeavenDefierMod.Settings.RingAgain && Hooks.Why(RingFeature) == null))
                ids.Add(Ring);
            if (w.LocationOf(p).IsWild)
                ids.Add("cave");
            ids = ids.Distinct().Where(id => BeastPlay.EventFits(w, p, id)).ToList();
            if (w.LocationOf(p).CultivatorCity)
                ids.RemoveAll(Interruptions.IsFight);
        }
        cached = ids;
        return cached;
    }

    /// <summary>Starts an event through the game's own EventCatalog.Trigger, then shows it as the game does.</summary>
    public static string? HappenNow(string id)
    {
        if (Game.World is not { } w || Game.Player is not { } p)
            return "Load a journey first.";
        if (Blocked(w, p) is { } why)
            return why;
        cachedAt = 0;
        if (!PossibleNow(w, p).Contains(id))
            return "It cannot come about here and now.";

        // As in MaybeTrigger: finding the ring marks it found.
        if (id == Ring)
            p.Fortunes.Add(Ring);
        if (EventCatalog.Trigger(w, p, id) == null)
            return "It did not come about.";
        cachedAt = 0;

        Meridian.UI.Ui.Close();
        Callable.From(() =>
        {
            try
            {
                if (Screen() is { } screen)
                    screen.AfterAction();
            }
            catch (Exception e)
            {
                HeavenDefierMod.Instance.Log.Warn($"Fate: could not show the event at once: {e.Message}");
            }
        }).CallDeferred();
        return null;
    }
}
