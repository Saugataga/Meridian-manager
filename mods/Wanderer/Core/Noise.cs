namespace Wanderer.Core;

/// <summary>
/// Deterministic noise: the same world always draws the same way, chunk by chunk, in any order and
/// on any thread. Hash is the game's own (MapLand.Hash), so seeds line up with its map. The smooth
/// noises are gradient noise on rotated axes, so no grid shows through at any zoom.
/// </summary>
internal static class Noise
{
    public static float Hash(int x, int y, uint seed)
    {
        int n = x * 374761393 + y * 668265263 + (int)seed * -2048144777;
        int m = (n ^ (n >>> 13)) * 1274126177;
        return (uint)((m ^ (m >>> 16)) & 0xFFFFFF) / 16777215f;
    }

    private static readonly float[] GX = new float[16], GY = new float[16];

    static Noise()
    {
        for (int i = 0; i < 16; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / 16f;
            GX[i] = MathF.Cos(a);
            GY[i] = MathF.Sin(a);
        }
    }

    private static float Corner(int ix, int iy, float dx, float dy, uint seed)
    {
        int n = ix * 374761393 + iy * 668265263 + (int)seed * -2048144777;
        n = (n ^ (n >>> 13)) * 1274126177;
        int g = (n ^ (n >>> 16)) & 15;
        return GX[g] * dx + GY[g] * dy;
    }

    /// <summary>Gradient noise in about -1..1.</summary>
    public static float Gradient(float x, float y, uint seed)
    {
        // Rotate the lattice so its axes never line up with the screen.
        float rx = x * 0.8253f - y * 0.5646f, ry = x * 0.5646f + y * 0.8253f;
        int xi = (int)MathF.Floor(rx), yi = (int)MathF.Floor(ry);
        float fx = rx - xi, fy = ry - yi;
        float u = fx * fx * fx * (fx * (fx * 6 - 15) + 10);
        float v = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
        float a = Corner(xi, yi, fx, fy, seed), b = Corner(xi + 1, yi, fx - 1, fy, seed);
        float c = Corner(xi, yi + 1, fx, fy - 1, seed), d = Corner(xi + 1, yi + 1, fx - 1, fy - 1, seed);
        return ((a + (b - a) * u) * (1 - v) + (c + (d - c) * u) * v) * 1.41f;
    }

    /// <summary>Smooth noise in 0..1.</summary>
    public static float Value(float x, float y, uint seed) => Math.Clamp(Gradient(x, y, seed) * 0.5f + 0.5f, 0f, 1f);

    /// <summary>Fractal noise in about -1..1.</summary>
    public static float Fbm(float x, float y, uint seed, int octaves)
    {
        float sum = 0, amp = 0.5f, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            sum += Gradient(x, y, seed + (uint)i * 101) * amp;
            norm += amp;
            (x, y) = (x * 1.66f - y * 1.11f + 17.1f, x * 1.11f + y * 1.66f - 9.7f); // ×2, turned 34°
            amp *= 0.5f;
        }
        return sum / norm;
    }

    /// <summary>Ridged noise in 0..1: sharp crests, for mountain ranges.</summary>
    public static float Ridged(float x, float y, uint seed, int octaves)
    {
        float sum = 0, amp = 0.5f, norm = 0, weight = 1;
        for (int i = 0; i < octaves; i++)
        {
            float v = 1 - MathF.Abs(Gradient(x, y, seed + (uint)i * 131));
            v *= v;
            v *= weight; // finer ridges ride on the big ones
            weight = Math.Clamp(v * 1.6f, 0f, 1f);
            sum += v * amp;
            norm += amp;
            (x, y) = (x * 1.70f - y * 1.06f + 5.3f, x * 1.06f + y * 1.70f + 11.9f);
            amp *= 0.5f;
        }
        return sum / norm;
    }
}
