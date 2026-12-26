using System.Reflection;
using Cultivation.Sim.Persistence;
using Cultivation.Sim.Worlds;
using HarmonyLib;
using SandboxCultivation;

namespace Meridian.Loader;

/// <summary>
/// Keeps mod data files in step with the game's saves (0.14.11). Every write of a world goes
/// through SaveSystem.Ready (journey saves, timed autosaves written in the background, slot saves
/// and world records), every read through SaveSystem.Load (journeys, slots, the save read ahead at
/// the main menu, mirrors of other worlds), and copies of a written save through
/// SaveSystem.CopyDurably (slots, a journey into its world's living record). GameSession.DeleteSave
/// and DeleteWorld remove the game's files; the sidecars go with them. The current journey changes
/// through the GameSession.World setter.
/// </summary>
internal static class SaveHooks
{
    private static World? current;
    private static Func<string>? savesDir;
    private static Func<string>? worldsDir;

    public static void Install(Harmony harmony)
    {
        Hook(harmony, AccessTools.Method(typeof(SaveSystem), "Ready"), nameof(ReadyPostfix), "SaveSystem.Ready");
        Hook(harmony, AccessTools.Method(typeof(SaveSystem), nameof(SaveSystem.Load), [typeof(string)]), nameof(LoadPostfix), "SaveSystem.Load");
        Hook(harmony, AccessTools.Method(typeof(SaveSystem), nameof(SaveSystem.CopyDurably)), nameof(CopyPostfix), "SaveSystem.CopyDurably");
        Hook(harmony, AccessTools.Method(typeof(GameSession), nameof(GameSession.DeleteSave)), nameof(DeleteSavePostfix), "GameSession.DeleteSave");
        Hook(harmony, AccessTools.Method(typeof(GameSession), nameof(GameSession.DeleteWorld)), nameof(DeleteWorldPostfix), "GameSession.DeleteWorld");
        Hook(harmony, AccessTools.PropertySetter(typeof(GameSession), nameof(GameSession.World)), nameof(WorldSetPostfix), "GameSession.World");

        savesDir = Getter("SavesDir");
        worldsDir = Getter("WorldsDir");
    }

    private static Func<string>? Getter(string property)
    {
        MethodInfo? getter = AccessTools.PropertyGetter(typeof(GameSession), property);
        if (getter == null)
        {
            Log.Warn($"GameSession.{property} not found: deleting a journey will leave its mod data file behind.");
            return null;
        }
        return () => (string)getter.Invoke(null, null)!;
    }

    private static void Hook(Harmony harmony, MethodBase? target, string postfix, string name)
    {
        if (target == null)
        {
            Log.Error($"Hook target {name} not found: mod save data will not be kept in step with the game's saves. Meridian needs an update for this game version.");
            return;
        }
        try
        {
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(SaveHooks), postfix));
        }
        catch (Exception e)
        {
            Log.Error($"Could not hook {name}: mod save data will not be kept in step with the game's saves.", e);
        }
    }

    private static void ReadyPostfix(World world, string path)
    {
        try
        {
            ModData.RaiseSaving(world);
            SaveStore.Saving(world, path);
        }
        catch (Exception e)
        {
            Log.Error($"Mod data for {Path.GetFileName(path)} could not be written.", e);
        }
    }

    private static void LoadPostfix(World __result, string path)
    {
        try
        {
            if (__result != null)
                SaveStore.Loaded(__result, path);
        }
        catch (Exception e)
        {
            Log.Error($"Mod data for {Path.GetFileName(path)} could not be read.", e);
        }
    }

    private static void CopyPostfix(string src, string dest)
    {
        try
        {
            SaveStore.Copied(src, dest);
        }
        catch (Exception e)
        {
            Log.Error($"Mod data for {Path.GetFileName(dest)} could not be copied.", e);
        }
    }

    private static void DeleteSavePostfix(string slot)
    {
        if (savesDir == null)
            return;
        try
        {
            string dir = savesDir();
            SaveStore.Deleted(Path.Combine(dir, slot + ".save"));
            // Slot saves: four before game 0.14.12, five since. Every one there is, whatever the count.
            foreach (string sav in Directory.EnumerateFiles(dir, $"{slot}.slot*.sav"))
                SaveStore.Deleted(sav);
        }
        catch (Exception e)
        {
            Log.Warn($"The mod data of the deleted journey {slot} could not be removed: {e.Message}");
        }
    }

    private static void DeleteWorldPostfix(string id)
    {
        if (worldsDir == null)
            return;
        try
        {
            string dir = worldsDir();
            SaveStore.Deleted(Path.Combine(dir, id + ".world"));
            SaveStore.Deleted(Path.Combine(dir, id + ".living"));
        }
        catch (Exception e)
        {
            Log.Warn($"The mod data of the deleted world {id} could not be removed: {e.Message}");
        }
    }

    private static void WorldSetPostfix(World? value)
    {
        if (value == null || ReferenceEquals(value, current))
        {
            current = value;
            return;
        }
        current = value;
        ModData.RaiseLoaded(value);
    }
}
