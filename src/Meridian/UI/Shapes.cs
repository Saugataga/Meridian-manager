using Godot;

namespace Meridian.UI;

/// <summary>
/// Draws small anti-aliased textures (switches, slider knobs) in code, so Meridian needs no image
/// files and never depends on the game's art, which can change between versions.
/// </summary>
internal sealed class Canvas
{
    private readonly int width, height;
    private readonly Color[] pixels;

    public Canvas(int width, int height)
    {
        this.width = width;
        this.height = height;
        pixels = new Color[width * height];
    }

    public Canvas RoundRect(float x, float y, float w, float h, float radius, Color color)
    {
        float cx = x + w / 2, cy = y + h / 2, hx = w / 2 - radius, hy = h / 2 - radius;
        return Fill(color, (px, py) =>
        {
            float qx = MathF.Abs(px - cx) - hx, qy = MathF.Abs(py - cy) - hy;
            float outside = MathF.Sqrt(MathF.Max(qx, 0) * MathF.Max(qx, 0) + MathF.Max(qy, 0) * MathF.Max(qy, 0));
            return outside + MathF.Min(MathF.Max(qx, qy), 0) - radius;
        });
    }

    public Canvas Circle(float cx, float cy, float radius, Color color) =>
        Fill(color, (px, py) => MathF.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy)) - radius);

    /// <summary>Paints <paramref name="color"/> where the signed distance is negative, with a 1px soft edge.</summary>
    private Canvas Fill(Color color, Func<float, float, float> distance)
    {
        for (int j = 0; j < height; j++)
            for (int i = 0; i < width; i++)
            {
                float coverage = Math.Clamp(0.5f - distance(i + 0.5f, j + 0.5f), 0f, 1f);
                if (coverage <= 0)
                    continue;
                ref Color dst = ref pixels[j * width + i];
                float a = color.A * coverage;
                float outA = a + dst.A * (1 - a);
                if (outA <= 0)
                    continue;
                dst = new Color(
                    (color.R * a + dst.R * dst.A * (1 - a)) / outA,
                    (color.G * a + dst.G * dst.A * (1 - a)) / outA,
                    (color.B * a + dst.B * dst.A * (1 - a)) / outA,
                    outA);
            }
        return this;
    }

    public ImageTexture ToTexture()
    {
        Image image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (int j = 0; j < height; j++)
            for (int i = 0; i < width; i++)
                image.SetPixel(i, j, pixels[j * width + i]);
        return ImageTexture.CreateFromImage(image);
    }
}

internal static class Shapes
{
    public const int SwitchWidth = 40, SwitchHeight = 22;

    public static ImageTexture Switch(bool on, bool disabled)
    {
        float alpha = disabled ? 0.45f : 1f;
        Color track = on ? UiColors.GoldDark : UiColors.Raised;
        Color border = on ? UiColors.Gold : UiColors.BorderStrong;
        Color knob = on ? UiColors.Window : UiColors.Dim;
        float r = SwitchHeight / 2f;
        return new Canvas(SwitchWidth, SwitchHeight)
            .RoundRect(0, 0, SwitchWidth, SwitchHeight, r, border.WithAlpha(alpha))
            .RoundRect(1, 1, SwitchWidth - 2, SwitchHeight - 2, r - 1, track.WithAlpha(alpha))
            .Circle(on ? SwitchWidth - r : r, r, r - 4, knob.WithAlpha(alpha))
            .ToTexture();
    }

    public static ImageTexture Knob(Color fill, Color ring, int size = 18)
    {
        float r = size / 2f;
        return new Canvas(size, size)
            .Circle(r, r, r, ring)
            .Circle(r, r, r - 3, fill)
            .ToTexture();
    }
}
