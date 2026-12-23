using System.Diagnostics;

namespace CosmoteerSaveTrimmer;

public sealed class MainForm : Form
{
    private static readonly (Junk Kind, string Text)[] Kinds =
    [
        (Junk.Items, "Loose items"),
        (Junk.Scraps, $"Ship scraps (under {JunkFinder.ScrapParts} parts)"),
        (Junk.Wrecks, "Bigger wrecks"),
        (Junk.Rocks, $"Asteroid pieces (under {JunkFinder.SmallestAsteroid} tiles)"),
    ];

    private readonly MapView _map = new() { Dock = DockStyle.Fill };
    private readonly Label _title = new() { AutoSize = true, Font = new("Segoe UI Semibold", 14) };
    private readonly Label _details = Note();
    private readonly CheckBox _delete = Check("Delete this whole sector");
    private readonly CheckBox[] _clean = [.. Kinds.Select(k => Check(k.Text))];
    private readonly Button _everywhere = Button("Clean every visited sector like this");
    private readonly Button _onlyCurrent = Button("Delete every sector except the current one");
    private readonly Button _reset = Button("Undo all choices");
    private readonly Label _total = new() { AutoSize = true, Font = new("Segoe UI Semibold", 11), Margin = new(4, 16, 4, 4) };
    private readonly Button _open = Button("Open a save...");
    private readonly Button _save = Button("Save a trimmed copy");
    private readonly FlowLayoutPanel _side = new() { Dock = DockStyle.Right, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(14) };

    private SaveFile? _file;
    private bool _showing, _busy;

    public MainForm(string? path)
    {
        Text = "Cosmoteer Save Trimmer";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(1240, 760);
        MinimumSize = new(900, 640);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;

        _side.Width = 350;
        _side.Controls.AddRange([_open, _title, _details, _delete, .. _clean, _everywhere, _onlyCurrent, _reset, _total, _save]);
        Controls.Add(_map);
        Controls.Add(_side);

        _map.SelectionChanged += ShowSector;
        _map.DeleteToggled += sector => Choose(() => sector.Delete = !sector.Delete);
        _delete.Click += (_, _) => Choose(() => _map.Selected!.Delete = _delete.Checked);
        for (var i = 0; i < Kinds.Length; i++)
        {
            var (kind, box) = (Kinds[i].Kind, _clean[i]);
            box.Click += (_, _) => Choose(() => _map.Selected!.Clean ^= kind);
        }
        _everywhere.Click += (_, _) => Choose(() => Visited.ForEach(s => s.Clean = _map.Selected!.Clean));
        _onlyCurrent.Click += (_, _) => Choose(() => Visited.ForEach(s => s.Delete = s.CanDelete));
        _reset.Click += (_, _) => Choose(() => Visited.ForEach(s => (s.Delete, s.Clean) = (false, Junk.None)));
        _open.Click += (_, _) => Browse();
        _save.Click += (_, _) => Save();
        DragEnter += (_, e) => e.Effect = !_busy && Dropped(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => Open(Dropped(e)!);
        Shown += (_, _) => { if (path != null) Open(path); };
        ShowSector();
    }

    private List<Sector> Visited => _file?.Sectors.FindAll(s => s.IsVisited) ?? [];

    private static string? Dropped(DragEventArgs e) =>
        e.Data?.GetData(DataFormats.FileDrop) is string[] files ? files.FirstOrDefault(f => f.EndsWith(".savedgame", StringComparison.OrdinalIgnoreCase)) : null;

    private void Browse()
    {
        var saves = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "Cosmoteer");
        using var dialog = new OpenFileDialog { Filter = "Cosmoteer saves|*.savedgame", Title = "Choose a save" };
        if (Directory.Exists(saves))
            dialog.InitialDirectory = Directory.GetDirectories(saves).Select(d => Path.Combine(d, "Saved Games")).FirstOrDefault(Directory.Exists) ?? saves;
        if (dialog.ShowDialog(this) == DialogResult.OK) Open(dialog.FileName);
    }

    private async void Open(string path)
    {
        await Work("Reading the save...", async () =>
        {
            _file = await Task.Run(() => SaveFile.Open(path));
            Text = $"{Path.GetFileNameWithoutExtension(path)} - Cosmoteer Save Trimmer";
            _map.Show(_file.Sectors);
        });
    }

    private async void Save()
    {
        await Work("Working...", async () =>
        {
            var progress = new Progress<string>(t => _total.Text = t);
            var target = await Task.Run(() => _file!.Trim(((IProgress<string>)progress).Report));
            var show = new TaskDialogCommandLinkButton("Show it in its folder");
            var page = new TaskDialogPage
            {
                Caption = Text, Icon = TaskDialogIcon.Information, Heading = $"Saved as {Path.GetFileNameWithoutExtension(target)}",
                Text = $"{Megabytes(_file!.Size)} is now {Megabytes(new FileInfo(target).Length)}. Your original save wasn't changed.",
                Buttons = { show, TaskDialogButton.OK }, DefaultButton = TaskDialogButton.OK,
            };
            if (TaskDialog.ShowDialog(this, page) == show) Process.Start("explorer.exe", $"/select,\"{target}\"");
        });
    }

    private async Task Work(string text, Func<Task> work)
    {
        if (_busy) return;
        _busy = true;
        _side.Enabled = _map.Enabled = false;
        _total.Text = text;
        UseWaitCursor = true;
        try
        {
            await work();
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e is InvalidDataException ? e.Message : $"That didn't work: {e.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _busy = UseWaitCursor = false;
            _side.Enabled = _map.Enabled = true;
            ShowSector();
        }
    }

    private void Choose(Action change)
    {
        if (_showing) return;
        change();
        _map.Redraw();
        ShowSector();
    }

    private void ShowSector()
    {
        _showing = true;
        var sector = _map.Selected;
        _title.Text = sector?.Name ?? (_file == null ? "No save open" : "Pick a sector");
        _details.Text = sector == null ? "Open a save, or drag one onto this window." : string.Join("\n", Describe(sector));

        _delete.Visible = _reset.Visible = _everywhere.Visible = _onlyCurrent.Visible = _file != null;
        _delete.Enabled = sector?.CanDelete == true;
        _delete.Checked = sector?.Delete == true;
        for (var i = 0; i < Kinds.Length; i++)
        {
            var (kind, text) = Kinds[i];
            var found = sector?.Found.GetValueOrDefault(kind) ?? default;
            _clean[i].Visible = sector?.IsVisited == true;
            _clean[i].Enabled = found.Count > 0 && !sector!.Delete;
            _clean[i].Checked = sector != null && (sector.Clean & kind) != 0;
            _clean[i].Text = $"{text}\n{found.Count:n0}, about {Megabytes(found.Size)}";
        }
        _everywhere.Enabled = sector is { IsVisited: true };
        _onlyCurrent.Enabled = Visited.Any(s => s.CanDelete);

        var removed = Visited.Sum(s => s.Delete ? s.Size : s.Found.Where(f => (s.Clean & f.Key) != 0).Sum(f => f.Value.Size));
        _total.Text = _file == null ? "" : removed == 0 ? $"{Megabytes(_file.Size)} now" : $"{Megabytes(_file.Size)} now, about {Megabytes(Math.Max(_file.Size - removed, 0))} after";
        _save.Enabled = _file != null;
        _showing = false;
    }

    private static IEnumerable<string> Describe(Sector sector)
    {
        if (sector.Kind.Length > 0) yield return $"Type: {char.ToUpper(sector.Kind[0])}{sector.Kind[1..].Replace('_', ' ')}";
        if (sector.Tier.Length > 0) yield return $"Tier: {sector.Tier}";
        yield return sector.IsVisited ? $"Size in the save: {Megabytes(sector.Size)}" : "Not visited, so it takes no space";
        if (sector is { IsVisited: true, KeepReason: { } reason }) yield return $"{reason}, so it can't be deleted";
    }

    public static string Megabytes(long bytes) => bytes < 100_000 ? $"{bytes / 1000.0:0} KB" : $"{bytes / 1e6:0.0} MB";

    private static Label Note() => new() { AutoSize = true, MaximumSize = new(300, 0), Margin = new(4, 4, 4, 12), ForeColor = Color.FromArgb(185, 190, 200) };
    private static CheckBox Check(string text) => new() { Text = text, AutoCheck = true, AutoSize = true, Margin = new(6, 4, 4, 6) };
    private static Button Button(string text) => new() { Text = text, Width = 306, Height = 34, Margin = new(4, 6, 4, 4) };
}
