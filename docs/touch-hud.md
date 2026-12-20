# Touch HUD

`--touch-ui` (Android's launch preset should pass it) runs the Meitou UI with `TouchHud` (`src/Meitou.Game/Ui/Hud/Touch`) in place of the
inspector, squad and command docks and the outpost card; banners, chat and the floating windows are the Meitou UI's own. Meitou's, from the
project's phone mockups: the original has no touch interface. Drawn with the shared UI primitives on both backends (Metal untested).

## Layout

Written in the units of a 2424x1080 design (a Pixel 9 held sideways), each box anchored to its nearest screen corner (`TouchFrame`): one unit
is `min(height / 1080, width / 1920)` pixels times the Interface scale setting. Margins are 52 units at the sides and 50 at the top and bottom.

| Where | What | Taps |
|---|---|---|
| top left | name card (lead's name, its faction), money box | none |
| top right | pause and the three play speeds (the command dock's buttons), day and time under them | as the command dock |
| top right corner | menu button; open, a column INV, STA, MAP, TEC, SQD, HLP, BLD under it | a choice toggles its window, the squad strip or build mode and closes the column |
| bottom left | medical grid, three columns of name and number per medical row; folds to the lead's portrait with the first row (blood) | the button over it folds and unfolds |
| bottom, right of the medical readout | squad strip (opened by SQD): a tab per squad, the active squad's portraits, MANAGE (the overview's squads tab), close | tab: that squad active; portrait: tap selects it alone, long press adds or removes it, double tap moves the camera to it |
| bottom right | floor up, `Floor N`, floor down, ORD | ORD opens the orders panel left of the column and becomes its close button |

- The open menu column covers the floor stepper and ORD: they are not drawn while it is open, and opening it closes the orders panel.
- Orders panel: the seven stances two to a row (sneak a whole row), the run speed stepper (a tap on the mode steps forward), RESCUE and
  MEDIC, PROSPECT; the command dock's orders (`CommandDock.ToggleStance`, `StepRunSpeed`, `ToggleRescue`, `ToggleMedic`). A long press on
  RESCUE or MEDIC gives the order as a lasting job, as Shift+click. The job queue is in the overview's squad AI tab only.
- Medical grid order for the nine rows of a humanoid: blood, chest, stomach / hunger, left arm, right arm / head, left leg, right leg; any
  other row count keeps the medical panel's order, three to a line. A worsening row's number is in the danger ink.
- Squad strip: it ends 26 units before the floor column, or before the orders panel while that is open; members that do not fit are on
  further pages, stepped by a button after the portraits. An item dragged onto a portrait goes to that member (`HudComposer.SquadMemberAt`).
- No tooltips, hotkey tips or speed tag: a finger has no hover. A long press is the touch layer's right click ([touch](android.md#touch)).
- Target menu: the long press that opens it (the held command button) leaves it open when the finger lifts, whatever is under the
  finger; a tap on a row gives that order, a tap anywhere else closes it (`ContextMenuWindow.TouchRelease`). Its title and rows are 2.4 times
  the original's height, text included, and it is 1.7 times as wide (`ContextMenuWindow.TouchScale`). **Observed** (headless run at
  2424x1080, new game in the start town, a 0.5 s command-button hold on an Escaped Servant: the menu stayed after the release, a click
  beside it closed it with no order, a click on Follow gave the order).
- Every control registers its box as HUD area, so a touch on it gives no world order.
- Everything else (inventory, stats, overview, trade, build, tutorial notices, message boxes, the game and settings menus) is the Meitou
  UI's own, 1.6 times the size the Interface scale setting asks for (`PlayerInterface.TouchWindowScale`): at 100% it is drawn as at 160%. A tutorial list line's close button is a square as high as the line, not the original's 27 pixels.
  The tutorial list and its open window are moved down together so that the topmost starts under the name card.
  The list is not drawn while an inventory window is open; the open tutorial window stays.
- `--touch-safe-inset <px>` (`PlayerInterface.TouchSafeInset`) keeps a strip free at the left and right edges for a camera hole: the
  corner anchors move inwards by it and the unit is fitted to the width left. Both edges, since the phone can be held either way round.
- The panels (orders, squad strip, the title's panels) are backed by the game's floating panel with its rusted corners
  (`Kenshi_FloatingPanelSkin`, nine-sliced with 44 unit corners; `TouchKit.Panel`).

## Inventory

With `--touch-ui` an inventory cell is 1.3 times the interface's (`PlayerInterface.TouchCellScale`; 52 pixels on a 1080 pixel high screen
at 100%), in every inventory window; less while an open bag has too many rows for the screen's height (a pack animal's 20:
`InventoryLayout.TouchCellScale`). A humanoid's window is rearranged for it (`InventoryGeometry.ArrangeForTouch`), wider than tall,
about 23 x 18 cells:

- top row: the main grid with ARRANGE under it; armour over boots over OPEN BAG and LIMBS; head over shirt over legs; the data panel;
- bottom row: WEAPON I with WEAPON II under it, the backpack, the belt.

While the windows stand in a row (looting, a linked container, trading) the window is compact: without the data panel, 18.25 cells wide. A row that
would leave the screen is moved left to end on it; one wider than the screen has each window overlap the one before by an equal share
(`InventoryLayout.HoldRowOnScreen`, also for the trade's row). A trade's row wider than the screen first shrinks the cell until it fits
(`InventoryLayout.FitTradeCells`), and is laid out again when the bag closes.

The stock layout's widgets are moved, by name, so a mod's replaced layout keeps whatever it does not name the same. An animal's window
and the container, trader and bench windows keep their layouts with the larger cells.

## Game menu

The Esc menu (the back gesture) is `TouchPauseMenu` with `--touch-ui`: a panel 1060 units wide in the middle of the screen with the PAUSED
stamp, RESUME across it (125 tall) and the Esc menu's own buttons two to a row under it (110 tall; an odd last one takes the row). The
settings it opens are the PC window, as large as the screen's height allows.

## Main menu

With `--touch-ui` the Meitou title's menu is `TouchTitleMenu` (`src/Meitou.Game/Title`), in the same units and anchors:

- Left column, 503 wide: CONTINUE (176 tall, under it the newest save's name, cut at 28 characters, and on a third line the local time it
  was written; only while that save exists), NEW GAME, LOAD GAME, MULTIPLAYER, OPTIONS (125 tall). A button is lit under the pointer; while the panel it opens is open (LOAD GAME for Import too) its caption is lit on a darkened plate.
- Bottom right row: CREDITS, FEEDBACK, EXIT (219x103). FEEDBACK is the feedback button, moved from the top right; during play the touch HUD
  does not show it (the menu button stands there), nor does the title while its New game, Load, Import or Multiplayer window is open.
- New game, Load and Import open touch panels in the box right of the column (design x 812 to 2372, y 50 to 1030; `TouchPanelKit`) in
  place of the PC dialogs. On the title they are not modal: no backdrop, and a press outside the plate reaches the menu, so the column
  switches panels. In play (the game menu's Load) the same panels stand over a dimmed world. Esc, the back gesture, leaves the settings
  page, else closes the panel.
- New game (`TouchNewGamePanel`): one start at a time between two arrows (round the ends), its difficulty, cash, play style and
  description on paper, then ADVANCED OPTIONS, CANCEL, BEGIN. The custom start generator is not offered.
- Load (`TouchLoadPanel`): LOAD and IMPORT tabs over one list of every save, newest first, 126 a row with name and local time; a tap
  selects, a drag scrolls (`TouchDragScroll`: a press that moves more than 14 units is a drag and selects nothing). LOAD has the
  selected save's screenshot, cropped to fill its frame, the Reset squad positions tick and DELETE (asks first, refuses the save in use); IMPORT has the five
  import ticks (only Relations live for a save older than 0.90.0) and ADVANCED OPTIONS. Saving, folders and search stay in the PC dialog,
  which the touch UI still shows for Save.
- Multiplayer (`TouchMultiplayerPanel`, drawn by `MeitouMultiplayerWindow` in its place): HOST GAME and JOIN GAME tabs; Host lists New game and the
  saves (126 a row, dragged) beside a column with Co-op / Clans, the connections (UDP, TCP), the player's name and the status; Join lists the
  servers joined last (a tap fills the address) beside the address, the name and the status. Footer: ADVANCED OPTIONS (Host: the desktop
  layout, as large as the screen allows, until Back or the window closes), CANCEL, HOST or JOIN. Back while a box is edited keeps what was typed.
  The plate rises above the on-screen keyboard while a box is edited (`KeyboardLift`).
  **Verified** on the Pixel 9 (title, --touch-safe-inset 173, on-screen keyboard): tabs, rows, mode and connection buttons answer taps, the list
  drags, name and address stay above the keyboard, Back leaves Advanced options keeping the name, a join to a PC-hosted game from the panel
  enters it, a join to an address that does not answer shows why in the panel and is not added to the recent servers.
- Esc (the back gesture) on the bare title asks before it exits; without `--touch-ui` it exits at once, as the original does.
- ADVANCED OPTIONS turns the panel into the world settings page (`TouchSettingsPage`): the PC panel's seven sliders at 3.4 times their
  size in two columns, names above, the two ticks under them, the explanation of the setting last touched, then RESET DEFAULTS and DONE.
  Saved profiles are not offered (they need a keyboard).
- The plates are baked from Button1Skin per size and unit (`MenuArt.Plate`); the title's own buttons stay as the invisible hit targets.
