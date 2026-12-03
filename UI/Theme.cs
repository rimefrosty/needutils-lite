using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace RimeToolsNext.UI;

internal enum Tone { Info, Good, Warn, Bad }

internal static class Theme
{
#if LITE
    public static readonly Color Sidebar = Color.FromArgb(26, 32, 38);
    public static readonly Color SidebarHover = Color.FromArgb(40, 48, 43);
    public static readonly Color SidebarActive = Color.FromArgb(40, 49, 40);
    public static readonly Color SidebarText = Color.FromArgb(163, 173, 184);

    public static readonly Color Surface = Color.FromArgb(23, 28, 34);
    public static readonly Color CardBack = Color.FromArgb(32, 38, 45);
    public static readonly Color Border = Color.FromArgb(52, 61, 71);

    public static readonly Color Text = Color.FromArgb(228, 233, 239);
    public static readonly Color Muted = Color.FromArgb(160, 170, 181);

    public static readonly Color Accent = Color.FromArgb(130, 189, 88);
    public static readonly Color AccentHover = Color.FromArgb(115, 173, 73);
    public static readonly Color Good = Color.FromArgb(130, 189, 88);
#else
    public static readonly Color Sidebar = Color.FromArgb(24, 28, 40);
    public static readonly Color SidebarHover = Color.FromArgb(38, 44, 60);
    public static readonly Color SidebarActive = Color.FromArgb(46, 54, 76);
    public static readonly Color SidebarText = Color.FromArgb(196, 203, 220);

    public static readonly Color Surface = Color.FromArgb(243, 245, 249);
    public static readonly Color CardBack = Color.White;
    public static readonly Color Border = Color.FromArgb(224, 228, 236);

    public static readonly Color Text = Color.FromArgb(30, 35, 48);
    public static readonly Color Muted = Color.FromArgb(108, 116, 134);

    public static readonly Color Accent = Color.FromArgb(70, 115, 240);
    public static readonly Color AccentHover = Color.FromArgb(54, 98, 222);
    public static readonly Color Good = Color.FromArgb(40, 160, 95);
#endif
    public static readonly Color Warn = Color.FromArgb(222, 140, 30);
    public static readonly Color Bad = Color.FromArgb(210, 65, 65);

    public static readonly Font Base = new("Segoe UI", 9.5f);
    public static readonly Font Bold = new("Segoe UI Semibold", 9.5f);
    public static readonly Font Title = new("Segoe UI Semibold", 11.5f);
    public static readonly Font Big = new("Segoe UI Semibold", 16f);
    public static readonly Font Small = new("Segoe UI", 8.5f);

    public static Color ToneColor(Tone tone) => tone switch
    {
        Tone.Good => Good,
        Tone.Warn => Warn,
        Tone.Bad => Bad,
        _ => Muted,
    };

    /// <summary>Muted paragraph. Cards and pages re-wrap it to their current width whenever they are resized.</summary>
    public static Label MutedLabel(string text, int maxWidth = 640) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(maxWidth, 0),
        ForeColor = Muted,
        Margin = new Padding(0, 0, 0, 8),
        Tag = "wrap",
    };

    public static Label InlineLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Muted,
        Margin = new Padding(8, 7, 8, 0),
    };

    static void Flat(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.Cursor = Cursors.Hand;
        b.AutoSize = true;
        b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        b.MinimumSize = new Size(0, 32);
        b.Padding = new Padding(10, 2, 10, 2);
        b.Margin = new Padding(0, 0, 8, 0);
        b.UseVisualStyleBackColor = false;
    }

    public static void Primary(Button b)
    {
        Flat(b);
        b.BackColor = Accent;
#if LITE
        b.ForeColor = Color.FromArgb(24, 33, 17);
#else
        b.ForeColor = Color.White;
#endif
        b.FlatAppearance.MouseOverBackColor = AccentHover;
        b.FlatAppearance.MouseDownBackColor = AccentHover;
    }

    public static void Secondary(Button b)
    {
        Flat(b);
        b.BackColor = CardBack;
        b.ForeColor = Text;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = Border;
        b.FlatAppearance.MouseOverBackColor = Surface;
        b.FlatAppearance.MouseDownBackColor = Border;
    }

    public static void StyleInputs(Control root)
    {
        if (root is TextBoxBase or ComboBox or NumericUpDown or ListBox)
        {
            root.BackColor = CardBack;
            root.ForeColor = Text;
        }
        else if (root is CheckBox or RadioButton)
        {
            root.ForeColor = Text;
        }
        else if (root is LinkLabel link)
        {
            link.ForeColor = Text;
            link.LinkColor = Accent;
            link.ActiveLinkColor = AccentHover;
            link.VisitedLinkColor = Accent;
        }

        foreach (Control child in root.Controls)
            StyleInputs(child);
    }

    public static void StyleGrid(DataGridView g)
    {
        g.BorderStyle = BorderStyle.None;
        g.BackgroundColor = CardBack;
        g.GridColor = Border;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = 34;
        g.ColumnHeadersDefaultCellStyle.BackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
        g.ColumnHeadersDefaultCellStyle.Font = Small;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Muted;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
        g.DefaultCellStyle.BackColor = CardBack;
        g.DefaultCellStyle.ForeColor = Text;
#if LITE
        g.DefaultCellStyle.SelectionBackColor = SidebarActive;
#else
        g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(230, 237, 255);
#endif
        g.DefaultCellStyle.SelectionForeColor = Text;
        g.DefaultCellStyle.Padding = new Padding(4, 0, 0, 0);
        g.RowTemplate.Height = 32;
        g.RowHeadersVisible = false;
        g.AllowUserToResizeRows = false;
        g.AllowUserToAddRows = true;
        g.AllowUserToDeleteRows = true;
        g.AutoGenerateColumns = false;
        g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        g.MultiSelect = false;
        g.EditMode = DataGridViewEditMode.EditOnEnter;
        g.Height = 250;

        Hints.Attach(g);
    }

    /// <summary>
    /// Hover text for grids, drawn in the app's own colours. The stock WinForms cell tooltip is a white
    /// system window that keeps floating over the game after focus moves away, so it is switched off and
    /// replaced with one that hides as soon as the pointer leaves the grid or the app loses focus.
    /// </summary>
    internal static class Hints
    {
        static readonly ToolTip Tip = new()
        {
            BackColor = Color.FromArgb(28, 32, 41),
            ForeColor = Color.FromArgb(235, 238, 245),
            InitialDelay = 350,
            ReshowDelay = 100,
            AutoPopDelay = 8000,
            UseAnimation = false,
            UseFading = false,
        };

        static Control? shownOn;

        public static void Attach(DataGridView grid)
        {
            grid.ShowCellToolTips = false;
            grid.CellMouseEnter += (_, e) => Show(grid, e.RowIndex, e.ColumnIndex);
            grid.CellMouseLeave += (_, _) => Hide();
            grid.MouseLeave += (_, _) => Hide();
            grid.DataSourceChanged += (_, _) => Hide();

            var bound = false;
            void BindForm(object? sender, EventArgs e)
            {
                if (bound || grid.FindForm() is not { } form) return;
                bound = true;
                form.Deactivate += (_, _) => Hide();
                form.FormClosed += (_, _) => Hide();
            }

            grid.HandleCreated += BindForm;
            grid.ParentChanged += BindForm;
        }

        static void Show(DataGridView grid, int row, int column)
        {
            try
            {
                if (row < 0 || column < 0 || grid.Rows[row].IsNewRow)
                {
                    Hide();
                    return;
                }

                var text = grid.Columns[column].ToolTipText;
                var cell = grid.Rows[row].Cells[column].ToolTipText;
                if (!string.IsNullOrWhiteSpace(cell)) text = cell;
                if (string.IsNullOrWhiteSpace(text))
                {
                    Hide();
                    return;
                }

                var rect = grid.GetCellDisplayRectangle(column, row, false);
                Tip.Show(text, grid, new Point(rect.Left + 14, rect.Bottom + 6), 8000);
                shownOn = grid;
            }
            catch
            {
                // never let a hover hint break the page
            }
        }

        static void Hide()
        {
            var owner = shownOn;
            shownOn = null;
            if (owner == null) return;

            try { Tip.Hide(owner); }
            catch { /* the grid or form may already be gone */ }
        }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string? subIdList);

    /// <summary>Dark frame on Windows 10 1809+, coloured caption and text on Windows 11.</summary>
    public static void DarkTitleBar(Form form)
    {
        var handle = form.Handle;
        int dark = 1;
        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
        int caption = ColorRef(Sidebar);
        DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR
        int text = ColorRef(SidebarText);
        DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));    // DWMWA_TEXT_COLOR
    }

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    static void ApplyDarkScrollbars(Control c)
    {
        try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }
        catch { /* not supported here: keep the default scrollbars */ }
    }

    /// <summary>Scrollbars are drawn by Windows, so the dark style is applied to the control's window (and a grid's own scrollbars).</summary>
    public static void DarkScrollbars(Control c)
    {
        void Apply()
        {
            ApplyDarkScrollbars(c);
            if (c is DataGridView)
                foreach (var sb in c.Controls.OfType<ScrollBar>()) ApplyDarkScrollbars(sb);
        }

        if (c.IsHandleCreated) Apply();
        c.HandleCreated += (_, _) => Apply();
    }

    /// <summary>Applies the dark scrollbars to every scrollable control under a page.</summary>
    public static void Themed(Control root)
    {
        if (root is ScrollableControl or DataGridView or TextBoxBase { Multiline: true }) DarkScrollbars(root);
        foreach (Control child in root.Controls) Themed(child);
    }

    /// <summary>Owner-drawn tabs in the app's colours (the default tabs are white).</summary>
    public static void StyleTabs(TabControl tabs)
    {
        tabs.BackColor = Surface;
        tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
        tabs.ItemSize = new Size(150, 32);
        tabs.DrawItem += (_, e) =>
        {
            var selected = e.Index == tabs.SelectedIndex;
            var bounds = e.Bounds;
            using (var back = new SolidBrush(selected ? CardBack : Surface))
                e.Graphics.FillRectangle(back, bounds);
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, selected ? Bold : Base, bounds,
                selected ? Text : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (selected)
            {
                using var bar = new SolidBrush(Accent);
                e.Graphics.FillRectangle(bar, bounds.X, bounds.Bottom - 3, bounds.Width, 3);
            }
        };
    }

    public static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>
/// White panel with a title, optional description and label/value rows.
/// Normal cards grow to fit their content; a <c>fill</c> card stretches to its cell and can hold one
/// control (usually a grid) that takes all the remaining height.
/// </summary>
internal sealed class Card : Panel
{
    readonly TableLayoutPanel layout = new() { ColumnCount = 2, Padding = Padding.Empty, Margin = Padding.Empty };
    int rows;

    public Label Heading { get; }

    public Card(string title, string? description = null, bool fill = false)
    {
        DoubleBuffered = true;
        BackColor = Theme.CardBack;
        Padding = new Padding(20, 16, 20, 18);
        Margin = new Padding(0, 0, 0, 14);
        Dock = DockStyle.Fill;

        if (fill)
        {
            layout.Dock = DockStyle.Fill;
        }
        else
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.Dock = DockStyle.Top;
            layout.AutoSize = true;
            layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        Heading = new Label
        {
            Text = title,
            Font = Theme.Title,
            ForeColor = Theme.Text,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6),
        };
        AddFull(Heading);
        if (description != null) AddFull(Theme.MutedLabel(description, 620));

        Controls.Add(layout);
        layout.SizeChanged += (_, _) => Rewrap();
    }

    /// <summary>Tighter padding for pages that have to fit a lot on screen.</summary>
    public Card Dense()
    {
        Padding = new Padding(16, 10, 16, 12);
        Margin = new Padding(0, 0, 0, 10);
        return this;
    }

    public Card NoHeading()
    {
        Heading.Visible = false;
        return this;
    }

    void NewRow(SizeType type = SizeType.AutoSize, float height = 0)
    {
        layout.RowStyles.Add(new RowStyle(type, height));
        layout.RowCount = ++rows;
    }

    public void AddFull(Control control)
    {
        NewRow();
        layout.Controls.Add(control, 0, rows - 1);
        layout.SetColumnSpan(control, 2);
    }

    public void AddRow(string label, Control control)
    {
        NewRow();
        layout.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            ForeColor = Theme.Text,
            Margin = new Padding(0, 6, 12, 6),
        }, 0, rows - 1);
        control.Anchor = AnchorStyles.Left;
        control.Margin = new Padding(0, 3, 0, 3);
        layout.Controls.Add(control, 1, rows - 1);
    }

    /// <summary>Adds a control that takes all the height the card has left (use on a fill card).</summary>
    public void AddFill(Control control)
    {
        NewRow(SizeType.Percent, 100);
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(0, 6, 0, 0);
        layout.Controls.Add(control, 0, rows - 1);
        layout.SetColumnSpan(control, 2);
    }

    void Rewrap()
    {
        var width = Math.Max(120, layout.ClientSize.Width);
        foreach (Control c in layout.Controls)
        {
            if (c is Label { Tag: "wrap" } label && label.MaximumSize.Width != width)
                label.MaximumSize = new Size(width, 0);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

/// <summary>
/// A page that always fits the window: a title on top and a body that fills the rest. Scrollbars only appear
/// when the window gets smaller than the page's minimum size.
/// </summary>
internal class FlexPage : Panel
{
    readonly TableLayoutPanel root = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };

    /// <summary>Put the page's content here. Dock it Top for natural height, or Fill to use the whole area.</summary>
    public Panel Body { get; } = new() { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty };

    public FlexPage(string title, string subtitle, int minWidth = 600, int minHeight = 400, Control? headerTrailing = null)
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        AutoScrollMinSize = new Size(minWidth, minHeight);
        BackColor = Theme.Surface;
        Padding = new Padding(24, 16, 24, 10);

        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heading = new Label
        {
            Text = title,
            Font = Theme.Big,
            ForeColor = Theme.Text,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2),
        };
        var sub = Theme.MutedLabel(subtitle, 900);
        sub.Margin = new Padding(0, 0, 0, 10);

        var header = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty,
        };
        header.Controls.Add(heading);
        header.Controls.Add(sub);

        if (headerTrailing == null)
        {
            root.Controls.Add(header, 0, 0);
        }
        else
        {
            var headerRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
            };
            headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            headerTrailing.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            headerTrailing.Margin = new Padding(12, 4, 0, 0);
            headerRow.Controls.Add(header, 0, 0);
            headerRow.Controls.Add(headerTrailing, 1, 0);
            root.Controls.Add(headerRow, 0, 0);
        }
        root.Controls.Add(Body, 0, 1);
        Controls.Add(root);

        root.SizeChanged += (_, _) => sub.MaximumSize = new Size(Math.Max(200, root.ClientSize.Width), 0);
    }
}

/// <summary>
/// Lays its items out in as many equal columns as fit (each at least <c>minCellWidth</c> wide) and wraps the rest
/// onto new rows, so a row of cards becomes a column when the window narrows. Height follows the content.
/// </summary>
internal sealed class ReflowGrid : TableLayoutPanel
{
    readonly List<Control> items = new();
    readonly int minCell;
    readonly int gap;
    int columns;

    public ReflowGrid(int minCellWidth, int gap = 12)
    {
        minCell = minCellWidth;
        this.gap = gap;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = Padding.Empty;
    }

    public void Add(Control item)
    {
        items.Add(item);
        item.Dock = DockStyle.Fill;
        Reflow(force: true);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Reflow(force: false);
    }

    void Reflow(bool force)
    {
        if (items.Count == 0) return;

        var n = Math.Clamp((Width + gap) / (minCell + gap), 1, items.Count);
        if (!force && n == columns) return;
        columns = n;

        SuspendLayout();
        Controls.Clear();
        ColumnStyles.Clear();
        RowStyles.Clear();

        var rows = (items.Count + n - 1) / n;
        ColumnCount = n;
        RowCount = rows;
        for (var c = 0; c < n; c++) ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / n));
        for (var r = 0; r < rows; r++) RowStyles.Add(new RowStyle(SizeType.AutoSize));

        for (var i = 0; i < items.Count; i++)
        {
            var lastInRow = i % n == n - 1;
            items[i].Margin = new Padding(0, 0, lastInRow ? 0 : gap, gap);
            Controls.Add(items[i], i % n, i / n);
        }
        ResumeLayout(true);
    }
}

/// <summary>Two panels side by side when there is room, stacked when there isn't.</summary>
internal sealed class SplitView : TableLayoutPanel
{
    const int Gap = 14;

    readonly Control first;
    readonly Control second;
    readonly float ratio;
    readonly int breakWidth;
    readonly bool firstAutoWhenStacked;
    bool? wide;

    /// <param name="ratio">Share of the width the first panel gets when side by side (0-1).</param>
    /// <param name="breakWidth">Below this width the panels are stacked.</param>
    /// <param name="firstAutoWhenStacked">Stacked: first panel keeps its natural height and the second takes the rest. Otherwise both share the height.</param>
    public SplitView(Control first, Control second, float ratio, int breakWidth, bool firstAutoWhenStacked,
        DockStyle firstDock = DockStyle.Fill)
    {
        this.first = first;
        this.second = second;
        this.ratio = ratio;
        this.breakWidth = breakWidth;
        this.firstAutoWhenStacked = firstAutoWhenStacked;

        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        first.Dock = firstDock;
        second.Dock = DockStyle.Fill;
        Apply(true);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        var isWide = Width >= breakWidth;
        if (wide != isWide) Apply(isWide);
    }

    void Apply(bool isWide)
    {
        wide = isWide;
        SuspendLayout();
        Controls.Clear();
        ColumnStyles.Clear();
        RowStyles.Clear();

        if (isWide)
        {
            ColumnCount = 2;
            RowCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, ratio * 100f));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, (1 - ratio) * 100f));
            RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            first.Margin = new Padding(0, 0, Gap, 0);
            second.Margin = Padding.Empty;
            Controls.Add(first, 0, 0);
            Controls.Add(second, 1, 0);
        }
        else
        {
            ColumnCount = 1;
            RowCount = 2;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            if (firstAutoWhenStacked)
            {
                RowStyles.Add(new RowStyle(SizeType.AutoSize));
                RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            }
            else
            {
                RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
                RowStyles.Add(new RowStyle(SizeType.Percent, 45f));
            }
            first.Margin = new Padding(0, 0, 0, Gap);
            second.Margin = Padding.Empty;
            Controls.Add(first, 0, 0);
            Controls.Add(second, 0, 1);
        }
        ResumeLayout(true);
    }
}

/// <summary>A scrolling page with a big title and cards stacked underneath (used by the calibration window).</summary>
internal class Page : TableLayoutPanel
{
    int row;

    public Page(string title, string subtitle)
    {
        Dock = DockStyle.Fill;
        ColumnCount = 1;
        AutoScroll = true;
        BackColor = Theme.Surface;
        Padding = new Padding(28, 22, 28, 12);
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        Add(new Label
        {
            Text = title,
            Font = Theme.Big,
            ForeColor = Theme.Text,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2),
        });
        Add(Theme.MutedLabel(subtitle, 700));
    }

    public void Add(Control control)
    {
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(control, 0, row++);
    }

    /// <summary>Adds a control that takes all remaining height.</summary>
    public void AddFill(Control control)
    {
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        control.Dock = DockStyle.Fill;
        Controls.Add(control, 0, row++);
    }

    /// <summary>Keeps cards compact at the top when the page is taller than its content.</summary>
    public void Finish()
    {
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        RowCount = row + 1;
    }
}

internal sealed class NavButton : Button
{
    bool selected;

    public NavButton(string text)
    {
        Text = text;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = Theme.SidebarHover;
        FlatAppearance.MouseDownBackColor = Theme.SidebarActive;
        BackColor = Theme.Sidebar;
        ForeColor = Theme.SidebarText;
        TextAlign = ContentAlignment.MiddleLeft;
        Padding = new Padding(22, 0, 0, 0);
        Margin = Padding.Empty;
        Size = new Size(190, 42);
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
    }

    public bool Selected
    {
        get => selected;
        set
        {
            selected = value;
            BackColor = value ? Theme.SidebarActive : Theme.Sidebar;
            ForeColor = value ? Color.White : Theme.SidebarText;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        base.OnPaint(pevent);
        if (!selected) return;
        using var brush = new SolidBrush(Theme.Accent);
        pevent.Graphics.FillRectangle(brush, 0, 0, 4, Height);
    }
}

/// <summary>Compact HP/SP gauge: caption and percentage on top, a rounded bar underneath.</summary>
internal sealed class VitalBar : Control
{
    readonly string label;
    readonly Color fill;
    uint value, max;

    public VitalBar(string label, Color fill)
    {
        this.label = label;
        this.fill = fill;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.CardBack;
        Font = Theme.Small;
        Height = 24;
        MinimumSize = new Size(100, 24);
        Margin = new Padding(0, 0, 18, 0);
    }

    public void Set(uint current, uint maximum)
    {
        value = current;
        max = maximum;
        Invalidate();
    }

    public void Clear() => Set(0, 0);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var fraction = max == 0 ? 0 : Math.Min(1.0, (double)value / max);
        var caption = max == 0 ? $"{label}   —" : $"{label}   {value:N0} / {max:N0}";
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoClipping;

        TextRenderer.DrawText(g, caption, Font, new Point(0, 0), Theme.Muted, flags);
        if (max > 0)
        {
            TextRenderer.DrawText(g, $"{fraction * 100:0}%", Font, new Rectangle(0, 0, Width, 16),
                Theme.Muted, flags | TextFormatFlags.Right);
        }

        var track = new Rectangle(0, Height - 10, Width - 1, 8);
        using (var path = Theme.RoundedRect(track, 4))
        using (var brush = new SolidBrush(Color.FromArgb(230, 233, 241)))
            g.FillPath(brush, path);

        var width = (int)(track.Width * fraction);
        if (width <= 0) return;
        width = Math.Max(width, 8);
        using var fillPath = Theme.RoundedRect(new Rectangle(track.X, track.Y, width, track.Height), 4);
        using var fillBrush = new SolidBrush(fill);
        g.FillPath(fillBrush, fillPath);
    }
}
