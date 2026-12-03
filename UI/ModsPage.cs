#if LITE
using RimeToolsNext.Core;

namespace RimeToolsNext.UI;

/// <summary>Client mods: install, update or remove the NEED RO add-ons, with what each one does and how to use it.</summary>
internal sealed class ModsPage : FlexPage
{
    sealed class ModView
    {
        public required ClientMod Mod { get; init; }
        public required Label State { get; init; }
        public required Button Install { get; init; }
        public required Button Remove { get; init; }
        public required Button Edit { get; init; }
    }

    readonly Action<string, Tone> report;
    readonly Label lblFolder = new() { AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 4) };
    readonly Label lblClient = new() { AutoSize = true, MaximumSize = new Size(620, 0), Margin = new Padding(0, 0, 0, 4) };
    readonly Button btnDeleteLogs = new() { Text = "Delete add-on logs", AutoSize = true };
    readonly List<ModView> views = new();

    public ModsPage(Action<string, Tone> report, Action openSettings)
        : base("Client mods", "Add-ons that load into the NEED RO game client. Close the game before installing, removing, or deleting logs.", 640, 500)
    {
        this.report = report;

        var cards = new ReflowGrid(560) { Dock = DockStyle.Top };

        var folder = new Card("Game folder", "The add-ons are copied here. The folder is shared with the Startup page and is set in Settings.");
        var btnSettings = new Button { Text = "Change in Settings", AutoSize = true };
        Theme.Secondary(btnSettings);
        btnSettings.Click += (_, _) => openSettings();
        Theme.Secondary(btnDeleteLogs);
        btnDeleteLogs.Click += (_, _) => DeleteAddonLogs();
        folder.AddFull(lblFolder);
        folder.AddFull(lblClient);
        folder.AddFull(lblFolder);
        folder.AddFull(lblClient);
        var folderButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = Padding.Empty,
        };
        folderButtons.Controls.Add(btnSettings);
        folderButtons.Controls.Add(btnDeleteLogs);
        folder.AddFull(folderButtons);

        cards.Add(folder);

        foreach (var mod in ClientMods.All) cards.Add(BuildModCard(mod));

        var note = new Card("Good to know");
        note.AddFull(Theme.MutedLabel(
            "These add-ons run inside the game client, so check that your server allows client add-ons. " +
            "They are built for one NEED client build. If the game ever fails to start after an update, " +
            "press Remove on the add-ons here and start the game again.\n\n" +
            "Installing replaces an older copy of the same add-on (the old one is kept as a .bak file). " +
            "Your settings files are never overwritten.", 620));
        cards.Add(note);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
        scroller.Controls.Add(cards);
        Body.Controls.Add(scroller);

        VisibleChanged += (_, _) => { if (Visible) RefreshAll(); };
    }

    Card BuildModCard(ClientMod mod)
    {
        var card = new Card(mod.Title, mod.Summary);

        var state = new Label { AutoSize = true, Font = Theme.Bold, Margin = new Padding(0, 0, 0, 6) };
        card.AddFull(state);

        card.AddFull(SubHeading("What it does"));
        card.AddFull(Theme.MutedLabel(Bullets(mod.WhatItDoes), 620));

        card.AddFull(SubHeading("How to use"));
        card.AddFull(Theme.MutedLabel(string.Join("\n", mod.HowToUse), 620));

        var install = new Button { Text = "Install", AutoSize = true };
        var remove = new Button { Text = "Remove", AutoSize = true };
        var edit = new Button { Text = "Edit settings", AutoSize = true };
        Theme.Primary(install);
        Theme.Secondary(remove);
        Theme.Secondary(edit);

        var row = Ui.Flow(install, remove, edit);
        row.Margin = new Padding(0, 8, 0, 0);
        card.AddFull(row);

        var view = new ModView { Mod = mod, State = state, Install = install, Remove = remove, Edit = edit };
        views.Add(view);

        install.Click += (_, _) => Run(() => ClientMods.Install(GameLaunch.GameDir, mod), $"{mod.Title} installed. Start the game to use it.");
        remove.Click += (_, _) => Run(() => ClientMods.Remove(GameLaunch.GameDir, mod), $"{mod.Title} removed.");
        edit.Click += (_, _) => EditSettings(mod);
        return card;
    }

    /// <summary>Opens the settings window for the add-on. Falls back to the plain text editor for an add-on with no options listed.</summary>
    void EditSettings(ClientMod mod)
    {
        var dir = GameLaunch.GameDir;
        var schema = ModSettings.For(mod);
        if (schema == null)
        {
            var error = ClientMods.OpenConfig(dir, mod);
            if (error != null) report(error, Tone.Bad);
            return;
        }

        IniFile ini;
        try
        {
            ini = IniFile.Load(Path.Combine(dir, mod.ConfigFile));
        }
        catch (Exception ex)
        {
            AppLog.Error($"Could not read {mod.ConfigFile}", ex);
            report("Could not read the settings file: " + ex.Message, Tone.Bad);
            return;
        }

        using var dialog = new ModSettingsDialog(mod, dir, ini, schema, report);
        dialog.ShowDialog(FindForm());
    }

    void DeleteAddonLogs()
    {
        var dir = GameLaunch.GameDir;
        var problem = ClientMods.CheckGameDir(dir);
        if (problem != null)
        {
            report(problem, Tone.Bad);
            return;
        }

        if (ClientMods.GameRunning())
        {
            report("Close NEED before deleting add-on logs.", Tone.Bad);
            return;
        }

        var logs = ClientMods.ExistingAddonLogs(dir);
        if (logs.Length == 0)
        {
            report("No add-on log files were found in the game folder.", Tone.Info);
            return;
        }

        var answer = MessageBox.Show(
            FindForm(),
            "Delete these add-on log files?\n\n" + string.Join("\n", logs.Select(name => "•  " + name)) + "\n\nThis cannot be undone.",
            "Delete add-on logs", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer != DialogResult.Yes) return;

        var result = ClientMods.DeleteAddonLogs(dir);
        if (result.ErrorMessage != null)
        {
            report(result.ErrorMessage, Tone.Bad);
        }
        else if (result.FailedFiles.Count > 0)
        {
            var failures = string.Join(", ", result.FailedFiles);
            report($"Deleted {result.DeletedCount} log file(s). Could not delete: {failures}", Tone.Bad);
        }
        else
        {
            report($"Deleted {result.DeletedCount} add-on log file(s).", Tone.Good);
        }

        RefreshAll();
    }

    static Label SubHeading(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Theme.Bold,
        ForeColor = Theme.Text,
        Margin = new Padding(0, 6, 0, 2),
    };

    static string Bullets(IEnumerable<string> lines) => string.Join("\n", lines.Select(line => "•  " + line));

    void Run(Func<string?> action, string success)
    {
        var dir = GameLaunch.GameDir;
        if (ClientMods.ClientMatches(dir) == false)
        {
            var answer = MessageBox.Show(
                FindForm(),
                "Your NEEDClient.exe is not the build these add-ons were made for. They may not work, " +
                "and a wrong add-on can stop the game from starting (Remove puts things back).\n\nInstall anyway?",
                "Different game build", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return;
        }

        var error = action();
        if (error != null) report(error, Tone.Bad);
        else report(success, Tone.Good);
        RefreshAll();
    }

    void RefreshAll()
    {
        var dir = GameLaunch.GameDir;
        var problem = ClientMods.CheckGameDir(dir);
        var usable = problem == null;

        lblFolder.Text = string.IsNullOrWhiteSpace(dir) ? "Not set" : dir;
        btnDeleteLogs.Enabled = usable;

        if (!usable)
        {
            lblClient.Text = problem!;
            lblClient.ForeColor = Theme.Warn;
        }
        else
        {
            switch (ClientMods.ClientMatches(dir))
            {
                case true:
                    lblClient.Text = "Game build: matches the one these add-ons were made for.";
                    lblClient.ForeColor = Theme.Good;
                    break;
                case false:
                    lblClient.Text = "Game build: different from the one these add-ons were made for. They may not work.";
                    lblClient.ForeColor = Theme.Warn;
                    break;
                default:
                    lblClient.Text = "";
                    break;
            }
        }

        foreach (var view in views)
        {
            var state = usable ? ClientMods.GetState(dir, view.Mod) : ModState.NotInstalled;
            (view.State.Text, view.State.ForeColor) = state switch
            {
                ModState.Installed => ("Installed", Theme.Good),
                ModState.Outdated => ("Installed, an update is available", Theme.Warn),
                ModState.Incomplete => ("Partly installed. Press Install to finish.", Theme.Warn),
                ModState.NotBundled => ("Not included in this build", Theme.Bad),
                _ => ("Not installed", Theme.Muted),
            };

            view.Install.Text = state is ModState.Installed ? "Reinstall" : state is ModState.Outdated ? "Update" : "Install";
            view.Install.Enabled = usable && state != ModState.NotBundled;
            view.Remove.Enabled = usable && state is ModState.Installed or ModState.Outdated or ModState.Incomplete;
            view.Edit.Enabled = usable && File.Exists(Path.Combine(dir, view.Mod.ConfigFile));
        }
    }
}
#endif
