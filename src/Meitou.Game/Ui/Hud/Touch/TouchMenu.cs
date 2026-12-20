using Meitou.Data.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Localisation;

namespace Meitou.Game.Ui.Hud.Touch;

/// <summary>
/// The touch HUD's menu at the top right: the menu button, and while open a column of the windows and modes under it (inventory, stats, map,
/// technology, squad strip, help, build). A choice closes the column.
/// </summary>
internal sealed class TouchMenu
{
    /// <summary>
    /// The column's entries from the top, by label.
    /// </summary>
    static readonly string[] Entries = ["INV", "STA", "MAP", "TEC", "SQD", "HLP", "Bld"];

    /// <summary>
    /// The overview window's map tab.
    /// </summary>
    const int MapTab = 0;

    /// <summary>
    /// The overview window's technology tab.
    /// </summary>
    const int TechTab = 2;

    /// <summary>
    /// Whether the column is open.
    /// </summary>
    public bool Open { get; set; }

    /// <summary>
    /// Draws the menu button and, while open, the column; <paramref name="squadStrip"/> is the squad strip the SQD entry opens and closes.
    /// </summary>
    public void Draw(KitCanvas canvas, PlayerInterface player, TouchFrame frame, TouchSquadStrip squadStrip)
    {
        var buttonR = frame.TopRight(2246f, 50f, 126f, 126f);
        if (TouchKit.Button(canvas, KitMotion.Id(0x700u), buttonR, Open ? TouchGlyph.Close : TouchGlyph.Menu)) Open = !Open;
        if (!Open) return;

        for (int i = 0; i < Entries.Length; i++)
        {
            var entryR = frame.TopRight(2246f, 185f + i * 108f, 126f, 103f);
            bool selected = IsOn(player, squadStrip, i);
            if (!TouchKit.Button(canvas, KitMotion.Id(0x701u, i), entryR, Loc.Tr(Entries[i]), selected).Tapped) continue;

            Choose(player, squadStrip, i);
            Open = false;
        }
    }

    /// <summary>
    /// Whether entry <paramref name="entry"/>'s window or mode is open now.
    /// </summary>
    static bool IsOn(PlayerInterface player, TouchSquadStrip squadStrip, int entry)
    {
        var screens = player.FaithfulScreens;
        int overviewTab = screens.IsOpen("overview") ? screens.GetTab("overview", "TabsMain") : -1;

        return entry switch
        {
            0 => screens.IsOpen("inventory"),
            1 => screens.IsOpen("stats"),
            2 => overviewTab == MapTab,
            3 => overviewTab == TechTab,
            4 => squadStrip.Open,
            5 => screens.IsOpen("tutorials"),
            _ => player.Build.Active,
        };
    }

    /// <summary>
    /// Runs entry <paramref name="entry"/>: toggles its window, the squad strip or build mode.
    /// </summary>
    static void Choose(PlayerInterface player, TouchSquadStrip squadStrip, int entry)
    {
        switch (entry)
        {
            case 0:
                player.ToggleWindow("inventory");
                break;
            case 1:
                player.ToggleWindow("stats");
                break;
            case 2:
                CommandDock.ToggleOverviewTab(player, MapTab);
                break;
            case 3:
                CommandDock.ToggleOverviewTab(player, TechTab);
                break;
            case 4:
                squadStrip.Open = !squadStrip.Open;
                break;
            case 5:
                player.ToggleHelpWindow();
                break;
            default:
                player.Build.ToggleBuildMode();
                break;
        }
    }
}
