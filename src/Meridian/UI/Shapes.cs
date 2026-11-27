using Godot;

namespace Meridian.UI;

/// <summary>Draws small textures in code (the slider grabber), so Meridian needs no image files.</summary>
internal static class Shapes
{
    /// <summary>A small upright gold bar with a dark rim, in the game's square pixel style.</summary>
    public static ImageTexture Grabber(Color fill, int width = 8, int height = 18)
    {
        Image image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                bool rim = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                image.SetPixel(x, y, rim ? UiColors.Ink : fill);
            }
        return ImageTexture.CreateFromImage(image);
    }
}
