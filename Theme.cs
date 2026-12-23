using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace CosmoteerSaveTrimmer;

// .NET Framework has no dark mode of its own.
internal static class Theme
{
    public static readonly Color Back = Color.FromArgb(32, 32, 32), Fore = Color.FromArgb(240, 240, 240), Muted = Color.FromArgb(185, 190, 200);
    public static readonly Color Face = Color.FromArgb(50, 50, 50), Hover = Color.FromArgb(64, 64, 64), Down = Color.FromArgb(42, 42, 42);
    public static readonly Color Border = Color.FromArgb(155, 155, 155), Off = Color.FromArgb(70, 70, 70), OffText = Color.FromArgb(120, 120, 120);
    public static readonly Color Accent = Color.FromArgb(0, 188, 255);

    public static void Apply(Form form)
    {
        form.Font = new("Segoe UI", 9);
        form.BackColor = Back;
        form.ForeColor = Fore;
        form.HandleCreated += (_, _) =>
        {
            var on = 1;
            // The attribute was 19 before Windows 10 20H1.
            if (DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int)) != 0) DwmSetWindowAttribute(form.Handle, 19, ref on, sizeof(int));
        };
    }

    public static void DarkScrollBars(Control control) => control.HandleCreated += (_, _) => SetWindowTheme(control.Handle, "DarkMode_Explorer", null);

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, radius * 2, radius * 2, 180, 90);
        path.AddArc(r.Right - radius * 2, r.Y, radius * 2, radius * 2, 270, 90);
        path.AddArc(r.Right - radius * 2, r.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
        path.AddArc(r.X, r.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Box(Graphics g, RectangleF r, float radius, Color fill, Color border)
    {
        using var path = Rounded(r, radius);
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(border);
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string? app, string? ids);
}

internal sealed class DarkButton : Button
{
    private bool _over, _down;

    protected override void OnMouseEnter(EventArgs e) { _over = true; base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _over = _down = false; base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Back);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var focused = Focused && ShowFocusCues;
        var fill = !Enabled ? Theme.Back : _down ? Theme.Down : _over ? Theme.Hover : Theme.Face;
        Theme.Box(e.Graphics, new(0.5f, 0.5f, Width - 2, Height - 2), 4, fill, !Enabled ? Theme.Off : focused ? Theme.Accent : Theme.Border);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? Theme.Fore : Theme.OffText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

internal sealed class DarkCheckBox : CheckBox
{
    private int Side => Font.Height;

    public override Size GetPreferredSize(Size proposed)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix);
        return new(Side + 6 + text.Width, Math.Max(Side, text.Height) + 4);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new RectangleF(0.5f, (Height - Side) / 2 + 0.5f, Side - 1, Side - 1);
        var focused = Focused && ShowFocusCues;
        Theme.Box(g, box, 3, !Checked ? Theme.Back : Enabled ? Theme.Accent : Theme.Off, focused ? Theme.Fore : !Enabled ? Theme.Off : Checked ? Theme.Accent : Theme.Border);
        if (Checked)
        {
            using var pen = new Pen(Theme.Back, Side / 8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, [At(0.24f, 0.52f), At(0.43f, 0.71f), At(0.77f, 0.31f)]);
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Side + 4, 0, Width - Side - 4, Height), Enabled ? Theme.Fore : Theme.OffText,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        PointF At(float x, float y) => new(box.X + box.Width * x, box.Y + box.Height * y);
    }
}

internal sealed class DarkMessage : Form
{
    // Returns whether the extra button was chosen.
    public static bool Show(Form owner, string heading, string text, string? extra = null)
    {
        using var message = new DarkMessage(owner.Text, heading, text, extra);
        return message.ShowDialog(owner) == DialogResult.Yes;
    }

    private DarkMessage(string title, string heading, string text, string? extra)
    {
        SuspendLayout();
        Theme.Apply(this);
        Text = title;
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var ok = new DarkButton { Text = "OK", Width = 90, Height = 32, DialogResult = DialogResult.OK };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = new(0, 16, 0, 0) };
        buttons.Controls.Add(ok);
        if (extra != null) buttons.Controls.Add(new DarkButton { Text = extra, Width = 170, Height = 32, DialogResult = DialogResult.Yes });
        var rows = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new(16) };
        rows.Controls.Add(new Label { Text = heading, AutoSize = true, UseMnemonic = false, MaximumSize = new(440, 0), Font = new("Segoe UI Semibold", 12), Margin = new(3, 0, 3, 8) });
        rows.Controls.Add(new Label { Text = text, AutoSize = true, UseMnemonic = false, MaximumSize = new(440, 0) });
        rows.Controls.Add(buttons);
        Controls.Add(rows);
        AcceptButton = CancelButton = ok;
        ActiveControl = ok;
        ResumeLayout(false);
        PerformLayout();
    }
}
