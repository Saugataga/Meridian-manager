using Cultivation.Sim.Bodies;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Combat;
using Cultivation.Sim.Worlds;
using HarmonyLib;
using Meridian;

namespace HeavenDefier.Features;

/// <summary>
/// Undying, Unharmed and Ageless, for the player only.
///
/// Death: every death in the simulation (combat, executions, tribulations, curses, calamities,
/// old age...) goes through LifeSystem.Kill, which already returns early when an avatar, a
/// protector, an effigy or an anchor saves the victim, so its callers expect a victim who may
/// live on. We save the player the same way, and mend them as the Substitute Effigy does. A few
/// places are caught earlier so the story stays consistent: a winner choosing to kill or destroy
/// the soul of a defeated player spares them instead, a failed tribulation scorches but never
/// kills, a soul invading the player's body is always thrown out, and in a fight the player's
/// body is held together before the fight checks who has fallen.
///
/// Damage: all wounds go through Body (Damage, DamageSpiritual, Sever, Strain, Bleed, Crush); a Body
/// does not know its owner, so we compare it with the player's. Afflictions all go through
/// Afflictions.Inflict. Some combat effects set blood directly; it is topped up as each round ends.
///
/// Old age: LifeSystem.CheckLifespan is the only place that ends a life for its years.
/// </summary>
[Feature]
internal static class SurvivalFeature
{
    public const string UndyingFeature = "body.undying";
    public const string UnharmedFeature = "body.unharmed";
    public const string AgelessFeature = "body.ageless";
    private const string UnharmedGuFeature = "body.unharmed-gu";

    private static Settings S => HeavenDefierMod.Settings;

    public static void Install(Harmony h)
    {
        const string life = "Cultivation.Sim.Systems.LifeSystem";
        const string body = "Cultivation.Sim.Bodies.Body";
        const string session = "Cultivation.Sim.Combat.CombatSession";
        Type me = typeof(SurvivalFeature);

        Hooks.Patch(h, UndyingFeature, $"{life}:Kill", me, prefix: nameof(KillPrefix));
        Hooks.Patch(h, UndyingFeature, "Cultivation.Sim.Combat.CombatSystem:ApplyMercy", me, prefix: nameof(ApplyMercyPrefix));
        Hooks.Patch(h, UndyingFeature, "Cultivation.Sim.Systems.CultivationSystem:CompleteTribulation", me, prefix: nameof(CompleteTribulationPrefix));
        Hooks.Patch(h, UndyingFeature, "Cultivation.Sim.Systems.Possession:Defended", me, prefix: nameof(DefendedPrefix));
        Hooks.Patch(h, UndyingFeature, $"{session}:CheckEnd", me, prefix: nameof(CheckEndPrefix));
        Hooks.Patch(h, UndyingFeature, $"{session}:QuickResolve", me, postfix: nameof(QuickResolvePostfix));

        Hooks.Patch(h, UnharmedFeature, $"{body}:Damage", me, prefix: nameof(DamagePrefix));
        Hooks.Patch(h, UnharmedFeature, $"{body}:DamageSpiritual", me, prefix: nameof(DamageSpiritualPrefix));
        Hooks.Patch(h, UnharmedFeature, $"{body}:Sever", me, prefix: nameof(SeverPrefix));
        Hooks.Patch(h, UnharmedFeature, $"{body}:Strain", me, prefix: nameof(StrainPrefix));
        Hooks.Patch(h, UnharmedFeature, $"{body}:Bleed", me, prefix: nameof(BleedPrefix));
        // Since 0.14: a realm's weight driving a blow home, a fight opened by a crushing realm and a
        // self-detonation's blast wear the whole body down at once.
        Hooks.Patch(h, UnharmedFeature, $"{body}:Crush", me, prefix: nameof(CrushPrefix));
        Hooks.Patch(h, UnharmedFeature, "Cultivation.Sim.Bodies.Afflictions:Inflict", me, prefix: nameof(InflictPrefix));
        Hooks.Patch(h, UnharmedFeature, $"{session}:CheckEnd", me, prefix: nameof(RoundEndPrefix));
        Hooks.Patch(h, UnharmedFeature, $"{session}:QuickResolve", me, postfix: nameof(QuickResolveUnharmedPostfix));
        // Since 0.14.8 a gu lodged in the body feeds on the heart's blood each month, and one biting
        // the sea of consciousness wears that part down directly, not through Body.
        Hooks.Patch(h, UnharmedGuFeature, "Cultivation.Sim.Professions.GuPlaces:Monthly", me, prefix: nameof(GuMonthPrefix), postfix: nameof(GuMonthPostfix));

        Hooks.Patch(h, AgelessFeature, $"{life}:CheckLifespan", me, prefix: nameof(CheckLifespanPrefix));
    }

    private static bool Undying(Character? c) => S.Undying && HeavenDefierMod.IsPlayer(c);
    private static bool Unharmed(Character? c) => S.Unharmed && HeavenDefierMod.IsPlayer(c);
    private static bool IsPlayerBody(Body body) => S.Unharmed && Game.Player is { } p && ReferenceEquals(p.Body, body);

    // --- Undying ---------------------------------------------------------------------------------

    private static bool KillPrefix(World world, Character c)
    {
        if (!c.Alive || !Undying(c))
            return true;
        Survive(c.Body);
        world.AddLog($"Death reaches for {c.FullName} and closes on nothing. The heavens cannot take you.", LogCategory.Danger, c.Id);
        return false;
    }

    /// <summary>
    /// A winner who would kill the player, or destroy their soul, spares them instead. Since 0.13.71
    /// the fight's end may first let a bystander step in (Defeats.Rescue) or, for a player beast, a
    /// victor throw a cord over them (Defeats.Tamed): both happen before ApplyMercy and are left alone.
    /// </summary>
    private static void ApplyMercyPrefix(Character loser, ref MercyChoice choice)
    {
        if ((choice == MercyChoice.Kill || choice == MercyChoice.DestroySoul) && Undying(loser))
            choice = MercyChoice.Spare;
    }

    /// <summary>A failed tribulation still scorches and fails the breakthrough, but never kills.</summary>
    private static void CompleteTribulationPrefix(Character c, ref double deathChance)
    {
        if (Undying(c))
            deathChance = 0;
    }

    /// <summary>A soul trying to seize the player's body is always destroyed.</summary>
    private static void DefendedPrefix(Character p, ref bool won)
    {
        if (Undying(p))
            won = true;
    }

    /// <summary>In a fight, the player's body is held together before the fight checks who has fallen.</summary>
    private static void CheckEndPrefix(CombatSession __instance)
    {
        if (!S.Undying)
            return;
        foreach (Combatant f in __instance.Fighters)
        {
            if (Undying(f.C) && f.C.Body.IsDead)
            {
                Survive(f.C.Body);
                __instance.Lines.Add(new CombatLine($"{f.C.FullName} should be dead, and will not die.", CombatLineKind.Heavy));
            }
        }
    }

    private static void QuickResolvePostfix(CombatSession __instance)
    {
        if (!S.Undying)
            return;
        foreach (Combatant f in __instance.Fighters)
            if (Undying(f.C) && f.C.Body.IsDead)
                Survive(f.C.Body);
    }

    /// <summary>
    /// Mends a body just enough to live, as the game's Substitute Effigy does (Causality.CheatDeath):
    /// vital parts back to at least 30, bleeding stopped, blood to at least 50. Vital parts that were
    /// lost (with the parts they hang from) are restored too, or the body would still count as dead.
    /// </summary>
    internal static void Survive(Body body)
    {
        foreach (BodyPart part in body.Parts.Where(p => p.Def.Vital).ToList())
        {
            for (BodyPart? p = part; p != null; p = p.Def.ParentId is { } parent ? body.Find(parent) : null)
            {
                if (p != part && !p.Lost)
                    break;
                p.Lost = false;
                p.Integrity = Math.Max(p.Integrity, 30);
            }
        }
        body.Bleeding = 0;
        body.Blood = Math.Max(body.Blood, 50);
    }

    // --- Unharmed --------------------------------------------------------------------------------

    private static bool DamagePrefix(Body __instance, string partId, ref Body.Wound __result)
    {
        if (!IsPlayerBody(__instance))
            return true;
        BodyPart part = __instance.Find(partId) ?? __instance.Find("brain") ?? __instance.Parts[0];
        __result = new Body.Wound(part, 0, Destroyed: false, Severed: false);
        return false;
    }

    private static bool DamageSpiritualPrefix(Body __instance, ref List<string> __result)
    {
        if (!IsPlayerBody(__instance))
            return true;
        __result = new List<string>();
        return false;
    }

    private static bool SeverPrefix(Body __instance) => !IsPlayerBody(__instance);

    private static bool CrushPrefix(Body __instance) => !IsPlayerBody(__instance);

    private static bool StrainPrefix(Body __instance, ref BodyPart? __result)
    {
        if (!IsPlayerBody(__instance))
            return true;
        __result = null;
        return false;
    }

    private static bool BleedPrefix(Body __instance)
    {
        if (!IsPlayerBody(__instance))
            return true;
        __instance.Bleeding = 0;
        return false;
    }

    private static bool InflictPrefix(Character c) => !Unharmed(c);

    /// <summary>Some blows and costs take blood directly: the player's is topped up as each round ends.</summary>
    private static void RoundEndPrefix(CombatSession __instance)
    {
        if (!S.Unharmed)
            return;
        foreach (Combatant f in __instance.Fighters)
            if (Unharmed(f.C))
                Staunch(f.C.Body);
    }

    private static void QuickResolveUnharmedPostfix(CombatSession __instance) => RoundEndPrefix(__instance);

    private static void GuMonthPrefix(out (Body? Body, double Blood, double Sea) __state)
    {
        Body? body = S.Unharmed && Game.Player is { } p ? p.Body : null;
        __state = (body, body?.Blood ?? 0, body?.Find("sea_of_consciousness")?.Integrity ?? 0);
    }

    /// <summary>What the player's lodged gu fed on or bit this month is given back.</summary>
    private static void GuMonthPostfix((Body? Body, double Blood, double Sea) __state)
    {
        if (__state.Body is not { } body || !IsPlayerBody(body))
            return;
        body.Blood = Math.Max(body.Blood, __state.Blood);
        if (body.Find("sea_of_consciousness") is { Lost: false } sea)
            sea.Integrity = Math.Max(sea.Integrity, __state.Sea);
    }

    private static void Staunch(Body body)
    {
        body.Bleeding = 0;
        body.Blood = Math.Max(body.Blood, 100);
    }

    // --- Ageless ---------------------------------------------------------------------------------

    private static bool CheckLifespanPrefix(Character c) => !(S.Ageless && HeavenDefierMod.IsPlayer(c));

    // --- One-shot actions ------------------------------------------------------------------------

    /// <summary>
    /// Heals body and soul completely: lost parts regrow through the game's own Body.Regrow (born
    /// without a part stays without it; regrown flesh is raw, as the game rules), then every part to
    /// 100, bleeding stopped, blood full.
    /// </summary>
    public static void HealFully(Character c)
    {
        Body body = c.Body;
        body.Regrow(1000);
        foreach (BodyPart part in body.Parts)
            if (!part.Lost)
                part.Integrity = 100;
        body.Bleeding = 0;
        body.Blood = 100;
    }

    /// <summary>Removes every affliction, heart demons included. Returns how many there were.</summary>
    public static int ClearAfflictions(Character c)
    {
        int n = c.Afflictions.Count;
        c.Afflictions.Clear();
        return n;
    }
}
