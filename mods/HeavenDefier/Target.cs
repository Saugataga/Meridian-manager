using Cultivation.Sim.Characters;
using Meridian;

namespace HeavenDefier;

/// <summary>
/// Whose character Heaven Defier's pages edit: the player by default, or an NPC chosen in the
/// picker. One-shot edits (set spirit stones, master a Dao, make Saint, heal...) act on
/// <see cref="Current"/>. Ongoing cheats (insight speed, perfect tempering, masterpieces, god
/// mode...) stay on the player only, through <see cref="HeavenDefierMod.IsPlayer"/>.
/// </summary>
public static class Target
{
    private static int? npcId;

    /// <summary>Raised when the target changes (chosen, reset, or the journey changed).</summary>
    public static event Action? Changed;

    /// <summary>The character the pages edit: the chosen NPC if still alive, else the player. Null on the menus.</summary>
    public static Character? Current
    {
        get
        {
            if (npcId is int id && Game.World?.Find(id) is { Alive: true } npc)
                return npc;
            return Game.Player;
        }
    }

    /// <summary>True when the pages are editing the player (no NPC chosen, or the NPC is gone).</summary>
    public static bool IsPlayer => ReferenceEquals(Current, Game.Player);

    /// <summary>Edit this NPC from now on; null goes back to the player.</summary>
    public static void Choose(Character? c)
    {
        int? id = c == null || ReferenceEquals(c, Game.Player) ? null : c.Id;
        if (id == npcId)
            return;
        npcId = id;
        Changed?.Invoke();
    }

    internal static void Install()
    {
        // A new journey (or a rebirth) always starts back on the player.
        Events.JourneyChanged += () =>
        {
            if (npcId == null)
                return;
            npcId = null;
            Changed?.Invoke();
        };
    }

    /// <summary>"Yang Dao (you)" or "Li Wei".</summary>
    public static string Describe(Character c) => ReferenceEquals(c, Game.Player) ? $"{c.FullName} (you)" : c.FullName;
}
