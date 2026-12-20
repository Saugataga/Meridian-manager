using Cultivation.Sim.Combat;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;
using SimPlane = Cultivation.Sim.Systems.Plane;

namespace Wanderer.View;

/// <summary>
/// The hour and the weather over a place (roadmap item 8). The sky is the game's own: the region's weather this
/// month (Skies.Now) and the season of the game's calendar (Seasons.Of). The hour is only for the eye, since the
/// game counts in months: a slow day of a few minutes of real time, with dusk, night and lanterns lit. Colours
/// are those of the game's place backdrops (PlaceBackdrop: day, dusk, night, mist, lantern light).
/// Drawing only: nothing here touches the game.
/// </summary>
internal sealed partial class PlaceScene
{
    private const float SkyDayLength = 420f; // seconds of real time to a whole day

    // The month's sky, worked out once a month rather than every frame (Skies.Now builds its list of options).
    private int skyMonth = int.MinValue, skyCalled = -1;
    private Weather skyNow = Weather.Clear;
    private SimPlane? skyPlane;
    private readonly List<(Vector2 P, float R, float S, bool Warm)> skyLights = new();
    private static readonly Vector2[] SkyQuad = new Vector2[4];

    // The game's colours (PlaceBackdrop's skies, and the Wanderer ground).
    private static readonly Color SkyNight = Palette.Hex(0x0d0f24), SkyGloom = Palette.Hex(0x33465f),
        SkyDusk = Palette.Hex(0xff9a5a), SkyDawn = Palette.Hex(0xffd7a0), SkyLamp = Palette.Hex(0xffb86a),
        SkyRain = Palette.Hex(0xbfd6ea), SkyMist = new(0.8f, 0.82f, 0.9f), SkyHeat = Palette.Hex(0xc8954a),
        SkyFlash = Palette.Hex(0xe8eeff), SkyJade = Palette.Hex(0x8fdecc), SkyViolet = Palette.Hex(0xb98cff),
        SkyFrost = Palette.Hex(0x9fc3e8), SkyBlood = Palette.Hex(0x8a1a14);

    private static readonly Color[] SkyLeaves = { Palette.Hex(0xc8642a), Palette.Hex(0xd89a3a), Palette.Hex(0xa84a22), Palette.Hex(0xb87a30) };
    private static readonly Color[] SkyPetals = { Palette.Hex(0xf2c4d0), Palette.Hex(0xffe6ec), Palette.Hex(0xe8a8bc) };

    /// <summary>The weather over this place this month, as the game has it.</summary>
    private Weather SkyWeather(World world)
    {
        int month = world.Date.TotalMonths, called = world.CalledSkies.Count;
        if (month != skyMonth || called != skyCalled)
        {
            skyMonth = month;
            skyCalled = called;
            try { skyNow = Skies.Now(world, Loc); }
            catch { skyNow = Weather.Clear; }
        }
        return skyNow;
    }

    private SimPlane SkyPlaneOf(World world)
    {
        if (skyPlane is { } p)
            return p;
        try { skyPlane = Planes.Of(world, Loc); }
        catch { skyPlane = SimPlane.Mortal; }
        return skyPlane.Value;
    }

    /// <summary>Where the day is: 0 midnight, 0.5 noon. The same clock in every place, so it runs on as you walk.</summary>
    private static float SkyPhase() => SkyWrap((float)(Time.GetTicksMsec() / 1000.0 / SkyDayLength) + 0.36f, 1f);

    /// <summary>How high the sun is (-1 to 1); winter's days are short and summer's long.</summary>
    private static float SkySun(float phase, Season season) =>
        -MathF.Cos(phase * MathF.Tau) + season switch { Season.Winter => -0.15f, Season.Summer => 0.12f, _ => 0f };

    /// <summary>How deep into the night (0 day, 1 deep night).</summary>
    private static float SkyNightOf(float sun) => Math.Clamp((0.12f - sun) / 0.5f, 0f, 1f);

    /// <summary>Drawn over the place after everything on it and before the labels.</summary>
    private void DrawSky(World world, Control c, Vector2 size, Vector2 origin)
    {
        Weather w = SkyWeather(world);
        Season season = Seasons.Of(world.Date);
        SimPlane plane = SkyPlaneOf(world);
        float phase = SkyPhase(), sun = SkySun(phase, season);
        bool cycles = plane is SimPlane.Mortal or SimPlane.Upper;
        float night = cycles ? SkyNightOf(sun) : plane is SimPlane.Nether ? 0.7f : plane is SimPlane.Demon ? 0.45f : 0f;
        if (plane is SimPlane.Upper)
            night *= 0.6f; // the heavens are never wholly dark
        var full = new Rect2(Vector2.Zero, size);

        // The season, as a wash of light over it all; then the plane's own sky.
        if (plane is SimPlane.Mortal)
        {
            (Color tint, float a) = season switch
            {
                Season.Spring => (Palette.Hex(0xb8e08a), 0.045f),
                Season.Summer => (Palette.Hex(0xffd76a), 0.055f),
                Season.Autumn => (Palette.Hex(0xd0843a), 0.085f),
                _ => (Palette.Hex(0xdfe8f2), 0.10f),
            };
            c.DrawRect(full, new Color(tint, a));
        }
        else
        {
            (Color tint, float a) = plane switch
            {
                SimPlane.Upper => (Palette.Hex(0xffe2a8), 0.06f),
                SimPlane.Nether => (Palette.Hex(0x26243a), 0.18f),
                SimPlane.Demon => (Palette.Hex(0x8a1a14), 0.16f),
                SimPlane.Inner => (Palette.Hex(0x3a7a78), 0.08f),
                _ => (Palette.Hex(0x4a2a7a), 0.12f),
            };
            c.DrawRect(full, new Color(tint, a));
        }

        // Grey skies dim the day a little.
        float gloom = w switch
        {
            Weather.Storm or Weather.QiStorm => 0.16f,
            Weather.Rain or Weather.Fog or Weather.Hail => 0.10f,
            Weather.Snow or Weather.SpiritRain => 0.06f,
            _ => 0f,
        };
        if (gloom > 0f)
            c.DrawRect(full, new Color(SkyGloom, gloom * (1f - night)));

        // The weather's own colour.
        switch (w)
        {
            case Weather.Heat: c.DrawRect(full, new Color(SkyHeat, 0.06f * (1f - night))); break;
            case Weather.Drought: c.DrawRect(full, new Color(SkyHeat, 0.09f * (1f - night * 0.5f))); break;
            case Weather.YangHeat: c.DrawRect(full, new Color(Palette.Hex(0xff6a3a), 0.09f)); break;
            case Weather.YinFrost: c.DrawRect(full, new Color(SkyFrost, 0.13f)); break;
            case Weather.QiStorm: c.DrawRect(full, new Color(Palette.Hex(0x4a2a7a), 0.10f)); break;
            case Weather.SpiritRain: c.DrawRect(full, new Color(Palette.Hex(0x3a7a78), 0.06f)); break;
            case Weather.BloodMoon: c.DrawRect(full, new Color(SkyBlood, 0.08f + 0.10f * night)); break;
        }

        // Dawn and dusk: the low sun's colour.
        if (cycles)
        {
            float low = Math.Clamp(1f - MathF.Abs(sun - 0.05f) / 0.35f, 0f, 1f);
            if (low > 0f)
            {
                bool evening = phase > 0.5f;
                c.DrawRect(full, new Color(evening ? SkyDusk : SkyDawn, (evening ? 0.13f : 0.08f) * low * (gloom > 0.1f ? 0.5f : 1f)));
            }
        }

        // What falls from the sky, under the dark so that lantern light falls on it too.
        SkyFalling(c, size, origin, w, season, night);

        if (night > 0.01f)
            SkyDark(world, c, size, origin, night, w);

        SkyFlashes(c, full, w);
    }

    // --- Night -------------------------------------------------------------------------------------

    /// <summary>
    /// The dark, a square at a time over the ground (as the game draws its land, in blocks), lifted around the
    /// lanterns and lit doors of the place and around you; then the lanterns' warm light over it.
    /// </summary>
    private void SkyDark(World world, Control c, Vector2 size, Vector2 o, float night, Weather w)
    {
        const float Deepest = 0.52f; // never so dark the ground cannot be read
        float dark = Deepest * night * night * (3f - 2f * night);
        Color shade = w == Weather.BloodMoon ? SkyNight.Lerp(Palette.Hex(0x3a0c10), 0.6f) : SkyNight;

        // The lights in sight.
        skyLights.Clear();
        int x0 = Math.Max(0, (int)MathF.Floor(-o.X / ts) - 4), y0 = Math.Max(0, (int)MathF.Floor(-o.Y / ts) - 4);
        int x1 = Math.Min(W - 1, (int)MathF.Ceiling((size.X - o.X) / ts) + 4), y1 = Math.Min(W - 1, (int)MathF.Ceiling((size.Y - o.Y) / ts) + 4);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                if (obj[Idx(x, y)] == O.Lantern)
                    skyLights.Add((o + new Vector2(x + 0.5f, y + 0.55f) * ts, ts * 3.6f, 1f, true));
        foreach (Building b in buildings)
        {
            Vector2I d = b.Door;
            if (d.X < x0 || d.X > x1 || d.Y < y0 || d.Y > y1)
                continue;
            skyLights.Add((o + new Vector2(d.X + 0.5f, d.Y + 1.1f) * ts, ts * 2.2f, 0.7f, true));
        }
        // Your own eyes: a cultivator sees a little way in the dark.
        skyLights.Add((o + (MePos + new Vector2(0.5f, 0.55f)) * ts, ts * 2.8f, 0.8f, false));

        int cx0 = (int)MathF.Floor(-o.X / ts), cy0 = (int)MathF.Floor(-o.Y / ts);
        int cx1 = (int)MathF.Ceiling((size.X - o.X) / ts), cy1 = (int)MathF.Ceiling((size.Y - o.Y) / ts);
        // Each square in quarters, snapped to whole pixels so neighbours neither overlap nor gap (an overlap of
        // half-transparent dark shows as a grid).
        float half = ts * 0.5f;
        for (int cy = cy0 * 2; cy <= cy1 * 2 + 1; cy++)
        {
            float top = MathF.Floor(o.Y + cy * half), bottom = MathF.Floor(o.Y + (cy + 1) * half);
            for (int cx = cx0 * 2; cx <= cx1 * 2 + 1; cx++)
            {
                float left = MathF.Floor(o.X + cx * half), right = MathF.Floor(o.X + (cx + 1) * half);
                var mid = new Vector2((left + right) * 0.5f, (top + bottom) * 0.5f);
                float lit = 0f;
                foreach (var l in skyLights)
                {
                    float d2 = (mid - l.P).LengthSquared();
                    if (d2 >= l.R * l.R)
                        continue;
                    float k = 1f - MathF.Sqrt(d2) / l.R;
                    lit = MathF.Max(lit, k * k * (3f - 2f * k) * l.S);
                }
                float a = dark * (1f - 0.85f * lit);
                if (a > 0.004f && right > left && bottom > top)
                    c.DrawRect(new Rect2(left, top, right - left, bottom - top), new Color(shade, a));
            }
        }

        // The lanterns' warm glow, and the flames themselves bright again over the dark.
        foreach (var l in skyLights)
        {
            if (!l.Warm)
                continue;
            float f = 0.85f + 0.15f * MathF.Sin(time * 4.3f + l.P.X * 0.05f);
            c.DrawCircle(l.P, l.R * 0.75f, new Color(SkyLamp, 0.05f * night * f * l.S));
            c.DrawCircle(l.P, l.R * 0.42f, new Color(SkyLamp, 0.07f * night * f * l.S));
            if (l.S >= 1f)
            {
                Vector2 head = l.P + new Vector2(0, -ts * 1.0f);
                c.DrawCircle(head, ts * 0.3f, new Color(SkyLamp, 0.22f * night * f));
                c.DrawCircle(head, ts * 0.12f, new Color(Palette.Hex(0xffe9b0), 0.55f * night * f));
            }
        }

        // Fireflies over the wild on summer nights.
        if (wild && Seasons.Of(world.Date) == Season.Summer && w is Weather.Clear or Weather.Heat)
            for (int i = 0; i < 18; i++)
            {
                float blink = MathF.Sin(time * (1.3f + SkyRand(i, 41)) + SkyRand(i, 42) * 6.28f);
                if (blink < 0.2f)
                    continue;
                Vector2 p = new(SkyWrap(SkyRand(i, 43) * size.X + o.X + MathF.Sin(time * 0.4f + i) * ts, size.X),
                    SkyWrap(SkyRand(i, 44) * size.Y + o.Y + MathF.Cos(time * 0.33f + i * 1.7f) * ts * 0.7f, size.Y));
                c.DrawCircle(p, ts * 0.12f, new Color(Palette.Hex(0xd8f07a), 0.18f * blink * night));
                c.DrawCircle(p, ts * 0.04f, new Color(Palette.Hex(0xf2ffb0), 0.85f * blink * night));
            }
    }

    // --- What falls --------------------------------------------------------------------------------

    private void SkyFalling(Control c, Vector2 size, Vector2 o, Weather w, Season season, float night)
    {
        float area = size.X * size.Y;
        switch (w)
        {
            case Weather.Rain:
                SkyRainfall(c, size, o, Math.Clamp((int)(area / 9000f), 40, 150), 0.22f, new Color(SkyRain, 0.38f), false);
                break;
            case Weather.Storm:
                SkyRainfall(c, size, o, Math.Clamp((int)(area / 5200f), 60, 240), 0.45f, new Color(SkyRain, 0.45f), false);
                break;
            case Weather.SpiritRain:
                SkyRainfall(c, size, o, Math.Clamp((int)(area / 11000f), 30, 120), 0.12f, new Color(SkyJade, 0.45f), true);
                break;
            case Weather.Hail:
                SkyHail(c, size, o, Math.Clamp((int)(area / 12000f), 30, 110));
                break;
            case Weather.Snow:
                SkySnow(c, size, o, Math.Clamp((int)(area / 7000f), 40, 150), 1f);
                break;
            case Weather.YinFrost:
                SkySnow(c, size, o, Math.Clamp((int)(area / 30000f), 10, 40), 0.6f);
                SkySparkle(c, size, o, 30, SkyFrost.Lerp(Colors.White, 0.5f));
                break;
            case Weather.Fog:
                SkyFog(c, size, o, 1f);
                break;
            case Weather.Heat:
                SkyShimmer(c, size, o, 26, 1f - night);
                break;
            case Weather.Drought:
                SkyShimmer(c, size, o, 22, 1f - night);
                SkyDust(c, size, o, 26);
                break;
            case Weather.YangHeat:
                SkyShimmer(c, size, o, 40, 1.2f);
                break;
            case Weather.QiStorm:
                SkyQiMotes(c, size, o, 44);
                break;
        }

        // A faint haze over desert ground under a clear midday sun.
        if (w == Weather.Clear && Loc.Biome == Biome.Dunes)
            SkyShimmer(c, size, o, 14, 0.6f * (1f - night));

        // Mist that lies in the mist valleys, whatever the sky.
        if (w != Weather.Fog && Loc.Biome == Biome.MistValley)
            SkyFog(c, size, o, 0.5f);

        // The season's own drift: leaves in autumn, petals in spring, if the sky is quiet enough for them.
        bool calm = w is Weather.Clear or Weather.Fog or Weather.Heat or Weather.Drought or Weather.Rain;
        if (calm && season == Season.Autumn)
            SkyDrift(c, size, o, 14, SkyLeaves, true);
        else if (calm && season == Season.Spring)
            SkyDrift(c, size, o, 16, SkyPetals, false);
    }

    /// <summary>Rain: slanting streaks that move with the ground as you walk, and splashes where they land.</summary>
    private void SkyRainfall(Control c, Vector2 size, Vector2 o, int n, float wind, Color col, bool spirit)
    {
        float len = ts * (spirit ? 0.35f : 0.55f), speed = size.Y * (spirit ? 0.9f : 1.7f);
        float span = size.Y + len;
        Vector2 dir = new Vector2(wind, 1f).Normalized() * len;
        for (int i = 0; i < n; i++)
        {
            float v = speed * (0.85f + 0.3f * SkyRand(i, 1));
            float y = SkyWrap(SkyRand(i, 2) * span + time * v + o.Y * 0.5f, span) - len;
            float x = SkyWrap(SkyRand(i, 3) * size.X + o.X + y * wind, size.X);
            var top = new Vector2(x, y);
            c.DrawLine(top, top + dir, col, spirit ? 2f : 1.5f);
            if (spirit && i % 3 == 0)
                c.DrawCircle(top + dir, 1.8f, new Color(Palette.Hex(0xd8fff0), 0.7f));
        }
        // Splashes on the ground.
        int splashes = n / 3;
        for (int i = 0; i < splashes; i++)
        {
            float t = time * 2.4f + SkyRand(i, 4);
            int k = (int)MathF.Floor(t);
            float f = t - k;
            Vector2 p = new(SkyWrap(SkyRand(i * 131 + k, 5) * size.X + o.X, size.X), SkyWrap(SkyRand(i * 131 + k, 6) * size.Y + o.Y, size.Y));
            float r = ts * (0.06f + 0.14f * f);
            c.DrawArc(p, r, MathF.PI, MathF.Tau, 6, new Color(spirit ? SkyJade : SkyRain, 0.45f * (1f - f)), 1f);
        }
    }

    /// <summary>Hail: short white stones, fast, that bounce once where they strike.</summary>
    private void SkyHail(Control c, Vector2 size, Vector2 o, int n)
    {
        Color ice = new(Palette.Hex(0xe8f0f6), 0.75f);
        float speed = size.Y * 2.2f, span = size.Y + ts;
        for (int i = 0; i < n; i++)
        {
            float y = SkyWrap(SkyRand(i, 7) * span + time * speed * (0.9f + 0.2f * SkyRand(i, 8)), span) - ts;
            float x = SkyWrap(SkyRand(i, 9) * size.X + o.X + y * 0.1f, size.X);
            float s = ts * 0.07f;
            c.DrawRect(new Rect2(x - s / 2f, y, s, s * 1.6f), ice);
        }
        for (int i = 0; i < n / 2; i++)
        {
            float t = time * 3f + SkyRand(i, 10);
            int k = (int)MathF.Floor(t);
            float f = t - k;
            Vector2 p = new(SkyWrap(SkyRand(i * 97 + k, 11) * size.X + o.X, size.X), SkyWrap(SkyRand(i * 97 + k, 12) * size.Y + o.Y, size.Y));
            float hop = MathF.Sin(f * MathF.PI) * ts * 0.18f;
            float s = ts * 0.06f;
            c.DrawRect(new Rect2(p + new Vector2(f * ts * 0.2f, -hop), new Vector2(s, s)), new Color(ice, 0.7f * (1f - f)));
        }
    }

    /// <summary>Snow: flakes that drift down, settle on the ground where they fall, and melt away.</summary>
    private void SkySnow(Control c, Vector2 size, Vector2 o, int n, float strength)
    {
        Color flake = new(Palette.Hex(0xf4f6fa), 0.85f * strength);
        float fallSpeed = ts * 1.4f;
        for (int i = 0; i < n; i++)
        {
            float land = SkyRand(i, 13) * size.Y + ts;
            float fall = (land + ts) / (fallSpeed * (0.7f + 0.6f * SkyRand(i, 14)));
            const float Sit = 3f;
            float period = fall + Sit;
            float t = SkyWrap(time + SkyRand(i, 15) * period, period);
            float r = ts * (0.04f + 0.04f * SkyRand(i, 16));
            float bx = SkyRand(i, 17) * size.X + o.X;
            if (t < fall)
            {
                float y = -ts + land * (t / fall);
                float x = SkyWrap(bx + MathF.Sin(time * 1.2f + i * 0.7f) * ts * 0.35f, size.X);
                float appear = MathF.Min(1f, t * 2f);
                c.DrawCircle(new Vector2(x, SkyWrap(y + o.Y, size.Y + ts)), r, new Color(flake, flake.A * appear));
            }
            else
            {
                // Settled: it lies where it landed (on the ground, so it moves with it) and melts.
                float melt = 1f - (t - fall) / Sit;
                float x = SkyWrap(bx + MathF.Sin((time - (t - fall)) * 1.2f + i * 0.7f) * ts * 0.35f, size.X);
                var p = new Vector2(x, SkyWrap(land - ts + o.Y, size.Y + ts));
                c.DrawRect(new Rect2(p - new Vector2(r, r * 0.5f), new Vector2(r * 2f, r)), new Color(flake, flake.A * 0.8f * melt));
            }
        }
    }

    /// <summary>Banks of mist, in the game's pixel strips, drifting slowly across.</summary>
    private void SkyFog(Control c, Vector2 size, Vector2 o, float strength)
    {
        c.DrawRect(new Rect2(Vector2.Zero, size), new Color(SkyMist, 0.13f * strength));
        int bands = 7;
        for (int i = 0; i < bands; i++)
        {
            float wdt = size.X * (0.35f + 0.35f * SkyRand(i, 18));
            float h = ts * (1.2f + 1.6f * SkyRand(i, 19));
            float span = size.X + wdt;
            float x = SkyWrap(SkyRand(i, 20) * span + time * ts * (0.25f + 0.3f * SkyRand(i, 21)) + o.X, span) - wdt;
            float y = SkyWrap(SkyRand(i, 22) * size.Y + o.Y, size.Y + h) - h;
            Color m = new(SkyMist, 0.07f * strength);
            c.DrawRect(new Rect2(x, y + h * 0.3f, wdt, h * 0.4f), m);
            c.DrawRect(new Rect2(x + wdt * 0.1f, y + h * 0.1f, wdt * 0.8f, h * 0.8f), m);
            c.DrawRect(new Rect2(x + wdt * 0.25f, y, wdt * 0.5f, h), m);
        }
    }

    /// <summary>Heat rising off the ground: faint wavering lines that climb and fade.</summary>
    private void SkyShimmer(Control c, Vector2 size, Vector2 o, int n, float strength)
    {
        if (strength <= 0.01f)
            return;
        Color line = new(Palette.Hex(0xffe9b0), 0.10f * strength);
        for (int i = 0; i < n; i++)
        {
            float life = 2.5f + SkyRand(i, 23) * 2f;
            float f = SkyWrap(time / life + SkyRand(i, 24), 1f);
            float x = SkyWrap(SkyRand(i, 25) * size.X + o.X, size.X);
            float y = SkyWrap(SkyRand(i, 26) * size.Y + o.Y, size.Y) - f * ts * 1.5f;
            float wl = ts * (0.6f + 0.6f * SkyRand(i, 27));
            float a = MathF.Sin(f * MathF.PI);
            var col = new Color(line, line.A * a);
            float seg = wl / 3f;
            for (int k = 0; k < 3; k++)
            {
                float y0 = y + MathF.Sin(time * 5f + i + k * 1.6f) * ts * 0.05f;
                float y1 = y + MathF.Sin(time * 5f + i + (k + 1) * 1.6f) * ts * 0.05f;
                c.DrawLine(new Vector2(x + seg * k, y0), new Vector2(x + seg * (k + 1), y1), col, 1.5f);
            }
        }
    }

    /// <summary>Dust on a dry wind.</summary>
    private void SkyDust(Control c, Vector2 size, Vector2 o, int n)
    {
        Color dust = new(Palette.Hex(0xc8a070), 0.45f);
        for (int i = 0; i < n; i++)
        {
            float x = SkyWrap(SkyRand(i, 28) * size.X + time * ts * (1.5f + SkyRand(i, 29)) + o.X, size.X);
            float y = SkyWrap(SkyRand(i, 30) * size.Y + MathF.Sin(time * 0.9f + i) * ts * 0.4f + o.Y, size.Y);
            float s = ts * (0.04f + 0.04f * SkyRand(i, 31));
            c.DrawRect(new Rect2(x, y, s, s), dust);
        }
    }

    /// <summary>A qi storm: motes of wild qi wheeling about.</summary>
    private void SkyQiMotes(Control c, Vector2 size, Vector2 o, int n)
    {
        for (int i = 0; i < n; i++)
        {
            Vector2 centre = new(SkyWrap(SkyRand(i, 32) * size.X + o.X, size.X), SkyWrap(SkyRand(i, 33) * size.Y + o.Y, size.Y));
            float r = ts * (0.6f + 1.4f * SkyRand(i, 34));
            float a = time * (0.8f + SkyRand(i, 35)) * (i % 2 == 0 ? 1f : -1f) + SkyRand(i, 36) * MathF.Tau;
            Vector2 p = centre + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * r;
            Vector2 tail = centre + new Vector2(MathF.Cos(a - 0.35f), MathF.Sin(a - 0.35f) * 0.6f) * r;
            float glow = 0.5f + 0.5f * MathF.Sin(time * 3f + i);
            c.DrawLine(tail, p, new Color(SkyViolet, 0.25f * glow), 2f);
            c.DrawCircle(p, ts * 0.06f, new Color(SkyViolet.Lerp(Colors.White, 0.4f), 0.6f * glow));
        }
    }

    /// <summary>Glints of frost winking on and off.</summary>
    private void SkySparkle(Control c, Vector2 size, Vector2 o, int n, Color col)
    {
        for (int i = 0; i < n; i++)
        {
            float tw = MathF.Sin(time * (1.5f + SkyRand(i, 37) * 2f) + SkyRand(i, 38) * 6.28f);
            if (tw < 0.4f)
                continue;
            Vector2 p = new(SkyWrap(SkyRand(i, 39) * size.X + o.X, size.X), SkyWrap(SkyRand(i, 40) * size.Y + o.Y, size.Y));
            float s = ts * 0.12f * tw;
            var k = new Color(col, 0.8f * tw);
            c.DrawLine(p - new Vector2(s, 0), p + new Vector2(s, 0), k, 1f);
            c.DrawLine(p - new Vector2(0, s), p + new Vector2(0, s), k, 1f);
        }
    }

    /// <summary>Leaves (tumbling) or petals (fluttering), few, drifting down and across on the breeze.</summary>
    private void SkyDrift(Control c, Vector2 size, Vector2 o, int n, Color[] colours, bool leaves)
    {
        for (int i = 0; i < n; i++)
        {
            float life = 7f + SkyRand(i, 50) * 5f;
            float f = SkyWrap(time / life + SkyRand(i, 51), 1f);
            float x = SkyWrap(SkyRand(i, 52) * size.X + f * size.X * 0.35f + MathF.Sin(time * 1.1f + i) * ts * 0.5f + o.X, size.X);
            float y = SkyWrap(SkyRand(i, 53) * size.Y + f * size.Y * 0.5f + o.Y, size.Y);
            float a = MathF.Min(1f, MathF.Min(f, 1f - f) * 6f) * 0.9f;
            Color col = new(colours[i % colours.Length], a);
            float s = ts * (leaves ? 0.13f : 0.08f);
            if (!leaves)
            {
                c.DrawCircle(new Vector2(x, y), s, col);
                continue;
            }
            // A leaf: a little diamond, its width turning as it tumbles.
            float turn = MathF.Sin(time * (2f + SkyRand(i, 54) * 2f) + i);
            float ang = time * 0.8f + i;
            Vector2 along = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * s;
            Vector2 across = new Vector2(-along.Y, along.X) * (0.45f * MathF.Max(0.15f, MathF.Abs(turn)));
            var p = new Vector2(x, y);
            SkyQuad[0] = p + along;
            SkyQuad[1] = p + across;
            SkyQuad[2] = p - along;
            SkyQuad[3] = p - across;
            c.DrawColoredPolygon(SkyQuad, col);
        }
    }

    // --- Flashes -----------------------------------------------------------------------------------

    /// <summary>Lightning in a storm (and the qi storm's violet flicker): now and then, the whole scene lit white.</summary>
    private void SkyFlashes(Control c, Rect2 full, Weather w)
    {
        if (w is not (Weather.Storm or Weather.QiStorm))
            return;
        const float Beat = 4.7f;
        int k = (int)MathF.Floor(time / Beat);
        if (SkyRand(k, 60) > (w == Weather.Storm ? 0.5f : 0.35f))
            return;
        float at = SkyRand(k, 61) * (Beat - 0.6f);
        float dt = time - k * Beat - at;
        if (dt < 0f || dt > 0.6f)
            return;
        float a = 0.42f * MathF.Exp(-dt * 9f) + (dt > 0.13f && dt < 0.2f ? 0.22f : 0f);
        c.DrawRect(full, new Color(w == Weather.Storm ? SkyFlash : SkyViolet, a * (w == Weather.Storm ? 1f : 0.6f)));
    }

    // --- Words -------------------------------------------------------------------------------------

    /// <summary>The sky in a few words, for the line at the foot: "snow falling, deep winter, night".</summary>
    private string SkyWords(World world)
    {
        Weather w = SkyWeather(world);
        Season season = Seasons.Of(world.Date);
        SimPlane plane = SkyPlaneOf(world);
        float phase = SkyPhase(), sun = SkySun(phase, season);
        bool cycles = plane is SimPlane.Mortal or SimPlane.Upper;
        bool dark = cycles && SkyNightOf(sun) > 0.6f;
        string sky = w switch
        {
            Weather.Clear => dark ? "a clear night" : "clear skies",
            Weather.Rain => "rain falling",
            Weather.Storm => "a storm overhead",
            Weather.Snow => "snow falling",
            Weather.Heat => "a heat haze",
            Weather.Fog => "fog lying thick",
            Weather.Hail => "hail rattling down",
            Weather.Drought => "dry, dust on the wind",
            Weather.QiStorm => "a qi storm raging",
            Weather.YangHeat => "a Yang heat wave",
            Weather.YinFrost => "a Yin frost biting",
            Weather.SpiritRain => "spirit rain falling",
            Weather.BloodMoon => "a blood moon",
            _ => Skies.Name(w).ToLowerInvariant(),
        };
        int part = (world.Date.Month - 1) % 3;
        string when = season switch
        {
            Season.Spring => new[] { "early spring", "mid-spring", "late spring" }[part],
            Season.Summer => new[] { "early summer", "high summer", "late summer" }[part],
            Season.Autumn => new[] { "early autumn", "mid-autumn", "late autumn" }[part],
            _ => new[] { "early winter", "deep winter", "late winter" }[part],
        };
        if (!cycles)
            return $"{sky}, {when}";
        string hour = SkyNightOf(sun) > 0.6f ? "night"
            : sun < 0.4f ? (phase < 0.5f ? "dawn" : "dusk")
            : phase < 0.42f ? "morning" : phase < 0.58f ? "midday" : "afternoon";
        return w == Weather.Clear && hour == "night" ? $"{sky}, {when}" : $"{sky}, {when}, {hour}";
    }

    // --- Helpers -----------------------------------------------------------------------------------

    /// <summary>A fixed number in [0, 1) for a particle and a purpose: the same every frame, so nothing is kept.</summary>
    private static float SkyRand(int i, int salt)
    {
        uint h = unchecked((uint)i * 374761393u + (uint)salt * 668265263u + 0x9E3779B9u);
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777216f;
    }

    private static float SkyWrap(float v, float m)
    {
        if (m <= 0f)
            return 0f;
        v %= m;
        return v < 0f ? v + m : v;
    }
}
