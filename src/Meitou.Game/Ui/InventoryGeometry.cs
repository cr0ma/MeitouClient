using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;

namespace Meitou.Game.Ui;

/// <summary>
/// Inventory layout geometry resolved once in pixels, then resized with MyGUI alignment instead of rescaling every real-position child.
/// </summary>
sealed class InventoryGeometry
{
    /// <summary>
    /// Inventory cells come from the loaded skin, including mod overrides; stock cells are 25 by 25 pixels before interface scaling.
    /// </summary>
    internal static Vector2 CellSize(MyGuiResources resources, float scale) =>
        resources.Skins.TryGetValue("Kenshi_InventorySlotSkin", out var skin) && skin.Width > 0 && skin.Height > 0
            ? new Vector2(skin.Width, skin.Height) * scale : new Vector2(25 * scale);

    /// <summary>
    /// One layout widget's local rectangle and its children, including the skin's client and frame pieces.
    /// </summary>
    internal sealed class Node(MyGuiWidget widget, UiRect bounds)
    {
        /// <summary>
        /// The layout widget whose runtime position is bound.
        /// </summary>
        internal readonly MyGuiWidget Widget = widget;

        /// <summary>
        /// The rectangle relative to the parent, in pixels.
        /// </summary>
        internal UiRect Bounds = bounds;

        /// <summary>
        /// The widget's immediate children.
        /// </summary>
        internal readonly List<Node> Children = [];

        /// <summary>
        /// Changes size while preserving each child's alignment and fixed margins.
        /// </summary>
        internal void Resize(float width, float height)
        {
            foreach (var child in Children)
            {
                var aligned = child.Bounds.AlignTo(new(0, 0, width, height), Bounds.Width, Bounds.Height, child.Widget.Align);
                child.Resize(aligned.Width, aligned.Height);
                child.Bounds = aligned;
            }

            Bounds = Bounds with { Width = width, Height = height };
        }

        /// <summary>
        /// Places the widget without changing its dimensions.
        /// </summary>
        internal void Move(float x, float y) => Bounds = Bounds with { X = x, Y = y };
    }

    /// <summary>
    /// The named widgets in the resolved layout.
    /// </summary>
    readonly Dictionary<string, Node> _named = new(StringComparer.Ordinal);

    /// <summary>
    /// The viewport's height in lines, which sets a data panel's row height (<see cref="DatapanelRows.DefaultPerScreen"/>).
    /// </summary>
    readonly int _lines;

    /// <summary>
    /// The window whose frame encloses the contents.
    /// </summary>
    internal Node Root { get; }

    /// <summary>
    /// Resolves a template-expanded inventory layout at the viewport and interface scale before any inventory dimensions are applied.
    /// </summary>
    internal InventoryGeometry(MyGuiLayout layout, int width, int height, float scale, float templateScale)
    {
        _lines = height;
        var root = layout.Roots.First(w => w.Type == "Window");
        var initial = root.Position.RelativeTo(new(0, 0, width, height), root.RealPosition);
        Root = Resolve(root, new(0, 0, initial.Width * scale, initial.Height * scale), templateScale);
    }

    /// <summary>
    /// A widget by its layout name.
    /// </summary>
    internal Node this[string name] => _named[name];

    /// <summary>
    /// Builds the local geometry, converting real positions to pixels at the initial parent size just as MyGUI loads a layout.
    /// </summary>
    Node Resolve(MyGuiWidget widget, UiRect bounds, float scale)
    {
        var node = new Node(widget, bounds);
        if (widget.Name.Length > 0) _named.TryAdd(widget.Name, node);

        foreach (var child in widget.Children)
        {
            var parent = new UiRect(0, 0, bounds.Width, bounds.Height);
            var rect = child.Position.RelativeTo(parent, child.RealPosition);
            if (child.Properties.TryGetValue("TemplateReferenceWidth", out var rw)
                && child.Properties.TryGetValue("TemplateReferenceHeight", out var rh))
            {
                rect = new UiRect(child.Position.X * scale, child.Position.Y * scale, child.Position.Width * scale, child.Position.Height * scale)
                    .AlignTo(parent, float.Parse(rw, CultureInfo.InvariantCulture) * scale,
                        float.Parse(rh, CultureInfo.InvariantCulture) * scale, child.Align);
            }

            node.Children.Add(Resolve(child, rect, scale));
        }

        return node;
    }

    /// <summary>
    /// Binds local geometry as parent-relative rectangles so the host can place and drag the entire window without stale absolute coordinates.
    /// </summary>
    internal void Bind(UiBindings bindings)
    {
        bindings.FitWindowToViewport = false;
        bindings.Positions[Root.Widget.Name] = Root.Bounds;
        foreach (var widget in _left) bindings.HiddenWidgets.Add(widget);

        BindChildren(Root, bindings);
    }

    /// <summary>
    /// Fits a generic storage/research grid or a fixed backpack grid, keeping the layout's minimum size and chrome.
    /// </summary>
    internal void FitContainer(Vector2 size, bool fixedTop)
    {
        var section = this["backpack_content"];
        float dx = Math.Max(0, size.X - section.Bounds.Width), dy = Math.Max(0, size.Y - section.Bounds.Height);
        section.Resize(size.X, size.Y);
        Root.Resize(Root.Bounds.Width + dx, Root.Bounds.Height + dy);
        var content = this["Content"].Bounds;
        section.Move((content.Width - size.X) / 2, fixedTop ? section.Bounds.Y : (content.Height - size.Y) / 2);
    }

    /// <summary>
    /// The character's main section retains its original bottom edge after its height changes; its heading moves by the same amount.
    /// </summary>
    internal void FitCharacter(Vector2 size)
    {
        if (!_named.TryGetValue("main", out var main)) return;

        float delta = main.Bounds.Height - size.Y;
        main.Resize(size.X, size.Y);
        main.Move(main.Bounds.X, main.Bounds.Y + delta);
        if (_named.TryGetValue("InventoryMainTitle", out var title)) title.Move(title.Bounds.X, title.Bounds.Y + delta);
    }

    #region Touch arrangement

    /// <summary>
    /// The touch arrangement's measures in cells: the margin round the content, a label's height, the gap between columns, a button's height,
    /// the data panel column's width and the data panel's height, the widths of the Arrange button and of the belt's label.
    /// </summary>
    const float TouchMargin = 0.5f, TouchLabel = 0.6f, TouchGap = 0.5f, TouchButton = 1.1f, TouchDataWidth = 4.8f, TouchDataHeight = 6f,
        TouchArrangeWidth = 5f, TouchBeltLabel = 4f;

    /// <summary>
    /// The belt slot's left edge in cells in the touch arrangement, the backpack's five cells ending on it.
    /// </summary>
    const float TouchBeltX = 16f;

    /// <summary>
    /// The widgets the touch arrangement leaves out (the data panel's box when compact); <see cref="Bind"/> hides them.
    /// </summary>
    readonly List<MyGuiWidget> _left = [];

    /// <summary>
    /// Rearranges the character window for the touch UI's larger cells (Meitou's; docs/touch-hud.md "Inventory"): wider than tall, so that it
    /// fits a phone held sideways. Top row: the main grid with Arrange under it, armour over boots over the bag and limbs buttons, head
    /// over shirt over legs, the data panel. Bottom row: both weapon slots, the backpack, the belt. <paramref name="compact"/> leaves the
    /// data panel out, so that two windows and a bag fit side by side.
    /// <paramref name="cell"/> is a cell's size, <paramref name="cells"/> a slot's size in cells, <paramref name="main"/> the main grid's.
    /// </summary>
    internal void ArrangeForTouch(Vector2 cell, Func<string, (int Width, int Height)> cells, (int Width, int Height) main, bool compact)
    {
        if (!_named.TryGetValue("main", out var mainNode) || ParentOf(Root, mainNode) is not { } content) return;

        float x2 = TouchMargin + main.Width + TouchGap, x3 = x2 + 4 + TouchGap, x4 = x3 + 4 + TouchGap;
        float mainBottom = 0.3f + TouchLabel + main.Height;
        float lower = MathF.Max(mainBottom + 0.25f + TouchButton, 12.5f) + 0.3f;
        float width = compact ? TouchBeltX + 2.25f : x4 + TouchDataWidth + TouchMargin;
        var size = new Vector2(width, lower + TouchLabel + 4 + TouchMargin) * cell;

        // The window grows by what its content lacks, so the frame and caption keep their sizes; the content stretches with it.
        Root.Resize(Root.Bounds.Width + size.X - content.Bounds.Width, Root.Bounds.Height + size.Y - content.Bounds.Height);
        content.Resize(size.X, size.Y);

        Slot("main", "InventoryMainTitle", TouchMargin, 0.3f, main, cell);
        Put("ArrangeButton", TouchMargin + (main.Width - TouchArrangeWidth) * 0.5f, mainBottom + 0.25f, TouchArrangeWidth, TouchButton, cell);
        Slot("armour", "lbArmor", x2, 0.3f, cells("armour"), cell);
        Slot("boots", "lbBoots", x2, 7.1f, cells("boots"), cell);
        Slot("head", "lbHead", x3, 0.3f, cells("head"), cell);
        Slot("shirt", "lbShirt", x3, 4.1f, cells("shirt"), cell);
        Slot("legs", "lbPants", x3, 6.9f, cells("legs"), cell);
        Put("OpenBagButton", x2, 10f, 4, TouchButton, cell);
        Put("LimbsButton", x2, 11.25f, 4, TouchButton, cell);
        PutDataPanel(x4, 0.4f, cell, compact);

        Slot("back", "lbWeapon1", TouchMargin, lower, cells("back"), cell);
        Slot("hip", "lbWeapon2", TouchMargin, lower + 2.7f, cells("hip"), cell);
        Slot("backpack_attach", "lbBackpack", TouchBeltX - 5.25f, lower, cells("backpack_attach"), cell);
        Slot("belt", null, TouchBeltX, lower, cells("belt"), cell);
        Put("lbBelt", TouchBeltX + (2 - TouchBeltLabel) * 0.5f, lower, TouchBeltLabel, TouchLabel, cell);
    }

    /// <summary>
    /// Puts the slot <paramref name="name"/>, <paramref name="cells"/> large, with its label <paramref name="label"/> over it, the label's
    /// top left at (<paramref name="x"/>, <paramref name="y"/>) cells.
    /// </summary>
    void Slot(string name, string? label, float x, float y, (int Width, int Height) cells, Vector2 cell)
    {
        if (label is not null) Put(label, x, y, cells.Width, TouchLabel, cell);
        Put(name, x, y + TouchLabel, cells.Width, cells.Height, cell);
    }

    /// <summary>
    /// Gives the widget <paramref name="name"/> the box (<paramref name="x"/>, <paramref name="y"/>, <paramref name="width"/>,
    /// <paramref name="height"/>) in cells; a layout without it (a replaced one) is left as it is.
    /// </summary>
    void Put(string name, float x, float y, float width, float height, Vector2 cell)
    {
        if (!_named.TryGetValue(name, out var node)) return;

        node.Resize(width * cell.X, height * cell.Y);
        node.Move(x * cell.X, y * cell.Y);
    }

    /// <summary>
    /// The node under <paramref name="from"/> that holds <paramref name="child"/>: the window's content sits under its skin's client piece.
    /// </summary>
    internal static Node? ParentOf(Node from, Node child)
    {
        if (from.Children.Contains(child)) return from;

        foreach (var node in from.Children)
        {
            if (ParentOf(node, child) is { } found) return found;
        }

        return null;
    }

    /// <summary>
    /// Puts the data panel's box at (<paramref name="x"/>, <paramref name="y"/>) cells, the panel keeping its share of the box; or leaves
    /// it out with <paramref name="leaveOut"/>.
    /// </summary>
    void PutDataPanel(float x, float y, Vector2 cell, bool leaveOut)
    {
        if (!_named.TryGetValue("datapanel", out var panel)) return;
        if (ParentOf(Root, panel) is not { } box) return;

        if (leaveOut)
        {
            _left.Add(box.Widget);
            return;
        }

        float across = TouchDataWidth * cell.X / MathF.Max(1f, box.Bounds.Width);
        float down = TouchDataHeight * cell.Y / MathF.Max(1f, box.Bounds.Height);
        var inner = panel.Bounds;
        box.Resize(TouchDataWidth * cell.X, TouchDataHeight * cell.Y);
        box.Move(x * cell.X, y * cell.Y);
        panel.Resize(inner.Width * across, inner.Height * down);
        panel.Move(inner.X * across, inner.Y * down);
    }

    #endregion

    /// <summary>
    /// Writes each child position, including anonymous panels and template pieces, relative to its final parent.
    /// </summary>
    static void BindChildren(Node parent, UiBindings bindings)
    {
        foreach (var child in parent.Children)
        {
            var r = child.Bounds;
            float width = parent.Bounds.Width, height = parent.Bounds.Height;
            bindings.RelativePositions[child.Widget] = new(width > 0 ? r.X / width : 0, height > 0 ? r.Y / height : 0,
                width > 0 ? r.Width / width : 0, height > 0 ? r.Height / height : 0);
            BindChildren(child, bindings);
        }
    }

    /// <summary>
    /// Fits production and crafting panels to their inventory sections, retaining the layout's caption, text, progress bars and margins.
    /// Verified original contract: docs/game/ui-screens.md, inventory geometry.
    /// </summary>
    internal void FitBuilding(IReadOnlyList<Vector2> inputs, Vector2? output, bool crafting, bool furnace)
    {
        var titles = this["TitlesPanel"];
        var content = this["InputOutputPanel"];
        if (!crafting)
        {
            var craft = this["CraftingPanel"].Bounds;
            titles.Move(titles.Bounds.X, craft.Y);
            content.Move(content.Bounds.X, craft.Y + titles.Bounds.Height);
            Root.Resize(Root.Bounds.Width, Root.Bounds.Height - craft.Height);
        }

        var before = content.Bounds;
        var input = this["InputColumn"];
        var result = this["OutputColumn"];
        float inputWidth = FitInputs(inputs);
        float inputHeight = inputs.Count == 0 ? 0 : input.Bounds.Height;
        if (output is { } size) FitOutput(size, inputs.Count > 0 ? input.Bounds.X + inputWidth : input.Bounds.X, inputHeight, furnace);

        float outputWidth = output.HasValue ? result.Bounds.Width : 0;
        float height = Math.Max(inputHeight, output.HasValue ? result.Bounds.Height : 0);
        content.Resize(inputWidth + outputWidth, height);
        float growWidth = content.Bounds.Width - before.Width;
        if (crafting || furnace) growWidth = Math.Max(0, growWidth);

        Root.Resize(Root.Bounds.Width + growWidth, Root.Bounds.Height + content.Bounds.Height - before.Height);
        SetTitle("InputTitleText", 0, inputWidth);
        SetTitle("OutputTitleText", inputWidth, outputWidth);
        CentreSection("out", "OutputProgressBar");
    }

    /// <summary>
    /// Fits the output panel and puts its column at <paramref name="x"/>, as tall as the inputs or the output, whichever is taller. A furnace's data
    /// panel fills the column below the output panel (FUN_140151a30); Meitou keeps it at least two rows high, growing the column, so its Active row
    /// is not cut off when the output is about as tall as the grid (the original then cuts it).
    /// </summary>
    void FitOutput(Vector2 size, float x, float inputHeight, bool furnace)
    {
        FitPanel("OutputPanel", "out", size);
        var panel = this["OutputPanel"].Bounds;
        var result = this["OutputColumn"];
        float dataHeight = furnace ? MathF.Ceiling(2f * _lines / DatapanelRows.DefaultPerScreen) : 0;
        result.Move(x, result.Bounds.Y);
        result.Resize(panel.Width, Math.Max(panel.Height + dataHeight, inputHeight));
        if (!furnace) return;

        var data = this["OutputDataPanel"];
        data.Move(0, panel.Y + panel.Height);
        data.Resize(panel.Width, result.Bounds.Height - panel.Height);
    }

    /// <summary>
    /// Fits the input panels independently, stacks the second below the first and uses their maximum width for the column.
    /// </summary>
    float FitInputs(IReadOnlyList<Vector2> inputs)
    {
        float width = 0, height = 0;
        for (int i = 0; i < inputs.Count; i++)
        {
            string n = (i + 1).ToString(CultureInfo.InvariantCulture);
            FitPanel($"Input{n}Panel", $"in{n}", inputs[i]);
            var panel = this[$"Input{n}Panel"];
            panel.Move(panel.Bounds.X, height);
            width = Math.Max(width, panel.Bounds.Width);
            height += panel.Bounds.Height;
        }

        this["InputColumn"].Resize(width, height);
        for (int i = 0; i < inputs.Count; i++)
        {
            string n = (i + 1).ToString(CultureInfo.InvariantCulture);
            CentreSection($"in{n}", $"Input{n}ProgressBar");
        }

        return width;
    }

    /// <summary>
    /// Enlarges the enclosing panel by the grid's positive size delta; smaller grids retain the layout's minimum panel dimensions.
    /// </summary>
    void FitPanel(string panelName, string sectionName, Vector2 size)
    {
        var section = this[sectionName];
        var panel = this[panelName];
        float dx = Math.Max(0, size.X - section.Bounds.Width), dy = Math.Max(0, size.Y - section.Bounds.Height);
        section.Resize(size.X, size.Y);
        panel.Resize(panel.Bounds.Width + dx, panel.Bounds.Height + dy);
    }

    /// <summary>
    /// Centres a grid and its progress bar independently in their shared content panel.
    /// </summary>
    void CentreSection(string name, string bar)
    {
        if (!_named.TryGetValue(name, out var section) || !_named.TryGetValue(bar, out var progress)) return;
        var parent = _named.Values.FirstOrDefault(n => n.Children.Contains(section));
        if (parent is null) return;

        section.Move((parent.Bounds.Width - section.Bounds.Width) / 2, section.Bounds.Y);
        progress.Move((parent.Bounds.Width - progress.Bounds.Width) / 2, progress.Bounds.Y);
    }

    /// <summary>
    /// Aligns a section header with its final column, retaining its layout height.
    /// </summary>
    void SetTitle(string name, float x, float width)
    {
        var title = this[name];
        title.Resize(width, title.Bounds.Height);
        title.Move(x, 0);
    }
}
