using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Localisation;
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// The touch HUD's squad strip along the bottom, beside the medical readout: a tab per squad over a plate of the active squad's portraits,
/// then MANAGE (the overview's squads tab) and a close button. The menu's SQD entry opens it. A tap on a portrait selects that member alone,
/// a long press adds it to or takes it out of the selection, a double tap brings the camera to it. Members beyond the strip's room are on
/// further pages, which a button after the portraits steps through.
/// </summary>
internal sealed class TouchSquadStrip
{
    /// <summary>
    /// The overview window's squads tab.
    /// </summary>
    const int SquadsTab = 4;

    /// <summary>
    /// A portrait's side in design units.
    /// </summary>
    const float Tile = 123f;

    /// <summary>
    /// The distance between two portraits' left edges in design units.
    /// </summary>
    const float TilePitch = 138f;

    /// <summary>
    /// The plate's design width besides its portraits: the paddings, MANAGE and the close button.
    /// </summary>
    const float FixedWidth = 20f + 8f + 167f + 13f + 126f + 19f;

    /// <summary>
    /// The page button's design width with the gap before it.
    /// </summary>
    const float PagerWidth = 78f + 8f;

    /// <summary>
    /// The portraits drawn last frame, for <see cref="MemberAt"/>.
    /// </summary>
    readonly List<(UiRect Rect, CharacterId Id)> _tiles = [];

    /// <summary>
    /// The page of members shown, from 0.
    /// </summary>
    int _page;

    /// <summary>
    /// Whether the strip is shown.
    /// </summary>
    public bool Open { get; set; }

    /// <summary>
    /// Draws the strip from <paramref name="left"/> (design units from the screen's left edge) to at most <paramref name="right"/> (a screen
    /// x); nothing while closed or without squads.
    /// </summary>
    public void Draw(KitCanvas canvas, PlayerInterface player, TouchFrame frame, float left, float right, in TouchPortraits portraits)
    {
        _tiles.Clear();
        if (!Open) return;

        var members = player.PortraitBar.SquadBarMembers();
        var squads = player.SquadWindows.SquadTabSquads();
        if (members.Count == 0 && squads.Count == 0) return;

        float room = (right - left * frame.Unit) / frame.Unit - FixedWidth;
        int fit = Math.Max(1, (int)(room / TilePitch));
        bool paged = members.Count > fit;
        if (paged) fit = Math.Max(1, (int)((room - PagerWidth) / TilePitch));

        int pages = Math.Max(1, (members.Count + fit - 1) / fit);
        _page = Math.Clamp(_page, 0, pages - 1);
        int shown = Math.Clamp(members.Count - _page * fit, 0, fit);
        float width = FixedWidth + shown * TilePitch + (paged ? PagerWidth : 0f);

        var plateR = frame.BottomLeft(left, 864f, width, 166f);
        DrawTabs(canvas, player, frame, squads, left, plateR.Width / frame.Unit);
        DrawPlate(canvas, plateR);
        DrawTiles(canvas, player, frame, members, _page * fit, shown, left + 20f, portraits);
        DrawButtons(canvas, player, frame, left + width - FixedWidth + 20f + 8f - (paged ? PagerWidth : 0f), paged, pages);
    }

    /// <summary>
    /// The member whose portrait lies under <paramref name="p"/> (an item dragged onto the portrait goes to that member).
    /// </summary>
    public CharacterId? MemberAt(Vector2 p)
    {
        foreach (var (rect, id) in _tiles)
            if (rect.Contains(p.X, p.Y)) return id;

        return null;
    }

    /// <summary>
    /// Forgets the drawn portraits: the strip is not drawn this frame.
    /// </summary>
    public void ForgetTiles() => _tiles.Clear();

    /// <summary>
    /// Draws the strip's plate: the rust plate with the paper the portraits stand on.
    /// </summary>
    static void DrawPlate(KitCanvas canvas, UiRect plateR)
    {
        float u = canvas.Scale;
        canvas.Input.RegisterHitArea(plateR);
        TouchKit.Panel(canvas, plateR);

        var paperR = new UiRect(plateR.X + 9f * u, plateR.Y + 9f * u, plateR.Width - 18f * u, plateR.Height - 18f * u);
        canvas.PaperCard(paperR, dropShadow: false);
    }

    /// <summary>
    /// Draws a tab per squad over the plate's top edge from <paramref name="left"/>, sharing <paramref name="width"/> when they do not fit; a
    /// tap makes that squad the active one.
    /// </summary>
    static void DrawTabs(KitCanvas canvas, PlayerInterface player, TouchFrame frame, List<SquadView> squads, float left, float width)
    {
        if (squads.Count == 0) return;

        const float gap = 6f;
        float tabW = MathF.Min(218f, (width - gap * (squads.Count - 1)) / squads.Count);
        int active = player.Session.CurrentSnapshot.ActiveSquad;

        for (int i = 0; i < squads.Count; i++)
        {
            var tabR = frame.BottomLeft(left + i * (tabW + gap), 808f, tabW, 58f);
            bool isActive = squads[i].Id == active;
            var press = TouchKit.Button(canvas, KitMotion.Id(0x720u, i), tabR, player.ShownName(squads[i]), isActive, size: 20f);
            if (press.Tapped && !isActive) player.Say(new ActiveSquadCommand(squads[i].Id) { Tick = player.Session.CommandTick });
        }
    }

    /// <summary>
    /// Draws <paramref name="count"/> members' portraits from member <paramref name="first"/>, the first at design x <paramref name="left"/>.
    /// </summary>
    void DrawTiles(KitCanvas canvas, PlayerInterface player, TouchFrame frame, IReadOnlyList<CharacterSnapshot> members, int first, int count,
        float left, in TouchPortraits portraits)
    {
        var cam = player.Session.Camera.Current;
        for (int i = 0; i < count; i++)
        {
            var m = members[first + i];
            var tileR = frame.BottomLeft(left + i * TilePitch, 885f, Tile, Tile);
            var (picture, uv) = portraits.Of(m.Id);
            bool downed = m.Body is { Dead: true } or { Unconscious: true } || !m.CarriedBy.IsNone || m.InBed;
            bool hurt = m.CombatMode || PortraitBar.InDangerAway(m, cam.Eye, cam.Target) || (!downed && m.Threatened);

            var (_, _, tapped, doubleTapped, longPressed) = canvas.Input.Interact(KitMotion.Id(0x721u, first + i), tileR, focusable: true);
            TouchKit.Portrait(canvas, tileR, picture, uv, player.ShownName(m, ShownPlace.Squad), selected: m.Selected, hurt: hurt, downed: downed);
            _tiles.Add((tileR, m.Id));

            if (doubleTapped) player.FocusMember(m.Id, false);
            else if (longPressed) player.Select([m.Id], additive: true, toggle: true);
            else if (tapped) player.Select([m.Id], additive: false, toggle: true);
        }
    }

    /// <summary>
    /// Draws the buttons after the portraits from design x <paramref name="left"/>: the page button while <paramref name="paged"/>, MANAGE
    /// and close.
    /// </summary>
    void DrawButtons(KitCanvas canvas, PlayerInterface player, TouchFrame frame, float left, bool paged, int pages)
    {
        if (paged)
        {
            if (TouchKit.Button(canvas, KitMotion.Id(0x722u), frame.BottomLeft(left, 885f, 78f, Tile), TouchGlyph.Right)) _page = (_page + 1) % pages;
            left += PagerWidth;
        }

        bool managing = player.FaithfulScreens.IsOpen("overview") && player.FaithfulScreens.GetTab("overview", "TabsMain") == SquadsTab;
        if (TouchKit.Button(canvas, KitMotion.Id(0x723u), frame.BottomLeft(left, 885f, 167f, Tile), Loc.Tr("MANAGE"), managing).Tapped)
            CommandDock.ToggleOverviewTab(player, SquadsTab);
        if (TouchKit.Button(canvas, KitMotion.Id(0x724u), frame.BottomLeft(left + 167f + 13f, 885f, 126f, Tile), TouchGlyph.Close)) Open = false;
    }
}
