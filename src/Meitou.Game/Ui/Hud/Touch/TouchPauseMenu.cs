using Meitou.Data.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Localisation;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// The Esc menu for a phone and fingers (docs/touch-hud.md "Game menu"), drawn in place of <see cref="MeitouPauseMenu"/>'s with
/// <see cref="PlayerInterface.TouchUi"/>: a panel in the middle of the screen with the PAUSED stamp, RESUME across it, and the menu's
/// buttons (<see cref="MeitouPauseMenu.ShownItems"/>) two to a row under it. Meitou's: the back gesture opens and closes it.
/// </summary>
internal sealed class TouchPauseMenu
{
    /// <summary>
    /// The id scope of the menu's buttons; RESUME is index 0, the items follow.
    /// </summary>
    const uint Scope = 0x9300u;

    /// <summary>
    /// The panel's design width and inner margin, the stamp's and RESUME's height, a button's height, and the gap between parts.
    /// </summary>
    const float Width = 1060f, Pad = 40f, StampHeight = 110f, ResumeHeight = 125f, ButtonHeight = 110f, Gap = 16f;

    /// <summary>
    /// Draws the menu over a <paramref name="width"/> x <paramref name="height"/> viewport while it is open; true when drawn.
    /// </summary>
    public bool Draw(KitCanvas canvas, PlayerInterface player, int width, int height)
    {
        if (!MeitouPauseMenu.IsOpen(player)) return false;

        float prevScale = canvas.Scale;
        bool prevBlocked = canvas.Input.BlockedByWindow;
        var frame = TouchFrame.For(width, height, player.InterfaceSetting);
        float u = canvas.Scale = frame.Unit;
        canvas.Input.BlockedByWindow = player.FaithfulScreens.IsOpen("message");

        var items = MeitouPauseMenu.ShownItems(player);
        int rows = (items.Length + 1) / 2;
        float panelH = (Pad * 2f + StampHeight + Gap + ResumeHeight + rows * (ButtonHeight + Gap)) * u;
        var panelR = new UiRect(MathF.Round((width - Width * u) * 0.5f), MathF.Round((height - panelH) * 0.5f), Width * u, panelH);

        canvas.Renderer.Rect(new UiRect(0f, 0f, width, height), UiTokens.Rgba(8, 6, 5, 0.56f));
        canvas.Input.RegisterOverlayHitArea(panelR);
        TouchKit.Panel(canvas, panelR);
        DrawButtons(canvas, player, panelR, items);

        canvas.Input.BlockedByWindow = prevBlocked;
        canvas.Scale = prevScale;
        return true;
    }

    /// <summary>
    /// The stamp, RESUME and the <paramref name="items"/> two to a row inside <paramref name="panelR"/>; an odd last item takes the row.
    /// </summary>
    static void DrawButtons(KitCanvas canvas, PlayerInterface player, UiRect panelR,
        (string Widget, string Label, bool Danger, bool Divider)[] items)
    {
        float u = canvas.Scale;
        var inner = new UiRect(panelR.X + Pad * u, panelR.Y + Pad * u, panelR.Width - Pad * 2f * u, StampHeight * u);
        canvas.Renderer.DrawBannerText(Loc.Tr("PAUSED"), inner, 84f * u, canvas.Tokens.PaperLight, letterSpacing: 4f * u);

        float y = inner.Y + (StampHeight + Gap) * u;
        var resumeR = new UiRect(inner.X, y, inner.Width, ResumeHeight * u);
        if (TouchKit.Button(canvas, KitMotion.Id(Scope), resumeR, Loc.Tr("Resume"), selected: true, size: 34f).Tapped)
            MeitouPauseMenu.Trigger(player, "ResumeButton");

        y += (ResumeHeight + Gap) * u;
        float half = (inner.Width - Gap * u) * 0.5f;
        for (int i = 0; i < items.Length; i++)
        {
            bool alone = i == items.Length - 1 && i % 2 == 0;
            float left = inner.X + (i % 2) * (half + Gap * u), top = y + i / 2 * (ButtonHeight + Gap) * u;
            var r = new UiRect(left, top, alone ? inner.Width : half, ButtonHeight * u);
            string label = items[i].Widget == Multiplayer.MultiplayerLayouts.MenuButton ? player.HostMenu.MenuCaption : Loc.Tr(items[i].Label);
            if (TouchKit.Button(canvas, KitMotion.Id(Scope, i + 1), r, label, size: 30f).Tapped) MeitouPauseMenu.Trigger(player, items[i].Widget);
        }
    }
}
