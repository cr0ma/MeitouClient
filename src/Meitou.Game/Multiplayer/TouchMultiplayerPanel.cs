using Meitou.Data.Ui;
using Meitou.Game.Title;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud.Touch;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Multiplayer;

/// <summary>
/// The Multiplayer window for a phone and fingers (<see cref="PlayerInterface.TouchUi"/>; docs/touch-hud.md "Main menu"), drawn by
/// <see cref="MeitouMultiplayerWindow"/> in place of its desktop layout: HOST GAME and JOIN GAME tabs over a list dragged with a finger (the games
/// to host, or the servers joined last) and a column with the page's choices, the player's name and the status. The server's limits, port, start
/// and admin password are the desktop layout's, which Advanced options opens.
/// </summary>
internal sealed class TouchMultiplayerPanel
{
    /// <summary>
    /// The widget ids: the tabs, the list's scroll, the mode and connection buttons, the footer's buttons.
    /// </summary>
    static readonly ulong IdHostTab = KitMotion.Id(0x9300u), IdJoinTab = KitMotion.Id(0x9301u), IdScroll = KitMotion.Id(0x9302u),
        IdCoop = KitMotion.Id(0x9303u), IdClans = KitMotion.Id(0x9304u), IdAdvanced = KitMotion.Id(0x9305u), IdCancel = KitMotion.Id(0x9306u),
        IdGo = KitMotion.Id(0x9307u);

    /// <summary>
    /// The id scopes of the list's rows and of the connection buttons.
    /// </summary>
    const uint RowScope = 0x9310u, TransportScope = 0x9311u;

    /// <summary>
    /// The design heights of a tab, a list row, a caption, a text box and a choice button; the gap between two tabs or buttons.
    /// </summary>
    const float TabHeight = 126f, RowHeight = 126f, CaptionHeight = 44f, BoxHeight = 96f, ChoiceHeight = 110f, SmallGap = 13f;

    /// <summary>
    /// The list's finger scrolling.
    /// </summary>
    readonly TouchDragScroll _scroll = new(IdScroll);

    /// <summary>
    /// The panel's rise above an on-screen keyboard while its name or address is edited.
    /// </summary>
    readonly KeyboardLift _keyboardLift = new();

    /// <summary>
    /// The page drawn last frame (true: Host), to put the list back at its top when the page changes.
    /// </summary>
    bool _shownHostPage = true;

    /// <summary>
    /// Advanced options is open: the desktop layout stands in for the panel until the window closes.
    /// </summary>
    public bool Advanced { get; set; }

    /// <summary>
    /// Draws the panel in a <paramref name="width"/> x <paramref name="height"/> viewport.
    /// </summary>
    public void Draw(KitCanvas canvas, PlayerInterface player, MultiplayerDialog dialog, int width, int height)
    {
        float prevScale = canvas.Scale;
        var frame = TouchFrame.For(width, height, player);
        canvas.Scale = frame.Unit;
        var area = TouchPanelKit.Plate(canvas, player, frame, _keyboardLift.Step(canvas.Input, height));

        if (dialog.HostPage != _shownHostPage) canvas.Input.SetScroll(IdScroll, 0f);
        _shownHostPage = dialog.HostPage;

        DrawTabs(canvas, dialog, area);
        DrawBody(canvas, player, dialog, area);
        DrawFooter(canvas, dialog, area);
        canvas.Scale = prevScale;
    }

    #region Layout

    /// <summary>
    /// HOST GAME and JOIN GAME across the top, the open one lit.
    /// </summary>
    static void DrawTabs(KitCanvas canvas, MultiplayerDialog dialog, UiRect area)
    {
        float u = canvas.Scale;
        float tabW = (area.Width - (TouchPanelKit.Pad * 2f + SmallGap) * u) * 0.5f;
        var hostR = new UiRect(area.X + TouchPanelKit.Pad * u, area.Y + TouchPanelKit.Pad * u, tabW, TabHeight * u);
        var joinR = hostR with { X = hostR.X + tabW + SmallGap * u };

        bool host = dialog.HostPage;
        if (TouchKit.Button(canvas, IdHostTab, hostR, Loc.Tr("Host game"), selected: host, size: 30f).Tapped && !host) dialog.ChoosePage(true);
        if (TouchKit.Button(canvas, IdJoinTab, joinR, Loc.Tr("Join game"), selected: !host, size: 30f).Tapped && host) dialog.ChoosePage(false);
    }

    /// <summary>
    /// The page's list at the left and its column at the right, between the tabs and the footer.
    /// </summary>
    void DrawBody(KitCanvas canvas, PlayerInterface player, MultiplayerDialog dialog, UiRect area)
    {
        float u = canvas.Scale;
        float top = area.Y + (TouchPanelKit.Pad + TabHeight + TouchPanelKit.Gap) * u;
        var sideR = TouchPanelKit.SideColumn(canvas, area, top);
        float listLeft = area.X + (TouchPanelKit.Pad + 5f) * u;
        var listR = new UiRect(listLeft, top, sideR.X - TouchPanelKit.Gap * u - listLeft, sideR.Height);

        if (dialog.HostPage)
        {
            DrawGames(canvas, player, dialog, listR);
            DrawHostColumn(canvas, dialog, sideR);
            return;
        }

        DrawRecent(canvas, dialog, listR);
        DrawJoinColumn(canvas, dialog, sideR);
    }

    /// <summary>
    /// Advanced options (Host only), Cancel, and Host or Join (waiting while a server starts or a join connects).
    /// </summary>
    void DrawFooter(KitCanvas canvas, MultiplayerDialog dialog, UiRect area)
    {
        if (dialog.HostPage && TouchPanelKit.LeftButton(canvas, IdAdvanced, area, Loc.Tr("Advanced options"))) Advanced = true;
        if (TouchPanelKit.CancelButton(canvas, IdCancel, area)) dialog.Close();

        string action = dialog.HostPage ? Loc.Tr("Host") : Loc.Tr("Join");
        if (TouchPanelKit.MainButton(canvas, IdGo, area, action, disabled: dialog.Starting)) dialog.Go();
    }

    #endregion

    #region Host page

    /// <summary>
    /// The games to host on a paper card: a new game first, then the saves, newest first; a tap selects one.
    /// </summary>
    void DrawGames(KitCanvas canvas, PlayerInterface player, MultiplayerDialog dialog, UiRect r)
    {
        var rows = MeitouMultiplayerWindow.GameRows(player);
        DrawList(canvas, r, Loc.Tr("No saves found."), rows.Select(row => (row.Name, row.Meta)).ToList(),
            i => rows[i].Id == dialog.Selection, i => dialog.Select(rows[i].Id));
    }

    /// <summary>
    /// The Host page's column: the players' mode, the connection, the player's name and the status.
    /// </summary>
    static void DrawHostColumn(KitCanvas canvas, MultiplayerDialog dialog, UiRect r)
    {
        float u = canvas.Scale;
        float y = r.Y;
        y = DrawModeChoice(canvas, dialog, r with { Y = y }) + TouchPanelKit.Gap * u;
        if (HostTransports.All.Count > 1) y = DrawTransportChoice(canvas, dialog, r with { Y = y }) + TouchPanelKit.Gap * u;

        y = DrawBox(canvas, dialog, MeitouMultiplayerWindow.IdName, MultiplayerDialog.NameBox, Loc.Tr("Your name"), "", r with { Y = y });
        DrawStatus(canvas, dialog, new UiRect(r.X, y + SmallGap * u, r.Width, r.Y + r.Height - y - SmallGap * u));
    }

    /// <summary>
    /// Co-op or Clans, two buttons under their caption; the bottom of the row.
    /// </summary>
    static float DrawModeChoice(KitCanvas canvas, MultiplayerDialog dialog, UiRect r)
    {
        var buttonsR = Caption(canvas, Loc.Tr("Players"), r, ChoiceHeight);
        float halfW = (buttonsR.Width - SmallGap * canvas.Scale) * 0.5f;
        bool clans = dialog.Settings.Mode == "clans";

        if (TouchKit.Button(canvas, IdCoop, buttonsR with { Width = halfW }, Loc.Tr("Co-op"), selected: !clans).Tapped) dialog.Settings.Mode = "coop";
        var clansR = buttonsR with { X = buttonsR.X + halfW + SmallGap * canvas.Scale, Width = halfW };
        if (TouchKit.Button(canvas, IdClans, clansR, Loc.Tr("Clans"), selected: clans).Tapped) dialog.Settings.Mode = "clans";

        return buttonsR.Y + buttonsR.Height;
    }

    /// <summary>
    /// The transports, one button each under their caption; the bottom of the row.
    /// </summary>
    static float DrawTransportChoice(KitCanvas canvas, MultiplayerDialog dialog, UiRect r)
    {
        var buttonsR = Caption(canvas, Loc.Tr("Connection"), r, ChoiceHeight);
        var all = HostTransports.All;
        float gap = SmallGap * canvas.Scale;
        float buttonW = (buttonsR.Width - gap * (all.Count - 1)) / all.Count;

        for (int i = 0; i < all.Count; i++)
        {
            var buttonR = buttonsR with { X = buttonsR.X + i * (buttonW + gap), Width = buttonW };
            bool chosen = dialog.ChosenTransport.Id == all[i].Id;
            if (TouchKit.Button(canvas, KitMotion.Id(TransportScope, i), buttonR, all[i].Caption, selected: chosen).Tapped)
                dialog.Settings.Transport = all[i].Id;
        }

        return buttonsR.Y + buttonsR.Height;
    }

    #endregion

    #region Join page

    /// <summary>
    /// The servers joined last on a paper card, the newest first; a tap puts one in the address box.
    /// </summary>
    void DrawRecent(KitCanvas canvas, MultiplayerDialog dialog, UiRect r)
    {
        var recent = dialog.Settings.Recent;
        string typed = dialog.Text(MultiplayerDialog.AddressBox).Trim();
        var rows = recent.Select(server => (server.Address, MeitouMultiplayerWindow.JoinedText(server))).ToList();
        DrawList(canvas, r, Loc.Tr("No servers joined yet."), rows,
            i => string.Equals(recent[i].Address, typed, StringComparison.OrdinalIgnoreCase),
            i => dialog.SetText(MultiplayerDialog.AddressBox, recent[i].Address));
    }

    /// <summary>
    /// The Join page's column: the server's address, the player's name and the status.
    /// </summary>
    static void DrawJoinColumn(KitCanvas canvas, MultiplayerDialog dialog, UiRect r)
    {
        float u = canvas.Scale;
        float y = DrawBox(canvas, dialog, MeitouMultiplayerWindow.IdAddress, MultiplayerDialog.AddressBox, Loc.Tr("Server address"), "host:port", r);
        y += TouchPanelKit.Gap * u;
        y = DrawBox(canvas, dialog, MeitouMultiplayerWindow.IdName, MultiplayerDialog.NameBox, Loc.Tr("Your name"), "", r with { Y = y });
        DrawStatus(canvas, dialog, new UiRect(r.X, y + SmallGap * u, r.Width, r.Y + r.Height - y - SmallGap * u));
    }

    #endregion

    #region Shared pieces

    /// <summary>
    /// A list of two-line rows on a paper card, dragged with a finger: <paramref name="selected"/> rows dark, a tap that did not scroll goes to
    /// <paramref name="tap"/>; <paramref name="empty"/> without rows.
    /// </summary>
    void DrawList(KitCanvas canvas, UiRect r, string empty, List<(string Name, string Meta)> rows, Func<int, bool> selected, Action<int> tap)
    {
        float u = canvas.Scale;
        int count = rows.Count;
        canvas.PaperCard(r, dropShadow: false);
        var view = new UiRect(r.X + 6f * u, r.Y + 6f * u, r.Width - 12f * u, r.Height - 12f * u);
        if (count == 0)
        {
            canvas.DrawCenteredText(empty, view, 28f * u, canvas.Tokens.Secondary);
            return;
        }

        float offset = _scroll.Update(canvas, view, count * RowHeight * u);
        canvas.Renderer.PushClip(view);
        for (int i = 0; i < count; i++)
        {
            var rowR = new UiRect(view.X, view.Y + i * RowHeight * u - offset, view.Width, RowHeight * u);
            if (rowR.Y + rowR.Height < view.Y || rowR.Y > view.Y + view.Height) continue;

            bool tapped = canvas.Input.PointerIn(view) && canvas.Input.Interact(KitMotion.Id(RowScope, i), rowR, focusable: true).Clicked;
            if (tapped && !_scroll.Dragged) tap(i);
            DrawRow(canvas, rows[i].Name, rows[i].Meta, rowR, selected(i));
        }

        canvas.Renderer.PopClip();
    }

    /// <summary>
    /// One row: its name over its second line, dark when selected.
    /// </summary>
    static void DrawRow(KitCanvas canvas, string name, string meta, UiRect r, bool selected)
    {
        float u = canvas.Scale;
        if (selected) canvas.Renderer.Rect(r, UiTokens.Rgba(34, 26, 22, 0.96f), 3f * u);
        else canvas.Renderer.Rect(new UiRect(r.X + 16f * u, r.Y + r.Height - u, r.Width - 32f * u, u), canvas.Tokens.Secondary with { W = 0.35f });

        var ink = selected ? canvas.Tokens.PaperLight : canvas.Tokens.Secondary;
        float namePx = 30f * u, metaPx = 22f * u, textW = r.Width - 64f * u;
        canvas.Renderer.DrawText(canvas.Renderer.FitText(name, textW, namePx), r.X + 32f * u, r.Y + 20f * u, namePx, ink);
        canvas.Renderer.DrawText(canvas.Renderer.FitText(meta, textW, metaPx), r.X + 32f * u, r.Y + 72f * u, metaPx, ink with { W = 0.75f });
    }

    /// <summary>
    /// <paramref name="caption"/> over a box <paramref name="height"/> design units tall at the top of <paramref name="r"/>; the box.
    /// </summary>
    static UiRect Caption(KitCanvas canvas, string caption, UiRect r, float height)
    {
        float u = canvas.Scale;
        float px = 24f * u;
        canvas.Renderer.DrawText(caption, r.X + 4f * u, r.Y + (CaptionHeight * u - canvas.Renderer.LineHeight(px)) * 0.5f, px,
            canvas.Tokens.BrassLight, 0.8f * u, uppercase: true);
        return new UiRect(r.X, r.Y + CaptionHeight * u, r.Width, height * u);
    }

    /// <summary>
    /// A captioned text box editing the dialog's box <paramref name="box"/> at the top of <paramref name="r"/>; the box's bottom.
    /// </summary>
    static float DrawBox(KitCanvas canvas, MultiplayerDialog dialog, ulong id, string box, string caption, string placeholder, UiRect r)
    {
        var fieldR = Caption(canvas, caption, r, BoxHeight);
        string before = dialog.Text(box);
        string typed = MeitouDialogWidgets.DrawTextInput(canvas, id, fieldR, before, placeholder, canvas.Scale, 30f);
        if (typed != before) dialog.SetText(box, typed);

        return fieldR.Y + fieldR.Height;
    }

    /// <summary>
    /// The window's status in <paramref name="r"/>, at the panel's size.
    /// </summary>
    static void DrawStatus(KitCanvas canvas, MultiplayerDialog dialog, UiRect r)
    {
        if (r.Height <= 0) return;

        MeitouMultiplayerWindow.DrawStatus(canvas, dialog, r, 2.2f * canvas.Scale);
    }

    #endregion
}
