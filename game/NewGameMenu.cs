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
    public CheckBox FullScreen { get; } = new() { Text = "Full screen (F11)", FocusMode = FocusModeEnum.None };
    public Button Leave { get; } = new() { Text = "Quit", CustomMinimumSize = new Vector2(0, 40) };
    private HBoxContainer extras = null!;
    private readonly GridContainer choices = new() { Columns = 2 };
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
            control.CustomMinimumSize = new Vector2(260, 34);
            grid.AddChild(control);
        }
        foreach (House h in House.All)
        {
            Mine.AddItem(h.Name);
            Theirs.AddItem(h.Name);
        }
        Row("Your house", Mine);
        Row("Opponent", Theirs);
        foreach (Difficulty d in Enum.GetValues<Difficulty>()) Level.AddItem(d.ToString());
        Row("Difficulty", Level);
        // In the order of the values.
        foreach (string s in new[] { "Whole map", "Explored map", "Fog of war" }) Sight.AddItem(s);
        Row("In view", Sight);
        Row("Map", Map);
        Row("Tech level", Tech);
        var cancel = new Button { Text = "Back (Esc)", CustomMinimumSize = new Vector2(0, 40) };
        Start.Pressed += Begin;
        cancel.Pressed += Hide;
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
        extras = Beside(Worms, FullBase);
        foreach (Control c in new Control[] { title, grid, extras, Start, Keep, old, FullScreen, Beside(cancel, Leave) }) column.AddChild(c);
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
        if (Visible) FullScreen.SetPressedNoSignal(Game!.Screen.Full); // F11 works here too
    }

    /// <summary>Opens with the choices of the running game. Without original files there is nothing to choose.</summary>
    public void Open()
    {
        choices.Visible = extras.Visible = Start.Visible = Main.HasGameData;
        title.Text = Main.HasGameData ? "New game" : "Emperor engine";
        Saved.Clear();
        foreach (string name in SavedGame.Names) Saved.AddItem(name);
        Saved.Disabled = LoadIt.Disabled = Saved.ItemCount == 0;
        if (!Main.HasGameData)
        {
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
        Level.Select((int)Game.Difficulty);
        Sight.Select((int)Game.Sight);
        FullBase.ButtonPressed = Game.FullBase;
        Worms.ButtonPressed = Game.Worms;
        Tech.Value = Game.TechLevel;
        Show();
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
        Game!.Load(maps[Map.Selected], FullBase.ButtonPressed, (int)Tech.Value, House.All[Mine.Selected], House.All[Theirs.Selected], (Difficulty)Level.Selected, (Sight)Sight.Selected, Worms.ButtonPressed);
    }
}
