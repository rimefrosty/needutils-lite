using RimeToolsNext.Core;

namespace RimeToolsNext.UI;

/// <summary>Click it, press a key, and it records that key. Esc or Backspace clears.</summary>
internal sealed class KeyBox : TextBox
{
    Keys key = Keys.None;

    public event EventHandler? KeyChanged;

    public KeyBox()
    {
        ReadOnly = true;
        ShortcutsEnabled = false;
        BorderStyle = BorderStyle.FixedSingle;
        TextAlign = HorizontalAlignment.Center;
        BackColor = Theme.CardBack;
        ForeColor = Theme.Text;
        Cursor = Cursors.Hand;
        Width = 110;
        Text = KeyNames.Display(Keys.None);
    }

    public Keys Key
    {
        get => key;
        set
        {
            key = value;
            Text = KeyNames.Display(value);
        }
    }

    protected override bool IsInputKey(Keys keyData) => true;

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Text = "Press a key…";
#if LITE
        BackColor = Theme.SidebarActive;
#else
        BackColor = Color.FromArgb(235, 241, 255);
#endif
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Text = KeyNames.Display(key);
        BackColor = Theme.CardBack;
    }

    /// <summary>Runs before the form's own shortcuts (F5, Ctrl+S), so any key can be bound.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Tab) return base.ProcessCmdKey(ref msg, keyData);
        CaptureKey(keyData & Keys.KeyCode);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;
        CaptureKey(e.KeyCode);
    }

    void CaptureKey(Keys code)
    {
        if (code is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.None) return;

        Key = code is Keys.Escape or Keys.Back ? Keys.None : code;
        KeyChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Layout helpers shared by the main window and its pages.</summary>
internal static class Ui
{
    public static FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty };
        flow.Controls.AddRange(controls);
        return flow;
    }

    public static Label FieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        ForeColor = Theme.Muted,
        Margin = new Padding(0, 0, 12, 0),
    };
}

internal static class Dialogs
{
    public static string? Prompt(IWin32Window owner, string title, string label, string initial = "")
    {
        using var form = new Form
        {
            Text = title,
            Font = Theme.Base,
            BackColor = Theme.Surface,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16),
        };

        var box = new TextBox { Width = 300, Text = initial, Margin = new Padding(0, 6, 0, 12) };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
        Theme.Primary(ok);
        Theme.Secondary(cancel);
        cancel.Margin = Padding.Empty;

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty };
        buttons.Controls.AddRange(new Control[] { ok, cancel });

        var layout = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        layout.Controls.Add(new Label { Text = label, AutoSize = true });
        layout.Controls.Add(box);
        layout.Controls.Add(buttons);
        form.Controls.Add(layout);

        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return form.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
    }
}
