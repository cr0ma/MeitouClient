using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// A sign drawn on a touch button in place of a label.
/// </summary>
internal enum TouchGlyph
{
    /// <summary>
    /// No sign.
    /// </summary>
    None,

    /// <summary>
    /// Three bars: the menu.
    /// </summary>
    Menu,

    /// <summary>
    /// A cross: close.
    /// </summary>
    Close,

    /// <summary>
    /// A chevron pointing up.
    /// </summary>
    Up,

    /// <summary>
    /// A chevron pointing down.
    /// </summary>
    Down,

    /// <summary>
    /// A chevron pointing left.
    /// </summary>
    Left,

    /// <summary>
    /// A chevron pointing right.
    /// </summary>
    Right,
}

/// <summary>
/// What a touch button's frame took this frame: a tap, a long press (the touch layer's right click), and where to draw its content.
/// </summary>
internal readonly record struct TouchPress(bool Tapped, bool LongPressed, UiRect DrawRect, Vector4 Ink);

/// <summary>
/// The touch HUD's shared controls: finger-sized forged buttons with a label or a sign, and the portrait tile. Every control registers its box
/// as HUD area, so a touch on it does not reach the world.
/// </summary>
internal static class TouchKit
{
    /// <summary>
    /// A button label's size in design units.
    /// </summary>
    public const float LabelSize = 26f;

    /// <summary>
    /// The width, in design units, of a panel's corner and edge taken from the game's floating panel skin: its rusted corners stay whole
    /// and the edges between them stretch.
    /// </summary>
    const float PanelSlice = 44f;

    /// <summary>
    /// Draws a touch panel's backing over <paramref name="r"/>: the game's floating panel with its rusted corners
    /// (<c>Kenshi_FloatingPanelSkin</c>, nine-sliced) on a shadow, or the Meitou plate while the game's atlas is not loaded.
    /// </summary>
    public static void Panel(KitCanvas canvas, UiRect r)
    {
        var atlas = canvas.Renderer.Atlas;
        if (!atlas.HasAtlas || !atlas.PausedPanel.Valid)
        {
            canvas.Plate(r);
            return;
        }

        float u = canvas.Scale;
        canvas.Renderer.Shadow(r, 0f, 9f * u, 3f * u, canvas.Tokens.Shadow with { W = canvas.Tokens.Shadow.W * 0.65f });
        canvas.Renderer.NineSlice(atlas.PausedPanel, r, PanelSlice * u, PanelSlice * u, 0f, Vector4.One);
    }

    /// <summary>
    /// Draws a forged button plate at <paramref name="r"/> and takes its tap and long press.
    /// </summary>
    public static TouchPress Frame(KitCanvas canvas, ulong id, UiRect r, bool selected = false, bool disabled = false)
    {
        canvas.Input.RegisterHitArea(r);
        var (hovered, pressed, clicked, _, rightClicked) = disabled ? default : canvas.Input.Interact(id, r, focusable: true);

        float hover = canvas.Motion.Approach(id, hovered ? 1f : 0f, KitMotion.HoverTau);
        var drawR = r with { Y = r.Y + (pressed ? canvas.Scale : 0f) };
        canvas.ForgedPlate(drawR, canvas.Tokens.RadiusButton * canvas.Scale, hover, hovered, pressed || selected, danger: false, disabled);

        var ink = disabled ? canvas.DisabledInk
            : selected || hovered ? canvas.Tokens.PaperLight
            : canvas.Tokens.Main;
        return new TouchPress(clicked, rightClicked, drawR, ink);
    }

    /// <summary>
    /// Draws a forged button with <paramref name="label"/>, <paramref name="size"/> design units tall; the press it took.
    /// </summary>
    public static TouchPress Button(KitCanvas canvas, ulong id, UiRect r, string label, bool selected = false, bool disabled = false,
        float size = LabelSize)
    {
        var press = Frame(canvas, id, r, selected, disabled);
        float px = size * canvas.Scale;
        string fitted = canvas.Renderer.FitText(label, press.DrawRect.Width - 12f * canvas.Scale, px, 0.6f * canvas.Scale, uppercase: true);
        canvas.DrawCenteredText(fitted, press.DrawRect, px, press.Ink, 0.6f * canvas.Scale, uppercase: true);
        return press;
    }

    /// <summary>
    /// Draws a forged button with <paramref name="glyph"/>; true when tapped.
    /// </summary>
    public static bool Button(KitCanvas canvas, ulong id, UiRect r, TouchGlyph glyph, bool selected = false, bool disabled = false)
    {
        var press = Frame(canvas, id, r, selected, disabled);
        Glyph(canvas, glyph, press.DrawRect, press.Ink);
        return press.Tapped;
    }

    /// <summary>
    /// Draws <paramref name="glyph"/> centred in <paramref name="r"/> in <paramref name="ink"/>, its strokes sized in design units.
    /// </summary>
    public static void Glyph(KitCanvas canvas, TouchGlyph glyph, UiRect r, Vector4 ink)
    {
        float u = canvas.Scale;
        var c = new Vector2(r.X + r.Width * 0.5f, r.Y + r.Height * 0.5f);
        float stroke = 6f * u;

        switch (glyph)
        {
            case TouchGlyph.Menu:
                for (int i = -1; i <= 1; i++)
                    canvas.Renderer.Line(c + new Vector2(-28f * u, i * 19f * u), c + new Vector2(28f * u, i * 19f * u), stroke, ink);
                break;
            case TouchGlyph.Close:
                canvas.Renderer.Line(c + new Vector2(-22f, -22f) * u, c + new Vector2(22f, 22f) * u, stroke, ink);
                canvas.Renderer.Line(c + new Vector2(-22f, 22f) * u, c + new Vector2(22f, -22f) * u, stroke, ink);
                break;
            case TouchGlyph.Up:
                Chevron(canvas, c, new Vector2(0f, -1f), ink);
                break;
            case TouchGlyph.Down:
                Chevron(canvas, c, new Vector2(0f, 1f), ink);
                break;
            case TouchGlyph.Left:
                Chevron(canvas, c, new Vector2(-1f, 0f), ink);
                break;
            case TouchGlyph.Right:
                Chevron(canvas, c, new Vector2(1f, 0f), ink);
                break;
        }
    }

    /// <summary>
    /// Draws a chevron about <paramref name="centre"/> whose tip points along <paramref name="direction"/> (a unit axis).
    /// </summary>
    static void Chevron(KitCanvas canvas, Vector2 centre, Vector2 direction, Vector4 ink)
    {
        float u = canvas.Scale;
        var across = new Vector2(-direction.Y, direction.X);
        var tip = centre + direction * 8f * u;
        float stroke = 5f * u;

        canvas.Renderer.Line(tip, tip - direction * 16f * u + across * 16f * u, stroke, ink);
        canvas.Renderer.Line(tip, tip - direction * 16f * u - across * 16f * u, stroke, ink);
    }

    /// <summary>
    /// Draws a square portrait at <paramref name="r"/>: the portrait backing (the hurt one when <paramref name="hurt"/>), the picture, greyed
    /// when <paramref name="downed"/>, a rim (bright when <paramref name="selected"/>, red when <paramref name="hurt"/>) and
    /// <paramref name="caption"/> on a dark band along the bottom, with <paramref name="value"/> at the band's right when given.
    /// </summary>
    public static void Portrait(KitCanvas canvas, UiRect r, SampledTexture? picture, Vector4 uv, string caption, string? value = null,
        bool selected = false, bool hurt = false, bool downed = false)
    {
        float u = canvas.Scale;
        float rad = canvas.Tokens.RadiusPortrait * u;
        var atlas = canvas.Renderer.Atlas;
        var backing = hurt && atlas.PortraitBgHurt.Valid ? atlas.PortraitBgHurt : atlas.PortraitBgNormal;

        if (atlas.HasAtlas && backing.Valid)
            canvas.Renderer.Sprite(backing, r, Vector4.One, rad);
        else
            canvas.Renderer.RadialGradient(r, UiTokens.Rgba(68, 58, 48, 0.94f), UiTokens.Rgba(38, 32, 26, 0.96f), rad);

        var tint = downed ? new Vector4(0.55f, 0.52f, 0.50f, 0.85f) : Vector4.One;
        if (picture is { } tex) canvas.Renderer.Texture(tex, r, uv, tint, rad, flipV: true);

        PortraitCaption(canvas, r, caption, value, selected);

        var rim = selected ? UiTokens.Hex(0xf4efe2, 0.96f)
            : hurt ? UiTokens.Rgba(235, 62, 48, 0.90f)
            : canvas.Tokens.Secondary with { W = 0.85f };
        canvas.Renderer.Rect(r, Vector4.Zero, rad, rim, (selected || hurt ? 3f : 2f) * u);
    }

    /// <summary>
    /// Draws a portrait's caption band along the bottom of <paramref name="r"/>: <paramref name="caption"/> centred, or at the left with
    /// <paramref name="value"/> at the right.
    /// </summary>
    static void PortraitCaption(KitCanvas canvas, UiRect r, string caption, string? value, bool selected)
    {
        float u = canvas.Scale;
        float px = 20f * u;
        var bandR = new UiRect(r.X, r.Y + r.Height - 30f * u, r.Width, 30f * u);
        var ink = selected ? UiTokens.Hex(0xfff5e0) : canvas.Tokens.PaperLight;
        canvas.Renderer.Rect(bandR, UiTokens.Rgba(12, 9, 8, 0.80f));

        if (value is null)
        {
            canvas.DrawCenteredText(canvas.Renderer.FitText(caption, bandR.Width - 8f * u, px), bandR, px, ink);
            return;
        }

        var textR = new UiRect(bandR.X + 10f * u, bandR.Y, bandR.Width - 20f * u, bandR.Height);
        float valueW = canvas.Renderer.MeasureText(value, px);
        string fitted = canvas.Renderer.FitText(caption, textR.Width - valueW - 6f * u, px);
        canvas.Renderer.DrawText(fitted, textR.X, textR.Y + (textR.Height - canvas.Renderer.LineHeight(px)) * 0.5f, px, ink);
        canvas.DrawRightText(value, textR, px, ink);
    }
}

/// <summary>
/// The live portrait atlas the touch HUD's portraits sample this frame: the texture, its size in pixels, each portrait character's cell and
/// how many pixels of a cell a portrait fills.
/// </summary>
internal readonly record struct TouchPortraits(SampledTexture? Atlas, int Width, int Height, Dictionary<Simulation.CharacterId, int> Cells,
    int PortraitSize)
{
    /// <summary>
    /// The picture and UV bounds of <paramref name="member"/>'s portrait; no picture while the atlas holds none of it.
    /// </summary>
    public (SampledTexture? Picture, Vector4 Uv) Of(Simulation.CharacterId member)
    {
        if (Atlas is null || Width <= 0 || Height <= 0 || !Cells.TryGetValue(member, out int cell)) return default;

        return (Atlas, SquadDock.PortraitUv(cell, PortraitSize, Width, Height));
    }
}
