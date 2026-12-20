using System.Globalization;
using Meitou.Data.Save;
using Meitou.Data.Ui;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud.Touch;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Title;

/// <summary>
/// The load and import panel for a phone and fingers (<see cref="PlayerInterface.TouchUi"/>; docs/touch-hud.md "Main menu"), shown while
/// <c>"load"</c> or <c>"import"</c> is open in place of <see cref="MeitouLoadDialog"/>: LOAD and IMPORT tabs over one list of the saves,
/// newest first, dragged with a finger. Load shows the selected save's screenshot and the Reset squad positions tick; Import shows its five
/// ticks and Advanced options, which turns the panel into the world settings page. Saving, folders, search and deleting are the PC
/// dialog's alone.
/// </summary>
internal sealed class TouchLoadPanel : IDisposable
{
    /// <summary>
    /// The widget ids: the tabs, the list's scroll and rows, the ticks, the footer's buttons.
    /// </summary>
    static readonly ulong IdLoadTab = KitMotion.Id(0x9200u), IdImportTab = KitMotion.Id(0x9201u), IdScroll = KitMotion.Id(0x9202u),
        IdAdvanced = KitMotion.Id(0x9203u), IdCancel = KitMotion.Id(0x9204u), IdConfirm = KitMotion.Id(0x9205u), IdDelete = KitMotion.Id(0x9206u);

    /// <summary>
    /// The id scopes of the list's rows and of the ticks.
    /// </summary>
    const uint RowScope = 0x9210u, TickScope = 0x9211u;

    /// <summary>
    /// The id scope of the world settings page's widgets.
    /// </summary>
    const uint SettingsScope = 0x9220u;

    /// <summary>
    /// The design height of a tab, of a list row, and of the Load tab's tick; the gap between the two tabs and between two ticks.
    /// </summary>
    const float TabHeight = 126f, RowHeight = 126f, TickHeight = 123f, TabGap = 13f, TickGap = 12f;

    /// <summary>
    /// The import ticks' captions, in the order of <see cref="FrontendScreens.ImportSaveSlot"/>'s flags.
    /// </summary>
    static readonly string[] TickCaptions =
        ["Reset squad positions", "Import Buildings", "Import Research", "Import Dead NPCs", "Import Relations"];

    /// <summary>
    /// The import ticks as the panel opens them: everything carried over, the squads left where they are.
    /// </summary>
    static readonly bool[] DefaultTicks = [false, true, true, true, true];

    /// <summary>
    /// The import ticks, in the order of <see cref="TickCaptions"/>; the first is the Load tab's tick too.
    /// </summary>
    readonly bool[] _ticks = new bool[5];

    /// <summary>
    /// The selected save's screenshot.
    /// </summary>
    readonly SavePreview _preview = new();

    /// <summary>
    /// The list's finger scrolling.
    /// </summary>
    readonly TouchDragScroll _scroll = new(IdScroll);

    /// <summary>
    /// The page of the world settings an import starts with.
    /// </summary>
    readonly TouchSettingsPage _settings = new(SettingsScope);

    /// <summary>
    /// The save the import ticks and world settings were last set up for; null for none.
    /// </summary>
    SaveSlot? _importSlot;

    /// <summary>
    /// <see cref="_importSlot"/> is older than 0.90.0: only its relations can be imported.
    /// </summary>
    bool _importOld;

    /// <summary>
    /// The settings page is showing.
    /// </summary>
    bool _advanced;

    /// <summary>
    /// The screen that was open last frame: <c>"load"</c>, <c>"import"</c>, or empty for neither.
    /// </summary>
    string _shown = "";

    /// <summary>
    /// Esc (the back gesture) leaves the settings page, else closes the panel; true when the key was the panel's.
    /// </summary>
    public bool HandleKey(PlayerInterface player, KitInput input, Key key)
    {
        if (key != Key.Escape) return false;

        if (_advanced) _advanced = false;
        else Close(player);

        return true;
    }

    /// <summary>
    /// Draws the panel while <c>"load"</c> or <c>"import"</c> is open; true when drawn.
    /// </summary>
    public bool Draw(KitCanvas canvas, PlayerInterface player, int width, int height)
    {
        string screen = !player.UiVisible ? ""
            : player.FaithfulScreens.IsOpen("import") ? "import"
            : player.FaithfulScreens.IsOpen("load") ? "load"
            : "";
        if (screen != _shown) OnShown(canvas, player, screen);
        _shown = screen;
        if (screen.Length == 0) return false;

        float prevScale = canvas.Scale;
        var frame = TouchFrame.For(width, height, player);
        canvas.Scale = frame.Unit;
        var area = TouchPanelKit.Plate(canvas, player, frame);
        bool import = screen == "import";

        if (import) PrepareImport(player);
        if (_advanced) _advanced = !_settings.Draw(canvas, player, area);
        else DrawSaves(canvas, player, area, import);

        canvas.Scale = prevScale;
        return true;
    }

    /// <summary>
    /// Releases the uploaded screenshot.
    /// </summary>
    public void Dispose() => _preview.Dispose();

    #region Opening and closing

    /// <summary>
    /// The panel opened on <paramref name="screen"/>, changed tab, or closed (empty): the ticks go back to their defaults; a panel that
    /// opens selects the newest save with the list at its top, a change of tab keeps the selection and where the list stands, and a closed
    /// panel lets its screenshot go.
    /// </summary>
    void OnShown(KitCanvas canvas, PlayerInterface player, string screen)
    {
        _advanced = false;
        _importSlot = null;
        _settings.Reset();
        Array.Copy(DefaultTicks, _ticks, _ticks.Length);

        if (screen.Length == 0)
        {
            _preview.Clear();
            return;
        }

        if (_shown.Length > 0 && player.Frontend.SelectedSlot is not null) return;

        canvas.Input.SetScroll(IdScroll, 0f);
        player.Frontend.SelectedSlot = Saves(player).FirstOrDefault();
    }

    /// <summary>
    /// Sets the import up for the selected save when it changed: the save's own world settings, and for a save older than 0.90.0 only the
    /// relations tick left to choose (<see cref="FrontendScreens.IsOldImportSave"/>).
    /// </summary>
    void PrepareImport(PlayerInterface player)
    {
        if (player.Frontend.SelectedSlot is not { } slot || slot == _importSlot) return;

        _importSlot = slot;
        _importOld = player.Frontend.IsOldImportSave(ReadInfo(slot));
        Array.Copy(DefaultTicks, _ticks, _ticks.Length);
        if (_importOld) Array.Fill(_ticks, false, 0, 4);

        player.Frontend.ReadSlotDifficultyFor(slot);
    }

    /// <summary>
    /// The info of <paramref name="slot"/>; null when it cannot be read.
    /// </summary>
    static SaveSlotInfo? ReadInfo(SaveSlot slot)
    {
        try
        {
            return SaveCatalog.ReadInfo(slot);
        }
        catch (Exception e) when (SaveCatalog.IsReadError(e))
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the other tab's screen <paramref name="screen"/> with the same save selected.
    /// </summary>
    static void Switch(PlayerInterface player, string screen)
    {
        var selected = player.Frontend.SelectedSlot;
        player.FaithfulScreens.Close("load");
        player.FaithfulScreens.Close("import");
        player.Frontend.OpenSlots(screen);
        if (selected is not null && player.Frontend.Slots.Contains(selected)) player.Frontend.SelectedSlot = selected;
    }

    /// <summary>
    /// Closes the panel.
    /// </summary>
    static void Close(PlayerInterface player)
    {
        player.FaithfulScreens.Close("load");
        player.FaithfulScreens.Close("import");
        player.UpdateMenuPause();
    }

    #endregion

    #region Drawing

    /// <summary>
    /// The saves the list shows: all of them, newest first.
    /// </summary>
    static List<SaveSlot> Saves(PlayerInterface player) => [.. player.Frontend.Slots.OrderByDescending(s => s.ModifiedUtc)];

    /// <summary>
    /// The saves page: the tabs, the list at the left, the tab's column at the right, the footer.
    /// </summary>
    void DrawSaves(KitCanvas canvas, PlayerInterface player, UiRect area, bool import)
    {
        float u = canvas.Scale;
        DrawTabs(canvas, player, area, import);

        float bodyTop = area.Y + (TouchPanelKit.Pad + TabHeight + TouchPanelKit.Gap) * u;
        var sideR = TouchPanelKit.SideColumn(canvas, area, bodyTop);
        float listLeft = area.X + (TouchPanelKit.Pad + 5f) * u;
        var listR = new UiRect(listLeft, bodyTop, sideR.X - TouchPanelKit.Gap * u - listLeft, sideR.Height);

        DrawList(canvas, player, listR);
        if (import) DrawImportTicks(canvas, sideR);
        else DrawLoadSide(canvas, player, sideR);

        DrawFooter(canvas, player, area, import);
    }

    /// <summary>
    /// LOAD and IMPORT across the top, the open one lit; tapping the other changes tab.
    /// </summary>
    static void DrawTabs(KitCanvas canvas, PlayerInterface player, UiRect area, bool import)
    {
        float u = canvas.Scale;
        float width = (area.Width - (TouchPanelKit.Pad * 2f + TabGap) * u) * 0.5f;
        var loadR = new UiRect(area.X + TouchPanelKit.Pad * u, area.Y + TouchPanelKit.Pad * u, width, TabHeight * u);
        var importR = loadR with { X = loadR.X + width + TabGap * u };

        if (TouchKit.Button(canvas, IdLoadTab, loadR, Loc.Tr("Load"), selected: !import, size: 30f).Tapped && import) Switch(player, "load");
        if (TouchKit.Button(canvas, IdImportTab, importR, Loc.Tr("Import"), selected: import, size: 30f).Tapped && !import) Switch(player, "import");
    }

    /// <summary>
    /// The saves on a paper card, a row each with its name and the local time it was written; a tap selects, a drag scrolls.
    /// </summary>
    void DrawList(KitCanvas canvas, PlayerInterface player, UiRect r)
    {
        float u = canvas.Scale;
        canvas.PaperCard(r, dropShadow: false);
        var saves = Saves(player);
        var view = new UiRect(r.X + 6f * u, r.Y + 6f * u, r.Width - 12f * u, r.Height - 12f * u);

        if (saves.Count == 0)
        {
            canvas.DrawCenteredText(Loc.Tr("No saves found."), view, 28f * u, canvas.Tokens.Secondary);
            return;
        }

        float offset = _scroll.Update(canvas, view, saves.Count * RowHeight * u);
        canvas.Renderer.PushClip(view);
        for (int i = 0; i < saves.Count; i++)
        {
            var rowR = new UiRect(view.X, view.Y + i * RowHeight * u - offset, view.Width, RowHeight * u);
            if (rowR.Y + rowR.Height < view.Y || rowR.Y > view.Y + view.Height) continue;

            DrawRow(canvas, player, saves[i], rowR, view, i);
        }

        canvas.Renderer.PopClip();
    }

    /// <summary>
    /// One save's row, dark when selected; the tap counts only inside <paramref name="view"/> and when the press did not scroll.
    /// </summary>
    void DrawRow(KitCanvas canvas, PlayerInterface player, SaveSlot slot, UiRect r, UiRect view, int index)
    {
        float u = canvas.Scale;
        bool selected = slot == player.Frontend.SelectedSlot;
        bool tapped = canvas.Input.PointerIn(view) && canvas.Input.Interact(KitMotion.Id(RowScope, index), r, focusable: true).Clicked;
        if (tapped && !_scroll.Dragged) player.Frontend.SelectedSlot = slot;

        if (selected) canvas.Renderer.Rect(r, UiTokens.Rgba(34, 26, 22, 0.96f), 3f * u);
        else canvas.Renderer.Rect(new UiRect(r.X + 16f * u, r.Y + r.Height - u, r.Width - 32f * u, u), canvas.Tokens.Secondary with { W = 0.35f });

        float px = 30f * u;
        var ink = selected ? canvas.Tokens.PaperLight : canvas.Tokens.Secondary;
        var textR = new UiRect(r.X + 32f * u, r.Y, r.Width - 64f * u, r.Height);
        string date = slot.ModifiedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        float dateW = canvas.Renderer.MeasureText(date, px);
        string name = canvas.Renderer.FitText(slot.Name, textR.Width - dateW - 30f * u, px);

        canvas.Renderer.DrawText(name, textR.X, textR.Y + (textR.Height - canvas.Renderer.LineHeight(px)) * 0.5f, px, ink);
        canvas.DrawRightText(date, textR, px, ink);
    }

    /// <summary>
    /// The Load tab's column: the selected save's screenshot, and under it the Reset squad positions tick.
    /// </summary>
    void DrawLoadSide(KitCanvas canvas, PlayerInterface player, UiRect r)
    {
        float u = canvas.Scale;
        var tickR = new UiRect(r.X, r.Y + r.Height - TickHeight * u, r.Width, TickHeight * u);
        var shotR = new UiRect(r.X + 5f * u, r.Y, r.Width - 10f * u, tickR.Y - TouchPanelKit.Gap * u - r.Y);

        _preview.Poll(canvas, player.Frontend.SelectedSlot);
        _preview.Draw(canvas, player.Frontend.SelectedSlot, shotR, 2f * u, fill: true);
        if (TouchPanelKit.Tick(canvas, KitMotion.Id(TickScope), tickR, Loc.Tr(TickCaptions[0]), _ticks[0])) _ticks[0] = !_ticks[0];
    }

    /// <summary>
    /// The Import tab's column: the five ticks sharing its height; an old save leaves only the relations tick live.
    /// </summary>
    void DrawImportTicks(KitCanvas canvas, UiRect r)
    {
        float u = canvas.Scale;
        float pitch = (r.Height + TickGap * u) / _ticks.Length;

        for (int i = 0; i < _ticks.Length; i++)
        {
            var tickR = new UiRect(r.X, r.Y + i * pitch, r.Width, pitch - TickGap * u);
            bool disabled = _importOld && i < 4;
            if (TouchPanelKit.Tick(canvas, KitMotion.Id(TickScope, i), tickR, Loc.Tr(TickCaptions[i]), _ticks[i], disabled)) _ticks[i] = !_ticks[i];
        }
    }

    /// <summary>
    /// Cancel and the tab's action (Load or Import, live with a save selected); at the left Import has Advanced options and Load has
    /// Delete, which asks first and refuses the save in use (<see cref="FrontendScreens.AskDeleteSave"/>).
    /// </summary>
    void DrawFooter(KitCanvas canvas, PlayerInterface player, UiRect area, bool import)
    {
        var slot = player.Frontend.SelectedSlot;
        if (import && TouchPanelKit.LeftButton(canvas, IdAdvanced, area, Loc.Tr("Advanced options"))) _advanced = slot is not null;
        if (!import && TouchPanelKit.LeftButton(canvas, IdDelete, area, Loc.Tr("Delete"), disabled: slot is null) && slot is not null)
            player.Frontend.AskDeleteSave(slot);

        if (TouchPanelKit.CancelButton(canvas, IdCancel, area)) Close(player);

        string caption = import ? Loc.Tr("Import") : Loc.Tr("Load");
        if (!TouchPanelKit.MainButton(canvas, IdConfirm, area, caption, disabled: slot is null) || slot is null) return;

        if (import) player.Frontend.ImportSaveSlot(slot, _ticks);
        else player.Frontend.LoadSaveSlot(slot, _ticks[0]);
    }

    #endregion
}
