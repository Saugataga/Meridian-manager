using Godot;

namespace Wanderer.Core;

/// <summary>
/// Paints the land at any scale. The game's field gives the shape (about 300 cells across a
/// world); everything finer is deterministic noise measured in cells, so a coast or a forest edge
/// keeps its shape as you zoom in, only gaining detail, and a chunk always paints the same.
/// Thread-safe: holds only immutable data.
/// </summary>
internal sealed class TerrainShader
{
    private readonly LandField f;
    private readonly Color[] ground = new Color[13];
    private readonly Color deep, shallow, shore, snow;
    private readonly Color dirt, litter, rockWarm, rockCool, pebble; // close-up ground
    private readonly uint seed;
    private readonly float inv; // 1 / Cell: world units to cells

    // How much relief each terrain has, and how its surface is textured.
    private static readonly float[] Relief = { 0.10f, 0.16f, 1.00f, 0.45f, 0.22f, 0.32f, 0.04f, 0.42f, 0.06f, 0.40f, 0.14f, 0.30f, 0.50f };

    public TerrainShader(LandField field)
    {
        f = field;
        for (int i = 0; i < ground.Length; i++)
            ground[i] = Palette.GroundOf((Ground)i, field.Plane);
        (deep, shallow) = Palette.Waters(field.Plane);
        shore = Palette.Shore(field.Plane);
        snow = Palette.Tone(Palette.Hex(0xc9ccd0), field.Plane);
        dirt = Palette.Tone(Palette.Hex(0x575036), field.Plane);
        litter = Palette.Tone(Palette.Hex(0x4a3f27), field.Plane);
        rockWarm = Palette.Tone(Palette.Hex(0x6a6052), field.Plane);
        rockCool = Palette.Tone(Palette.Hex(0x545a5e), field.Plane);
        pebble = Palette.Tone(Palette.Hex(0x8a8274), field.Plane);
        seed = field.Seed;
        inv = 1f / field.Cell;
    }

    public LandField Field => f;

    /// <summary>
    /// Land height at a point: the game's field with finer coast detail. Positive is land.
    /// <paramref name="fine"/> adds the smallest wiggles, for the closest levels.
    /// </summary>
    public float Height(float x, float y, bool fine)
    {
        float u = x * inv, v = y * inv;
        float h = f.Sample(x, y) + 0.10f * Noise.Fbm(u * 1.1f, v * 1.1f, seed + 3, 4);
        if (fine)
            h += 0.035f * Noise.Fbm(u * 4.3f, v * 4.3f, seed + 7, 3);
        return h;
    }

    /// <summary>A position nudged by noise, so terrain borders wander instead of following the grid.</summary>
    public void Warp(float x, float y, out float wx, out float wy)
    {
        float u = x * inv, v = y * inv;
        wx = x + f.Cell * 0.8f * Noise.Fbm(u * 0.7f + 31.7f, v * 0.7f, seed + 11, 3);
        wy = y + f.Cell * 0.8f * Noise.Fbm(u * 0.7f, v * 0.7f + 57.3f, seed + 13, 3);
    }

    /// <summary>The terrain blend at a point: the four nearest cells' styles and their weights.</summary>
    public void Blend(float x, float y, Span<Ground> styles, Span<float> weights)
    {
        Warp(x, y, out float wx, out float wy);
        f.Corners(wx, wy, out int k, out float fx, out float fy);
        styles[0] = f.Style[k];
        styles[1] = f.Style[k + 1];
        styles[2] = f.Style[k + f.Nx];
        styles[3] = f.Style[k + f.Nx + 1];
        weights[0] = (1 - fx) * (1 - fy);
        weights[1] = fx * (1 - fy);
        weights[2] = (1 - fx) * fy;
        weights[3] = fx * fy;
    }

    /// <summary>The terrain that covers most of a point.</summary>
    public Ground Dominant(float x, float y)
    {
        Span<Ground> s = stackalloc Ground[4];
        Span<float> w = stackalloc float[4];
        Blend(x, y, s, w);
        int best = 0;
        for (int i = 1; i < 4; i++)
        {
            float wi = 0, wb = 0;
            for (int j = 0; j < 4; j++)
            {
                if (s[j] == s[i]) wi += w[j];
                if (s[j] == s[best]) wb += w[j];
            }
            if (wi > wb) best = i;
        }
        return s[best];
    }

    /// <summary>The mountain-range pattern, 0..1: crests near 1. Peaks are placed by it too.</summary>
    public float Ridge(float x, float y, int octaves = 4) => Noise.Ridged(x * inv * 0.33f, y * inv * 0.33f, seed + 17, octaves);

    /// <summary>Relief for shading: mountains are ranges of ridges, hills rolling, plains almost flat.</summary>
    public float ReliefAt(float x, float y, float landHeight, int octaves) => ReliefAt(x, y, landHeight, octaves, out _);

    private float ReliefAt(float x, float y, float landHeight, int octaves, out float amp)
    {
        amp = 0;
        if (landHeight <= 0)
            return 0;
        Span<Ground> s = stackalloc Ground[4];
        Span<float> w = stackalloc float[4];
        Blend(x, y, s, w);
        for (int i = 0; i < 4; i++)
            amp += Relief[(int)s[i]] * w[i];
        float u = x * inv, v = y * inv;
        float rolling = 0.5f + 0.5f * Noise.Fbm(u * 0.8f, v * 0.8f, seed + 47, Math.Min(octaves, 4));
        float r = Ridge(x, y, octaves) * 0.8f + rolling * 0.2f;
        return Math.Clamp(landHeight, 0f, 1f) * 0.5f + amp * r * Math.Clamp(landHeight * 6f, 0f, 1f);
    }

    /// <summary>
    /// How much of a texture of <paramref name="freq"/> features per cell to show at
    /// <paramref name="ppc"/> texture pixels per cell: none until a feature spans a few pixels,
    /// so fine detail fades in as you come closer instead of shimmering.
    /// </summary>
    private static float Fade(float ppc, float freq) => Smooth(2.5f, 6f, ppc / freq);

    /// <summary>
    /// A scatter of small round specks (pebbles, leaves, glints): coverage 0..1 at (u, v) in cells,
    /// <paramref name="freq"/> candidate spots per cell, a share <paramref name="density"/> of them filled.
    /// <paramref name="pick"/> is a per-speck random for colour.
    /// </summary>
    private static float Speck(float u, float v, float freq, float density, float radius, uint seed, out float pick)
    {
        // A turned grid, so the specks never line up with the screen.
        float x = (u * 0.8f - v * 0.6f) * freq, y = (u * 0.6f + v * 0.8f) * freq;
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float h = Noise.Hash(ix, iy, seed);
        pick = 0;
        if (h > density)
            return 0;
        pick = h / density;
        float cx = ix + 0.3f + 0.4f * Noise.Hash(ix, iy, seed + 1), cy = iy + 0.3f + 0.4f * Noise.Hash(ix, iy, seed + 2);
        float r = radius * (0.6f + 0.8f * Noise.Hash(ix, iy, seed + 3));
        float dx = (x - cx) * (0.8f + 0.5f * pick), dy = y - cy; // a little oval
        float d = MathF.Sqrt(dx * dx + dy * dy);
        return 1f - Smooth(r * 0.55f, r, d);
    }

    /// <summary>Thin lines where a smooth noise crosses zero: cracks, twigs, pool rims.</summary>
    private static float Crease(float g, float width)
    {
        float t = Math.Clamp(1f - MathF.Abs(g) / width, 0f, 1f);
        return t * t;
    }

    /// <summary>
    /// Paints a chunk: <paramref name="px"/>×<paramref name="px"/> pixels covering the square at
    /// (<paramref name="x0"/>, <paramref name="y0"/>) of side <paramref name="size"/>, plus one pixel of
    /// border all round (so linear filtering joins chunks without seams). RGBA8, (px+2)² pixels.
    /// </summary>
    public byte[] Paint(float x0, float y0, float size, int px, int detail)
    {
        bool fine = detail >= 2;
        int octaves = detail >= 2 ? 5 : detail == 1 ? 4 : 3;
        float step = size / px;
        float ppc = 1f / (step * inv); // texture pixels per cell
        int n = px + 4; // padded twice: one for the texture border, one for gradients
        var h = new float[n * n];
        var rel = new float[n * n];
        // Small undulations of the ground (lumps, hummocks, boulders), only once they span a few pixels.
        float m1 = fine ? Fade(ppc, 5f) : 0f, m2 = fine ? Fade(ppc, 16f) : 0f;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = x0 + (i - 2 + 0.5f) * step, y = y0 + (j - 2 + 0.5f) * step;
                float hv = Height(x, y, fine);
                h[i + j * n] = hv;
                float rv = ReliefAt(x, y, hv, octaves, out float amp);
                if (m1 > 0 && hv > 0)
                {
                    float u = x * inv, v = y * inv;
                    float bump = m1 * Noise.Gradient(u * 5f, v * 5f, seed + 101);
                    if (m2 > 0)
                        bump += 0.45f * m2 * Noise.Gradient(u * 16f, v * 16f, seed + 103);
                    rv += (0.12f + amp) * 0.011f * bump * Math.Clamp(hv * 8f, 0f, 1f);
                }
                rel[i + j * n] = rv;
            }

        // How far in each texture shows at this scale.
        float f2 = fine ? Fade(ppc, 2.5f) : 0f, f8 = fine ? Fade(ppc, 8f) : 0f, f14 = fine ? Fade(ppc, 14f) : 0f;
        float f24 = fine ? Fade(ppc, 24f) : 0f, f40 = fine ? Fade(ppc, 40f) : 0f, f70 = fine ? Fade(ppc, 70f) : 0f;

        int o = px + 2;
        var pixels = new byte[o * o * 4];
        Span<Ground> s = stackalloc Ground[4];
        Span<float> w = stackalloc float[4];
        // Light from the upper left, as on a painted map.
        const float lx = -0.6f, ly = -0.8f;
        float relScale = 2.2f / (step * inv * 2f); // relief gradient per cell
        for (int j = 0; j < o; j++)
            for (int i = 0; i < o; i++)
            {
                int k = (i + 1) + (j + 1) * n;
                float x = x0 + (i - 1 + 0.5f) * step, y = y0 + (j - 1 + 0.5f) * step;
                float hv = h[k];
                float gx = (h[k + 1] - h[k - 1]) / (2 * step), gy = (h[k + n] - h[k - n]) / (2 * step);
                float grad = MathF.Sqrt(gx * gx + gy * gy) + 1e-6f;
                float dist = hv / grad; // signed distance to the coast, in world units
                float distPx = dist / step;
                float u = x * inv, v = y * inv;
                Color c;
                if (hv > 0)
                {
                    Blend(x, y, s, w);
                    float r = 0, g = 0, b = 0, forest = 0, desert = 0, marsh = 0, mount = 0, snowy = 0, grass = 0, bare = 0;
                    for (int q = 0; q < 4; q++)
                    {
                        Color gc = ground[(int)s[q]];
                        r += gc.R * w[q]; g += gc.G * w[q]; b += gc.B * w[q];
                        switch (s[q])
                        {
                            case Ground.Forest: forest += w[q]; break;
                            case Ground.Desert: desert += w[q]; break;
                            case Ground.Marsh: case Ground.Lake: marsh += w[q]; break;
                            case Ground.Mountain: mount += w[q]; break;
                            case Ground.Snow: snowy += w[q]; break;
                            case Ground.Grass: case Ground.Hills: case Ground.Isle: grass += w[q]; break;
                            default: bare += w[q]; break;
                        }
                    }
                    c = new Color(r, g, b);

                    // Hill shading from the relief.
                    float rx = (rel[k + 1] - rel[k - 1]) * relScale, ry = (rel[k + n] - rel[k - n]) * relScale;
                    float shade = Math.Clamp(-(rx * lx + ry * ly), -1f, 1f);
                    float slope = MathF.Sqrt(rx * rx + ry * ry);

                    // Broad mottling, as the game paints it, then finer grain with the detail level.
                    float n1 = Noise.Value(u * 0.9f, v * 0.9f, seed + 5) * 2 - 1;
                    float lum = 1f + 0.09f * n1 + 0.07f * Math.Clamp(hv, 0f, 1f);
                    if (detail >= 1)
                        lum += 0.05f * (Noise.Value(u * 6f, v * 6f, seed + 19) * 2 - 1);
                    if (detail >= 2)
                        lum += 0.03f * (Noise.Value(u * 22f, v * 22f, seed + 23) * 2 - 1) + 0.022f * f40 * Noise.Gradient(u * 38f, v * 38f, seed + 29);

                    // Forest: woods in clumps (the same clumps the trees stand in), glades between.
                    float clump = 0;
                    if (forest > 0.05f)
                    {
                        clump = Smooth(0.38f, 0.68f, Noise.Value(u * 1.6f, v * 1.6f, seed + 1014));
                        c = c.Lerp(ground[(int)Ground.Grass] * 1.08f, forest * (1 - clump) * 0.55f);
                        if (detail >= 1)
                            lum -= forest * clump * 0.16f * Smooth(0.45f, 0.75f, Noise.Value(u * 7f, v * 7f, seed + 29));
                    }
                    // Meadows: soft patches of lighter grass.
                    if (grass > 0.05f && detail >= 1)
                        lum += grass * 0.06f * Smooth(0.55f, 0.85f, Noise.Value(u * 3.1f, v * 3.1f, seed + 31));
                    // Dunes: long ripples bent by the wind.
                    float duneWarp = 0;
                    if (desert > 0.05f)
                    {
                        duneWarp = Noise.Fbm(u * 0.8f, v * 0.8f, seed + 37, 2);
                        float ripple = MathF.Sin(u * 5.5f + v * 2.0f + 3.5f * duneWarp);
                        lum += desert * 0.08f * ripple;
                    }

                    lum += 0.16f * shade;

                    // Close up: the ground itself, in brush marks fine enough to stay crisp.
                    if (fine)
                    {
                        // Meadow (and the glades of a forest): sun-dried and lush patches, bare earth, blades, pebbles.
                        float gw = grass + forest * (1 - clump) * 0.6f;
                        if (gw > 0.05f)
                        {
                            float pt = Noise.Value(u * 2.3f, v * 2.3f, seed + 71);
                            c = c.Lerp(new Color(c.R * 1.1f, c.G * 1.05f, c.B * 0.86f), gw * f2 * 0.55f * Smooth(0.56f, 0.8f, pt));
                            lum -= gw * f2 * 0.05f * Smooth(0.42f, 0.18f, pt);
                            float earth = f8 * Smooth(0.73f, 0.82f, Noise.Value(u * 3.7f + 13.1f, v * 3.7f, seed + 77));
                            if (earth > 0)
                                c = c.Lerp(dirt, gw * earth * 0.65f);
                            float tilt = u + 0.22f * v + 0.08f * n1;
                            float bl = 0;
                            if (f24 > 0)
                            {
                                float s1 = Noise.Gradient(tilt * 26f, v * 7f, seed + 73);
                                bl += f24 * (0.05f * Smooth(0.3f, 0.8f, s1) - 0.065f * Smooth(0.3f, 0.8f, -s1));
                            }
                            if (f70 > 0)
                            {
                                float s2 = Noise.Gradient(tilt * 80f, v * 21f, seed + 79);
                                bl += f70 * (0.06f * Smooth(0.25f, 0.7f, s2) - 0.08f * Smooth(0.25f, 0.7f, -s2));
                            }
                            lum += gw * bl * (1 - earth * 0.8f);
                            if (f40 > 0)
                                Pebbles(ref c, ref lum, u, v, 30f, 0.015f + 0.3f * earth, gw * f40, seed + 81);
                        }

                        // Forest floor: darker, damp and dry leaf litter, fallen leaves and twigs.
                        float fw = forest * (0.4f + 0.6f * clump);
                        if (fw > 0.05f)
                        {
                            lum -= fw * 0.05f;
                            float lt = Noise.Value(u * 9f, v * 9f, seed + 83);
                            c = c.Lerp(litter, fw * f14 * 0.4f * Smooth(0.45f, 0.85f, lt));
                            if (f40 > 0)
                            {
                                float leaf = Speck(u, v, 42f, 0.3f, 0.32f, seed + 85, out float pick) * f40 * fw * 0.8f;
                                if (leaf > 0)
                                    c = c.Lerp(pick < 0.45f ? litter.Lightened(0.22f) : pick < 0.8f ? litter.Darkened(0.25f) : ground[(int)Ground.Forest].Darkened(0.3f), leaf * 0.7f);
                                float tw = Crease(Noise.Gradient(u * 30f, v * 30f, seed + 87), 0.07f);
                                lum -= fw * f40 * 0.14f * tw * Smooth(0.5f, 0.7f, lt);
                            }
                        }

                        // Rock: tones of the stone, strata across the slopes, cracks and scree.
                        float mw = mount + bare * 0.5f + snowy * 0.4f;
                        if (mw > 0.05f)
                        {
                            float tone = Noise.Gradient(u * 3.2f, v * 3.2f, seed + 88);
                            c = c.Lerp(tone > 0 ? rockWarm : rockCool, mw * f2 * 0.3f * MathF.Abs(tone));
                            float warp = Noise.Gradient(u * 1.3f, v * 1.3f, seed + 89);
                            float band = v * 0.92f + u * 0.38f + warp * 0.22f;
                            float outcrop = Smooth(0.25f, 0.5f, Noise.Value(u * 1.9f, v * 1.9f, seed + 91)) * Smooth(0.08f, 0.45f, slope);
                            // Beds of stone: broken dark seams with a lit ledge above each, like brush strokes.
                            float along = u * 0.92f - v * 0.38f;
                            float dash = Smooth(0.45f, 0.62f, Noise.Value(along * 5.5f, band * 10f, seed + 92));
                            float c1 = MathF.Cos(band * 5f * MathF.Tau); c1 *= c1; c1 *= c1; c1 *= c1;
                            float c3 = MathF.Cos(band * 5f * MathF.Tau - 0.7f); c3 *= c3; c3 *= c3; c3 *= c3;
                            float strata = Fade(ppc, 11f) * c1 * 0.22f;
                            if (f24 > 0)
                            {
                                float c2 = MathF.Cos(band * 17f * MathF.Tau + warp * 2f); c2 *= c2; c2 *= c2; c2 *= c2;
                                strata += f24 * 0.06f * c2 * (1 - dash);
                            }
                            lum -= mw * outcrop * (dash * 0.85f + 0.15f) * strata * (1.1f - 0.4f * shade);
                            lum += mw * outcrop * dash * f8 * 0.11f * c3 * Math.Max(shade + 0.4f, 0.2f);
                            if (f14 > 0)
                                lum -= mw * f14 * 0.12f * Crease(Noise.Gradient(along * 9f, band * 18f, seed + 93), 0.05f) * (0.4f + 0.6f * outcrop);
                            if (f40 > 0)
                            {
                                lum += mw * f40 * 0.045f * Noise.Gradient(u * 40f, v * 40f, seed + 94);
                                Pebbles(ref c, ref lum, u, v, 26f, 0.03f + 0.07f * (1 - outcrop), mw * f40, seed + 95);
                            }
                        }

                        // Sand: wind ripples, a gentle windward slope and a dark slip face, and grains.
                        if (desert > 0.05f && f24 > 0)
                        {
                            float calm = Smooth(0.25f, 0.55f, Noise.Value(u * 2.4f, v * 2.4f, seed + 96));
                            float ph = (u * 0.94f + v * 0.34f) + 0.22f * duneWarp + 0.05f * Noise.Gradient(u * 3f, v * 3f, seed + 97);
                            float p1 = ph * 13f; p1 -= MathF.Floor(p1);
                            float prof = p1 < 0.78f ? p1 / 0.78f : (1 - p1) / 0.22f;
                            float rip = Fade(ppc, 13f) * (0.16f * (prof - 0.5f) - (p1 > 0.78f ? 0.06f : 0f));
                            if (f70 > 0)
                            {
                                float p2 = ph * 38f + 0.5f * duneWarp + 0.3f * Noise.Gradient(u * 6f, v * 6f, seed + 100); p2 -= MathF.Floor(p2);
                                rip += Fade(ppc, 55f) * 0.035f * (1 - calm * 0.5f) * (p2 < 0.75f ? p2 / 0.75f - 0.5f : (1 - p2) / 0.25f - 0.5f);
                                lum += desert * f70 * 0.035f * Noise.Gradient(u * 110f, v * 110f, seed + 98);
                            }
                            lum += desert * calm * rip;
                            if (f40 > 0)
                                Pebbles(ref c, ref lum, u, v, 22f, 0.025f, desert * f40, seed + 99);
                        }
                    }
                    c = new Color(c.R * lum, c.G * lum, c.B * lum);

                    // Snow: broad drifts on the highlands, only the very top crests of mountains.
                    float snowAmt = 0;
                    if (snowy > 0.05f)
                    {
                        float drift = Smooth(0.42f, 0.72f, Noise.Value(u * 0.45f, v * 0.45f, seed + 53) * 0.75f + Noise.Value(u * 2.2f, v * 2.2f, seed + 59) * 0.25f);
                        snowAmt = snowy * drift * 0.75f;
                        c = c.Lerp(snow * (0.92f + 0.12f * Math.Clamp(shade, -1f, 1f)), snowAmt);
                    }
                    if (mount > 0.05f)
                    {
                        float crest = Ridge(x, y, 3);
                        float cap = mount * Smooth(0.86f, 0.96f, crest) * 0.8f;
                        c = c.Lerp(snow * (0.9f + 0.15f * Math.Clamp(shade, -1f, 1f)), cap);
                        snowAmt += cap;
                    }
                    // Close up, snow lies in wind-carved drifts, blue in their hollows, with the odd glint.
                    if (fine && snowAmt > 0.05f)
                    {
                        float sa = Math.Min(snowAmt * 1.3f, 1f);
                        float dg = Noise.Gradient(u * 2.6f + 0.3f * v, v * 8f, seed + 61);
                        float sl = 1f + sa * f8 * 0.09f * dg;
                        if (f40 > 0)
                            sl += sa * f40 * 0.045f * Noise.Gradient(u * 11f, v * 38f, seed + 63);
                        c = new Color(c.R * sl, c.G * sl, c.B * sl);
                        float cold = Math.Clamp(-shade * 1.2f - dg * 0.3f * f8, 0f, 1f) + f14 * 0.5f * Crease(dg - 0.35f, 0.07f);
                        c = c.Lerp(new Color(c.R * 0.84f, c.G * 0.9f, c.B * 1.02f), sa * cold * 0.6f);
                        if (f70 > 0)
                        {
                            float gl = Speck(u, v, 64f, 0.07f, 0.16f, seed + 65, out _);
                            if (gl > 0)
                                c = c.Lerp(new Color(0.93f, 0.94f, 0.95f), sa * gl * f70 * 0.55f);
                        }
                    }

                    // Pools among the reeds.
                    if (marsh > 0.1f && detail >= 1)
                    {
                        float pool = Noise.Value(u * 4.5f, v * 4.5f, seed + 41);
                        if (fine)
                        {
                            // Reeds in tufts on the wet ground, then the pool with a dark rim and a pale sheen.
                            float tilt = u + 0.15f * v;
                            float rd = Noise.Gradient(tilt * 34f, v * 6f, seed + 67);
                            float tuft = Smooth(0.45f, 0.65f, Noise.Value(u * 8f, v * 8f, seed + 69));
                            float rl = marsh * f24 * tuft * (0.09f * Smooth(0.3f, 0.8f, rd) - 0.11f * Smooth(0.3f, 0.8f, -rd));
                            c = new Color(c.R * (1 + rl), c.G * (1 + rl), c.B * (1 + rl));
                        }
                        float inPool = Smooth(0.66f, 0.72f, pool);
                        Color water = shallow.Lightened(0.08f);
                        if (fine)
                            water = water.Lightened(0.06f * f24 * Smooth(0.5f, 0.85f, Noise.Value(u * 3f, v * 14f, seed + 43)));
                        c = c.Lerp(water, marsh * inPool * 0.85f);
                        if (fine)
                            c = c.Lerp(Palette.Ink, marsh * f8 * 0.35f * Crease(pool - 0.69f, 0.012f));
                    }

                    // The shore: sand, then the game's shore tint toward the waterline.
                    if (hv < 0.07f)
                    {
                        float sandy = (1f - hv / 0.07f) * 0.35f;
                        if (fine)
                            sandy *= 1f + 0.25f * f40 * Noise.Gradient(u * 45f, v * 45f, seed + 49);
                        c = c.Lerp(shore, sandy);
                    }
                    // An ink line along the coast, about a pixel wide at every zoom.
                    c = c.Lerp(Palette.Ink, 0.55f * (1f - Smooth(0.6f, 1.6f, MathF.Abs(distPx))));
                }
                else
                {
                    float dp = f.DeepAt(x, y);
                    float t = Math.Clamp(-hv / 1.4f + 0.5f * dp, 0f, 1f);
                    float n1 = Noise.Value(u * 0.9f, v * 0.9f, seed + 5) * 2 - 1;
                    c = shallow.Lerp(deep, MathF.Sqrt(t)).Lightened(0.04f * n1 * (1 - t));
                    if (dp > 0)
                        c = c.Darkened(0.3f * dp * t);
                    // Ripples on the water, finer as you come closer.
                    if (detail >= 1)
                    {
                        float wave = Noise.Value(u * 2.5f, v * 8f, seed + 43);
                        c = c.Lightened(0.06f * (1 - t) * Smooth(0.62f, 0.8f, wave));
                    }
                    // Surf: a pale band just off the coast, then the ink line.
                    c = c.Lerp(shore.Lightened(0.25f), 0.35f * (1f - Smooth(0.5f, 3.5f, -distPx)) * Smooth(-0.2f, 0f, -dist));
                    c = c.Lerp(Palette.Ink, 0.55f * (1f - Smooth(0.6f, 1.6f, MathF.Abs(distPx))));
                    // Toward the edge of the field the sea settles to the plain deep colour the backdrop uses.
                    float edge = f.EdgeFade(x, y);
                    if (edge < 1f)
                        c = deep.Lerp(c, edge * edge * (3 - 2 * edge));
                }

                int p = (i + j * o) * 4;
                pixels[p] = (byte)Math.Clamp(c.R * 255f, 0f, 255f);
                pixels[p + 1] = (byte)Math.Clamp(c.G * 255f, 0f, 255f);
                pixels[p + 2] = (byte)Math.Clamp(c.B * 255f, 0f, 255f);
                pixels[p + 3] = 255;
            }
        return pixels;
    }

    /// <summary>Small stones: a pale top, an inked shadow to the lower right where they sit.</summary>
    private void Pebbles(ref Color c, ref float lum, float u, float v, float freq, float density, float amount, uint sd)
    {
        if (amount <= 0.01f)
            return;
        float off = 0.1f / freq;
        float sh = Speck(u - off, v - off, freq, density, 0.2f, sd, out _);
        float st = Speck(u, v, freq, density, 0.2f, sd, out float pick);
        float shadowOnly = Math.Max(sh - st, 0f);
        lum -= amount * shadowOnly * 0.22f;
        if (st > 0)
            c = c.Lerp(pick < 0.5f ? pebble : pebble.Darkened(0.25f), amount * st * 0.55f);
    }

    private static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3 - 2 * t);
    }
}
