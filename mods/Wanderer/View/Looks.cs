using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Meridian;
using Wanderer.Core;
using Portrait = SandboxCultivation.Ui.Widgets.Portrait;

namespace Wanderer.View;

/// <summary>
/// How a character looks on the map: the same as their portrait in the game. Skin and hair come from their face
/// (or the face the portrait rolls for them if they have none); the robe is the colour the portrait gives it, their
/// root's element blended with their sect's colour; the figure is a man or a woman as they are.
/// </summary>
internal static class Looks
{
    private static readonly string[]? skins = Field("Skins");
    private static readonly string[]? hairs = Field("Hairs");
    private static readonly Func<int, Color>? sectColor = Try(() => AccessTools.MethodDelegate<Func<int, Color>>(AccessTools.Method(typeof(Portrait), "SectColor")));

    private static readonly Dictionary<int, (ulong At, MapIcons.Look Look)> cache = new();

    private static string[]? Field(string name) => Try(() => (string[]?)AccessTools.Field(typeof(Portrait), name)?.GetValue(null));

    private static T? Try<T>(Func<T?> f) where T : class
    {
        try { return f(); }
        catch { return null; }
    }

    public static MapIcons.Look Of(Character c)
    {
        ulong now = Time.GetTicksMsec();
        if (cache.TryGetValue(c.Id, out var hit) && now - hit.At < 5000)
            return hit.Look;
        MapIcons.Look look = Make(c);
        cache[c.Id] = (now, look);
        return look;
    }

    private static MapIcons.Look Make(Character c)
    {
        bool female = c.Sex == Sex.Female;
        World? world = Game.World;
        Face? face = null;
        try
        {
            face = c.Face?.Fitted(c.Sex) ?? (world != null ? Portrait.Rolled(world, c) : null);
        }
        catch { }
        Color? skin = face != null && skins != null && face.Skin >= 0 && face.Skin < skins.Length ? new Color(skins[face.Skin]) : null;
        Color? hair = face != null && hairs != null && face.Hair >= 0 && face.Hair < hairs.Length ? new Color(hairs[face.Hair]) : null;

        // The robe, as the portrait paints it.
        Element e = c.Root.Affinities.Count > 0 ? c.Root.Affinities[0].Element : Element.Earth;
        Color robe = new(e.Color());
        if (world?.FactionOf(c) is { } faction && sectColor != null)
            robe = robe.Lerp(sectColor(faction.Id), 0.5f);
        // Cloth is duller than a portrait's glow; mortals wear plainer stuff still.
        robe = robe.Darkened(c.Realm == MajorRealm.Mortal ? 0.45f : 0.3f);
        Color trim = c.Realm == MajorRealm.Mortal ? Palette.Hex(0xb8a88a) : Palette.Gold;
        return new MapIcons.Look(female, robe, trim, skin, hair);
    }
}
