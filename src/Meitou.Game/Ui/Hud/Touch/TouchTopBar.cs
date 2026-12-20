using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Localisation;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// The touch HUD's top row: the lead character's name and faction and the money at the left, the speed buttons with the day and time under
/// them at the right.
/// </summary>
internal sealed class TouchTopBar
{
    /// <summary>
    /// The design top and bottom of the name card; what stands at the top left of the screen (the tutorial notices) starts under it.
    /// </summary>
    internal const float NameCardTop = 55f, NameCardBottom = 109f;

    /// <summary>
    /// The speed buttons' tag state, which <see cref="CommandDock.DrawSpeedButtons"/> writes; the touch HUD draws no tag, a finger has no hover.
    /// </summary>
    readonly SpeedButtonTag _speedTag = new();

    /// <summary>
    /// Draws the row into <paramref name="frame"/>.
    /// </summary>
    public void Draw(KitCanvas canvas, PlayerInterface player, TouchFrame frame)
    {
        DrawName(canvas, player, frame.TopLeft(52f, NameCardTop, 593f, NameCardBottom - NameCardTop));
        DrawMoney(canvas, player, frame.TopLeft(680f, 57f, 187f, 50f));
        DrawSpeed(canvas, player, frame);
        DrawClock(canvas, player, frame.TopRight(1750f, 184f, 480f, 44f));
    }

    /// <summary>
    /// Draws the name card: the lead's name at the left, its faction at the right, the katana over the card's top edge. Nothing without a lead.
    /// </summary>
    static void DrawName(KitCanvas canvas, PlayerInterface player, UiRect r)
    {
        if (player.Lead() is not { } lead) return;

        float u = canvas.Scale;
        canvas.Input.RegisterHitArea(r);
        canvas.PaperCard(r);
        DrawKatana(canvas, r);

        float px = 24f * u;
        var textR = new UiRect(r.X + 26f * u, r.Y, r.Width - 52f * u, r.Height);
        string faction = player.ShownFactionName(lead.Faction) ?? "";
        float factionW = canvas.Renderer.MeasureText(faction, px);
        string name = canvas.Renderer.FitText(player.ShownName(lead, ShownPlace.Panel), textR.Width - factionW - 16f * u, px);

        canvas.Renderer.DrawText(name, textR.X, textR.Y + (textR.Height - canvas.Renderer.LineHeight(px)) * 0.5f, px, canvas.Tokens.Title);
        canvas.DrawRightText(faction, textR, px, canvas.Tokens.Title);
    }

    /// <summary>
    /// Draws the katana ornament lying on the top edge of <paramref name="r"/> toward its right.
    /// </summary>
    static void DrawKatana(KitCanvas canvas, UiRect r)
    {
        if (canvas.Renderer.Atlas.Katana is not { } katana) return;

        float h = 30f * canvas.Scale;
        float w = h * canvas.Renderer.Atlas.KatanaAspect;
        var katanaR = new UiRect(r.X + r.Width - w - 14f * canvas.Scale, r.Y - h + 5f * canvas.Scale, w, h);
        canvas.Renderer.Texture(katana, katanaR, new Vector4(0f, 0f, 1f, 1f), Vector4.One);
    }

    /// <summary>
    /// Draws the money box.
    /// </summary>
    static void DrawMoney(KitCanvas canvas, PlayerInterface player, UiRect r)
    {
        canvas.Input.RegisterHitArea(r);
        canvas.PaperCard(r);

        float px = 24f * canvas.Scale;
        string cats = "c." + player.Viewer.Money.ToString("N0", CultureInfo.InvariantCulture);
        canvas.DrawCenteredText(canvas.Renderer.FitText(cats, r.Width - 16f * canvas.Scale, px), r, px, canvas.Tokens.Secondary);
    }

    /// <summary>
    /// Draws the four speed buttons (pause and the three play speeds), the command dock's buttons at finger size.
    /// </summary>
    void DrawSpeed(KitCanvas canvas, PlayerInterface player, TouchFrame frame)
    {
        Span<UiRect> buttons = stackalloc UiRect[4];
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i] = frame.TopRight(1751f + i * 120f, 51f, 117f, 119f);
            canvas.Input.RegisterHitArea(buttons[i]);
        }

        CommandDock.DrawSpeedButtons(canvas, player, _speedTag, buttons, canvas.Scale);
    }

    /// <summary>
    /// Draws the day at the left and the time at the right of the dark bar under the speed buttons.
    /// </summary>
    static void DrawClock(KitCanvas canvas, PlayerInterface player, UiRect r)
    {
        float u = canvas.Scale;
        canvas.Input.RegisterHitArea(r);
        canvas.Renderer.Rect(r, UiTokens.Rgba(24, 20, 18, 0.94f), 2f * u, canvas.Tokens.Secondary with { W = 0.90f }, 2f * u);

        float px = 22f * u;
        var textR = new UiRect(r.X + 16f * u, r.Y, r.Width - 32f * u, r.Height);
        string day = Loc.Tr("Day {1}", player.Session.Clock.Day);
        canvas.Renderer.DrawText(day, textR.X, textR.Y + (textR.Height - canvas.Renderer.LineHeight(px)) * 0.5f, px, canvas.Tokens.PaperLight);
        canvas.DrawRightText(player.Session.Clock.TimeText, textR, px, canvas.Tokens.PaperLight);
    }
}
