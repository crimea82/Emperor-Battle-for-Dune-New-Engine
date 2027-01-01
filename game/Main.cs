using Emperor.Assets;
using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>
/// Runs the simulation at a fixed rate, draws it, and turns input into commands.
/// Game state is only ever changed by passing commands to World.Step.
/// </summary>
public partial class Main : Node3D
{
    public const string BuiltIn = "builtin";
    private const double TickSeconds = 1.0 / OriginalRules.TicksPerSecond;
    private const int SpiceInterval = 10; // ticks between updates of the drawn spice
    private const int MaxTicksPerFrame = 50; // slow down rather than spiral when the machine cannot keep up
    private const float ClickPixels = 6f;

    private readonly Dictionary<int, EntityView> views = new();
    private readonly Dictionary<int, WormView> worms = new();
    public IReadOnlyDictionary<int, WormView> WormViews => worms;
    private readonly Dictionary<int, ShotView> shots = new();
    private readonly List<ShotView> spent = new();
    /// <summary>Shots in the air, for tests.</summary>
    public IEnumerable<ShotView> Shots => shots.Values;
    public int FlashCount { get; private set; }
    public int ExplosionCount { get; private set; }
    private readonly SortedSet<int> selection = new();
    private readonly List<Command> commands = new();
    private readonly CameraRig rig = new();
    private readonly Overlay overlay = new();
    private readonly Node3D scene = new();
    private MapView mapView = null!;
    private Godot.Environment surroundings = null!;
    private DirectionalLight3D sun = null!;
    private double pending;
    private Vector2? dragStart;
    private Vector2 mouse;
    private Cell? wallFrom; // the first end of a stretch of wall
    private int placingYard; // id of the yard whose finished building follows the mouse, 0 = none
    private readonly PlacementView outline = new();

    public World World { get; private set; } = null!;
    public HeightField Heights { get; private set; } = null!;
    /// <summary>Id of an original map such as "M8", or <see cref="BuiltIn"/>.</summary>
    public string MapId { get; private set; } = BuiltIn;
    /// <summary>Original maps: start with a whole base instead of a construction yard.</summary>
    public bool FullBase { get; private set; }
    /// <summary>Original maps: limits what both sides can build, 1 to 8.</summary>
    public int TechLevel { get; private set; } = World.MaxTechLevel;
    /// <summary>Original maps: the person's level; the computer gets the opposite.</summary>
    public Difficulty Difficulty { get; private set; } = Difficulty.Normal;
    /// <summary>Original maps: what the player gets to see.</summary>
    public Sight Sight { get; private set; } = Sight.All;
    /// <summary>Whether sandworms come on their own.</summary>
    public bool Worms { get; private set; }
    /// <summary>Original maps: who plays, by player number.</summary>
    /// <summary>Of each player; whoever has 0 is on the person's side.</summary>
    public IReadOnlyList<int> Teams { get; private set; } = [0, 1];
    public IReadOnlyList<House> Houses { get; private set; } = [House.Atreides, House.Harkonnen];
    public NewGameMenu Menu { get; } = new();
    public CampaignScreen Campaign { get; } = new();
    public ImportScreen Import { get; } = new();
    public MissionPanel Mission { get; } = new();
    public bool InMenu => Menu.Visible || Campaign.Visible || Import.Visible;
    /// <summary>The mission of the campaign that is being played.</summary>
    public MissionOffer? Playing { get; private set; }
    public static bool HasCampaign => HasGameData && OriginalMission.Available(GameData);
    public ScreenMode Screen { get; private set; } = null!;
    /// <summary>The building waiting for a place under the mouse.</summary>
    public BuildingType? Placing => World.Buildings.FirstOrDefault(b => b.Id == placingYard)?.Ready;
    private ModelLibrary? models;
    public ModelLibrary? Models => models;
    public MapView MapView => mapView;
    /// <summary>The minor houses on each player's side.</summary>
    public IReadOnlyList<IReadOnlyList<MinorHouse>> Minors { get; private set; } = [[], []];

    public void Issue(Command command) => commands.Add(command);
    /// <summary>The unit that last fell over, still in the scene for a moment.</summary>
    public EntityView? Fallen { get; private set; }
    /// <summary>The extracted original game files; they are optional and never part of the repository.</summary>
    /// <remarks>An installed game has them next to the program, a checkout in the project folder; --gamedata= names another place.</remarks>
    public static string GameData { get; } = Path.GetFullPath(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--gamedata="))?["--gamedata=".Length..] ?? Path.Combine(
        OS.HasFeature("template") ? Path.GetDirectoryName(OS.GetExecutablePath())! : Path.Combine(ProjectSettings.GlobalizePath("res://"), ".."), "gamedata", "extracted"));
    public static bool HasGameData => File.Exists(Path.Combine(GameData, "MODEL0001", "Rules.txt")) && Directory.Exists(Path.Combine(GameData, "MAPS0001"));
    /// <summary>All the others, allies too.</summary>
    public IReadOnlyList<ComputerPlayer> Opponents { get; private set; } = [];
    public ComputerPlayer Opponent => Opponents[0];
    /// <summary>Off only in the self-test, to try the controls in peace.</summary>
    public bool OpponentActive { get; set; } = true;
    public Camera3D Camera => rig.Camera;
    public CameraRig Rig => rig;
    public Overlay Overlay => overlay;
    public IEnumerable<EntityView> Views => views.Values;
    public IReadOnlyCollection<int> Selection => selection;
    public bool Paused { get; private set; }
    public double Speed { get; set; } = 1;
    public int ShotCount { get; private set; }

    public BuildPanel Panel { get; } = new();
    /// <summary>The original's, in place of the panel and the tools when its files are there.</summary>
    public Sidebar Sidebar { get; } = new();
    public MiniMap Map { get; } = new();
    public ToolBar Tools { get; } = new();
    public Tool Tool { get; private set; }
    public Building? SelectedBuilding => World.Buildings.FirstOrDefault(b => selection.Contains(b.Id));

    public bool IsSelected(int id) => selection.Contains(id);

    public override void _Ready()
    {
        AddChild(new WorldEnvironment
        {
            Environment = surroundings = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.10f, 0.08f, 0.07f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
            },
        });
        AddChild(sun = new DirectionalLight3D
        {
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 110f,
        });
        AddChild(scene);
        AddChild(rig);
        AddChild(outline);
        string[] options = OS.GetCmdlineUserArgs();
        bool testing = options.Any(a => a.StartsWith("--selftest="));
        if (testing) SavedGame.Folder = Path.Combine(options.First(a => a.StartsWith("--selftest="))["--selftest=".Length..], "saves");
        Screen = new ScreenMode { Remember = !testing, Wanted = options.Contains("--fullscreen") ? true : testing || options.Contains("--window") ? false : null };
        AddChild(Screen);
        var layer = new CanvasLayer();
        AddChild(layer);
        overlay.Game = this;
        layer.AddChild(overlay);
        Panel.Game = this;
        layer.AddChild(Panel);
        Tools.Game = this;
        layer.AddChild(Tools);
        Sidebar.Game = this;
        layer.AddChild(Sidebar);
        Map.Game = this;
        layer.AddChild(Map);
        Mission.Game = this;
        layer.AddChild(Mission);
        Menu.Game = this;
        layer.AddChild(Menu);
        Campaign.Game = this;
        layer.AddChild(Campaign);
        Import.Game = this;
        layer.AddChild(Import);

        string? Option(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name))?[name.Length..];
        string? test = Option("--selftest=");
        string wanted = test != null ? BuiltIn : Option("--map=") ?? (HasGameData ? "M8" : BuiltIn);
        if (wanted != BuiltIn && !(HasGameData && OriginalSkirmish.Maps(GameData).ContainsKey(wanted)))
        {
            GD.PrintErr($"There is no map \"{wanted}\". Available: {BuiltIn}" + (HasGameData ? ", " + string.Join(", ", OriginalSkirmish.Maps(GameData).Keys) : $" (no original game files in {GameData})"));
            GetTree().Quit(1);
            wanted = BuiltIn;
        }
        int tech = World.MaxTechLevel;
        if (Option("--tech=") is { } level && (!int.TryParse(level, out tech) || tech is < 1 or > World.MaxTechLevel))
        {
            GD.PrintErr($"The tech level must be 1 to {World.MaxTechLevel}, not \"{level}\".");
            GetTree().Quit(1);
            tech = World.MaxTechLevel;
        }
        House Side(string option, House otherwise)
        {
            if (Option(option) is not { } name) return otherwise;
            if (House.Find(name) is { } house) return house;
            GD.PrintErr($"There is no house \"{name}\". Available: {string.Join(", ", House.All.Select(h => h.Name))}");
            GetTree().Quit(1);
            return otherwise;
        }
        Difficulty difficulty = Difficulty.Normal;
        if (Option("--difficulty=") is { } chosen && (!Enum.GetNames<Difficulty>().Contains(chosen, StringComparer.OrdinalIgnoreCase) || !Enum.TryParse(chosen, true, out difficulty)))
        {
            GD.PrintErr($"There is no difficulty \"{chosen}\". Available: {string.Join(", ", Enum.GetNames<Difficulty>())}");
            GetTree().Quit(1);
        }
        Sight sight = test != null ? Sight.All : Sight.Fog;
        if (Option("--sight=") is { } view && (!Enum.GetNames<Sight>().Contains(view, StringComparer.OrdinalIgnoreCase) || !Enum.TryParse(view, true, out sight)))
        {
            GD.PrintErr($"There is no sight \"{view}\". Available: {string.Join(", ", Enum.GetNames<Sight>())}");
            GetTree().Quit(1);
        }
        House mine = Side("--house=", House.Atreides);
        var minor = new List<MinorHouse>();
        foreach (string name in Option("--minor=")?.Split(',') ?? [])
        {
            if (MinorHouse.Find(name) is { } ally && minor.Count < MinorHouse.Most && !minor.Contains(ally))
            {
                minor.Add(ally);
                continue;
            }
            GD.PrintErr($"Choose up to {MinorHouse.Most} different minor houses, not \"{name}\". Available: {string.Join(", ", MinorHouse.All.Select(h => h.Name))}");
            GetTree().Quit(1);
        }
        bool worms = test == null && !OS.GetCmdlineUserArgs().Contains("--no-worms");
        Load(wanted, OS.GetCmdlineUserArgs().Contains("--base"), tech, mine, null, difficulty, sight, worms,
            [new Seat(Side("--enemy=", mine == House.Harkonnen ? House.Atreides : House.Harkonnen), 1, MinorHouse.Draw(minor.Count))], minor);
        if (wanted != BuiltIn && options.All(Harmless)) Menu.Open();
        else if (test == null && !HasGameData && options.All(Harmless)) Import.Open();
        static bool Harmless(string option) => option is "--window" or "--fullscreen" || option.StartsWith("--gamedata=");
        if (test != null) AddChild(new SelfTest(this, test, Option("--parts=")?.Split(',')));
    }

    public void Load(string mapId, bool fullBase = false, int techLevel = World.MaxTechLevel, House? human = null, House? enemy = null, Difficulty difficulty = Difficulty.Normal, Sight sight = Sight.All, bool worms = false, IReadOnlyList<Seat>? others = null, IReadOnlyList<MinorHouse>? minor = null)
    {
        Playing = null;
        Adopt(mapId, fullBase, techLevel, human ?? House.Atreides, others ?? [new Seat(enemy ?? House.Harkonnen, 1)], difficulty, sight, worms, minor ?? []);
        Restart();
    }

    /// <summary>Begins a mission of the campaign.</summary>
    public void Play(MissionOffer offer)
    {
        AdoptMission(offer, Campaign.Campaign!.State.Difficulty, Sight == Sight.All ? Sight.Fog : Sight);
        before = Campaign.Campaign.State;
        Restart();
    }

    private CampaignState? before; // how the campaign stood when the mission began

    private void AdoptMission(MissionOffer offer, Difficulty difficulty, Sight sight)
    {
        MissionStart m = offer.Start;
        models = null;
        Adopt(m.Map, !m.IsBattle || m.Defends, m.TechLevel, House.Find(m.House)!, [new Seat(House.Find(m.Enemy)!, 1)], difficulty, sight, true, m.Minor.Select(n => MinorHouse.Find(n)!).ToList());
        Playing = offer;
    }

    private static IReadOnlyDictionary<string, string>? campaignMaps;
    /// <summary>For the campaign's maps, such as "T5  The Cauldron".</summary>
    public static string MapName(string id) => NewGameMenu.NameOf(id, Path.GetFileName((campaignMaps ??= OriginalMission.Maps(GameData)).GetValueOrDefault(id) ?? id));

    private void Adopt(string mapId, bool fullBase, int techLevel, House human, IReadOnlyList<Seat> others, Difficulty difficulty, Sight sight, bool worms, IReadOnlyList<MinorHouse> minor)
    {
        House[] houses = [human, .. others.Select(o => o.House)];
        Teams = [0, .. others.Select(o => o.Team)];
        Minors = [minor, .. others.Select(o => o.Minor ?? [])];
        if (!houses.SequenceEqual(Houses)) models = null; // its textures have the colours of the old ones
        Houses = houses;
        EntityView.ColourAs(Houses);
        TechLevel = techLevel;
        Difficulty = difficulty;
        Sight = sight;
        Worms = worms;
        FullBase = fullBase;
        MapId = mapId;
    }

    // ---- Saved games ----

    private GameSetup setup = null!;
    private Recording recording = new();
    private Task<(SavedGame Saved, GameSetup.Game Game)>? loading;
    private float loaded; // 0 to 1, set by the task
    private string notice = "";
    private double noticeLeft;
    public bool IsLoading => loading != null;
    /// <summary>What the player was last told about saving and loading, while it shows.</summary>
    public string Notice => noticeLeft > 0 ? notice : "";

    private void Tell(string text) => (notice, noticeLeft) = (text, 5);

    /// <summary>A name for a further saved game, such as "M8 Atreides against Ordos, 12 min 5 s, 2026-05-01 18-30-05".</summary>
    private string NewName()
    {
        int seconds = World.Tick / OriginalRules.TicksPerSecond;
        string what = MapId == BuiltIn ? "Built-in map" : $"{MapId} {Houses[Scenario.Human].Name} against {(Houses.Count == 2 ? Houses[Scenario.Enemy].Name : $"{Teams.Count(t => t != 0)}")}";
        return $"{what}, {seconds / 60} min {seconds % 60} s, {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
    }

    /// <param name="name">Takes the place of an older one with this name. A new one when left out.</param>
    public bool Save(string? name = null)
    {
        if (loading != null) return false;
        try
        {
            // What was ordered since the last tick has not happened yet and is not part of it.
            new SavedGame(SavedGame.CurrentFormat, setup with { Opponent = OpponentActive }, World.Tick, World.StateHash(), [rig.Position.X, rig.Position.Z, rig.Distance], recording, setup.Mission == null ? null : before).Write(name ?? NewName());
            Tell("Game saved");
            sounds?.Say("GameSaved");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Tell($"The game could not be saved: {e.Message}");
            return false;
        }
    }

    /// <summary>Replays a saved game beside the running one, which stands still and goes on if this fails.</summary>
    public void LoadSaved(string name)
    {
        if (loading != null) return;
        if (!SavedGame.Names.Contains(name))
        {
            Tell("There is no such saved game");
            return;
        }
        loaded = 0;
        loading = Task.Run(() =>
        {
            SavedGame saved = SavedGame.Read(name);
            return (saved, saved.Replay(part => Volatile.Write(ref loaded, part)));
        });
    }

    private void FinishLoading()
    {
        if (loading is not { } task) return;
        if (!task.IsCompleted)
        {
            overlay.Banner = $"Loading {Volatile.Read(ref loaded):P0}";
            return;
        }
        loading = null;
        overlay.Banner = "";
        if (task.IsFaulted)
        {
            Exception why = task.Exception!.InnerException!;
            GD.PushWarning(why.ToString());
            Tell($"This game cannot be loaded. {why.Message}");
            return;
        }
        var (saved, game) = task.Result;
        GameSetup s = saved.Setup;
        if (s.Mission != null && saved.Campaign is { } campaign && Campaign.Resume(campaign, s.Mission) is { } offer)
        {
            before = campaign;
            AdoptMission(offer, s.Difficulty, s.Sight);
        }
        else if (s.Mission != null)
        {
            Tell("This game cannot be loaded. Its campaign does not have that mission.");
            return;
        }
        else
        {
            Playing = null;
            Adopt(s.Map, s.FullBase, s.TechLevel, House.Find(s.House)!, s.Others.Select(o => new Seat(House.Find(o.House)!, o.Team, o.Minor.Select(m => MinorHouse.Find(m)!).ToList())).ToList(), s.Difficulty, s.Sight, s.Worms, s.Minor.Select(m => MinorHouse.Find(m)!).ToList());
        }
        OpponentActive = s.Opponent;
        Begin(s, game, saved.Recording);
        rig.Distance = saved.View[2];
        rig.LookAtGround(saved.View[0], saved.View[1]);
        Tell("Game loaded");
        sounds?.Say("GameLoaded");
    }

    private Sounds? sounds;
    public Sounds? Sounds => sounds;
    private bool ended, lowPower;
    private readonly HashSet<int> beaten = new(); // players of whom that has been said
    private readonly HashSet<int> charged = new(); // palaces whose weapon has been announced
    private readonly HashSet<int> readyYards = new(), upgraded = new();

    /// <summary>The same choices again, but other sandworms.</summary>
    private void Restart()
    {
        var fresh = new GameSetup(MapId, FullBase, TechLevel, Houses[Scenario.Human].Name, Houses.Zip(Teams, Minors).Skip(1).Select(o => new Rival(o.First.Name, o.Second, o.Third.Select(m => m.Name).ToList())).ToList(), Difficulty, Sight, Worms, (ulong)System.Random.Shared.NextInt64(), Minors[0].Select(m => m.Name).ToList(), Mission: Playing?.Start);
        Begin(fresh, fresh.Create(), new Recording());
    }

    /// <summary>After an import: begins again if these are the first files, else only the voices and the music are new.</summary>
    public void FilesArrived(string folder)
    {
        if (folder != GameData) return; // the self-test's own
        if (MapId == BuiltIn)
        {
            GetTree().ReloadCurrentScene();
            return;
        }
        sounds?.QueueFree();
        sounds = null;
        OpenSounds()?.PlayFor(Houses[Scenario.Human]);
    }

    /// <summary>Null without the original's sound files.</summary>
    public Sounds? OpenSounds()
    {
        if (sounds == null && Emperor.Game.Sounds.Available(GameData)) AddChild(sounds = new Sounds(GameData) { Listener = () => (rig.Position, rig.Distance) });
        return sounds;
    }

    private void Begin(GameSetup setup, GameSetup.Game begun, Recording recording)
    {
        (this.setup, this.recording) = (setup, recording);
        World = begun.World;
        Opponents = begun.Computers;
        sounds?.Quiet();
        ended = lowPower = false;
        readyYards.Clear();
        upgraded.Clear();
        charged.Clear();
        beaten.Clear();
        foreach (Node child in scene.GetChildren()) child.QueueFree();
        views.Clear();
        this.worms.Clear();
        pools.Clear();
        strikes.Clear();
        frigates.Clear();
        shots.Clear();
        spent.Clear();
        selection.Clear();
        commands.Clear();
        pending = 0;
        placingYard = 0;
        Tool = Tool.None;
        overlay.Banner = "";
        Mission.Clear();
        crates.Clear();
        over = 0;
        rig.GlideTo(Vector2.Zero, 0);
        rig.Following = null;
        cameraStore = null;
        if (World.IsMission) EntityView.ColourAs(World.Players, Houses[0], Houses[1]);
        Cell start;
        GroundView? ground = null;
        MapLight? light = null;
        if (MapId == BuiltIn)
        {
            Heights = new HeightField(World.Map.Width, World.Map.Height);
            start = new Cell(14, 32);
            rig.Distance = 22;
        }
        else
        {
            if (ModelLibrary.Available(GameData)) models ??= new ModelLibrary(GameData);
            OpenSounds()?.PlayFor(Houses[Scenario.Human]);
            if (models != null && sounds != null) models.Cued = (at, name) => Noise(name, at);
            OriginalSkirmish game = begun.Match!;
            WormRules = game.Worms;
            Heights = new HeightField(World.Map.Width, World.Map.Height, game.Map.Heights);
            start = game.Starts[Scenario.Human];
            if (World.AllUnits.FirstOrDefault(u => u.Owner == Scenario.Human) is { } first && !World.Buildings.Any(b => b.Owner == Scenario.Human)) start = first.Cell;
            try
            {
                if (models != null && MapGround.Load(game.Folder) is { } look)
                {
                    ground = new GroundView(World.Map, look, models.Texture);
                    light = look.Light;
                }
            }
            catch (InvalidDataException e)
            {
                GD.PushWarning($"{MapId}: {e.Message} Drawing plain ground.");
            }
            rig.Distance = 48;
        }
        SetLight(light);
        mapView = new MapView(World.Map, Heights, ground);
        scene.AddChild(mapView);
        SyncViews(everythingIsOld: true);
        SyncWorms();
        SyncPools();
        SyncStrikes();
        ShowWhatIsSeen();
        // In a loaded game: what has been announced already is not announced again.
        foreach (Building b in World.Buildings.Where(b => b.Owner == Scenario.Human))
        {
            if (b.Ready != null) readyYards.Add(b.Id);
            if (b.Upgraded) upgraded.Add(b.Id);
            if (World.IsCharged(b)) charged.Add(b.Id);
        }
        lowPower = World.Players[Scenario.Human].LowPower && World.Tick > 0;
        rig.MapSize = new Vector2(World.Map.Width, World.Map.Height);
        rig.Heights = Heights;
        rig.LookAtGround(start.X, start.Y);
    }

    /// <summary>The map's own light for units and buildings, or a neutral one.</summary>
    private void SetLight(MapLight? light)
    {
        var towards = light == null ? new Vector3(0.55f, 1.05f, 0.65f) : new Vector3(light.ToSun.X, light.ToSun.Y, -light.ToSun.Z);
        sun.LookAtFromPosition(towards, Vector3.Zero, Math.Abs(towards.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
        sun.LightColor = light == null ? new Color(1f, 0.94f, 0.82f) : ToColour(light.Sun);
        sun.LightEnergy = light == null ? 0.75f : 1f;
        surroundings.AmbientLightColor = light == null ? new Color(0.75f, 0.70f, 0.72f) : ToColour(light.Ambient);
        surroundings.BackgroundColor = light == null ? new Color(0.10f, 0.08f, 0.07f) : Colors.Black; // the original's edges fade to black
        surroundings.AmbientLightEnergy = light == null ? 0.4f : 1f;

        static Color ToColour(System.Numerics.Vector3 c) => new(c.X / 255f, c.Y / 255f, c.Z / 255f);
    }

    /// <summary>The original's, also when no worms come on their own.</summary>
    public WormRules? WormRules { get; private set; }

    // ---- Simulation and drawing ----

    public override void _Process(double delta)
    {
        FinishLoading();
        noticeLeft -= delta;
        bool halted = Paused || InMenu || IsLoading;
        if (sounds != null) sounds.Held = halted && !Campaign.Visible; // briefings are heard while the game stands still
        if (!halted)
        {
            pending = Math.Min(pending + delta * Speed, MaxTicksPerFrame * TickSeconds);
            for (; pending >= TickSeconds; pending -= TickSeconds) Tick();
        }
        if (Placing is { IsWall: true } wall && CellAt(mouse) is { } end) outline.ShowWall(World, Heights, Scenario.Human, wall, World.Stretch(wallFrom ?? end, end));
        else if (Tool == Tool.Strike && Palace is { Type.Special: { } special } && CellAt(mouse) is { } centre) outline.ShowArea(World, Heights, centre, special.Weapon.BlastRadius / World.CellSize);
        else if (Placing is { } type && CellAt(mouse) is { } cell) outline.Show(World, Heights, Scenario.Human, type, OriginAt(type, cell));
        else if (Deployable is { } vehicle)
        {
            BuildingType yard = World.Players[vehicle.Owner].Yard!;
            outline.Show(World, Heights, vehicle.Owner, yard, World.DeployOrigin(yard, vehicle.Cell), vehicle.Id);
        }
        else outline.Visible = false;
        float alpha = (float)(pending / TickSeconds);
        EntityView.Pace = halted ? 0 : (float)Speed;
        foreach (EntityView view in views.Values)
        {
            Vector3? lookAt = view.Entity is Unit { AttackTarget: not 0 } u && views.TryGetValue(u.AttackTarget, out var target)
                ? target.Position : view.Entity is Unit { AttackTarget: not 0 } hunter && worms.TryGetValue(hunter.AttackTarget, out var beast) ? beast.Position : null;
            view.Draw(alpha, halted ? 0 : (float)(delta * Speed), lookAt);
        }
        foreach (WormView worm in worms.Values) worm.Draw(alpha, halted ? 0 : delta * Speed);
        DrawFrigates(alpha, halted ? 0 : delta * Speed);
        foreach (StrikeView missile in strikes.Values) missile.Draw(alpha, halted ? 0 : delta * Speed);
        foreach (ShotView shot in shots.Values.Concat(spent)) shot.Draw(alpha, halted ? 0 : delta * Speed);
        spent.RemoveAll(s => s.IsQueuedForDeletion());
    }

    private void Tick()
    {
        recording.Add(World, commands);
        if (OpponentActive) foreach (ComputerPlayer computer in Opponents) commands.AddRange(computer.Think(World));
        World.Step(commands);
        commands.Clear();
        if (World.IsMission) SyncColours();
        foreach (Unit u in World.Units)
            if ((u.Load?.Id ?? u.Passenger) is not 0 and var held && views.TryGetValue(held, out var below)) views[u.Id].Hang = below.Top;
        foreach (EntityView view in views.Values.Where(v => v.Carrier == null)) view.Ticked();
        foreach (EntityView view in views.Values.Where(v => v.Carrier != null)) view.Ticked(); // these follow the others
        foreach (WormView worm in worms.Values) worm.Ticked();
        // Events come first: they may name entities that are about to lose their view.
        foreach (SimEvent e in World.Events)
        {
            if (e is ShotFired shot && views.TryGetValue(shot.Attacker, out var from) && (views.TryGetValue(shot.Target, out var to) | worms.TryGetValue(shot.Target, out var struck)))
            {
                ShotCount++;
                from.Fired();
                Weapon weapon = (from.Entity is Unit u ? (shot.Second ? u.Type.Second : u.Type.Weapon) : ((Building)from.Entity).Type.Weapon)!;
                Vector3 muzzle = from.Muzzle(shot.Second), towards = to?.Middle ?? struck!.Middle;
                if (sounds != null && DrawnWeapons && models!.GunSound(weapon.Name, sounds.Has) is { } bang)
                {
                    if (from.Model != null && !shot.Second) from.Model.QuietFire = true;
                    Noise(bang, muzzle);
                }
                if (to?.Entity is Building { Owner: Scenario.Human })
                {
                    Map.ShowAlert(to.Position);
                    sounds?.Say("BaseUnderAttack", warning: true);
                }
                else if (to?.Entity is Unit { Owner: Scenario.Human, Type.IsHarvester: true }) sounds?.Say("HarvesterUnderAttack", warning: true);
                if (DrawnWeapons && models!.MuzzleFlash(weapon.Name) is { } flash) Flash(flash, muzzle, towards - muzzle, Math.Min(1, MaxFlash / flash.LargestSize(models)));
                if (weapon.Speed > 0 && DrawnWeapons)
                {
                    if (models!.Shot(weapon.Name).Model != null) muzzles[(shot.Attacker, weapon)] = muzzle;
                    else if (InView(muzzle))
                    {
                        CpuParticles3D jet = models.Effects.Jet(towards - muzzle);
                        jet.Position = muzzle;
                        jet.SpeedScale = Speed;
                        scene.AddChild(jet);
                        FlashCount++;
                    }
                }
                else
                {
                    if (InView(muzzle) || InView(towards)) overlay.AddShot(muzzle, towards);
                    if (DrawnWeapons) Hit(weapon, to?.Surface(muzzle) ?? towards);
                }
            }
            else if (e is ChangedSides { Unit: var turned })
            {
                if (views.TryGetValue(turned.Id, out var coat)) coat.ChangeColour();
                if (turned.Owner != Scenario.Human && selection.Remove(turned.Id) && coat != null) coat.Selected = false;
            }
            else if (e is Promoted { Unit: var hero })
            {
                if (views.TryGetValue(hero.Id, out var honoured)) Noise("VeteranUpgrade", honoured.Middle);
            }
            else if (e is StealthChanged { Unit: { Owner: Scenario.Human } sneak })
            {
                if (views.TryGetValue(sneak.Id, out var shadow)) Noise(sneak.IsHidden ? "Stealth" : "UnStealth", shadow.Middle);
            }
            else if (e is WormSign { Worm: var coming })
            {
                if (InView(Heights.OnGround(coming.Cell.X + 0.5f, coming.Cell.Y + 0.5f))) sounds?.Say("WormSign", warning: true);
            }
            else if (e is WormBite bite)
            {
                if (worms.TryGetValue(bite.Worm.Id, out var jaws)) jaws.Bite();
                if (bite.Unit.Owner == Scenario.Human) sounds?.Say("WormAttack", warning: true);
            }
            else if (e is Captured prize)
            {
                // It gets a new view in its new colours, see SyncViews.
                if (views.Remove(prize.Building.Id, out var old)) old.QueueFree();
                if (selection.Remove(prize.Building.Id) && placingYard == prize.Building.Id) placingYard = 0;
                if (prize.Building.Owner == Scenario.Human) sounds?.Say("EnemyBuildingCaptured");
                else if (prize.From == Scenario.Human) sounds?.Say("BuildingLost");
            }
            else if (e is FrigateCame { Player: Scenario.Human, Landed: true }) sounds?.Say("ReinforcementsHaveArrived");
            else if (e is ShieldHit { Unit: var shielded })
            {
                if (views.TryGetValue(shielded.Id, out var bubble)) bubble.FlashShield();
            }
            else if (e is Impact impact)
            {
                Vector3 at = views.TryGetValue(impact.Victim, out var victim) ? victim.Middle
                    : worms.TryGetValue(impact.Victim, out var worm) ? worm.Middle
                    : Heights.OnGround(impact.Projectile.Aim.X / (float)World.CellSize, impact.Projectile.Aim.Y / (float)World.CellSize);
                if (shots.Remove(impact.Projectile.Id, out ShotView? landed))
                {
                    at = victim is { Entity: Building } ? landed.Current : victim?.Surface(landed.Start) ?? at; // the near side, not the middle
                    landed.Finish();
                    spent.Add(landed);
                }
                else if (impact.Projectile.Weapon.Speed == 0) // a bomb, which was never seen flying
                {
                    at = Heights.OnGround(impact.Projectile.Aim.X / (float)World.CellSize, impact.Projectile.Aim.Y / (float)World.CellSize) + Vector3.Up * 0.5f;
                    if (victim?.Entity is Building { Owner: Scenario.Human }) sounds?.Say("BaseUnderAttack", warning: true);
                }
                if (DrawnWeapons) Hit(impact.Projectile.Weapon, at);
            }
            else if (e is StrikeLaunched { Strike: var launched })
            {
                Vector3 palace = Spot(launched.From), target = Spot(launched.Aim);
                if (DrawnWeapons && launched.Type.Kind != StrikeKind.Missile)
                {
                    Flash(models!.Beam(launched.Type.Name), palace);
                    Flash(models.Hit(launched.Type.Weapon.Name), target, scale: launched.Type.Kind == StrikeKind.Panic ? HawkScale : 1);
                }
                if (launched.Owner == Scenario.Human) sounds?.Say("SpecialWeaponPreping");
                else if (launched.Type.Kind == StrikeKind.Missile) sounds?.Say("MissileLaunchDetected", warning: true);
            }
            else if (e is StrikeLanded { Strike: var landing })
            {
                if (DrawnWeapons) Hit(landing.Type.Weapon, Spot(landing.Aim) + Vector3.Up * 0.2f);
                else Explode(Spot(landing.Aim), landing.Type.Weapon.BlastRadius / (float)World.CellSize);
            }
            else if (e is Mounted { Unit: var rider })
            {
                bool chosen = selection.Contains(rider.Id);
                if (views.Remove(rider.Id, out var before)) before.QueueFree(); // SyncViews shows the other shape
                if (chosen) selection.Add(rider.Id);
            }
            else if (e is Infected infection) Noise("ContaminatorBirth", Heights.OnGround(infection.To.Cell.X + 0.5f, infection.To.Cell.Y + 0.5f));
            else if (e is Hatched { Unit: var hatched }) Noise("LeechHatchEgg", Heights.OnGround(hatched.Cell.X + 0.5f, hatched.Cell.Y + 0.5f));
            else if (e is Teleported jump)
            {
                Noise("NiabVanish(teleport)", Heights.OnGround(jump.From.X + 0.5f, jump.From.Y + 0.5f));
                Noise("NiabAppear(teleport)", Heights.OnGround(jump.Unit.Cell.X + 0.5f, jump.Unit.Cell.Y + 0.5f));
            }
            else if (e is Transformed changed && selection.Remove(changed.From.Id)) selection.Add(changed.To.Id); // SyncViews makes the new view
            else if (e is Destroyed destroyed && views.TryGetValue(destroyed.Entity.Id, out var view))
            {
                // A saboteur who did what he was told to is no loss worth mentioning.
                if (destroyed.Entity is Unit { Detonated: true, Type.Pilot: not null }) Noise("EyeInTheSkyDeploy", view.Middle);
                bool intended = World.Events.Any(i => i is Impact { Projectile: { Weapon.Speed: 0 } bomb } && bomb.Attacker == destroyed.Entity.Id);
                if (!intended && (destroyed.Entity is Unit gone ? gone.Home : destroyed.Entity.Owner) == Scenario.Human) sounds?.Say(destroyed.Entity is Unit ? "UnitLost" : "BuildingLost");
                if (destroyed.Entity is Unit { Swallowed: true }) continue; // down with it, no wreck and no fireball
                view.Visible = InView(view.Position); // even if it died in hiding
                double dying = view.Die();
                if (dying > 0)
                {
                    if (view.Model?.Playing is "Shot 1" or "Run Over 1") Fallen = view;
                    // Leaves the live entities and falls over on its own.
                    views.Remove(destroyed.Entity.Id);
                    selection.Remove(destroyed.Entity.Id);
                    Tween fall = view.CreateTween();
                    double shown = 0;
                    fall.TweenMethod(Callable.From<double>(t => { view.Model!.Advance((t - shown) * Speed); shown = t; }), 0.0, dying, dying / Speed);
                    fall.TweenInterval((destroyed.Entity is Unit && view.Model!.Playing == "Explode" ? 0.4 : 1.0) / Speed); // vehicles vanish within the fireball
                    fall.TweenCallback(Callable.From(view.QueueFree));
                }
                if ((dying == 0 || view.Model?.Playing == "Explode") && destroyed.Entity is not Unit { Type.DeathBlast: not null }) // his is an impact
                {
                    float size = destroyed.Entity is Building b ? Math.Max(2.5f, b.Type.Width * 0.6f) : 0.9f * ((Unit)destroyed.Entity).Type.Size;
                    string type = destroyed.Entity is Unit lost ? lost.Type.Name : ((Building)destroyed.Entity).Type.Name;
                    if (DrawnWeapons && models!.ExplosionOf(type) is { } blast)
                    {
                        ExplosionCount++;
                        Flash(blast, view.Position + Vector3.Up * 0.2f, pace: 2); // twice as fast as the original's one frame per tick, or it would lag behind the wreck
                    }
                    else Explode(view.Position, size);
                }
            }
        }
        SyncWorms();
        SyncPools();
        SyncStrikes();
        SyncFrigates();
        SyncShots();
        SyncViews(everythingIsOld: World.IsMission && World.Tick == 1);
        ShowWhatIsSeen();
        if (World.IsMission) FollowScript();
        Announce();
        if (World.Tick % SpiceInterval == 0) mapView.Refresh();
        foreach (Player p in World.Players.Skip(1))
            if (Houses.Count > 2 && World.IsBeaten(p.Id) && beaten.Add(p.Id)) Tell($"{Houses[p.Id].Name} {(Teams[p.Id] == 0 ? "(ally) " : "")}is beaten");
        if (HasWon) overlay.Banner = "Victory";
        else if (HasLost) overlay.Banner = "Defeat";
    }

    private bool HasWon => World.IsMission ? World.MissionResult == MissionResult.Won : World.HasWon(Scenario.Human);
    private bool HasLost => World.IsMission ? World.MissionResult == MissionResult.Lost : World.IsBeaten(Scenario.Human);

    // ---- Missions ----

    private readonly Dictionary<int, Node3D> crates = new();
    public IReadOnlyDictionary<int, Node3D> CrateViews => crates;
    private Vector2? cameraStore;
    private int over; // ticks since the mission ended
    private const int Aftermath = 4 * OriginalRules.TicksPerSecond;

    private void SyncColours()
    {
        foreach (int player in EntityView.ColourAs(World.Players, Houses[0], Houses[1]))
        {
            models?.Forget(player);
            foreach (var (id, view) in views.Where(v => v.Value.Entity.Owner == player).ToList())
            {
                view.QueueFree(); // SyncViews makes new ones
                views.Remove(id);
            }
        }
    }

    /// <summary>Shows what the script says, and the crates; then what comes after the mission.</summary>
    private void FollowScript()
    {
        foreach (SimEvent e in World.Events)
        {
            if (e is MissionMessage message && Playing != null)
            {
                if (MissionTexts.Of(Campaign.Texts.Messages, message.Text) is not { } text) continue;
                double spoken = sounds?.Speak(Campaign.Texts.SpokenMessage(message.Text)) ?? 0;
                Mission.Say(text, spoken);
            }
            else if (e is MissionClock clock) Mission.SetClock(clock.Seconds);
            else if (e is MissionAlert alert) Map.ShowAlert(PlaceOf(alert.At));
            else if (e is Arrived { Player: Scenario.Human } reserves)
            {
                Map.ShowAlert(PlaceOf(reserves.At));
                sounds?.Say("ReinforcementsHaveArrived");
            }
            else if (e is CrateFound { Player: Scenario.Human } found) Tell(found.Crate.Unit is { } gift ? $"Found: {gift.Name}" : $"Found: {found.Crate.Credits} credits");
            else if (e is MissionCamera move) MoveCamera(move);
        }
        foreach (Crate crate in World.Crates)
        {
            if (!crates.TryGetValue(crate.Id, out Node3D? box)) scene.AddChild(crates[crate.Id] = box = CrateModel(crate));
            box.Visible = World.IsVisible(Scenario.Human, crate.Cell);
        }
        foreach (int id in crates.Keys.Where(id => World.Crates.All(c => c.Id != id)).ToList())
        {
            crates[id].QueueFree();
            crates.Remove(id);
        }
        if (World.MissionResult == MissionResult.Open || Playing is not { } played || ++over != Aftermath) return;
        Playing = null; // it counts only once
        Campaign.Finish(played, HasWon, World.ReachedGoal);
        Campaign.Open();
    }

    private Node3D CrateModel(Crate crate)
    {
        Node3D box;
        if (models?.For(crate.Unit == null ? "MoneyCrate" : "SardaukarCrate", -1) is { } data) box = models.Show(data, -1);
        else box = new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * 0.6f }, MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.Goldenrod } };
        box.Position = PlaceOf(crate.Cell);
        return box;
    }

    private Vector3 PlaceOf(Cell c) => Heights.OnGround(c.X + 0.5f, c.Y + 0.5f);

    private void MoveCamera(MissionCamera m)
    {
        Vector3? Where() => views.TryGetValue(m.Target, out var view) ? view.Position : null;
        Vector3? at = m.Move == CameraMove.Track ? Where() : m.At is { } cell ? PlaceOf(cell) : null;
        if (m.Inset)
        {
            Mission.LookAt(m.Move == CameraMove.Release ? null : at);
            return;
        }
        switch (m.Move)
        {
            case CameraMove.Store: cameraStore = new Vector2(rig.Position.X, rig.Position.Z); break;
            case CameraMove.Release: rig.Following = null; break;
            case CameraMove.Track: rig.Following = Where; break;
            case CameraMove.Restore when cameraStore is { } home:
                rig.Following = null;
                rig.GlideTo(home, m.Ticks * TickSeconds);
                break;
            case CameraMove.LookAt or CameraMove.PanTo when at is { } goal:
                rig.Following = null;
                rig.GlideTo(new Vector2(goal.X, goal.Z), m.Move == CameraMove.PanTo ? m.Ticks * TickSeconds : 0);
                break;
        }
    }

    private bool InView(Vector3 at) => World.IsVisible(Scenario.Human, new Cell(Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Z)));

    /// <summary>What happens out of sight is not heard either.</summary>
    private void Noise(string name, Vector3 at)
    {
        if (InView(at)) sounds?.PlayAt(name, at);
    }

    private void ShowWhatIsSeen()
    {
        foreach (EntityView v in views.Values)
        {
            Entity seen = v.Carrier?.Entity ?? v.Entity; // whoever hangs below a carryall is seen with it
            v.Visible = World.Knows(Scenario.Human, seen) && v.Carrier?.Entity is not Unit { Type.Seats: > 0 };
            v.Dimmed = v.Visible && (!World.CanSee(Scenario.Human, seen) || seen is Unit { IsReplica: true, Owner: Scenario.Human });
        }
        if (Sight != Sight.All) mapView.Ground?.ShowSight(World, Scenario.Human);
    }

    private bool DrawnWeapons => models != null && MapId != BuiltIn;
    private readonly Dictionary<(int, Weapon), Vector3> muzzles = new(); // of those who fired in this tick

    private void SyncShots()
    {
        foreach (Projectile p in World.Projectiles)
        {
            if (!DrawnWeapons) break;
            if (p.Weapon.Speed == 0) continue; // a bomb about to go off
            if (!shots.TryGetValue(p.Id, out ShotView? view))
            {
                // Whoever fires in the tick it appears in is not on show yet, so its muzzle is unknown.
                if (!muzzles.TryGetValue((p.Attacker, p.Weapon), out Vector3 start))
                    start = Heights.OnGround(p.Position.X / (float)World.CellSize, p.Position.Y / (float)World.CellSize) + Vector3.Up * 0.5f;
                shots[p.Id] = view = new ShotView(p, Heights, start, models!, models!.Shot(p.Weapon.Name));
                scene.AddChild(view);
            }
            view.Ticked(p.Weapon.Pierces ? null : views.TryGetValue(p.Target, out var target) ? target.Middle : worms.TryGetValue(p.Target, out var worm) ? worm.Middle : null);
            view.Visible = World.IsVisible(Scenario.Human, new Cell(p.Position.X / World.CellSize, p.Position.Y / World.CellSize));
        }
        muzzles.Clear();
    }

    private void SyncWorms()
    {
        foreach (Worm worm in World.Worms)
        {
            if (!worms.TryGetValue(worm.Id, out WormView? view)) scene.AddChild(worms[worm.Id] = view = new WormView(worm, Heights, DrawnWeapons ? models : null));
            view.Visible = World.CanSee(Scenario.Human, worm);
            // The signs grow until it comes.
            if (worm.Phase == WormPhase.Sign && worm.PhaseTicks % SignTicks == 1 && DrawnWeapons)
                Flash(models!.WormSign(worm.Kind == WormKind.Big ? 3 : Math.Max(0, 2 - worm.PhaseTicks / SignTicks)), Heights.OnGround(worm.Position.X / (float)World.CellSize, worm.Position.Y / (float)World.CellSize) + Vector3.Up * 0.1f);
        }
        foreach (int id in worms.Keys.Where(id => World.Worms.All(w => w.Id != id)).ToList())
        {
            worms[id].QueueFree();
            worms.Remove(id);
        }
    }

    private const int Countdown = 5; // announcements before the frigate lands
    private readonly Dictionary<int, FrigateView> frigates = new(); // by player
    public IReadOnlyDictionary<int, FrigateView> Frigates => frigates;

    private void SyncFrigates()
    {
        for (int player = 0; player < World.Players.Count; player++)
        {
            if (World.TradeOf(player) is not { } trade) continue;
            if (DrawnWeapons && !frigates.ContainsKey(player)) scene.AddChild(frigates[player] = new FrigateView(trade, models!, player));
            int step = World.Market.FrigateTicks / Countdown;
            if (player == Scenario.Human && trade is { Phase: FrigatePhase.Ordered, TicksLeft: > 0 } && trade.TicksLeft % step == 0 && trade.TicksLeft / step is <= Countdown and var left) sounds?.Say($"TMinus{left}");
        }
    }

    private void DrawFrigates(float alpha, double delta)
    {
        foreach (var (player, view) in frigates)
        {
            Trade trade = World.TradeOf(player)!;
            Building? starport = World.Buildings.FirstOrDefault(b => b.Id == trade.Starport && b.Owner == player) ?? World.Buildings.FirstOrDefault(b => b.Owner == player && b.Type.Sells != null);
            if (starport == null)
            {
                view.Visible = false;
                continue;
            }
            // The yard in front of the building is its landing place.
            var pad = new Vector2(starport.Origin.X + starport.Type.Width / 2f, starport.Origin.Y + starport.Type.Height * 0.7f);
            view.Visible = World.IsVisible(Scenario.Human, new Cell((int)pad.X, (int)pad.Y));
            view.Draw(Heights.OnGround(pad.X, pad.Y) + Vector3.Up * 0.1f, alpha, delta);
        }
    }

    /// <summary>The human player's palace whose weapon is ready first.</summary>
    public Building? Palace => World.Buildings.Where(b => b.Owner == Scenario.Human && b.Type.Special != null && b.SellingLeft == 0).MaxBy(b => (100L * b.Charge / b.Type.Special!.ChargeTicks, -b.Id));

    private readonly Dictionary<int, StrikeView> strikes = new();
    public IReadOnlyDictionary<int, StrikeView> StrikeViews => strikes;
    private Vector3 Spot((int X, int Y) p) => Heights.OnGround(p.X / (float)World.CellSize, p.Y / (float)World.CellSize);

    private void SyncStrikes()
    {
        foreach (Strike strike in World.Strikes.Where(s => s.Type.Kind == StrikeKind.Missile))
            if (DrawnWeapons && !strikes.ContainsKey(strike.Id)) scene.AddChild(strikes[strike.Id] = new StrikeView(strike, Heights, models!));
        foreach (var (id, view) in strikes)
        {
            if (World.Strikes.All(s => s.Id != id))
            {
                view.QueueFree();
                strikes.Remove(id);
            }
            else view.Visible = InView(view.Position);
        }
        foreach (Unit u in World.Units)
            if (views.TryGetValue(u.Id, out var seen)) seen.ShowMood(World.IsMad(u) ? true : World.IsPanicked(u) ? false : null);
    }

    private readonly Dictionary<int, PoolView> pools = new();
    public IReadOnlyDictionary<int, PoolView> PoolViews => pools;

    private void SyncPools()
    {
        foreach (Pool pool in World.Pools)
        {
            if (!DrawnWeapons) break;
            if (!pools.TryGetValue(pool.Id, out PoolView? view)) scene.AddChild(pools[pool.Id] = view = new PoolView(pool, Heights, models!));
            view.Visible = World.IsVisible(Scenario.Human, new Cell(pool.Position.X / World.CellSize, pool.Position.Y / World.CellSize));
        }
        foreach (int id in pools.Keys.Where(id => World.Pools.All(p => p.Id != id)).ToList())
        {
            pools[id].QueueFree();
            pools.Remove(id);
        }
    }

    private const int SignTicks = 25; // the length of the original's lightning
    private const float MaxFlash = 1.3f; // tiles; the Devastator's would hide it
    private const float HitScale = 3; // our choice: the originals are tiny, as they came with particles

    private const float HawkScale = 0.45f; // our choice: at full size it is much wider than the area, and the camera is inside it
    private const float MaxHit = 1.5f; // tiles, but some are not

    private void Hit(Weapon weapon, Vector3 at)
    {
        if (models!.Hit(weapon.Name) is not { } hit) return;
        if (weapon.Range == 0) Flash(hit, at, scale: 2f * weapon.BlastRadius / World.CellSize / hit.LargestSize(models), pace: 2); // a bomb: as large as its blast
        else Flash(hit, at, scale: Math.Min(HitScale, MaxHit / hit.LargestSize(models)) * (1 + weapon.BlastRadius / (2f * World.CellSize)));
    }

    private void Flash(ModelData? data, Vector3 at, Vector3? towards = null, float scale = 1, double pace = 1)
    {
        if (data == null || !InView(at)) return;
        FlashCount++;
        var flash = new FlashView(models!.Show(data, 0), pace);
        scene.AddChild(flash);
        flash.Position = at;
        flash.Scale = Vector3.One * scale;
        if (towards is { } way && new Vector2(way.X, way.Z).LengthSquared() > 1e-4f) flash.LookAt(at + way, Vector3.Up);
    }

    private void Announce()
    {
        if (sounds == null) return;
        foreach (SimEvent e in World.Events)
            if (e is Sold { Building.Owner: Scenario.Human }) sounds.Say("StructureSold");
        bool stalled = false;
        foreach (Building b in World.Buildings)
        {
            if (b.Owner != Scenario.Human) continue;
            if (b.Ready == null) readyYards.Remove(b.Id);
            else if (readyYards.Add(b.Id)) sounds.Say("ConstructionComplete");
            if (!World.IsCharged(b)) charged.Remove(b.Id);
            else if (charged.Add(b.Id)) sounds.Say("SpecialWeaponReady");
            if (b.Upgraded && upgraded.Add(b.Id) && World.Tick > 1) sounds.Say("NewConstructionOptions");
            stalled |= b.Ready == null && b.Queue.Count > 0;
        }
        if (stalled && World.Players[Scenario.Human].Credits <= 0) sounds.Say("InsufficientFunds", warning: true);
        bool low = World.Players[Scenario.Human].LowPower;
        if (low && !lowPower) sounds.Say("LowPower", warning: true);
        lowPower = low;
        if (ended) return;
        if (HasWon) sounds.Say("MissionComplete");
        else if (HasLost) sounds.Say("MissionFailed");
        ended = HasWon || HasLost;
    }

    /// <summary>The selected units answer to what they were just told.</summary>
    private void Answer(IEnumerable<Command> orders)
    {
        if (sounds == null) return;
        var told = new List<string>();
        string? what = null;
        foreach (Command c in orders)
        {
            (int id, string? reply) = c switch
            {
                AttackCommand a => (a.Unit, "Attack"),
                HarvestCommand h => (h.Unit, "Attack"), // that is what the harvester's lines are filed under
                MendCommand m => (m.Unit, "Attack"),
                MoveCommand m => (m.Unit, "Move"),
                CarryCommand m => (m.Unit, "Move"),
                BoardCommand m => (m.Unit, "Move"),
                TeleportCommand t => (t.Unit, "Move"),
                ProjectCommand p => (p.Unit, "Attack"),
                SetDownCommand m => (m.Unit, "Move"),
                _ => (0, null),
            };
            if (reply == null || World.Units.FirstOrDefault(u => u.Id == id) is not { } unit) continue;
            what ??= reply;
            told.Add(unit.Type.Name);
        }
        if (what != null) sounds.Reply(told, what);
    }

    /// <param name="everythingIsOld">Nothing has just been built, so nothing is seen going up and nobody reports.</param>
    private void SyncViews(bool everythingIsOld = false)
    {
        var alive = new HashSet<int>();
        foreach (Entity entity in World.AllUnits.Cast<Entity>().Concat(World.Buildings))
        {
            alive.Add(entity.Id);
            if (views.ContainsKey(entity.Id)) continue;
            views[entity.Id] = new EntityView(entity, Heights, MapId == BuiltIn ? null : models, isNew: World.Tick > 0 && !everythingIsOld && !World.Events.Any(e => e is Captured c && c.Building == entity));
            scene.AddChild(views[entity.Id]);
            views[entity.Id].Selected = selection.Contains(entity.Id);
            if (World.Tick > 1 && !everythingIsOld && entity is Unit { Owner: Scenario.Human, Activity: not Activity.Falling } && !World.Events.Any(e => (e is Transformed t && t.To == entity) || (e is Mounted m && m.Unit == entity) || (e is Infected i && i.To == entity) || (e is Hatched h && h.Unit == entity)) && entity is not Unit { IsReplica: true }) sounds?.Say("UnitReady");
        }
        foreach (EntityView view in views.Values) view.Carrier = null;
        var walls = World.Buildings.Where(b => b.Type.IsWall).Select(b => b.Origin).ToHashSet();
        foreach (Building b in World.Buildings.Where(b => b.Type.IsWall))
            views[b.Id].Joins = (walls.Contains(new(b.Origin.X - 1, b.Origin.Y)) ? WallShape.West : 0) | (walls.Contains(new(b.Origin.X, b.Origin.Y + 1)) ? WallShape.South : 0) |
                (walls.Contains(new(b.Origin.X + 1, b.Origin.Y)) ? WallShape.East : 0) | (walls.Contains(new(b.Origin.X, b.Origin.Y - 1)) ? WallShape.North : 0);
        foreach (Unit u in World.Units)
        {
            foreach (Unit rider in u.Riders)
            {
                views[rider.Id].Carrier = views[u.Id];
                views[rider.Id].Selected = false;
                selection.Remove(rider.Id);
            }
            if (u.Load == null) continue;
            views[u.Load.Id].Carrier = views[u.Id];
            views[u.Load.Id].Selected = false;
            selection.Remove(u.Load.Id);
        }
        foreach (int id in views.Keys.Where(id => !alive.Contains(id)).ToList())
        {
            views[id].QueueFree();
            views.Remove(id);
            selection.Remove(id);
        }
    }

    private void Explode(Vector3 at, float size)
    {
        if (!InView(at)) return;
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.6f, 0.15f, 0.9f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        var ball = new MeshInstance3D { Mesh = new SphereMesh { Material = material }, Position = at + Vector3.Up * 0.3f, Scale = Vector3.One * 0.1f };
        scene.AddChild(ball);
        Tween tween = ball.CreateTween();
        tween.TweenProperty(ball, "scale", Vector3.One * size * 2, 0.35);
        tween.Parallel().TweenProperty(material, "albedo_color:a", 0f, 0.35);
        tween.TweenCallback(Callable.From(ball.QueueFree));
    }

    public string StatusText()
    {
        string text = (Sidebar.Active ? "" : $"Credits: {World.Players[Scenario.Human].Credits}    ") + $"Speed: {(Paused ? "paused" : $"x{Speed}")}    {Engine.GetFramesPerSecond()} fps";
        if (Notice != "") text += $"    {Notice}";
        Player me = World.Players[Scenario.Human];
        if (Sidebar.Active) text += me.LowPower ? "\nLOW POWER - build windtraps" : "";
        else text += $"\nPower: {me.PowerUsed} of {me.PowerGenerated} used" + (me.LowPower ? "    LOW POWER - build windtraps" : "");
        if (Placing is { IsWall: true }) return text + (wallFrom == null ? "\nWall: left click where it starts, right click or Esc to wait" : $"\nWall: left click where it ends, {World.Stretch(wallFrom.Value, CellAt(mouse) ?? wallFrom.Value).Count} pieces, right click to start elsewhere");
        if (Placing is { } waiting) return text + $"\nPlace the {waiting.Name}: left click, right click or Esc to wait";
        var units = Selected().ToList();
        if (units.Count == 1)
        {
            Unit u = units[0];
            text += $"\n{u.Type.Name}" + (u.Level > 0 ? $"  level {u.Level}" : "") + $"  {u.Health}/{u.Type.MaxHealth}" + (u.Type.MaxShield > 0 ? $"  shield {u.Shield}/{u.Type.MaxShield}" : "") + (u.IsDeviated ? $"  deviated, {(u.DeviatedUntil - World.Tick) / OriginalRules.TicksPerSecond + 1} s left" : "") + $"  {u.Activity}" + (u.Type.IsHarvester ? $"  spice {u.Cargo}/{u.Type.SpiceCapacity}" : "") + (u.Type.Ammo > 0 ? $"  shots {u.Ammo}/{u.Type.Ammo}" : "") + (u.Load != null ? $"  carrying {u.Load.Type.Name}" : "") + (u.IsHidden ? "  hidden" : "") + (u.IsReplica ? $"  LIKENESS, {(u.ReplicaUntil - World.Tick) / OriginalRules.TicksPerSecond + 1} s left" : "") + (u.Larva != null ? "  LARVA INSIDE: needs a repair vehicle" : "") +
                (u.BaseType.Mount == null ? "" : u.IsRiding ? $"  {u.RideLeft / OriginalRules.TicksPerSecond + 1} s left on the worm, F: get off" : u.Activity == Activity.Deploying ? "  calling a worm, X: stop" : World.CanCallWorm(u) ? "  F: call a worm" : "  can call a worm on sand") +
                (World.IsAsleep(u) ? "  resting" : u.Type.TeleportSleep > 0 ? "  F: fold space" : u.Type.ReplicaTicks > 0 ? "  F: copy a unit" : "") + (World.IsPinned(u) ? "  pinned down" : "") + (World.IsPanicked(u) ? "  IN PANIC" : World.IsMad(u) ? "  GONE MAD" : "") + (u.Type.Bomb != null ? "  F: blow up here" : "") +
                (u.Type.Seats == 0 ? "" : $"  {u.Riders.Count} of {u.Type.Seats} seats taken" + (u.Riders.Count > 0 ? ", F: everybody out" : "")) + (World.IsSlowed(u) ? "  slowed down" : "") +
                (u.Type.Meltdown == null ? "" : u.MeltdownLeft > 0 ? $"  MELTDOWN in {(u.MeltdownLeft + OriginalRules.TicksPerSecond - 1) / OriginalRules.TicksPerSecond} s, X: stop it" : "  F: meltdown") +
                (u.BaseType.DugIn == null ? "" : u.BaseType.DigsInOn == null ? (u.DigLeft > 0 ? "  busy with the gun" : u.IsDugIn ? "  gun set up, F: pack up" : "  F: set up the gun")
                    : u.DigLeft > 0 ? "" : u.IsDugIn ? "  under the dust, F: emerge" : World.CanDigIn(u) ? "  F: dive" : "  can dive in dustbowls") +
                (Deployable != u ? "" : World.CanDeploy(u) ? "  F: deploy" : "  no room to deploy here");
        }
        else if (SelectedBuilding is { } building)
            text += $"\n{building.Type.Name}  {building.Health}/{building.Type.MaxHealth}" + (building.PackingLeft > 0 ? "  packing up" : building.SetupLeft > 0 ? "  setting up" : building.SellingLeft > 0 ? "  being sold" : building.Repairing ? "  repairing" : "");
        else if (units.Count > 1)
            text += "\n" + string.Join(", ", units.GroupBy(u => u.Type.Name).Select(g => $"{g.Count()} {g.Key}"));
        return text;
    }

    // ---- Input ----

    /// <summary>A drag that began on the map is followed here, before the panel can swallow its end.</summary>
    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouse at) mouse = at.Position;
        switch (e)
        {
            case InputEventMouseMotion motion when dragStart is { } start:
                overlay.SelectionBox = start.DistanceTo(motion.Position) > ClickPixels ? BoxBetween(start, motion.Position) : null;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } button when dragStart is { } start:
                Select(start, button.Position, button.ShiftPressed);
                dragStart = null;
                overlay.SelectionBox = null;
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } f && (f.Keycode == Key.F11 || (f.Keycode == Key.Enter && f.AltPressed)))
        {
            Screen.Toggle();
            return;
        }
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F1 })
        {
            Screen.ToggleHelp();
            return;
        }
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F2 })
        {
            Screen.ToggleSubtitles();
            Campaign.Rewrite();
            return;
        }
        if (IsLoading) return;
        if (Campaign.Visible)
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) Campaign.Hide();
            return;
        }
        if (Import.Visible)
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && !Import.Busy) Import.Back();
            return;
        }
        if (Menu.Visible)
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape or Key.G }) Menu.Hide();
            return;
        }
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button when Placing != null:
                Place(button.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when Placing != null:
                if (wallFrom != null) wallFrom = null;
                else placingYard = 0; // it stays ready
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button when Tool != Tool.None:
                UseTool(button.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when Tool != Tool.None:
                Tool = Tool.None;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button:
                dragStart = button.Position;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } button:
                Order(button.Position);
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                PressKey(key.Keycode);
                break;
        }
    }

    private static bool HasAbility(Unit u) => u.Type.Deploys || u.Type.Bomb != null || u.BaseType.DugIn != null || u.Type.Meltdown != null || u.Riders.Count > 0 || u.BaseType.Mount != null;
    private static bool HasAim(Unit u) => u.Type.TeleportSleep > 0 || u.Type.ReplicaTicks > 0;

    private void PressKey(Key key)
    {
        switch (key)
        {
            case Key.H:
                int told = commands.Count;
                foreach (Unit u in Selected().Where(u => u.Type.IsHarvester)) commands.Add(new HarvestCommand(Scenario.Human, u.Id));
                Answer(commands.Skip(told));
                break;
            case Key.O: SendFrigate(); break;
            case Key.J when Map.Alert is { } alert: rig.LookAtGround(alert.X, alert.Y); break;
            case Key.X:
                foreach (Unit u in Selected()) commands.Add(new StopCommand(Scenario.Human, u.Id));
                break;
            case Key.F when Selected().Any(u => HasAbility(u)):
                if (Selected().All(u => u.BaseType.DugIn != null && !u.IsDugIn && !World.CanDigIn(u))) sounds?.Say("CannotDeployHere");
                foreach (Unit u in Selected().Where(HasAbility)) commands.Add(new DeployCommand(Scenario.Human, u.Id));
                break;
            case Key.F when Selected().Any(HasAim): Toggle(Tool.Ability); break;
            case Key.Escape when Placing == null && Tool == Tool.None: Menu.Open(); break;
            case Key.Escape:
                placingYard = 0;
                Tool = Tool.None;
                break;
            case Key.U: Upgrade(true); break;
            case Key.T: Toggle(Tool.Repair); break;
            case Key.V: Toggle(Tool.Sell); break;
            case Key.P when Palace is { } palace && World.IsCharged(palace): Toggle(Tool.Strike); break;
            case Key.B:
                if (World.Buildings.FirstOrDefault(b => b.Owner == Scenario.Human && b.Type.Builds != null) is not { } yard)
                {
                    if (World.Units.FirstOrDefault(u => u.Owner == Scenario.Human && u.Type.Deploys) is { } mobile) SelectOnly(mobile);
                    break;
                }
                SelectOnly(yard);
                break;
            case Key.M: sounds?.ToggleMusic(); break;
            case Key.N: sounds?.ToggleEffects(); break;
            case Key.Space: Paused = !Paused; break;
            case Key.Equal or Key.Plus or Key.KpAdd: Speed = Math.Min(8, Speed * 2); break;
            case Key.Minus or Key.KpSubtract: Speed = Math.Max(0.5, Speed / 2); break;
            case Key.R when World.IsMission && Playing == null: Campaign.Open(); break;
            case Key.R: Restart(); break;
            case Key.G: Menu.Open(); break;
            case Key.F5: Save(SavedGame.Quick); break;
            case Key.F9: LoadSaved(SavedGame.Quick); break;
            case >= Key.Key1 and <= Key.Key9: Train((int)(key - Key.Key1)); break;
        }
    }

    public void Toggle(Tool tool)
    {
        Tool = Tool == tool ? Tool.None : tool;
        placingYard = 0;
    }

    /// <summary>The building that the current tool would act on.</summary>
    private Building? ToolTarget(Vector2 screen) => CellAt(screen) is { } cell && World.Map.BuildingAt(cell) is not 0 and var id &&
        World.Buildings.FirstOrDefault(b => b.Id == id) is { Owner: Scenario.Human, SellingLeft: 0, PackingLeft: 0 } b ? b : null;

    /// <summary>Only where the player has been.</summary>
    public void StrikeAt(Cell cell)
    {
        if (Palace is not { } palace || !World.IsCharged(palace) || !World.Map.Contains(cell) || !World.IsExplored(Scenario.Human, cell)) return;
        commands.Add(new StrikeCommand(Scenario.Human, palace.Id, cell));
        Tool = Tool.None;
    }

    private void UseTool(Vector2 screen)
    {
        if (Tool == Tool.Strike)
        {
            if (CellAt(screen) is { } cell) StrikeAt(cell);
            return;
        }
        if (Tool == Tool.Ability)
        {
            int told = commands.Count;
            foreach (Unit u in Selected().Where(HasAim))
            {
                if (u.Type.TeleportSleep > 0 && CellAt(screen) is { } goal && World.IsExplored(Scenario.Human, goal)) commands.Add(new TeleportCommand(Scenario.Human, u.Id, goal));
                else if (EntityAt(screen) is Unit model && World.CanProject(u, model)) commands.Add(new ProjectCommand(Scenario.Human, u.Id, model.Id));
            }
            if (commands.Count > told) Tool = Tool.None;
            Answer(commands.Skip(told));
            return;
        }
        if (ToolTarget(screen) is not { } b) return;
        commands.Add(Tool == Tool.Sell ? new SellCommand(Scenario.Human, b.Id) : new RepairCommand(Scenario.Human, b.Id, !b.Repairing));
    }

    /// <summary>Shown next to the mouse while a tool is active.</summary>
    public (Vector2 At, string Text)? ToolHint()
    {
        if (Tool == Tool.None) return null;
        if (Tool == Tool.Ability) return (mouse, Selected().Any(u => u.Type.TeleportSleep > 0) ? "Fold space: choose where to" : "Copy: choose a unit");
        if (Tool == Tool.Strike) return (mouse, CellAt(mouse) is { } aim && World.IsExplored(Scenario.Human, aim) ? $"{ToolBar.NameOf(Palace!.Type.Special!)}: choose the target" : "Nobody has been there yet");
        string text = ToolTarget(mouse) is not { } b ? (Tool == Tool.Sell ? "Sell: choose a building" : "Repair: choose a building")
            : Tool == Tool.Sell ? $"Sell {b.Type.Name} for {World.SaleValue(b)}"
            : b.Repairing ? "Stop repairing"
            : b.Health == b.Type.MaxHealth ? "Not damaged"
            : $"Repair {b.Type.Name} for {World.RepairCost(b)}";
        return (mouse, text);
    }

    private void SelectOnly(Entity entity)
    {
        selection.Clear();
        selection.Add(entity.Id);
        foreach (EntityView view in views.Values) view.Selected = view.Entity == entity;
    }

    /// <summary>The construction vehicle that is selected on its own and stands still.</summary>
    private Unit? Deployable => selection.Count == 1 && Selected().FirstOrDefault() is { Type.Deploys: true, NextCell: null, Activity: Activity.Idle } u &&
        World.Players[u.Owner].Yard != null ? u : null;

    /// <summary>With the selected building; without one, the picture with this number in the sidebar.</summary>
    public void Train(int item)
    {
        if (SelectedBuilding is { } b) Train(b, item);
        else if (Sidebar.Active && selection.Count == 0 && Sidebar.Items.ElementAtOrDefault(item) is { } wanted) Sidebar.Order(wanted);
    }

    public void Train(Building b, int item)
    {
        if (b.Type.Sells != null)
        {
            commands.Add(new BuyCommand(Scenario.Human, b.Id, item));
            return;
        }
        if (b.Ready != null && b.Queue[0] == item)
        {
            placingYard = b.Id;
            wallFrom = null;
            Tool = Tool.None;
        }
        else
        {
            commands.Add(new TrainCommand(Scenario.Human, b.Id, item));
            if (b.Ready == null && item < b.Type.ItemCount && World.LockOn(b, item) == OrderLock.None)
                sounds?.Say(b.Type.Produces is { } made && !made[item].CanBeRepaired ? "Training" : "Building"); // infantry cannot be repaired
        }
    }

    /// <summary>The building is centred under the mouse.</summary>
    private static Cell OriginAt(BuildingType type, Cell cell) => new(cell.X - type.Width / 2, cell.Y - type.Height / 2);

    private void Place(Vector2 screen)
    {
        if (Placing is not { } type || CellAt(screen) is not { } cell) return;
        if (type.IsWall)
        {
            if (wallFrom is not { } start)
            {
                if (World.CanPlace(type, cell) && World.IsNearBase(Scenario.Human, type, cell)) wallFrom = cell;
                else sounds?.Say("CannotBuildHere");
                return;
            }
            commands.Add(new PlaceWallCommand(Scenario.Human, placingYard, start, cell));
            placingYard = 0;
            wallFrom = null;
            return;
        }
        Cell origin = OriginAt(type, cell);
        if (!World.CanPlace(type, origin) || !World.IsNearBase(Scenario.Human, type, origin))
        {
            sounds?.Say("CannotBuildHere");
            return; // keep looking for a place
        }
        commands.Add(new PlaceCommand(Scenario.Human, placingYard, origin));
        placingYard = 0;
    }

    public void Upgrade(bool on)
    {
        if (SelectedBuilding is { } b) Upgrade(b, on);
    }

    public void Upgrade(Building b, bool on) => commands.Add(new UpgradeCommand(Scenario.Human, b.Id, on));

    /// <summary>For the self-test: as if it had been clicked.</summary>
    public void IssueSelect(int id)
    {
        selection.Clear();
        selection.Add(id);
    }

    public void SendFrigate()
    {
        if (SelectedBuilding is { } b) SendFrigate(b);
    }

    public void SendFrigate(Building b)
    {
        if (b.Type.Sells == null || World.TradeOf(Scenario.Human) is not { Phase: FrigatePhase.None, Basket.Count: > 0 }) return;
        commands.Add(new SendFrigateCommand(Scenario.Human, b.Id));
        sounds?.Say("OrderPlaced");
    }

    public void CancelTrain(int item)
    {
        if (SelectedBuilding is { } b) CancelTrain(b, item);
    }

    public void CancelTrain(Building b, int item)
    {
        if (b.Type.Sells != null)
        {
            commands.Add(new PutBackCommand(Scenario.Human, b.Id, item));
            return;
        }
        commands.Add(new CancelTrainCommand(Scenario.Human, b.Id, item));
        sounds?.Say("Cancelled");
    }

    private IEnumerable<Unit> Selected() => World.Units.Where(u => selection.Contains(u.Id));

    private static Rect2 BoxBetween(Vector2 a, Vector2 b) => new Rect2(a, b - a).Abs();

    private void Select(Vector2 from, Vector2 to, bool add)
    {
        if (!add) selection.Clear();
        if (from.DistanceTo(to) > ClickPixels)
        {
            Rect2 box = BoxBetween(from, to);
            foreach (EntityView view in views.Values)
                if (view.Entity is Unit { Owner: Scenario.Human } u && u.Type.Carries != Carries.Harvesters && u.Activity != Activity.Falling && view.Carrier == null && !Camera.IsPositionBehind(view.Position) &&
                    box.HasPoint(ScreenPosition(view)))
                    selection.Add(view.Entity.Id);
        }
        else if (EntityAt(to) is { Owner: Scenario.Human } entity and not Building { Type.IsWall: true })
        {
            // Buildings are only ever selected alone.
            if (entity is Building || SelectedBuilding != null) selection.Clear();
            if (!selection.Add(entity.Id) && add) selection.Remove(entity.Id);
        }
        if (selection.Count > 1 && SelectedBuilding is { } building) selection.Remove(building.Id);
        foreach (EntityView view in views.Values) view.Selected = selection.Contains(view.Entity.Id);
        sounds?.Reply(Selected().Select(u => u.Type.Name).ToList(), "Selection");
    }

    private void Order(Vector2 screen)
    {
        int told = commands.Count;
        GiveOrders(screen);
        Answer(commands.Skip(told));
    }

    private void GiveOrders(Vector2 screen)
    {
        var units = Selected().ToList();
        if (SelectedBuilding is { Type: { Produces: not null } or { Sells: not null } } building && CellAt(screen) is { } rally)
        {
            commands.Add(new RallyCommand(Scenario.Human, building.Id, rally));
            return;
        }
        if (SelectedBuilding is { Type.PacksInto: not null } yard)
        {
            // Only for open ground: a stray click on a building must not cost the base its yard.
            if (CellAt(screen) is { } goal && EntityAt(screen) == null && World.Map.CanPass(goal, yard.Type.PacksInto.MoveClass))
                commands.Add(new PackCommand(Scenario.Human, yard.Id, goal));
            return;
        }
        if (units.Count == 0) return;
        if (EntityAt(screen) is Unit passenger && World.CanLift(passenger) &&
            units.Where(u => u.Type.Carries == Carries.Anything && u.Load == null).MinBy(u => Math.Abs(u.Cell.X - passenger.Cell.X) + Math.Abs(u.Cell.Y - passenger.Cell.Y)) is { } carryall)
        {
            commands.Add(new CarryCommand(Scenario.Human, carryall.Id, passenger.Id));
            units.RemoveAll(u => u.Type.Carries != Carries.Nothing);
            if (passenger.Owner == Scenario.Human || units.Count == 0) return;
        }
        if (EntityAt(screen) is Unit patient && units.Where(u => World.CanMend(u, patient)).ToList() is { Count: > 0 } repairers)
        {
            foreach (Unit u in repairers) commands.Add(new MendCommand(Scenario.Human, u.Id, patient.Id));
            return; // whoever else is selected has nothing to do there
        }
        if (EntityAt(screen) is Unit { Type.Seats: > 0 } vehicle && units.Where(u => World.CanBoard(u, vehicle)).ToList() is { Count: > 0 } men)
        {
            foreach (Unit u in men) commands.Add(new BoardCommand(Scenario.Human, u.Id, vehicle.Id));
            return;
        }
        if (EntityAt(screen) is { } target && !World.AreAllies(target.Owner, Scenario.Human))
        {
            foreach (Unit u in units) commands.Add(new AttackCommand(Scenario.Human, u.Id, target.Id));
            return;
        }
        if (CellAt(screen) is not { } cell) return;
        if (World.Map.SpiceAt(cell) > 0)
        {
            foreach (Unit u in units.Where(u => u.Type.IsHarvester)) commands.Add(new HarvestCommand(Scenario.Human, u.Id));
            units.RemoveAll(u => u.Type.IsHarvester);
        }
        foreach (var (unit, goal) in Formation.Spread(World.Map, units, cell, units.Select(u => u.Type.Size).DefaultIfEmpty(1).Max()))
            commands.Add(unit.Load != null ? new SetDownCommand(Scenario.Human, unit.Id, goal) : new MoveCommand(Scenario.Human, unit.Id, goal));
    }

    public Vector2 ScreenPosition(EntityView view) => Camera.UnprojectPosition(view.Position + Vector3.Up * view.Top * 0.4f);

    /// <summary>The unit drawn closest to a screen position, else the building standing there.</summary>
    private Entity? EntityAt(Vector2 screen)
    {
        // Half a tile at the current zoom, but never too small to click.
        float tile = GetViewport().GetVisibleRect().Size.Y / (2f * Mathf.Tan(Mathf.DegToRad(Camera.Fov / 2)) * rig.Distance);
        float closest = float.MaxValue;
        Entity? best = null;
        foreach (EntityView view in views.Values)
        {
            // Our own carryalls for harvesters take no orders and must not get in the way.
            if (view.Entity is not Unit unit || view.Carrier != null || !view.Visible || unit.Activity == Activity.Falling || (unit.Owner == Scenario.Human && unit.Type.Carries == Carries.Harvesters) || Camera.IsPositionBehind(view.Position)) continue;
            float distance = ScreenPosition(view).DistanceTo(screen);
            if (distance > Math.Max(14f, 0.5f * unit.Type.Size * tile) || distance > closest) continue;
            best = view.Entity;
            closest = distance;
        }
        foreach (WormView view in worms.Values)
            if (best == null && view.Visible && view.Worm.CanBeHit && !Camera.IsPositionBehind(view.Position) && Camera.UnprojectPosition(view.Middle).DistanceTo(screen) <= Math.Max(14f, 1.5f * tile)) best = view.Worm;
        if (best != null || CellAt(screen) is not { } cell) return best;
        int id = World.Map.BuildingAt(cell);
        return World.Buildings.FirstOrDefault(b => b.Id == id && World.Knows(Scenario.Human, b));
    }

    /// <summary>Where a point on the screen meets level ground at about the height of what is in view, in tiles. For drawing only.</summary>
    public Vector2 GroundAt(Vector2 screen)
    {
        Vector3 origin = Camera.ProjectRayOrigin(screen), ray = Camera.ProjectRayNormal(screen);
        float far = ray.Y < -0.05f ? (rig.Position.Y - origin.Y) / ray.Y : 200;
        return new Vector2(origin.X + ray.X * far, origin.Z + ray.Z * far);
    }

    /// <summary>A right click on the small map.</summary>
    public void SendTo(Cell cell)
    {
        if (!World.Map.Contains(cell)) return;
        int told = commands.Count;
        var units = Selected().ToList();
        foreach (var (unit, goal) in Formation.Spread(World.Map, units, cell, units.Select(u => u.Type.Size).DefaultIfEmpty(1).Max()))
            commands.Add(unit.Load != null ? new SetDownCommand(Scenario.Human, unit.Id, goal) : new MoveCommand(Scenario.Human, unit.Id, goal));
        Answer(commands.Skip(told));
    }

    public void RadarChanged(bool on)
    {
        if (on && World.Tick > 0) sounds?.PlayAt("RadarOnline", rig.Position);
    }

    private Cell? CellAt(Vector2 screen)
    {
        Vector3 origin = Camera.ProjectRayOrigin(screen), ray = Camera.ProjectRayNormal(screen);
        if (Heights.Hit(origin, ray) is not { } hit) return null;
        var cell = new Cell(Mathf.FloorToInt(hit.X), Mathf.FloorToInt(hit.Z));
        return World.Map.Contains(cell) ? cell : null;
    }
}
