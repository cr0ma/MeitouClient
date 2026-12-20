using System.Numerics;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Ui.Kit;
using Meitou.Simulation;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// The Meitou HUD laid out for a phone held sideways and fingers (<see cref="PlayerInterface.TouchUi"/>), in place of the inspector, squad
/// and command docks: name, money, speed and clock along the top, the menu at the top right, the medical readout at the bottom left with
/// the squad strip beside it, the floor stepper and the orders at the bottom right (docs/touch-hud.md).
/// </summary>
internal sealed class TouchHud
{
    /// <summary>
    /// The gap between the medical readout and the squad strip, and between the strip and what stands right of it, in design units.
    /// </summary>
    const float StripGap = 26f;

    /// <summary>
    /// The top row.
    /// </summary>
    readonly TouchTopBar _topBar = new();

    /// <summary>
    /// The menu button and its column.
    /// </summary>
    readonly TouchMenu _menu = new();

    /// <summary>
    /// The medical readout.
    /// </summary>
    readonly TouchVitals _vitals = new();

    /// <summary>
    /// The squad strip.
    /// </summary>
    readonly TouchSquadStrip _squad = new();

    /// <summary>
    /// The floor stepper and the orders.
    /// </summary>
    readonly TouchOrders _orders = new();

    /// <summary>
    /// Draws the touch HUD over a <paramref name="width"/> x <paramref name="height"/> viewport; the portraits sample
    /// <paramref name="portraitAtlas"/>. The open menu column stands where the floor stepper and the orders do, so it hides them, and
    /// opening it closes the orders panel.
    /// </summary>
    public void Draw(KitCanvas canvas, PlayerInterface player, int width, int height, SampledTexture? portraitAtlas, int atlasW, int atlasH)
    {
        float prevScale = canvas.Scale;
        var frame = TouchFrame.For(width, height, player.InterfaceSetting);
        canvas.Scale = frame.Unit;
        var portraits = new TouchPortraits(portraitAtlas, atlasW, atlasH, player.PortraitBar.MemberCellsById(), player.PortraitBar.PortraitSize);

        _topBar.Draw(canvas, player, frame);
        _menu.Draw(canvas, player, frame, _squad);
        if (_menu.Open) _orders.Open = false;
        else _orders.Draw(canvas, player, frame);

        var vitalsR = _vitals.Draw(canvas, player, frame, portraits);
        float stripLeft = vitalsR.Width > 0f ? (vitalsR.X + vitalsR.Width) / frame.Unit + StripGap : 52f;
        _squad.Draw(canvas, player, frame, stripLeft, _orders.LeftEdge(frame) - StripGap * frame.Unit, portraits);

        canvas.Scale = prevScale;
    }

    /// <summary>
    /// The squad member whose strip portrait lies under <paramref name="p"/>.
    /// </summary>
    public CharacterId? MemberAt(Vector2 p) => _squad.MemberAt(p);

    /// <summary>
    /// Forgets the drawn portraits: the HUD is hidden this frame.
    /// </summary>
    public void ForgetTiles() => _squad.ForgetTiles();
}
