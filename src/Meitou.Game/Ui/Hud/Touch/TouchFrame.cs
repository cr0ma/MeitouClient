using Meitou.Data.Ui;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// The touch HUD's frame: the viewport and the size of one design unit. The layout is written in the units of the 2424x1080 design (a Pixel 9
/// held sideways), each box anchored to the corner it sits nearest, so a wider or narrower screen moves the corners apart and keeps the sizes.
/// </summary>
internal readonly record struct TouchFrame(float Width, float Height, float Unit)
{
    /// <summary>
    /// The design's width in units.
    /// </summary>
    public const float DesignWidth = 2424f;

    /// <summary>
    /// The design's height in units.
    /// </summary>
    public const float DesignHeight = 1080f;

    /// <summary>
    /// The narrowest width, in units, the layout is fitted to: a screen less wide than this for its height takes a smaller unit.
    /// </summary>
    const float NarrowestWidth = 1920f;

    /// <summary>
    /// The frame of a <paramref name="width"/> x <paramref name="height"/> viewport under the player's Interface scale.
    /// </summary>
    public static TouchFrame For(int width, int height, float interfaceScale)
    {
        float fit = MathF.Min(height / DesignHeight, width / NarrowestWidth);
        return new TouchFrame(width, height, fit * Math.Clamp(interfaceScale, 0.7f, 1.6f));
    }

    /// <summary>
    /// A design box anchored to the screen's top left.
    /// </summary>
    public UiRect TopLeft(float x, float y, float w, float h) => new(x * Unit, y * Unit, w * Unit, h * Unit);

    /// <summary>
    /// A design box anchored to the screen's top right.
    /// </summary>
    public UiRect TopRight(float x, float y, float w, float h) => new(Width - (DesignWidth - x) * Unit, y * Unit, w * Unit, h * Unit);

    /// <summary>
    /// A design box anchored to the screen's bottom left.
    /// </summary>
    public UiRect BottomLeft(float x, float y, float w, float h) => new(x * Unit, Height - (DesignHeight - y) * Unit, w * Unit, h * Unit);

    /// <summary>
    /// A design box anchored to the screen's bottom right.
    /// </summary>
    public UiRect BottomRight(float x, float y, float w, float h) =>
        new(Width - (DesignWidth - x) * Unit, Height - (DesignHeight - y) * Unit, w * Unit, h * Unit);
}
