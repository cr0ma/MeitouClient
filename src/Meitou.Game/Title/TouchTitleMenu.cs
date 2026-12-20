using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud.Touch;

namespace Meitou.Game.Title;

/// <summary>
/// The Meitou title's main menu for a phone and fingers (<see cref="PlayerInterface.TouchUi"/>; docs/touch-hud.md "Main menu"), in the touch
/// HUD's design units (<see cref="TouchFrame"/>): a column of plate buttons at the left (CONTINUE with the newest save's name and time under
/// it, NEW GAME, LOAD GAME, MULTIPLAYER, OPTIONS) and CREDITS, FEEDBACK, EXIT in a row at the bottom right. As in <see cref="TitleMenu"/> the
/// plates are baked from the game's Button1Skin and drawn as images, and the title's own buttons stay in place, invisible, as the hit targets.
/// The panels these open (<see cref="TouchNewGamePanel"/>, <see cref="TouchLoadPanel"/>) stand in <see cref="PanelArea"/>, right of the column.
/// </summary>
sealed class TouchTitleMenu(PlayerInterface player)
{
    /// <summary>
    /// The texture name stem of the baked plates; a plate's name adds its size and whether it is lit.
    /// </summary>
    const string PlateStem = "meitou:touch-title:plate:";

    /// <summary>
    /// The column's design left edge and width.
    /// </summary>
    const float ColumnLeft = 52f, ColumnWidth = 503f;

    /// <summary>
    /// The Continue button's design top and height.
    /// </summary>
    const float ContinueTop = 230f, ContinueHeight = 176f;

    /// <summary>
    /// A column button's design height.
    /// </summary>
    const float ColumnButton = 125f;

    /// <summary>
    /// The bottom row's design top and its buttons' size.
    /// </summary>
    const float RowTop = 927f, RowWidth = 219f, RowHeight = 103f;

    /// <summary>
    /// The column's buttons under Continue: widget, caption, design top and the screen that lights the button while open.
    /// </summary>
    static readonly (string Widget, string Caption, float Top, string? Screen)[] Column =
    [
        ("NewGameButton", "NEW GAME", 436f, "new-game"), ("LoadGameButton", "LOAD GAME", 593f, "load"),
        (Multiplayer.MultiplayerLayouts.TitleButton, "MULTIPLAYER", 748f, "multiplayer"), ("OptionsButton", "OPTIONS", 904f, null),
    ];

    /// <summary>
    /// The bottom row's title buttons: widget, caption and design left edge. FEEDBACK stands between them (<see cref="FeedbackBox"/>).
    /// </summary>
    static readonly (string Widget, string Caption, float Left)[] Row = [("CreditsButton", "CREDITS", 1680f), ("ExitButton", "EXIT", 2152f)];

    /// <summary>
    /// The design size of a column caption, of a bottom row caption, and of CONTINUE.
    /// </summary>
    const float CaptionSize = 37f, RowCaptionSize = 31f, ContinueSize = 47f;

    /// <summary>
    /// The most characters of a save's name shown under CONTINUE: what the button's width holds at the line's size.
    /// </summary>
    const int ContinueNameLength = 28;

    /// <summary>
    /// The unit the plates were baked at (<see cref="ArtReady"/>).
    /// </summary>
    float _artUnit;

    /// <summary>
    /// This frame's touch frame.
    /// </summary>
    TouchFrame Frame => TouchFrame.For(player.Width, player.Height, player);

    /// <summary>
    /// The box right of the column that the touch panels (new game, load and import) fill.
    /// </summary>
    internal static UiRect PanelArea(TouchFrame frame)
    {
        var left = frame.TopLeft(812f, 50f, 0f, 980f);
        float right = frame.TopRight(2372f, 0f, 0f, 0f).X;
        return left with { Width = right - left.X, Height = frame.Height - left.Y * 2f };
    }

    /// <summary>
    /// The box of the FEEDBACK button in the bottom row.
    /// </summary>
    internal UiRect FeedbackBox() => Frame.BottomRight(1916f, RowTop, RowWidth, RowHeight);

    /// <summary>
    /// Where each title button goes (Continue when there is a save), for the bindings and the drawing alike.
    /// </summary>
    internal Dictionary<string, UiRect> Layout(bool card)
    {
        var frame = Frame;
        var at = new Dictionary<string, UiRect>(StringComparer.Ordinal);
        if (card) at["ContinueButton"] = frame.BottomLeft(ColumnLeft, ContinueTop, ColumnWidth, ContinueHeight);
        foreach (var (widget, _, top, _) in Column) at[widget] = frame.BottomLeft(ColumnLeft, top, ColumnWidth, ColumnButton);
        foreach (var (widget, _, left) in Row) at[widget] = frame.BottomRight(left, RowTop, RowWidth, RowHeight);

        return at;
    }

    /// <summary>
    /// Replaces the title buttons' looks with the touch menu's (their bounds and actions stay, invisible) and makes Continue the screen's
    /// default. Leaves the plain buttons until the plates are baked.
    /// </summary>
    internal void Decorate(List<UiControl> controls)
    {
        if (!ArtReady()) return;

        var art = new List<UiControl>();
        for (int i = 0; i < controls.Count; i++)
        {
            var c = controls[i];
            if (c.Type != "Button" || CaptionOf(c.Name) is not { } caption) continue;

            bool lit = c.Enabled && (c.Bounds.Contains(player.Mouse.X, player.Mouse.Y) || IsOpen(c.Name));
            AddPlate(art, c, lit, IsOpen(c.Name));
            if (c.Name == "ContinueButton") AddContinueText(art, c.Bounds);
            else AddCaption(art, c, caption, lit);

            controls[i] = TitleMenu.Hollow(c);
            if (c.Name == "ContinueButton")
                controls[i] = controls[i] with { Properties = new Dictionary<string, string>(c.Properties) { ["DefaultAction"] = "true" } };
        }

        // Drawn first: the buttons themselves are only hit targets now.
        controls.InsertRange(0, art);
    }

    /// <summary>
    /// The caption of title button <paramref name="widget"/>; null for a control that is not the menu's.
    /// </summary>
    static string? CaptionOf(string widget)
    {
        if (widget == "ContinueButton") return "CONTINUE";
        if (Array.FindIndex(Column, b => b.Widget == widget) is >= 0 and var column) return Column[column].Caption;
        if (Array.FindIndex(Row, b => b.Widget == widget) is >= 0 and var row) return Row[row].Caption;

        return null;
    }

    /// <summary>
    /// Whether the screen that button <paramref name="widget"/> opens is open; LOAD GAME's panel has the import screen as its second tab.
    /// </summary>
    bool IsOpen(string widget)
    {
        if (Array.FindIndex(Column, b => b.Widget == widget) is not (>= 0 and var i) || Column[i].Screen is not { } screen) return false;

        return player.FaithfulScreens.IsOpen(screen) || screen == "load" && player.FaithfulScreens.IsOpen("import");
    }

    /// <summary>
    /// Adds button <paramref name="c"/>'s plate, the lit one when <paramref name="lit"/>; the plate of the button whose panel is
    /// <paramref name="open"/> is the plain one darkened, under its lit caption.
    /// </summary>
    void AddPlate(List<UiControl> art, UiControl c, bool lit, bool open)
    {
        var size = SizeOf(c.Name);
        string colour = open ? "0.55 0.55 0.55 1"
            : c.Enabled ? "1 1 1 1"
            : "0.65 0.65 0.65 1";
        art.Add(TitleMenu.ArtImage("TouchTitlePlate" + c.Name, c.Bounds, PlateName(size.Width, size.Height, lit && !open), colour: colour));
    }

    /// <summary>
    /// Adds a button's caption, centred.
    /// </summary>
    void AddCaption(List<UiControl> art, UiControl c, string caption, bool lit)
    {
        var ink = !c.Enabled ? TitleMenu.InkGreyed : lit ? TitleMenu.InkLit : TitleMenu.InkMain;
        float size = Array.FindIndex(Row, b => b.Widget == c.Name) >= 0 ? RowCaptionSize : CaptionSize;
        art.Add(TitleMenu.ArtText("TouchTitleLabel" + c.Name, c.Bounds, TitleMenu.UpperTr(caption), size * _artUnit, ink, "Center"));
    }

    /// <summary>
    /// Adds Continue's lines into <paramref name="b"/>: CONTINUE, under it the newest save's name, cut to the button's width, and under
    /// that the local time it was written, in the system's short date and time.
    /// </summary>
    void AddContinueText(List<UiControl> art, UiRect b)
    {
        float u = _artUnit;
        var titleR = new UiRect(b.X, b.Y + 30f * u, b.Width, 50f * u);
        art.Add(TitleMenu.ArtText("TouchTitleContinue", titleR, TitleMenu.UpperTr("CONTINUE"), ContinueSize * u, TitleMenu.InkLit, "Center"));
        if (player.Frontend.ContinueSlot is not { } slot) return;

        var nameR = new UiRect(b.X + 16f * u, b.Y + 88f * u, b.Width - 32f * u, 34f * u);
        var timeR = nameR with { Y = b.Y + 124f * u, Height = 30f * u };
        string name = slot.Name.Length > ContinueNameLength ? string.Concat(slot.Name.AsSpan(0, ContinueNameLength - 1), "…") : slot.Name;
        string time = slot.ModifiedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

        art.Add(TitleMenu.ArtText("TouchTitleSaveLine", nameR, name, 26f * u, TitleMenu.InkMain, "Center"));
        art.Add(TitleMenu.ArtText("TouchTitleSaveTime", timeR, time, 22f * u, TitleMenu.InkMain, "Center"));
    }

    /// <summary>
    /// The design size of button <paramref name="widget"/>.
    /// </summary>
    static (float Width, float Height) SizeOf(string widget) =>
        widget == "ContinueButton" ? (ColumnWidth, ContinueHeight)
        : Array.FindIndex(Row, b => b.Widget == widget) >= 0 ? (RowWidth, RowHeight)
        : (ColumnWidth, ColumnButton);

    /// <summary>
    /// The texture name of the plate of a design size, lit or not.
    /// </summary>
    static string PlateName(float width, float height, bool lit) =>
        string.Create(CultureInfo.InvariantCulture, $"{PlateStem}{width:0}x{height:0}{(lit ? ":lit" : "")}");

    /// <summary>
    /// Whether the plates are on the GPU at this frame's unit; bakes and uploads the three sizes, plain and lit, when not.
    /// </summary>
    bool ArtReady()
    {
        if (player.UiTextures is not { } textures) return false;

        float u = Frame.Unit;
        if (_artUnit == u && textures.HasTexture(PlateName(RowWidth, RowHeight, lit: true))) return true;
        if (player.UiAtlas() is not { } atlas) return false;

        (float Width, float Height)[] sizes = [(ColumnWidth, ContinueHeight), (ColumnWidth, ColumnButton), (RowWidth, RowHeight)];
        foreach (var (width, height) in sizes)
        {
            int w = Math.Max(1, (int)MathF.Round(width * u)), h = Math.Max(1, (int)MathF.Round(height * u));
            var plain = MenuArt.Plate(atlas, TitleMenu.PlateSkin, w, h, u, 0.76f, cornerRadius: 0);
            var lit = MenuArt.Plate(atlas, TitleMenu.PlateSkin, w, h, u, 0.92f, cornerRadius: 0);
            textures.SetImage(PlateName(width, height, lit: false), plain, srgb: false);
            textures.SetImage(PlateName(width, height, lit: true), lit, srgb: false);
        }

        _artUnit = u;
        return true;
    }
}
