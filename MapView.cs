using System.Drawing.Drawing2D;

namespace CosmoteerSaveTrimmer;

public sealed class MapView : Control
{
    private static readonly Color Visited = Color.FromArgb(10, 212, 98), Unvisited = Color.FromArgb(127, 127, 127);
    private static readonly Color Deleted = Color.FromArgb(255, 70, 70), Cleaned = Color.FromArgb(255, 196, 60), Picked = Color.FromArgb(0, 188, 255);
    private static readonly Dictionary<string, Color> Factions = new()
    {
        ["monolith"] = Color.FromArgb(0, 196, 255), ["cabal"] = Color.FromArgb(255, 237, 102), ["imperium"] = Color.FromArgb(255, 0, 49),
        ["fringe"] = Color.FromArgb(127, 127, 127), ["io"] = Color.FromArgb(255, 127, 0),
    };
    private const float NodeRadius = 0.4f, FactionRadius = 9;

    private readonly System.Windows.Forms.Timer _pulse = new() { Interval = 50 };
    private List<Sector> _sectors = [];
    private Bitmap? _background;
    private PointF _center;
    private float _scale = 10, _fitScale = 10;
    private Point _mouseDown;
    private PointF _centerDown;
    private bool _dragging;
    private Sector? _hovered;

    public Sector? Selected { get; private set; }
    public event Action? SelectionChanged;
    public event Action<Sector>? DeleteToggled;

    public MapView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        _pulse.Tick += (_, _) => Invalidate();
        _pulse.Start();
    }

    public void Show(List<Sector> sectors)
    {
        _sectors = sectors;
        Selected = null;
        Fit();
        Select(sectors.Find(s => s.IsCurrent));
    }

    public void Select(Sector? sector)
    {
        Selected = sector;
        Redraw();
        SelectionChanged?.Invoke();
    }

    public void Redraw()
    {
        _background?.Dispose();
        _background = null;
        Invalidate();
    }

    private void Fit()
    {
        if (_sectors.Count == 0 || Width == 0 || Height == 0) return;
        float left = _sectors.Min(s => s.Location.X), right = _sectors.Max(s => s.Location.X);
        float top = _sectors.Min(s => s.Location.Y), bottom = _sectors.Max(s => s.Location.Y);
        _center = new((left + right) / 2, (top + bottom) / 2);
        _scale = _fitScale = Math.Min(Width / (right - left + 12), Height / (bottom - top + 8));
        Redraw();
    }

    private PointF ToScreen(PointF p) => new((p.X - _center.X) * _scale + Width / 2f, (p.Y - _center.Y) * _scale + Height / 2f);
    private PointF ToMap(Point p) => new((p.X - Width / 2f) / _scale + _center.X, (p.Y - Height / 2f) / _scale + _center.Y);

    private Sector? At(Point mouse)
    {
        var p = ToMap(mouse);
        var reach = Math.Max(1.2f, 14 * DeviceDpi / 96f / _scale);
        return _sectors.Select(s => (Sector: s, Distance: Math.Sqrt(Math.Pow(s.Location.X - p.X, 2) + Math.Pow(s.Location.Y - p.Y, 2))))
            .Where(s => s.Distance < reach).OrderBy(s => s.Distance).FirstOrDefault().Sector;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width == 0 || Height == 0) return;
        _background ??= DrawBackground();
        var g = e.Graphics;
        g.DrawImageUnscaled(_background, 0, 0);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var beat = (float)(Math.Sin(DateTime.Now.Millisecond / 1000.0 * Math.PI * 2) + 1) / 2;
        if (_sectors.Find(s => s.IsCurrent) is { } current) Ring(g, current, 0.8f + beat * 0.2f, Color.FromArgb(255 - (int)(beat * 38), Color.White), 0.12f);
        if (Selected is { } selected) Ring(g, selected, 1.15f, Picked, 0.1f);
        if (_hovered is { } hovered && hovered != Selected) Ring(g, hovered, 1.15f, Color.FromArgb(120, Picked), 0.08f);
    }

    private void Ring(Graphics g, Sector sector, float radius, Color color, float width)
    {
        var p = ToScreen(sector.Location);
        var r = radius * _scale;
        using var pen = new Pen(color, Math.Max(1.5f, width * _scale));
        g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2, r * 2);
    }

    private Bitmap DrawBackground()
    {
        var image = new Bitmap(Width, Height);
        using var g = Graphics.FromImage(image);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(7, 9, 18));

        var random = new Random(26);
        for (var i = 0; i < Width * Height / 2500; i++)
        {
            using var star = new SolidBrush(Color.FromArgb(random.Next(30, 170), 200, 215, 255));
            var size = (float)random.NextDouble() * 1.6f + 0.4f;
            g.FillEllipse(star, random.Next(Width), random.Next(Height), size, size);
        }

        foreach (var sector in _sectors)
            if (Factions.TryGetValue(sector.Faction, out var color)) Glow(g, ToScreen(sector.Location), FactionRadius * _scale, Color.FromArgb(26, color));

        var byId = _sectors.ToDictionary(s => s.Id);
        using (var line = new Pen(Color.FromArgb(96, 150, 150, 160), Math.Max(1, 0.14f * _scale)))
            foreach (var sector in _sectors)
                foreach (var other in sector.Connections.Where(c => c > sector.Id && byId.ContainsKey(c)))
                    g.DrawLine(line, ToScreen(sector.Location), ToScreen(byId[other].Location));

        foreach (var sector in _sectors)
        {
            var p = ToScreen(sector.Location);
            var color = !sector.IsVisited ? Unvisited : sector.Delete ? Deleted : sector.Clean != Junk.None ? Cleaned : Visited;
            var r = Math.Max(3, NodeRadius * _scale);
            if (sector.IsVisited) Glow(g, p, r * 3, Color.FromArgb(150, color));
            using var fill = new SolidBrush(color);
            g.FillEllipse(fill, p.X - r, p.Y - r, r * 2, r * 2);
            if (sector.Delete)
            {
                using var cross = new Pen(Color.White, Math.Max(1.5f, r * 0.25f));
                var c = r * 0.45f;
                g.DrawLine(cross, p.X - c, p.Y - c, p.X + c, p.Y + c);
                g.DrawLine(cross, p.X - c, p.Y + c, p.X + c, p.Y - c);
            }
        }

        var zoom = Math.Min(Math.Max(_scale / 14, 0.75f), 1.5f);
        using var name = new Font("Segoe UI Semibold", 8.5f * zoom);
        using var detail = new Font("Segoe UI", 7.5f * zoom);
        using var shadow = new SolidBrush(Color.FromArgb(200, 0, 0, 0));
        using var gray = new SolidBrush(Color.FromArgb(160, 165, 175));
        foreach (var sector in _sectors.Where(s => s.IsVisited || s == Selected || _scale > _fitScale * 1.6f))
        {
            var p = ToScreen(sector.Location);
            p.X += Math.Max(7, NodeRadius * _scale + 6);
            p.Y -= name.Height;
            g.DrawString(sector.Name, name, shadow, p.X + 1, p.Y + 1);
            g.DrawString(sector.Name, name, sector.IsVisited ? Brushes.White : gray, p);
            var text = sector.IsVisited ? MainForm.Megabytes(sector.Size) : sector.Tier.Length > 0 ? $"Tier {sector.Tier}" : "";
            g.DrawString(text, detail, shadow, p.X + 1, p.Y + name.Height + 1);
            g.DrawString(text, detail, gray, p.X, p.Y + name.Height);
        }
        return image;
    }

    private static void Glow(Graphics g, PointF p, float radius, Color color)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(p.X - radius, p.Y - radius, radius * 2, radius * 2);
        using var brush = new PathGradientBrush(path) { CenterColor = color, SurroundColors = [Color.FromArgb(0, color)] };
        g.FillPath(brush, path);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        _mouseDown = e.Location;
        _centerDown = _center;
        _dragging = false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && (_dragging || Math.Abs(e.X - _mouseDown.X) + Math.Abs(e.Y - _mouseDown.Y) > 6))
        {
            _dragging = true;
            _center = new(_centerDown.X - (e.X - _mouseDown.X) / _scale, _centerDown.Y - (e.Y - _mouseDown.Y) / _scale);
            Redraw();
            return;
        }
        var under = At(e.Location);
        if (under == _hovered) return;
        _hovered = under;
        Cursor = under != null ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragging || At(e.Location) is not { } sector) return;
        Select(sector);
        if (e.Button == MouseButtons.Right && sector.CanDelete) DeleteToggled?.Invoke(sector);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var before = ToMap(e.Location);
        _scale = Math.Min(Math.Max(_scale * (float)Math.Pow(1.2, e.Delta / 120.0), _fitScale * 0.6f), _fitScale * 8);
        var after = ToMap(e.Location);
        _center = new(_center.X + before.X - after.X, _center.Y + before.Y - after.Y);
        Redraw();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Fit();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pulse.Dispose();
            _background?.Dispose();
        }
        base.Dispose(disposing);
    }
}
