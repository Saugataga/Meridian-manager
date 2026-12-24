using System.Reflection;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Worlds;

namespace Meridian.ExampleField;

/// <summary>
/// Shows the two pieces a mod needs when it adds state to game objects:
///   - an install-time patcher (Patcher/AddField.cs) adds the field Character.MeridianExampleMark
///     to the game's files when Meridian Manager installs or repairs;
///   - ModData keeps the field's value in the save's mod data file, so it survives save and load
///     without the game's save format changing.
/// The mod is compiled against the unpatched game, so it reaches the new field by reflection.
/// (A mod can also compile against a patched copy of Cultivation.Sim.dll; see docs/patchers.md.)
/// </summary>
public sealed class ExampleFieldMod : Mod
{
    private static FieldInfo? mark;

    public override void OnGameReady()
    {
        mark = typeof(Character).GetField("MeridianExampleMark");
        if (mark == null)
            Log.Warn("Character.MeridianExampleMark is not in the game: its patch is not applied.");
        else
            Log.Info($"Character.MeridianExampleMark is in the game ({mark.FieldType.Name}), added by this mod's patcher.");
    }

    /// <summary>Loaded, new or back from a slot: the field gets its value from the save's mod data.</summary>
    public override void OnLoaded(World world)
    {
        int visits = Data.Of(world).Get("visits", 0) + 1;
        Data.Of(world).Set("visits", visits);
        Log.Info($"Journey {world.Name}: opened {visits} time(s) with this mod.");

        Character? player = world.Player;
        if (player == null || mark == null)
            return;
        int saved = Data.Of(player, world).Get("mark", 0);
        mark.SetValue(player, saved);
        Log.Info($"{player.FullName}: MeridianExampleMark = {saved} (from mod data).");
    }

    /// <summary>Before each save: the field's value goes into the mod data, one step higher each time.</summary>
    public override void OnSaving(World world)
    {
        Character? player = world.Player;
        if (player == null || mark == null)
            return;
        int value = (int)mark.GetValue(player)! + 1;
        mark.SetValue(player, value);
        Data.Of(player, world).Set("mark", value);
        Log.Info($"{player.FullName}: MeridianExampleMark = {value}, kept in the save's mod data.");
    }
}
