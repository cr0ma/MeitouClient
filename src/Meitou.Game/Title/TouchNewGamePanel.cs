using Meitou.Data.Gameplay;
using Meitou.Data.Ui;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud.Touch;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Title;

/// <summary>
/// The new game panel for a phone and fingers (<see cref="PlayerInterface.TouchUi"/>; docs/touch-hud.md "Main menu"), shown while
/// <c>"new-game"</c> is open in place of <see cref="MeitouNewGameDialog"/>: one start at a time between two arrows, its lines on a paper card,
/// and Advanced options, Cancel and Begin along the bottom. Advanced options turns the panel into the world settings page. The custom start
/// generator is the PC dialog's alone.
/// </summary>
internal sealed class TouchNewGamePanel
{
    /// <summary>
    /// The widget ids: the two arrows, the footer's buttons, Done on the settings page.
    /// </summary>
    static readonly ulong IdPrevious = KitMotion.Id(0x9100u), IdNext = KitMotion.Id(0x9101u), IdAdvanced = KitMotion.Id(0x9102u),
        IdCancel = KitMotion.Id(0x9103u), IdBegin = KitMotion.Id(0x9104u), IdDone = KitMotion.Id(0x9105u);

    /// <summary>
    /// The id prefix of the world settings' widgets.
    /// </summary>
    const ulong IdSettingsPrefix = 0x910000UL;

    /// <summary>
    /// The design height of the heading, the size of an arrow button, and the gap between an arrow and the name.
    /// </summary>
    const float HeadingHeight = 93f, Arrow = 125f, ArrowGap = 21f;

    /// <summary>
    /// The world settings, as the PC dialog has them.
    /// </summary>
    readonly MeitouDifficultyPanel _settings = new(IdSettingsPrefix);

    /// <summary>
    /// The settings page is showing.
    /// </summary>
    bool _advanced;

    /// <summary>
    /// The panel was open last frame.
    /// </summary>
    bool _wasOpen;

    /// <summary>
    /// Esc (the back gesture) leaves the settings page, else closes the panel; true when the key was the panel's.
    /// </summary>
    public bool HandleKey(PlayerInterface player, KitInput input, Key key)
    {
        if (_advanced && _settings.HandleKey(player, input, key)) return true;
        if (_advanced && _settings.OwnsEdit(input)) return false;
        if (key != Key.Escape) return false;

        if (_advanced) _advanced = false;
        else Close(player);

        return true;
    }

    /// <summary>
    /// Draws the panel while <c>"new-game"</c> is open; true when drawn.
    /// </summary>
    public bool Draw(KitCanvas canvas, PlayerInterface player, int width, int height)
    {
        bool open = player.UiVisible && player.FaithfulScreens.IsOpen("new-game");
        if (open != _wasOpen) Reset(canvas.Input);
        _wasOpen = open;
        if (!open) return false;

        float prevScale = canvas.Scale;
        var frame = TouchFrame.For(width, height, player.InterfaceScale);
        canvas.Scale = frame.Unit;
        var area = TouchPanelKit.Plate(canvas, player, frame);

        if (_advanced) _advanced = !TouchPanelKit.SettingsPage(canvas, player, _settings, IdDone, area);
        else DrawStart(canvas, player, area);

        canvas.Scale = prevScale;
        return true;
    }

    /// <summary>
    /// Back to the start's page with the settings' transient state dropped: the panel opened or closed.
    /// </summary>
    void Reset(KitInput input)
    {
        _advanced = false;
        _settings.Reset(input);
    }

    /// <summary>
    /// The start's page: heading, the start between its arrows, its lines, the footer.
    /// </summary>
    void DrawStart(KitCanvas canvas, PlayerInterface player, UiRect area)
    {
        float u = canvas.Scale;
        var starts = player.Frontend.Starts;
        NewGameStart? start = starts.Count > 0 ? starts[Math.Clamp(player.Frontend.StartIndex, 0, starts.Count - 1)] : null;

        var headingR = new UiRect(area.X, area.Y, area.Width, HeadingHeight * u + 14f * u);
        canvas.DrawCenteredText(Loc.Tr("Choose your beginning"), headingR, 30f * u, canvas.Tokens.Main, 0.6f * u, uppercase: true);

        float chooserTop = area.Y + HeadingHeight * u;
        float pad = TouchPanelKit.Pad * u;
        DrawChooser(canvas, player, new UiRect(area.X + pad, chooserTop, area.Width - pad * 2f, Arrow * u), start);

        float linesTop = chooserTop + (Arrow + TouchPanelKit.Gap) * u;
        var linesR = new UiRect(area.X + (TouchPanelKit.Pad + 5f) * u, linesTop, area.Width - (TouchPanelKit.Pad + 5f) * 2f * u,
            TouchPanelKit.FooterTop(canvas, area) - TouchPanelKit.Gap * u - linesTop);
        canvas.PaperCard(linesR, dropShadow: false);
        if (start is not null) DrawLines(canvas, linesR, FrontendScreens.StartLines(start));

        DrawFooter(canvas, player, area, start);
    }

    /// <summary>
    /// The chosen start's name on paper across <paramref name="r"/>, an arrow at each end stepping through the starts (round the ends).
    /// </summary>
    static void DrawChooser(KitCanvas canvas, PlayerInterface player, UiRect r, NewGameStart? start)
    {
        float u = canvas.Scale;
        int count = player.Frontend.Starts.Count;
        var previousR = new UiRect(r.X, r.Y, Arrow * u, r.Height);
        var nextR = new UiRect(r.X + r.Width - Arrow * u, r.Y, Arrow * u, r.Height);
        var nameR = new UiRect(previousR.X + (Arrow + ArrowGap) * u, r.Y + 4f * u, r.Width - (Arrow + ArrowGap) * 2f * u, r.Height - 8f * u);

        if (TouchKit.Button(canvas, IdPrevious, previousR, TouchGlyph.Left, disabled: count < 2)) Step(player, -1);
        if (TouchKit.Button(canvas, IdNext, nextR, TouchGlyph.Right, disabled: count < 2)) Step(player, 1);

        canvas.PaperCard(nameR, dropShadow: false);
        if (start is null) return;

        float px = 40f * u;
        string name = canvas.Renderer.FitText(ShownText.Record(start.Id, start.Name), nameR.Width - 40f * u, px);
        canvas.DrawCenteredText(name, nameR, px, canvas.Tokens.Secondary);
    }

    /// <summary>
    /// Chooses the start <paramref name="by"/> places on, round the ends.
    /// </summary>
    static void Step(PlayerInterface player, int by)
    {
        int count = player.Frontend.Starts.Count;
        if (count > 0) player.Frontend.StartIndex = ((player.Frontend.StartIndex + by) % count + count) % count;
    }

    /// <summary>
    /// The start's <paramref name="lines"/> on the paper <paramref name="r"/>: a label with its value at the right on each row, and a line
    /// that has no value (the description) wrapped across the card, as far as the card has room.
    /// </summary>
    static void DrawLines(KitCanvas canvas, UiRect r, IReadOnlyList<(string Label, string Value)> lines)
    {
        float u = canvas.Scale;
        float px = 28f * u, row = 76f * u, step = canvas.Renderer.LineHeight(px) + 8f * u;
        var ink = canvas.Tokens.Secondary;
        var textR = new UiRect(r.X + 28f * u, r.Y + 30f * u, r.Width - 56f * u, row);
        float bottom = r.Y + r.Height - 20f * u;

        foreach (var (label, value) in lines)
        {
            if (value.Length > 0)
            {
                canvas.Renderer.DrawText(label, textR.X, textR.Y + (row - canvas.Renderer.LineHeight(px)) * 0.5f, px, ink);
                canvas.DrawRightText(value, textR, px, ink);
                textR = textR with { Y = textR.Y + row };
                continue;
            }

            float y = textR.Y + 12f * u;
            foreach (string line in canvas.Renderer.WrapText(label, textR.Width, px))
            {
                if (y + step > bottom) return;

                canvas.Renderer.DrawText(line, textR.X, y, px, ink);
                y += step;
            }

            textR = textR with { Y = y };
        }
    }

    /// <summary>
    /// Advanced options, Cancel and Begin.
    /// </summary>
    void DrawFooter(KitCanvas canvas, PlayerInterface player, UiRect area, NewGameStart? start)
    {
        if (TouchPanelKit.AdvancedButton(canvas, IdAdvanced, area)) _advanced = true;
        if (TouchPanelKit.CancelButton(canvas, IdCancel, area)) Close(player);
        if (TouchPanelKit.MainButton(canvas, IdBegin, area, Loc.Tr("Begin"), disabled: start is null) && start is not null)
            player.Frontend.BeginNewGame(start);
    }

    /// <summary>
    /// Closes the panel.
    /// </summary>
    static void Close(PlayerInterface player)
    {
        player.FaithfulScreens.Close("new-game");
        player.UpdateMenuPause();
    }
}
