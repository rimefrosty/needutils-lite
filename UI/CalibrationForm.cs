using RimeToolsNext.Core;

namespace RimeToolsNext.UI;

/// <summary>
/// Teaches the tool where a client keeps its data: the user types what the game shows, and the
/// scanner finds the matching memory. Takes about 30 seconds and works on any client that allows read access.
/// </summary>
internal sealed class CalibrationForm : Form
{
    sealed record AddrItem(long Address, string Text)
    {
        public override string ToString() => Text;
    }

    sealed record OffsetItem(long Address, int Size, string Text)
    {
        public override string ToString() => Text;
    }

    readonly GameProcess game;
    readonly ClientStore store;

    readonly NumericUpDown nHp = Num(), nMaxHp = Num(), nSp = Num(), nMaxSp = Num();
    readonly Button btnScan = new() { Text = "Scan" };
    readonly Button btnNarrow = new() { Text = "Narrow" };
    readonly ListBox lstHp = ResultList(70);
    readonly TextBox txtName = new() { Width = 220 };
    readonly Button btnName = new() { Text = "Find name" };
    readonly ListBox lstName = ResultList(110);
    readonly ComboBox cbStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    readonly Button btnStatus = new() { Text = "Find status buffer" };
    readonly Label lblStatus = new() { AutoSize = true, ForeColor = Theme.Muted, Text = "Skipped — the standard layout (+0x474) will be used.", Margin = new Padding(0, 8, 0, 0) };
    readonly TextBox txtServer = new() { Width = 220 };
    readonly NumericUpDown nJob = Num();
    readonly ComboBox cbJob = OffsetBox();
    readonly TextBox txtGuild = new() { Width = 220 };
    readonly Button btnInfoScan = new() { Text = "Scan info" };
    readonly Button btnInfoNarrow = new() { Text = "Narrow info" };
    readonly Dictionary<ComboBox, List<ValueHit>> infoCandidates = new();
    Card cardInfo = null!;
    long? guildAddress;
    readonly Label lblInfo = new() { AutoSize = true, MaximumSize = new Size(480, 0), ForeColor = Theme.Muted, Text = "Enter your values and press Scan.", Anchor = AnchorStyles.Left };
    readonly ProgressBar bar = new() { Style = ProgressBarStyle.Marquee, Height = 4, Dock = DockStyle.Fill, Visible = false, Margin = Padding.Empty };
    readonly Button btnSave = new() { Text = "Save", Enabled = false };
    readonly Button btnCancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };

    Card cardHp = null!, cardName = null!, cardStatus = null!;
    List<long> hpCandidates = new();
    long hpAddress, nameAddress, statusOffset = 0x474;
    bool haveHp, haveName;
    CancellationTokenSource? cts;

    public CalibrationForm(GameProcess game, ClientStore store)
    {
        this.game = game;
        this.store = store;

        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Theme.Base;
        BackColor = Theme.Surface;
        Text = $"Calibrate — {game.Name}";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(620, 560);
        ClientSize = new Size(680, 760);
        ShowInTaskbar = false;
        CancelButton = btnCancel;

        Theme.Primary(btnScan);
        Theme.Secondary(btnNarrow);
        Theme.Primary(btnInfoScan);
        Theme.Secondary(btnInfoNarrow);
        Theme.Primary(btnName);
        Theme.Primary(btnStatus);
        Theme.Primary(btnSave);
        Theme.Secondary(btnCancel);
        btnCancel.Margin = Padding.Empty;

        cbStatus.Items.AddRange(StatusCatalog.Entries.Cast<object>().ToArray());
        cbStatus.SelectedIndex = Array.FindIndex(StatusCatalog.Entries, e => e.Name == "Angelus");

        BuildLayout();
        Theme.Themed(this);
#if LITE
        Theme.StyleInputs(this);
#endif
        WireEvents();
    }

    static NumericUpDown Num() => new() { Minimum = 0, Maximum = 100_000_000, Width = 90, Margin = new Padding(0, 3, 12, 0) };

    static ListBox ResultList(int height) => new()
    {
        Height = height,
        Dock = DockStyle.Top,
        Font = new Font("Consolas", 9f),
        BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(0, 10, 0, 0),
    };

    static FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty };
        flow.Controls.AddRange(controls);
        return flow;
    }

    static Label Caption(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.Muted,
        Margin = new Padding(0, 7, 6, 0),
    };

    void BuildLayout()
    {
        var page = new Page("Calibrate this client",
            "Log in, stand still, and type exactly what the game shows. Takes about 30 seconds and is remembered afterwards.")
        {
            Visible = true,
        };

        cardHp = new Card("1   HP and SP",
            "Open the status window (Alt+A) and enter the four numbers. If several results appear, use a potion so the values " +
            "change, enter the new numbers and press Narrow.");
        cardHp.AddFull(Flow(Caption("HP"), nHp, Caption("Max HP"), nMaxHp));
        var second = Flow(Caption("SP"), nSp, Caption("Max SP"), nMaxSp);
        second.Margin = new Padding(0, 6, 0, 0);
        cardHp.AddFull(second);
        var actions = Flow(btnScan, btnNarrow);
        actions.Margin = new Padding(0, 12, 0, 0);
        cardHp.AddFull(actions);
        cardHp.AddFull(lstHp);
        page.Add(cardHp);

        cardName = new Card("2   Character name", "Type your character name exactly as it appears in game.");
        cardName.AddFull(Flow(txtName, btnName));
        cardName.AddFull(lstName);
        page.Add(cardName);

        cardStatus = new Card("3   Status effects  (optional)",
            "Needed only for the Buffs tab. Pick a buff your character has active right now, then search. " +
            "Higher-numbered buffs give fewer false matches than Endure.");
        cardStatus.AddFull(Flow(cbStatus, btnStatus));
        cardStatus.AddFull(lblStatus);
        page.Add(cardStatus);

        cardInfo = new Card("4   Character info  (optional)",
            "Type what the game shows and press Scan info. Leave a value at 0 or a name blank to skip it. " +
            "The guild is found by name, so type it exactly as shown in game.");
        cardInfo.AddRow("Job ID", Flow(nJob, cbJob));
        cardInfo.AddRow("Guild name", txtGuild);
        var infoActions = Flow(btnInfoScan, btnInfoNarrow);
        infoActions.Margin = new Padding(0, 8, 0, 0);
        cardInfo.AddFull(infoActions);
        page.Add(cardInfo);

        var save = new Card("Save");
        save.AddRow("Server name (optional)", txtServer);
        page.Add(save);

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            BackColor = Theme.CardBack,
            ColumnCount = 2,
            Padding = new Padding(24, 12, 24, 12),
            Margin = Padding.Empty,
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        btnSave.Margin = new Padding(0, 0, 8, 0);
        bottom.Controls.Add(lblInfo, 0, 0);
        bottom.Controls.Add(Flow(btnSave, btnCancel), 1, 0);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty, Padding = Padding.Empty };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
        page.AutoScroll = false;
        page.Dock = DockStyle.Top;
        page.AutoSize = true;
        page.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        scroller.Controls.Add(page);
        root.Controls.Add(scroller, 0, 0);
        root.Controls.Add(bar, 0, 1);
        root.Controls.Add(bottom, 0, 2);
        Controls.Add(root);
    }

    void WireEvents()
    {
        btnScan.Click += async (_, _) => await OnScan(narrow: false);
        btnNarrow.Click += async (_, _) => await OnScan(narrow: true);
        btnName.Click += async (_, _) => await OnFindName();
        btnStatus.Click += (_, _) => OnFindStatus();
        btnInfoScan.Click += async (_, _) => await OnScanInfo(narrow: false);
        btnInfoNarrow.Click += async (_, _) => await OnScanInfo(narrow: true);
        btnSave.Click += (_, _) => OnSave();
        lstHp.SelectedIndexChanged += (_, _) =>
        {
            if (lstHp.SelectedItem is AddrItem item) { hpAddress = item.Address; haveHp = true; }
            ResetInfo();
            MarkDone(cardHp, "1   HP and SP", haveHp);
            UpdateSaveState();
        };
        lstName.SelectedIndexChanged += (_, _) =>
        {
            if (lstName.SelectedItem is AddrItem item) { nameAddress = item.Address; haveName = true; }
            MarkDone(cardName, "2   Character name", haveName);
            UpdateSaveState();
        };
    }

    static void MarkDone(Card card, string title, bool done)
    {
        card.Heading.Text = done ? "✓  " + title : title;
        card.Heading.ForeColor = done ? Theme.Good : Theme.Text;
    }

    Vitals EnteredVitals() =>
        new((uint)nHp.Value, (uint)nMaxHp.Value, (uint)nSp.Value, (uint)nMaxSp.Value);

    static string Hex(long address) => $"0x{address:X8}";

    void SetInfo(string text, Tone tone = Tone.Info)
    {
        lblInfo.Text = text;
        lblInfo.ForeColor = tone == Tone.Info ? Theme.Text : Theme.ToneColor(tone);
    }

    void SetBusy(bool busy)
    {
        bar.Visible = busy;
        foreach (var b in new[] { btnScan, btnNarrow, btnName, btnStatus }) b.Enabled = !busy;
    }

    void UpdateSaveState() => btnSave.Enabled = haveHp && haveName;

    async Task RunBusy(Func<CancellationToken, Task> work)
    {
        SetBusy(true);
        cts = new CancellationTokenSource();
        try
        {
            await work(cts.Token);
        }
        catch (OperationCanceledException)
        {
            SetInfo("Cancelled.", Tone.Warn);
        }
        catch (Exception ex)
        {
            AppLog.Error("Calibration step failed", ex);
            SetInfo("Error: " + ex.Message, Tone.Bad);
        }
        finally
        {
            cts?.Dispose();
            cts = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    async Task OnScan(bool narrow)
    {
        var vitals = EnteredVitals();
        if (!vitals.IsSane)
        {
            SetInfo("Those values aren't valid: HP must not exceed Max HP, and Max HP must be above 0.", Tone.Warn);
            return;
        }
        if (narrow && hpCandidates.Count == 0)
        {
            SetInfo("Run the scan first.", Tone.Warn);
            return;
        }

        await RunBusy(async ct =>
        {
            SetInfo(narrow ? "Narrowing…" : "Scanning memory…");
            var current = hpCandidates;
            var found = narrow
                ? AddressScanner.Narrow(game, current, vitals)
                : await Task.Run(() => AddressScanner.FindHpBlock(game, vitals, ct), ct);

            hpCandidates = found;
            ResetInfo();
            lstHp.Items.Clear();
            haveHp = false;
            MarkDone(cardHp, "1   HP and SP", false);
            foreach (var address in found.Take(50))
            {
                var module = game.ContainsModuleAddress(address) ? "   (game module)" : "";
                lstHp.Items.Add(new AddrItem(address, Hex(address) + module));
            }

            if (found.Count == 0)
                SetInfo("No match. Check the numbers (include bonuses exactly as shown) and try again.", Tone.Bad);
            else if (found.Count == 1)
            {
                lstHp.SelectedIndex = 0;
                SetInfo("Found it. Continue with step 2.", Tone.Good);
            }
            else
                SetInfo($"{found.Count} matches. Change your HP or SP in game, enter the new values and press Narrow.", Tone.Warn);
            UpdateSaveState();
        });
    }

    async Task OnFindName()
    {
        if (!haveHp) { SetInfo("Finish step 1 first.", Tone.Warn); return; }
        var name = txtName.Text.Trim();
        if (name.Length < 2) { SetInfo("Enter your character name exactly as shown in game.", Tone.Warn); return; }

        await RunBusy(async ct =>
        {
            SetInfo("Searching for the name…");
            var found = await Task.Run(() => AddressScanner.FindName(game, name, hpAddress, ct), ct);

            lstName.Items.Clear();
            haveName = false;
            MarkDone(cardName, "2   Character name", false);
            foreach (var address in found)
            {
                var delta = address - hpAddress;
                var sign = delta < 0 ? "-" : "+";
                lstName.Items.Add(new AddrItem(address, $"{Hex(address)}   ({sign}0x{Math.Abs(delta):X} from HP)"));
            }

            if (found.Count == 0)
                SetInfo("Name not found. Names with non-English characters aren't supported yet.", Tone.Bad);
            else
            {
                lstName.SelectedIndex = 0;
                SetInfo("The match nearest to the HP block is selected — that is almost always correct.", Tone.Good);
            }
            UpdateSaveState();
        });
    }

    void OnFindStatus()
    {
        if (!haveHp) { SetInfo("Finish step 1 first.", Tone.Warn); return; }
        if (cbStatus.SelectedItem is not StatusEntry entry) return;

        var offset = AddressScanner.FindStatusOffset(game, hpAddress, entry.Id);
        if (offset == null)
        {
            lblStatus.ForeColor = Theme.Bad;
            lblStatus.Text = $"Not found. Make sure {entry.Name} is active on your character right now.";
            return;
        }

        statusOffset = offset.Value;
        lblStatus.ForeColor = Theme.Good;
        lblStatus.Text = offset == 0x474
            ? "Confirmed the standard layout (+0x474)."
            : $"Found a non-standard layout: +0x{statusOffset:X}. Best effort — test the Buffs tab after saving.";
        MarkDone(cardStatus, "3   Status effects  (optional)", true);
    }

    static ComboBox OffsetBox() => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Margin = new Padding(0, 3, 0, 3) };

    /// <summary>Spot text: an offset from HP for the windowed values, an address for Zeny, and the width when 16-bit.</summary>
    string SpotText(ValueHit hit, bool absolute) =>
        (absolute ? $"0x{hit.Address:X8}" : OffsetText(hit.Address - hpAddress)) + (hit.Size == 2 ? "  (16-bit)" : "");

    static string OffsetText(long offset) => offset < 0 ? $"-0x{-offset:X}" : $"+0x{offset:X}";

    static ValueHit? Chosen(ComboBox box) => box.SelectedItem is OffsetItem item ? new ValueHit(item.Address, item.Size) : null;

    /// <summary>The chosen spot as an offset from HP, for the windowed values.</summary>
    ValueRef? RefFrom(ComboBox box) =>
        Chosen(box) is { } hit ? new ValueRef { Offset = hit.Address - hpAddress, Size = hit.Size } : null;

    (ComboBox Box, NumericUpDown Value)[] InfoFields() => new[]
    {
        (cbJob, nJob),
    };

    void ClearBox(ComboBox box)
    {
        infoCandidates.Remove(box);
        box.Items.Clear();
        box.SelectedIndex = -1;
    }

    void ResetInfo()
    {
        foreach (var (box, _) in InfoFields()) ClearBox(box);
        guildAddress = null;
    }

    void SetCandidates(ComboBox box, List<ValueHit> found, bool absolute)
    {
        infoCandidates[box] = found;
        box.Items.Clear();
        foreach (var hit in found.Take(20)) box.Items.Add(new OffsetItem(hit.Address, hit.Size, SpotText(hit, absolute)));
        box.SelectedIndex = found.Count > 0 ? 0 : -1;
    }

    async Task<long?> FindTextNear(string text, CancellationToken ct)
    {
        text = text.Trim();
        if (text.Length == 0) return null;
        var found = await Task.Run(() => AddressScanner.FindName(game, text, hpAddress, ct), ct);
        return found.Count > 0 ? found[0] : null;
    }

    async Task OnScanInfo(bool narrow)
    {
        if (!haveHp) { SetInfo("Finish step 1 first.", Tone.Warn); return; }
        if (narrow && infoCandidates.Count == 0) { SetInfo("Scan info first.", Tone.Warn); return; }

        await RunBusy(async ct =>
        {
            SetInfo(narrow ? "Narrowing character info…" : "Scanning character info…");
            var report = new List<string>();
            var unreadable = 0;
            foreach (var (box, value) in InfoFields())
            {
                if (value.Value == 0) { ClearBox(box); continue; }

                var v = (uint)value.Value;
                List<ValueHit> found;
                if (narrow)
                {
                    found = infoCandidates.TryGetValue(box, out var previous)
                        ? AddressScanner.NarrowValue(game, previous, v)
                        : new List<ValueHit>();
                }
                else
                {
                    var scan = AddressScanner.FindValueNear(game, hpAddress, v);
                    found = scan.Hits;
                    unreadable += scan.UnreadableBlocks;
                }

                SetCandidates(box, found, absolute: false);
                report.Add($"{value.Value:N0}: {found.Count} spot(s)");
            }

            if (!narrow)
            {
                guildAddress = await FindTextNear(txtGuild.Text, ct);
                if (txtGuild.Text.Trim().Length > 0 && guildAddress == null) report.Add("guild not found");
            }

            var text = "Character info: " + string.Join(", ", report) + ".";
            if (unreadable > 0)
                text += $" {unreadable} memory block(s) could not be read, so the result may be incomplete.";
            SetInfo(text + " Pick the right spot in each box. After changing a value in game, enter it and press Narrow info.",
                unreadable > 0 ? Tone.Warn : Tone.Info);
        });
    }

    void OnSave()
    {
        var inModule = game.ContainsModuleAddress(hpAddress) && game.ContainsModuleAddress(nameAddress);
        var definition = new ClientDefinition
        {
            ProcessName = game.Name,
            Description = string.IsNullOrWhiteSpace(txtServer.Text) ? null : txtServer.Text.Trim(),
            ModuleRelative = inModule,
            HpAddress = inModule ? hpAddress - game.ModuleBase : hpAddress,
            NameAddress = inModule ? nameAddress - game.ModuleBase : nameAddress,
            StatusOffset = statusOffset,
            Job = RefFrom(cbJob),
            GuildAddress = guildAddress is { } g ? (long?)(inModule ? g - game.ModuleBase : g) : null,
            Source = "calibrated",
        };

        var probe = new ClientSession(game, definition);
        if (!probe.Validate(out var detail))
        {
            SetInfo($"Those addresses don't validate ({detail}). Pick other entries or rescan.", Tone.Bad);
            return;
        }

        store.Upsert(definition);
        AppLog.Info($"Calibrated {game.Name}: {detail}");
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        cts?.Cancel();
        base.OnFormClosing(e);
    }
}
