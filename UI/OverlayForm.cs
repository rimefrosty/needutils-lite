using System.Drawing.Drawing2D;
using RimeToolsNext.Core.Meter;

namespace RimeToolsNext.UI;

/// <summary>
/// Compact always-on-top damage readout: elapsed time, DPS and the top skills with share bars.
/// Drag anywhere except the buttons; it never takes focus from the game.
/// </summary>
internal sealed class OverlayForm : Form
{
    const int WsExNoActivate = 0x08000000;
    const int WsExToolWindow = 0x00000080;

    const int DefaultWidth = 300;
    const int HeaderHeight = 30;
    const int StatHeight = 42;
    const int RowHeight = 26;
    const int MaxRows = 5;
    const int Pad = 10;

    static readonly Color Background = Color.FromArgb(16, 18, 22);
    static readonly Color HeaderBackground = Color.FromArgb(24, 27, 33);
    static readonly Color BorderColor = Color.FromArgb(43, 47, 56);
    static readonly Color Divider = Color.FromArgb(36, 40, 48);
    static readonly Color TextColor = Color.FromArgb(232, 235, 241);
    static readonly Color DamageColor = Color.FromArgb(204, 210, 221);
    static readonly Color Muted = Color.FromArgb(140, 147, 163);
    static readonly Color Bar = Color.FromArgb(34, 39, 48);
    static readonly Color BarTop = Color.FromArgb(42, 48, 59);
    static readonly Color Green = Color.FromArgb(155, 227, 109);
    static readonly Color GreenDim = Color.FromArgb(112, 160, 91);
    static readonly Color Hover = Color.FromArgb(36, 40, 48);

    const TextFormatFlags LeftMid =
        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
    const TextFormatFlags RightMid =
        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;

    readonly Font titleFont = new("Segoe UI Semibold", 9.5f);
    readonly Font timeFont = new("Segoe UI", 10.5f);
    readonly Font dpsFont = new("Segoe UI Semibold", 18f);
    readonly Font dpsLabelFont = new("Segoe UI Semibold", 7.5f);
    readonly Font rowFont = new("Segoe UI", 9.2f);
    readonly Font nameFont = new("Segoe UI Semibold", 9.2f);
    readonly Font percentFont = new("Segoe UI", 8.4f);

    FightSnapshot? snapshot;
    string character = "Damage";
    bool live;
    bool collapsed;
    int hot = -1; // 1 = collapse, 2 = close
    Point dragOrigin;
    bool dragging;

    public OverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(Screen.PrimaryScreen?.WorkingArea.Left + 40 ?? 40, Screen.PrimaryScreen?.WorkingArea.Top + 40 ?? 40);
        Size = new Size(DefaultWidth, HeaderHeight + StatHeight + RowHeight + 8);
        BackColor = Background;
        Opacity = 0.97;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate | WsExToolWindow;
            return cp;
        }
    }

    public void SetData(string characterName, FightSnapshot? data, bool isLive)
    {
        character = string.IsNullOrWhiteSpace(characterName) ? "Damage" : characterName.Trim();
        snapshot = data;
        live = isLive;
        ApplyHeight();
        Invalidate();
    }

    int RowCount => Math.Max(1, Math.Min(MaxRows, snapshot?.Skills.Count ?? 0));

    void ApplyHeight()
    {
        var rows = collapsed ? 0 : RowCount;
        var height = HeaderHeight + StatHeight + (rows > 0 ? rows * RowHeight + 8 : 0);
        if (Height != height) Height = height;
    }

    Rectangle CollapseRect => new(Width - 56, 3, 24, 24);
    Rectangle CloseRect => new(Width - 30, 3, 24, 24);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        var old = Region;
        Region = new Region(Round(ClientRectangle, 10));
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Background);

        DrawHeader(g);
        DrawStats(g);
        if (!collapsed) DrawSkills(g);
        DrawBorder(g);
    }

    string Title
    {
        get
        {
            if (snapshot is not { } data || live) return character;
            return $"{character}  ·  {data.Start:HH:mm}";
        }
    }

    void DrawHeader(Graphics g)
    {
        using (var brush = new SolidBrush(HeaderBackground))
            g.FillRectangle(brush, 0, 0, Width, HeaderHeight);
        using (var pen = new Pen(Divider))
            g.DrawLine(pen, 0, HeaderHeight - 1, Width, HeaderHeight - 1);

        using (var brush = new SolidBrush(live ? Green : Muted))
            g.FillEllipse(brush, 10, HeaderHeight / 2f - 3, 6, 6);

        var titleRect = new Rectangle(24, 0, Width - 24 - 66, HeaderHeight);
        TextRenderer.DrawText(g, Title, titleFont, titleRect, TextColor, LeftMid);

        DrawHeaderButton(g, CollapseRect, 1, chevron: true);
        DrawHeaderButton(g, CloseRect, 2, chevron: false);
    }

    void DrawHeaderButton(Graphics g, Rectangle rect, int id, bool chevron)
    {
        if (hot == id)
        {
            using var brush = new SolidBrush(Hover);
            FillRounded(g, rect, 6, brush);
        }

        using var pen = new Pen(hot == id ? TextColor : Muted, 1.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        var cx = rect.Left + rect.Width / 2f;
        var cy = rect.Top + rect.Height / 2f;
        if (chevron)
        {
            var tip = collapsed ? 2f : -2f;
            var baseY = -tip;
            g.DrawLines(pen, new[]
            {
                new PointF(cx - 4, cy + baseY),
                new PointF(cx, cy + tip),
                new PointF(cx + 4, cy + baseY),
            });
        }
        else
        {
            g.DrawLine(pen, cx - 4, cy - 4, cx + 4, cy + 4);
            g.DrawLine(pen, cx + 4, cy - 4, cx - 4, cy + 4);
        }
    }

    void DrawStats(Graphics g)
    {
        var top = HeaderHeight;
        var elapsed = TimeSpan.FromSeconds(snapshot?.Seconds ?? 0);
        var timeRect = new Rectangle(Pad + 2, top, 110, StatHeight);
        TextRenderer.DrawText(g, elapsed.ToString(@"hh\:mm\:ss"), timeFont, timeRect, DamageColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var dpsText = (snapshot?.Dps ?? 0).ToString("N0");
        var dpsSize = TextRenderer.MeasureText(g, dpsText, dpsFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        var dpsRect = new Rectangle(Width - Pad - dpsSize.Width, top + (StatHeight - dpsSize.Height) / 2 - 1, dpsSize.Width + 2, dpsSize.Height + 4);
        TextRenderer.DrawText(g, dpsText, dpsFont, dpsRect, Green, TextFormatFlags.Right | TextFormatFlags.NoPadding);

        var labelRect = new Rectangle(dpsRect.Left - 34, top + 16, 30, 17);
        TextRenderer.DrawText(g, "DPS", dpsLabelFont, labelRect, GreenDim,
            TextFormatFlags.Right | TextFormatFlags.Bottom | TextFormatFlags.NoPadding);

        using var pen = new Pen(Divider);
        g.DrawLine(pen, 0, top + StatHeight, Width, top + StatHeight);
    }

    void DrawSkills(Graphics g)
    {
        var top = HeaderHeight + StatHeight + 4;
        if (snapshot == null || snapshot.Skills.Count == 0)
        {
            TextRenderer.DrawText(g, snapshot == null ? "waiting for a fight…" : "waiting for damage…", rowFont,
                new Rectangle(Pad + 2, top, Width - Pad * 2, RowHeight), Muted, LeftMid);
            return;
        }

        var total = snapshot.Total;
        var count = Math.Min(MaxRows, snapshot.Skills.Count);
        for (var i = 0; i < count; i++)
        {
            var skill = snapshot.Skills[i];
            var y = top + i * RowHeight;
            if (i % 2 == 0)
            {
                using var rowBrush = new SolidBrush(Color.FromArgb(21, 24, 30));
                g.FillRectangle(rowBrush, 0, y, Width, RowHeight);
            }

            var share = total > 0 ? Math.Clamp((double)skill.Damage / total, 0, 1) : 0;
            var barWidth = Math.Max(3, (int)Math.Round(Width * share));
            using (var brush = new SolidBrush(i == 0 ? BarTop : Bar))
                g.FillRectangle(brush, 0, y, barWidth, RowHeight);
            using (var pen = new Pen(Color.FromArgb(30, 34, 42)))
                g.DrawLine(pen, 0, y + RowHeight - 1, Width, y + RowHeight - 1);

            var percentRect = new Rectangle(Width - Pad - 44, y, 44, RowHeight);
            var damageRect = new Rectangle(percentRect.Left - 66, y, 62, RowHeight);
            var nameRect = new Rectangle(Pad + 2, y, damageRect.Left - Pad - 10, RowHeight);

            TextRenderer.DrawText(g, skill.Name, nameFont, nameRect, TextColor, LeftMid);
            TextRenderer.DrawText(g, skill.Damage.ToString("N0"), rowFont, damageRect, DamageColor, RightMid);
            TextRenderer.DrawText(g, $"{share * 100:0.0}%", percentFont, percentRect, Muted, RightMid);
        }
    }

    void DrawBorder(Graphics g)
    {
        using var pen = new Pen(BorderColor);
        using var path = Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 10);
        g.DrawPath(pen, path);
    }

    static void FillRounded(Graphics g, Rectangle rect, int radius, Brush brush)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        if (rect.Width < radius * 2)
        {
            g.FillRectangle(brush, rect);
            return;
        }
        using var path = Round(rect, radius);
        g.FillPath(brush, path);
    }

    static GraphicsPath Round(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;

        if (CloseRect.Contains(e.Location))
        {
            Close();
            return;
        }
        if (CollapseRect.Contains(e.Location))
        {
            collapsed = !collapsed;
            ApplyHeight();
            Invalidate();
            return;
        }

        dragging = true;
        dragOrigin = Cursor.Position;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging)
        {
            var now = Cursor.Position;
            Location = new Point(Location.X + now.X - dragOrigin.X, Location.Y + now.Y - dragOrigin.Y);
            dragOrigin = now;
            return;
        }

        var next = CloseRect.Contains(e.Location) ? 2 : CollapseRect.Contains(e.Location) ? 1 : -1;
        if (next == hot) return;
        hot = next;
        Cursor = hot >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        dragging = false;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hot < 0) return;
        hot = -1;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            titleFont.Dispose();
            timeFont.Dispose();
            dpsFont.Dispose();
            dpsLabelFont.Dispose();
            rowFont.Dispose();
            nameFont.Dispose();
            percentFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
