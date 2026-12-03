using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using RimeToolsNext.Core.Meter;

namespace RimeToolsNext.UI;

internal sealed class MeterPage : FlexPage
{
    readonly DamageMeter meter;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 500 };

    // capture
    readonly Label lblState = new() { AutoSize = true, Margin = new Padding(0, 6, 8, 6), Anchor = AnchorStyles.Left };
    readonly Label lblDiag = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 6, 0, 0), Tag = "wrap", Visible = false };
    readonly Label lblId = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(4, 7, 0, 0) };
    readonly TextBox txtId = new() { Width = 110, Margin = new Padding(0, 3, 8, 0) };
    readonly Button btnSetId = new() { Text = "Set" };
    readonly Button btnForgetId = new() { Text = "Re-detect" };
    readonly Button btnToggle = new() { Text = "Pause tracking" };
    readonly Button btnAdmin = new() { Text = "Restart as administrator" };
    readonly Button btnDetails = new() { Text = "Advanced ▾" };

    // current session
    readonly Label lblFight = new() { AutoSize = true, Font = Theme.Title, ForeColor = Theme.Text, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 12, 4) };
    readonly Label vTotal, vDps, vHits, vCrit, vMax, vTime, vTaken, vTakenMax;
    readonly Button btnReset = new() { Text = "Clear sessions" };
    readonly Button btnLive = new() { Text = "Back to live" };
    readonly CheckBox chkOverlay = new() { Text = "Overlay", AutoSize = true, Margin = new Padding(4, 6, 0, 0) };
    readonly Button btnExport = new() { Text = "Export CSV" };

    // sessions and their skill breakdown
    readonly DataGridView sessionsGrid = new();
    readonly DataGridView grid = new();
    readonly Card skillsCard = new Card("Skill breakdown", null, fill: true).Dense();
    readonly Card sessionsCard = new Card("Sessions", null, fill: true).Dense();

    // shown instead of the tracking card when RimeTools isn't running as administrator
    readonly Card adminCard = new Card("Administrator rights needed").Dense();
    readonly Card trackCard = new Card("Tracking").Dense();
    readonly Label lblTech = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 6, 0, 0), Tag = "wrap" };

    // advanced (collapsed until "Advanced" is pressed)
    readonly Card optionsCard = new Card("Advanced").Dense();
    readonly NumericUpDown nudIdle = new() { Minimum = 2, Maximum = 60, Width = 70 };
    readonly CheckBox chkMultiply = new() { Text = "Multiply multi-hit damage by the number of hits", AutoSize = true };
    readonly CheckBox chkDebug = new() { Text = "Write a packet debug log (for troubleshooting)", AutoSize = true };
    readonly Button btnOpenDebug = new() { Text = "Open debug log" };
    readonly Button btnClearDebug = new() { Text = "Clear debug log" };

    OverlayForm? overlay;
    readonly bool isAdmin = IsAdministrator();   // fixed for the life of the process; don't re-query every tick
    long? selectedStart;
    string sessionKey = "";
    string gridKey = "";
    bool loading;
    bool fillingSessions;
    bool detailsOn;
    bool paused;       // the user pressed Pause; don't restart on our own
    bool startFailed;  // automatic start failed; wait for "Try again"
    string startError = "";

    public MeterPage(DamageMeter meter)
        : base("Damage meter", "See the damage you deal: total, DPS and a breakdown per skill. Tracking starts on its own once you're attached to your game, and it never modifies the game.", 680, 470)
    {
        this.meter = meter;

        Theme.Secondary(btnToggle);
        Theme.Primary(btnAdmin);
        Theme.Secondary(btnDetails);
        Theme.Secondary(btnSetId);
        Theme.Secondary(btnForgetId);
        Theme.Secondary(btnReset);
        Theme.Secondary(btnLive);
        Theme.Secondary(btnExport);
        Theme.Secondary(btnOpenDebug);
        Theme.Secondary(btnClearDebug);
        btnSetId.Margin = new Padding(0, 0, 8, 0);

        (var tTotal, vTotal) = Tile("TOTAL");
        (var tDps, vDps) = Tile("DPS");
        (var tHits, vHits) = Tile("HITS");
        (var tCrit, vCrit) = Tile("CRIT RATE");
        (var tMax, vMax) = Tile("BIGGEST HIT");
        (var tTime, vTime) = Tile("DURATION");
        (var tTaken, vTaken) = Tile("TAKEN");
        (var tTakenMax, vTakenMax) = Tile("BIGGEST TAKEN");
        var tileGrid = new ReflowGrid(104, 8) { Dock = DockStyle.Top };
        foreach (var tile in new[] { tTotal, tDps, tHits, tCrit, tMax, tTime, tTaken, tTakenMax }) tileGrid.Add(tile);

        BuildLayout(tileGrid);
        WireEvents();

        loading = true;
        nudIdle.Value = (decimal)Math.Clamp(meter.Settings.IdleSeconds, 2, 60);
        chkMultiply.Checked = meter.Settings.MultiplyByHits;
        chkDebug.Checked = meter.DebugLogging;
        loading = false;

        timer.Tick += (_, _) => UpdateView();
        timer.Start();
        UpdateView();
    }

    static (Panel Tile, Label Value) Tile(string caption)
    {
        var panel = new Panel { Height = 52, MinimumSize = new Size(90, 52), Margin = Padding.Empty, BackColor = Theme.Surface };
        panel.Controls.Add(new Label { Text = caption, Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(10, 7) });
        var value = new Label { Text = "—", Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Location = new Point(10, 24) };
        panel.Controls.Add(value);
        return (panel, value);
    }

    static FlowLayoutPanel Flow(params Control[] controls) => Ui.Flow(controls);

    static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    void BuildLayout(Control tileGrid)
    {
        // --- administrator notice (replaces the tracking card when not elevated)
        adminCard.AddFull(Theme.MutedLabel(
            "Windows only lets administrators watch game network traffic, which is how the damage meter sees your hits. " +
            "Restart RimeTools as administrator to use it. Nothing in the game is modified."));
        adminCard.AddFull(Flow(btnAdmin));
        adminCard.Visible = !IsAdministrator();

        // --- tracking: one status line plus Pause/Resume and Advanced
        var capture = trackCard;

        var buttons = Flow(btnToggle, btnDetails);
        buttons.Anchor = AnchorStyles.Right;
        var statusRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusRow.Controls.Add(lblState, 0, 0);
        statusRow.Controls.Add(buttons, 1, 0);
        statusRow.SizeChanged += (_, _) =>
            lblState.MaximumSize = new Size(Math.Max(100, statusRow.ClientSize.Width - buttons.Width - 16), 0);
        capture.AddFull(statusRow);

        // --- current session: title + actions, then the stat tiles
        var session = new Card("Session").Dense().NoHeading();
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 8) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var actions = Flow(btnReset, btnLive, btnExport, chkOverlay);
        actions.Anchor = AnchorStyles.Right;
        header.Controls.Add(lblFight, 0, 0);
        header.Controls.Add(actions, 1, 0);
        session.AddFull(header);
        session.AddFull(tileGrid);

        // --- breakdown and history side by side (stacked on narrow windows)
        StyleReadOnlyGrid(sessionsGrid);
        sessionsGrid.Columns.Add("time", "TIME");
        sessionsGrid.Columns.Add("target", "TARGET");
        sessionsGrid.Columns.Add("damage", "DAMAGE");
        sessionsGrid.Columns.Add("dps", "DPS");
        sessionsGrid.Columns["time"].FillWeight = 22;
        sessionsGrid.Columns["target"].FillWeight = 30;
        sessionsGrid.Columns["damage"].FillWeight = 28;
        sessionsGrid.Columns["dps"].FillWeight = 20;
        sessionsCard.AddFill(sessionsGrid);

        StyleReadOnlyGrid(grid);
        grid.Columns.Add("skill", "SKILL");
        grid.Columns.Add("damage", "DAMAGE");
        grid.Columns.Add("share", "SHARE");
        grid.Columns.Add("hits", "HITS");
        grid.Columns.Add("max", "MAX");
        grid.Columns.Add("crits", "CRIT");
        grid.Columns["skill"].FillWeight = 38;
        grid.Columns["damage"].FillWeight = 18;
        grid.Columns["share"].FillWeight = 12;
        grid.Columns["hits"].FillWeight = 10;
        grid.Columns["max"].FillWeight = 12;
        grid.Columns["crits"].FillWeight = 10;
        skillsCard.AddFill(grid);

        var split = new SplitView(skillsCard, sessionsCard, 0.62f, 720, firstAutoWhenStacked: false);

        // --- advanced, hidden until Advanced is pressed
        var idLabel = Theme.InlineLabel("Character ID");
        idLabel.Margin = new Padding(0, 7, 8, 0);
        optionsCard.AddFull(Flow(idLabel, txtId, btnSetId, btnForgetId, lblId));
        optionsCard.AddFull(Theme.MutedLabel(
            "RimeTools finds your character on its own the first time you hit a monster. Only change this if it picks the wrong one."));
        optionsCard.AddFull(lblDiag);
        optionsCard.AddFull(lblTech);
        optionsCard.AddRow("Session ends after", Flow(nudIdle, Theme.InlineLabel("seconds without a hit")));
        optionsCard.AddFull(chkMultiply);
        optionsCard.AddFull(chkDebug);
        var debugButtons = Flow(btnOpenDebug, btnClearDebug);
        debugButtons.Margin = new Padding(0, 6, 0, 0);
        optionsCard.AddFull(debugButtons);
        optionsCard.AddFull(Theme.MutedLabel(
            "If no damage packets are recognised while you fight, your server may use different packet ids. " +
            $"Edit {PacketSignatures.FilePath} to match them (see the README)."));
        optionsCard.Visible = false;
        optionsCard.Margin = new Padding(0, 10, 0, 0);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(adminCard, 0, 0);
        layout.Controls.Add(capture, 0, 1);
        layout.Controls.Add(session, 0, 2);
        layout.Controls.Add(split, 0, 3);
        layout.Controls.Add(optionsCard, 0, 4);
        Body.Controls.Add(layout);
    }

    static void StyleReadOnlyGrid(DataGridView view)
    {
        Theme.StyleGrid(view);
        view.ReadOnly = true;
        view.AllowUserToAddRows = false;
        view.AllowUserToDeleteRows = false;
        view.EditMode = DataGridViewEditMode.EditProgrammatically;
        view.RowTemplate.Height = 28;
        view.ColumnHeadersHeight = 30;
    }

    void WireEvents()
    {
        btnToggle.Click += (_, _) =>
        {
            if (startFailed) { startFailed = false; paused = false; }   // Try again
            else if (paused) paused = false;                              // Resume
            else { paused = true; meter.Stop(); }                         // Pause
            UpdateView();
        };

        btnDetails.Click += (_, _) =>
        {
            detailsOn = !detailsOn;
            optionsCard.Visible = detailsOn;
            btnDetails.Text = detailsOn ? "Advanced ▴" : "Advanced ▾";
            UpdateView();
        };

        btnSetId.Click += (_, _) =>
        {
            if (uint.TryParse(txtId.Text.Trim(), out var id) && id != 0) meter.SetMyId(id);
            else lblState.Text = "Enter your character ID as a plain number.";
            UpdateView();
        };
        btnForgetId.Click += (_, _) => { meter.ForgetMyId(); txtId.Clear(); UpdateView(); };

        btnAdmin.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" });
                Application.Exit();
            }
            catch (Win32Exception)
            {
                // the user cancelled the Windows permission prompt
            }
        };

        btnReset.Click += (_, _) =>
        {
            meter.Reset();
            SetSelectedSession(null);
            sessionKey = "";
            gridKey = "";
            UpdateView();
        };
        btnLive.Click += (_, _) =>
        {
            SetSelectedSession(null);
            gridKey = "";
            UpdateView();
        };
        sessionsGrid.SelectionChanged += (_, _) =>
        {
            if (fillingSessions) return;
            if (sessionsGrid.CurrentRow?.Tag is not long ticks) return;
            if (selectedStart == ticks) return;
            selectedStart = ticks;
            gridKey = "";
            UpdateView();
        };

        chkOverlay.CheckedChanged += (_, _) =>
        {
            if (chkOverlay.Checked)
            {
                overlay = new OverlayForm();
                overlay.FormClosed += (_, _) =>
                {
                    if (overlay == null) return;
                    overlay = null;
                    chkOverlay.Checked = false;
                };
                overlay.Show();
            }
            else
            {
                overlay?.Close();
                overlay = null;
            }
        };

        nudIdle.ValueChanged += (_, _) =>
        {
            if (loading) return;
            meter.Settings.IdleSeconds = (double)nudIdle.Value;
            meter.Settings.Save();
        };
        chkMultiply.CheckedChanged += (_, _) =>
        {
            if (loading) return;
            meter.Settings.MultiplyByHits = chkMultiply.Checked;
            meter.Settings.Save();
        };
        chkDebug.CheckedChanged += (_, _) =>
        {
            if (!loading) meter.DebugLogging = chkDebug.Checked;
        };
        btnOpenDebug.Click += (_, _) =>
        {
            try
            {
                if (!File.Exists(PacketDebugLog.FilePath))
                {
                    lblState.Text = "The debug log doesn't exist yet. Tick the box and get hit by a monster while tracking is on.";
                    return;
                }
                Process.Start(new ProcessStartInfo(PacketDebugLog.FilePath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                lblState.Text = "Could not open the debug log: " + ex.Message;
            }
        };
        btnClearDebug.Click += (_, _) => meter.ClearDebugLog();

        btnExport.Click += (_, _) => ExportCsv();
    }

    void ExportCsv()
    {
        var view = meter.GetView();
        var fights = new List<FightSnapshot>();
        if (view.Current != null) fights.Add(view.Current);
        fights.AddRange(view.History);

        if (fights.Count == 0)
        {
            lblState.Text = "Nothing to export yet: fight something first.";
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Export fights",
            Filter = "CSV file (*.csv)|*.csv",
            FileName = $"damage-{DateTime.Now:yyyyMMdd-HHmm}.csv",
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            FightExport.Save(dialog.FileName, fights);
            lblState.Text = $"Exported {fights.Count} session(s) to {dialog.FileName}.";
        }
        catch (Exception ex)
        {
            lblState.Text = "Could not export: " + ex.Message;
        }
    }

    static string TargetLabel(FightSnapshot snapshot)
    {
        if (snapshot.PrimaryTarget == 0)
            return snapshot.Total == 0 && snapshot.Taken > 0 ? "damage taken only" : "no target";
        return snapshot.Targets.Count > 1
            ? $"#{snapshot.PrimaryTarget} +{snapshot.Targets.Count - 1}"
            : $"#{snapshot.PrimaryTarget}";
    }

    void SetSelectedSession(long? start)
    {
        selectedStart = start;
        fillingSessions = true;
        sessionsGrid.ClearSelection();
        fillingSessions = false;
    }

    void UpdateSessionList(MeterView view)
    {
        var key = string.Join("|", view.History.Select(h => h.Start.Ticks));
        if (key == sessionKey) return;
        sessionKey = key;

        fillingSessions = true;
        sessionsGrid.Rows.Clear();
        foreach (var h in view.History)
        {
            var index = sessionsGrid.Rows.Add($"{h.Start:HH:mm:ss}", TargetLabel(h), h.Total.ToString("N0"), h.Dps.ToString("N0"));
            var row = sessionsGrid.Rows[index];
            row.Tag = h.Start.Ticks;
            row.Cells[0].ToolTipText = $"{h.Seconds:0}s  ·  {h.Hits:N0} hits  ·  {h.Targets.Count} target(s)";
        }

        if (selectedStart is { } ticks)
        {
            var index = -1;
            for (var i = 0; i < view.History.Count; i++)
            {
                if (view.History[i].Start.Ticks != ticks) continue;
                index = i;
                break;
            }

            if (index >= 0)
            {
                sessionsGrid.CurrentCell = sessionsGrid.Rows[index].Cells[0];
                sessionsGrid.Rows[index].Selected = true;
            }
            else
            {
                selectedStart = null;
            }
        }
        else
        {
            // Adding rows auto-selects the first one; clear it so the first click really selects a session.
            sessionsGrid.ClearSelection();
        }
        fillingSessions = false;
    }

    void UpdateView()
    {
        var view = meter.GetView(detailsOn);
        var admin = isAdmin;
        adminCard.Visible = !admin;
        trackCard.Visible = admin;
        if (!view.HasSession) startFailed = false; // a fresh attach gets a fresh try

        // No Start button to find: begin tracking by itself once the page is open and a game is attached.
        if (admin && Visible && !paused && !startFailed && view.HasSession && !view.Capturing)
        {
            if (meter.Start(out var error)) view = meter.GetView();
            else { startFailed = true; startError = error; }
        }

        string text;
        Color color;
        if (!view.HasSession) { text = "Attach to your game first (top bar). Tracking then starts on its own."; color = Theme.Muted; }
        else if (startFailed) { text = "Couldn't start tracking: " + startError; color = Theme.Bad; }
        else if (paused || !view.Capturing) { text = "Tracking is paused."; color = Theme.Muted; }
        else if (view.MyId == 0) { text = "Tracking. Hit a monster so RimeTools can recognise your character."; color = Theme.Warn; }
        else if (view.Current != null) { text = "Fight in progress…"; color = Theme.Good; }
        else { text = "Ready. Waiting for you to hit something…"; color = Theme.Good; }
        lblState.Text = text;
        lblState.ForeColor = color;

        btnToggle.Enabled = view.HasSession;
        btnToggle.Text = startFailed ? "Try again" : paused ? "Resume tracking" : "Pause tracking";

        lblDiag.Text = view.Diagnostics;
        lblDiag.Visible = view.Diagnostics.Length > 0;
        lblTech.Text = "Technical status: " + view.Status;
        lblId.Text = view.MyId == 0 ? "not detected yet" : "detected";
        if (view.MyId != 0 && !txtId.Focused && txtId.Text != view.MyId.ToString()) txtId.Text = view.MyId.ToString();

        UpdateSessionList(view);

        FightSnapshot? selected = null;
        if (selectedStart is { } ticks)
            selected = view.History.FirstOrDefault(h => h.Start.Ticks == ticks);
        if (selectedStart != null && selected == null)
        {
            selectedStart = null;
            fillingSessions = true;
            sessionsGrid.ClearSelection();
            fillingSessions = false;
        }

        FightSnapshot? snapshot;
        string title;
        if (selected != null)
        {
            snapshot = selected;
            title = $"Session {selected.Start:HH:mm:ss}  ·  {TargetLabel(selected)}";
        }
        else if (view.Current != null)
        {
            snapshot = view.Current;
            title = $"Live session  ·  {TargetLabel(view.Current)}";
        }
        else
        {
            snapshot = view.History.FirstOrDefault();
            title = snapshot == null ? "No sessions yet" : $"Last session  ·  {TargetLabel(snapshot)}";
        }
        lblFight.Text = title;
        btnLive.Enabled = selectedStart != null;
        skillsCard.Heading.Text = selected != null ? $"Skill breakdown — {selected.Start:HH:mm:ss}"
            : view.Current != null && snapshot == view.Current ? "Skill breakdown — live"
            : "Skill breakdown";

        if (snapshot == null)
        {
            foreach (var v in new[] { vTotal, vDps, vHits, vCrit, vMax, vTime, vTaken, vTakenMax }) v.Text = "—";
            if (gridKey != "") { grid.Rows.Clear(); gridKey = ""; }
            overlay?.SetData(view.CharacterName, null, false);
            return;
        }

        vTotal.Text = snapshot.Total.ToString("N0");
        vDps.Text = snapshot.Dps.ToString("N0");
        vHits.Text = snapshot.Hits.ToString("N0");
        vCrit.Text = snapshot.Hits > 0 ? $"{snapshot.Crits * 100.0 / snapshot.Hits:0}%" : "—";
        vMax.Text = snapshot.MaxHit.ToString("N0");
        vTime.Text = TimeSpan.FromSeconds(snapshot.Seconds).ToString(@"m\:ss");
        vTaken.Text = snapshot.Taken.ToString("N0");
        vTakenMax.Text = snapshot.TakenMax.ToString("N0");

        var newGridKey = $"{snapshot.Start.Ticks}:{snapshot.Total}:{snapshot.Hits}";
        if (newGridKey != gridKey)
        {
            gridKey = newGridKey;
            grid.Rows.Clear();
            foreach (var s in snapshot.Skills)
            {
                var share = snapshot.Total > 0 ? s.Damage * 100.0 / snapshot.Total : 0;
                grid.Rows.Add(s.Name, s.Damage.ToString("N0"), $"{share:0.0}%", s.Hits, s.Max.ToString("N0"), s.Crits);
            }
        }

        overlay?.SetData(view.CharacterName, snapshot, selected == null && view.Current != null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Stop();
            timer.Dispose();
            overlay?.Close();
        }
        base.Dispose(disposing);
    }
}
