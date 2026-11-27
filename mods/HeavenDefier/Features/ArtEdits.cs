using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Items;
using Cultivation.Sim.Worlds;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// One-shot edits to the arts a character knows, each through the game's own steps.
///
/// Learning follows ItemUse.ReadManual: FactionSystem.Learn with setMethodIfNone (a method becomes
/// the one cultivated only if that path has none), no volumes cut off, and the chronicle line.
/// Mastery is KnownTechnique.Mastery (0-100); perfecting adds the art's grade to fame, as practice
/// does. Raising the grade and full quality follow ArtRefinement.Refine: an art of the character's
/// own making changes in place; anyone else's becomes their own version first
/// (ArtRefinement.Variant, which keeps their mastery and swaps it in for the original), then
/// ArtRefinement.Rebuild, MethodTraits.Fill (a method gains its new trait slot) and
/// Tempering.Extend. Forgetting is ArtCreation.Forget.
/// </summary>
[Feature]
internal static class ArtEdits
{
    public const string RefineFeature = "arts.refine";
    public const double Perfect = 100;

    private static Func<World, Character, Technique, string, Technique>? variant;

    public static void Install(Harmony harmony)
    {
        const string target = "Cultivation.Sim.Arts.ArtRefinement:Variant";
        try
        {
            var method = AccessTools.Method(typeof(ArtRefinement), "Variant") ?? throw new MissingMethodException(target);
            variant = AccessTools.MethodDelegate<Func<World, Character, Technique, string, Technique>>(method);
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(RefineFeature, target, e);
        }
    }

    /// <summary>Lone moves are pieces to bind into arts: the game never practises, masters or refines them on their own.</summary>
    public static bool IsArt(Technique t) => !t.IsLoneMove;

    // --- Learning -----------------------------------------------------------------------------------

    /// <summary>Why <paramref name="c"/> cannot take up <paramref name="t"/>, or null.</summary>
    public static string? CannotLearn(Character c, Technique t)
    {
        if (c.Knows(t.Id) != null)
            return "Already known.";
        if (TechniqueForge.NotPassed(t) is { } notPassed)
            return notPassed;
        if (TechniqueForge.NotForBody(c, t) is { } notForBody)
            return Capital(notForBody) + ".";
        return null;
    }

    public static string Learn(World world, Character c, Technique t)
    {
        if (CannotLearn(c, t) is { } why)
            return why;
        if (!FactionSystem.Learn(c, t, setMethodIfNone: true))
            return $"The {t.Name} will not settle in {c.FullName}.";
        if (t.Kind == TechniqueKind.Method)
            MethodTraits.Refresh(world, c);
        world.Note(c, c.FullName + " comprehends the " + t.Name + ".", LogCategory.Cultivation);
        string method = t.Kind == TechniqueKind.Method && c.Practises(t.Id) ? " It is now the method they cultivate." : "";
        return $"{c.FullName} comprehends the {t.Name}.{method}";
    }

    // --- Mastery ------------------------------------------------------------------------------------

    /// <summary>Perfects one art. False if it is not known, is a lone move, or is perfected already.</summary>
    public static bool Master(World world, Character c, int techniqueId)
    {
        if (c.Knows(techniqueId) is not { } known || !world.Techniques.TryGetValue(techniqueId, out Technique? t) || !IsArt(t))
            return false;
        if (known.Mastery >= Perfect)
            return false;
        known.Mastery = Perfect;
        c.Fame += t.Grade;
        return true;
    }

    /// <summary>Perfects every art <paramref name="c"/> knows; returns how many.</summary>
    public static int MasterAll(World world, Character c)
        => c.Techniques.Select(k => k.TechniqueId).ToList().Count(id => Master(world, c, id));

    // --- Refinement ---------------------------------------------------------------------------------

    public static string? CannotRefine(World world, Character c, int techniqueId, out Technique? t)
    {
        t = null;
        if (variant == null)
            return Hooks.Why(RefineFeature) ?? "Unavailable in this game version.";
        if (c.Knows(techniqueId) == null || !world.Techniques.TryGetValue(techniqueId, out t))
            return "Not an art they know.";
        if (!IsArt(t))
            return "A lone move is a piece to build with: bind it into an art first.";
        if (t.Form == TechniqueForm.UnitedScripture)
            return "A scripture fused from three methods is already all they were.";
        return null;
    }

    /// <summary>The art itself if <paramref name="c"/> made it, else their own version of it.</summary>
    private static Technique OwnVersion(World world, Character c, Technique t)
        => t.CreatorId == c.Id ? t : variant!(world, c, t, t.Name.EndsWith("(Refined)") ? t.Name : t.Name + " (Refined)");

    private static string Became(Character c, Technique before, Technique after)
        => ReferenceEquals(before, after) ? "" : $" It is now {(ReferenceEquals(c, Meridian.Game.Player) ? "your" : "their")} own version, the {after.Name}.";

    public static (bool Done, string Message) RaiseGrade(World world, Character c, int techniqueId)
    {
        if (CannotRefine(world, c, techniqueId, out Technique? t) is { } why)
            return (false, why);
        if (t!.Grade >= ArtsFeature.TopGrade)
            return (false, $"The {t.Name} is already of {Item.GradeName(t.Grade)} grade, the highest.");

        Technique own = OwnVersion(world, c, t);
        ArtRefinement.Rebuild(own, own.Grade + 1, ArtRefinement.RaisedQuality(own.Grade, own.Quality));
        MethodTraits.Fill(world.Rng, own);
        if (own.TemperOrder != null)
            global::Cultivation.Sim.Cultivation.Tempering.Extend(own);
        MethodTraits.Refresh(world, c);
        string traits = own.Kind == TechniqueKind.Method ? " It gains a trait." : "";
        return (true, $"The {own.Name} rises to {Item.GradeName(own.Grade)} grade.{traits}{Became(c, t, own)}");
    }

    public static (bool Done, string Message) FullQuality(World world, Character c, int techniqueId)
    {
        if (CannotRefine(world, c, techniqueId, out Technique? t) is { } why)
            return (false, why);
        if (t!.Quality >= 0.995)
            return (false, $"The {t.Name} is as refined as its grade allows.");

        Technique own = OwnVersion(world, c, t);
        ArtRefinement.Rebuild(own, own.Grade, 1.0);
        MethodTraits.Refresh(world, c);
        return (true, $"The {own.Name} is refined to full quality: {own.Summary}.{Became(c, t, own)}");
    }

    // --- Forgetting ---------------------------------------------------------------------------------

    /// <summary>
    /// The player forgets through ArtCreation.Forget itself. Its chronicle line speaks to "you", so
    /// for anyone else the same steps are taken without it.
    /// </summary>
    public static string Forget(World world, Character c, int techniqueId)
    {
        if (ReferenceEquals(c, Meridian.Game.Player))
            return ArtCreation.Forget(world, c, techniqueId);

        if (c.Knows(techniqueId) is not { } known || !world.Techniques.TryGetValue(techniqueId, out Technique? t))
            return "Not an art they know.";
        if (c.IsUnited && c.MethodId == techniqueId)
            return "The scripture their three treasures were fused into cannot be let go.";
        bool last = ArtCreation.IsLastKeeper(world, c, techniqueId);
        c.Techniques.Remove(known);
        c.ReplaceMethod(techniqueId, null);
        return $"{c.FullName} lets the {t.Name} fade from their mind." + (last ? " No one else carries it; it is lost to the world." : "");
    }

    internal static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
