using Cultivation.Sim.Characters;
using Meridian;
using Meridian.UI;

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

    /// <summary>
    /// Goes back to the player if the chosen NPC has died or left the world. Returns the gone NPC
    /// (so the caller can say so), or null if nothing changed.
    /// </summary>
    internal static Character? DropIfGone()
    {
        if (npcId is not int id || Game.World == null)
            return null;
        Character? npc = Game.World.Find(id);
        if (npc is { Alive: true })
            return null;
        npcId = null;
        Changed?.Invoke();
        return npc;
    }

    /// <summary>Runs a one-shot edit on <see cref="Current"/>, then redraws the game so it shows at once.</summary>
    internal static void WithTarget(Action<Character> action)
    {
        if (Current is { } c)
        {
            action(c);
            Game.RefreshScreen();
        }
        else
            Ui.Toast("Load a journey first.", ToastKind.Warning);
    }

    /// <summary>"you" for the player, else the NPC's name: for headings and toasts.</summary>
    internal static string Who => IsPlayer || Current == null ? "you" : Current.FullName;

    /// <summary>"you" or "they".</summary>
    internal static string They => IsPlayer ? "you" : "they";

    /// <summary>"Your" or "Li Wei's".</summary>
    internal static string Whose => IsPlayer || Current == null ? "Your" : Current.FullName + "'s";

    /// <summary>"Yang Dao (you)" or "Li Wei".</summary>
    public static string Describe(Character c) => ReferenceEquals(c, Game.Player) ? $"{c.FullName} (you)" : c.FullName;
}
