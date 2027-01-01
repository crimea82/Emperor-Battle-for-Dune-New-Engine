using System.Text.RegularExpressions;
using Emperor.Assets;
using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>Chooses houses, map and rules for a game on an original map; also full screen and the way out. The game stands still while it is open.</summary>
public partial class NewGameMenu : CenterContainer
{
    public OptionButton Mine { get; } = new();
    public OptionButton Theirs { get; } = new();
    /// <summary>For the third player and on: nobody, an enemy or an ally of each house.</summary>
    public IReadOnlyList<OptionButton> More { get; } = Enumerable.Range(0, 6).Select(_ => new OptionButton { CustomMinimumSize = new Vector2(215, 34) }).ToList();
    /// <summary>The computer players get as many, by chance.</summary>
    public IReadOnlyList<OptionButton> Minor { get; } = Enumerable.Range(0, MinorHouse.Most).Select(_ => new OptionButton()).ToList();
    public CheckBox Allied { get; } = new() { Text = "Enemies are allied" };
    public OptionButton Map { get; } = new();
    public OptionButton Level { get; } = new();
    public OptionButton Sight { get; } = new();
    public CheckBox Worms { get; } = new() { Text = "Sandworms" };
    public CheckBox FullBase { get; } = new() { Text = "Start with a whole base" };
    public SpinBox Tech { get; } = new() { MinValue = 1, MaxValue = World.MaxTechLevel, Value = World.MaxTechLevel };
    public OptionButton Saved { get; } = new() { CustomMinimumSize = new Vector2(420, 40), ClipText = true };
    public Button LoadIt { get; } = new() { Text = "Load", CustomMinimumSize = new Vector2(90, 40) };
    public Button Keep { get; } = new() { Text = "Save this game", CustomMinimumSize = new Vector2(0, 40) };
    public Button Start { get; } = new() { Text = "Start", CustomMinimumSize = new Vector2(0, 40) };
    public Button Campaign { get; } = new() { Text = "Campaign", CustomMinimumSize = new Vector2(0, 40) };
    public CheckBox FullScreen { get; } = new() { Text = "Full screen (F11)", FocusMode = FocusModeEnum.None };
    public CheckBox Keys { get; } = new() { Text = "List of keys (F1)", FocusMode = FocusModeEnum.None };
    public CheckBox Subtitles { get; } = new() { Text = "Subtitles (F2)", FocusMode = FocusModeEnum.None };
    /// <summary>To the import, as long as something is missing.</summary>
    public Button Files { get; } = new() { Text = "Original game files…", CustomMinimumSize = new Vector2(0, 40) };
    public Button Leave { get; } = new() { Text = "Quit", CustomMinimumSize = new Vector2(0, 40) };
    private HBoxContainer extras = null!;
    private GridContainer more = null!;
    private Label others = null!;
    private readonly GridContainer choices = new() { Columns = 4 };
    private readonly Label title = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<string> maps = new();

    public Main? Game { get; set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        GridContainer grid = choices;
        grid.AddThemeConstantOverride("h_separation", 16);
        grid.AddThemeConstantOverride("v_separation", 10);
        void Row(string text, Control control)
        {
            grid.AddChild(new Label { Text = text });
            control.CustomMinimumSize = new Vector2(230, 34);
            grid.AddChild(control);
        }
        foreach (House h in House.All)
        {
            Mine.AddItem(h.Name);
            Theirs.AddItem(h.Name);
        }
        Row("Your house", Mine);
        Row("Opponent", Theirs);
        foreach (var (choice, text) in Minor.Zip(new[] { "Minor house", "Another one" }))
        {
            choice.AddItem("None");
            foreach (MinorHouse m in MinorHouse.All) choice.AddItem(m.Name);
            choice.ItemSelected += _ => Differ();
            Row(text, choice);
        }
        others = new Label { Text = "More players" };
        more = new GridContainer { Columns = 3 };
        foreach (OptionButton other in More)
        {
            other.AddItem("Nobody");
            foreach (string side in new[] { "", " (ally)" })
                foreach (House h in House.All) other.AddItem(h.Name + side);
            more.AddChild(other);
        }
        Map.ItemSelected += _ => MakeRoom();
        foreach (Difficulty d in Enum.GetValues<Difficulty>()) Level.AddItem(d.ToString());
        Row("Difficulty", Level);
        // In the order of the values.
        foreach (string s in new[] { "Whole map", "Explored map", "Fog of war" }) Sight.AddItem(s);
        Row("In view", Sight);
        Row("Map", Map);
        Row("Tech level", Tech);
        var cancel = new Button { Text = "Back (Esc)", CustomMinimumSize = new Vector2(0, 40) };
        Start.Pressed += Begin;
        Campaign.Pressed += () =>
        {
            Hide();
            Game!.Campaign.Open();
        };
        cancel.Pressed += Hide;
        Files.Pressed += () =>
        {
            Hide();
            Game!.Import.Open();
        };
        Keep.Pressed += () =>
        {
            if (Game!.Save()) Hide();
            else title.Text = Game.Notice;
        };
        LoadIt.Pressed += () =>
        {
            if (Saved.Selected < 0) return;
            Hide();
            Game!.LoadSaved(Saved.GetItemText(Saved.Selected));
        };
        var old = new HBoxContainer();
        Saved.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        old.AddChild(Saved);
        old.AddChild(LoadIt);
        FullScreen.Pressed += () => Game!.Screen.Toggle();
        Keys.Pressed += () => Game!.Screen.ToggleHelp();
        Subtitles.Pressed += () => Game!.Screen.ToggleSubtitles();
        Leave.Pressed += () => GetTree().Quit();
        title.AddThemeFontSizeOverride("font_size", 26);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 14);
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
        extras = Beside(Worms, FullBase, Allied);
        foreach (Control c in new Control[] { title, grid, others, more, extras, Beside(Start, Campaign), Keep, old, Beside(FullScreen, Keys, Subtitles), Beside(cancel, Files, Leave) }) column.AddChild(c);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 20);
        margin.AddChild(column);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.13f, 0.10f, 0.09f, 0.96f) });
        panel.AddChild(margin);
        AddChild(panel);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        // The keys work here too.
        FullScreen.SetPressedNoSignal(Game!.Screen.Full);
        Keys.SetPressedNoSignal(Game.Screen.ShowsHelp);
        Subtitles.SetPressedNoSignal(Game.Screen.Subtitles);
    }

    /// <summary>Opens with the choices of the running game. Without original files there is nothing to choose.</summary>
    public void Open()
    {
        choices.Visible = extras.Visible = Start.Visible = Main.HasGameData;
        Campaign.Visible = Main.HasCampaign;
        Files.Visible = Enumerable.Range(1, 4).Any(n => !DiscImport.Has(Main.GameData, n));
        title.Text = Main.HasGameData ? "New game" : "Emperor engine";
        Saved.Clear();
        foreach (string name in SavedGame.Names) Saved.AddItem(name);
        Saved.Disabled = LoadIt.Disabled = Saved.ItemCount == 0;
        if (!Main.HasGameData)
        {
            others.Visible = more.Visible = false;
            Show();
            return;
        }
        if (maps.Count == 0)
            foreach (var (id, folder) in OriginalSkirmish.Maps(Main.GameData))
            {
                maps.Add(id);
                Map.AddItem(NameOf(id, Path.GetFileName(folder)));
            }
        Mine.Select(IndexOf(Game!.Houses[Scenario.Human]));
        Theirs.Select(IndexOf(Game.Houses[Scenario.Enemy]));
        Map.Select(Math.Max(0, maps.IndexOf(Game.MapId)));
        MakeRoom();
        for (int i = 0; i < More.Count; i++)
            More[i].Select(i + 2 >= Game.Houses.Count ? 0 : 1 + IndexOf(Game.Houses[i + 2]) + (Game.Teams[i + 2] == 0 ? House.All.Count : 0));
        for (int i = 0; i < Minor.Count; i++) Minor[i].Select(i < Game.Minors[0].Count ? 1 + MinorHouse.All.ToList().IndexOf(Game.Minors[0][i]) : 0);
        Differ();
        Allied.ButtonPressed = Game.Teams.Count(t => t == 1) > 1;
        Level.Select((int)Game.Difficulty);
        Sight.Select((int)Game.Sight);
        FullBase.ButtonPressed = Game.FullBase;
        Worms.ButtonPressed = Game.Worms;
        Tech.Value = Game.TechLevel;
        Show();
    }

    /// <summary>Nobody can have the same one twice.</summary>
    private void Differ()
    {
        for (int i = 0; i < Minor.Count; i++)
            for (int item = 1; item <= MinorHouse.All.Count; item++) Minor[i].SetItemDisabled(item, Minor.Where((m, other) => other != i && m.Selected == item).Any());
    }

    private readonly Dictionary<string, int> rooms = new();

    /// <summary>Offers as many players as the map has places for.</summary>
    private void MakeRoom()
    {
        string map = maps[Map.Selected];
        if (!rooms.TryGetValue(map, out int room)) rooms[map] = room = OriginalSkirmish.Room(Main.GameData, map);
        for (int i = 0; i < More.Count; i++)
        {
            More[i].Visible = i + 2 < room;
            if (!More[i].Visible) More[i].Select(0);
        }
        Allied.Disabled = room < 3;
        others.Visible = more.Visible = room > 2;
    }

    /// <summary>"#M11 JF Ruins of Calea Berm S 2-4 LOD2" becomes "M11  Ruins of Calea Berm": the rest are the makers' notes.</summary>
    public static string NameOf(string id, string folder)
    {
        string name = Regex.Replace(folder.Replace('_', ' '), @"^#\S+\s*((GM|JF)\b\s*)?", "");
        name = Regex.Replace(name, @"\s*(\bS\b)?\s*(\d(-\d)?p?)?\s*(LOD\d)?$", "", RegexOptions.IgnoreCase).Trim();
        return name.Length == 0 ? id : $"{id}  {char.ToUpper(name[0])}{name[1..]}";
    }

    private static int IndexOf(House house) => House.All.ToList().IndexOf(house);

    private void Begin()
    {
        Hide();
        List<MinorHouse> minor = Minor.Where(m => m.Selected > 0).Select(m => MinorHouse.All[m.Selected - 1]).ToList();
        var others = new List<Seat> { new(House.All[Theirs.Selected], 1, MinorHouse.Draw(minor.Count)) };
        foreach (int choice in More.Select(m => m.Selected).Where(s => s > 0))
        {
            bool ally = choice > House.All.Count;
            others.Add(new(House.All[(choice - 1) % House.All.Count], ally ? 0 : Allied.ButtonPressed ? 1 : others.Count + 1, MinorHouse.Draw(minor.Count)));
        }
        Game!.Load(maps[Map.Selected], FullBase.ButtonPressed, (int)Tech.Value, House.All[Mine.Selected], null, (Difficulty)Level.Selected, (Sight)Sight.Selected, Worms.ButtonPressed, others, minor);
    }
}
