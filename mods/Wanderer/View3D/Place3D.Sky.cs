using Cultivation.Sim.Combat;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

// The place's own hour in 3D: the same slow day the 2D scene draws (its clock, the season's length of day, the
// plane's own dark), turned into the 3D map's light (its keys of dawn, morning, noon, golden hour, dusk and night).
internal sealed partial class Place3D
{
    private readonly record struct Light(Color Sun, float Energy, Color Horizon, Color HemiSky, Color HemiGnd, Color ShTint, float Glow);

    private static Color X(uint v) => Palette.Hex(v);

    // As Map3D's keys.
    private static readonly Light Dawn = new(X(0xffb48a), 0.85f, X(0xf2c6a0), X(0x8a96c0), X(0x6a4a40), X(0x6a6aa8), 0.4f);
    private static readonly Light Morning = new(X(0xffe6c6), 1.05f, X(0xd8e4ea), X(0xa3b6d6), X(0x7a6450), X(0x7a80b8), 0f);
    private static readonly Light Noon = new(X(0xfff6e6), 1.2f, X(0xcfe0e6), X(0xa8bcd8), X(0x80705a), X(0x8088bc), 0f);
    private static readonly Light Golden = new(X(0xffd6a0), 1.0f, X(0xead8bc), X(0x9aa6c8), X(0x7a5a40), X(0x6e6aa6), 0.5f);
    private static readonly Light Dusk = new(X(0xff8f5a), 0.7f, X(0xc98f86), X(0x6e78a6), X(0x5a3a3a), X(0x5e5aa0), 0.85f);
    private static readonly Light Night = new(X(0xa8bce8), 0.42f, X(0x2c3d5e), X(0x4a5f8a), X(0x28242e), X(0x4a5a9a), 1.0f);

    private static Light Mix(Light a, Light b, float t) => new(a.Sun.Lerp(b.Sun, t), Mathf.Lerp(a.Energy, b.Energy, t), a.Horizon.Lerp(b.Horizon, t),
        a.HemiSky.Lerp(b.HemiSky, t), a.HemiGnd.Lerp(b.HemiGnd, t), a.ShTint.Lerp(b.ShTint, t), Mathf.Lerp(a.Glow, b.Glow, t));

    private static Vector3 V(Color c) => new(c.R, c.G, c.B);

    /// <summary>
    /// Lights the place by its own hour: the sun (or the moon) and its colour, the sky and fog, the painted-light
    /// uniforms of both materials, and lamplight in the windows and lanterns at dusk and night. Call each frame
    /// instead of the 3D map's own time of day while inside.
    /// </summary>
    public void ApplySky(World world, DirectionalLight3D sun, Godot.Environment env)
    {
        if (disposed)
            return;
        var (phase, height, night, cycles, weather) = Scene.Sky3D(world);
        bool evening = phase > 0.5f;
        Light day = height switch
        {
            >= 0.55f => Noon,
            >= 0.25f => Mix(evening ? Golden : Morning, Noon, (height - 0.25f) / 0.3f),
            >= 0.05f => Mix(evening ? Dusk : Dawn, evening ? Golden : Morning, (height - 0.05f) / 0.2f),
            _ => evening ? Dusk : Dawn,
        };
        if (!cycles)
            day = Noon;
        Light k = Mix(day, Night, Math.Clamp(night, 0f, 1f));
        float gloom = weather switch
        {
            Weather.Storm or Weather.QiStorm => 0.32f,
            Weather.Rain or Weather.Fog or Weather.Hail => 0.22f,
            Weather.Snow or Weather.SpiritRain => 0.12f,
            _ => 0f,
        };

        // The sun climbs from the east and sets in the west; past dusk the moon stands high and still.
        float elev, az;
        if (night < 0.5f && cycles)
        {
            elev = Math.Clamp(MathF.Asin(Math.Clamp(height, 0f, 1f)) * 70f / (MathF.PI / 2f), 6f, 62f);
            az = Region3D.SunAzimuthDeg + (phase - 0.5f) * 220f;
        }
        else
        {
            elev = 38f;
            az = Region3D.SunAzimuthDeg + 40f;
        }
        float e = Mathf.DegToRad(elev), a = Mathf.DegToRad(az);
        var dir = new Vector3(MathF.Cos(e) * MathF.Sin(a), MathF.Sin(e), MathF.Cos(e) * MathF.Cos(a));
        Vector3 focus = me.Position;
        sun.LookAtFromPosition(focus + dir * 100f, focus, Mathf.Abs(dir.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        sun.LightColor = k.Sun;
        sun.LightEnergy = k.Energy * (1f - gloom);
        sun.DirectionalShadowMaxDistance = 70f;
        env.BackgroundColor = k.Horizon.Darkened(gloom * 0.4f);
        env.FogLightColor = k.Horizon;
        env.FogDensity = 0.0022f + gloom * 0.01f;

        // The weather (Place3D.Weather.cs): what falls, fog, the wet ground; and the lightning, lighting it all.
        var (flash, flashCol) = Weather3D(world, weather, night, lastDt, env);
        Color skyAmb = k.HemiSky;
        float ambK = Mathf.Lerp(0.34f, 0.55f, night);
        if (flash > 0f)
        {
            sun.LightEnergy += flash * 5f;
            sun.LightColor = sun.LightColor.Lerp(flashCol, Math.Min(1f, flash * 2f));
            env.BackgroundColor = env.BackgroundColor.Lerp(flashCol, Math.Min(1f, flash * 1.6f));
            skyAmb = skyAmb.Lerp(flashCol, Math.Min(1f, flash * 2f));
            ambK += flash * 1.5f;
        }

        Variant cloud = lit.GetShaderParameter("cloud_k");
        foreach (ShaderMaterial m in LitMats())
        {
            m.SetShaderParameter("sh_tint", k.ShTint.Lightened(0.1f));
            m.SetShaderParameter("sky_amb", V(skyAmb));
            m.SetShaderParameter("gnd_amb", V(k.HemiGnd));
            m.SetShaderParameter("amb_k", ambK);
            m.SetShaderParameter("glow", Math.Max(k.Glow, gloom));
            m.SetShaderParameter("sun_elev", elev / 90f);
            if (m != lit && m != flora && cloud.VariantType != Variant.Type.Nil)
                m.SetShaderParameter("cloud_k", cloud);
        }
    }
}
