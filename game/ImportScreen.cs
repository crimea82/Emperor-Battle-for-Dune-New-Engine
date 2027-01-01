using Emperor.Assets;
using Godot;

namespace Emperor.Game;

/// <summary>Brings the original's files in from the player's own discs. Opens by itself as long as there are none; the game stands still while it is open.</summary>
public partial class ImportScreen : CenterContainer
{
    private static readonly string[] Contents =
    [
        "maps, models, sounds and the campaign (needed)", "voices and music of the Atreides", "voices and music of the Harkonnen", "voices and music of the Ordos",
    ];

    public Main? Game { get; set; }
    /// <summary>Where the files go; the self-test has another folder.</summary>
    public string Target { get; set; } = Main.GameData;
    public Button Choose { get; } = new() { Text = "Choose disc images…", CustomMinimumSize = new Vector2(0, 40) };
    public Button Look { get; } = new() { Text = "Look in my drives", CustomMinimumSize = new Vector2(0, 40) };
    public Button Import { get; } = new() { Text = "Import", CustomMinimumSize = new Vector2(0, 44) };
    public Button Leave { get; } = new() { CustomMinimumSize = new Vector2(0, 40) };
    public Button Quit { get; } = new() { Text = "Quit", CustomMinimumSize = new Vector2(0, 40) };
    public Label State { get; } = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(680, 50) };
    private readonly Label title = new() { Text = "Your copy of Emperor: Battle for Dune", HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<Label> rows = new();
    private readonly ProgressBar bar = new() { MaxValue = 1, Step = 0.001, CustomMinimumSize = new Vector2(0, 26) };
    private readonly FileDialog dialog = new()
    {
        Access = FileDialog.AccessEnum.Filesystem, FileMode = FileDialog.FileModeEnum.OpenFiles, UseNativeDialog = true, Title = "Choose the images of your discs",
        Filters = [string.Join(", ", GameDisc.ImageTypes.Select(t => "*" + t)) + ";Disc images"],
    };

    /// <summary>What was found so far, by the number of the disc.</summary>
    public SortedDictionary<int, GameDisc> Found { get; } = new();
    private Task<IReadOnlyList<GameDisc>>? search;
    private Task? import;
    private CancellationTokenSource? stop;
    private double done; // 0 to 1, set by the task
    private bool asked; // whether the player waits for the answer of the search
    public bool Busy => search != null || import != null;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        title.AddThemeFontSizeOverride("font_size", 26);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        column.AddChild(title);
        column.AddChild(new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(680, 0),
            Text = "This engine comes without the original game's files and takes them from your own discs, once. Choose the images of the discs (.iso, .bin, .img or .mdf; one is enough if they are in the same folder), drop them on this window, or put the first disc into a drive.",
        });
        foreach (string _ in Contents)
        {
            var row = new Label();
            rows.Add(row);
            column.AddChild(row);
        }
        HBoxContainer Beside(params Control[] parts)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            foreach (Control c in parts)
            {
                c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(c);
            }
            return row;
        }
        foreach (Control c in new Control[] { Beside(Choose, Look), Import, bar, State, Beside(Leave, Quit) }) column.AddChild(c);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 20);
        margin.AddChild(column);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.13f, 0.10f, 0.09f, 0.96f) });
        panel.AddChild(margin);
        AddChild(panel);
        if (OS.GetSystemDir(OS.SystemDir.Downloads) is { Length: > 0 } downloads && Directory.Exists(downloads)) dialog.CurrentDir = downloads;
        AddChild(dialog);
        dialog.FilesSelected += files => Search(files, true);
        Choose.Pressed += () => dialog.PopupCenteredRatio(0.8f);
        Look.Pressed += () => Search(null, true);
        Import.Pressed += Begin;
        Leave.Pressed += Back;
        Quit.Pressed += () => GetTree().Quit();
        GetWindow().FilesDropped += Dropped;
        Visible = false;
    }

    public override void _ExitTree()
    {
        stop?.Cancel();
        GetWindow().FilesDropped -= Dropped;
    }

    private void Dropped(string[] files)
    {
        if (Visible) Search(files, true);
    }

    public void Open()
    {
        State.Text = "";
        Show();
        if (!Busy) Search(null, false);
    }

    /// <summary>Stops an import; otherwise closes the screen.</summary>
    public void Back()
    {
        if (import != null) stop!.Cancel();
        else Hide();
    }

    /// <summary>Looks beside the game, as a slow drive would stop everything.</summary>
    /// <param name="places">Files and folders; the drives for discs when left out.</param>
    public void Search(IReadOnlyList<string>? places, bool asked)
    {
        if (Busy) return;
        this.asked = asked;
        State.Text = asked ? "Looking…" : "";
        search = Task.Run(() => GameDisc.FindAll(places ?? Drives()));
    }

    private static List<string> Drives()
    {
        try { return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.CDRom && d.IsReady).Select(d => d.RootDirectory.FullName).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private void Begin()
    {
        if (Busy || Import.Disabled) return;
        State.Text = "";
        done = 0;
        stop = new CancellationTokenSource();
        List<GameDisc> discs = Found.Values.ToList();
        string target = Target;
        CancellationToken token = stop.Token;
        import = Task.Run(() =>
        {
            if (!DiscImport.Has(target, 1))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                long free = new DriveInfo(Path.GetDirectoryName(target)!).AvailableFreeSpace;
                if (free < DiscImport.SpaceNeeded) throw new IOException($"There is not enough room: this needs about {DiscImport.SpaceNeeded / 1e9:F1} GB, and {free / 1e9:F1} GB are free.");
            }
            DiscImport.Run(discs, target, part => Volatile.Write(ref done, part), token);
        }, token);
    }

    public override void _Process(double delta)
    {
        if (search is { IsCompleted: true })
        {
            var found = search.IsCompletedSuccessfully ? search.Result : [];
            search = null;
            foreach (GameDisc disc in found) Found.TryAdd(disc.Number, disc);
            State.Text = found.Count > 0 || !asked ? "" : "None of the game's discs was found there. Only images of the original four CDs, or the CDs themselves, can be used.";
        }
        if (import is { IsCompleted: true }) Finish();
        if (!Visible) return;
        bool first = DiscImport.Has(Target, 1);
        for (int i = 0; i < rows.Count; i++)
        {
            int number = i + 1;
            bool there = import == null && DiscImport.Has(Target, number), found = Found.ContainsKey(number);
            rows[i].Text = $"Disc {number}: {Contents[i]} – {(there ? "imported" : found ? "found" : "not found yet")}";
            rows[i].Modulate = there || found ? new Color(0.6f, 0.95f, 0.6f) : number == 1 ? Colors.White : new Color(0.75f, 0.75f, 0.75f);
        }
        if (import == null) Import.Disabled = Busy || !(first || Found.ContainsKey(1)) || Found.Keys.All(n => DiscImport.Has(Target, n));
        else Import.Disabled = true;
        Choose.Disabled = Look.Disabled = Busy;
        bar.Visible = import != null;
        bar.Value = Volatile.Read(ref done);
        Leave.Text = import != null ? "Stop" : first ? "Back (Esc)" : "Play the small test map (Esc)";
    }

    private void Finish()
    {
        Task task = import!;
        import = null;
        if (task.IsCompletedSuccessfully)
        {
            State.Text = "Everything is there.";
            Game!.FilesArrived(Target);
            return;
        }
        Exception? why = task.Exception?.GetBaseException();
        State.Text = task.IsCanceled || why is OperationCanceledException ? "Stopped." : $"That did not work. {why?.Message}";
        if (why != null && why is not (IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)) GD.PushWarning(why.ToString());
    }
}
