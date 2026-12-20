using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Meridian.UI;

namespace HeavenDefier.Features;

/// <summary>
/// The three treasures: Qi, Body and Soul (MortalPaths.Cultivating), the paths Defiance makes one.
///
/// A character walks one main path (Character.Path, Cultivation) and any others as ExtraPaths
/// (PathProgress: path and its own CultivationState); AllPaths lists them all. Paths.Begin adds an
/// extra path from its first step (Paths.CannotBegin: a root for Qi, Spirit 35 for Soul, no
/// ghost or spirit flesh...). Only the focused path (FocusPath, else Path: ActivePath) gathers qi
/// each month (CultivationSystem.CultivateMonths); the others grow by what is poured into them
/// directly (AddQi with a path) and by the trodden-road bonus when they lag behind.
/// Defiance.Asked lists the treasures the body can walk; Ready needs each of them Full (the last
/// stage of Golden Immortal, qi full). Breaking through then calls Defiance.Unite.
///
/// Ongoing (player only): the other treasures cultivate alongside the focus, and the uniting
/// breakthrough (and its three trials) always succeeds.
/// </summary>
[Feature]
internal static class ThreeBodiesFeature
{
    public const string AlongsideFeature = "threebodies.alongside";
    public const string SureFeature = "threebodies.sure";

    private static Settings S => HeavenDefierMod.Settings;

    public static void Install(HarmonyLib.Harmony h)
    {
        const string system = "Cultivation.Sim.Systems.CultivationSystem";
        Type me = typeof(ThreeBodiesFeature);
        Hooks.Patch(h, AlongsideFeature, $"{system}:CultivateMonths", me, postfix: nameof(CultivateMonthsPostfix));
        Hooks.Patch(h, SureFeature, $"{system}:BreakthroughChance", me, postfix: nameof(BreakthroughChancePostfix));
        Hooks.Patch(h, SureFeature, $"{system}:TribulationChance", me, postfix: nameof(TribulationChancePostfix),
            // The core overload: since 0.13.71 a (World, Character, RealmInfo, double) wrapper calls it.
            args: new[] { typeof(Cultivation.Sim.Characters.Character), typeof(Cultivation.Sim.Cultivation.RealmInfo), typeof(double) });
        Hooks.Patch(h, SureFeature, $"{system}:CompleteTribulation", me, prefix: nameof(CompleteTribulationPrefix));
    }

    // --- Ongoing ---------------------------------------------------------------------------------

    /// <summary>The other treasures gather their own monthly qi, times the pace, as the focus does.</summary>
    private static void CultivateMonthsPostfix(World world, Character c, int months)
    {
        double pace = S.AlongsidePace;
        if (pace <= 0 || months <= 0 || c.IsUnited || !HeavenDefierMod.IsPlayer(c))
            return;
        CultivationPath active = c.ActivePath;
        foreach (CultivationPath p in MortalPaths.Cultivating)
        {
            if (p == active || !c.Walks(p))
                continue;
            // Since 0.14 a minor bottleneck cuts a path's gain to a fifth until slow months wear it
            // through; the game wears down only the focus's, so the months wear these too.
            if (c.StateOf(p) is { } state)
                StageNecks.Grind(world, c, state, months);
            double gain = CultivationSystem.MonthlyQiGain(world, c, p) * months * pace;
            if (gain > 0)
                CultivationSystem.AddQi(world, c, gain, p);
        }
    }

    private static bool Uniting(Character c) =>
        S.SureUniting && HeavenDefierMod.IsPlayer(c) && !Realms.IsMax(c.ActiveState.Realm) && Defiance.Uniting(c, c.ActiveState.Realm + 1);

    private static void BreakthroughChancePostfix(Character c, ref double __result)
    {
        if (Uniting(c))
            __result = 1.0;
    }

    private static void TribulationChancePostfix(Character c, RealmInfo target, ref double __result)
    {
        if (target.Realm == MajorRealm.WorldBearer && Uniting(c))
            __result = 1.0;
    }

    private static void CompleteTribulationPrefix(Character c, ref bool survived)
    {
        if (Uniting(c))
            survived = true;
    }

    // --- Read-outs -------------------------------------------------------------------------------

    /// <summary>A line for one treasure: walked or not, and why not.</summary>
    public static Meter? MeterOf(Character c, CultivationPath p)
    {
        string name = Paths.Get(p).Name;
        CultivationState? s = c.StateOf(p);
        if (c.IsUnited)
            return null;
        if (s == null)
            return new Meter(name, 0, 1, c.CanWalk(p) ? "not walked" : "closed to this body");
        string where = s.TitleOn(p) + (Defiance.Full(s) ? ", full at the peak" : "");
        return new Meter($"{name}{(p == c.ActivePath ? " (focus)" : "")}", s.Qi, Math.Max(1, s.QiRequired),
            $"{where}  {s.Qi:N0} / {s.QiRequired:N0}");
    }

    // --- One-shot actions ------------------------------------------------------------------------

    /// <summary>
    /// Takes up every treasure the body can walk but does not, by the game's Paths.Begin (without
    /// the world's earned-paths rule, as the game's own shortcuts do). Returns what happened.
    /// </summary>
    public static (bool Done, string Message) TakeUpMissing(Character c)
    {
        if (c.IsUnited)
            return (false, "The three are already one.");
        var begun = new List<string>();
        var refused = new List<string>();
        foreach (CultivationPath p in MortalPaths.Cultivating)
        {
            if (c.Walks(p))
                continue;
            string name = Paths.Get(p).Name;
            if (Paths.CannotBegin(c, p) is { } why)
            {
                refused.Add($"{name}: {why}");
                continue;
            }
            Paths.Begin(c, p);
            begun.Add(name);
        }
        if (begun.Count == 0 && refused.Count == 0)
            return (false, "Every path of the three is already walked.");
        string text = begun.Count > 0 ? $"{c.FullName} takes up {string.Join(" and ", begun)} from the first step." : "";
        if (refused.Count > 0)
            text = (text + " " + string.Join(" ", refused)).Trim();
        return (begun.Count > 0, text);
    }

    /// <summary>Runs an action with the given path as the focus, then puts the focus back.</summary>
    private static T OnPath<T>(Character c, CultivationPath p, Func<T> action)
    {
        CultivationPath? before = c.FocusPath;
        c.FocusPath = p == c.Path ? null : p;
        try
        {
            return action();
        }
        finally
        {
            c.FocusPath = before;
        }
    }

    private static string? CannotPush(Character c, CultivationPath p)
    {
        if (!c.Alive)
            return $"{c.FullName} is dead.";
        if (c.IsUnited)
            return "The three are one: push the one path on the Cultivation page.";
        CultivationState? s = c.StateOf(p);
        if (s == null)
            return $"{c.FullName} does not walk {Paths.Get(p).Name}.";
        if (!c.CanWalk(p))
            return $"This body is closed to {Paths.Get(p).Name}.";
        if (Faith.Carries(c, s))
            return $"{Paths.Get(p).Name} is past Golden Immortal and stands on the world now.";
        return null;
    }

    /// <summary>Fills one path's every stage to its bottleneck, through the game's ClimbStages.</summary>
    public static (bool Done, string Message) Fill(World world, Character c, CultivationPath p)
    {
        if (CannotPush(c, p) is { } why)
            return (false, why);
        int n = OnPath(c, p, () => CultivationFeature.FillToPeak(world, c));
        Defiance.Refresh(c);
        CultivationState s = c.StateOf(p)!;
        return (true, n == 0 ? $"{Paths.Get(p).Name} is already at its bottleneck." : $"{Paths.Get(p).Name} stands at the bottleneck of {s.TitleOn(p)}.");
    }

    /// <summary>
    /// Breaks one path through to its next realm by the game's own success path (no roll, no
    /// tribulation). Stops at the peak of Golden Immortal: past it lies the road, and breaking one
    /// path through there would make the three one, ready or not.
    /// </summary>
    public static (bool Done, string Message) BreakThrough(World world, Character c, CultivationPath p)
    {
        if (CannotPush(c, p) is { } why)
            return (false, why);
        CultivationState s = c.StateOf(p)!;
        if (s.Realm >= MajorRealm.GoldenImmortal)
            return (false, $"{Paths.Get(p).Name} is at Golden Immortal: beyond it lies the road. Fill it, then unite (below) or take a road on the Roads page.");
        (bool done, string message) = OnPath(c, p, () => CultivationFeature.BreakThrough(world, c));
        Defiance.Refresh(c);
        return (done, done ? $"{Paths.Get(p).Name} enters {c.StateOf(p)!.TitleOn(p)}." : message);
    }

    /// <summary>
    /// Brings every treasure the body walks to the peak of Golden Immortal, full, as the game's own
    /// Defiance.MakeReady does: a path not taken up is begun, a path below is raised (never
    /// lowered), and a path with no method is given one (grade 5, of the character's element).
    /// Golden Immortal is a realm above the clouds, so the character must have ascended.
    /// </summary>
    public static (bool Done, string Message) ToPeak(World world, Character c)
    {
        if (!c.Alive)
            return (false, $"{c.FullName} is dead.");
        if (c.IsUnited)
            return (false, "The three are already one.");
        if (!UpperRealm.Above(world, c))
            return (false, "Golden Immortal is a realm above the clouds: ascend first (the Upper Realm page).");
        TakeUpMissing(c);
        var raised = new List<string>();
        bool methods = false;
        foreach (CultivationPath p in Defiance.Asked(c))
        {
            if (c.StateOf(p) is not { } s || Realms.PastGolden(s.Realm))
                continue;
            if (!Defiance.Full(s))
            {
                s.Realm = MajorRealm.GoldenImmortal;
                s.Stage = s.Info.Stages;
                s.Qi = s.QiRequired;
                raised.Add(Paths.Get(p).Name);
            }
            if (!c.IsBeast && !CultivationSystem.HasMethod(world, c, p))
            {
                Technique t = TechniqueForge.RandomMethod(world, world.Rng, p, FiveElements.Of(c), 5, null);
                FactionSystem.Learn(c, t, setMethodIfNone: false, 60.0);
                c.LapsedMethods.Remove(p);
                c.SetMethodOn(p, t.Id);
                methods = true;
            }
        }
        if (methods)
            MethodTraits.Refresh(world, c);
        Defiance.Refresh(c);
        if (raised.Count == 0 && !methods)
            return (false, "Every path of the three already stands full at the peak.");
        return (true, raised.Count > 0
            ? $"{string.Join(", ", raised)} now full at the peak of Golden Immortal."
            : "Each path of the three now has a method.");
    }

    /// <summary>
    /// Makes the three one now. For one not yet on a road: the defying road is chosen and the game's
    /// own breakthrough runs (CultivationSystem.Advance calls Defiance.Unite: methods fused, the
    /// chronicle told, jealousy and the reckoning begun), no roll and no tribulation; the game's
    /// gates hold (each of the three full, a concept forged into a dao of one's own). For one on the
    /// faith road: Defiance.Unite, keeping the realm the world carried them to.
    /// </summary>
    public static (bool Done, string Message) UniteNow(World world, Character c)
    {
        if (!c.Alive)
            return (false, $"{c.FullName} is dead.");
        if (c.IsUnited)
            return (false, "The three are already one.");
        if (c.Faithful)
            return RoadsFeature.UniteKeeping(world, c);
        if (RoadsFeature.CannotUniteKeeping(world, c) is { } why)
            return (false, why);
        // The breakthrough is made from a treasure path at the peak.
        if (!Defiance.IsTreasure(c.ActivePath) || !Defiance.Full(c.ActiveState))
            c.FocusPath = Defiance.Asked(c).FirstOrDefault(p => c.StateOf(p) is { } s && Defiance.Full(s)) is var f && f != c.Path ? f : null;
        return RoadsFeature.TakeRoad(world, c, Road.Defiance);
    }
}
