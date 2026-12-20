using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Localisation;
using Meitou.Simulation;
using Meitou.Simulation.Player;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// The touch HUD's right edge under the menu: the floor stepper (up, <c>Floor N</c>, down) and the ORD button, which opens the orders panel
/// beside it: the seven stance toggles, the run speed stepper, RESCUE, MEDIC and PROSPECT. The orders are the command dock's
/// (<see cref="CommandDock"/>); a long press on RESCUE or MEDIC gives the order as a lasting job, as Shift with the mouse.
/// </summary>
internal sealed class TouchOrders
{
    /// <summary>
    /// The panel's design box.
    /// </summary>
    static readonly (float X, float Y, float W, float H) Panel = (1842f, 302f, 380f, 728f);

    /// <summary>
    /// The distance between two panel rows' top edges in design units.
    /// </summary>
    const float RowPitch = 100f;

    /// <summary>
    /// A panel row's height in design units.
    /// </summary>
    const float RowHeight = 94f;

    /// <summary>
    /// A half-width panel cell's width in design units; a full row is two and the gap.
    /// </summary>
    const float CellWidth = 170f;

    /// <summary>
    /// The gap between a row's two cells in design units.
    /// </summary>
    const float CellGap = 6f;

    /// <summary>
    /// Whether the orders panel is open.
    /// </summary>
    public bool Open { get; set; }

    /// <summary>
    /// The screen x of the left edge of what this draws along the bottom: the open panel's, else the button column's.
    /// </summary>
    public float LeftEdge(TouchFrame frame) => frame.BottomRight(Open ? Panel.X : 2246f, 0f, 0f, 0f).X;

    /// <summary>
    /// Draws the floor stepper, the ORD button and the open panel.
    /// </summary>
    public void Draw(KitCanvas canvas, PlayerInterface player, TouchFrame frame)
    {
        DrawFloor(canvas, player, frame);

        var ordR = frame.BottomRight(2246f, 904f, 126f, 126f);
        bool toggled = Open
            ? TouchKit.Button(canvas, KitMotion.Id(0x730u), ordR, TouchGlyph.Close)
            : TouchKit.Button(canvas, KitMotion.Id(0x730u), ordR, Loc.Tr("ORD")).Tapped;
        if (toggled) Open = !Open;
        if (!Open) return;

        var panelR = frame.BottomRight(Panel.X, Panel.Y, Panel.W, Panel.H);
        canvas.Input.RegisterHitArea(panelR);
        TouchKit.Panel(canvas, panelR);
        DrawStances(canvas, player, frame);
        DrawRunSpeed(canvas, player, frame);
        DrawJobs(canvas, player, frame);
    }

    /// <summary>
    /// Draws the floor stepper: up, the <c>Floor N</c> readout on paper, down (no lower than floor 0).
    /// </summary>
    static void DrawFloor(KitCanvas canvas, PlayerInterface player, TouchFrame frame)
    {
        int floor = player.Floor?.Get() ?? 0;
        if (TouchKit.Button(canvas, KitMotion.Id(0x731u), frame.BottomRight(2246f, 656f, 126f, 84f), TouchGlyph.Up))
            CommandDock.StepFloor(player, floor, 1);
        if (TouchKit.Button(canvas, KitMotion.Id(0x732u), frame.BottomRight(2246f, 804f, 126f, 84f), TouchGlyph.Down, disabled: floor <= 0))
            CommandDock.StepFloor(player, floor, -1);

        var readoutR = frame.BottomRight(2246f, 744f, 126f, 56f);
        canvas.Input.RegisterHitArea(readoutR);
        canvas.PaperCard(readoutR, dropShadow: false);
        canvas.DrawCenteredText(Loc.Tr("Floor {1}", floor), readoutR, 22f * canvas.Scale, canvas.Tokens.Secondary);
    }

    /// <summary>
    /// The box of panel row <paramref name="row"/>'s cell <paramref name="column"/> (0 or 1), or of the whole row when <paramref name="whole"/>.
    /// </summary>
    static UiRect Cell(TouchFrame frame, int row, int column, bool whole = false) =>
        frame.BottomRight(Panel.X + 16f + column * (CellWidth + CellGap), Panel.Y + 16f + row * RowPitch,
            whole ? CellWidth * 2f + CellGap : CellWidth, RowHeight);

    /// <summary>
    /// Draws the stance toggles in the panel's first four rows, two to a row and the last one (sneak) a whole row; they show the first
    /// selected character's stances and toggle the selection's.
    /// </summary>
    static void DrawStances(KitCanvas canvas, PlayerInterface player, TouchFrame frame)
    {
        var own = player.Selected().FirstOrDefault() ?? player.Lead();
        bool hasSelected = player.Selected().Count > 0;
        var orders = own?.Orders ?? CharacterOrders.None;
        var stances = CommandDock.Stances;

        for (int i = 0; i < stances.Length; i++)
        {
            bool last = i == stances.Length - 1 && i % 2 == 0;
            var cellR = Cell(frame, i / 2, i % 2, whole: last);
            bool isOn = (orders & stances[i].Order) != 0;
            if (Toggle(canvas, KitMotion.Id(0x733u, i), cellR, Loc.Tr(stances[i].Label), isOn, disabled: !hasSelected))
                CommandDock.ToggleStance(player, stances[i].Order);
        }
    }

    /// <summary>
    /// Draws a stance toggle: a forged button, sunk while on, with a status pip before its label; true when tapped.
    /// </summary>
    static bool Toggle(KitCanvas canvas, ulong id, UiRect r, string label, bool isOn, bool disabled)
    {
        float u = canvas.Scale;
        var press = TouchKit.Frame(canvas, id, r, selected: isOn, disabled);
        var d = press.DrawRect;

        float pip = 12f * u;
        var pipR = new UiRect(d.X + 18f * u, d.Y + (d.Height - pip) * 0.5f, pip, pip);
        if (isOn)
            canvas.Renderer.Rect(pipR, UiTokens.Hex(0xf4efe2, 1f), pip * 0.5f);
        else
            canvas.Renderer.Rect(pipR, UiTokens.Rgba(12, 9, 8, 0.90f), pip * 0.5f, canvas.Tokens.Main with { W = 0.30f }, 1.5f * u);

        float px = 22f * u;
        float textX = pipR.X + pip + 14f * u;
        string fitted = canvas.Renderer.FitText(label, d.X + d.Width - textX - 8f * u, px, 0.6f * u, uppercase: true);
        var ink = isOn && !disabled ? UiTokens.Hex(0xfff5e0) : press.Ink;
        canvas.Renderer.DrawText(fitted, textX, d.Y + (d.Height - canvas.Renderer.LineHeight(px)) * 0.5f, px, ink, 0.6f * u, uppercase: true);
        return press.Tapped;
    }

    /// <summary>
    /// Draws the run speed stepper in the panel's fifth row: back, the selection's mode on paper (a tap steps it forward), forward.
    /// </summary>
    static void DrawRunSpeed(KitCanvas canvas, PlayerInterface player, TouchFrame frame)
    {
        const float arrowW = 94f;
        var rowR = (X: Panel.X + 16f, Y: Panel.Y + 16f + 4 * RowPitch, W: CellWidth * 2f + CellGap);
        var own = player.Selected().FirstOrDefault() ?? player.Lead();
        bool hasSelected = player.Selected().Count > 0;

        if (TouchKit.Button(canvas, KitMotion.Id(0x734u, 0), frame.BottomRight(rowR.X, rowR.Y, arrowW, RowHeight), TouchGlyph.Left,
            disabled: !hasSelected))
            CommandDock.StepRunSpeed(player, -1);
        if (TouchKit.Button(canvas, KitMotion.Id(0x734u, 1), frame.BottomRight(rowR.X + rowR.W - arrowW, rowR.Y, arrowW, RowHeight),
            TouchGlyph.Right, disabled: !hasSelected))
            CommandDock.StepRunSpeed(player, 1);

        var midR = frame.BottomRight(rowR.X + arrowW + CellGap, rowR.Y, rowR.W - (arrowW + CellGap) * 2f, RowHeight);
        canvas.Input.RegisterHitArea(midR);
        canvas.PaperCard(midR, dropShadow: false);
        DrawRunSpeedMode(canvas, midR, Math.Clamp((int)(own?.RunSpeed ?? 0), 0, 3));
        if (hasSelected && canvas.Input.Interact(KitMotion.Id(0x734u, 2), midR).Clicked) CommandDock.StepRunSpeed(player, 1);
    }

    /// <summary>
    /// Draws run speed mode <paramref name="mode"/> centred in <paramref name="r"/>: its icon in the paper's ink, or its name without the icons.
    /// </summary>
    static void DrawRunSpeedMode(KitCanvas canvas, UiRect r, int mode)
    {
        if (canvas.Renderer.Atlas.RunSpeedIconStrip is not { } strip)
        {
            canvas.DrawCenteredText(CommandDock.RunLabel(mode), r, 22f * canvas.Scale, canvas.Tokens.Secondary, uppercase: true);
            return;
        }

        float size = 56f * canvas.Scale;
        var iconR = new UiRect(r.X + (r.Width - size) * 0.5f, r.Y + (r.Height - size) * 0.5f, size, size);
        canvas.Renderer.Texture(strip, iconR, new Vector4(mode * 0.25f, 0f, (mode + 1) * 0.25f, 1f), canvas.Tokens.Secondary);
    }

    /// <summary>
    /// Draws RESCUE and MEDIC in the panel's sixth row and PROSPECT in its last.
    /// </summary>
    static void DrawJobs(KitCanvas canvas, PlayerInterface player, TouchFrame frame)
    {
        var own = player.Selected().FirstOrDefault() ?? player.Lead();
        bool hasSelected = player.Selected().Count > 0;
        bool prospecting = player.FaithfulScreens.IsOpen("prospect");

        var rescue = TouchKit.Button(canvas, KitMotion.Id(0x735u, 0), Cell(frame, 5, 0), Loc.Tr("RESCUE"), own?.Body?.RescueJob == true, !hasSelected);
        if (rescue.Tapped || rescue.LongPressed) CommandDock.ToggleRescue(player, rescue.LongPressed);

        var medic = TouchKit.Button(canvas, KitMotion.Id(0x735u, 1), Cell(frame, 5, 1), Loc.Tr("MEDIC"), own?.Body?.MedicJob == true, !hasSelected);
        if (medic.Tapped || medic.LongPressed) CommandDock.ToggleMedic(player, medic.LongPressed);

        if (TouchKit.Button(canvas, KitMotion.Id(0x735u, 2), Cell(frame, 6, 0, whole: true), Loc.Tr("PROSPECT"), prospecting,
            !hasSelected && !prospecting).Tapped)
            player.Prospecting.ProspectAction();
    }
}
