// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
//
// Erosion filter: a C# port of Rune Skovbo Johansen's "Advanced Terrain Erosion Filter"
// (Phacelle noise + slope-aligned gully octaves), released by its author under MPL-2.0.
//   Blog:      https://blog.runevision.com/2026/03/fast-and-gorgeous-erosion-filter.html
//   Shadertoy: https://www.shadertoy.com/view/wXcfWn
//   Ported via the Rust/WGSL port bevy_erosion_filter (MPL-2.0),
//              https://github.com/korbindeman/bevy_erosion_filter  (src/cpu.rs)
// Upstream copyright:   Copyright 2025 Rune Skovbo Johansen
// Technique lineage:    Copyright 2023 Fewes ("Terrain Erosion Noise", shadertoy.com/view/7ljcRW),
//                       Copyright 2020 Clay John ("Eroded Terrain Noise", shadertoy.com/view/MtGcWh)
//
// Changes in this port: works on a world-anchored heightmap in metres (slope by central differences),
// an integer hash keyed on world cell + seed replaces IQ's float hash (which breaks down far from the
// origin), heights are normalised per vertex so the filter sees the same "assumed slope" on 20 m hills
// and on 450 m peaks, and the output is an offset that is zero on flat ground.
// This file stays under MPL-2.0; the rest of the mod is not affected.

using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Wanderer.View3D;

/// <summary>
/// Analytic erosion: carves branching gullies and leaves spurs on slopes, without a simulation.
/// Every noise value is a function of world position and seed, so independently generated regions agree.
/// </summary>
internal static class ErosionFilter
{
    // Upstream defaults (ErosionFilterParams::default, matching the Shadertoy).
    private const float Strength = 0.22f;
    private const float GullyWeight = 0.5f;
    private const float Detail = 1.5f;
    private const float RoundRidge = 0.1f, RoundCrease = 0.0f, RoundInput = 0.1f, RoundOctaveMul = 2.0f;
    private const float OnsetInput = 1.25f, OnsetOctave = 1.25f;
    private const float AssumedSlope = 0.7f, AssumedSlopeBlend = 1.0f;
    private const float CellScale = 0.7f;
    private const float Normalization = 0.5f;
    private const float Lacunarity = 2.0f;
    private const float Gain = 0.5f;

    // Port-specific tuning.
    /// <summary>Local mean slope is normalised to this before filtering (the filter's own "typical" slope).</summary>
    private const float RefSlope = 0.8f;
    /// <summary>Largest height magnification: below RefSlope / KMax the ground counts as plain and stays calm.</summary>
    private const float KMax = 6f;
    private const float KMin = 0.5f;
    /// <summary>Pushes the gully pattern down on slopes so it mostly cuts (gullies) rather than builds (spurs stay near the old surface).</summary>
    private const float CarveBias = 0.6f;
    /// <summary>Overall depth scale applied in metres after normalisation (keeps new slopes near the old ones).</summary>
    private const float DepthScale = 0.6f;
    /// <summary>Box radius (vertices) of the smoothing applied before taking the slope.</summary>
    private const int GradSmooth = 2;
    /// <summary>The carved slope may reach max(SlopeGrowth * old, old + SlopeAdd); beyond that the offset is scaled down.</summary>
    private const float SlopeGrowth = 1.35f, SlopeAdd = 0.08f;
    /// <summary>Box radius (vertices) for smoothing the limiter's scale factor.</summary>
    private const int LimitBlur = 2;
    private const int LimitPasses = 2;
    /// <summary>Strength fades in over this many metres above sea level, so coasts keep their shape.</summary>
    private const float ShoreFadeM = 12f;

    private const float Tau = MathF.PI * 2f;

    /// <summary>
    /// The neighbourhood radius in vertices that Apply reads around each vertex (slope smoothing, mean slope and
    /// height, slope limiter).
    /// For bit-for-bit seams, run Apply on a heightmap that extends this many vertices past the region on
    /// every side (the "apron") and keep only the inner part. Without an apron the outermost ~R vertices use
    /// clamped edge data and can differ from the neighbouring region by up to a few metres.
    /// </summary>
    public static int RequiredApron(float cellM, float scaleM = 220f) =>
        BlurRadius(cellM, scaleM, int.MaxValue) + GradSmooth + 1 + LimitPasses * (1 + 2 * LimitBlur) + 1;

    private static int BlurRadius(float cellM, float scaleM, int n) =>
        Math.Clamp((int)MathF.Round(0.5f * scaleM / cellM), 2, Math.Max(2, n / 4));

    /// <summary>Carves gullies and spurs into h in place. strength: per-vertex 0..1 (null = 1), so flat valleys/pads can be spared.</summary>
    /// <param name="h">n x n heights in metres, row-major (i + j*n).</param>
    /// <param name="cellM">Vertex spacing in metres.</param>
    /// <param name="x0">World x (metres) of vertex (0,0).</param>
    /// <param name="z0">World z (metres) of vertex (0,0).</param>
    /// <param name="strength">Per-vertex multiplier 0..1, or null for 1 everywhere.</param>
    /// <param name="seed">World seed; the same seed gives the same gullies everywhere.</param>
    /// <param name="scaleM">Wavelength in metres of the largest gully octave (gully + spur pair). Each octave halves it.</param>
    /// <param name="depthM">0 = depth follows the local mean slope (calm plains, deep cuts on peaks).
    /// &gt; 0 = fixed: the largest octave swings about this many metres either way wherever the slope is steep enough;
    /// with the finer octaves and the carving bias the deepest cuts reach about 3x this (the slope limiter still applies).</param>
    /// <param name="octaves">Number of octaves; those finer than the mesh can show (gully width &lt; 25 m) are skipped.</param>
    public static void Apply(float[] h, int n, float cellM, float x0, float z0, float[]? strength, uint seed,
                             float scaleM = 220f, float depthM = 0f, int octaves = 3)
        => ApplyCore(h, n, cellM, x0, z0, strength, seed, scaleM, depthM, octaves, -1);

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void ApplyCore(float[] h, int n, float cellM, float x0, float z0, float[]? strength, uint seed,
                                  float scaleM, float depthM, int octaves, int maxThreads)
    {
        if (n < 3 || h.Length < n * n || cellM <= 0f || scaleM <= 0f) return;
        if (strength != null && strength.Length < n * n) strength = null;
        var po = new ParallelOptions { MaxDegreeOfParallelism = maxThreads };

        // Octaves the mesh can carry: gully (half wavelength) at least 25 m and at least two cells wide.
        float minWave = MathF.Max(50f, 4f * cellM);
        int oct = 0;
        for (float wl = scaleM; oct < octaves && wl >= minWave; wl *= 1f / Lacunarity) oct++;
        if (oct == 0) return;

        int nn = n * n;

        // 1. Slope by central differences (one-sided at the edges) of a lightly smoothed copy, so kinks
        //    (a cone tip, the foot of a cliff) do not flip the slope masks between neighbouring vertices.
        float[] hs = BoxBlur(h, n, GradSmooth, po);
        var gx = new float[nn];
        var gz = new float[nn];
        var sl = new float[nn];
        Parallel.For(0, n, po, j => GradientRow(hs, n, j, cellM, gx, gz, sl));

        // 2. Local mean slope (sets the depth) and local mean height (sets the fade target: -1 valley, +1 peak).
        int r = BlurRadius(cellM, scaleM, n);
        var job = new FilterJob
        {
            H = h, N = n, CellM = cellM, X0 = x0, Z0 = z0, Strength = strength, Seed = seed, ScaleM = scaleM,
            Octaves = oct, Gx = gx, Gz = gz,
            SlopeMean = BoxBlur(sl, n, r, po),
            HMean = BoxBlur(h, n, r, po),
            ReliefSpan = 0.5f * r * cellM,
            FixedK = depthM > 0f ? Strength * scaleM * GullyWeight * DepthScale / depthM : 0f,
            BaseFreq = 1f / (scaleM * CellScale),
            Out = new float[nn],
        };

        // 3. The filter, per vertex.
        Parallel.For(0, n, po, job.Row);

        // 4. Slope limiter: where the carved surface would be much steeper than the input, scale the offset down
        //    (smoothly, so the limit itself draws no lines).
        float[] outD = job.Out;
        var dgx = new float[nn];
        var dgz = new float[nn];
        var f = new float[nn];
        var m = new float[nn];
        Parallel.For(0, n, po, j => GradientRow(h, n, j, cellM, gx, gz, sl));
        for (int pass = 0; pass < LimitPasses; pass++)
        {
            Parallel.For(0, n, po, j =>
            {
                GradientRow(outD, n, j, cellM, dgx, dgz, null);
                LimitRow(n, j, gx, gz, sl, dgx, dgz, f);
            });
            Parallel.For(0, n, po, j => MinRow(f, n, j, LimitBlur, m));
            float[] fs = BoxBlur(m, n, LimitBlur, po);
            for (int k = 0; k < nn; k++) outD[k] *= fs[k];
        }

        for (int k = 0; k < nn; k++) h[k] += outD[k];
    }

    private sealed class FilterJob
    {
        public float[] H = [], Gx = [], Gz = [], SlopeMean = [], HMean = [], Out = [];
        public float[]? Strength;
        public int N, Octaves;
        public float CellM, X0, Z0, ScaleM, ReliefSpan, FixedK, BaseFreq;
        public uint Seed;

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public void Row(int j)
        {
            int n = N;
            double wz = Z0 + (double)j * CellM;
            var cache = new CellCache(Octaves);
            for (int i = 0; i < n; i++)
            {
                int k = j * n + i;
                float hk0 = H[k];
                float mul = Strength == null ? 1f : Math.Clamp(Strength[k], 0f, 1f);
                mul *= SmoothStep(0f, ShoreFadeM, hk0);
                if (mul <= 0f) continue;

                float sm = SlopeMean[k];
                float kk = FixedK > 0f ? FixedK : Math.Clamp(RefSlope / MathF.Max(sm, 1e-4f), KMin, KMax);
                float fade = Math.Clamp((hk0 - HMean[k]) / (sm * ReliefSpan + 1f), -1f, 1f);
                double wx = X0 + (double)i * CellM;

                float dh = Filter(wx, wz, Gx[k] * kk, Gz[k] * kk, fade, mul, ScaleM, BaseFreq, Octaves, Seed, cache);
                Out[k] = dh / kk * DepthScale;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void GradientRow(float[] h, int n, int j, float cellM, float[] gx, float[] gz, float[]? sl)
    {
        float inv2c = 0.5f / cellM, invC = 1f / cellM;
        int row = j * n;
        for (int i = 0; i < n; i++)
        {
            int k = row + i;
            float dx = i == 0 ? (h[k + 1] - h[k]) * invC : i == n - 1 ? (h[k] - h[k - 1]) * invC : (h[k + 1] - h[k - 1]) * inv2c;
            float dz = j == 0 ? (h[k + n] - h[k]) * invC : j == n - 1 ? (h[k] - h[k - n]) * invC : (h[k + n] - h[k - n]) * inv2c;
            gx[k] = dx; gz[k] = dz;
            if (sl != null) sl[k] = MathF.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>Per vertex, the largest fraction t of the offset's slope b that keeps |a + t b| within the allowance.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void LimitRow(int n, int j, float[] gx, float[] gz, float[] sl, float[] dgx, float[] dgz, float[] f)
    {
        for (int i = 0; i < n; i++)
        {
            int k = j * n + i;
            float ax = gx[k], az = gz[k], bx = dgx[k], bz = dgz[k];
            float allowed = MathF.Max(SlopeGrowth * sl[k], sl[k] + SlopeAdd);
            float nx = ax + bx, nz = az + bz;
            if (nx * nx + nz * nz <= allowed * allowed) { f[k] = 1f; continue; }
            float qa = bx * bx + bz * bz, qb = 2f * (ax * bx + az * bz), qc = ax * ax + az * az - allowed * allowed;
            float disc = qb * qb - 4f * qa * qc;
            f[k] = qa > 1e-12f && disc >= 0f ? Clamp01((-qb + MathF.Sqrt(disc)) / (2f * qa)) : 0f;
        }
    }

    /// <summary>Square minimum of radius r (so the following blur of the same radius never rises above what a steep vertex needs).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void MinRow(float[] f, int n, int j, int r, float[] m)
    {
        for (int i = 0; i < n; i++)
        {
            float v = 1f;
            for (int b = Math.Max(j - r, 0); b <= Math.Min(j + r, n - 1); b++)
                for (int a = Math.Max(i - r, 0); a <= Math.Min(i + r, n - 1); a++) v = MathF.Min(v, f[a + b * n]);
            m[i + j * n] = v;
        }
    }

    /// <summary>
    /// One evaluation of the upstream erosion_filter, in normalised height units (slope sx, sz is dimensionless,
    /// horizontal units are metres). Returns the height offset, already re-centred so flat ground gets zero.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static float Filter(double px, double pz, float sx, float sz, float fadeIn, float mul,
                                float scale, float baseFreq, int octaves, uint seed, CellCache cache)
    {
        float strength = Strength * scale * mul;
        float fade = fadeIn;
        double freq = baseFreq;
        float slopeLen = MathF.Max(MathF.Sqrt(sx * sx + sz * sz), 1e-10f);
        float magnitude = 0f, roundingMult = 1f, dh = 0f;

        float roundingForInput = Mix(RoundCrease, RoundRidge, Clamp01(fade + 0.5f)) * RoundInput;
        float combiMask = EaseOut(SmoothStart(slopeLen * OnsetInput, roundingForInput * OnsetInput));
        float mask0 = combiMask;

        // Gully direction starts from the input slope pushed toward the assumed slope magnitude.
        float gsx = Mix(sx, sx / slopeLen * AssumedSlope, AssumedSlopeBlend);
        float gsz = Mix(sz, sz / slopeLen * AssumedSlope, AssumedSlopeBlend);

        for (int o = 0; o < octaves; o++)
        {
            float gl = MathF.Sqrt(gsx * gsx + gsz * gsz);
            float ndx = gl > 1e-10f ? gsx / gl : gsx, ndz = gl > 1e-10f ? gsz / gl : gsz;
            Phacelle(px * freq, pz * freq, ndx, ndz, CellScale, 0.25f, Normalization,
                     seed + (uint)o * 0x632BE5ABu, cache, o, out float cosW, out float sinW, out float sdx, out float sdz);

            float pzwx = sdx * (float)-freq, pzwz = sdz * (float)-freq;
            float sloping = MathF.Abs(sinW);
            float sg = sinW > 0f ? 1f : sinW < 0f ? -1f : 0f;
            gsx += sg * pzwx * strength * GullyWeight;
            gsz += sg * pzwz * strength * GullyWeight;

            float faded = Mix(fade, cosW * GullyWeight, combiMask);
            dh += faded * strength;
            magnitude += strength;
            fade = faded;

            float roundingForOctave = Mix(RoundCrease, RoundRidge, Clamp01(cosW + 0.5f)) * roundingMult;
            float newMask = EaseOut(SmoothStart(sloping * OnsetOctave, roundingForOctave * OnsetOctave));
            combiMask = PowInv(combiMask, Detail) * newMask;

            strength *= Gain;
            freq *= Lacunarity;
            roundingMult *= RoundOctaveMul;
        }

        // Upstream adds fade*magnitude where the mask is off (flat ground); remove it so plains keep their height,
        // and push the slope pattern down so it mostly carves.
        return dh - fadeIn * magnitude * (1f - mask0) - CarveBias * GullyWeight * magnitude * mask0;
    }

    /// <summary>
    /// Rune Skovbo Johansen's Phacelle noise: per-cell cosine stripes running along dir, blended with a
    /// Gaussian-like kernel over the 4x4 nearest jittered cell points. Outputs the normalised (cos, sin) wave and
    /// the side direction pre-multiplied by freq*Tau (so sin * side gives the cosine's derivative in cell space).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Phacelle(double px, double pz, float dirX, float dirZ, float freq, float offsetCycles,
                                 float normalization, uint seed, CellCache cache, int slot, out float cosW, out float sinW, out float sideX, out float sideZ)
    {
        sideX = -dirZ * freq * Tau;
        sideZ = dirX * freq * Tau;
        float offset = offsetCycles * Tau;

        double fx = Math.Floor(px), fz = Math.Floor(pz);
        long ix = (long)fx, iz = (long)fz;
        float frx = (float)(px - fx), frz = (float)(pz - fz);

        // The 16 jittered cell points only change when the cell does; neighbouring vertices share them.
        int baseIdx = slot * 32;
        float[] pts = cache.Pts;
        if (cache.Ix[slot] != ix || cache.Iz[slot] != iz)
        {
            cache.Ix[slot] = ix; cache.Iz[slot] = iz;
            int q = baseIdx;
            for (int b = -1; b <= 2; b++)
                for (int a = -1; a <= 2; a++)
                {
                    Hash2(ix + a, iz + b, seed, out float hx, out float hz);
                    pts[q++] = a + hx * 0.5f;
                    pts[q++] = b + hz * 0.5f;
                }
        }

        float pc = 0f, ps = 0f, wsum = 0f;
        for (int q = baseIdx; q < baseIdx + 32; q += 2)
        {
            float vx = frx - pts[q];
            float vz = frz - pts[q + 1];
            float d2 = vx * vx + vz * vz;
            if (d2 >= 2.2499f) continue; // exp(-2 d2) - 0.01111 <= 0 beyond here
            float w = MathF.Exp(-2f * d2) - 0.01111f;
            if (w <= 0f) continue;
            wsum += w;
            FastSinCos(vx * sideX + vz * sideZ + offset, out float s, out float c);
            pc += c * w;
            ps += s * w;
        }

        if (wsum <= 0f) { cosW = 0f; sinW = 0f; return; }
        pc /= wsum; ps /= wsum;
        float mag = MathF.Max(1f - normalization, MathF.Sqrt(pc * pc + ps * ps));
        cosW = pc / mag;
        sinW = ps / mag;
    }

    /// <summary>Per-row cache of each octave's 4x4 jittered cell points (cell-space offsets from the vertex's cell).</summary>
    private sealed class CellCache
    {
        public readonly long[] Ix, Iz;
        public readonly float[] Pts;
        public CellCache(int octaves)
        {
            Ix = new long[octaves]; Iz = new long[octaves]; Pts = new float[octaves * 32];
            Array.Fill(Ix, long.MinValue);
        }
    }

    /// <summary>Integer hash of a world cell and seed to two values in [-1, 1] (replaces IQ's float hash2).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Hash2(long x, long z, uint seed, out float hx, out float hz)
    {
        uint hsh = unchecked((uint)x * 0x9E3779B1u + (uint)(x >> 32) * 0x7FEB352Du + (uint)z * 0x85EBCA77u
                             + (uint)(z >> 32) * 0x846CA68Bu + seed * 0xC2B2AE3Du);
        hsh = Mix32(hsh);
        uint h2 = Mix32(hsh ^ 0x68E31DA4u);
        hx = (hsh >> 8) * (2f / 16777215f) - 1f;
        hz = (h2 >> 8) * (2f / 16777215f) - 1f;
    }

    private static uint Mix32(uint v)
    {
        unchecked
        {
            v ^= v >> 16; v *= 0x7FEB352Du;
            v ^= v >> 15; v *= 0x846CA68Bu;
            v ^= v >> 16;
            return v;
        }
    }

    /// <summary>Separable box blur with clamped edges (radius r), running sums in double.</summary>
    private static float[] BoxBlur(float[] src, int n, int r, ParallelOptions po)
    {
        var tmp = new float[n * n];
        var dst = new float[n * n];
        Parallel.For(0, n, po, j => BlurLine(src, tmp, n, r, j * n, 1));
        Parallel.For(0, n, po, i => BlurLine(tmp, dst, n, r, i, n));
        return dst;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void BlurLine(float[] src, float[] dst, int n, int r, int start, int stride)
    {
        float inv = 1f / (2 * r + 1);
        double s = 0;
        for (int t = -r; t <= r; t++) s += src[start + Math.Clamp(t, 0, n - 1) * stride];
        for (int i = 0; i < n; i++)
        {
            dst[start + i * stride] = (float)(s * inv);
            s += src[start + Math.Min(i + r + 1, n - 1) * stride] - src[start + Math.Max(i - r, 0) * stride];
        }
    }

    /// <summary>Sine and cosine to about 1e-3 (plenty for a noise phase, and cheaper than MathF.SinCos).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void FastSinCos(float x, out float s, out float c)
    {
        // Reduce to turns in [-0.5, 0.5), then the parabola-plus-correction sine on [-pi, pi].
        float t = x * (1f / Tau);
        t -= MathF.Floor(t + 0.5f);
        float tc = t + 0.25f;
        tc -= MathF.Floor(tc + 0.5f);
        s = Para(t);
        c = Para(tc);

        static float Para(float turns)
        {
            float y = 8f * turns - 16f * turns * MathF.Abs(turns); // 4/pi*x - 4/pi^2*x|x| with x = 2 pi turns
            return 0.225f * (y * MathF.Abs(y) - y) + y;
        }
    }

    private static float Clamp01(float t) => t < 0f ? 0f : t > 1f ? 1f : t;
    private static float Mix(float a, float b, float t) => a + (b - a) * t;
    private static float PowInv(float t, float power) { float u = 1f - Clamp01(t); return 1f - (power == 1.5f ? u * MathF.Sqrt(u) : MathF.Pow(u, power)); }
    private static float EaseOut(float t) { float v = 1f - Clamp01(t); return 1f - v * v; }
    private static float SmoothStart(float t, float smoothing) =>
        t >= smoothing ? t - 0.5f * smoothing : 0.5f * t * t / smoothing;
    private static float SmoothStep(float e0, float e1, float x) { float t = Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

    // ------------------------------------------------------------------ self-test

    /// <summary>Synthetic test: 450 m cone, a ridge, 20 m hills, a plain and a sea corner. Returns stats.</summary>
    internal static string SelfTest()
    {
        const int n = 257;
        const float c = 8.5f;
        const float x0 = 183_400f, z0 = -96_250f; // far from the origin on purpose
        const uint seed = 12345u;

        static float World(double x, double z)
        {
            double lx = x - 183_400.0, lz = z + 96_250.0; // local metres, region spans 0..2176
            double r = Math.Sqrt((lx - 1300) * (lx - 1300) + (lz - 1200) * (lz - 1200));
            double cone = 450 * Math.Pow(Math.Max(0, 1 - r / 950), 1.4);
            double d = Math.Abs((lx - 300) * 0.6 - (lz - 1500) * 0.8); // distance to a line
            double along = Math.Clamp(1 - Math.Abs((lx - 600) * 0.8 + (lz - 1700) * 0.6) / 900, 0, 1);
            double ridge = 220 * Math.Exp(-d * d / (2 * 140 * 140)) * along;
            double hills = 20 * (0.5 + 0.5 * Math.Sin(lx / 170) * Math.Cos(lz / 210)) * Math.Clamp(1 - lz / 700, 0, 1);
            double sea = -60 * Math.Clamp((lx + lz - 3800) / 400, 0, 1);
            return (float)(Math.Max(Math.Max(cone, ridge), hills) + sea);
        }

        float[] Make(int size, float ox, float oz)
        {
            var a = new float[size * size];
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++) a[i + j * size] = World(ox + (double)i * c, oz + (double)j * c);
            return a;
        }

        float[] h0 = Make(n, x0, z0);
        float[] h1 = (float[])h0.Clone();
        Apply(h1, n, c, x0, z0, null, seed); // warm-up (JIT, thread pool)
        var times = new double[5];
        for (int t = 0; t < times.Length; t++)
        {
            h1 = (float[])h0.Clone();
            var sw = Stopwatch.StartNew();
            Apply(h1, n, c, x0, z0, null, seed);
            times[t] = sw.Elapsed.TotalMilliseconds;
        }
        Array.Sort(times);
        var sw1 = Stopwatch.StartNew();
        var h1s = (float[])h0.Clone();
        ApplyCore(h1s, n, c, x0, z0, null, seed, 220f, 0f, 3, 1);
        double serialMs = sw1.Elapsed.TotalMilliseconds;

        float minD = float.MaxValue, maxD = float.MinValue;
        double sumAbs = 0;
        for (int k = 0; k < n * n; k++)
        {
            float d = h1[k] - h0[k];
            minD = MathF.Min(minD, d); maxD = MathF.Max(maxD, d); sumAbs += Math.Abs(d);
        }

        SlopeStats(h0, n, c, out float sMax0, out float p99_0);
        SlopeStats(h1, n, c, out float sMax1, out float p99_1);
        WorstRatio(h0, h1, n, c, 0.05f, out float ratioP99, out float ratioMax, out float plainMaxD);
        WorstRatio(h0, h1, n, c, 0.2f, out float steepP99, out float steepMax, out _);

        // Seam: two neighbouring regions, each computed with an apron, must agree on the shared column.
        int ap = RequiredApron(c);
        int big = n + 2 * ap;
        float bx = x0 + (n - 1) * c;
        float[] A = Make(big, x0 - ap * c, z0 - ap * c);
        float[] B = Make(big, bx - ap * c, z0 - ap * c);
        Apply(A, big, c, x0 - ap * c, z0 - ap * c, null, seed);
        Apply(B, big, c, bx - ap * c, z0 - ap * c, null, seed);
        float seam = 0f;
        for (int j = 0; j < n; j++)
            seam = MathF.Max(seam, MathF.Abs(A[(ap + n - 1) + (ap + j) * big] - B[ap + (ap + j) * big]));
        // Same test without an apron, for comparison.
        float[] A0 = Make(n, x0, z0), B0 = Make(n, bx, z0);
        Apply(A0, n, c, x0, z0, null, seed);
        Apply(B0, n, c, bx, z0, null, seed);
        float seam0 = 0f;
        for (int j = 0; j < n; j++) seam0 = MathF.Max(seam0, MathF.Abs(A0[n - 1 + j * n] - B0[j * n]));

        return $"ErosionFilter self-test n={n} cell={c} m scale=220 m oct=3\n" +
               $"  change: min {minD:F2} m, max {maxD:F2} m, mean |d| {sumAbs / (n * n):F2} m, max |d| where slope<0.05 {plainMaxD:F2} m\n" +
               $"  slope before: max {sMax0:F3}, p99 {p99_0:F3}\n" +
               $"  slope after:  max {sMax1:F3}, p99 {p99_1:F3}\n" +
               $"  per-vertex slope ratio after/before: where before>0.05 p99 {ratioP99:F2}, max {ratioMax:F2}; where before>0.2 p99 {steepP99:F2}, max {steepMax:F2}\n" +
               $"  time: parallel min {times[0]:F1} ms, median {times[2]:F1} ms; single thread {serialMs:F1} ms\n" +
               $"  seam: apron {ap} -> max diff {seam:F5} m; no apron -> {seam0:F3} m";
    }

    private static void SlopeStats(float[] h, int n, float c, out float max, out float p99)
    {
        var s = new float[(n - 2) * (n - 2)];
        int q = 0;
        for (int j = 1; j < n - 1; j++)
            for (int i = 1; i < n - 1; i++)
            {
                int k = i + j * n;
                float dx = (h[k + 1] - h[k - 1]) / (2 * c), dz = (h[k + n] - h[k - n]) / (2 * c);
                s[q++] = MathF.Sqrt(dx * dx + dz * dz);
            }
        Array.Sort(s);
        max = s[^1]; p99 = s[(int)(s.Length * 0.99)];
    }

    private static void WorstRatio(float[] h0, float[] h1, int n, float c, float minSlope, out float p99, out float max, out float plainMaxD)
    {
        var list = new System.Collections.Generic.List<float>();
        plainMaxD = 0f;
        for (int j = 1; j < n - 1; j++)
            for (int i = 1; i < n - 1; i++)
            {
                int k = i + j * n;
                float a = Slope(h0, k, n, c), b = Slope(h1, k, n, c);
                if (a > minSlope) list.Add(b / a);
                else plainMaxD = MathF.Max(plainMaxD, MathF.Abs(h1[k] - h0[k]));
            }
        list.Sort();
        p99 = list[(int)(list.Count * 0.99)]; max = list[^1];
    }

    private static float Slope(float[] h, int k, int n, float c)
    {
        float dx = (h[k + 1] - h[k - 1]) / (2 * c), dz = (h[k + n] - h[k - n]) / (2 * c);
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
