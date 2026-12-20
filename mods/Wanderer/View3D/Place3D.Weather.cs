using Cultivation.Sim.Combat;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

// The place's weather in 3D, as the 2D scene draws it (PlaceScene.Sky.cs): the month's sky (rain, storm, spirit rain,
// hail, snow, Yin frost, fog, heat, drought, Yang heat, qi storm), the land's own (a desert's haze, a mist valley's
// mist), the season's drift (leaves in autumn, petals in spring, if the sky is quiet), fireflies on summer nights in
// the wild, and the storm's lightning on the 2D scene's own clock. All of it is particles in a box about you, moved
// in the vertex shader from one fixed mesh of quads: three layers (what falls, what drifts, splashes), a draw each,
// and nothing on the CPU per particle. Fog thickens the environment's fog; rain wets the ground, snow lies on it.
internal sealed partial class Place3D
{
    private const int Motes = 4096;

    private ShaderMaterial? roadEarth, roadCobble;
    private MeshInstance3D? fallLayer, driftLayer, splashLayer;
    private ShaderMaterial? fallMat, driftMat, splashMat;
    private float wetNow, snowNow;

    private static ArrayMesh? moteMesh;

    /// <summary>The street materials (the road shader by world position): paving stones, or worn earth.</summary>
    private ShaderMaterial RoadMat(bool cobble)
    {
        ref ShaderMaterial? m = ref cobble ? ref roadCobble : ref roadEarth;
        if (m == null)
        {
            m = new ShaderMaterial { Shader = lit.Shader };
            m.SetShaderParameter("road", true);
            m.SetShaderParameter("road_world", true);
            m.SetShaderParameter("cobble", cobble);
            if (cobble && Scene.Type3D == LocationType.ClanEstate)
            {
                // A clan's compound is paved in darker slate.
                m.SetShaderParameter("stone_a", new Vector3(0.46f, 0.47f, 0.48f));
                m.SetShaderParameter("stone_b", new Vector3(0.58f, 0.58f, 0.57f));
            }
        }
        return m;
    }

    /// <summary>All the materials of the place drawn by the lit shader that the light must reach.</summary>
    private IEnumerable<ShaderMaterial> LitMats()
    {
        yield return lit;
        yield return flora;
        if (roadEarth != null)
            yield return roadEarth;
        if (roadCobble != null)
            yield return roadCobble;
    }

    // --- The particles --------------------------------------------------------------------------------

    private static ArrayMesh MoteMesh()
    {
        if (moteMesh != null)
            return moteMesh;
        var v = new Vector3[Motes * 4];
        var c = new Color[Motes * 4];
        var idx = new int[Motes * 6];
        var rnd = new Random(7177);
        Vector2[] corner = { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };
        for (int i = 0; i < Motes; i++)
        {
            var r = new Color((float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble());
            for (int k = 0; k < 4; k++)
            {
                v[i * 4 + k] = new Vector3(corner[k].X, corner[k].Y, (i + 0.5f) / Motes);
                c[i * 4 + k] = r;
            }
            int b = i * 4;
            idx[i * 6 + 0] = b; idx[i * 6 + 1] = b + 1; idx[i * 6 + 2] = b + 2;
            idx[i * 6 + 3] = b; idx[i * 6 + 4] = b + 2; idx[i * 6 + 5] = b + 3;
        }
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = v;
        arr[(int)Mesh.ArrayType.Color] = c;
        arr[(int)Mesh.ArrayType.Index] = idx;
        moteMesh = new ArrayMesh();
        moteMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return moteMesh;
    }

    private (MeshInstance3D, ShaderMaterial) Layer(string name)
    {
        var mat = new ShaderMaterial { Shader = weatherShader ??= new Shader { Code = WeatherCode } };
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = MoteMesh(),
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-5000, -500, -5000), new Vector3(10000, 1000, 10000)),
            Visible = false,
        };
        Root.AddChild(mi);
        return (mi, mat);
    }

    private static Shader? weatherShader;

    private enum Mote { Rain, Snow, Hail, Spirit, Dust, Qi, Leaf, Petal, Shimmer, Firefly, Splash, Sparkle }

    private static void Set(MeshInstance3D mi, ShaderMaterial m, Mote mode, int count, Color a, Color b, float speed = 1f, Vector2 wind = default, float size = 1f)
    {
        mi.Visible = count > 0;
        if (count <= 0)
            return;
        m.SetShaderParameter("mode", (int)mode);
        m.SetShaderParameter("shown", Math.Min(count, Motes) / (float)Motes);
        m.SetShaderParameter("col_a", a);
        m.SetShaderParameter("col_b", b);
        m.SetShaderParameter("speed", speed);
        m.SetShaderParameter("wind", wind);
        m.SetShaderParameter("size", size);
    }

    private static readonly Color Rainy = Palette.Hex(0xbfd6ea), Jade = Palette.Hex(0x8fdecc), Violet = Palette.Hex(0xb98cff),
        Frost = Palette.Hex(0x9fc3e8), Mist = new(0.8f, 0.82f, 0.9f), Heat = Palette.Hex(0xffe9b0);

    /// <summary>
    /// The weather each frame (from ApplySky): what falls and drifts, fog, the ground's wet or snow, the plants' wind,
    /// lightning. Returns the lightning flash (0 none) and its colour, for the light.
    /// </summary>
    private (float Flash, Color Col) Weather3D(World world, Weather w, float night, float dt, Godot.Environment env)
    {
        if (fallLayer == null)
        {
            (fallLayer, fallMat) = Layer("Falling");
            (driftLayer, driftMat) = Layer("Drifting");
            (splashLayer, splashMat) = Layer("Splashes");
        }
        Season season = Seasons.Of(world.Date);
        bool inside = Inside;
        float light = Mathf.Lerp(1f, 0.42f, Math.Clamp(night, 0f, 1f));
        Vector3 at = me.Position;
        foreach (ShaderMaterial m in new[] { fallMat!, driftMat!, splashMat! })
        {
            m.SetShaderParameter("centre", at);
            m.SetShaderParameter("ground_y", inside ? 0f : GroundY(Scene.Me3D));
            m.SetShaderParameter("bright_k", light);
        }

        // What falls.
        Color C(Color c, float a) => new(c, a);
        int fall = 0;
        switch (inside ? Weather.Clear : w)
        {
            case Weather.Rain: Set(fallLayer!, fallMat!, Mote.Rain, fall = 2200, C(Rainy, 0.42f), C(Rainy, 0.42f), 11f, new Vector2(0.22f, 0.04f)); break;
            case Weather.Storm: Set(fallLayer!, fallMat!, Mote.Rain, fall = 3800, C(Rainy, 0.5f), C(Rainy, 0.5f), 15f, new Vector2(0.45f, 0.08f)); break;
            case Weather.SpiritRain: Set(fallLayer!, fallMat!, Mote.Spirit, fall = 1500, C(Jade, 0.55f), C(Palette.Hex(0xd8fff0), 0.85f), 6f, new Vector2(0.12f, 0f)); break;
            case Weather.Hail: Set(fallLayer!, fallMat!, Mote.Hail, fall = 1400, C(Palette.Hex(0xe8f0f6), 0.8f), C(Palette.Hex(0xe8f0f6), 0.8f), 17f, new Vector2(0.1f, 0f)); break;
            case Weather.Snow: Set(fallLayer!, fallMat!, Mote.Snow, fall = 2000, C(Palette.Hex(0xf4f6fa), 0.9f), C(Palette.Hex(0xf4f6fa), 0.9f), 1.3f, new Vector2(0.15f, 0.05f)); break;
            case Weather.YinFrost: Set(fallLayer!, fallMat!, Mote.Snow, fall = 520, C(Palette.Hex(0xf4f6fa), 0.6f), C(Frost, 0.6f), 1.0f, new Vector2(0.1f, 0f), 0.8f); break;
            case Weather.Heat: Set(fallLayer!, fallMat!, Mote.Shimmer, fall = (int)(260 * (1f - night)), C(Heat, 0.1f), C(Heat, 0.1f)); break;
            case Weather.Drought: Set(fallLayer!, fallMat!, Mote.Dust, fall = 420, C(Palette.Hex(0xc8a070), 0.5f), C(Palette.Hex(0xb89060), 0.5f), 3f); break;
            case Weather.YangHeat: Set(fallLayer!, fallMat!, Mote.Shimmer, fall = 420, C(Palette.Hex(0xffc890), 0.14f), C(Heat, 0.14f)); break;
            case Weather.QiStorm: Set(fallLayer!, fallMat!, Mote.Qi, fall = 380, C(Violet, 0.7f), C(Violet.Lerp(Colors.White, 0.4f), 0.85f)); break;
            default: Set(fallLayer!, fallMat!, Mote.Rain, 0, default, default); break;
        }

        // What drifts: the season's leaves and petals in a quiet sky, the desert's haze, frost's glints, fireflies.
        bool calm = w is Weather.Clear or Weather.Fog or Weather.Heat or Weather.Drought or Weather.Rain;
        if (inside)
            Set(driftLayer!, driftMat!, Mote.Leaf, 0, default, default);
        else if (w == Weather.YinFrost)
            Set(driftLayer!, driftMat!, Mote.Sparkle, 220, C(Frost.Lerp(Colors.White, 0.5f), 0.85f), C(Colors.White, 0.85f));
        else if (w == Weather.Drought)
            Set(driftLayer!, driftMat!, Mote.Shimmer, (int)(220 * (1f - night)), C(Heat, 0.1f), C(Heat, 0.1f));
        else if (Scene.Wild3D && season == Season.Summer && w is Weather.Clear or Weather.Heat && night > 0.05f)
            Set(driftLayer!, driftMat!, Mote.Firefly, (int)(90 * night), C(Palette.Hex(0xe8ff9a), 0.95f), C(Palette.Hex(0xd8f07a), 0.95f));
        else if (calm && season == Season.Autumn)
            Set(driftLayer!, driftMat!, Mote.Leaf, 160, C(Palette.Hex(0xc8642a), 0.95f), C(Palette.Hex(0xd89a3a), 0.95f), 0.7f, new Vector2(0.6f, 0.2f));
        else if (calm && season == Season.Spring)
            Set(driftLayer!, driftMat!, Mote.Petal, 200, C(Palette.Hex(0xf2c4d0), 0.9f), C(Palette.Hex(0xffe6ec), 0.9f), 0.5f, new Vector2(0.5f, 0.15f));
        else if (w == Weather.Clear && Scene.Dunes3D)
            Set(driftLayer!, driftMat!, Mote.Shimmer, (int)(160 * (1f - night)), C(Heat, 0.07f), C(Heat, 0.07f));
        else
            Set(driftLayer!, driftMat!, Mote.Leaf, 0, default, default);

        // Splashes where the rain lands, and hail's bounce, about your feet.
        switch (inside ? Weather.Clear : w)
        {
            case Weather.Rain: Set(splashLayer!, splashMat!, Mote.Splash, 320, C(Rainy, 0.45f), C(Rainy, 0.45f), 2.4f); break;
            case Weather.Storm: Set(splashLayer!, splashMat!, Mote.Splash, 560, C(Rainy, 0.5f), C(Rainy, 0.5f), 3f); break;
            case Weather.SpiritRain: Set(splashLayer!, splashMat!, Mote.Splash, 220, C(Jade, 0.5f), C(Jade, 0.5f), 2f); break;
            case Weather.Hail: Set(splashLayer!, splashMat!, Mote.Splash, 260, C(Palette.Hex(0xe8f0f6), 0.5f), C(Palette.Hex(0xe8f0f6), 0.5f), 3f, default, 0.6f); break;
            default: Set(splashLayer!, splashMat!, Mote.Splash, 0, default, default); break;
        }
        _ = fall;

        // Fog: the month's fog lies thick; a mist valley's mist, half as thick, whatever the sky; rain and snow close
        // the distance a little.
        float fog = inside ? 0f : w switch
        {
            Weather.Fog => 0.03f,
            Weather.Storm => 0.012f,
            Weather.Rain or Weather.Hail or Weather.Snow or Weather.SpiritRain => 0.008f,
            Weather.Drought => 0.005f,
            _ => 0f,
        };
        if (!inside && w != Weather.Fog && Scene.MistValley3D)
            fog = MathF.Max(fog, 0.014f);
        if (fog > 0f)
        {
            env.FogDensity = MathF.Max(env.FogDensity, fog);
            float mistK = w == Weather.Fog || Scene.MistValley3D ? 0.7f : 0.35f;
            env.FogLightColor = env.FogLightColor.Lerp(Mist.Darkened(night * 0.6f), mistK);
        }

        // The ground: wet in the rain (drying slowly after), snow lying in a snowfall, frost in a Yin frost.
        float wetTo = inside ? 0f : w switch { Weather.Storm => 0.9f, Weather.Rain or Weather.SpiritRain => 0.7f, Weather.Hail => 0.4f, _ => 0f };
        float snowTo = inside ? 0f : w switch { Weather.Snow => 0.42f, Weather.YinFrost => 0.25f, Weather.Hail => 0.12f, _ => 0f };
        wetNow = Mathf.MoveToward(wetNow, wetTo, dt * (wetTo > wetNow ? 0.25f : 0.05f));
        snowNow = Mathf.MoveToward(snowNow, snowTo, dt * 0.05f);
        float windK = w switch { Weather.Storm or Weather.QiStorm => 2.3f, Weather.Rain or Weather.Hail or Weather.Drought => 1.5f, Weather.Snow => 1.2f, _ => 1f };
        foreach (ShaderMaterial m in LitMats())
        {
            m.SetShaderParameter("wet", wetNow);
            m.SetShaderParameter("snow", snowNow);
            m.SetShaderParameter("wind", windK);
        }

        var (flash, col) = inside ? (0f, Colors.White) : Scene.Flash3D(w);
        return (flash, col);
    }

    /// <summary>Puts back what the weather changed on the shared materials (they draw the map again once you leave).</summary>
    private void ResetWeather()
    {
        foreach (ShaderMaterial m in new[] { lit, flora })
        {
            m.SetShaderParameter("wet", 0f);
            m.SetShaderParameter("snow", 0f);
            m.SetShaderParameter("wind", 1f);
        }
    }

    /// <summary>
    /// The particles: one quad a particle; VERTEX.xy its corner (-1..1), VERTEX.z its number (0..1, shown while under
    /// count), COLOR four fixed random numbers. Each is laid in a box about you (centre) that wraps as you walk, and
    /// moved by TIME as its mode says.
    /// </summary>
    private const string WeatherCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform int mode = 0;
uniform float shown = 1.0;
uniform vec3 centre = vec3(0.0);
uniform float ground_y = 0.0;
uniform vec3 box = vec3(46.0, 22.0, 46.0);
uniform vec4 col_a : source_color = vec4(1.0);
uniform vec4 col_b : source_color = vec4(1.0);
uniform float speed = 1.0;
uniform vec2 wind = vec2(0.0);
uniform float size = 1.0;
uniform float bright_k = 1.0;

varying vec2 q;
varying vec4 vc;
varying float fade;

float h1(float n) { return fract(sin(n * 12.9898) * 43758.5453); }

vec3 wrapped(vec3 p) {
    vec2 rel = p.xz - centre.xz;
    rel = (fract(rel / box.xz + 0.5) - 0.5) * box.xz;
    return vec3(centre.x + rel.x, p.y, centre.z + rel.y);
}

void vertex() {
    vec2 corner = VERTEX.xy;
    float id = VERTEX.z;
    vec4 r = COLOR;
    q = corner;
    vc = mix(col_a, col_b, r.w);
    fade = 1.0;
    vec3 camr = INV_VIEW_MATRIX[0].xyz, camu = INV_VIEW_MATRIX[1].xyz, cam = INV_VIEW_MATRIX[3].xyz;
    float t = TIME;
    vec3 p = vec3(0.0);
    vec3 ax = camr, ay = camu;
    float sx = 0.05, sy = 0.05;
    if (id >= shown) {
        fade = 0.0;
    } else if (mode == 0 || mode == 2 || mode == 3) {
        // Rain (2: hail, 3: spirit rain): streaks falling on the slant of the wind.
        float v = speed * (0.85 + 0.3 * r.w);
        float f = fract(r.y - t * v / box.y);
        float drop = (1.0 - f) * box.y;
        p = wrapped(vec3(r.x * box.x + wind.x * drop, ground_y - 1.0 + f * box.y, r.z * box.z + wind.y * drop));
        vec3 d = normalize(vec3(-wind.x, 1.0, -wind.y));
        vec3 side = normalize(cross(d, cam - p));
        float len = mode == 2 ? 0.12 : mode == 3 ? 0.45 : 0.85;
        float wid = mode == 2 ? 0.035 : mode == 3 ? 0.018 : 0.011;
        ax = side; ay = d; sx = wid; sy = len * 0.5;
    } else if (mode == 1) {
        // Snow: flakes drifting down, swaying.
        float v = speed * (0.7 + 0.6 * r.w);
        float f = fract(r.y - t * v / box.y);
        float drop = (1.0 - f) * box.y;
        p = wrapped(vec3(r.x * box.x + wind.x * drop + sin(t * 1.2 + id * 400.0) * 0.6, ground_y - 0.3 + f * box.y, r.z * box.z + wind.y * drop + cos(t * 0.9 + id * 300.0) * 0.4));
        sx = (0.035 + 0.04 * r.x) * size; sy = sx;
    } else if (mode == 4) {
        // Dust on a dry wind, low.
        p = wrapped(vec3(r.x * box.x + t * speed * (1.5 + r.w), ground_y + 0.15 + r.y * 3.0 + sin(t * 0.9 + id * 300.0) * 0.4, r.z * box.z + sin(t * 0.3 + id * 50.0)));
        sx = 0.025 + 0.03 * r.z; sy = sx;
    } else if (mode == 5) {
        // Qi storm: motes wheeling about, each its own centre.
        vec3 c = wrapped(vec3(r.x * box.x, ground_y + 0.5 + r.y * 4.0, r.z * box.z));
        float rad = 0.8 + 1.8 * r.w;
        float a = t * (0.8 + r.w) * (fract(id * 977.0) > 0.5 ? 1.0 : -1.0) + r.x * 6.283;
        p = c + vec3(cos(a), sin(a * 0.7) * 0.25, sin(a)) * rad;
        vec3 tang = normalize(vec3(-sin(a), 0.0, cos(a)));
        ax = normalize(cross(tang, cam - p)); ay = tang;
        sx = 0.035; sy = 0.3;
        vc.a *= 0.5 + 0.5 * sin(t * 3.0 + id * 200.0);
    } else if (mode == 6 || mode == 7) {
        // Leaves tumbling (6), petals fluttering (7), down and across on the breeze.
        float v = speed * (0.7 + 0.6 * r.w);
        float f = fract(r.y - t * v / box.y);
        float drop = (1.0 - f) * box.y;
        p = wrapped(vec3(r.x * box.x + wind.x * drop + sin(t * 1.1 + id * 500.0) * 0.8, ground_y - 0.2 + f * box.y * 0.6, r.z * box.z + wind.y * drop));
        float ang = t * (1.5 + r.z * 2.0) + id * 100.0;
        float turn = sin(t * (2.0 + r.x * 2.0) + id * 70.0);
        ax = camr * cos(ang) + camu * sin(ang);
        ay = (camu * cos(ang) - camr * sin(ang)) * max(0.15, abs(turn));
        sx = (mode == 6 ? 0.09 : 0.05) * size; sy = sx;
    } else if (mode == 8) {
        // Heat rising off the ground: faint wavering dashes that climb and fade.
        float life = 2.5 + r.w * 2.0;
        float f = fract(t / life + r.y);
        p = wrapped(vec3(r.x * box.x + sin(t * 5.0 + id * 90.0) * 0.08, ground_y + 0.15 + f * 2.2, r.z * box.z));
        sx = 0.35 + 0.35 * r.z; sy = 0.012;
        vc.a *= sin(f * 3.1416);
    } else if (mode == 9) {
        // Fireflies, blinking over the ground.
        p = wrapped(vec3(r.x * box.x + sin(t * 0.4 + id * 60.0) * 1.5, ground_y + 0.5 + r.y * 2.0 + sin(t * 0.7 + id * 30.0) * 0.3, r.z * box.z + cos(t * 0.33 + id * 80.0) * 1.2));
        float blink = sin(t * (1.3 + r.w) + r.x * 6.283);
        vc.a *= clamp((blink - 0.2) / 0.6, 0.0, 1.0);
        sx = 0.07; sy = sx;
    } else if (mode == 10) {
        // A splash: a ring spreading on the ground where a drop lands, somewhere new each time.
        float tt = t * speed + r.w * 7.0;
        float k = floor(tt), f = fract(tt);
        vec3 b = vec3((h1(id * 131.0 + k * 7.31) - 0.5) * 24.0, 0.0, (h1(id * 71.0 + k * 3.17) - 0.5) * 24.0);
        p = vec3(centre.x + b.x, ground_y + 0.04, centre.z + b.z);
        ax = vec3(1.0, 0.0, 0.0); ay = vec3(0.0, 0.0, 1.0);
        sx = (0.08 + 0.28 * f) * size; sy = sx;
        vc.a *= 1.0 - f;
    } else if (mode == 11) {
        // Glints of frost winking on and off.
        p = wrapped(vec3(r.x * box.x, ground_y + 0.05 + r.y * 1.4, r.z * box.z));
        float tw = sin(t * (1.5 + r.w * 2.0) + r.y * 6.283);
        vc.a *= clamp((tw - 0.4) / 0.6, 0.0, 1.0);
        sx = 0.1 * max(tw, 0.0); sy = sx;
    }
    if (fade > 0.0) {
        vec2 rel = abs(p.xz - centre.xz) / (box.xz * 0.5);
        fade = (1.0 - smoothstep(0.7, 1.0, max(rel.x, rel.y))) * smoothstep(0.3, 1.6, distance(p, cam));
    }
    vec3 at = p + ax * corner.x * sx + ay * corner.y * sy;
    VERTEX = fade > 0.0 ? at : vec3(0.0, -9999.0, 0.0);
}

void fragment() {
    float a = 0.0;
    float l = length(q);
    if (mode == 0 || mode == 2 || mode == 3 || mode == 5)
        a = (1.0 - abs(q.x)) * smoothstep(-1.0, -0.5, q.y) * smoothstep(1.0, 0.3, q.y);
    else if (mode == 6)
        a = step(abs(q.x) + abs(q.y), 1.0);
    else if (mode == 8)
        a = (1.0 - abs(q.y)) * (1.0 - smoothstep(0.5, 1.0, abs(q.x)));
    else if (mode == 10)
        a = smoothstep(0.72, 0.86, l) * (1.0 - smoothstep(0.9, 1.0, l));
    else if (mode == 11)
        a = max(1.0 - smoothstep(0.0, 0.18, abs(q.x)), 1.0 - smoothstep(0.0, 0.18, abs(q.y))) * (1.0 - smoothstep(0.6, 1.0, l));
    else
        a = 1.0 - smoothstep(0.35, 1.0, l);
    bool bright = mode == 5 || mode == 9 || mode == 11 || mode == 3;
    ALBEDO = vc.rgb * (bright ? 1.6 : bright_k);
    ALPHA = clamp(vc.a * a * fade, 0.0, 1.0);
}
";
}
