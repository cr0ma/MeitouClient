using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Title;

/// <summary>
/// The world settings page of the touch front-end panels (Advanced options in <see cref="TouchNewGamePanel"/> and
/// <see cref="TouchLoadPanel"/>; docs/touch-hud.md "Main menu"): the settings of <see cref="MeitouDifficultyPanel"/> at finger size, the
/// sliders in two columns with their names over them, the ticks under them, then the explanation of the setting last touched. Reset defaults
/// and Done are the footer. Saved profiles need a keyboard and are the PC panel's alone.
/// </summary>
internal sealed class TouchSettingsPage(uint scope)
{
    /// <summary>
    /// The scale the PC slider is drawn at, in units, and the slider's height at that scale.
    /// </summary>
    const float SliderScale = 3.4f, SliderHeight = 27f;

    /// <summary>
    /// The design height of a setting's name, the gap under a setting, the gap between the two columns, a tick's height.
    /// </summary>
    const float NameHeight = 40f, CellGap = 10f, ColumnGap = 28f, TickHeight = 90f;

    /// <summary>
    /// The sliders in the left column; the rest stand in the right one.
    /// </summary>
    const int LeftRows = 4;

    /// <summary>
    /// The setting last touched, as <see cref="MeitouDifficultyPanel.DifficultyHelp"/> counts them (the sliders, then the ticks); -1 for
    /// none.
    /// </summary>
    int _touched = -1;

    /// <summary>
    /// Forgets the setting last touched: the page's panel opened or closed.
    /// </summary>
    public void Reset() => _touched = -1;

    /// <summary>
    /// Draws the page over the body and footer of the plate <paramref name="area"/>; true when Done was tapped.
    /// </summary>
    public bool Draw(KitCanvas canvas, PlayerInterface player, UiRect area)
    {
        float u = canvas.Scale;
        float top = area.Y + TouchPanelKit.Pad * u;
        var body = new UiRect(area.X + TouchPanelKit.Pad * u, top, area.Width - TouchPanelKit.Pad * 2f * u,
            TouchPanelKit.FooterTop(canvas, area) - TouchPanelKit.Gap * u - top);

        float y = DrawSliders(canvas, player.AdvancedOptions, body);
        y = DrawTicks(canvas, player.AdvancedOptions, body, y);
        DrawHelp(canvas, player, body with { Y = y, Height = body.Y + body.Height - y });

        bool custom = MeitouDifficultyPanel.HasCustomDifficulty(player.AdvancedOptions.NewGameOptions);
        if (TouchPanelKit.LeftButton(canvas, KitMotion.Id(scope, 1), area, Loc.Tr("Reset defaults"), disabled: !custom))
        {
            player.AdvancedOptions.NewGameOptions = new NewGameSettings();
            _touched = -1;
        }

        return TouchPanelKit.MainButton(canvas, KitMotion.Id(scope, 2), area, Loc.Tr("Done"));
    }

    /// <summary>
    /// The sliders in two columns across <paramref name="body"/>; returns the y under them.
    /// </summary>
    float DrawSliders(KitCanvas canvas, AdvancedOptions adv, UiRect body)
    {
        float u = canvas.Scale;
        float cellH = (NameHeight + SliderHeight * SliderScale) * u, pitch = cellH + CellGap * u;
        float colW = (body.Width - ColumnGap * u) * 0.5f;

        for (int i = 0; i < NewGameSettings.Options.Length; i++)
        {
            int column = i < LeftRows ? 0 : 1, row = i < LeftRows ? i : i - LeftRows;
            var cellR = new UiRect(body.X + column * (colW + ColumnGap * u), body.Y + row * pitch, colW, cellH);
            NoteTouch(canvas, cellR, i);
            DrawSlider(canvas, adv, i, cellR);
        }

        return body.Y + LeftRows * pitch;
    }

    /// <summary>
    /// Slider <paramref name="index"/>: its name, and under it the PC panel's stepped slider enlarged (0.05x steps, notched at 1x).
    /// </summary>
    void DrawSlider(KitCanvas canvas, AdvancedOptions adv, int index, UiRect r)
    {
        float u = canvas.Scale;
        var option = NewGameSettings.Options[index];
        var tokens = canvas.Tokens;
        float px = 26f * u;
        canvas.Renderer.DrawText(canvas.Renderer.FitText(Loc.Tr(option.Label), r.Width, px), r.X + 4f * u, r.Y, px,
            _touched == index ? tokens.PaperLight : tokens.Main);

        float value = adv.NewGameOptions[index];
        var controlR = new UiRect(r.X, r.Y + NameHeight * u, r.Width, r.Height - NameHeight * u);
        canvas.Scale = u * SliderScale;
        float next = canvas.SteppedSlider(KitMotion.Id(scope, 10 + index), controlR, value, option.Min, option.Max, 0.05f,
            MeitouDifficultyPanel.FormatMultiplier, mid: 1f, valueInk: MathF.Abs(value - 1f) > 0.001f ? tokens.BrassLight : tokens.PaperLight,
            valueWidth: 46f);
        canvas.Scale = u;

        if (MathF.Abs(next - value) > 0.001f) adv.NewGameOptions = adv.NewGameOptions.Set(index, next);
    }

    /// <summary>
    /// The ticks side by side across <paramref name="body"/> from <paramref name="y"/>; returns the y under them.
    /// </summary>
    float DrawTicks(KitCanvas canvas, AdvancedOptions adv, UiRect body, float y)
    {
        float u = canvas.Scale;
        int count = NewGameSettings.Ticks.Length;
        float width = (body.Width - ColumnGap * u * (count - 1)) / count;

        for (int i = 0; i < count; i++)
        {
            var tickR = new UiRect(body.X + i * (width + ColumnGap * u), y, width, TickHeight * u);
            bool on = adv.NewGameOptions.Ticked(i);
            NoteTouch(canvas, tickR, NewGameSettings.Options.Length + i);
            if (TouchPanelKit.Tick(canvas, KitMotion.Id(scope, 30 + i), tickR, Loc.Tr(NewGameSettings.Ticks[i].Label), on))
                adv.NewGameOptions = adv.NewGameOptions.SetTick(i, !on);
        }

        return y + (TickHeight + CellGap) * u;
    }

    /// <summary>
    /// Makes setting <paramref name="index"/> the one explained when a finger goes down in its box <paramref name="r"/>.
    /// </summary>
    void NoteTouch(KitCanvas canvas, UiRect r, int index)
    {
        if (canvas.Input.LeftJustPressed && !canvas.Input.BlockedByWindow && canvas.Input.PointerIn(r)) _touched = index;
    }

    /// <summary>
    /// The explanation of the setting last touched, wrapped into <paramref name="r"/> as far as it has room; nothing before a touch.
    /// </summary>
    void DrawHelp(KitCanvas canvas, PlayerInterface player, UiRect r)
    {
        if (_touched < 0) return;

        float u = canvas.Scale;
        float px = 20f * u, step = canvas.Renderer.LineHeight(px) + 3f * u;
        string body = MeitouDifficultyPanel.DifficultyHelp(player, _touched).Body;
        float y = r.Y;

        foreach (string line in canvas.Renderer.WrapText(body, r.Width - 8f * u, px))
        {
            if (y + step > r.Y + r.Height) return;

            canvas.Renderer.DrawText(line, r.X + 4f * u, y, px, canvas.Tokens.GreyedBright);
            y += step;
        }
    }
}
