using Meridian;
using Meridian.UI;
using Wanderer.View;

namespace Wanderer;

/// <summary>
/// Wanderer: a new look for the game's own world map. The land is drawn in detail around where you look, with
/// trees, peaks and the life on it; the places, roads and you are drawn anew from the same game data. Everything
/// the game's map does still works, and a button on the map switches back to the old one.
/// </summary>
public sealed class WandererMod : Mod
{
    public sealed class Settings
    {
        /// <summary>Show Wanderer's map in the game's Map tab (otherwise the game's own map).</summary>
        public bool NewMap { get; set; } = true;

        /// <summary>On the Map tab, fold away the left column (your status) so the map is wider.</summary>
        public bool WideMap { get; set; }

        /// <summary>Show the map in 3D (a test of the new look: the region around you).</summary>
        public bool Map3D { get; set; }
    }

    internal static WandererMod Instance { get; private set; } = null!;
    internal Settings S { get; private set; } = null!;

    public override void OnLoad()
    {
        Instance = this;
        S = Config<Settings>();
        GameMap.Install(Harmony);

        Ui.AddPage("meridian.wanderer.page", "World map", "Wanderer", BuildPage,
            "A new look for the game's world map: detailed land, true-size places, and life on the land.");
        Log.Info("Wanderer loaded: the new world map is in the game's Map tab.");
    }

    internal void SaveSettings() => SaveConfig();

    private void BuildPage(PageBuilder page)
    {
        page.Section("The world map", "Wanderer redraws the game's own Map tab: the land in detail with forests, peaks and rivers of road, beasts in the wilds, birds and chimney smoke, and you standing where you are. Zoom in close to see it. Everything else on the map works as before.")
            .Toggle("Use the new map", "Off shows the game's own map. There is also an \"Old map\" button on the map itself.",
                () => S.NewMap, on => { S.NewMap = on; SaveConfig(); GameMap.Refresh(); });
    }
}
