using Meitou.Data.Ui;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// The touch HUD's medical readout at the bottom left for the lead character: a grid of three columns, each cell a medical row's name and
/// number, with a button over it that folds the grid down to the lead's portrait with the first row (blood) on its band.
/// </summary>
internal sealed class TouchVitals
{
    /// <summary>
    /// The grid's columns.
    /// </summary>
    const int Columns = 3;

    /// <summary>
    /// A humanoid's nine rows in the grid's reading order, by their place in the medical panel's order (blood; head, torso, arms, legs, left
    /// before right, docs/game/character-stats.md "Part order"; hunger): the left column holds blood, hunger and head, the other two the chest
    /// and stomach over the left and right limbs.
    /// </summary>
    static readonly int[] HumanoidOrder = [0, 2, 3, 8, 4, 5, 1, 6, 7];

    /// <summary>
    /// The lead's medical rows this frame.
    /// </summary>
    readonly List<PlayerInterface.MedicalRow> _rows = new(12);

    /// <summary>
    /// Whether the grid is folded down to the portrait.
    /// </summary>
    public bool Collapsed { get; set; }

    /// <summary>
    /// Draws the readout; returns the box it takes along the bottom edge (empty without a lead), which the squad strip sits beside.
    /// </summary>
    public UiRect Draw(KitCanvas canvas, PlayerInterface player, TouchFrame frame, in TouchPortraits portraits)
    {
        _rows.Clear();
        if (player.Lead() is not { Body: { } body } lead) return default;

        player.HudPanels.AddCharacterRows(_rows, lead, body);
        if (_rows.Count == 0) return default;

        return Collapsed ? DrawPortrait(canvas, frame, lead, portraits) : DrawGrid(canvas, frame);
    }

    /// <summary>
    /// Draws the folded readout: the lead's portrait with the first row on its band, and the button that unfolds the grid over it.
    /// </summary>
    UiRect DrawPortrait(KitCanvas canvas, TouchFrame frame, Simulation.CharacterSnapshot lead, in TouchPortraits portraits)
    {
        var portraitR = frame.BottomLeft(52f, 904f, 126f, 126f);
        var (picture, uv) = portraits.Of(lead.Id);
        var first = _rows[0];
        bool hurt = InspectorDock.ToSpec(first).RateBad;
        bool downed = lead.Body is { Unconscious: true } or { Dead: true };

        canvas.Input.RegisterHitArea(portraitR);
        TouchKit.Portrait(canvas, portraitR, picture, uv, first.Name, first.Value, hurt: hurt, downed: downed);
        if (TouchKit.Button(canvas, KitMotion.Id(0x710u), frame.BottomLeft(52f, 852f, 126f, 47f), TouchGlyph.Up)) Collapsed = false;

        return portraitR;
    }

    /// <summary>
    /// Draws the grid, its last line on the bottom margin, and the button that folds it over its top left.
    /// </summary>
    UiRect DrawGrid(KitCanvas canvas, TouchFrame frame)
    {
        const float cellW = 184f, cellH = 43f, pitchX = 188f, pitchY = 47.5f, bottom = 1030f;
        int lines = (_rows.Count + Columns - 1) / Columns;
        float top = bottom - lines * pitchY + (pitchY - cellH);

        for (int i = 0; i < _rows.Count; i++)
        {
            var cellR = frame.BottomLeft(52f + i % Columns * pitchX, top + i / Columns * pitchY, cellW, cellH);
            DrawCell(canvas, cellR, _rows[RowAt(i)]);
        }

        if (TouchKit.Button(canvas, KitMotion.Id(0x710u), frame.BottomLeft(52f, top - 5f - 78f, 126f, 78f), TouchGlyph.Down)) Collapsed = true;

        return frame.BottomLeft(52f, top, pitchX * (Columns - 1) + cellW, bottom - top);
    }

    /// <summary>
    /// The medical row shown in grid cell <paramref name="cell"/>: <see cref="HumanoidOrder"/> for nine rows ending in hunger, else the panel's
    /// own order (another anatomy, a code mod's meter).
    /// </summary>
    int RowAt(int cell) => _rows.Count == HumanoidOrder.Length && _rows[^1].Hunger ? HumanoidOrder[cell] : cell;

    /// <summary>
    /// Draws one cell: the row's name at the left and its number at the right, the number in the danger ink while the row worsens.
    /// </summary>
    static void DrawCell(KitCanvas canvas, UiRect r, PlayerInterface.MedicalRow row)
    {
        float u = canvas.Scale;
        float px = 20f * u;
        var spec = InspectorDock.ToSpec(row);
        canvas.Input.RegisterHitArea(r);
        canvas.Renderer.Rect(r, UiTokens.Rgba(24, 20, 18, 0.94f), 2f * u, canvas.Tokens.Secondary with { W = 0.90f }, 2f * u);

        var textR = new UiRect(r.X + 12f * u, r.Y, r.Width - 24f * u, r.Height);
        float valueW = canvas.Renderer.MeasureText(spec.ValueText, px);
        string label = canvas.Renderer.FitText(spec.Label, textR.Width - valueW - 8f * u, px);

        canvas.Renderer.DrawText(label, textR.X, textR.Y + (textR.Height - canvas.Renderer.LineHeight(px)) * 0.5f, px, canvas.Tokens.Main);
        canvas.DrawRightText(spec.ValueText, textR, px, spec.RateBad ? canvas.Tokens.BadBright : canvas.Tokens.PaperLight);
    }
}
