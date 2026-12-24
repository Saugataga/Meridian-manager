using System.Reflection;
using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Combat;
using Cultivation.Sim.Core;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Meridian;
using SandboxCultivation.Ui;
using SandboxCultivation.Ui.Overlays;

namespace HeavenDefier.Features;

/// <summary>
/// Fights, for the player only. Every fight in the game, the player's or not, is a CombatSession;
/// each hook below first finds the player among its fighters (or checks that the combatant it is
/// given is the player), so fights between NPCs are never touched.
///
/// Damage: every blow, art, counter, domain pulse and burn the game measures goes through
/// CombatSystem.Damage(attacker, defender); its result is scaled when one side is the player and
/// the other a foe. Soul strikes have their own measure and are left alone.
///
/// Speed: CombatSystem.Speed decides who acts first each round, and feeds hit, dodge and flight.
///
/// Qi and cooldowns: the player's combat qi and divine sense are filled, and their soul, natal,
/// quick-action, domain and perfection waits cleared, before and after each action and round.
///
/// Live actions: the battle screen (CombatOverlay) holds the fight in progress; the game screen
/// holds the overlay. Ending a fight beats the foes down and lets the game's own CheckEnd decide
/// the result, so the victory screen, mercy choices, loot and karma all follow as usual.
/// </summary>
[Feature]
internal static class CombatFeature
{
    public const string DealtFeature = "combat.damage-dealt";
    public const string TakenFeature = "combat.damage-taken";
    public const string SpeedFeature = "combat.speed";
    public const string QiFeature = "combat.qi";
    public const string CooldownFeature = "combat.cooldowns";
    public const string HitFeature = "combat.hit";
    public const string EscapeFeature = "combat.escape";
    public const string NoFlightFeature = "combat.no-flight";
    public const string EpiphanyFeature = "combat.epiphany";
    public const string UnseenFeature = "combat.win-unseen";
    public const string PlunderFeature = "combat.plunder";
    public const string StonesFeature = "combat.stones";
    public const string LiveFeature = "combat.live";

    private const string Session = "Cultivation.Sim.Combat.CombatSession";
    private const string Sys = "Cultivation.Sim.Combat.CombatSystem";
    private const string Rings = "Cultivation.Sim.Systems.StorageRings";

    private static Settings S => HeavenDefierMod.Settings;

    private static Action<CombatSession>? checkEnd;
    private static Action<CombatOverlay>? render;
    private static AccessTools.FieldRef<SandboxCultivation.Main, Control?>? currentScreen;
    private static AccessTools.FieldRef<GameScreen, Overlay?>? screenOverlay;
    private static AccessTools.FieldRef<CombatOverlay, CombatSession>? overlaySession;

    public static void Install(HarmonyLib.Harmony h)
    {
        Type me = typeof(CombatFeature);

        // Damage is overloaded: the short form only calls this one, so patch it by its parameters.
        MethodInfo? damage = AccessTools.Method(typeof(CombatSystem), nameof(CombatSystem.Damage),
            new[] { typeof(World), typeof(Rng), typeof(Combatant), typeof(Combatant), typeof(Technique), typeof(List<(string, double)>) });
        PatchExact(h, DealtFeature, damage, $"{Sys}.Damage", me, postfix: nameof(DealtPostfix));
        PatchExact(h, TakenFeature, damage, $"{Sys}.Damage", me, postfix: nameof(TakenPostfix));

        Hooks.Patch(h, SpeedFeature, $"{Sys}:Speed", me, postfix: nameof(SpeedPostfix));

        Hooks.Patch(h, QiFeature, $"{Session}:PlayRound", me, prefix: nameof(RoundQi), postfix: nameof(RoundQi));
        Hooks.Patch(h, QiFeature, $"{Session}:Execute", me, prefix: nameof(ActQi));
        Hooks.Patch(h, QiFeature, $"{Session}:QuickAct", me, prefix: nameof(QuickQi), postfix: nameof(QuickQiAfter));
        Hooks.Patch(h, QiFeature, $"{Session}:UnfoldDomain", me, prefix: nameof(DomainQi));

        Hooks.Patch(h, CooldownFeature, $"{Session}:PlayRound", me, prefix: nameof(RoundReady), postfix: nameof(RoundReady));
        Hooks.Patch(h, CooldownFeature, $"{Session}:Execute", me, postfix: nameof(ActReady));
        Hooks.Patch(h, CooldownFeature, $"{Session}:QuickAct", me, prefix: nameof(QuickReady), postfix: nameof(QuickReadyAfter));

        // HitChance is overloaded too; every strike, sweep and natal blow asks the long form.
        MethodInfo? hit = AccessTools.Method(typeof(CombatSystem), nameof(CombatSystem.HitChance),
            new[] { typeof(World), typeof(Combatant), typeof(Combatant), typeof(string), typeof(List<(string, double)>) });
        PatchExact(h, HitFeature, hit, $"{Sys}.HitChance", me, postfix: nameof(HitChancePostfix));
        Hooks.Patch(h, EscapeFeature, $"{Session}:Execute", me, prefix: nameof(FleePrefix));
        Hooks.Patch(h, NoFlightFeature, $"{Session}:CheckEnd", me, prefix: nameof(NoFlightPrefix));
        Hooks.Patch(h, EpiphanyFeature, "Cultivation.Sim.Combat.BattleEpiphany:RoundEnd", me, prefix: nameof(EpiphanyPrefix));

        Hooks.Patch(h, PlunderFeature, $"{Sys}:Loot", me, prefix: nameof(PlunderPrefix));
        // Since 0.14 Loot hands the player a storage ring to search (StorageRings.Open, a setting on by
        // default) or a sealed ring: the stones change hands where they are taken, not in Loot.
        Hooks.Patch(h, StonesFeature, $"{Sys}:TakeAtOnce", me, prefix: nameof(StonesPrefix), postfix: nameof(StonesPostfix));
        Hooks.Patch(h, StonesFeature, $"{Rings}:TakeSealed", me, prefix: nameof(SealedStonesPrefix), postfix: nameof(SealedStonesPostfix));
        Hooks.Patch(h, StonesFeature, $"{Rings}:Take", me, prefix: nameof(SearchStonesPrefix), postfix: nameof(SearchStonesPostfix),
            args: new[] { typeof(World), typeof(Character), typeof(Cultivation.Sim.Systems.StorageRings.Search), typeof(IReadOnlyList<Cultivation.Sim.Systems.StorageRings.Find>) });

        // The game's own end-of-fight check: private.
        try
        {
            MethodInfo method = AccessTools.Method(typeof(CombatSession), "CheckEnd") ?? throw new MissingMethodException($"{Session}.CheckEnd");
            checkEnd = AccessTools.MethodDelegate<Action<CombatSession>>(method);
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(UnseenFeature, $"{Session}.CheckEnd", e);
            Hooks.MarkUnavailable(LiveFeature, $"{Session}.CheckEnd", e);
        }

        // The fight on screen: Main.currentScreen -> GameScreen.overlay -> CombatOverlay.session.
        try
        {
            currentScreen = AccessTools.FieldRefAccess<SandboxCultivation.Main, Control?>("currentScreen");
            screenOverlay = AccessTools.FieldRefAccess<GameScreen, Overlay?>("overlay");
            overlaySession = AccessTools.FieldRefAccess<CombatOverlay, CombatSession>("session");
            MethodInfo method = AccessTools.Method(typeof(CombatOverlay), "Render") ?? throw new MissingMethodException("CombatOverlay.Render");
            render = AccessTools.MethodDelegate<Action<CombatOverlay>>(method);
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(LiveFeature, "SandboxCultivation.Ui.Overlays.CombatOverlay", e);
            // Without seeing the battle screen, a fight on it could be taken for an unseen one.
            Hooks.MarkUnavailable(UnseenFeature, "SandboxCultivation.Ui.Overlays.CombatOverlay", e);
        }

        // Every round of every fight passes through PlayRound (AutoResolve is only a loop over it).
        Hooks.Patch(h, UnseenFeature, $"{Session}:PlayRound", me, prefix: nameof(UnseenPrefix));
    }

    private static void PatchExact(HarmonyLib.Harmony h, string feature, MethodInfo? target, string name, Type patches,
        string? prefix = null, string? postfix = null)
    {
        if (Hooks.Why(feature) != null)
            return;
        try
        {
            h.Patch(target ?? throw new MissingMethodException(name),
                prefix: prefix == null ? null : new HarmonyMethod(patches, prefix),
                postfix: postfix == null ? null : new HarmonyMethod(patches, postfix),
                transpiler: Meridian.MonoHooks.Transpiler);
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(feature, name, e);
        }
    }

    private static bool IsPlayer(Combatant? f) => f != null && HeavenDefierMod.IsPlayer(f.C);

    /// <summary>The player's own fighter in this fight, or null when the player is not in it.</summary>
    internal static Combatant? PlayerIn(CombatSession s)
    {
        foreach (Combatant f in s.Fighters)
            if (IsPlayer(f))
                return f;
        return null;
    }

    // --- Damage ----------------------------------------------------------------------------------

    /// <summary>The game holds every blow CombatSystem.Damage measures to this much.</summary>
    private const double DamageCap = 400;

    /// <summary>
    /// A blow already past the game's cap was set by another mod that changes the same measure
    /// (Ascension Menu's One Hit Kill makes it 100,000,000): it is left as that mod set it.
    /// </summary>
    private static void DealtPostfix(Combatant att, Combatant def, ref double __result)
    {
        if (S.CombatDamageDealt != 1 && __result <= DamageCap && IsPlayer(att) && att.Side != def.Side)
            __result *= S.CombatDamageDealt;
    }

    private static void TakenPostfix(Combatant att, Combatant def, ref double __result)
    {
        if (S.CombatDamageTaken != 1 && IsPlayer(def) && att.Side != def.Side)
            __result *= S.CombatDamageTaken;
    }

    // --- Speed -----------------------------------------------------------------------------------

    private static void SpeedPostfix(Combatant c, ref double __result)
    {
        if (S.CombatSpeed != 1 && IsPlayer(c))
            __result *= S.CombatSpeed;
    }

    // --- Endless qi ------------------------------------------------------------------------------

    private static void Refill(Combatant f)
    {
        f.Qi = Math.Max(f.Qi, f.MaxQi);
        f.Sense = Math.Max(f.Sense, f.MaxSense);
    }

    private static void RoundQi(CombatSession __instance)
    {
        if (S.CombatEndlessQi && PlayerIn(__instance) is { } me)
            Refill(me);
    }

    private static void ActQi(Combatant actor)
    {
        if (S.CombatEndlessQi && IsPlayer(actor))
            Refill(actor);
    }

    private static void QuickQi(Combatant who) => ActQi(who);
    private static void QuickQiAfter(Combatant who) => ActQi(who);
    private static void DomainQi(Combatant who) => ActQi(who);

    // --- No cooldowns ----------------------------------------------------------------------------

    private static void Ready(Combatant f)
    {
        f.SoulCooldown = 0;
        f.NatalCooldown = 0;
        f.QuickUsed = false;
        f.PerfectionUsed = false;
        if (f.DomainRounds == 0)
            f.DomainUsed = false;
        if (f.ImageRounds == 0) // the Dharma Image, once a fight (0.13.91)
            f.ImageUsed = false;
    }

    private static void RoundReady(CombatSession __instance)
    {
        if (S.CombatNoCooldowns && PlayerIn(__instance) is { } me)
            Ready(me);
    }

    private static void ActReady(Combatant actor)
    {
        if (S.CombatNoCooldowns && IsPlayer(actor))
            Ready(actor);
    }

    private static void QuickReady(Combatant who) => ActReady(who);
    private static void QuickReadyAfter(Combatant who) => ActReady(who);

    // --- Never miss ------------------------------------------------------------------------------

    /// <summary>
    /// A strike lands when a roll from 0 to 1 falls under its chance, after the field, domains,
    /// mastery and the move adjust it: the player's chance against a foe is raised far past any of
    /// those. The battle screen shows it as 100%.
    /// </summary>
    private static void HitChancePostfix(Combatant att, Combatant def, ref double __result)
    {
        if (S.CombatNeverMiss && IsPlayer(att) && att.Side != def.Side)
            __result = 10;
    }

    // --- Sure escape -----------------------------------------------------------------------------

    /// <summary>The player's flight always succeeds, exactly as a lucky roll would end it.</summary>
    private static bool FleePrefix(CombatSession __instance, Combatant actor, CombatAction action)
    {
        if (!S.CombatSureEscape || action.Type != CombatActionType.Flee || !IsPlayer(actor) || actor.Resonating || __instance.Over)
            return true;
        actor.Fled = true;
        // The battle screen's arena plays it (0.14); with "one blow at a time" it also shows how the field stood before it (0.14.11).
        __instance.Acts.Add(new ActMark(__instance.Lines.Count, actor.C.Id, action)
        {
            Before = __instance.KeepStands ? ActByAct.StandNow(__instance) : null,
        });
        __instance.Lines.Add(new CombatLine(actor.C.FullName + " flees the battle!", CombatLineKind.Info));
        return false;
    }

    // --- Foes cannot flee ------------------------------------------------------------------------

    /// <summary>
    /// Before the game checks who has left the field, foes of the player who fled are pulled back.
    /// A spirit carried off in its broken vessel, and anyone already down, stay gone.
    /// </summary>
    private static void NoFlightPrefix(CombatSession __instance)
    {
        if (!S.CombatFoesCannotFlee || __instance.Over || PlayerIn(__instance) is not { } me)
            return;
        foreach (Combatant f in __instance.Fighters)
        {
            if (f.Side == me.Side || !f.Fled || f.Down || f.FromVessel || f.Summoned.HasValue) // a summon fading is no flight (0.13.91)
                continue;
            f.Fled = false;
            __instance.Lines.Add(new CombatLine(f.C.FullName + " tries to break away, but there is no way out.", CombatLineKind.Miss));
        }
    }

    // --- Battle epiphany -------------------------------------------------------------------------

    /// <summary>
    /// The game's own epiphany (BattleEpiphany.RoundEnd) without its roll, its round-two wait or its
    /// need to be near death or outmatched: once a fight, at the end of the first round the player
    /// stands in. Never in a spar, as the game rules.
    /// </summary>
    private static bool EpiphanyPrefix(World world, CombatSession s, Combatant c)
    {
        if (!S.CombatEpiphany || !IsPlayer(c) || s.Spar || c.EpiphanyDone || c.Out || c.C.SummonedBy.HasValue)
            return true;
        c.EpiphanyDone = true;
        c.EpiphanyRounds = BattleEpiphany.Rounds;
        Technique? art = c.LastArt;
        DaoPath? dao = art != null ? TechniqueForge.DaoFor(art.Form, art.Element) : BreakthroughQuality.MainDao(world, c.C);
        if (dao is { } d)
            c.C.GainDao(d, BattleEpiphany.Insight);
        if (art != null && WeaponIntent.Kinds.Contains(WeaponIntent.KindOf(art.Form)))
            WeaponIntent.Gain(c.C, WeaponIntent.KindOf(art.Form), BattleEpiphany.IntentBlows);
        string seen = dao is { } shown ? $", the Dao of {shown}" : "";
        s.Lines.Add(new CombatLine($"In the press of battle, something in {c.C.FullName} breaks open: for a breath they see the whole of it{seen}. Their blows strike half again as hard.", CombatLineKind.Heavy));
        // Since 0.14.11 the epiphany may first break the player through in the fight (Flashes.BreakInFight,
        // once a year): a bottleneck's door left ajar, or a stage pushed on. Since 0.14, when it does not,
        // it pushes a minor bottleneck on.
        if (Flashes.BreakInFight(world, c.C, c) is { } broke)
            s.Lines.Add(new CombatLine(broke, CombatLineKind.Heavy));
        else
            StageNecks.Push(world, c.C, "a battle epiphany");
        return false;
    }

    // --- Spoils ----------------------------------------------------------------------------------

    /// <summary>Robbing a beaten foe takes everything they carry, as killing them would.</summary>
    private static void PlunderPrefix(Character winner, ref bool everything)
    {
        if (S.CombatFullPlunder && HeavenDefierMod.IsPlayer(winner))
            everything = true;
    }

    private static void StonesPrefix(Character loser, out long __state) => __state = loser.SpiritStones;

    private static void StonesPostfix(Character winner, Character loser, long __state)
    {
        if (S.CombatStones <= 1 || !HeavenDefierMod.IsPlayer(winner))
            return;
        long taken = __state - loser.SpiritStones;
        if (taken > 0)
            winner.SpiritStones += (long)(taken * (S.CombatStones - 1));
    }

    private static void SealedStonesPrefix(Character owner, out long __state) => __state = owner.SpiritStones;

    private static void SealedStonesPostfix(Character p, Character owner, long __state) => StonesPostfix(p, owner, __state);

    /// <summary>The stones the player picks from a searched ring.</summary>
    private static void SearchStonesPrefix(World world, Cultivation.Sim.Systems.StorageRings.Search s, out long __state) =>
        __state = world.Characters.TryGetValue(s.OwnerId, out Character? owner) ? owner.SpiritStones : 0;

    private static void SearchStonesPostfix(World world, Character p, Cultivation.Sim.Systems.StorageRings.Search s, long __state)
    {
        if (world.Characters.TryGetValue(s.OwnerId, out Character? owner))
            StonesPostfix(p, owner, __state);
    }

    // --- Fights settled unseen -------------------------------------------------------------------

    /// <summary>
    /// The game settles some of the player's fights without the battle screen (AutoResolve: a formal
    /// duel that comes due, a foe who finds the player while time passes). Before such a fight's
    /// first round, the player's foes are beaten. A fight on the battle screen is never touched.
    /// </summary>
    private static void UnseenPrefix(CombatSession __instance)
    {
        if (!S.CombatWinUnseen || __instance.Over || __instance.Round != 0 || PlayerIn(__instance) is not { Out: false } me)
            return;
        if (OnScreen(__instance))
            return;
        DefeatFoes(__instance, $"Before a blow can land, {me.C.FullName}'s foes are beaten down.");
    }

    // --- The fight on screen ---------------------------------------------------------------------

    private static CombatOverlay? ScreenOverlay()
    {
        if (currentScreen == null || screenOverlay == null || Game.Root is not SandboxCultivation.Main main)
            return null;
        if (currentScreen(main) is not GameScreen screen || !GodotObject.IsInstanceValid(screen))
            return null;
        return screenOverlay(screen) is CombatOverlay o && GodotObject.IsInstanceValid(o) ? o : null;
    }

    /// <summary>True when this fight is the one on the battle screen. When unsure, says it is.</summary>
    private static bool OnScreen(CombatSession s)
    {
        try
        {
            return overlaySession == null || (ScreenOverlay() is { } o && ReferenceEquals(overlaySession(o), s));
        }
        catch (Exception)
        {
            return true;
        }
    }

    /// <summary>The fight on the battle screen, while it is still going and the player is in it.</summary>
    public static CombatSession? LiveFight()
    {
        if (Hooks.Why(LiveFeature) != null || Game.Player == null)
            return null;
        try
        {
            return ScreenOverlay() is { } o && overlaySession!(o) is { Over: false } s && PlayerIn(s) != null ? s : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Redraws the battle screen after a change made from outside it.</summary>
    public static void RedrawFight()
    {
        if (ScreenOverlay() is { } o)
            render?.Invoke(o);
    }

    /// <summary>
    /// Beats every foe still standing: knocked senseless (or, in a spar, made to concede), then the
    /// game's own CheckEnd ends the fight as a victory. Returns how many were beaten.
    /// </summary>
    public static int DefeatFoes(CombatSession s, string line)
    {
        if (checkEnd == null || s.Over || PlayerIn(s) is not { } me)
            return 0;
        List<Combatant> foes = s.Fighters.Where(f => f.Side != me.Side && !f.Out).ToList();
        foreach (Combatant f in foes)
        {
            if (s.Spar)
                f.Surrendered = true;
            else if (f.Host is { } host) // since 0.14 a host (an army fighting as one) is down when its heads are
            {
                host.Killed += host.Heads;
                host.Heads = 0;
            }
            else
            {
                f.C.Body.Blood = Math.Min(f.C.Body.Blood, 25);
                f.C.Body.Bleeding = 0;
            }
        }
        if (foes.Count > 0)
            s.Lines.Add(new CombatLine(line, CombatLineKind.Heavy));
        checkEnd(s);
        return foes.Count;
    }

    /// <summary>Mends the player's body and fills their combat qi and divine sense; shakes off stuns, seals and bindings.</summary>
    public static void Restore(Combatant me)
    {
        SurvivalFeature.HealFully(me.C);
        Refill(me);
        me.BoundRounds = 0;
        me.CowedRounds = 0; // since 0.13.71: a cowed blade strikes softer, as a withered one does
        // Since 0.13.90 timed states are layers, one list per kind: clear the harmful kinds, keep the boons.
        foreach (StateKind k in Harmful)
            me.Clear(k);
    }

    private static readonly StateKind[] Harmful =
    {
        StateKind.Stun, StateKind.Sealed, StateKind.Root, StateKind.Slow, StateKind.Dread, StateKind.OffBalance,
        StateKind.Wither, StateKind.Burn, StateKind.Venom, StateKind.Hunted, StateKind.Exposed, StateKind.Sunder,
    };

    public static void RefillQi(Combatant me) => Refill(me);
}
