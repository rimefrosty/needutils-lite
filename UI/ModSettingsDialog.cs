#if LITE
using System.Globalization;
using RimeToolsNext.Core;

namespace RimeToolsNext.UI;

/// <summary>
/// Edits an add-on's settings file with normal controls instead of opening it in Notepad.
/// Only the options the user actually changed are written back; every other line in the file stays as it was.
/// </summary>
internal sealed class ModSettingsDialog : Form
{
    sealed class Row
    {
        public required ModSetting Setting { get; init; }
        public required Func<string> Get { get; init; }
        public required Action<string> Apply { get; init; }

        /// <summary>The value the control showed when the window opened (after clamping to its range).</summary>
        public string Initial { get; set; } = "";
    }

    readonly ClientMod mod;
    readonly string dir;
    readonly string path;
    readonly ModSettingsSchema schema;
    readonly Action<string, Tone> report;
    readonly List<Row> rows = new();

    public ModSettingsDialog(ClientMod mod, string dir, IniFile ini, ModSettingsSchema schema, Action<string, Tone> report)
    {
        this.mod = mod;
        this.dir = dir;
        this.schema = schema;
        this.report = report;
        path = Path.Combine(dir, mod.ConfigFile);

        Text = mod.Title + " settings";
        Font = Theme.Base;
        BackColor = Theme.Surface;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        var workHeight = Screen.PrimaryScreen?.WorkingArea.Height ?? 800;
        ClientSize = new Size(660, Math.Min(720, workHeight - 120));
        MinimumSize = new Size(520, 360);

        var cards = new ReflowGrid(500) { Dock = DockStyle.Top };
        foreach (var group in schema.Groups) cards.Add(BuildCard(group, ini));

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface, Padding = new Padding(16, 8, 16, 0) };
        scroller.Controls.Add(cards);

        var save = new Button { Text = "Save" };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
        var reset = new Button { Text = "Reset to defaults" };
        var open = new Button { Text = "Open file…" };
        Theme.Primary(save);
        Theme.Secondary(cancel);
        Theme.Secondary(reset);
        Theme.Secondary(open);

        save.Click += (_, _) => Save();
        reset.Click += (_, _) =>
        {
            foreach (var row in rows) row.Apply(row.Setting.Default);
        };
        open.Click += (_, _) =>
        {
            var error = ClientMods.OpenConfig(dir, mod);
            if (error != null) MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.CardBack,
            Padding = new Padding(16, 10, 16, 10),
        };
        bar.Controls.AddRange(new Control[] { save, cancel, reset, open });

        var note = Theme.MutedLabel(schema.Note, 620);
        note.Margin = Padding.Empty;
        var top = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 12, 16, 4) };
        top.Controls.Add(note);

        // Fill control first, so the docked top and bottom bars are laid out before it.
        Controls.Add(scroller);
        Controls.Add(bar);
        Controls.Add(top);
        Theme.StyleInputs(this);

        AcceptButton = save;
        CancelButton = cancel;
    }

    Card BuildCard(ModSettingsGroup group, IniFile ini)
    {
        var card = new Card(group.Title, group.Description);
        foreach (var setting in group.Settings)
        {
            var (row, control) = MakeRow(setting);
            row.Apply(ini.Get(setting.Section, setting.Key) ?? setting.Default);
            row.Initial = row.Get();
            rows.Add(row);

            Control content = control;
            if (setting.Hint != null)
            {
                var hint = new Label
                {
                    Text = setting.Hint,
                    AutoSize = true,
                    ForeColor = Theme.Muted,
                    Font = Theme.Small,
                    Margin = new Padding(10, 6, 0, 0),
                };
                content = Ui.Flow(control, hint);
            }
            card.AddRow(setting.Label, content);
        }
        return card;
    }

    (Row Row, Control Control) MakeRow(ModSetting s)
    {
        switch (s.Kind)
        {
            case SettingKind.Toggle:
            {
                var box = new CheckBox { AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
                return (new Row
                {
                    Setting = s,
                    Get = () => box.Checked ? "1" : "0",
                    Apply = v => box.Checked = ParseInt(v) != 0,
                }, box);
            }

            case SettingKind.Number:
            {
                var nud = new NumericUpDown
                {
                    DecimalPlaces = s.Decimals,
                    Minimum = s.Min,
                    Maximum = s.Max,
                    Increment = s.Decimals > 0 ? 0.5m : 1m,
                    Width = 80,
                };
                var format = s.Decimals > 0 ? "0.##" : "0";
                return (new Row
                {
                    Setting = s,
                    Get = () => nud.Value.ToString(format, CultureInfo.InvariantCulture),
                    Apply = v =>
                    {
                        var n = ParseNumber(v, s.Default);
                        if (s.Decimals == 0) n = Math.Round(n);
                        nud.Value = Math.Clamp(n, s.Min, s.Max);
                    },
                }, nud);
            }

            case SettingKind.Color:
            {
                var hex = NormalizeColor(s.Default, "FFFFFF");
                var button = new Button
                {
                    FlatStyle = FlatStyle.Flat,
                    Width = 110,
                    Height = 28,
                    Cursor = Cursors.Hand,
                    UseVisualStyleBackColor = false,
                };
                button.FlatAppearance.BorderColor = Theme.Border;

                void Paint()
                {
                    var c = ColorFromHex(hex);
                    button.BackColor = c;
                    button.ForeColor = (c.R * 299 + c.G * 587 + c.B * 114) / 1000 > 150 ? Color.Black : Color.White;
                    button.Text = "#" + hex;
                }

                button.Click += (_, _) =>
                {
                    using var picker = new ColorDialog { FullOpen = true, Color = ColorFromHex(hex) };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    var c = picker.Color;
                    hex = $"{c.R:X2}{c.G:X2}{c.B:X2}";
                    Paint();
                };

                return (new Row
                {
                    Setting = s,
                    Get = () => hex,
                    Apply = v =>
                    {
                        hex = NormalizeColor(v, s.Default);
                        Paint();
                    },
                }, button);
            }

            case SettingKind.Choice:
            {
                var choices = s.Choices ?? throw new InvalidOperationException($"{s.Key} has no choices");
                var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
                foreach (var choice in choices) combo.Items.Add(choice.Text);
                return (new Row
                {
                    Setting = s,
                    Get = () => choices[Math.Max(0, combo.SelectedIndex)].Value,
                    Apply = v =>
                    {
                        var i = IndexOf(choices, v);
                        if (i < 0) i = Math.Max(0, IndexOf(choices, s.Default));
                        combo.SelectedIndex = i;
                    },
                }, combo);
            }

            default:
            {
                var box = new TextBox { Width = 200 };
                if (s.MaxLength > 0) box.MaxLength = s.MaxLength;
                return (new Row
                {
                    Setting = s,
                    Get = () => box.Text.Trim(),
                    Apply = v => box.Text = v ?? "",
                }, box);
            }
        }
    }

    void Save()
    {
        ValidateChildren();   // commits a number that was typed but not yet confirmed

        var changed = rows.Where(row => row.Get() != row.Initial).ToList();
        if (changed.Count == 0)
        {
            report($"{mod.Title}: no changes to save.", Tone.Info);
            DialogResult = DialogResult.Cancel;
            return;
        }

        try
        {
            // Re-read the file now: the add-on's chat commands and hotkeys may have changed it while this window was open.
            var ini = IniFile.Load(path);
            foreach (var row in changed) ini.Set(row.Setting.Section, row.Setting.Key, row.Get());
            ini.Save(path);
        }
        catch (Exception ex)
        {
            AppLog.Error($"Could not save {mod.ConfigFile}", ex);
            MessageBox.Show(this, "Could not save the settings file: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        AppLog.Info($"Saved {changed.Count} setting(s) to {mod.ConfigFile} in {dir}");
        report($"{mod.Title} settings saved. {schema.AppliedMessage}", Tone.Good);
        DialogResult = DialogResult.OK;
    }

    static int IndexOf((string Value, string Text)[] choices, string? value) =>
        Array.FindIndex(choices, c => string.Equals(c.Value, value?.Trim(), StringComparison.OrdinalIgnoreCase));

    static int ParseInt(string? v) =>
        int.TryParse(v?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    static decimal ParseNumber(string? v, string fallback) =>
        decimal.TryParse(v?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
            ? n
            : decimal.TryParse(fallback, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0m;

    static bool TryHex(string? v, out uint n) =>
        uint.TryParse((v ?? "").Trim().TrimStart('#'), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n);

    static string NormalizeColor(string? v, string fallback)
    {
        if (!TryHex(v, out var n) && !TryHex(fallback, out n)) n = 0xFFFFFF;
        return (n & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);
    }

    static Color ColorFromHex(string hex)
    {
        TryHex(hex, out var n);
        return Color.FromArgb(255, (int)((n >> 16) & 255), (int)((n >> 8) & 255), (int)(n & 255));
    }
}
#endif
