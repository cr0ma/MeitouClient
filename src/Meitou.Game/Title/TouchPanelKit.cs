using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud.Touch;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Title;

/// <summary>
/// What the touch front-end panels share (<see cref="TouchLoadPanel"/>, <see cref="TouchNewGamePanel"/>; docs/touch-hud.md "Main menu"): the
/// plate in <see cref="TouchTitleMenu.PanelArea"/>, the footer's three buttons, a tick row, and the world settings page.
/// </summary>
internal static class TouchPanelKit
{
    /// <summary>
    /// The plate's inner margin, the footer buttons' height and their gap from the plate's bottom edge, the gap between a panel's parts, in
    /// design units.
    /// </summary>
    public const float Pad = 40f, ButtonHeight = 125f, FooterGap = 41f, Gap = 28f;

    /// <summary>
    /// The footer buttons' design widths, and the gap between Cancel and the main one.
    /// </summary>
    const float MainWidth = 511f, CancelWidth = 299f, AdvancedWidth = 420f, ButtonGap = 25f;

    /// <summary>
    /// The scale the PC world settings panel is drawn at, in units: twice the size it has in the PC dialogs.
    /// </summary>
    const float SettingsScale = 2f;

    /// <summary>
    /// Whether the touch panels stand beside the title's menu, which stays in use: no backdrop, and presses outside the plate reach the menu.
    /// </summary>
    public static bool BesideMenu(PlayerInterface player) => player.TouchUi && player.TitleOpen;

    /// <summary>
    /// Draws the panel's plate and returns its box. In play the world behind is dimmed, as under any dialog.
    /// </summary>
    public static UiRect Plate(KitCanvas canvas, PlayerInterface player, TouchFrame frame)
    {
        var area = TouchTitleMenu.PanelArea(frame);
        if (!BesideMenu(player)) MeitouDialogWidgets.DrawBackdrop(canvas, frame.Width, frame.Height);

        canvas.Input.RegisterOverlayHitArea(area);
        canvas.Renderer.Rect(area, UiTokens.Rgba(20, 15, 13, 1f), canvas.Tokens.RadiusCard * canvas.Scale);
        canvas.Plate(area, canvas.Tokens.RadiusCard, dropShadow: true);
        return area;
    }

    /// <summary>
    /// The top of the footer's buttons in the plate <paramref name="area"/>.
    /// </summary>
    public static float FooterTop(KitCanvas canvas, UiRect area) => area.Y + area.Height - (FooterGap + ButtonHeight) * canvas.Scale;

    /// <summary>
    /// The right column's box across the body between <paramref name="top"/> and the footer: as wide as the footer's main button.
    /// </summary>
    public static UiRect SideColumn(KitCanvas canvas, UiRect area, float top)
    {
        float u = canvas.Scale;
        float width = MainWidth * u;
        return new UiRect(area.X + area.Width - Pad * u - width, top, width, FooterTop(canvas, area) - Gap * u - top);
    }

    /// <summary>
    /// The footer's main button at the right, captioned <paramref name="label"/>; true when tapped.
    /// </summary>
    public static bool MainButton(KitCanvas canvas, ulong id, UiRect area, string label, bool disabled = false)
    {
        float u = canvas.Scale;
        var r = new UiRect(area.X + area.Width - (Pad + MainWidth) * u, FooterTop(canvas, area), MainWidth * u, ButtonHeight * u);
        return TouchKit.Button(canvas, id, r, label, disabled: disabled, size: 30f).Tapped;
    }

    /// <summary>
    /// The footer's Cancel button, left of the main one; true when tapped.
    /// </summary>
    public static bool CancelButton(KitCanvas canvas, ulong id, UiRect area)
    {
        float u = canvas.Scale;
        float right = area.X + area.Width - (Pad + MainWidth + ButtonGap) * u;
        var r = new UiRect(right - CancelWidth * u, FooterTop(canvas, area), CancelWidth * u, ButtonHeight * u);
        return TouchKit.Button(canvas, id, r, Loc.Tr("Cancel")).Tapped;
    }

    /// <summary>
    /// The footer's Advanced options button at the left; true when tapped.
    /// </summary>
    public static bool AdvancedButton(KitCanvas canvas, ulong id, UiRect area)
    {
        float u = canvas.Scale;
        var r = new UiRect(area.X + Pad * u, FooterTop(canvas, area), AdvancedWidth * u, ButtonHeight * u);
        return TouchKit.Button(canvas, id, r, Loc.Tr("Advanced options")).Tapped;
    }

    /// <summary>
    /// A row with <paramref name="label"/> at the left and a tick box at the right; true when tapped.
    /// </summary>
    public static bool Tick(KitCanvas canvas, ulong id, UiRect r, string label, bool on, bool disabled = false)
    {
        float u = canvas.Scale;
        var press = TouchKit.Frame(canvas, id, r, disabled: disabled);
        var d = press.DrawRect;
        float box = MathF.Min(66f * u, d.Height - 24f * u);
        var boxR = new UiRect(d.X + d.Width - box - 26f * u, d.Y + (d.Height - box) * 0.5f, box, box);
        MeitouDialogWidgets.DrawCheckboxVisual(canvas, boxR, on, hovered: false, u, disabled);

        float px = 28f * u;
        string fitted = canvas.Renderer.FitText(label, boxR.X - d.X - 40f * u, px);
        canvas.Renderer.DrawText(fitted, d.X + 26f * u, d.Y + (d.Height - canvas.Renderer.LineHeight(px)) * 0.5f, px, press.Ink);
        return press.Tapped;
    }

    /// <summary>
    /// The world settings page that Advanced options opens: the PC dialogs' <paramref name="settings"/> panel, enlarged, over the panel's body
    /// in <paramref name="area"/>, with Done as the footer's only button; true when Done is tapped.
    /// </summary>
    public static bool SettingsPage(KitCanvas canvas, PlayerInterface player, MeitouDifficultyPanel settings, ulong doneId, UiRect area)
    {
        float u = canvas.Scale;
        float top = area.Y + Pad * u;
        var body = new UiRect(area.X + Pad * u, top, area.Width - Pad * 2f * u, FooterTop(canvas, area) - Gap * u - top);

        canvas.Scale = u * SettingsScale;
        settings.Draw(canvas, player, body, twoColumnSliders: true, canvas.Scale);
        canvas.Scale = u;

        return MainButton(canvas, doneId, area, Loc.Tr("Done"));
    }
}
