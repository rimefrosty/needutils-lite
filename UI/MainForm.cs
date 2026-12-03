using System.ComponentModel;
using System.Diagnostics;
using System.Media;
using RimeToolsNext.Core;
#if !LITE
using RimeToolsNext.Core.Meter;
#endif

namespace RimeToolsNext.UI;

internal sealed class MainForm : Form
{
    sealed record ProcItem(int Pid, string Name, string Title)
    {
        public override string ToString() => string.IsNullOrWhiteSpace(Title) ? $"{Name} ({Pid})" : $"{Name} ({Pid})  ·  {Title}";
    }

    readonly ClientStore store = ClientStore.Load();
    readonly ProfileStore profiles = new();
    readonly Engine engine = new();
#if !LITE
    readonly DamageMeter meter = new();
#endif
    readonly ToolTip tips = new() { InitialDelay = 400, ReshowDelay = 200 };
    Profile profile;
    GameProcess? game;
    bool loading;
    TableLayoutPanel? shell;
    Control? vitalsStrip;
    Control? topBar;
    TableLayoutPanel? barGrid;

    // connection bar
    readonly ComboBox cbProcess = new() { DropDownStyle = ComboBoxStyle.DropDownList, MinimumSize = new Size(140, 0) };
    readonly Button btnRefresh = new() { Text = "Refresh" };
    readonly Button btnAttach = new() { Text = "Attach" };
    readonly Button btnCalibrate = new() { Text = "Calibrate…" };
    readonly ComboBox cbProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, MinimumSize = new Size(140, 0) };
    readonly Button btnNewProfile = new() { Text = "New" };
    readonly Button btnSaveProfile = new() { Text = "Save" };
    readonly Button btnDeleteProfile = new() { Text = "Delete" };
    readonly Button btnToggle = new() { Enabled = false, Font = Theme.Title, Cursor = Cursors.Hand };
    readonly Label lblCharacter = new() { AutoSize = true, Font = Theme.Title, ForeColor = Theme.Text, Text = "Not attached", Margin = Padding.Empty };
    readonly VitalBar hpBar = new("HP", Color.FromArgb(226, 88, 100));
    readonly VitalBar spBar = new("SP", Color.FromArgb(72, 132, 238));
    readonly Label lblStats = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Base, Margin = new Padding(0, 2, 0, 0) };
    readonly Label lblGuild = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 2, 0, 0) };
    ClientSession? attachedSession;

    // footer
    readonly Label lblDot = new() { Text = "●", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 2, 6, 0) };
    readonly Label lblStatus = new() { AutoSize = true, ForeColor = Theme.Text, Text = "Pick your game client and press Attach.", Margin = new Padding(0, 2, 0, 0) };

    // buffs
    readonly CheckBox chkBuffs = new() { Text = "Enable buff && status rules", AutoSize = true, Font = Theme.Bold, Margin = new Padding(0, 5, 18, 0) };
    readonly NumericUpDown nudRetry = Nud(100, 10000);
    readonly DataGridView gridBuffs = new() { AutoGenerateColumns = false };
    BindingList<BuffRule> ruleList = new();

    // spam
    readonly CheckBox chkSpam = new() { Text = "Enable key spam", AutoSize = true, Font = Theme.Bold, Margin = new Padding(0, 0, 0, 10) };
    readonly NumericUpDown nudSpamDelay = Nud(10, 1000);
    readonly DataGridView gridSpam = new() { AutoGenerateColumns = false };
    BindingList<SpamEntry> spamList = new();

    // ATK x DEF
    readonly CheckBox chkAtkDef = new() { Text = "Enable ATK x DEF", AutoSize = true, Font = Theme.Bold, Margin = new Padding(0, 0, 0, 10) };
    readonly KeyBox atkHotkey = new(), defHotkey = new(), toggleModeHotkey = new();
    readonly NumericUpDown nudAtkDefDelay = Nud(10, 2000);
    readonly Label lblMode = new() { AutoSize = true, Font = Theme.Bold, ForeColor = Theme.Muted, Text = "not switched yet" };
    readonly DataGridView gridAtk = new() { AutoGenerateColumns = false }, gridDef = new() { AutoGenerateColumns = false };
    BindingList<ModeKey> atkList = new(), defList = new();

    // settings
    readonly ComboBox cbInput = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
    readonly KeyBox toggleKey = new();
    readonly CheckBox chkAlt = new() { Text = "Pause while Alt is held (chat and shortcuts)", AutoSize = true };
    readonly Label lblClients = new() { AutoSize = true, ForeColor = Theme.Muted };

    // log
    readonly Font logFont = new("Consolas", 9f);
    readonly TextBox txtLog = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
        BackColor = Theme.CardBack, ForeColor = Theme.Text,
    };

    // drops
    readonly TextBox txtDropFilter = new() { Width = 180, PlaceholderText = "Search a monster" };
    readonly TextBox txtItemFilter = new() { Width = 180, PlaceholderText = "Search an item" };
    readonly Label lblMonstersHint = new() { Dock = DockStyle.Fill, ForeColor = Theme.Muted, Padding = new Padding(4, 12, 0, 0), TextAlign = ContentAlignment.TopLeft };
    readonly Panel monstersHost = new() { Dock = DockStyle.Fill, BackColor = Theme.CardBack };
    readonly DataGridView gridMonsters = new();
    readonly DataGridView gridDrops = new();
    readonly Card dropsCard = new Card("Drops", null, fill: true).Dense();
    readonly TextBox txtItemSearch = new() { Width = 260, PlaceholderText = "Item name or ID" };
    readonly DataGridView gridItems = new();
    readonly Card itemsResultsCard = new Card("Items", null, fill: true).Dense();
    readonly Card itemsDetailCard = new Card("Item", null, fill: true).Dense();
    readonly Button btnWhoDrops = new() { Text = "Who drops this  →", Visible = false };
    readonly Label lblItemsHint = new() { Dock = DockStyle.Fill, ForeColor = Theme.Muted, Padding = new Padding(4, 12, 0, 0), TextAlign = ContentAlignment.TopLeft };
    readonly Panel itemsResultsHost = new() { Dock = DockStyle.Fill, BackColor = Theme.CardBack };
    Action? showDropsTab;
    string shownItemName = "";
    readonly TextBox txtItemsDetail = new()
    {
        Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.CardBack,
        ForeColor = Theme.Text, Font = Theme.Base, Dock = DockStyle.Fill,
    };
    string selectedMonster = "";
    readonly LinkLabel lnkItemId = new() { AutoSize = true, Font = Theme.Base, Margin = new Padding(0, 0, 0, 8) };
    int shownItemId;

    // alerts
    readonly CheckBox chkLowHp = new() { Text = "Low HP warning below", AutoSize = true };
    readonly NumericUpDown nudLowHp = Nud(5, 90);
    readonly CheckBox chkDeath = new() { Text = "Alert when you die", AutoSize = true };
    int lastHp = -1;
    bool lowHpWarned;

    readonly List<NavButton> navButtons = new();
    readonly List<Control> pages = new();
    readonly List<Func<Control>?> pageBuilders = new();   // null = built at startup
#if LITE
    readonly ComboBox cbOverviewProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    Label? lblSidebarProfile;
    Label? lblOverviewConnection;
    Label? lblOverviewCharacter;
    Label? lblOverviewToggle;
    Label? lblOverviewRunState;
    Label? lblOverviewFooter;
#endif

    public MainForm()
    {
        txtLog.Font = logFont;
        AppPaths.Ensure();
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Theme.Base;
        BackColor = Theme.Surface;
        Text = AppInfo.Name;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? Icon; } catch { /* keep the default icon */ }
        ClientSize = new Size(900, 660);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = false;

        profile = profiles.Load(profiles.LastUsed());
        GameLaunch.RecoverIfNeeded();
#if LITE
        profile.Buffs.Enabled = false;   // Lite has no buffs page; don't run rules that can't be edited here
#endif

        BuildUi();
        WireEvents();
        RefreshProfileList();
#if LITE
        Shown += (_, _) => CheckForUpdate();
#endif
        ProfileToUi();
        RefreshProcesses();
        UpdateClientCount();
        StyleToggle();
        ShowPage(0);
        AdjustSidebar();

        Resize += (_, _) => AdjustSidebar();
        AppLog.Message += OnLog;
        engine.VitalsChanged += OnVitals;
        engine.EnabledChanged += OnEnabledChanged;
        engine.SessionEnded += OnSessionEnded;
        engine.AtkDef.ModeChanged += OnAtkDefMode;
        StartWatchdog();
    }

    static NumericUpDown Nud(int min, int max) => new() { Minimum = min, Maximum = max, Width = 80, Value = min };

    static FlowLayoutPanel Flow(params Control[] controls) => Ui.Flow(controls);

    static Label FieldLabel(string text) => Ui.FieldLabel(text);

    // ---------------------------------------------------------------- layout

    void BuildUi()
    {
        shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.Controls.Add(BuildSidebar(), 0, 0);
        shell.Controls.Add(BuildMain(), 1, 0);
        Controls.Add(shell);
    }

    /// <summary>A slimmer sidebar on narrow windows leaves more room for the page.</summary>
    void AdjustSidebar()
    {
        if (shell == null) return;
        var width = ClientSize.Width < 960 ? 150 : 190;
        if ((int)shell.ColumnStyles[0].Width != width) shell.ColumnStyles[0].Width = width;
    }

    Control BuildSidebar()
    {
        var side = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Sidebar,
            ColumnCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

#if LITE
        var names = new[] { "◉  Overview", "⌨  Key spam", "⇄  ATK x DEF", "⌕  Items && Drops", "◇  Client mods" };
#else
        var names = new[] { "Startup", "Buffs & status", "Key spam", "ATK x DEF", "DPS Meter", "Items && Drops", "Settings" };
#endif

        side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        side.Controls.Add(new Label
        {
#if LITE
            Text = "NEED UTILS",
#else
            Text = "Need Utils",
#endif
            Font = Theme.Big,
            ForeColor = Color.White,
            AutoSize = true,
            Margin = new Padding(22, 26, 0, 0),
        }, 0, 0);

        side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        side.Controls.Add(new Label
        {
            Text = $"NEED RO  ·  v{AppInfo.Version}",
            Font = Theme.Small,
            ForeColor = Theme.SidebarText,
            AutoSize = true,
            Margin = new Padding(24, 0, 0, 24),
        }, 0, 1);

        for (var i = 0; i < names.Length; i++)
        {
            var index = i;
            var button = new NavButton(names[i]) { Dock = DockStyle.Fill };
            button.Click += (_, _) => ShowPage(index);
            navButtons.Add(button);
            side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            side.Controls.Add(button, 0, 2 + i);
        }

        // Lite mirrors the mockup's workspace footer; the main build keeps its existing nav layout.
#if LITE
        side.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var workspace = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(22, 10, 12, 8), Margin = Padding.Empty };
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        workspace.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        workspace.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        workspace.Controls.Add(new Label { Text = "PROFILE", AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted, Margin = Padding.Empty }, 0, 0);
        lblSidebarProfile = new Label { AutoSize = true, ForeColor = Theme.SidebarText, Text = profile.Name, Margin = new Padding(0, 5, 0, 8) };
        workspace.Controls.Add(lblSidebarProfile, 0, 1);
        var workspaceRow = 2 + names.Length + 1;
        side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        side.Controls.Add(workspace, 0, workspaceRow);

        var settings = new NavButton("⚙  Settings") { Dock = DockStyle.Fill };
        settings.Click += (_, _) => ShowPage(names.Length);
        navButtons.Add(settings);
        side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        side.Controls.Add(settings, 0, workspaceRow + 1);
        side.RowCount = workspaceRow + 2;
#else
        // Spacer row that soaks up the leftover height, so the last button keeps its normal size.
        side.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        side.RowCount = 2 + names.Length + 1;
#endif
        return side;
    }

    Control BuildMain()
    {
        var main = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty, Padding = Padding.Empty };
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        main.Controls.Add(BuildBar(), 0, 0);

        var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        // Pages are built the first time they're shown, so memory is only used for pages you open.
#if LITE
        AddPage(content, BuildOverviewPage);
#else
        AddPage(content, BuildStartupPage);
#endif
#if !LITE
        AddPage(content, BuildBuffPage);
#endif
        AddPage(content, BuildSpamPage);
        AddPage(content, BuildAtkDefPage);
#if !LITE
        // Built at startup: the meter tracks in the background once you're attached, not only while its page is open.
        AddEagerPage(content, new MeterPage(meter));
#endif
        AddPage(content, BuildItemsAndDropsPage);
#if LITE
        AddPage(content, () => new ModsPage(SetStatus, () => ShowPage(pages.Count - 1)));
#endif
        AddPage(content, BuildSettingsPage);
        main.Controls.Add(content, 0, 1);

        main.Controls.Add(BuildFooter(), 0, 2);
        return main;
    }

    Control BuildBar()
    {
        Theme.Secondary(btnRefresh);
        Theme.Primary(btnAttach);
        Theme.Secondary(btnCalibrate);
        Theme.Secondary(btnNewProfile);
        Theme.Secondary(btnSaveProfile);
        Theme.Secondary(btnDeleteProfile);

        foreach (var b in new[] { btnRefresh, btnAttach, btnCalibrate, btnNewProfile, btnSaveProfile, btnDeleteProfile })
        {
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(0, 3, 8, 3);
        }
        btnCalibrate.Margin = new Padding(0, 3, 0, 3);
        btnDeleteProfile.Margin = new Padding(0, 3, 0, 3);

        foreach (var c in new[] { cbProcess, cbProfile })
        {
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            c.Margin = new Padding(0, 3, 10, 3);
            c.BackColor = Theme.CardBack;
            c.ForeColor = Theme.Text;
        }

        cbProcess.Anchor = AnchorStyles.Left;
        cbProcess.Width = 320;
        btnToggle.FlatStyle = FlatStyle.Flat;
        btnToggle.FlatAppearance.BorderSize = 0;
        btnToggle.UseVisualStyleBackColor = false;
        btnToggle.Dock = DockStyle.Fill;
        btnToggle.MinimumSize = new Size(130, 0);
        btnToggle.Margin = new Padding(18, 3, 0, 3);

        var bar = new Panel { Dock = DockStyle.Top, BackColor = Theme.CardBack, Padding = new Padding(20, 16, 20, 16), AutoSize = true, Margin = Padding.Empty };
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        // Two aligned rows (game) with a big Start button on the right, then the character/vitals strip.
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 6, RowCount = 3, Margin = Padding.Empty };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        grid.Controls.Add(FieldLabel("Game"), 0, 0);
        grid.Controls.Add(cbProcess, 1, 0);
        grid.Controls.Add(btnRefresh, 2, 0);
        grid.Controls.Add(btnAttach, 3, 0);
        grid.Controls.Add(btnCalibrate, 4, 0);
        grid.Controls.Add(btnToggle, 5, 0);

        var info = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Left };
        info.Controls.Add(lblCharacter);
        info.Controls.Add(lblStats);
        info.Controls.Add(lblGuild);

        var vitals = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 3, Margin = Padding.Empty };
        vitals.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        vitals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var r = 0; r < 3; r++) vitals.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        hpBar.Dock = DockStyle.Fill;
        spBar.Dock = DockStyle.Fill;
        hpBar.Margin = Padding.Empty;
        spBar.Margin = Padding.Empty;
        // HP above SP, separated by a thin divider. The character details sit in the left column.
        var divider = new Panel { Dock = DockStyle.Fill, Height = 1, BackColor = Theme.Border, Margin = new Padding(0, 10, 0, 10) };
        vitals.Controls.Add(info, 0, 0);
        vitals.SetRowSpan(info, 3);
        vitals.Controls.Add(hpBar, 1, 0);
        vitals.Controls.Add(divider, 1, 1);
        vitals.Controls.Add(spBar, 1, 2);

        // HP/SP and the character details sit together in one rounded card.
        var statusCard = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.CardBack,
            Padding = new Padding(20, 16, 20, 16),
            Margin = new Padding(0, 14, 0, 0),
        };
        statusCard.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = Theme.RoundedRect(new Rectangle(0, 0, statusCard.Width - 1, statusCard.Height - 1), 12);
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawPath(pen, path);
        };
        statusCard.Resize += (_, _) => statusCard.Invalidate();
        statusCard.Controls.Add(vitals);
        grid.Controls.Add(statusCard, 0, 2);
        grid.SetColumnSpan(statusCard, 6);
        vitalsStrip = statusCard;
        barGrid = grid;

        bar.Controls.Add(grid);
        topBar = bar;
        return bar;
    }

    Control BuildFooter()
    {
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            BackColor = Theme.CardBack,
            Padding = new Padding(20, 7, 20, 7),
            Margin = Padding.Empty,
            ColumnCount = 2,
            RowCount = 1,
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        var status = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        status.Controls.AddRange(new Control[] { lblDot, lblStatus });
        footer.Controls.Add(status, 0, 0);

#if LITE
        // Profile and state sit at the right end of the status bar.
        lblOverviewFooter = new Label { AutoSize = true, ForeColor = Theme.Muted, Margin = Padding.Empty };
        footer.Controls.Add(lblOverviewFooter, 1, 0);
#endif
        return footer;
    }

    // ---------------------------------------------------------------- pages

    Control BuildBuffPage()
    {
        var page = new FlexPage("Buffs & status", "Keep buffs up and react to bad statuses, using the client's own status data.", 620, 380);

        var btnAdd = new Button { Text = "+  Add rule" };
        var btnRemove = new Button { Text = "Remove selected" };
        Theme.Primary(btnAdd);
        Theme.Secondary(btnRemove);
        btnAdd.Click += (_, _) => { ruleList.Add(new BuffRule()); SelectLastRow(gridBuffs); };
        btnRemove.Click += (_, _) => RemoveSelected(gridBuffs, ruleList);

        Theme.StyleGrid(gridBuffs);
        gridBuffs.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "STATUS", DataPropertyName = "Preset", DataSource = StatusCatalog.Names, FlatStyle = FlatStyle.Flat, FillWeight = 30 });
        gridBuffs.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STATUS ID", DataPropertyName = "StatusId", FillWeight = 16 });
        gridBuffs.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "WHEN", DataPropertyName = "Mode", DataSource = Enum.GetValues<RuleMode>(), FlatStyle = FlatStyle.Flat, FillWeight = 30 });
        gridBuffs.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "PRESS KEY", DataPropertyName = "Key", DataSource = KeyNames.Choices, FlatStyle = FlatStyle.Flat, FillWeight = 24 });

        var options = new Card("Rules engine").Dense();
        options.AddFull(Flow(chkBuffs, Theme.InlineLabel("Retry every"), nudRetry, Theme.InlineLabel("ms")));

        var rules = new Card("Rules",
            "KeepActive presses the key when the status is missing (buffs). CureWhenPresent presses it while the status is active " +
            "(cures, standing up from Sit). Choose Custom to type any status ID.", fill: true).Dense();
        rules.AddFull(Flow(btnAdd, btnRemove));
        rules.AddFill(gridBuffs);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(options, 0, 0);
        layout.Controls.Add(rules, 0, 1);
        page.Body.Controls.Add(layout);
        return page;
    }

    Control BuildSpamPage()
    {
        var page = new FlexPage("Key spam", "Repeat a key (and optionally click) while you hold it inside the game window.", 660, 360);

        var btnAdd = new Button { Text = "+  Add key" };
        var btnRemove = new Button { Text = "Remove selected" };
        Theme.Primary(btnAdd);
        Theme.Secondary(btnRemove);
        btnAdd.Click += (_, _) => { spamList.Add(new SpamEntry()); SelectLastRow(gridSpam); };
        btnRemove.Click += (_, _) => RemoveSelected(gridSpam, spamList);

        Theme.StyleGrid(gridSpam);
        gridSpam.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "ON", DataPropertyName = "Enabled", FillWeight = 10, ToolTipText = "Untick to pause this key without deleting it" });
        gridSpam.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "KEY", DataPropertyName = "Key", DataSource = KeyNames.Choices, FlatStyle = FlatStyle.Flat, FillWeight = 24 });
        gridSpam.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "MODIFIER", DataPropertyName = "Modifier", DataSource = Enum.GetValues<ModifierKey>(), FlatStyle = FlatStyle.Flat, FillWeight = 22 });
        gridSpam.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "ALSO CLICK", DataPropertyName = "Click", FillWeight = 20 });
        gridSpam.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DELAY MS", DataPropertyName = "DelayMs", FillWeight = 20, ToolTipText = "0 uses the delay set above" });

        var options = new Card("Options").Dense();
        options.AddFull(chkSpam);
        options.AddRow("Delay between repeats", Flow(nudSpamDelay, Theme.InlineLabel("ms")));
        options.AddFull(Theme.MutedLabel("The key is repeated while you hold it inside the game window. " +
                                         "MODIFIER holds Shift, Ctrl or Alt around every repeat. DELAY MS overrides the delay for that row (0 uses the value above). " +
                                         "ON pauses a key without deleting it. Also click sends a real left click at the cursor each repeat. Only active while the game is the focused window."));

        var keys = new Card("Keys", null, fill: true).Dense();
        keys.AddFull(Flow(btnAdd, btnRemove));
        keys.AddFill(gridSpam);

        page.Body.Controls.Add(new SplitView(options, keys, 0.38f, 760, firstAutoWhenStacked: true, firstDock: DockStyle.Top));
        return page;
    }

    Control BuildAtkDefPage()
    {
        var page = new FlexPage("ATK x DEF",
            "Swap between two equipment sets with one key. Each mode presses its own list of keys, in order.", 600, 420);

        var btnAtkNow = new Button { Text = "Switch to ATK" };
        var btnDefNow = new Button { Text = "Switch to DEF" };
        Theme.Primary(btnAtkNow);
        Theme.Secondary(btnDefNow);
        btnAtkNow.Click += (_, _) => RequestMode(AtkDefMode.Atk);
        btnDefNow.Click += (_, _) => RequestMode(AtkDefMode.Def);

        var settings = new Card("Mode switch").Dense();
        settings.AddFull(chkAtkDef);
        var switches = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, RowCount = 2, Margin = Padding.Empty };
        switches.Controls.Add(FieldLabel("ATK hotkey"), 0, 0);
        switches.Controls.Add(atkHotkey, 1, 0);
        switches.Controls.Add(FieldLabel("DEF hotkey"), 2, 0);
        switches.Controls.Add(defHotkey, 3, 0);
        switches.Controls.Add(FieldLabel("Toggle hotkey"), 0, 1);
        switches.Controls.Add(toggleModeHotkey, 1, 1);
        switches.Controls.Add(FieldLabel("Delay between keys"), 2, 1);
        switches.Controls.Add(Flow(nudAtkDefDelay, Theme.InlineLabel("ms")), 3, 1);
        settings.AddFull(switches);
        var now = Flow(btnAtkNow, btnDefNow, FieldLabel("Current mode"), lblMode);
        now.Margin = new Padding(0, 8, 0, 6);
        settings.AddFull(now);
        settings.AddFull(Theme.MutedLabel(
            "Press a hotkey in game to switch. The toggle hotkey flips between ATK and DEF. Works while the game is focused and the tool is running."));

        var atk = BuildStepCard("ATK keys", "Pressed in order when you switch to ATK.", gridAtk, () => atkList);
        var def = BuildStepCard("DEF keys", "Pressed in order when you switch to DEF.", gridDef, () => defList);
        var modes = new SplitView(atk, def, 0.5f, 600, firstAutoWhenStacked: false);

        var stack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        stack.Controls.Add(settings, 0, 0);
        stack.Controls.Add(modes, 0, 1);
        page.Body.Controls.Add(stack);

        tips.SetToolTip(atkHotkey, "Pressing this in game switches to ATK and presses the ATK keys");
        tips.SetToolTip(defHotkey, "Pressing this in game switches to DEF and presses the DEF keys");
        tips.SetToolTip(toggleModeHotkey, "Optional: one key that flips between ATK and DEF");
        tips.SetToolTip(nudAtkDefDelay, "Pause between the keys of a sequence (lets the game finish each swap)");
        return page;
    }

    Card BuildStepCard(string title, string hint, DataGridView grid, Func<BindingList<ModeKey>> list)
    {
        var add = new Button { Text = "+  Add" };
        var remove = new Button { Text = "Remove" };
        var up = new Button { Text = "▲" };
        var down = new Button { Text = "▼" };
        Theme.Primary(add);
        Theme.Secondary(remove);
        Theme.Secondary(up);
        Theme.Secondary(down);
        add.Click += (_, _) => { list().Add(new ModeKey()); SelectLastRow(grid); };
        remove.Click += (_, _) => RemoveSelected(grid, list());
        up.Click += (_, _) => MoveSelected(grid, list(), -1);
        down.Click += (_, _) => MoveSelected(grid, list(), 1);

        Theme.StyleGrid(grid);
        grid.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "KEY", DataPropertyName = "Key", DataSource = KeyNames.Choices, FlatStyle = FlatStyle.Flat, Width = 130, AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Resizable = DataGridViewTriState.False });
        grid.RowHeadersVisible = true;
        grid.RowHeadersWidth = 44;
        grid.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.RowHeadersDefaultCellStyle.BackColor = Theme.Surface;
        grid.RowHeadersDefaultCellStyle.SelectionBackColor = Theme.Surface;
        grid.RowPostPaint += (sender, e) =>
        {
            if (sender is not DataGridView g || e.RowIndex < 0 || g.Rows[e.RowIndex].IsNewRow) return;
            var bounds = new Rectangle(e.RowBounds.Left, e.RowBounds.Top, g.RowHeadersWidth, e.RowBounds.Height);
            TextRenderer.DrawText(e.Graphics, (e.RowIndex + 1).ToString(), Theme.Small, bounds, Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };

        var side = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(12, 0, 0, 0) };
        foreach (var b in new[] { add, remove, up, down })
        {
            b.Margin = new Padding(0, 0, 0, 8);
            side.Controls.Add(b);
        }

        grid.Dock = DockStyle.Fill;
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        body.Controls.Add(grid, 0, 0);
        body.Controls.Add(side, 1, 0);

        var card = new Card(title, hint, fill: true).Dense();
        card.AddFill(body);
        return card;
    }

    static void MoveSelected<T>(DataGridView grid, BindingList<T> list, int delta)
    {
        if (grid.CurrentRow is not { IsNewRow: false } row) return;
        var from = row.Index;
        var to = from + delta;
        if (from < 0 || from >= list.Count || to < 0 || to >= list.Count) return;

        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        grid.CurrentCell = grid.Rows[to].Cells[0];
    }

    void RequestMode(AtkDefMode mode)
    {
        if (!engine.Enabled)
        {
            SetStatus("Press Start first: ATK x DEF runs while the tool is on.", Tone.Warn);
            return;
        }
        if (!profile.AtkDef.Enabled)
        {
            SetStatus("Tick \"Enable ATK x DEF\" first.", Tone.Warn);
            return;
        }
        engine.AtkDef.Request(mode);
    }

    void UpdateModeLabel(AtkDefMode mode)
    {
        lblMode.Text = mode switch { AtkDefMode.Atk => "ATK", AtkDefMode.Def => "DEF", _ => "not switched yet" };
        lblMode.ForeColor = mode switch { AtkDefMode.Atk => Theme.Bad, AtkDefMode.Def => Theme.Accent, _ => Theme.Muted };
    }

    Control BuildSettingsPage()
    {
        var page = new FlexPage("Settings", "Input, alerts, saved clients and the log.", 560, 300);

        cbInput.Items.Add(InputMode.PostMessage);
        cbInput.Items.Add(InputMode.SendInput);
        cbInput.SelectedItem = profile.Input;
        cbInput.Format += (_, e) =>
            e.Value = e.ListItem is InputMode.SendInput
                ? "SendInput — game must be focused"
                : "PostMessage — works in background";

        var input = new Card("Input", "If a client ignores your key presses, switch to SendInput.");
        input.AddRow("Input method", cbInput);
        input.AddRow("Toggle key", toggleKey);
        input.AddFull(chkAlt);

        var btnImport = new Button { Text = "Import 4RTools list…" };
        var btnFolder = new Button { Text = "Open data folder" };
        Theme.Secondary(btnImport);
        Theme.Secondary(btnFolder);
        btnImport.Click += (_, _) => OnImport();
        btnFolder.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(AppPaths.Root) { UseShellExecute = true }); }
            catch (Exception ex) { SetStatus("Could not open the folder: " + ex.Message, Tone.Bad); }
        };

        var clients = new Card("Game clients", "Clients you have calibrated or imported are remembered here. To calibrate, select your game above first.");
        lblClients.Margin = new Padding(0, 0, 0, 10);
        clients.AddFull(lblClients);
        clients.AddFull(Flow(btnImport, btnFolder));

        var alerts = new Card("Alerts", "A short sound and a status line, so you notice without watching the bars.");
        alerts.AddFull(Flow(chkLowHp, nudLowHp, Theme.InlineLabel("% HP")));
        alerts.AddFull(chkDeath);
        var btnTest = new Button { Text = "Test alert" };
        Theme.Secondary(btnTest);
        btnTest.Click += (_, _) =>
        {
            PlayAlertSound();
            SetStatus("Alert test: if you heard a sound, alerts are working.", Tone.Info);
        };
        alerts.AddFull(btnTest);

        var cards = new ReflowGrid(460) { Dock = DockStyle.Top };
        cards.Add(input);
        cards.Add(BuildProfilesCard());
        cards.Add(alerts);
        cards.Add(clients);
#if LITE
        cards.Add(BuildLaunchCard());
#endif
        cards.Add(BuildLogCard());
        // Scroll rather than clip: the page is taller than most windows.
        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
        scroller.Controls.Add(cards);
        page.Body.Controls.Add(scroller);
        return page;
    }

    Card BuildProfilesCard()
    {
        var card = new Card("Profiles", "Each profile keeps its own features and key settings.");
        card.AddRow("Profile", cbProfile);
        card.AddFull(Flow(btnNewProfile, btnSaveProfile, btnDeleteProfile));
        return card;
    }

#if LITE
    /// <summary>Asks once at startup whether to install a newer release. Nothing changes unless the user agrees.</summary>
    async void CheckForUpdate()
    {
        var release = await AppUpdate.CheckAsync();
        if (release == null) return;

        var whatsNew = release.Notes.Length == 0 ? "" : "\n\nWhat's new:\n" + release.Notes;
        var answer = MessageBox.Show(
            this,
            $"Need Utils Lite {release.Version} is available (you have {AppInfo.Version}).{whatsNew}\n\nUpdate now? The app will restart.",
            "Update available",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information);
        if (answer != DialogResult.Yes) return;

        SetStatus("Downloading the update...", Tone.Info);
        var error = await AppUpdate.DownloadAsync(release);
        if (error != null)
        {
            SetStatus(error, Tone.Bad);
            return;
        }

        AppUpdate.InstallAndRestart();
        Close();
    }

    Card BuildLaunchCard()
    {
#if LITE
        var card = new Card("Game folder", "Set your NEEDRO folder once. Launch the game from Overview.");
#else
        var card = new Card("Game folder", "Set your NEEDRO folder once. Launch the game from the Startup page.");
#endif

        var txtDir = new TextBox { Width = 300, Text = GameLaunch.GameDir };
        var btnBrowse = new Button { Text = "Browse..." };
        Theme.Secondary(btnBrowse);
        btnBrowse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Pick the NEEDRO folder (the one with NEED_EN.exe)",
                UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(txtDir.Text) ? txtDir.Text : "",
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                txtDir.Text = dialog.SelectedPath;
                GameLaunch.GameDir = dialog.SelectedPath;
            }
        };

        txtDir.Leave += (_, _) => GameLaunch.GameDir = txtDir.Text.Trim();

        card.AddRow("NEEDRO folder", Flow(txtDir, btnBrowse));
        return card;
    }

    /// <summary>The launch buttons shown on the landing page.</summary>
    Control BuildLaunchButtons()
    {
        var btnModded = new Button { Text = "Launch with modded data", AutoSize = true };
        var btnNormal = new Button { Text = "Launch normal", AutoSize = true };
        Theme.Primary(btnModded);
        Theme.Secondary(btnNormal);
        btnModded.Click += (_, _) => LaunchNeed(GameLaunch.GameDir, true);
        btnNormal.Click += (_, _) => LaunchNeed(GameLaunch.GameDir, false);

        var row = Flow(btnModded, btnNormal);
        row.Margin = new Padding(0, 12, 0, 0);
        return row;
    }

    void LaunchNeed(string gameDir, bool modded)
    {
        GameLaunch.GameDir = gameDir;
        var error = GameLaunch.Launch(gameDir, modded);
        if (error != null) SetStatus(error, Tone.Bad);
        else SetStatus(modded ? "Started NEED with astegrfmodified.grf on." : "Started NEED with the normal data.", Tone.Good);
    }
#endif

    Card BuildLogCard()
    {
        var btnClear = new Button { Text = "Clear" };
        var btnOpen = new Button { Text = "Open log file" };
        Theme.Secondary(btnClear);
        Theme.Secondary(btnOpen);
        btnClear.Click += (_, _) => txtLog.Clear();
        btnOpen.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(AppPaths.LogFile) { UseShellExecute = true }); }
            catch (Exception ex) { SetStatus("Could not open the log: " + ex.Message, Tone.Bad); }
        };

        var holder = new Panel { Height = 160, BackColor = Theme.CardBack, Padding = new Padding(8), Margin = Padding.Empty };
        txtLog.Dock = DockStyle.Fill;
        holder.Controls.Add(txtLog);

        var card = new Card("Log", "What Need Utils has been doing.");
        card.AddFull(Flow(btnClear, btnOpen));
        card.AddFull(holder);
        return card;
    }

    Font? startupFont;   // created on first use, disposed with the form

    Font StartupFont() => startupFont ??= new Font("Segoe UI", 10f);

    Control BuildStartupPage()
    {
        var page = new FlexPage("Startup", "How to use the app:", 600, 400);

        var instructions = new TextBox
        {
            Multiline = true, ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            ReadOnly = true,
            Font = StartupFont(),
            BackColor = Theme.CardBack,
            ForeColor = Theme.Text,
#if LITE
            Text = "\nWelcome to Need Utils Lite!\n\n" +
               "Quick start\n\n" +
               "1. Log in to NEED RO with your character.\n" +
               "2. Pick your game in the Game list and press Attach.\n" +
               "3. If it says the client isn't recognised, open Settings and press Calibrate (about 30 seconds).\n" +
               "4. Turn on the features you want in the sidebar:\n" +
               "     - Key spam: repeat a key while you hold it.\n" +
               "     - ATK x DEF: swap equipment sets with a hotkey.\n" +
               "     - Items & drops: look up items and monster drops.\n" +
               "     - Client mods: launch NEEDRO with qol mods.\n" +
               "5. Press Start, or your toggle key (set in Settings), to run what you've turned on.\n" +
               "6. Changes save automatically.\n" +
               "\n" +
               "Launch NEED with the buttons below. Set your NEEDRO folder in Settings first.\n",
#else
            Text = "\nWelcome to Need Utils!\n\n" +
               "Quick start\n\n" +
               "1. Log in to NEED RO with your character.\n" +
               "2. In Need Utils, pick your game in the Game list and press Attach.\n" +
               "3. If it says the client isn't recognised, go to Settings and press Calibrate (takes about 30 seconds).\n" +
               "4. Turn on the features you want from the sidebar:\n" +
#if !LITE
               "     - Buffs & status: keep buffs up and cure bad statuses.\n" +
#endif
               "     - Key spam: repeat a key while you hold it.\n" +
               "     - ATK x DEF: swap equipment sets with a hotkey.\n" +
#if !LITE
               "     - Damage meter: your damage, DPS and damage taken.\n" +
#endif
               "     - Items & drops: look up items and monster drops.\n" +
               "5. Press Start (or your toggle key, End by default) to run everything you've turned on.\n" +
               "6. Changes save automatically.\n",
#endif
        };
        // A plain TextBox needs Windows line endings to show line breaks.
        instructions.Text = instructions.Text.Replace("\n", Environment.NewLine);
#if LITE
        var startup = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        startup.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        startup.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        startup.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        startup.Controls.Add(instructions, 0, 0);
        startup.Controls.Add(BuildLaunchButtons(), 0, 1);
        page.Body.Controls.Add(startup);
#else
        page.Body.Controls.Add(instructions);
#endif
        return page;
    }

#if LITE
    Control BuildOverviewPage()
    {
        var page = new FlexPage("Overview", "Your NEEDRO setup at a glance.", 600, 400, cbOverviewProfile);

        var clientValue = new Label { AutoSize = true, Font = Theme.Bold, ForeColor = Theme.Text, Margin = new Padding(0, 2, 0, 0) };
        var clientDetail = new Label { AutoSize = true, ForeColor = Theme.Muted, Margin = Padding.Empty };
        var toggleValue = new Label { AutoSize = true, Font = Theme.Bold, ForeColor = Theme.Text, Margin = new Padding(0, 2, 0, 0) };
        var toggleDetail = new Label { AutoSize = true, ForeColor = Theme.Muted, Margin = Padding.Empty };
        lblOverviewConnection = clientValue;
        lblOverviewCharacter = clientDetail;
        lblOverviewToggle = toggleValue;
        lblOverviewRunState = toggleDetail;


        var stateTiles = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        stateTiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        stateTiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var clientTile = OverviewStateTile("CLIENT", clientValue, clientDetail);
        var toggleTile = OverviewStateTile("TOGGLE HOTKEY", toggleValue, toggleDetail);
        clientTile.Dock = DockStyle.Fill;
        clientTile.Margin = new Padding(0, 0, 8, 0);
        toggleTile.Dock = DockStyle.Fill;
        toggleTile.Margin = new Padding(8, 0, 0, 0);
        stateTiles.Controls.Add(clientTile, 0, 0);
        stateTiles.Controls.Add(toggleTile, 1, 0);

        var quickStart = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty, Padding = new Padding(0, 16, 0, 20) };
        var quickCopy = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 2, 18, 0) };
        quickCopy.Controls.Add(new Label { Text = "QUICK START", AutoSize = true, Font = Theme.Bold, ForeColor = Theme.Text, Margin = Padding.Empty });
        quickCopy.Controls.Add(Theme.MutedLabel("Attach to NEED RO, configure a tool, then press Start.", 420));
        quickStart.Controls.Add(quickCopy);
        quickStart.Controls.Add(BuildLaunchButtons());

        // Tiles stay at the top and Quick Start is docked to the bottom, so it is never pushed out of view.
        page.Body.Controls.Add(quickStart);
        page.Body.Controls.Add(stateTiles);

        UpdateOverviewSummary();
        return page;
    }

    Panel OverviewStateTile(string heading, Label value, Label detail)
    {
        var tile = new Panel { BackColor = Theme.CardBack, Padding = new Padding(16, 12, 16, 12), MinimumSize = new Size(0, 0) };
        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(new Label { Text = heading, AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted, Margin = Padding.Empty }, 0, 0);
        content.Controls.Add(value, 0, 1);
        content.Controls.Add(detail, 0, 2);
        tile.Controls.Add(content);
        tile.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, tile.Width - 1, tile.Height - 1);
        };
        return tile;
    }

    void UpdateOverviewSummary()
    {
        if (lblOverviewConnection == null) return;
        var recognized = game != null && lblCharacter.Text != "Not attached";
        lblOverviewConnection.Text = game == null ? "Not attached" : recognized ? "Recognized" : "Needs calibration";
        lblOverviewConnection.ForeColor = game == null ? Theme.Muted : recognized ? Theme.Good : Theme.Warn;
        if (lblOverviewCharacter != null)
            lblOverviewCharacter.Text = recognized ? lblCharacter.Text : game == null ? "Attach to NEED RO to check the client." : "Calibrate this client before using the tools.";
        if (lblOverviewToggle != null)
            lblOverviewToggle.Text = KeyNames.Display(profile.ToggleKey);
        if (lblOverviewRunState != null)
        {
            lblOverviewRunState.Text = engine.Enabled ? "Features enabled" : "Features stopped";
            lblOverviewRunState.ForeColor = engine.Enabled ? Theme.Good : Theme.Muted;
        }
        if (lblSidebarProfile != null) lblSidebarProfile.Text = profile.Name;
        if (lblOverviewFooter != null)
            lblOverviewFooter.Text = game == null ? $"Not attached  ·  {profile.Name}" : recognized ? $"Ready  ·  {profile.Name}" : $"Calibration needed  ·  {profile.Name}";
    }

#endif

    Control BuildDropsPage()
    {
        var page = new FlexPage("Drops", "Search a monster to see its drops, or search an item to see which monsters drop it.", 600, 380);

        Theme.StyleGrid(gridMonsters);
        gridMonsters.ReadOnly = true;
        gridMonsters.AllowUserToAddRows = false;
        gridMonsters.AllowUserToDeleteRows = false;
        gridMonsters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "MONSTER", FillWeight = 62 });
        gridMonsters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 16 });
        gridMonsters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DROPS", FillWeight = 22 });

        Theme.StyleGrid(gridDrops);
        gridDrops.ReadOnly = true;
        gridDrops.AllowUserToAddRows = false;
        gridDrops.AllowUserToDeleteRows = false;
        SetDropColumns(false);
        EnableCopy(gridDrops);

        var monsters = new Card("Monsters", null, fill: true).Dense();
        monsters.AddFull(txtDropFilter);
        monstersHost.Controls.Add(gridMonsters);
        monstersHost.Controls.Add(lblMonstersHint);
        gridMonsters.Dock = DockStyle.Fill;
        gridMonsters.Visible = false;
        monsters.AddFill(monstersHost);

        dropsCard.AddFull(txtItemFilter);
        dropsCard.AddFill(gridDrops);

        var tables = new SplitView(monsters, dropsCard, 0.42f, 600, firstAutoWhenStacked: false);
        page.Body.Controls.Add(tables);
        RefreshMonsterGrid();
        return page;
    }

    /// <summary>Adds a page slot that is built the first time it is shown.</summary>
    void AddPage(Panel content, Func<Control> build)
    {
        var host = new Panel { Dock = DockStyle.Fill, Visible = false, Margin = Padding.Empty };
        content.Controls.Add(host);
        pages.Add(host);
        pageBuilders.Add(build);
    }

    /// <summary>Adds a page that already exists and must be ready before the user opens it.</summary>
    void AddEagerPage(Panel content, Control page)
    {
        Theme.StyleInputs(page);
        page.Dock = DockStyle.Fill;
        page.Visible = false;
        content.Controls.Add(page);
        pages.Add(page);
        pageBuilders.Add(null);
        Theme.Themed(page);
    }

    void ShowPage(int index)
    {
        // Vitals are always visible.
        if (vitalsStrip != null) vitalsStrip.Visible = true;

        // The game/attach bar belongs to the landing page only (Overview in Lite, Startup in Main).
        if (topBar != null) topBar.Visible = index == 0;

        // Build the page on first view.
        if (pageBuilders[index] is { } build && pages[index].Controls.Count == 0)
        {
            var page = build();
#if LITE
            Theme.StyleInputs(page);
#endif
            page.Dock = DockStyle.Fill;
            pages[index].Controls.Add(page);
            Theme.Themed(page);
        }

        for (var i = 0; i < pages.Count; i++)
        {
            pages[i].Visible = i == index;
            navButtons[i].Selected = i == index;
        }
    }

    static void SelectLastRow(DataGridView grid)
    {
        if (grid.Rows.Count < 2) return;
        grid.CurrentCell = grid.Rows[grid.Rows.Count - 2].Cells[0];
    }

    static void RemoveSelected<T>(DataGridView grid, BindingList<T> list)
    {
        if (grid.CurrentRow is { IsNewRow: false } row && row.Index >= 0 && row.Index < list.Count)
            list.RemoveAt(row.Index);
    }

    // ---------------------------------------------------------------- events

    void WireEvents()
    {
        btnRefresh.Click += (_, _) => RefreshProcesses();
        btnAttach.Click += (_, _) => AttachSelected(promptCalibrate: true);
        btnCalibrate.Click += (_, _) => OnCalibrate();
        btnToggle.Click += (_, _) => engine.SetEnabled(!engine.Enabled);

        cbProfile.SelectedIndexChanged += (_, _) => OnProfileSelected();
#if LITE
        cbOverviewProfile.SelectedIndexChanged += (_, _) =>
        {
            if (!loading && cbOverviewProfile.SelectedItem is string name && name != profile.Name)
                cbProfile.SelectedItem = name;
        };
#endif
        btnNewProfile.Click += (_, _) => OnNewProfile();
        btnSaveProfile.Click += (_, _) => SaveProfile();
        btnDeleteProfile.Click += (_, _) => OnDeleteProfile();

        chkBuffs.CheckedChanged += (_, _) => { if (!loading) profile.Buffs.Enabled = chkBuffs.Checked; };
        nudRetry.ValueChanged += (_, _) => { if (!loading) profile.Buffs.RetryMs = (int)nudRetry.Value; };

        chkSpam.CheckedChanged += (_, _) => { if (!loading) profile.Spam.Enabled = chkSpam.Checked; };
        nudSpamDelay.ValueChanged += (_, _) => { if (!loading) profile.Spam.DelayMs = (int)nudSpamDelay.Value; };

        chkAtkDef.CheckedChanged += (_, _) => { if (!loading) profile.AtkDef.Enabled = chkAtkDef.Checked; };
        atkHotkey.KeyChanged += (_, _) => { if (!loading) profile.AtkDef.AtkHotkey = atkHotkey.Key; };
        defHotkey.KeyChanged += (_, _) => { if (!loading) profile.AtkDef.DefHotkey = defHotkey.Key; };
        toggleModeHotkey.KeyChanged += (_, _) => { if (!loading) profile.AtkDef.ToggleHotkey = toggleModeHotkey.Key; };
        nudAtkDefDelay.ValueChanged += (_, _) => { if (!loading) profile.AtkDef.DelayMs = (int)nudAtkDefDelay.Value; };

        cbInput.SelectedIndexChanged += (_, _) => { if (!loading && cbInput.SelectedItem is InputMode m) profile.Input = m; };
        toggleKey.KeyChanged += (_, _) =>
        {
            if (loading) return;
            profile.ToggleKey = toggleKey.Key;
            UpdateToggleTip();
#if LITE
            UpdateOverviewSummary();
#endif
        };
        chkAlt.CheckedChanged += (_, _) => { if (!loading) profile.PauseWhileAlt = chkAlt.Checked; };

        chkLowHp.CheckedChanged += (_, _) => { if (!loading) profile.LowHpAlert = chkLowHp.Checked; };
        nudLowHp.ValueChanged += (_, _) => { if (!loading) profile.LowHpPercent = (int)nudLowHp.Value; };
        chkDeath.CheckedChanged += (_, _) => { if (!loading) profile.DeathAlert = chkDeath.Checked; };

        txtDropFilter.TextChanged += (_, _) => RefreshMonsterGrid();
        txtItemFilter.TextChanged += (_, _) => RefreshDropGrid();
        gridDrops.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || !dropsShowItems) return;
            if (gridDrops.Rows[e.RowIndex].Tag is not string monster) return;
            txtItemFilter.Clear();
            SelectMonster(monster);
            HighlightMonster(monster);
        };
        gridDrops.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            // Item ID column: 1 when the table lists a monster's drops, 3 when it lists the monsters for an item.
            var idCell = gridDrops.Rows[e.RowIndex].Cells[dropsShowItems ? 3 : 1];
            if (int.TryParse(Convert.ToString(idCell.Value), out var itemId)) ShowItem(itemId);
        };
        gridMonsters.SelectionChanged += (_, _) =>
        {
            if (gridMonsters.CurrentRow?.Tag is string monster) SelectMonster(monster);
        };

        foreach (var grid in new[] { gridBuffs, gridSpam, gridAtk, gridDef })
        {
            var g = grid;
            g.DataError += (_, e) => e.ThrowException = false;
            g.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (g.IsCurrentCellDirty) g.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            g.CellValueChanged += (_, e) =>
            {
                if (e.RowIndex >= 0) g.InvalidateRow(e.RowIndex);
            };
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(this);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S)) { SaveProfile(); return true; }
        if (keyData == Keys.F5) { RefreshProcesses(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ---------------------------------------------------------------- profile <-> UI

    void SaveProfile()
    {
        profiles.Save(profile);
        SetStatus($"Saved profile '{profile.Name}'.", Tone.Good);
    }

    void ProfileToUi()
    {
        loading = true;
        try
        {
            chkBuffs.Checked = profile.Buffs.Enabled;
            nudRetry.Value = Math.Clamp(profile.Buffs.RetryMs, 100, 10000);
            ruleList = new BindingList<BuffRule>(profile.Buffs.Rules);
            gridBuffs.DataSource = ruleList;

            chkSpam.Checked = profile.Spam.Enabled;
            nudSpamDelay.Value = Math.Clamp(profile.Spam.DelayMs, 10, 1000);
            spamList = new BindingList<SpamEntry>(profile.Spam.Entries);
            gridSpam.DataSource = spamList;

            chkAtkDef.Checked = profile.AtkDef.Enabled;
            atkHotkey.Key = profile.AtkDef.AtkHotkey;
            defHotkey.Key = profile.AtkDef.DefHotkey;
            toggleModeHotkey.Key = profile.AtkDef.ToggleHotkey;
            nudAtkDefDelay.Value = Math.Clamp(profile.AtkDef.DelayMs, 10, 2000);
            atkList = new BindingList<ModeKey>(profile.AtkDef.AtkKeys);
            gridAtk.DataSource = atkList;
            defList = new BindingList<ModeKey>(profile.AtkDef.DefKeys);
            gridDef.DataSource = defList;

            cbInput.SelectedItem = profile.Input;
            toggleKey.Key = profile.ToggleKey;
            chkAlt.Checked = profile.PauseWhileAlt;

            chkLowHp.Checked = profile.LowHpAlert;
            nudLowHp.Value = Math.Clamp(profile.LowHpPercent, 5, 90);
            chkDeath.Checked = profile.DeathAlert;

            lastHp = -1;
            lowHpWarned = false;

            engine.Profile = profile;
            UpdateToggleTip();
        }
        finally
        {
            loading = false;
        }
    }

    void RefreshProfileList()
    {
        loading = true;
        try
        {
            cbProfile.Items.Clear();
            foreach (var name in profiles.List()) cbProfile.Items.Add(name);
            if (!cbProfile.Items.Contains(profile.Name)) cbProfile.Items.Add(profile.Name);
            cbProfile.SelectedItem = profile.Name;
#if LITE
            cbOverviewProfile.Items.Clear();
            foreach (var name in cbProfile.Items.Cast<string>()) cbOverviewProfile.Items.Add(name);
            cbOverviewProfile.SelectedItem = profile.Name;
#endif
        }
        finally
        {
            loading = false;
        }
    }

    void OnProfileSelected()
    {
        if (loading || cbProfile.SelectedItem is not string name || name == profile.Name) return;
        profiles.Save(profile);
        profile = profiles.Load(name);
        ProfileToUi();
#if LITE
        loading = true;
        try { cbOverviewProfile.SelectedItem = name; }
        finally { loading = false; }
#endif
        SetStatus($"Loaded profile '{name}'.");
    }

    void OnNewProfile()
    {
        var name = Dialogs.Prompt(this, "New profile", "Profile name:");
        if (string.IsNullOrWhiteSpace(name)) return;
        profiles.Save(profile);
        profile = new Profile { Name = ProfileStore.Sanitize(name) };
        profiles.Save(profile);
        RefreshProfileList();
        ProfileToUi();
        SetStatus($"Created profile '{profile.Name}'.", Tone.Good);
    }

    void OnDeleteProfile()
    {
        if (cbProfile.Items.Count <= 1)
        {
            SetStatus("You need at least one profile.", Tone.Warn);
            return;
        }
        if (MessageBox.Show(this, $"Delete profile '{profile.Name}'?", AppInfo.Name,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        profiles.Delete(profile.Name);
        var next = profiles.List().FirstOrDefault() ?? "Default";
        profile = profiles.Load(next);
        RefreshProfileList();
        ProfileToUi();
        SetStatus($"Loaded profile '{profile.Name}'.");
    }

    void UpdateToggleTip() =>
        tips.SetToolTip(btnToggle, profile.ToggleKey == Keys.None
            ? "Start or stop all features"
            : $"Start or stop all features. Press {KeyNames.Display(profile.ToggleKey)} while the game is focused.");

    void UpdateClientCount() =>
        lblClients.Text = $"{store.Items.Count} saved client definition(s).";

    // ---------------------------------------------------------------- game attach

    void RefreshProcesses()
    {
        var items = new List<ProcItem>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle == IntPtr.Zero || p.Id == Environment.ProcessId ||
                    !p.ProcessName.Contains("NEED", StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(new ProcItem(p.Id, p.ProcessName, p.MainWindowTitle));
            }
            catch { /* process exited or access denied */ }
            finally { p.Dispose(); }
        }

        var previous = (cbProcess.SelectedItem as ProcItem)?.Pid;
        cbProcess.Items.Clear();
        foreach (var item in items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)) cbProcess.Items.Add(item);

        var all = cbProcess.Items.Cast<ProcItem>().ToList();
        var pick = all.FirstOrDefault(i => i.Pid == previous);
        if (pick != null) cbProcess.SelectedItem = pick;
        else if (cbProcess.Items.Count > 0) cbProcess.SelectedIndex = 0;
    }

    void DetachCurrent()
    {
#if !LITE
        meter.Detach();
#endif
        engine.SetSession(null);
        attachedSession = null;
        lblStats.Text = "";
        lblGuild.Text = "";
        game?.Dispose();
        game = null;
        btnToggle.Enabled = false;
        lblCharacter.Text = "Not attached";
        hpBar.Clear();
        spBar.Clear();
        lastHp = -1;
        lowHpWarned = false;
        StyleToggle();
    }

    bool OpenGame()
    {
        if (cbProcess.SelectedItem is not ProcItem item)
        {
            SetStatus("Pick a game process first (start the game, then press Refresh).", Tone.Warn);
            return false;
        }

        DetachCurrent();
        Process process;
        try { process = Process.GetProcessById(item.Pid); }
        catch
        {
            SetStatus("That process is no longer running. Press Refresh.", Tone.Warn);
            return false;
        }

        game = GameProcess.Open(process, out var error);
        if (game == null)
        {
            SetStatus(error, Tone.Bad);
            return false;
        }
        return true;
    }

    bool AttachSelected(bool promptCalibrate)
    {
        if (!OpenGame()) return false;

        var session = ClientResolver.Resolve(game!, store, out var how);
        if (session == null)
        {
            SetStatus($"{game!.Name}: client not recognised yet. Run Calibrate (about 30 seconds).", Tone.Warn);
            if (promptCalibrate &&
                MessageBox.Show(this, "This client isn't recognised yet. Calibrate it now?\n\nYou'll need to be logged in with a character.",
                    AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                OnCalibrate();
            }
            ReleaseGameIfDetached();
            return false;
        }

        engine.SetSession(session);
        attachedSession = session;
#if !LITE
        meter.Attach(session);
#endif
        btnToggle.Enabled = true;
        StyleToggle();
        UpdateClientCount();
        session.Validate(out var detail);
        lblCharacter.Text = $"{session.ReadName() ?? "Character"}  ·  {game!.Name}";
        RefreshStats();
        SetStatus($"Attached ({how}): {detail}", Tone.Good);
        AppLog.Info($"Attached to {game!.Name} pid {game!.Id} via {how}");
        AppLog.Info($"Memory after attach: managed heap {GC.GetTotalMemory(false) / 1048576.0:0.0} MB, working set {Environment.WorkingSet / 1048576.0:0.0} MB");
        return true;
    }

    void OnCalibrate()
    {
        if (game == null && !OpenGame()) return;

        using var dialog = new CalibrationForm(game!, store);
        if (dialog.ShowDialog(this) == DialogResult.OK) AttachSelected(promptCalibrate: false);
        ReleaseGameIfDetached();
    }

    /// <summary>Closes the game handle when nothing is attached to it, so a process is not held open while unused.</summary>
    void ReleaseGameIfDetached()
    {
        if (attachedSession != null) return;
        game?.Dispose();
        game = null;
    }

    void OnImport()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Pick a 4RTools supported_servers.json",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var added = store.ImportLegacy(dialog.FileName);
            UpdateClientCount();
            SetStatus($"Imported {added} client definition(s). Press Attach to try again.", added > 0 ? Tone.Good : Tone.Info);
        }
        catch (Exception ex)
        {
            AppLog.Error("Import failed", ex);
            SetStatus("Could not read that file: " + ex.Message, Tone.Bad);
        }
    }

    // ---------------------------------------------------------------- engine callbacks (background thread)

    /// <summary>Shows the calibrated character details under the name. Blank when nothing is calibrated.</summary>
    void RefreshStats()
    {
        var s = attachedSession;
        if (s == null) { lblStats.Text = ""; lblGuild.Text = ""; return; }

        var info = s.ReadInfo();
        lblStats.Text = info.Job is { } job ? JobNames.Get(job) : "";
        lblGuild.Text = string.IsNullOrWhiteSpace(info.Guild) ? "No guild" : $"Guild {info.Guild}";
    }

    void OnUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); } catch (InvalidOperationException) { /* closing */ }
    }

    // ---------------------------------------------------------------- health checks

    long lastUiBeat = Environment.TickCount64;
    bool freezeReported;
    System.Threading.Timer? watchdog;

    /// <summary>
    /// Logs one line if the window stops responding for more than 10 seconds, and logs any error that escapes
    /// a background thread. A freeze then leaves a trace in app.log instead of disappearing without a clue.
    /// </summary>
    void StartWatchdog()
    {
        // Unhandled exceptions on the UI and other threads are logged once, by Program.Main.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLog.Error("Background task error", e.Exception);
            e.SetObserved();
        };

        watchdog = new System.Threading.Timer(_ =>
        {
            if (IsDisposed) return;

            var silent = Environment.TickCount64 - Interlocked.Read(ref lastUiBeat);
            if (silent > 10_000 && !freezeReported)
            {
                freezeReported = true;
                AppLog.Error($"The window did not respond for {silent / 1000} s.");
            }

            try
            {
                BeginInvoke(new Action(() =>
                {
                    Interlocked.Exchange(ref lastUiBeat, Environment.TickCount64);
                    freezeReported = false;
                }));
            }
            catch (InvalidOperationException)
            {
                // The window is closing.
            }
        }, null, 2000, 2000);
    }

    void OnLog(string line) => OnUi(() =>
    {
        if (txtLog.TextLength > 200_000) txtLog.Clear();
        txtLog.AppendText(line + Environment.NewLine);
    });

    void OnVitals(Vitals v) => OnUi(() =>
    {
        hpBar.Set(v.Hp, v.MaxHp);
        spBar.Set(v.Sp, v.MaxSp);
        CheckAlerts(v);
    });

    /// <summary>Low-HP and death notices. Each fires only when the value crosses the threshold, never repeatedly.</summary>
    void CheckAlerts(Vitals v)
    {
        var previous = lastHp;
        lastHp = (int)Math.Min(v.Hp, int.MaxValue);

        if (!v.IsSane || v.MaxHp == 0) return;

        if (previous == 0 && v.Hp > 0) ClearAlert();   // back from death

        if (profile.DeathAlert && v.Hp == 0 && previous > 0)
        {
            lowHpWarned = false;
            RaiseAlert("You died. Features are still running. Press Running to pause them.");
            return;
        }

        if (!profile.LowHpAlert)
        {
            lowHpWarned = false;
            return;
        }

        var threshold = Math.Clamp(profile.LowHpPercent, 5, 90);
        var percent = v.HpPercent;

        if (percent <= threshold && !lowHpWarned)
        {
            lowHpWarned = true;
            RaiseAlert($"LOW HP: {percent}% ({v.Hp:N0}/{v.MaxHp:N0}).");
        }
        else if (percent > threshold + 5)
        {
            if (lowHpWarned) ClearAlert();
            lowHpWarned = false;
        }
    }

    /// <summary>Makes an alert hard to miss: a sound, a bold red status line, and a warning in the window title.</summary>
    void RaiseAlert(string message)
    {
        PlayAlertSound();
        SetStatus(message, Tone.Bad);
        lblStatus.Font = Theme.Bold;
        Text = $"⚠ {message}  ·  {AppInfo.Name}";
    }

    void ClearAlert()
    {
        lblStatus.Font = Theme.Base;
        Text = AppInfo.Name;
    }

    static void PlayAlertSound()
    {
        SystemSounds.Exclamation.Play();
        // Beep through the console API as well: SystemSounds is silent when Windows' sound scheme is off.
        Task.Run(() => { try { Console.Beep(880, 300); } catch { /* no sound device */ } });
    }

    void OnEnabledChanged(bool on) => OnUi(() =>
    {
        StyleToggle();
        SetStatus(on ? "Running." : "Stopped.", on ? Tone.Good : Tone.Info);
    });

    void OnAtkDefMode(AtkDefMode mode) => OnUi(() => UpdateModeLabel(mode));

    void OnSessionEnded(string reason) => OnUi(() =>
    {
        DetachCurrent();
        SetStatus(reason + " Start the game again and press Attach.", Tone.Warn);
    });

    void StyleToggle()
    {
        var on = engine.Enabled;
        btnToggle.Text = on ? "■  Running" : "▶  Start";
        btnToggle.BackColor = !btnToggle.Enabled ? Color.FromArgb(206, 211, 223) : on ? Theme.Good : Theme.Accent;
#if LITE
        btnToggle.ForeColor = Color.FromArgb(24, 33, 17);
        btnToggle.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
#else
        btnToggle.ForeColor = Color.White;
        btnToggle.FlatAppearance.MouseOverBackColor = on ? Color.FromArgb(32, 140, 82) : Theme.AccentHover;
#endif
    }

    void SetStatus(string text, Tone tone = Tone.Info)
    {
        lblStatus.Text = text;
        lblDot.ForeColor = Theme.ToneColor(tone);
#if LITE
        UpdateOverviewSummary();
#endif
    }

    // ---------------------------------------------------------------- drops

    void RefreshMonsterGrid()
    {
        var query = txtDropFilter.Text.Trim();
        var keep = selectedMonster;
        gridMonsters.Rows.Clear();

        if (query.Length == 0)
        {
            gridMonsters.Visible = false;
            lblMonstersHint.Visible = true;
            lblMonstersHint.Text = $"Type a monster name to search {DropCatalog.MonsterCount:N0} monsters.";
            return;
        }

        foreach (var monster in DropCatalog.Search(query))
        {
            var info = DropCatalog.Find(monster);
            var index = gridMonsters.Rows.Add(monster, info?.Id ?? 0, info?.Drops.Count ?? 0);
            gridMonsters.Rows[index].Tag = monster;
        }

        gridMonsters.Visible = gridMonsters.Rows.Count > 0;
        lblMonstersHint.Visible = gridMonsters.Rows.Count == 0;
        lblMonstersHint.Text = $"No monsters match “{query}”.";
        HighlightMonster(keep);
    }

    void HighlightMonster(string monster)
    {
        if (monster.Length == 0) return;

        foreach (DataGridViewRow row in gridMonsters.Rows)
        {
            if (row.Tag is not string name || !name.Equals(monster, StringComparison.OrdinalIgnoreCase)) continue;
            gridMonsters.CurrentCell = row.Cells[0];
            return;
        }
    }

    void SelectMonster(string monster)
    {
        selectedMonster = monster;

        // An item search is showing: clearing it drops back to this monster's own drops.
        if (txtItemFilter.TextLength > 0)
        {
            txtItemFilter.Clear();
            return;
        }

        RefreshDropGrid();
    }

    bool dropsShowItems;

    void SetDropColumns(bool byItem)
    {
        if (dropsShowItems == byItem && gridDrops.Columns.Count > 0) return;
        dropsShowItems = byItem;
        gridDrops.Rows.Clear();
        gridDrops.Columns.Clear();

        if (byItem)
        {
            gridDrops.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "MONSTER", FillWeight = 34 });
            gridDrops.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "MOB ID", FillWeight = 13 });
            gridDrops.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ITEM", FillWeight = 25 });
            gridDrops.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ITEM ID", FillWeight = 13 });
            gridDrops.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "BASE %", FillWeight = 26 });
        }
        else
        {
            gridDrops.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ITEM", FillWeight = 46 });
            gridDrops.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ITEM ID", FillWeight = 16 });
            gridDrops.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "BASE %", FillWeight = 38 });
        }
    }

    Control BuildItemsAndDropsPage()
    {
        var items = BuildItemsPage();
        items.Dock = DockStyle.Fill;
        var drops = BuildDropsPage();
        drops.Dock = DockStyle.Fill;

        var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
        body.Controls.Add(items);
        body.Controls.Add(drops);

        // A simple segmented strip in the app's colours (the stock tab control draws a white bar).
        var itemsButton = new Button { Text = "Search items" };
        var dropsButton = new Button { Text = "Monster drops" };
        void Show(Control page, Button active)
        {
            items.Visible = page == items;
            drops.Visible = page == drops;
            StyleSegment(itemsButton, itemsButton == active);
            StyleSegment(dropsButton, dropsButton == active);
        }
        itemsButton.Click += (_, _) => Show(items, itemsButton);
        dropsButton.Click += (_, _) => Show(drops, dropsButton);
        showDropsTab = () => Show(drops, dropsButton);
        Show(items, itemsButton);

        var strip = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        strip.Controls.Add(itemsButton);
        strip.Controls.Add(dropsButton);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(strip, 0, 0);
        layout.Controls.Add(body, 0, 1);

        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 14), BackColor = Theme.Surface };
        host.Controls.Add(layout);
        return host;
    }

    static void StyleSegment(Button b, bool active)
    {
        if (active) Theme.Primary(b); else Theme.Secondary(b);
        b.Padding = new Padding(16, 4, 16, 4);
        b.Margin = new Padding(0, 0, 6, 12);
    }

    Control BuildItemsPage()
    {
        var page = new FlexPage("Items", "Search NEEDRO's item info by name or ID, then click a result to read its description.", 600, 380);

        Theme.StyleGrid(gridItems);
        gridItems.ReadOnly = true;
        gridItems.AllowUserToAddRows = false;
        gridItems.AllowUserToDeleteRows = false;
        EnableCopy(gridItems);
        gridItems.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", Width = 90, AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Resizable = DataGridViewTriState.False });
        gridItems.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "NAME" });
        gridItems.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && gridItems.Rows[e.RowIndex].Tag is int id) ShowItemDetail(id);
        };

        txtItemSearch.TextChanged += (_, _) => RefreshItemResults();

        itemsResultsCard.AddFull(txtItemSearch);
        gridItems.Dock = DockStyle.Fill;
        gridItems.Visible = false;
        itemsResultsHost.Controls.Add(gridItems);
        itemsResultsHost.Controls.Add(lblItemsHint);
        itemsResultsCard.AddFill(itemsResultsHost);
        lnkItemId.LinkClicked += (_, _) => CopyItemId();
        tips.SetToolTip(lnkItemId, "Click to copy the item ID");
        itemsDetailCard.AddFull(lnkItemId);
        txtItemsDetail.Text = "Select an item to see its description.";
        Theme.Secondary(btnWhoDrops);
        btnWhoDrops.Click += (_, _) => OpenDropsFor(shownItemName);
        itemsDetailCard.AddFull(btnWhoDrops);
        itemsDetailCard.AddFill(txtItemsDetail);

        page.Body.Controls.Add(new SplitView(itemsResultsCard, itemsDetailCard, 0.5f, 600, firstAutoWhenStacked: false));
        RefreshItemResults();
        return page;
    }

    void RefreshItemResults()
    {
        var query = txtItemSearch.Text.Trim();
        gridItems.Rows.Clear();

        if (query.Length == 0)
        {
            gridItems.Visible = false;
            lblItemsHint.Visible = true;
            lblItemsHint.Text = $"Type an item name or ID above to search {ItemCatalog.Count:N0} items.";
            itemsResultsCard.Heading.Text = "Search";
            return;
        }

        var hits = ItemCatalog.Search(query);
        foreach (var item in hits)
        {
            var index = gridItems.Rows.Add(item.Id, item.Name);
            gridItems.Rows[index].Tag = item.Id;
        }

        gridItems.Visible = hits.Count > 0;
        lblItemsHint.Visible = hits.Count == 0;
        lblItemsHint.Text = $"No items match “{query}”.";
        itemsResultsCard.Heading.Text = hits.Count >= ItemCatalog.SearchLimit
            ? $"Search — first {hits.Count:N0} shown, type more to narrow"
            : $"Search — {hits.Count:N0} match(es)";
    }

    /// <summary>Switches to Monster drops and filters it to this item.</summary>
    void OpenDropsFor(string itemName)
    {
        if (showDropsTab == null || itemName.Length == 0) return;
        showDropsTab();
        txtItemFilter.Text = itemName;
    }

    void CopyItemId()
    {
        if (shownItemId == 0) return;
        try { Clipboard.SetText(shownItemId.ToString()); SetStatus($"Copied item ID {shownItemId}.", Tone.Good); }
        catch (Exception ex) { AppLog.Error("Could not copy to the clipboard", ex); }
    }

    void ShowItemDetail(int itemId)
    {
        var info = ItemCatalog.Find(itemId);
        shownItemId = itemId;
        shownItemName = info?.Name ?? "";
        itemsDetailCard.Heading.Text = info == null ? $"Item #{itemId}" : info.Name;
        lnkItemId.Text = $"#{itemId}";
        lnkItemId.LinkArea = new LinkArea(0, lnkItemId.Text.Length);
        btnWhoDrops.Visible = shownItemName.Length > 0;
        txtItemsDetail.Text = info == null
            ? "No description for this item."
            : info.Description;
    }

    /// <summary>Shows an item's name and description in a small pop-up.</summary>
    void ShowItem(int itemId)
    {
        var info = ItemCatalog.Find(itemId);
        using var popup = new Form
        {
            Text = info == null ? $"Item #{itemId}" : $"{info.Name}  (#{itemId})",
            Font = Theme.Base,
            BackColor = Theme.Surface,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            ShowIcon = false,
            ShowInTaskbar = false,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(420, 300),
        };
        var text = new TextBox
        {
            Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true, BorderStyle = BorderStyle.None,
            BackColor = Theme.CardBack, ForeColor = Theme.Text, Font = Theme.Base, Dock = DockStyle.Fill,
            Text = info == null ? "No description for this item." : info.Description,
        };
        var close = new Button { Text = "Close", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom, Height = 36 };
        Theme.Secondary(close);
        popup.HandleCreated += (_, _) => Theme.DarkTitleBar(popup);
        popup.Controls.Add(text);
        popup.Controls.Add(close);
        popup.AcceptButton = close;
        popup.ShowDialog(this);
    }

    /// <summary>Lets the results grid copy several rows: Ctrl+C, or right-click for Copy row(s) / Copy all rows.</summary>
    static void EnableCopy(DataGridView grid)
    {
        grid.MultiSelect = true;
        grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;

        // Right-click picks the row under the pointer. Left-click still opens the item, as before.
        grid.CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            if (grid.Rows[e.RowIndex].Selected) return;
            grid.ClearSelection();
            grid.Rows[e.RowIndex].Selected = true;
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Copy row(s)", null, (_, _) => CopyRows(grid.SelectedRows.Cast<DataGridViewRow>()));
        menu.Items.Add("Copy all rows", null, (_, _) => CopyRows(grid.Rows.Cast<DataGridViewRow>()));
        grid.ContextMenuStrip = menu;
    }

    /// <summary>Copies the given rows as tab-separated lines, one per row, ready to paste into a spreadsheet or chat.</summary>
    static void CopyRows(IEnumerable<DataGridViewRow> rows)
    {
        var lines = rows
            .Where(r => !r.IsNewRow)
            .OrderBy(r => r.Index)
            .Select(r => string.Join("\t", r.Cells.Cast<DataGridViewCell>()
                .Where(c => c.Visible)
                .Select(c => Convert.ToString(c.Value) ?? "")))
            .ToList();
        if (lines.Count == 0) return;

        try { Clipboard.SetText(string.Join(Environment.NewLine, lines)); }
        catch (Exception ex) { AppLog.Error("Could not copy to the clipboard", ex); }
    }

    void RefreshDropGrid()
    {
        var query = txtItemFilter.Text.Trim();
        if (query.Length > 0)
        {
            ShowItemDrops(query);
            return;
        }

        SetDropColumns(false);
        gridDrops.Rows.Clear();

        var info = selectedMonster.Length == 0 ? null : DropCatalog.Find(selectedMonster);
        dropsCard.Heading.Text = info == null
            ? "Drops"
            : $"Drops — {selectedMonster} (#{info.Id})";
        if (info == null) return;

        foreach (var drop in info.Drops)
            gridDrops.Rows.Add(drop.Item, drop.ItemId, $"{drop.BasePercent:0.####}%");
    }

    void ShowItemDrops(string query)
    {
        SetDropColumns(true);
        gridDrops.Rows.Clear();

        var hits = DropCatalog.SearchDrops(query);
        var monsters = hits.Select(h => h.Monster).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        dropsCard.Heading.Text = hits.Count == 0
            ? $"No drop matches “{query}”"
            : $"“{query}” — {hits.Count:N0} drop(s) from {monsters:N0} monster(s)";

        foreach (var hit in hits)
        {
            var index = gridDrops.Rows.Add(hit.Monster, hit.MonsterId, hit.Drop.Item, hit.Drop.ItemId,
                $"{hit.Drop.BasePercent:0.####}%");
            gridDrops.Rows[index].Tag = hit.Monster;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        try { profiles.Save(profile); } catch (Exception ex) { AppLog.Error("Could not save profile on exit", ex); }
        AppLog.Message -= OnLog;
        watchdog?.Dispose();
        watchdog = null;
#if !LITE
        meter.Dispose();
#endif
        engine.Dispose();   // releases a held click and stops memory reads before the game handle is closed
        game?.Dispose();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tips.Dispose();
            logFont.Dispose();
            startupFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
