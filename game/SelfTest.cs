using Emperor.Assets;
using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>
/// Plays a short scripted game through real input events, saves screenshots and exits with 0 or 1.
/// Run with: ./play.sh --selftest=/some/folder [--parts=builtin,original,construction,aircraft,carryalls,mending,damage,shots,sound,houses,shields,deviator,promotions,saboteur,eye,stealth,sidebar,import,screen]
/// </summary>
public partial class SelfTest : Node
{
    private readonly Main game;
    private readonly string folder;
    private int failures;

    private readonly string[]? parts;
    private int checks;

    /// <param name="parts">Which to run: builtin, original, construction, aircraft, carryalls, mending, damage, shots, sound, houses, shields, deviator, promotions, saboteur, eye, stealth, sight, worms, saving, infantry, digging, abilities, starport, radar, palace, sides, minor, sidebar, campaign, import, screen. All when left out; separate runs can go side by side.</param>
    public SelfTest(Main game, string folder, string[]? parts = null) => (this.game, this.folder, this.parts) = (game, folder, parts);
    public SelfTest() : this(null!, "") { }

    public override async void _Ready()
    {
        try
        {
            game.Rig.EdgeScroll = false;
            game.OpponentActive = false;
            await Run();
        }
        catch (Exception e)
        {
            failures++;
            GD.PrintErr(e);
        }
        if (checks == 0) failures++; // a misspelt part must not look like success
        GD.Print(failures == 0 ? "SELFTEST PASSED" : $"SELFTEST FAILED ({failures})");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    private async Task Run()
    {
        bool Wanted(string part) => parts == null || parts.Contains(part);
        if (Wanted("builtin")) await BuiltInMap();
        if (!Main.HasGameData) GD.Print("skip original map: no game files");
        else if (Wanted("original")) await OriginalMap();
        if (Wanted("construction")) await Construction();
        if (Wanted("aircraft") && Main.HasGameData) await Aircraft();
        if (Wanted("carryalls") && Main.HasGameData) await Carryalls();
        if (Wanted("mending") && Main.HasGameData) await Mending();
        if (Wanted("damage") && Main.HasGameData) await Damage();
        if (Wanted("shots") && Main.HasGameData) await Shots();
        if (Wanted("sound") && Main.HasGameData) await Sound();
        if (Wanted("houses") && Main.HasGameData) await Houses();
        if (Wanted("shields") && Main.HasGameData) await Shields();
        if (Wanted("deviator") && Main.HasGameData) await Deviating();
        if (Wanted("screen")) await ScreenSizes();
        if (Wanted("promotions") && Main.HasGameData) await Promotions();
        if (Wanted("saboteur") && Main.HasGameData) await Saboteurs();
        if (Wanted("eye") && Main.HasGameData) await EyeInTheSky();
        if (Wanted("stealth") && Main.HasGameData) await Stealth();
        if (Wanted("sight") && Main.HasGameData) await Sights();
        if (Wanted("worms") && Main.HasGameData) await Sandworms();
        if (Wanted("saving") && Main.HasGameData) await Saving();
        if (Wanted("infantry") && Main.HasGameData) await OnFoot();
        if (Wanted("digging") && Main.HasGameData) await Digging();
        if (Wanted("abilities") && Main.HasGameData) await Abilities();
        if (Wanted("starport") && Main.HasGameData) await Trading();
        if (Wanted("radar") && Main.HasGameData) await RadarAndWalls();
        if (Wanted("palace") && Main.HasGameData) await Palaces();
        if (Wanted("sides") && Main.HasGameData) await ManySides();
        if (Wanted("minor") && Main.HasGameData) await MinorHouses();
        if (Wanted("sidebar") && Main.HasGameData) await OriginalSidebar();
        if (Wanted("import")) await ImportingDiscs();
        if (Wanted("campaign") && Main.HasCampaign) await CampaignOfAtreides();
        GD.Print($"fps {Engine.GetFramesPerSecond()}, tick {game.World.Tick}");
    }

    private async Task BuiltInMap()
    {
        await Seconds(1);
        Shot("1-start");
        Check("the help text is on screen", game.Overlay.HelpShown && GetViewport().GetVisibleRect().Encloses(game.Overlay.HelpArea));
        PressKey(Key.F1);
        await Seconds(0.2);
        Shot("1a-no-help");
        Check("F1 hides it", !game.Overlay.HelpShown);
        PressKey(Key.F1);
        await Seconds(0.2);
        Check("and shows it again", game.Overlay.HelpShown);

        await Production();

        var army = game.World.Units.Where(u => u.Owner == Scenario.Human && !u.Type.IsHarvester).ToList();
        var points = army.Select(u => game.ScreenPosition(ViewOf(u))).ToList();
        var from = new Vector2(points.Min(p => p.X) - 15, points.Min(p => p.Y) - 15);
        var to = new Vector2(points.Max(p => p.X) + 15, points.Max(p => p.Y) + 15);
        Mouse(MouseButton.Left, from, true);
        Push(new InputEventMouseMotion { Position = to, GlobalPosition = to });
        await Seconds(0.2);
        Shot("2-box");
        Mouse(MouseButton.Left, to, false);
        Check("dragging a box selects the army", army.All(u => game.IsSelected(u.Id)));

        game.Rig.LookAtGround(24, 24);
        await Seconds(0.2);
        Click(MouseButton.Right, ScreenOf(24.5f, 24.5f));
        await Until(() => army.All(u => u.Activity == Activity.Moving), 2);
        Check("right click on the ground moves the group", army.All(u => u.Activity == Activity.Moving));
        game.Speed = 4;
        await Until(() => army.All(u => u.Activity != Activity.Moving), 30);
        Check("the group arrives around the goal", army.All(u => Math.Abs(u.Cell.X - 24) <= 3 && Math.Abs(u.Cell.Y - 24) <= 3));
        game.Speed = 1;
        await Seconds(0.3);
        Shot("3-arrived");

        Unit tank = army.First(u => u.Type == Scenario.Tank);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(tank)));
        Check("left click selects one unit", game.Selection.SequenceEqual(new[] { tank.Id }));

        // Select everyone again and attack the enemy's first tank.
        from = to = game.ScreenPosition(ViewOf(tank));
        foreach (Unit u in army)
        {
            Vector2 p = game.ScreenPosition(ViewOf(u));
            from = from.Min(p);
            to = to.Max(p);
        }
        Mouse(MouseButton.Left, from - Vector2.One * 15, true);
        Mouse(MouseButton.Left, to + Vector2.One * 15, false);
        Unit prey = game.World.Units.First(u => u.Owner == Scenario.Enemy && u.Type == Scenario.Tank);
        game.Rig.LookAtGround(33, 17);
        await Seconds(0.2);
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(prey)));
        await Until(() => army.All(u => u.AttackTarget == prey.Id), 2);
        Check("right click on an enemy attacks it", army.All(u => u.AttackTarget == prey.Id));
        await Until(() => game.ShotCount > 6, 30);
        Shot("4-battle");
        game.Speed = 4;
        await Until(() => prey.Health == 0, 30);
        Check("the target is destroyed", prey.Health == 0);

        float before = game.Rig.Distance;
        for (int i = 0; i < 12; i++) Click(MouseButton.WheelDown, new Vector2(400, 300));
        Check("the wheel zooms", game.Rig.Distance > before);
        long earned = game.World.Players[Scenario.Human].Credits;
        await Until(() => game.World.Players[Scenario.Human].Credits > earned, 60);
        Check("harvesting earns credits", game.World.Players[Scenario.Human].Credits > earned);
        game.Rig.LookAtGround(24, 26);
        await Seconds(0.3);
        Shot("5-overview");

        game.Speed = 8;
        for (int i = 0; i < 40 && game.Overlay.Banner == ""; i++)
        {
            Entity? enemy = game.World.Units.Cast<Entity>().Concat(game.World.Buildings).FirstOrDefault(e => e.Owner == Scenario.Enemy);
            if (enemy == null) break;
            Vector3 at = ViewOf(enemy).Position;
            game.Rig.LookAtGround(at.X, at.Z);
            await Seconds(0.2);
            if (enemy.Health == 0) continue;
            Click(MouseButton.Right, game.ScreenPosition(ViewOf(enemy)));
            await Until(() => enemy.Health == 0, 8);
        }
        await Seconds(0.3);
        Check("destroying everything wins", game.Overlay.Banner == "Victory");
        Shot("6-victory");
        Push(new InputEventKey { Keycode = Key.R, Pressed = true });
        await Seconds(0.3);
        Check("R restarts", game.Overlay.Banner == "" && game.World.Units.Any(u => u.Owner == Scenario.Enemy) && game.Views.Count() == game.World.Units.Count + game.World.Buildings.Count);

        // Now let the computer play against nobody.
        game.OpponentActive = true;
        game.Speed = 8;
        game.Rig.LookAtGround(13, 31);
        await Until(() => game.Opponent.Waves > 0, 90);
        int buildings = game.World.Buildings.Count(b => b.Owner == Scenario.Human);
        await Until(() => game.World.Buildings.Count(b => b.Owner == Scenario.Human) < buildings, 90);
        Shot("7-under-attack");
        Check("the computer attacks", game.Opponent.Waves > 0);
        await Until(() => game.Overlay.Banner != "", 180);
        await Seconds(0.3);
        Shot("8-defeat");
        Check("the computer beats an idle player", game.Overlay.Banner == "Defeat");
    }

    /// <summary>The same controls on real terrain, where the ground is not flat.</summary>
    private async Task OriginalMap()
    {
        game.OpponentActive = false;
        game.Speed = 1;
        game.Load("M8", fullBase: true);
        await Seconds(1);
        Shot("9-original");
        World world = game.World;
        Check("original types are used", world.Units.Any(u => u.Type.Name == "ATTrike") && world.Buildings.Any(b => b.Type.Name == "HKFactory"));
        Check("the ground has height", !game.Heights.IsFlat);
        Check("the original ground is drawn", game.MapView.Ground is { Mesh: ArrayMesh { } m } && m.GetSurfaceCount() > 10);
        Check("everything has its original model", game.Views.All(v => v.Model != null));
        foreach (string name in new[] { "ATTrike", "ATInfantry", "Harvester", "ATConYard", "HKFactory", "HKBuzzsaw" })
        {
            EntityView shown = game.Views.First(v => (v.Entity is Unit u ? u.Type.Name : ((Building)v.Entity).Type.Name) == name);
            game.Rig.Distance = shown.Entity is Building ? 22 : 8;
            game.Rig.LookAtGround(shown.Position.X, shown.Position.Z);
            await Seconds(0.3);
            Shot("model-" + name);
        }
        game.Rig.Distance = 48;
        game.Rig.LookAtGround(game.World.Units[0].Cell.X, game.World.Units[0].Cell.Y);
        await Seconds(0.3);

        // Click tiles at different heights and see whether the game understands which ones were meant.
        Unit trike = world.Units.First(u => u.Type.Name == "ATTrike");
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(trike)));
        Check("units on a plateau can be selected", game.Selection.SequenceEqual(new[] { trike.Id }));
        var goals = Enumerable.Range(0, world.Map.CellCount).Select(world.Map.CellAt)
            .Where(c => Math.Abs(c.X - trike.Cell.X) + Math.Abs(c.Y - trike.Cell.Y) > 8 && c.Y > 5 && c.Y < world.Map.Height - 5 &&
                world.Map.TerrainAt(c) is Terrain.Sand or Terrain.Rock or Terrain.Ramp && world.Map.TerrainAt(new Cell(c.X, c.Y + 1)) != Terrain.Cliff && world.Map.BuildingAt(c) == 0 && world.OccupantAt(c) == 0)
            .GroupBy(c => (int)(game.Heights.At(c.X + 0.5f, c.Y + 0.5f) * 2)).Select(g => g.ElementAt(g.Count() / 2)).ToList();
        int right = 0;
        foreach (Cell goal in goals)
        {
            game.Rig.LookAtGround(goal.X, goal.Y);
            await Seconds(0.3);
            Click(MouseButton.Right, ScreenOf(goal.X + 0.5f, goal.Y + 0.5f));
            await Seconds(0.3);
            if (goal == goals[0])
            {
                await Until(() => ViewOf(trike).Model!.Playing == "Move", 3);
                ModelView model = ViewOf(trike).Model!;
                Check("moving plays the move animation", model is { Playing: "Move", Frame: >= 92 and <= 105 });
                if (model.Playing != "Move") GD.Print($"     {model.Playing} {model.Frame}, {trike.Activity}, next {trike.NextCell}");
            }
            if (trike.Target == goal) right++;
            else GD.Print($"     clicked {goal}, got {trike.Target}");
        }
        Check($"clicks land on the right tile at {goals.Count} heights", goals.Count > 1 && right == goals.Count);

        await OriginalBattle();

        Building factory = world.Buildings.First(b => b.Type.Name == "ATFactory");
        game.Rig.LookAtGround(factory.Origin.X, factory.Origin.Y);
        await Seconds(0.3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(factory)));
        await Seconds(0.3);
        Check("the original factory lists its vehicles", OfferedBy(factory) > 5 && MenuFits());
        Shot("10-original-factory");
        // Counted by type: harvesters leave the map and come back while carryalls take them around.
        int Trained() => world.Units.Count(u => u.Owner == Scenario.Human && u.Type == factory.Type.Produces![0]);
        int units = Trained();
        Push(new InputEventKey { Keycode = Key.Key1, Pressed = true });
        game.Speed = 8;
        await Until(() => Trained() > units, 30);
        Check("it builds one", Trained() == units + 1);
        long credits = world.Players[Scenario.Human].Credits;
        await Until(() => world.Players[Scenario.Human].Credits > credits, 120);
        Check("harvesting works on the original map", world.Players[Scenario.Human].Credits > credits);
        game.Rig.Distance = 90;
        await Seconds(0.3);
        Shot("11-original-far");
        game.Speed = 1;
        await Seconds(2);
    }

    /// <summary>Infantry against infantry: they must be seen to shoot, and to fall.</summary>
    private async Task OriginalBattle()
    {
        World world = game.World;
        var squad = world.Units.Where(u => u.Owner == 0 && u.Type.Name == "ATInfantry").ToList();
        Unit prey = world.Units.First(u => u.Owner == 1 && u.Type.Name == "HKLightInf");
        foreach (Unit u in squad) game.Issue(new AttackCommand(u.Owner, u.Id, prey.Id));
        game.Speed = 8;
        await Until(() => squad.Any(u => world.Units.Any(e => e.Owner == 1 && Near(u, e, 14))), 120);
        game.Speed = 1;
        game.Rig.Distance = 14;
        bool fired = false;
        for (ulong end = Time.GetTicksMsec() + 60_000; (game.Fallen == null || !fired) && Time.GetTicksMsec() < end;)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            EntityView? shooter = game.Views.FirstOrDefault(v => v.Entity is Unit { Type.Name: "ATInfantry" or "HKLightInf" } && v.Model is { Playing: "Fire 0" });
            if (shooter == null || fired) continue;
            fired = true;
            game.Rig.LookAtGround(shooter.Position.X, shooter.Position.Z);
            await Seconds(0.2);
            Shot("12-original-firing");
        }
        Check("infantry plays its firing animation", fired);
        Check("infantry falls over when killed", game.Fallen?.Model is { Playing: "Shot 1" });
        if (game.Fallen is { } fallen)
        {
            game.Rig.LookAtGround(fallen.Position.X, fallen.Position.Z);
            await Seconds(1.2);
            Shot("13-original-fallen");
            await Seconds(4);
            Check("the body disappears", !IsInstanceValid(fallen));
        }
        game.Rig.Distance = 48;

        int built = 0;
        var missing = new List<string>();
        ulong start = Time.GetTicksMsec();
        foreach (string type in game.Models!.Types)
        {
            if (game.Models.For(type, 0) is not { } data) { missing.Add(type); continue; }
            ModelView view = game.Models.Show(data, 0);
            foreach (string name in data.Model.Animations.Keys) { view.Play(name); view.Advance(0.3); }
            view.Free();
            built++;
        }
        GD.Print($"     {built} models in {Time.GetTicksMsec() - start} ms, without a file: {string.Join(' ', missing)}");
        Check("every model can be shown", built > 200);

        // One soldier in several poses on open ground, to look at.
        var poses = new List<ModelView>();
        Vector3 middle = game.Views.First(v => v.Entity is Building { Type.Name: "ATConYard" }).Position + new Vector3(0, 0, 9);
        foreach (var (name, part) in new[] { ("Stationary", 0.0), ("Move", 0.3), ("Move", 0.7), ("Fire 0", 0.5), ("Shot 1", 0.4), ("Shot 1", 1.0) })
        {
            ModelData soldier = game.Models.For("ATInfantry", 0)!;
            ModelView view = game.Models.Show(soldier, 0);
            XbfAnimation range = soldier.Model.Animations[name][0];
            game.AddChild(view);
            view.Position = game.Heights.OnGround(middle.X - 2.5f + poses.Count, middle.Z);
            view.Play(name, once: true);
            view.Advance(part * (range.End - range.Start) / ModelView.FrameRate);
            poses.Add(view);
        }
        game.Rig.Distance = 8;
        game.Rig.LookAtGround(middle.X, middle.Z);
        await Seconds(0.3);
        Shot("14-poses");
        foreach (ModelView view in poses) view.QueueFree();
        game.Rig.Distance = 48;

        static bool Near(Unit a, Unit b, int tiles) => Math.Max(Math.Abs(a.Cell.X - b.Cell.X), Math.Abs(a.Cell.Y - b.Cell.Y)) <= tiles;
    }

    /// <summary>From a construction yard to a harvesting base, by mouse and keyboard only.</summary>
    private async Task Construction()
    {
        game.OpponentActive = false;
        game.Speed = 1;
        game.Load(Main.HasGameData ? "M8" : Main.BuiltIn);
        await Seconds(0.5);
        World world = game.World;
        Player me = world.Players[Scenario.Human];
        Building yard = Main.HasGameData ? await Deploying() : world.Buildings.First(b => b.Owner == Scenario.Human && b.Type.Builds != null);
        var builds = yard.Type.Builds!;
        int plant = builds.ToList().FindIndex(t => t.PowerGenerated > 0), refinery = builds.ToList().FindIndex(t => t.Dock != null);
        Push(new InputEventKey { Keycode = Key.B, Pressed = true });
        await Seconds(0.3);
        Check("B opens the construction yard", game.SelectedBuilding == yard && OfferedBy(yard) == builds.Count && MenuFits());
        if (Main.HasGameData) Check("the refinery is locked without a windtrap", IsLocked(refinery));
        Shot("15-yard");

        async Task<Building?> Build(int item, string shot)
        {
            Click(MouseButton.Left, ButtonOf(item));
            game.Speed = 8;
            await Until(() => yard.Ready != null, 60);
            game.Speed = 1;
            await Seconds(0.3);
            Click(MouseButton.Left, ButtonOf(item));
            await Seconds(0.2);
            Check($"{builds[item].Name}: a finished building follows the mouse", game.Placing == builds[item]);

            game.Rig.Distance = 48;
            game.Rig.LookAtGround(yard.Origin.X, yard.Origin.Y);
            await Seconds(0.2);
            Vector2 middle = ScreenOf(yard.Origin.X + yard.Type.Width / 2f, yard.Origin.Y + yard.Type.Height / 2f);
            Push(new InputEventMouseMotion { Position = middle, GlobalPosition = middle });
            await Seconds(0.2);
            Shot(shot + "-blocked");
            int before = world.Buildings.Count;
            Click(MouseButton.Left, middle);
            await Seconds(0.3);
            Check("it cannot stand on the yard", world.Buildings.Count == before && game.Placing != null);

            Cell site = Placement.Find(world, builds[item], new Cell(yard.Origin.X + 2, yard.Origin.Y + 5), 1, 25, c => world.IsNearBase(Scenario.Human, builds[item], c))!.Value;
            Vector2 at = ScreenOf(site.X + builds[item].Width / 2 + 0.5f, site.Y + builds[item].Height / 2 + 0.5f);
            Push(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await Seconds(0.2);
            Shot(shot + "-outline");
            Click(MouseButton.Left, at);
            await Until(() => world.Buildings.Count > before, 3);
            Building? built = world.Buildings.Count > before ? world.Buildings[^1] : null;
            Check("a click puts it where the outline was", built?.Type == builds[item] && built.Origin == site && game.Placing == null);
            if (built == null) return null;
            await Seconds(0.8);
            Shot(shot + "-rising");
            if (Main.HasGameData) Check("it is seen going up", ViewOf(built).Rising != null);
            await Until(() => ViewOf(built).Rising == null, 10);
            Check("then the finished building stands", ViewOf(built).Rising == null && ViewOf(built).Model?.Visible != false);
            return built;
        }

        int power = me.PowerGenerated;
        await Build(plant, "16-windtrap");
        Check("the windtrap gives power", me.PowerGenerated > power);
        int harvesters = world.Units.Count(u => u.Type.IsHarvester && u.Owner == Scenario.Human);
        await Build(refinery, "17-refinery");
        await Until(() => world.Units.Count(u => u.Type.IsHarvester && u.Owner == Scenario.Human) > harvesters, 3);
        Check("the refinery comes with a harvester", world.Units.Count(u => u.Type.IsHarvester && u.Owner == Scenario.Human) == harvesters + 1);
        long credits = me.Credits;
        game.Speed = 8;
        await Until(() => me.Credits > credits, 120);
        Check("the new base earns credits", me.Credits > credits);
        game.Speed = 1;
        Shot("18-base");
        await RepairAndSell();
        if (!Main.HasGameData) return;
        await Upgrades();
        foreach (string map in new[] { "M1", "M14", "M24" }) // other light and other ground
        {
            game.Load(map);
            game.Rig.Distance = 60;
            await Seconds(0.5);
            Shot("19-map-" + map);
        }
    }

    /// <summary>Large windows, full screen and the menu's way out. Full screen needs a window manager, so it is only checked if there is one.</summary>
    private async Task ScreenSizes()
    {
        game.OpponentActive = false;
        await Seconds(0.5);
        Window window = GetWindow();
        Vector2 small = GetViewport().GetVisibleRect().Size;
        Check("a small window is not enlarged, and the help stays clear of the buttons", window.ContentScaleFactor == 1 && !game.Tools.GetGlobalRect().Intersects(game.Overlay.HelpArea));
        window.Size = new Vector2I(1920, 1200);
        await Seconds(0.5);
        Check($"a large one is ({window.Size}, x{window.ContentScaleFactor:F2})", window.ContentScaleFactor > 1.3f && GetViewport().GetVisibleRect().Size.X >= small.X);
        Unit unit = game.World.Units.First(u => u.Owner == Scenario.Human);
        game.Rig.LookAtGround(unit.Cell.X + 0.5f, unit.Cell.Y + 3);
        await Seconds(0.3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(unit)));
        await Seconds(0.3);
        Check("clicks still hit what is under the mouse", game.Selection.SequenceEqual(new[] { unit.Id }));
        Check("everything is on screen", GetViewport().GetVisibleRect().Encloses(game.Overlay.HelpArea) && GetViewport().GetVisibleRect().Encloses(game.Tools.GetGlobalRect()));
        Shot("100-large");
        Push(new InputEventKey { Keycode = Key.Escape, Pressed = true });
        await Seconds(0.3);
        Check("Esc opens the menu", game.Menu.Visible && GetViewport().GetVisibleRect().Encloses(game.Menu.Leave.GetGlobalRect()) && game.Menu.Start.Visible == Main.HasGameData);
        Shot("101-menu");
        Push(new InputEventKey { Keycode = Key.F11, Pressed = true });
        await Seconds(1);
        Check("F11 asks for full screen and keeps the mouse in", game.Screen.Full && Input.MouseMode == Input.MouseModeEnum.Confined && game.Menu.FullScreen.ButtonPressed);
        if (OS.HasEnvironment("EMPEROR_WINDOW_MANAGER")) // tells that there is one
        {
            Check($"it fills the screen ({window.Size} of {DisplayServer.ScreenGetSize()})", window.Size == DisplayServer.ScreenGetSize());
            Shot("102-full");
        }
        Click(MouseButton.Left, game.Menu.FullScreen.GetGlobalRect().GetCenter());
        await Seconds(1);
        Check("the menu leads back to a window", !game.Screen.Full && Input.MouseMode == Input.MouseModeEnum.Visible && window.Mode == Window.ModeEnum.Windowed);
        Push(new InputEventKey { Keycode = Key.Escape, Pressed = true });
        await Seconds(0.3);
        Check("Esc closes the menu", !game.Menu.Visible);
        window.Size = new Vector2I(1280, 720);
        await Seconds(0.5);
    }

    /// <summary>The way in for the original's files. Set EMPEROR_DISCS to the image of a disc, with the others beside it, to import them for real.</summary>
    private async Task ImportingDiscs()
    {
        game.OpponentActive = false;
        ImportScreen screen = game.Import;
        screen.Target = Path.Combine(folder, "imported");
        if (Directory.Exists(screen.Target)) Directory.Delete(screen.Target, true);
        screen.Open();
        await Until(() => !screen.Busy, 20);
        await Seconds(0.3);
        Shot("110-import");
        Check("the import fits on the screen and the game stands still", game.InMenu && new Control[] { screen.Choose, screen.Import, screen.Leave, screen.Quit }.All(c => GetViewport().GetVisibleRect().Encloses(c.GetGlobalRect())));
        if (screen.Found.Count == 0) Check("without discs there is nothing to import", screen.Import.Disabled);
        string odd = Path.Combine(folder, "odd");
        Directory.CreateDirectory(odd);
        File.WriteAllText(Path.Combine(odd, "holiday.iso"), "not a disc");
        screen.Search([Path.Combine(odd, "holiday.iso")], true);
        await Until(() => !screen.Busy, 20);
        await Seconds(0.2);
        Check("another file is refused with a reason", screen.State.Text.StartsWith("None of"));
        Shot("111-not-a-disc");
        if (OS.GetEnvironment("EMPEROR_DISCS") is { Length: > 0 } discs)
        {
            screen.Search([discs], true);
            await Until(() => !screen.Busy, 30);
            await Seconds(0.2);
            Check("one image leads to all four", screen.Found.Count == 4 && !screen.Import.Disabled);
            Shot("112-found");
            Click(MouseButton.Left, screen.Import.GetGlobalRect().GetCenter());
            await Seconds(0.4);
            Shot("113-importing");
            Check("it can be stopped", screen.Busy);
            Click(MouseButton.Left, screen.Leave.GetGlobalRect().GetCenter());
            await Until(() => !screen.Busy, 30);
            await Seconds(0.2);
            Check("which leaves nothing behind", screen.Visible && !Directory.Exists(screen.Target) && !Directory.Exists(screen.Target + ".importing"));
            Click(MouseButton.Left, screen.Import.GetGlobalRect().GetCenter());
            await Until(() => !screen.Busy, 200);
            await Seconds(0.3);
            Shot("114-imported");
            Check("all discs are imported", Enumerable.Range(1, 4).All(n => DiscImport.Has(screen.Target, n)) && screen.Import.Disabled);
            Directory.Delete(screen.Target, true);
        }
        else GD.Print("skip importing real discs: EMPEROR_DISCS is not set");
        PressKey(Key.Escape);
        await Seconds(0.2);
        Check("Esc leads back to the game", !game.InMenu);
    }

    /// <summary>A tank earns its chevrons.</summary>
    private async Task Promotions()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Harkonnen, enemy: House.Atreides);
        await Seconds(0.5);
        World world = game.World;
        UnitType Type(string name) => world.Buildings.SelectMany(b => b.Type.Produces ?? []).First(u => u.Name == name);
        var types = world.Buildings.SelectMany(b => b.Type.Produces ?? []).Distinct().ToList();
        Check("armed units can rise three levels", types.Where(t => t.Promotions!.Count > 0).All(t => t.Promotions!.Count == 3 && t.Weapon != null) && types.Count(t => t.Promotions!.Count == 3) > 10);
        UnitType assault = Type("HKAssault");
        Check("the Assault Tank's levels are the rules'", assault.Promotions!.SequenceEqual(new Promotion[] { new(10, ExtraDamage: 25), new(24, SelfRepair: 1), new(48, ExtraDamage: 50, ExtraArmour: 50) }));
        for (int level = 1; level <= 3; level++) Check($"there is a picture for level {level}", game.Models!.Chevrons(level) != null);
        Cell open = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 20).First(c => Placement.Around(c, 7).All(n => world.Map.CanPass(n, MoveClass.Vehicle) && world.OccupantAt(n) == 0));
        Unit tank = world.AddUnit(world.Players[Scenario.Human], assault, open);
        game.Rig.Distance = 14;
        game.Rig.LookAtGround(open.X, open.Y);
        for (int level = 1; level <= 3; level++)
        {
            int points = assault.Promotions![level - 1].Score - tank.Experience;
            world.AddUnit(world.Players[Scenario.Enemy], Type("HKAssault") with { Weapon = null, Second = null, MaxHealth = 1, Score = points }, new Cell(open.X, open.Y - 3));
            await Until(() => tank.Level == level, 20);
            Check($"level {level}", tank.Level == level);
            await Seconds(0.4);
            Shot($"98-level-{level}");
            await Seconds(2); // the next one is not heard while this one still sounds
        }
        Check("the best ones are stronger", tank.Type is { SelfRepair: 1, DamageTaken: 50 } && tank.Type.Weapon!.Damage == assault.Weapon!.Damage * 3 / 2);
        if (Sounds.Available(Main.GameData)) Check("each promotion is heard", game.Sounds!.Played.GetValueOrDefault("VeteranUpgrade") >= 3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(tank)));
        await Seconds(0.3);
        Check("the status names the level", game.StatusText().Contains("level 3"));
    }

    /// <summary>One saboteur is trained, two blow up a building, one is shot and one goes off on the spot.</summary>
    private async Task Saboteurs()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Ordos, enemy: House.Harkonnen);
        await Seconds(0.5);
        World world = game.World;
        Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
        Building barracks = world.Buildings.First(b => b.Type.Name == "ORBarracks");
        UnitType saboteur = barracks.Type.Produces!.First(t => t.Name == "ORSaboteur");
        Check("the saboteur's values are the rules'", saboteur is { Cost: 150, TechLevel: 5, NeedsUpgrade: true, MaxHealth: 600, Weapon: null, CanBeDeviated: false, Bomb: { Damage: 3000, BlastRadius: 3 * World.CellSize, Fades: false }, DeathBlast: { Damage: 1500, BlastRadius: World.CellSize } });
        Check("only the Ordos have one", world.Buildings.Where(b => b.Owner == Scenario.Enemy).SelectMany(b => b.Type.Produces ?? []).All(t => t.Bomb == null));

        Vector3 home = ViewOf(barracks).Position;
        game.Rig.Distance = 18;
        game.Rig.LookAtGround(home.X, home.Z);
        await Seconds(0.3);
        Click(MouseButton.Left, ScreenOf(barracks.Origin.X + 2.5f, barracks.Origin.Y + 5.5f));
        await Seconds(0.2);
        int item = barracks.Type.Produces!.ToList().IndexOf(saboteur);
        Check("he needs the upgrade", game.SelectedBuilding == barracks && IsLocked(item));
        PressKey(Key.U);
        game.Speed = 8;
        await Until(() => barracks.Upgraded, 30);
        await Seconds(0.2);
        Shot("99-barracks");
        PressKey(Key.Key1 + item);
        await Until(() => world.Units.Any(u => u.Type == saboteur), 30);
        game.Speed = 1;
        Check("he can be trained", world.Units.Any(u => u.Type == saboteur && u.Owner == Scenario.Human));

        BuildingType target = world.Players[Scenario.Enemy].Yard!.Builds!.First(b => b.Name == "HKBarracks");
        var middle = new Cell(world.Map.Width / 2, world.Map.Height / 2);
        bool Free(Cell c) => world.Map.CanPass(c, MoveClass.Vehicle) && world.OccupantAt(c) == 0;
        Cell site = Placement.Around(middle, 60).First(c => world.CanPlace(target, c) && Enumerable.Range(1, 9).All(i => Free(new Cell(c.X - i, c.Y + 5)) && Free(new Cell(c.X - i, c.Y + 7))));
        Building victim = world.AddBuilding(enemy, target, site);
        Unit first = world.AddUnit(me, saboteur, new Cell(site.X - 5, site.Y + 5)), second = world.AddUnit(me, saboteur, new Cell(site.X - 9, site.Y + 7));
        game.Rig.Distance = 20;
        game.Rig.LookAtGround(site.X, site.Y + 5);
        await Seconds(0.4);
        Shot("100-saboteurs");
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(first)));
        await Seconds(0.2);
        Check("he can be selected", game.IsSelected(first.Id) && game.StatusText().Contains("ORSaboteur"));
        Vector2 there = ScreenOf(victim.Origin.X + target.Width / 2f, victim.Origin.Y + target.Height / 2f);
        Click(MouseButton.Right, there);
        await Until(() => first.AttackTarget == victim.Id, 2);
        Check("right click sends him", first.AttackTarget == victim.Id);
        game.Speed = 0.5;
        int flashes = game.FlashCount;
        await Until(() => first.NextCell is { } n && !world.Map.CanPass(n, MoveClass.Infantry), 20);
        Shot("101-entering");
        await Until(() => first.Health == 0, 10);
        game.Speed = 1;
        await Seconds(0.4);
        Shot("102-explosion");
        await Seconds(0.5);
        Shot("103-explosion");
        Check("he dies and does 70% of 3000 damage", first.Health == 0 && victim.Health == target.MaxHealth - 2100);
        Check("the explosion is seen", game.FlashCount == flashes + 1);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(second)));
        Click(MouseButton.Right, there);
        await Until(() => victim.Health == 0, 20);
        await Seconds(0.4);
        Shot("104-destroyed");
        Check("the second one brings it down", !world.Buildings.Contains(victim));
        await Seconds(2);

        Cell open = Placement.Around(middle, 60).First(c => Placement.Around(c, 7).All(Free));
        UnitType gun = world.Buildings.SelectMany(b => b.Type.Produces ?? []).First(t => t.Name == "HKBuzzsaw");
        Unit doomed = world.AddUnit(me, saboteur with { MaxHealth = 1 }, open), witness = world.AddUnit(enemy, gun with { Weapon = null }, new Cell(open.X + 1, open.Y));
        game.Rig.Distance = 14;
        game.Rig.LookAtGround(open.X, open.Y);
        await Seconds(0.3);
        flashes = game.FlashCount;
        Unit killer = world.AddUnit(enemy, gun, new Cell(open.X + 5, open.Y));
        await Until(() => doomed.Health == 0, 10);
        await Seconds(0.5);
        Shot("105-shot");
        Check("when shot he still goes off", game.FlashCount > flashes && witness.Health < witness.Type.MaxHealth && witness.Health >= witness.Type.MaxHealth - 1500);
        game.Issue(new MoveCommand(Scenario.Enemy, killer.Id, new Cell(open.X + 7, open.Y + 7)));
        await Seconds(1);

        Unit last = world.AddUnit(me, saboteur with { MaxHealth = 60000 }, new Cell(open.X - 2, open.Y));
        await Seconds(0.2);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(last)));
        PressKey(Key.F);
        await Until(() => ViewOf(last).Model!.Playing == "Deploy Gun", 2);
        await Seconds(0.7);
        Shot("106-priming");
        await Until(() => last.Health == 0, 5);
        Check("F blows him up on the spot", last.Health == 0);
        await Seconds(0.3);
        Shot("107-on-the-spot");
        if (Sounds.Available(Main.GameData))
        {
            int Played(string name) => game.Sounds!.Played.GetValueOrDefault(name);
            Check("he answers and is heard priming his bomb", Played("ORSaboteurSelection") > 0 && Played("ORSaboteurAttack") > 1 && Played("SaboteurPrime") > 0);
        }
    }

    /// <summary>One is built, one goes off above a building and its pilot falls into it, one goes off over open ground and one is shot down.</summary>
    private async Task EyeInTheSky()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Ordos, enemy: House.Harkonnen);
        await Seconds(0.5);
        World world = game.World;
        Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
        var middle = new Cell(world.Map.Width / 2, world.Map.Height / 2);
        BuildingType hangarType = me.Yard!.Builds!.First(b => b.Name == "ORHanger");
        UnitType eye = hangarType.Produces!.First(t => t.Name == "OREITS");
        Check("its values are the rules'", eye is { Cost: 2000, BuildTicks: 499, TechLevel: 5, NeedsUpgrade: true, MaxHealth: 1750, Weapon: null, MoveClass.Flies: true, Bomb: { Damage: 400, BlastRadius: 2 * World.CellSize }, Pilot.Name: "ORSaboteur" });
        Check("only the Ordos have one", enemy.Yard!.Builds!.SelectMany(b => b.Produces ?? []).All(t => t.Bomb == null));

        Building hangar = world.Buildings.FirstOrDefault(b => b.Type.Name == "ORHanger" && b.Owner == Scenario.Human) ??
            world.AddBuilding(me, hangarType, Placement.Around(world.Buildings.First(b => b.Owner == Scenario.Human).Origin, 40).First(c => world.CanPlace(hangarType, c)));
        await Seconds(0.3);
        Vector3 home = ViewOf(hangar).Position;
        game.Rig.Distance = 20;
        game.Rig.LookAtGround(home.X, home.Z);
        await Seconds(0.3);
        Click(MouseButton.Left, ScreenOf(hangar.Origin.X + 3.5f, hangar.Origin.Y + 5.5f));
        await Seconds(0.2);
        int item = hangarType.Produces!.ToList().IndexOf(eye);
        Check("it needs the upgrade", game.SelectedBuilding == hangar && IsLocked(item));
        PressKey(Key.U);
        game.Speed = 8;
        await Until(() => hangar.Upgraded, 30);
        await Seconds(0.2);
        PressKey(Key.Key1 + item);
        await Until(() => world.Units.Any(u => u.Type == eye), 40);
        game.Speed = 1;
        await Seconds(0.4);
        Shot("120-built");
        Check("it can be built", world.Units.Any(u => u.Type == eye && u.Owner == Scenario.Human));

        bool Free(Cell c) => world.Map.CanPass(c, MoveClass.Vehicle) && world.OccupantAt(c) == 0;
        BuildingType target = enemy.Yard.Builds!.First(b => b.Name == "HKBarracks");
        Cell site = Placement.Around(middle, 60).First(c => world.CanPlace(target, c));
        Building victim = world.AddBuilding(enemy, target, site);
        Unit plane = world.AddUnit(me, eye, new Cell(site.X - 4, site.Y + 3));
        game.Rig.Distance = 20;
        game.Rig.LookAtGround(site.X + 1, site.Y + 3);
        await Seconds(0.5);
        Shot("121-approach");
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(plane)));
        await Seconds(0.2);
        Check("it can be selected", game.IsSelected(plane.Id) && game.StatusText().Contains("F: blow up here"));
        Click(MouseButton.Right, ScreenOf(site.X + target.Width / 2f, site.Y + target.Height / 2f));
        await Until(() => plane.AttackTarget == victim.Id, 2);
        Check("right click sends it", plane.AttackTarget == victim.Id);
        int flashes = game.FlashCount;
        await Until(() => plane.Health == 0, 20);
        await Seconds(0.3);
        Shot("122-explosion");
        Unit? pilot = world.AllUnits.FirstOrDefault(u => u.Type.Name == "ORSaboteur" && u.Activity == Activity.Falling);
        Check("it goes off above the building", plane.Health == 0 && victim.Health == target.MaxHealth - 280 && game.FlashCount > flashes);
        await Seconds(1);
        Shot("123-parachute");
        Check("the pilot hangs on a parachute", pilot != null && ViewOf(pilot).HasParachute && ViewOf(pilot).Position.Y > ViewOf(victim).Position.Y + 0.5f);
        EntityView hanging = ViewOf(pilot!);
        await Until(() => pilot!.Health == 0, 6);
        Check("the parachute goes with him", !GodotObject.IsInstanceValid(hanging) || !hanging.HasParachute);
        await Seconds(0.4);
        Shot("124-inside");
        Check("he falls into the building and blows it up from inside", pilot!.Health == 0 && victim.Health == Math.Max(0, target.MaxHealth - 280 - 2100));
        await Seconds(1);

        Cell open = Placement.Around(middle, 60).First(c => Placement.Around(c, 7).All(Free));
        Unit second = world.AddUnit(me, eye, open);
        game.Rig.Distance = 16;
        game.Rig.LookAtGround(open.X, open.Y);
        await Seconds(0.3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(second)));
        PressKey(Key.F);
        await Until(() => second.Health == 0, 2);
        Check("F sets it off on the spot", second.Health == 0);
        await Until(() => world.Units.Any(u => u.Type.Name == "ORSaboteur"), 6);
        Unit? landed = world.Units.FirstOrDefault(u => u.Type.Name == "ORSaboteur");
        await Seconds(0.3);
        Shot("125-landed");
        Check("the pilot lands and waits for orders", landed is { Activity: Activity.Idle } && !ViewOf(landed).HasParachute);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(landed!)));
        await Seconds(0.1);
        Check("he can be selected", game.IsSelected(landed!.Id));
        if (Sounds.Available(Main.GameData))
        {
            int Played(string name) => game.Sounds!.Played.GetValueOrDefault(name);
            Check("its pilot answers, and the drop is heard", Played("OREITSSelection") > 0 && Played("OREITSAttack") > 0 && Played("EyeInTheSkyDeploy") > 1);
        }

        Unit third = world.AddUnit(me, eye with { MaxHealth = 1 }, new Cell(open.X - 3, open.Y - 3));
        world.AddUnit(enemy, enemy.Yard.Builds!.SelectMany(b => b.Produces ?? []).First(t => t.HitsAir && !t.MoveClass.Flies), new Cell(open.X - 1, open.Y - 5));
        await Until(() => third.Health == 0, 15);
        await Seconds(0.2);
        Check("shot down, it takes its pilot along", third.Health == 0 && !world.AllUnits.Any(u => u.Activity == Activity.Falling));
    }

    /// <summary>Our own hidden units shimmer, the enemy's are gone until somebody finds them.</summary>
    /// <summary>An open place, that far in each direction, near the middle of the map.</summary>
    private static Cell OpenPlace(World world, int radius) => Placement.Around(new(world.Map.Width / 2, world.Map.Height / 2), 60).First(c =>
        Enumerable.Range(-radius, 2 * radius + 1).All(x => Enumerable.Range(-radius, 2 * radius + 1).All(y => new Cell(c.X + x, c.Y + y) is var n && world.Map.CanPass(n, MoveClass.Vehicle) && world.OccupantAt(n) == 0 && world.Map.BuildingAt(n) == 0)));

    private async Task OnFoot()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Harkonnen, enemy: House.Atreides);
        World world = game.World;
        Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
        UnitType Mine(string name) => me.Yard!.Builds!.SelectMany(b => b.Produces ?? []).First(u => u.Name == name);
        UnitType Theirs(string name) => enemy.Yard!.Builds!.SelectMany(b => b.Produces ?? []).First(u => u.Name == name);
        Check("the rules' values", world.Infantry == new InfantryRules(5, 200) && Mine("HKAssault").Crushes && Theirs("ATInfantry") is { Crushable: true, CanBePinned: true, Crushes: false } && !Theirs("ATKindjal").CanBePinned);
        Cell middle = OpenPlace(world, 6);
        game.Rig.Distance = 16;
        game.Rig.LookAtGround(middle.X, middle.Y);
        Unit tank = world.AddUnit(me, Mine("HKAssault") with { Weapon = null, Second = null }, new(middle.X - 4, middle.Y));
        Unit man = world.AddUnit(enemy, Theirs("ATInfantry") with { Weapon = null }, middle);
        await Seconds(0.4);
        game.Issue(new MoveCommand(me.Id, tank.Id, new(middle.X + 4, middle.Y)));
        await Until(() => !world.Units.Contains(man), 10);
        await Seconds(0.2);
        Shot("170-run-over");
        Check("a tank runs over a soldier", man.Crushed && game.Fallen?.Model is { Playing: "Run Over 1" });
        await Until(() => tank.Activity == Activity.Idle, 10);
        Check("and drives on", tank.Cell == new Cell(middle.X + 4, middle.Y));
        Unit under = world.AddUnit(enemy, Theirs("ATInfantry") with { Weapon = null, MaxHealth = 100000 }, middle);
        world.AddUnit(me, Mine("HKLightInf"), new(middle.X - 3, middle.Y));
        await Until(() => world.IsPinned(under), 20);
        await Seconds(0.2);
        Shot("171-pinned");
        Check("fire pins him down", world.IsPinned(under));

        // An engineer takes the barracks, by a right click on them.
        Building prize = world.Buildings.First(b => b.Owner == enemy.Id && b.Type.Name == "ATBarracks");
        Cell door = Placement.Around(prize.Origin, 12).First(c => Math.Abs(c.X - prize.Origin.X) + Math.Abs(c.Y - prize.Origin.Y) > 7 && world.Map.CanPass(c, MoveClass.Infantry) && world.OccupantAt(c) == 0 && world.Map.BuildingAt(c) == 0);
        Unit engineer = world.AddUnit(me, Mine("HKEngineer"), door);
        game.Rig.Distance = 30;
        game.Rig.LookAtGround(prize.Origin.X, prize.Origin.Y);
        await Seconds(0.4);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(engineer)));
        await Seconds(0.2);
        Check("an engineer can be selected", game.IsSelected(engineer.Id));
        Shot("172-engineer");
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(prize)));
        await Until(() => prize.Owner == me.Id, 25);
        await Seconds(0.3);
        Shot("173-captured");
        Check("he takes the enemy's barracks", prize.Owner == me.Id && !world.Units.Contains(engineer) && ViewOf(prize) is { Rising: null, Model: not null });
        Check("and that is announced", game.Sounds == null || game.Sounds.Played.ContainsKey("EnemyBuildingCaptured"));
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(prize)));
        await Seconds(0.2);
        int item = prize.Type.Produces!.ToList().FindIndex(u => u.Name == "ATInfantry"), army = world.Units.Count(u => u.Owner == me.Id && u.Type.Name == "ATInfantry");
        PressKey(Key.Key1 + item);
        game.Speed = 8;
        await Until(() => world.Units.Count(u => u.Owner == me.Id && u.Type.Name == "ATInfantry") > army, 20);
        game.Speed = 1;
        Check("they now train for us", world.Units.Count(u => u.Owner == me.Id && u.Type.Name == "ATInfantry") > army);
    }

    private async Task RadarAndWalls()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Atreides, enemy: House.Harkonnen, sight: Sight.Fog);
        World world = game.World;
        Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
        Building yard = world.Buildings.First(b => b.Owner == me.Id && b.Type.Builds != null);
        BuildingType Kind(string name) => yard.Type.Builds!.First(b => b.Name == name);
        await Seconds(0.3);
        Check("no map without an outpost", !game.Map.Visible);
        foreach (string name in new[] { "ATOutpost", "ATSmWindtrap", "ATSmWindtrap" }) world.AddBuilding(me, Kind(name), Placement.Find(world, Kind(name), yard.Origin, 1, 40)!.Value);
        await Until(() => game.Map.Visible, 2);
        await Seconds(0.5);
        Rect2 area = game.Map.GetGlobalRect();
        Check("the outpost shows the map", game.Map.Visible && GetViewport().GetVisibleRect().Encloses(area) && !area.Intersects(game.Overlay.HelpArea));
        Building theirs = world.Buildings.First(b => b.Owner == enemy.Id);
        Cell Solid(Building b) => Enumerable.Range(0, b.Type.Width * b.Type.Height).Select(i => (X: i % b.Type.Width, Y: i / b.Type.Width)).Where(c => b.Type.Blocks(c.X, c.Y)).Select(c => new Cell(b.Origin.X + c.X, b.Origin.Y + c.Y)).First();
        Check("our own base is on it, the enemy's is not", game.Map.ColourAt(Solid(yard)).B > 0.5f && game.Map.ColourAt(Solid(theirs)) is { R: < 0.1f });
        Vector2 to = area.Position + new Vector2(area.Size.X * 0.3f, area.Size.Y * 0.6f);
        Click(MouseButton.Left, to);
        await Seconds(0.2);
        Check("a click moves the view", new Vector2(game.Rig.Position.X, game.Rig.Position.Z).DistanceTo(new Vector2(world.Map.Width * 0.3f, world.Map.Height * 0.6f)) < 2);
        Shot("195-map");

        // A corner and a T of wall.
        BuildingType wall = Kind("ATWall");
        Check("walls are the rules'", wall is { IsWall: true, Cost: 20, MaxHealth: 1000 });
        Cell spot = Placement.Around(yard.Origin, 14).First(c => Enumerable.Range(-1, 7).All(x => Enumerable.Range(-1, 6).All(y => world.CanPlace(wall, new(c.X + x, c.Y + y)) && world.IsNearBase(me.Id, wall, new(c.X + x, c.Y + y)))));
        game.Rig.Distance = 14;
        game.Rig.LookAtGround(spot.X + 2, spot.Y + 2);
        int item = yard.Type.Builds!.ToList().IndexOf(wall);
        async Task Stretch(Cell from, Cell end)
        {
            game.IssueSelect(yard.Id);
            game.Speed = 8;
            game.Train(item);
            await Until(() => yard.Ready == wall, 10);
            game.Speed = 1;
            game.Train(item);
            await Seconds(0.2);
            foreach (Cell c in new[] { from, end })
            {
                Vector2 at = game.Camera.UnprojectPosition(game.Heights.OnGround(c.X + 0.5f, c.Y + 0.5f));
                Push(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                await Seconds(0.2);
                if (c == end) Shot("196-wall-outline");
                Click(MouseButton.Left, at);
                await Seconds(0.2);
            }
        }
        await Stretch(spot, new(spot.X + 5, spot.Y));
        Check("two clicks build a stretch", world.Buildings.Count(b => b.Type.IsWall) == 6);
        await Stretch(new(spot.X, spot.Y + 1), new(spot.X, spot.Y + 4));
        await Stretch(new(spot.X + 3, spot.Y + 1), new(spot.X + 3, spot.Y + 3));
        await Seconds(0.3);
        Shot("197-walls");
        EntityView At(int x, int y) => ViewOf(world.Buildings.First(b => b.Type.IsWall && b.Origin == new Cell(spot.X + x, spot.Y + y)));
        Check("the pieces fit together", At(0, 0).Joins == (WallShape.East | WallShape.South) && At(3, 0).Joins == (WallShape.East | WallShape.South | WallShape.West) && At(5, 0).Joins == WallShape.West);
        for (int i = 0; i < 2; i++) world.AddBuilding(me, Kind("ATStarport"), Placement.Find(world, Kind("ATStarport"), yard.Origin, 1, 40)!.Value);
        await Seconds(0.4);
        Check("without power the map goes dark", me.LowPower && !game.Map.Visible);
    }

    private async Task ManySides()
    {
        game.OpponentActive = false;
        game.Load("M8");
        game.Menu.Open();
        await Seconds(0.3);
        NewGameMenu menu = game.Menu;
        Check("a map with three places offers one more player", menu.More.Count(m => m.Visible) == 1 && !menu.Allied.Disabled);
        int big = Enumerable.Range(0, menu.Map.ItemCount).First(i => menu.Map.GetItemText(i).StartsWith("M29 ", StringComparison.Ordinal));
        menu.Map.Select(big);
        menu.Map.EmitSignal(OptionButton.SignalName.ItemSelected, big);
        await Seconds(0.3);
        Check("one with eight offers six, and all is on screen", menu.More.All(m => m.Visible) && GetViewport().GetVisibleRect().Encloses(menu.Leave.GetGlobalRect()) && GetViewport().GetVisibleRect().Encloses(menu.Mine.GetGlobalRect()));
        Shot("210-menu");
        menu.Mine.Select(0);
        menu.Theirs.Select(1);
        foreach (var (box, choice) in menu.More.Zip(new[] { 4, 2, 3, 1, 0, 0 })) box.Select(choice); // an ally, then three enemies
        menu.FullBase.ButtonPressed = true;
        Click(MouseButton.Left, menu.Start.GetGlobalRect().GetCenter());
        await Until(() => !menu.Visible && game.World.Players.Count == 6, 20);
        World world = game.World;
        Check("six play", world.Players.Count == 6 && game.Teams.SequenceEqual(new[] { 0, 1, 0, 3, 4, 5 }) && world.AreAllies(0, 2) && !world.AreAllies(1, 3));
        Check("each has a colour of its own", EntityView.PlayerColours.Distinct().Count() == 6);
        Building friend = world.Buildings.First(b => b.Owner == 2 && b.Type.Builds != null);
        game.Rig.Distance = 24;
        game.Rig.LookAtGround(friend.Origin.X + 2, friend.Origin.Y + 3);
        await Seconds(1);
        Check("an ally's base is in view", ViewOf(friend) is { Visible: true, Dimmed: false });
        Shot("211-ally");
        Unit man = world.AddUnit(world.Players[0], OriginalTank(world, world.Players[0]), OpenPlaceNear(world, new(friend.Origin.X + 2, friend.Origin.Y + friend.Type.Height + 2)));
        await Seconds(0.3);
        game.IssueSelect(man.Id);
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(friend)));
        await Seconds(1);
        Check("nobody attacks an ally", man.AttackTarget == 0 && friend.Health == friend.Type.MaxHealth);
        game.OpponentActive = true;
        game.Speed = 8;
        await Until(() => world.Tick > 2500, 60);
        Check("all of them build", game.Opponents.Count == 5 && Enumerable.Range(1, 5).All(p => world.Buildings.Count(b => b.Owner == p) > 5));
        Check($"it is fast enough ({Engine.GetFramesPerSecond()} fps)", world.Tick > 2500);
        game.Speed = 1;
        // A fresh game: what was put on the map by hand above is in no recording.
        string folder = SavedGame.Folder;
        SavedGame.Folder = folder + "-sides"; // other parts run at the same time
        game.Load("M29", others: [new(House.Ordos, 0), new(House.Harkonnen, 1), new(House.Ordos, 1), new(House.Atreides, 2)]);
        game.Speed = 8;
        await Until(() => game.World.Tick > 300, 30);
        game.Speed = 1;
        ulong hash = game.World.StateHash();
        int tick = game.World.Tick;
        bool saved = game.Save("five");
        game.Load("M8");
        game.LoadSaved("five");
        await Until(() => !game.IsLoading, 60);
        Check("such a game can be saved and loaded", saved && game.World.Players.Count == 5 && game.Teams.SequenceEqual(new[] { 0, 0, 1, 1, 2 }) && game.World.Tick >= tick && hash != 0);
        SavedGame.Folder = folder;
        game.OpponentActive = false;
    }

    private async Task CampaignOfAtreides()
    {
        game.OpponentActive = false;
        string folder = SavedGame.Folder;
        SavedGame.Folder = folder + "-campaign/saves"; // other parts run at the same time
        Directory.CreateDirectory(SavedGame.Folder);
        File.Delete(Path.Combine(SavedGame.Folder, "..", "campaign.json"));
        game.Load("M8");
        game.Menu.Open();
        await Seconds(0.3);
        Click(MouseButton.Left, game.Menu.Campaign.GetGlobalRect().GetCenter());
        await Seconds(0.3);
        CampaignScreen screen = game.Campaign;
        Check("the menu leads to the campaign", screen.Visible && !game.Menu.Visible && screen.Campaign == null);
        Shot("230-new");
        screen.Mine.Select(0);
        Click(MouseButton.Left, screen.Begin.GetGlobalRect().GetCenter());
        await Seconds(0.4);
        Shot("231-start");
        Check("it begins with a landing", screen.Campaign!.State.Phase == 0 && screen.Offers.Count == 1 && screen.Chosen?.Start.Map == "U1" && screen.Story.Text.Length > 0);
        bool voices = game.Sounds != null && File.Exists(Path.Combine(Main.GameData, "SOUND", "DIALOG2.BAG")) && File.Exists(Path.Combine(Main.GameData, "SOUND", "sounds.txt"));
        bool Said(IReadOnlyList<string> parts) => parts.Count > 0 && parts.All(p => game.Sounds!.Played.ContainsKey(p));
        if (voices) Check($"the briefing is spoken ({string.Join(' ', screen.Briefing)})", Said(screen.Briefing) && game.Sounds!.IsSpeaking);
        if (voices)
        {
            string briefing = MissionTexts.Of(screen.Texts.Briefings, screen.Chosen!.Entry!.Briefing) ?? screen.Texts.Hints[screen.Chosen.Entry.Hint];
            Check("but not written", !screen.Story.Text.Contains(briefing));
            PressKey(Key.F2);
            await Seconds(0.2);
            Check("F2 writes the briefing", screen.Story.Text.Contains(briefing));
            PressKey(Key.F2);
            await Seconds(0.2);
            Check("and takes it away", !screen.Story.Text.Contains(briefing));
        }
        Check("the screen fits", GetViewport().GetVisibleRect().Encloses(screen.Leave.GetGlobalRect()) && GetViewport().GetVisibleRect().Encloses(screen.Arrakis.GetGlobalRect()));

        Click(MouseButton.Left, screen.Attack.GetGlobalRect().GetCenter());
        await Until(() => !screen.Visible && game.World.Tick > 30, 30);
        World world = game.World;
        await Seconds(1);
        Shot("232-landing");
        Check("there is fog of war from the first mission on", Enumerable.Range(0, world.Map.CellCount).Count(i => world.IsVisible(0, world.Map.CellAt(i))) < world.Map.CellCount / 2);
        Check("the script brings everybody", world.IsMission && world.Players.Count > 3 && world.AllUnits.Any(u => u.Owner == 0) && world.Buildings.Any(b => b.Owner > 1));
        Check("everybody has a model", game.Views.All(v => v.Model != null));
        game.Speed = 8;
        await Until(() => game.Mission.Messages.Count > 0, 40);
        game.Speed = 1;
        Shot("233-message");
        Check("somebody speaks", game.Mission.Messages.Count > 0);
        if (voices)
        {
            int number = Enumerable.Range(0, screen.Texts.Messages.Count).First(n => screen.Texts.Messages[n] == game.Mission.Messages[0]);
            Check($"and is heard ({string.Join(' ', screen.Texts.SpokenMessage(number))})", Said(screen.Texts.SpokenMessage(number)) && game.Sounds!.IsSpeaking);
            Check("but not written", game.Mission.Written.Count == 0);
            PressKey(Key.F2);
            await Seconds(0.2);
            Shot("233a-subtitles");
            Check("F2 writes it too", game.Mission.Written.Count > 0 && game.Mission.Written.Count == game.Mission.Messages.Count);
            PressKey(Key.F2);
            await Seconds(0.2);
            Check("F2 takes the subtitles away again, not the voice", game.Mission.Written.Count == 0 && game.Mission.Messages.Count > 0 && game.Sounds!.IsSpeaking);
            game.Mission.Say("Nobody says this.");
            await Seconds(0.2);
            Check("nor is anything written that nobody says", game.Mission.Written.Count == 0);
            PressKey(Key.Space);
            await Seconds(0.3);
            Check("a pause holds the voice", game.Sounds!.Held);
            PressKey(Key.Space);
            await Seconds(0.5);
            Check("which then goes on", !game.Sounds.Held && game.Sounds.IsSpeaking);
        }

        PressKey(Key.F5);
        await Seconds(0.2);
        int tick = world.Tick;
        PressKey(Key.F9);
        await Until(() => game.IsLoading, 1);
        await Until(() => !game.IsLoading, 60);
        Check("a mission can be saved and loaded", game.World != world && game.World.IsMission && game.World.Tick >= tick - 25 && game.Playing?.Start.Map == "U1");

        // The outcome is up to the player; the test takes a short cut.
        screen.Campaign!.Finish(game.Playing!, true, true);
        screen.Open();
        await Seconds(0.4);
        Shot("234-map");
        Check("then there are territories to choose from", screen.Campaign.State.Phase == 1 && screen.Offers.Count > 1 && screen.Offers.All(o => o.Territory >= 0) && screen.List.GetChildCount() == screen.Offers.Count);
        MissionOffer other = screen.Offers[^1];
        Click(MouseButton.Left, screen.Arrakis.GlobalPosition + screen.Arrakis.PlaceOf(other.Territory));
        await Seconds(0.2);
        Shot("235-chosen");
        Check("a click on the map chooses one", screen.Chosen == other);
        if (voices) Check($"its briefing is spoken ({string.Join(' ', screen.Briefing)})", Said(screen.Briefing));
        Click(MouseButton.Left, screen.Attack.GetGlobalRect().GetCenter());
        await Until(() => !screen.Visible && game.World.Tick > 5, 30);
        world = game.World;
        await Seconds(0.5);
        Shot("236-territory");
        Check("the enemy has a base, we have a vehicle for one", world.Buildings.Count(b => b.Owner == 1) >= 5 && world.Units.Any(u => u.Owner == 0 && world.CanDeploy(u)) | world.Units.Any(u => u.Owner == 0 && u.Type.Name == "MCV"));

        // One tank that sees and reaches everybody, and nobody can stand.
        world.SetSight(world.Players[0], Sight.All);
        UnitType tank = OriginalTank(world, world.Players[1]);
        Unit giant = world.AddUnit(world.Players[0], tank with { Weapon = tank.Weapon! with { Damage = 10_000_000, Range = 400 * World.CellSize, ReloadTicks = 2, Speed = 0 }, Second = null, MaxHealth = 10_000_000 }, OpenPlaceNear(world, game.World.Units.First(u => u.Owner == 0).Cell));
        foreach (Building b in world.Buildings.Where(b => b.Owner == 1)) game.Issue(new SellCommand(1, b.Id));
        game.Speed = 8;
        for (int i = 0; i < 150 && game.Overlay.Banner == ""; i++)
        {
            if (giant.AttackTarget == 0 && world.AllUnits.FirstOrDefault(u => u.Owner == 1) is { } prey) game.Issue(new AttackCommand(0, giant.Id, prey.Id));
            await Seconds(0.1);
        }
        game.Speed = 1;
        Check("beating the enemy wins the battle", game.Overlay.Banner == "Victory");
        await Until(() => screen.Visible, 10);
        await Seconds(0.3);
        Shot("237-after");
        Check("the territory is ours", screen.Visible && screen.Campaign.State.Owners[other.Territory] == "AT" && screen.Campaign.State is { Battles: 1, Captured: 1, Tech: 2 } && screen.Story.Text.StartsWith("Victory"));
        PressKey(Key.Escape);
        await Seconds(0.2);
        Check("Esc closes the screen", !screen.Visible);
        if (voices) Check("and nobody goes on talking", !game.Sounds!.IsSpeaking);
        game.Load("M8");
        await Seconds(0.3);
        SavedGame.Folder = folder;
        Check("an ordinary game is still one", !game.World.IsMission && game.Playing == null && game.World.Players.Count == 2);
    }

    /// <summary>What the whole base can make, without selecting anything.</summary>
    private async Task OriginalSidebar()
    {
        Sidebar bar = game.Sidebar;
        foreach (House house in House.All)
        {
            game.Load("M8", fullBase: true, human: house, enemy: house == House.Harkonnen ? House.Atreides : House.Harkonnen, minor: MinorHouse.All);
            bar.Open(SidebarTab.Buildings);
            await Seconds(0.6);
            World world = game.World;
            Check($"{house.Name}: the sidebar is there and fits", bar is { Active: true, Visible: true } && !game.Panel.Visible && !game.Tools.Visible && MenuFits());
            int offered = bar.Items.Count;
            string first = bar.Items[0].Name;
            Click(MouseButton.Left, bar.AreaOf("rarrow").GetCenter() + new Vector2(20, 0));
            await Seconds(0.2);
            Check($"{house.Name}: an arrow turns the page", offered > Sidebar.Slots && bar.Page == 1);
            Shot($"232-{house.Code}-second-page");
            Click(MouseButton.Left, bar.TabArea(SidebarTab.Buildings).GetCenter());
            await Seconds(0.2);
            Check($"{house.Name}: the open tab turns it too", bar.Page == 0 && bar.Items[0].Name == first);
            foreach (SidebarTab tab in new[] { SidebarTab.Infantry, SidebarTab.Vehicles, SidebarTab.Buildings, SidebarTab.Upgrade })
            {
                Click(MouseButton.Left, bar.TabArea(tab).GetCenter());
                await Seconds(0.2);
                Check($"{house.Name}: {tab} has pictures and names", bar.Tab == tab && bar.Items.Count > 0 && bar.Items.All(i => game.Models!.Icon(i.Name, false) != null && (bar.NameOf(i.Name) != i.Name || i.Name == "MCV")));
                foreach (SidebarItem bare in bar.Items.Where(i => game.Models!.Icon(i.Name, false) == null || bar.NameOf(i.Name) == i.Name)) GD.Print($"     {bare.Name}");
                Shot($"230-{house.Code}-{tab}");
            }
            bar.Open(SidebarTab.Infantry);
            SidebarItem soldier = bar.Items.First(bar.CanOrder);
            long before = world.Players[Scenario.Human].Credits;
            Vector2 at = bar.SlotArea(bar.Items.ToList().IndexOf(soldier)).GetCenter();
            Click(MouseButton.Left, at);
            Click(MouseButton.Left, at);
            await Seconds(0.8);
            Check($"{house.Name}: clicks order without a selection", game.Selection.Count == 0 && bar.CountOf(bar.Find(soldier.Name)!) == 2);
            Push(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await Seconds(0.2);
            Shot($"231-{house.Code}-training");
            Click(MouseButton.Right, at);
            Click(MouseButton.Right, at);
            await Seconds(0.3);
            Check($"{house.Name}: right clicks cancel", bar.CountOf(bar.Find(soldier.Name)!) == 0 && world.Players[Scenario.Human].Credits >= before);
        }
    }

    private async Task MinorHouses()
    {
        game.OpponentActive = false;
        game.Load("M8");
        game.Menu.Open();
        await Seconds(0.3);
        NewGameMenu menu = game.Menu;
        menu.Minor[0].Select(1);
        menu.Minor[0].EmitSignal(OptionButton.SignalName.ItemSelected, 1);
        Check("a minor house can only be chosen once", menu.Minor[1].IsItemDisabled(1) && !menu.Minor[1].IsItemDisabled(4));
        menu.Minor[1].Select(4);
        menu.FullBase.ButtonPressed = true;
        await Seconds(0.2);
        Shot("220-menu");
        Click(MouseButton.Left, menu.Start.GetGlobalRect().GetCenter());
        await Until(() => !menu.Visible && game.World.Buildings.Count > 0, 20);
        string[] Offered(int player) => game.World.Buildings.First(b => b.Owner == player && b.Type.Builds != null).Type.Builds!.Where(b => b.IsMinor).Select(b => b.Name).Order().ToArray();
        game.IssueSelect(game.World.Buildings.First(b => b.Owner == 0 && b.Type.Builds != null).Id);
        await Seconds(0.3);
        Check("the longer list leaves room for the tools", MenuFits());
        Shot("220-yard");
        Check("the yard offers their buildings", Offered(0).SequenceEqual(new[] { "FRCamp", "TLFleshVat" }) && Offered(1).Length == 2);

        game.Load("M8", fullBase: true, minor: MinorHouse.All);
        World world = game.World;
        Player me = world.Players[0], enemy = world.Players[1];
        Building yard = world.Buildings.First(b => b.Owner == 0 && b.Type.Builds != null);
        BuildingType[] kinds = yard.Type.Builds!.Where(b => b.IsMinor).ToArray();
        var camps = kinds.Select(k => world.AddBuilding(me, k, Placement.Find(world, k, yard.Origin, 2, 40)!.Value)).ToList();
        await Seconds(0.4);
        Check("all five have a model", camps.Count == 5 && camps.All(b => ViewOf(b).Model != null));
        game.IssueSelect(yard.Id);
        for (int i = 0; i < camps.Count; i++)
        {
            game.Rig.Distance = 20;
            game.Rig.LookAtGround(camps[i].Origin.X + 2, camps[i].Origin.Y + 2);
            await Seconds(0.3);
            Shot($"22{i + 1}-{camps[i].Type.Name}");
        }
        Check("the yard's list fits on the screen", MenuFits());
        UnitType Kind(string name) => kinds.SelectMany(k => k.Produces!).First(u => u.Name == name);
        Check("each trains two kinds of units", kinds.All(k => k.Produces!.Count == 2));
        Check("the rules give them their abilities", Kind("FRFremen").AlwaysHides && Kind("FRADVFremen").Mount?.Name == "WormRider" && Kind("IMADVSardaukar").Second != null && Kind("IXInfiltrator") is { Bomb: not null, RevealRange: 10 * World.CellSize } &&
            Kind("IXProjector") is { ReplicaTicks: 6000 } && Kind("TLContaminator").Weapon is { LeechesInfantry: true, LeechPerTick: > 0 } && Kind("TLLeech").Weapon is { LeechesInfantry: false, LeechPerTick: 2 } &&
            Kind("GUMaker").WormAttraction == -20 && Kind("GUNIABTank") is { TeleportSleep: 93, Weapon.Pierces: true });

        Cell middle = OpenPlace(world, 7);
        game.Rig.Distance = 17;
        game.Rig.LookAtGround(middle.X, middle.Y);
        var ten = kinds.SelectMany(k => k.Produces!).ToList();
        var parade = ten.Select((t, i) => world.AddUnit(me, t, new(middle.X - 4 + 2 * (i % 5), middle.Y - 2 + 3 * (i / 5)))).ToList();
        await Seconds(0.4);
        Shot("226-units");
        Check("all ten have a model", parade.All(u => ViewOf(u).Model != null));
        Unit Of(string name) => parade.First(u => u.Type.Name == name);

        // The copy: F, then a click on a unit.
        Unit projector = Of("IXProjector"), niab = Of("GUNIABTank"), maker = Of("GUMaker");
        game.IssueSelect(projector.Id);
        await Seconds(0.2);
        PressKey(Key.F);
        await Seconds(0.1);
        Check("F asks what to copy", game.Tool == Tool.Ability);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(maker)));
        await Until(() => world.Units.Any(u => u.IsReplica), 8);
        await Seconds(0.3);
        Check("the projector makes a likeness", world.Units.FirstOrDefault(u => u.IsReplica) is { Type.Name: "GUMaker" } copy && ViewOf(copy) is { Model: not null, Dimmed: true });
        Shot("227-likeness");

        // Folding space: F, then a click on the ground.
        Cell from = niab.Cell, to = Placement.Around(new(middle.X, middle.Y + 6), 4).First(c => world.Map.CanPass(c, MoveClass.Vehicle) && world.OccupantAt(c) == 0 && world.Map.BuildingAt(c) == 0);
        game.IssueSelect(niab.Id);
        await Seconds(0.2);
        PressKey(Key.F);
        Click(MouseButton.Left, ScreenOf(to.X + 0.5f, to.Y + 0.5f));
        await Until(() => niab.Cell != from, 3);
        await Seconds(0.4);
        Shot("228-teleport");
        Check("the NIAB tank folds space and rests", Math.Abs(niab.Cell.X - to.X) + Math.Abs(niab.Cell.Y - to.Y) <= 1 && world.IsAsleep(niab) && game.Tool == Tool.None);

        // Without all the others, who would shoot first.
        game.Load("M8", fullBase: true, minor: MinorHouse.All);
        world = game.World;
        (me, enemy) = (world.Players[0], world.Players[1]);
        middle = OpenPlace(world, 7);
        game.Rig.Distance = 17;
        game.Rig.LookAtGround(middle.X, middle.Y);
        Unit toucher = world.AddUnit(me, Kind("TLContaminator"), new(middle.X - 5, middle.Y - 3));
        Unit man = world.AddUnit(enemy, OriginalTank(world, enemy) with { Name = "HKLightInf", OnFoot = true, CanBeLeeched = true, Weapon = null, Second = null, MoveClass = MoveClass.Infantry }, new(middle.X - 1, middle.Y - 3));
        game.Issue(new AttackCommand(0, toucher.Id, man.Id));
        game.Speed = 3;
        await Until(() => !world.Units.Contains(man), 25);
        game.Speed = 1;
        await Seconds(0.3);
        Check("a contaminator's touch makes another one", world.Units.Count(u => u is { Type.Name: "TLContaminator", IsReplica: false, Owner: 0 }) >= 2);
        Unit leech = world.AddUnit(me, Kind("TLLeech"), new(middle.X, middle.Y + 3));
        Unit prey = world.AddUnit(enemy, world.Buildings.Where(b => b.Owner == enemy.Id).SelectMany(b => b.Type.Produces ?? []).First(t => t is { IsFighter: true, OnFoot: false, CanBeLeeched: true, MoveClass.Flies: false }) with { Weapon = null, Second = null, MaxHealth = 100000 }, new(middle.X + 5, middle.Y + 3));
        game.Issue(new AttackCommand(0, leech.Id, prey.Id));
        await Until(() => prey.Larva != null, 15);
        await Seconds(0.3);
        Shot("229-larva");
        Check("a leech puts a larva on a vehicle", prey.Larva is { Name: "TLLeech" } && ViewOf(prey).Model!.LarvaShows);

        Cell sand = Placement.Around(middle, 60).First(c => Placement.Around(c, 5).All(n => world.Map.Contains(n) && world.Map.TerrainAt(n) == Terrain.Sand && world.OccupantAt(n) == 0));
        Unit fedaykin = world.AddUnit(me, Kind("FRADVFremen") with { MinWormWait = 50, MaxWormWait = 60 }, sand);
        game.Rig.LookAtGround(sand.X, sand.Y);
        await Seconds(0.4);
        game.IssueSelect(fedaykin.Id);
        await Seconds(0.1);
        PressKey(Key.F);
        await Seconds(1);
        Shot("230-thumper");
        Check("F sets up the thumper", ViewOf(fedaykin).Model is { Playing: "Deploy Gun Hold" });
        await Until(() => fedaykin.IsRiding, 6);
        game.Issue(new MoveCommand(0, fedaykin.Id, new(sand.X + 4, sand.Y)));
        await Seconds(1);
        Shot("231-worm-rider");
        Check("a worm comes to be ridden", fedaykin is { IsRiding: true, Type.Name: "WormRider" } && ViewOf(fedaykin).Model != null && game.IsSelected(fedaykin.Id));
        await Until(() => fedaykin.Activity == Activity.Idle && fedaykin.NextCell == null, 10);
        PressKey(Key.F);
        await Until(() => !fedaykin.IsRiding, 3);
        await Seconds(0.2);
        Check("and he can get off", !fedaykin.IsRiding && fedaykin.Health <= fedaykin.Type.MaxHealth && ViewOf(fedaykin).Model != null);

        // The computer builds some too.
        game.Load("M8", fullBase: true, others: [new(House.Harkonnen, 1, [MinorHouse.All[0], MinorHouse.All[1]])]);
        world = game.World;
        game.OpponentActive = true;
        game.Speed = 8;
        await Until(() => world.Buildings.Any(b => b.Owner == 1 && b.Type.IsMinor), 100);
        Check("the computer calls on its minor houses", world.Buildings.Any(b => b.Owner == 1 && b.Type.IsMinor));
        game.Speed = 1;
        game.OpponentActive = false;
    }

    private static Cell OpenPlaceNear(World world, Cell near) => Placement.Around(near, 20).First(c => world.Map.CanPass(c, MoveClass.Vehicle) && world.Map.BuildingAt(c) == 0 && world.OccupantAt(c) == 0);

    private async Task Palaces()
    {
        foreach (House house in House.All)
        {
            game.OpponentActive = false;
            game.Load("M8", fullBase: true, human: house, enemy: house == House.Harkonnen ? House.Atreides : House.Harkonnen, sight: Sight.All);
            World world = game.World;
            Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
            Building yard = world.Buildings.First(b => b.Owner == me.Id && b.Type.Builds != null);
            BuildingType Kind(Func<BuildingType, bool> match) => yard.Type.Builds!.First(match);
            await Seconds(0.3);
            Check($"{house.Name}: no button without a palace", !game.Sidebar.Items.Any(i => i.IsStrike));
            BuildingType plant = Kind(b => b.PowerGenerated > 0), kind = Kind(b => b.Special != null);
            kind = kind with { Special = kind.Special! with { ChargeTicks = 100 } }; // nobody wants to wait for minutes
            Building palace = world.AddBuilding(me, kind, Placement.Find(world, kind, yard.Origin, 1, 40)!.Value);
            for (int i = 0; i < 4; i++) world.AddBuilding(me, plant, Placement.Find(world, plant, yard.Origin, 1, 40)!.Value);
            await Until(() => World.IsCharged(palace), 10);
            await Seconds(0.3);
            game.Sidebar.Open(SidebarTab.Buildings);
            Check($"{house.Name}: {kind.Special.Name} is ready and its button fits", game.Sidebar.Items.FirstOrDefault(i => i.IsStrike) is { } strikes && game.Sidebar.CanOrder(strikes) && MenuFits());
            Cell spot = OpenPlace(world, 7);
            UnitType tank = OriginalTank(world, enemy);
            var victims = Enumerable.Range(0, 4).Select(i => world.AddUnit(enemy, tank, new(spot.X + i % 2 * 2, spot.Y + i / 2 * 2))).ToList();
            game.Rig.Distance = 24;
            game.Rig.LookAtGround(spot.X + 1, spot.Y + 1);
            await Seconds(0.3);
            PressKey(Key.P);
            Vector2 at = game.Camera.UnprojectPosition(game.Heights.OnGround(spot.X + 1.5f, spot.Y + 1.5f));
            Push(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await Seconds(0.3);
            Shot($"200-{house.Code}-aim");
            Check($"{house.Name}: P aims it", game.Tool == Tool.Strike && game.ToolHint() != null);
            Click(MouseButton.Left, at);
            await Until(() => world.Strikes.Count > 0, 3);
            Check($"{house.Name}: a click uses it", world.Strikes.Count == 1 && game.Tool == Tool.None && !World.IsCharged(palace));
            if (kind.Special.Kind == StrikeKind.Missile)
            {
                await Seconds(0.3);
                Check("the missile is drawn", game.StrikeViews.Values.Single().IsShown);
                Strike strike = world.Strikes[0];
                game.Rig.LookAtGround(strike.Aim.X / (float)World.CellSize, strike.Aim.Y / (float)World.CellSize);
                await Until(() => strike.TicksLeft is < 6 and > 0, 20);
                Shot("201-missile");
                await Until(() => world.Strikes.Count == 0, 5);
                await Seconds(0.4);
                Shot("202-blast");
                await Seconds(2);
                Shot("203-fallout");
                Check("it leaves fallout, drawn on the ground", world.Pools.Count > 0 && game.PoolViews.Values.Any(p => p.IsShown) && game.StrikeViews.Count == 0);
            }
            else
            {
                bool panic = kind.Special.Kind == StrikeKind.Panic;
                await Until(() => victims.Any(v => panic ? world.IsPanicked(v) : world.IsMad(v)), 5);
                await Seconds(1);
                Shot($"204-{house.Code}-strike");
                if (panic)
                {
                    await Seconds(2);
                    Shot("205-hawk");
                }
                Check($"{house.Name}: it takes hold of them, and that shows", victims.Any(v => world.IsOutOfControl(v) && ViewOf(v).HasMood));
                await Until(() => panic ? victims.All(v => v.Cell != spot && v.NextCell != null || !world.IsPanicked(v)) : victims.Any(v => v.Health + v.Shield < v.Type.MaxHealth + v.Type.MaxShield), 8);
                Check($"{house.Name}: " + (panic ? "they run" : "they fight each other"), panic ? victims.Any(v => v.Activity == Activity.Moving) : victims.Any(v => v.Health + v.Shield < v.Type.MaxHealth + v.Type.MaxShield));
            }
        }
    }

    private static UnitType OriginalTank(World world, Player of) => world.Buildings.Where(b => b.Owner == of.Id).SelectMany(b => b.Type.Produces ?? []).First(t => t is { IsFighter: true, MoveClass.Flies: false, OnFoot: false });

    private async Task Trading()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Atreides, enemy: House.Harkonnen);
        World world = game.World;
        Player me = world.Players[Scenario.Human];
        BuildingType type = me.Yard!.Builds!.First(b => b.Name == "ATStarport");
        Check("the rules' values", world.Market == new MarketRules(1500, 40, 1000, 90, 6, 2500, 1000) && type.Sells!.Any(u => u.IsHarvester) && type.Sells!.Any(u => u.Name == "Carryall") && !type.Sells!.Any(u => u.Name.StartsWith("HK")));
        Building port = world.AddBuilding(me, type, Placement.Find(world, type, world.Buildings.First(b => b.Owner == me.Id).Origin, 1, 40)!.Value);
        Trade trade = world.TradeOf(me.Id)!;
        await Seconds(0.3);
        game.Rig.Distance = 26;
        game.Rig.LookAtGround(port.Origin.X + 4, port.Origin.Y + 6);
        await Seconds(0.3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(port)));
        await Seconds(0.3);
        Check("the panel lists the goods", game.Sidebar.Tab == SidebarTab.Starport && game.Sidebar.Items.Count == type.Sells!.Count);
        Check("and fits on the screen", MenuFits());
        int item = Enumerable.Range(0, trade.Goods.Count).Where(i => trade.PriceOf(i) <= me.Credits / 2).First(i => trade.Goods[i].Name != "Carryall");
        long before = me.Credits;
        Click(MouseButton.Left, ButtonOf(item));
        await Seconds(0.2);
        PressKey(Key.Key1 + item);
        await Seconds(0.2);
        Check("two are in the basket", trade.Basket.Count == 2 && me.Credits == before - 2 * trade.PriceOf(item));
        Shot("190-starport");
        Click(MouseButton.Left, game.Sidebar.AreaOf("cancel").GetCenter());
        await Seconds(0.2);
        Check("all of it can be put back", trade.Basket.Count == 0 && me.Credits == before);
        for (int i = 0; i < 2; i++) Click(MouseButton.Left, ButtonOf(item));
        await Seconds(0.2);
        Click(MouseButton.Left, game.Sidebar.AreaOf("purchase").GetCenter());
        await Seconds(0.3);
        Check("the order is out", trade.Phase == FrigatePhase.Ordered && (game.Sounds == null || game.Sounds.Played.ContainsKey("OrderPlaced")));
        game.Speed = 8;
        await Until(() => trade.TicksLeft < World.FrigateLandingTicks, 40);
        game.Speed = 1;
        await Until(() => trade.TicksLeft < World.FrigateLandingTicks / 2, 10);
        Shot("191-frigate-landing");
        Check("a frigate comes down", game.Frigates[me.Id] is { IsShown: true, Above: > 0 and < 1 });
        int army = world.AllUnits.Count(u => u.Owner == me.Id);
        await Until(() => trade.Phase == FrigatePhase.Leaving, 10);
        Shot("192-frigate-leaving");
        Check("it brings what was ordered", world.AllUnits.Count(u => u.Owner == me.Id && u.Type.Name == trade.Goods[item].Name) >= 2 && world.AllUnits.Count(u => u.Owner == me.Id) == army + 2);
        await Until(() => trade.Phase == FrigatePhase.None, 10);
        await Seconds(0.2);
        Check("and leaves", !game.Frigates[me.Id].IsShown);
    }

    private async Task Abilities()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Harkonnen, enemy: House.Atreides);
        World world = game.World;
        Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
        UnitType catapult = Product(me, "HKInkVine"), devastator = Product(me, "HKDevastator"), saw = Product(me, "HKBuzzsaw"), sonic = Product(enemy, "ATSonicTank"), apc = Product(enemy, "ATAPC");
        Check("the rules' values", catapult.Weapon!.Pool is { Ticks: 1000, BurnRate: 5, Flame.Damage: 20, Poison: { Damage: 3, Ignites: false } } && !catapult.Weapon.Ignites && devastator.Meltdown is { Damage: 5000 }
            && saw.SpoilsSpice == 200 && sonic is { Weapon.Pierces: true, HurtSlowdown: 50, HurtSlowdownTicks: 100 } && apc.Seats == 5 && Product(enemy, "ATInfantry").OnFoot);
        Cell middle = OpenPlace(world, 7);
        game.Rig.Distance = 20;
        game.Rig.LookAtGround(middle.X, middle.Y);
        UnitType sitting = Product(enemy, "ATInfantry") with { Weapon = null, MaxHealth = 5000 };
        Unit thrower = world.AddUnit(me, catapult, new(middle.X - 7, middle.Y)), man = world.AddUnit(enemy, sitting, new(middle.X + 3, middle.Y));
        await Until(() => world.Pools.Count > 0, 15);
        game.Issue(new MoveCommand(me.Id, thrower.Id, new(middle.X - 7, middle.Y - 6)));
        await Seconds(1.5);
        Shot("180-pool");
        Check("inkvine stays on the ground", world.Pools.Count > 0 && game.PoolViews.Values.Any(v => v.IsShown && v.Visible));
        world.AddUnit(me, Product(me, "HKLightInf"), new(middle.X, middle.Y + 1));
        await Until(() => world.Pools.Any(p => p.IsBurning), 10);
        await Seconds(0.6);
        Shot("181-burning");
        Check("a shot sets it on fire", world.Pools.Any(p => p.IsBurning));

        // Soldiers get into a carrier with a right click, and out with F.
        game.Load("M8", fullBase: true, human: House.Atreides, enemy: House.Harkonnen);
        world = game.World;
        (me, enemy) = (world.Players[Scenario.Human], world.Players[Scenario.Enemy]);
        game.Rig.LookAtGround(middle.X, middle.Y);
        Unit car = world.AddUnit(me, apc, middle);
        var men = Enumerable.Range(0, 3).Select(i => world.AddUnit(me, Product(me, "ATInfantry"), new(middle.X - 4, middle.Y - 1 + i))).ToList();
        await Seconds(0.4);
        Vector2 from = game.ScreenPosition(ViewOf(men[0])) - new Vector2(40, 60), to = game.ScreenPosition(ViewOf(men[2])) + new Vector2(40, 40);
        Push(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from, GlobalPosition = from });
        Push(new InputEventMouseMotion { Position = to, GlobalPosition = to });
        Push(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to, GlobalPosition = to });
        await Seconds(0.2);
        Check("three men are selected", men.All(m => game.IsSelected(m.Id)));
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(car)));
        await Until(() => car.Riders.Count == 3, 10);
        await Seconds(0.2);
        Shot("182-aboard");
        Check("a right click lets them get in", car.Riders.Count == 3 && men.All(m => !ViewOf(m).Visible && !game.IsSelected(m.Id)));
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(car)));
        await Seconds(0.2);
        Check("the status line counts them", game.StatusText().Contains("3 of 5 seats taken"));
        PressKey(Key.F);
        await Until(() => car.Riders.Count == 0, 3);
        await Seconds(0.3);
        Shot("183-out-again");
        Check("F lets them out", men.All(m => world.Units.Contains(m) && ViewOf(m).Visible));

        Unit wave = world.AddUnit(me, sonic with { HidesWhenStill = false }, new(middle.X - 6, middle.Y + 4));
        UnitType target = Product(enemy, "HKAssault") with { Weapon = null, Second = null, MaxHealth = 50000 };
        Unit near = world.AddUnit(enemy, target, new(middle.X, middle.Y + 4)), behind = world.AddUnit(enemy, target, new(middle.X + 2, middle.Y + 4));
        await Until(() => behind.Health < 50000, 8);
        Check("a sonic wave goes through", near.Health < 50000 && behind.Health < 50000 && wave.Reload > 0);

        game.Load("M8", fullBase: true, human: House.Harkonnen, enemy: House.Atreides);
        world = game.World;
        (me, enemy) = (world.Players[Scenario.Human], world.Players[Scenario.Enemy]);
        game.Rig.LookAtGround(middle.X, middle.Y);
        Unit reactor = world.AddUnit(me, devastator with { Weapon = null, Second = null }, middle), victim = world.AddUnit(enemy, sitting with { MaxHealth = 400 }, new(middle.X + 2, middle.Y));
        await Seconds(0.4);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(reactor)));
        PressKey(Key.F);
        await Seconds(1);
        Shot("184-meltdown");
        Check("F starts the meltdown", game.StatusText().Contains("MELTDOWN"));
        await Until(() => reactor.Health == 0, 8);
        await Seconds(0.25);
        Shot("185-explosion");
        Check("nothing is left around it", !world.Units.Contains(reactor) && !world.Units.Contains(victim));
    }

    private async Task Digging()
    {
        game.OpponentActive = false;
        foreach (var (mine, kind) in new[] { (House.Atreides, "ATKindjal"), (House.Ordos, "ORMortar"), (House.Ordos, "ORKobra") })
        {
            game.Load("M8", fullBase: true, human: mine, enemy: House.Harkonnen);
            World world = game.World;
            Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
            UnitType type = Product(me, kind), big = type.DugIn!;
            Check($"{kind} has a bigger gun", big.Weapon!.Range > type.Weapon!.Range);
            Cell middle = OpenPlace(world, 7);
            game.Rig.Distance = 16;
            game.Rig.LookAtGround(middle.X, middle.Y);
            Unit gunner = world.AddUnit(me, type, new(middle.X - 5, middle.Y));
            Unit target = world.AddUnit(enemy, Product(enemy, "HKAssault") with { Weapon = null, Second = null, MaxHealth = 100000 }, new(gunner.Cell.X + type.Weapon.Range / World.CellSize + 3, middle.Y + 1));
            await Seconds(1);
            Check("too far for the small one", target.Health == 100000);
            Click(MouseButton.Left, game.ScreenPosition(ViewOf(gunner)));
            await Seconds(0.2);
            Check("the status line says how", game.IsSelected(gunner.Id) && game.StatusText().Contains("F: set up the gun"));
            PressKey(Key.F);
            await Until(() => gunner.DigLeft is > 0 and < 30, 4);
            Shot($"175-{kind}-setting-up");
            Check("it is seen setting it up", ViewOf(gunner).Model is { Playing: "Deploy Gun" });
            await Until(() => ViewOf(gunner).Model is { Playing: "Fire 1" }, 8);
            Check("it is seen firing", ViewOf(gunner).Model is { Playing: "Fire 1" });
            await Until(() => target.Health < 100000, 8);
            Shot($"176-{kind}-firing");
            Check("the big one reaches", target.Health < 100000 && gunner.IsDugIn);
            game.Issue(new MoveCommand(me.Id, gunner.Id, new(gunner.Cell.X, gunner.Cell.Y + 2)));
            await Until(() => gunner is { DigLeft: > 0 and < 45, IsDugIn: true }, 4);
            await Seconds(0.1);
            Check("it packs up first", ViewOf(gunner).Model is { Playing: "Undeploy Gun" });
            await Until(() => gunner.Cell.Y == middle.Y + 2, 8);
            Check("and then goes", gunner.Cell.Y == middle.Y + 2 && !gunner.IsDugIn);
        }

        game.Load(DustbowlMap, fullBase: true, human: House.Ordos, enemy: House.Harkonnen);
        var map = game.World.Map;
        bool Dust(Cell c) => map.Contains(c) && map.TerrainAt(c) == Terrain.Dustbowl;
        Cell bowl = Enumerable.Range(0, map.CellCount).Select(i => new Cell(i % map.Width, i / map.Width)).First(c => Placement.Around(c, 2).Count(Dust) == 25);
        Unit scout = game.World.AddUnit(game.World.Players[Scenario.Human], Product(game.World.Players[Scenario.Human], "ORDustScout"), bowl);
        game.Rig.LookAtGround(bowl.X, bowl.Y);
        await Seconds(0.4);
        Shot("177-dustbowl");
        game.Issue(new DeployCommand(Scenario.Human, scout.Id));
        await Until(() => scout.DigLeft is > 0 and < 48, 4);
        await Seconds(0.1);
        Shot("178-diving");
        Check("a Dust Scout dives", ViewOf(scout).Model is { Playing: "Dive" });
        await Until(() => scout.IsHidden, 6);
        await Seconds(0.3);
        Shot("179-dived");
        Check("nobody sees it there", scout is { IsDugIn: true, IsHidden: true } && ViewOf(scout).Model is { Playing: "Dive Hold" });
        game.Issue(new DeployCommand(Scenario.Human, scout.Id));
        await Until(() => scout is { IsDugIn: false, DigLeft: 0 }, 6);
        Check("and comes up again", !scout.IsHidden && scout.Type.Weapon != null);
    }

    private const string DustbowlMap = "M8";

    private static UnitType Product(Player p, string name) => p.Yard!.Builds!.SelectMany(b => b.Produces ?? []).First(u => u.Name == name);

    private async Task Saving()
    {
        // Left from an earlier run; the folder is the test's own.
        foreach (string old in SavedGame.Names) File.Delete(Path.Combine(SavedGame.Folder, old + ".json"));
        game.Load("M8", human: House.Ordos, enemy: House.Atreides, difficulty: Difficulty.Hard, sight: Sight.Fog, worms: true);
        game.OpponentActive = true;
        await Seconds(0.3);
        PressKey(Key.F9);
        await Seconds(0.2);
        Check("nothing to load yet", !game.IsLoading && game.Notice != "");
        // Some orders, given like a player does.
        PressKey(Key.B);
        await Seconds(0.2);
        PressKey(Key.F);
        await Until(() => game.World.Buildings.Any(b => b.Owner == Scenario.Human), 5);
        PressKey(Key.B);
        await Seconds(0.2);
        PressKey(Key.Key1);
        await Seconds(0.2);
        Unit walker = game.World.Units.First(u => u.Owner == Scenario.Human && !u.Type.Deploys);
        game.Issue(new MoveCommand(Scenario.Human, walker.Id, new(walker.Cell.X + 3, walker.Cell.Y + 2)));
        game.Speed = 8;
        await Until(() => game.World.Tick > 4000, 90);
        game.Speed = 1;
        game.Rig.Distance = 33;
        await Seconds(0.3);
        PressKey(Key.Space);
        await Seconds(0.2);
        int tick = game.World.Tick, buildings = game.World.Buildings.Count, units = game.World.AllUnits.Count();
        ulong hash = game.World.StateHash();
        Vector3 place = game.Rig.Position;
        Shot("160-before");
        PressKey(Key.F5);
        await Seconds(0.2);
        Check("F5 saves", SavedGame.Names.SequenceEqual(new[] { SavedGame.Quick }));

        game.Load("M11", human: House.Harkonnen, enemy: House.Ordos);
        World other = game.World;
        await Seconds(0.3);
        PressKey(Key.F9);
        await Until(() => game.IsLoading, 1);
        Check("the running game stands still meanwhile", game.World == other);
        await Until(() => !game.IsLoading, 60);
        await Seconds(0.3);
        Shot("161-after");
        Check("F9 brings back the very same game", game.World.Tick == tick && game.World.StateHash() == hash && game.World.Buildings.Count == buildings && game.World.AllUnits.Count() == units && buildings > 2);
        Check("with its choices", game.MapId == "M8" && game.Houses.SequenceEqual(new[] { House.Ordos, House.Atreides }) && game.Difficulty == Difficulty.Hard && game.Sight == Sight.Fog && game.Worms);
        Check("and the view", game.Rig.Position.DistanceTo(place) < 1 && Math.Abs(game.Rig.Distance - 33) < 0.5f);
        Check("nothing seems to be just going up", game.Views.All(v => v.Rising == null));
        PressKey(Key.Space);
        await Until(() => game.World.Tick > tick + 600, 40);
        Check("it goes on", game.World.Tick > tick + 600);

        // Saving a loaded game, this time from the menu.
        PressKey(Key.Escape);
        await Seconds(0.3);
        Shot("162-menu");
        Check("the menu fits", GetViewport().GetVisibleRect().Encloses(game.Menu.Leave.GetGlobalRect()) && game.Menu.Saved.ItemCount == 1);
        tick = game.World.Tick;
        hash = game.World.StateHash();
        Click(MouseButton.Left, game.Menu.Keep.GetGlobalRect().GetCenter());
        await Seconds(0.3);
        Check("the menu saves under a new name", !game.Menu.Visible && SavedGame.Names.Count == 2 && SavedGame.Names[0].StartsWith("M8 Ordos against Atreides, "));
        PressKey(Key.Escape);
        await Seconds(0.3);
        Click(MouseButton.Left, game.Menu.LoadIt.GetGlobalRect().GetCenter());
        await Until(() => game.IsLoading, 1);
        await Until(() => !game.IsLoading, 60);
        Check("and loads the newest", game.World.Tick >= tick && game.World.Tick < tick + 25 && game.MapId == "M8");

        // As if another version had made it.
        string file = Path.Combine(SavedGame.Folder, SavedGame.Quick + ".json"), text = File.ReadAllText(file);
        File.WriteAllText(file, text.Replace("\"Difficulty\":\"Hard\"", "\"Difficulty\":\"Easy\""));
        World before = game.World;
        PressKey(Key.F9);
        await Until(() => game.IsLoading, 1);
        await Until(() => !game.IsLoading, 60);
        await Seconds(0.2);
        Check("a game that turns out differently is refused, and the running one goes on", game.World == before && game.Notice.Contains("another version"));
        File.WriteAllText(file, "{ broken");
        PressKey(Key.F9);
        await Seconds(0.5);
        Check("so is a broken file", game.World == before && !game.IsLoading && game.Notice.Contains("cannot be loaded"));
    }

    private async Task Sandworms()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Atreides, enemy: House.Harkonnen);
        World world = game.World;
        WormRules rules = game.WormRules!;
        Check("the rules' values", rules is { MaxSurface: 1, SurfaceChance: 6000, BurstChance: 5000, MinLife: 600, MaxLife: 1000, FirstTick: 1000, AttractionRadius: 32, SightRange: 12, Speed: 160, Health: 5000, Bite: { Damage: 1000, ReloadTicks: 100 } });
        world.SetWorms(rules with { FirstTick = int.MaxValue }, 1);
        Player me = world.Players[Scenario.Human];
        UnitType type = me.Yard!.Builds!.SelectMany(b => b.Produces ?? []).First(u => u.Name == "ATTrike"), tank = me.Yard.Builds!.SelectMany(b => b.Produces ?? []).First(u => u.Name == "ATMinotaurus");
        Check("what worms like", type is { TastyToWorms: true, WormAttraction: 4 } && tank.WormAttraction == 7);
        // The middle of a wide stretch of sand, far from anything that could be eaten as well.
        bool Open(Cell c, int radius) => Enumerable.Range(-radius, 2 * radius + 1).All(x => Enumerable.Range(-radius, 2 * radius + 1).All(y => world.Map.Contains(new(c.X + x, c.Y + y)) && world.Map.TerrainAt(new(c.X + x, c.Y + y)) == Terrain.Sand && world.OccupantAt(new(c.X + x, c.Y + y)) == 0));
        Cell middle = Placement.Around(new(world.Map.Width / 2, world.Map.Height / 2), 60).First(c => Open(c, 8));
        game.Rig.Distance = 26;
        game.Rig.LookAtGround(middle.X, middle.Y);

        async Task<WormView> Comes(WormKind kind, Cell at)
        {
            Worm worm = world.AddWorm(kind, at);
            await Until(() => game.WormViews.ContainsKey(worm.Id), 2);
            return game.WormViews[worm.Id];
        }

        Unit prey = world.AddUnit(me, type, middle);
        int flashes = game.FlashCount;
        WormView small = await Comes(WormKind.Small, middle);
        await Seconds(1.4);
        Shot("150-sign");
        Check("lightning on the sand comes first", small.Worm.Phase == WormPhase.Sign && !small.IsUp && game.FlashCount > flashes);
        await Until(() => small.Worm is { Phase: WormPhase.Up, PhaseTicks: > 62 }, 8);
        Shot("151-small-rises");
        Check("then the worm", small.IsUp);
        await Until(() => small.Worm.PhaseTicks > World.WormBiteTick, 5);
        await Seconds(0.2);
        Shot("152-small-bites");
        Check("it swallows the trike whole", prey.Swallowed && !world.Units.Contains(prey) && small.Bites == 1);
        game.Speed = 4;
        await Until(() => game.WormViews.Count == 0, 8);
        game.Speed = 1;
        Check("and is gone", game.WormViews.Count == 0);

        WormView big = await Comes(WormKind.Big, middle);
        await Until(() => big.Worm is { Phase: WormPhase.Up, PhaseTicks: > 75 }, 12);
        Shot("153-big");
        Check("a big one", big.IsUp && big.Model!.Playing == "Stationary");
        game.Speed = 8;
        await Until(() => game.WormViews.Count == 0, 8);
        game.Speed = 1;

        Unit target = world.AddUnit(me, type, new(middle.X + 6, middle.Y));
        WormView surface = await Comes(WormKind.Surface, new(middle.X - 7, middle.Y));
        await Until(() => surface.Worm.Phase == WormPhase.Up && surface.Worm.NextCell != null && surface.Position.X > middle.X - 5, 10);
        Shot("154-surface");
        Check("a surface worm goes after the next one", surface.IsUp && surface.Worm.Prey == target.Id);
        await Until(() => !world.Units.Contains(target), 20);
        await Seconds(0.3);
        Shot("155-eaten");
        Check("and gets it", !world.Units.Contains(target) && surface.Bites >= 1);
        Unit gunner = world.AddUnit(me, tank with { TastyToWorms = false }, new(middle.X - 4, middle.Y - 4));
        await Until(() => surface.Worm.Health < rules.Health, 10);
        await Seconds(0.3);
        Shot("156-fight");
        Check("tanks fire at it", surface.Worm.Health < rules.Health && gunner.AttackTarget == surface.Worm.Id);
        game.Speed = 8;
        await Until(() => game.WormViews.Count == 0, 20);
        game.Speed = 1;
        Check("in the end it goes away", game.WormViews.Count == 0);
    }

    private async Task Sights()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Atreides, enemy: House.Harkonnen, sight: Sight.Fog);
        World world = game.World;
        Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
        Building home = world.Buildings.First(b => b.Owner == me.Id), target = world.Buildings.First(b => b.Owner == enemy.Id && b.Type.Name == "HKBarracks");
        GroundView ground = game.MapView.Ground!;
        Check("nothing of the enemy shows, not even before the first tick", game.Views.Where(v => v.Entity.Owner == enemy.Id).All(v => !v.Visible) && game.Views.Any(v => v.Entity.Owner == enemy.Id));
        await Seconds(0.5);
        Check("the base is bright and the rest of the map black", ground.BrightnessAt(home.Origin) == 255 && ground.BrightnessAt(target.Origin) == 0);
        Check("the rules' values", home.Type.SightRange == 10 && world.Units.First(u => u.Type.IsHarvester).Type.SightRange == 6);
        game.Rig.Distance = 40;
        game.Rig.LookAtGround(home.Origin.X, home.Origin.Y);
        await Seconds(0.4);
        Shot("140-home");

        // Next to the enemy's barracks, but not in reach of anything that shoots.
        UnitType scout = me.Yard!.Builds!.SelectMany(b => b.Produces ?? []).First(u => u.Name == "ATScout") with { SightRange = 9, HidesWhenStill = false };
        Cell near = Placement.Around(target.Origin, 30).First(c => Math.Abs(c.X - target.Origin.X) + Math.Abs(c.Y - target.Origin.Y) >= 7 && world.Map.CanPass(c, scout.MoveClass) && world.OccupantAt(c) == 0 && world.Map.BuildingAt(c) == 0);
        game.Rig.Distance = 30;
        game.Rig.LookAtGround(target.Origin.X, target.Origin.Y);
        await Seconds(0.3);
        Shot("141-dark");
        Unit gunner = world.AddUnit(me, me.Yard.Builds!.SelectMany(b => b.Produces ?? []).First(u => u.Name == "ATSniper"), Placement.Around(home.Origin, 20).First(c => world.Map.CanPass(c, MoveClass.Infantry) && world.OccupantAt(c) == 0 && world.Map.BuildingAt(c) == 0));
        await Seconds(0.3);
        Unit eyes = world.AddUnit(me, scout, near);
        await Until(() => ViewOf(target).Visible, 2);
        await Seconds(0.5);
        Shot("142-seen");
        Check("a scout uncovers it", ViewOf(target) is { Visible: true, Dimmed: false } && ground.BrightnessAt(target.Origin) == 255);
        Unit foe = world.AddUnit(enemy, scout with { Name = "HKScout" }, Placement.Around(near, 5).First(c => world.Map.CanPass(c, scout.MoveClass) && world.OccupantAt(c) == 0 && world.Map.BuildingAt(c) == 0));
        await Seconds(0.6);
        Check("and an enemy next to him", ViewOf(foe).Visible);

        game.Rig.LookAtGround(eyes.Cell.X, eyes.Cell.Y);
        await Seconds(0.3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(eyes)));
        await Seconds(0.2);
        Check("he can be selected", game.IsSelected(eyes.Id));
        Cell away = Placement.Around(home.Origin, 30).First(c => world.Map.CanPass(c, scout.MoveClass) && world.OccupantAt(c) == 0 && world.Map.BuildingAt(c) == 0);
        game.Rig.LookAtGround(away.X, away.Y);
        await Seconds(0.3);
        Click(MouseButton.Right, ScreenOf(away.X + 0.5f, away.Y + 0.5f));
        game.Speed = 8;
        await Until(() => !world.IsVisible(me.Id, target.Origin) && !world.IsVisible(me.Id, foe.Cell) && !world.CanSee(me.Id, target), 30);
        game.Speed = 1;
        await Seconds(0.7);
        game.Rig.LookAtGround(target.Origin.X, target.Origin.Y);
        await Seconds(0.4);
        Shot("143-remembered");
        Check("out of sight the building is remembered and dimmed", ViewOf(target) is { Visible: true, Dimmed: true } && ground.BrightnessAt(target.Origin) == GroundView.Remembered);
        Check("but the unit is gone", !ViewOf(foe).Visible);
        Vector2 door = ScreenOf(target.Origin.X + target.Type.Width / 2f, target.Origin.Y + target.Type.Height / 2f);
        PressKey(Key.X);
        await Seconds(0.2);
        game.Rig.LookAtGround(gunner.Cell.X, gunner.Cell.Y);
        await Seconds(0.3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(gunner)));
        await Seconds(0.2);
        game.Rig.LookAtGround(target.Origin.X, target.Origin.Y);
        await Seconds(0.3);
        Click(MouseButton.Right, door);
        await Seconds(0.3);
        Check("a remembered building can be attacked", gunner.AttackTarget == target.Id);

        // Hills: somebody at the foot of a plateau does not see what is on it, but is seen from its edge.
        game.Load("M8", human: House.Atreides, enemy: House.Harkonnen, sight: Sight.Fog);
        world = game.World;
        me = world.Players[Scenario.Human];
        Check("the rules' values for high ground", world.Ground == new GroundRules(World.CellSize, 2 * World.CellSize, 50, 50));
        var armed = me.Yard!.Builds!.SelectMany(b => b.Produces ?? []).ToList();
        Check("the Minotaurus gains from height, the trike does not", armed.First(u => u.Name == "ATMinotaurus").HeightBonus && !armed.First(u => u.Name == "ATTrike").HeightBonus);
        UnitType watcher = scout with { SightRange = 10 };
        bool Free(Cell c, int level) => world.Map.Contains(c) && world.Map.CanPass(c, MoveClass.Vehicle) && world.OccupantAt(c) == 0 && world.Map.LevelAt(c) == level && !world.IsVisible(me.Id, c);
        // Four tiles of desert, a cliff of at most three, five tiles of plateau.
        var (foot, edge, far) = (from y in Enumerable.Range(20, world.Map.Height - 40)
                                 from x in Enumerable.Range(20, world.Map.Width - 40)
                                 where Enumerable.Range(0, 4).All(i => Free(new(x - i, y), 0)) && Enumerable.Range(4, 5).All(i => Free(new(x + i, y), 2))
                                 select (new Cell(x, y), new Cell(x + 4, y), new Cell(x + 8, y))).First();
        game.Rig.Distance = 28;
        game.Rig.LookAtGround(edge.X, edge.Y);
        Unit below = world.AddUnit(me, watcher, foot);
        await Until(() => world.IsVisible(me.Id, foot), 2);
        await Seconds(0.5);
        Shot("144-below");
        Check("from below the plateau is dark", !world.IsVisible(me.Id, far) && world.IsVisible(me.Id, new(foot.X - 3, foot.Y)) && ground != game.MapView.Ground && game.MapView.Ground!.BrightnessAt(far) == 0);
        Unit above = world.AddUnit(me, watcher, edge);
        await Until(() => world.IsVisible(me.Id, far), 2);
        await Seconds(0.5);
        Shot("145-above");
        Check("from its edge both levels are in view", world.IsVisible(me.Id, far) && above.Cell == edge && below.Cell == foot);

        game.Load("M8", fullBase: true, human: House.Atreides, enemy: House.Harkonnen, sight: Sight.All);
        await Seconds(0.3);
        Check("with the whole map in view everything shows", game.Views.All(v => v.Visible && !v.Dimmed) && game.MapView.Ground!.BrightnessAt(target.Origin) == 255);
    }

    private async Task Stealth()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Atreides, enemy: House.Harkonnen);
        await Seconds(0.5);
        World world = game.World;
        Player me = world.Players[Scenario.Human], enemy = world.Players[Scenario.Enemy];
        UnitType Type(string name) => me.Yard!.Builds!.Concat(enemy.Yard!.Builds!).SelectMany(b => b.Produces ?? []).First(u => u.Name == name);
        UnitType scout = Type("ATScout"), sniper = Type("ATSniper"), apc = Type("ATAPC"), spy = Type("HKScout");
        Check("the rules' values", scout is { HidesWhenStill: true, DetectionRange: 5 * World.CellSize, Spared: true, Cost: 30 } && apc.HidesWhenStill && spy.HidesWhenStill &&
            !sniper.HidesWhenStill && sniper.AtLevel(3).HidesWhenStill && !Type("HKAssault").HidesWhenStill);
        Building barracks = world.Buildings.First(b => b.Type.Name == "ATBarracks");
        Vector3 home = ViewOf(barracks).Position;
        game.Rig.Distance = 18;
        game.Rig.LookAtGround(home.X, home.Z);
        await Seconds(0.3);
        Click(MouseButton.Left, ScreenOf(barracks.Origin.X + barracks.Type.Width / 2f, barracks.Origin.Y + barracks.Type.Height / 2f));
        await Seconds(0.2);
        PressKey(Key.Key1 + barracks.Type.Produces!.ToList().IndexOf(scout));
        game.Speed = 8;
        await Until(() => world.Units.Any(u => u.Type == scout), 20);
        game.Speed = 1;
        Check("scouts can be trained", world.Units.Any(u => u.Type == scout));

        Cell open = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 60).First(c => Placement.Around(c, 8).All(n => world.Map.CanPass(n, MoveClass.Vehicle) && world.OccupantAt(n) == 0));
        Unit carrier = world.AddUnit(me, apc with { Weapon = null }, open), foe = world.AddUnit(enemy, spy, new Cell(open.X - 4, open.Y - 2));
        game.Rig.Distance = 15;
        game.Rig.LookAtGround(open.X - 1, open.Y);
        await Seconds(0.4);
        Shot("130-visible");
        Check("both are seen at first", ViewOf(foe).Visible && !ViewOf(carrier).Shimmers);
        await Until(() => carrier.IsHidden && foe.IsHidden, 5);
        await Seconds(0.3);
        Shot("131-hidden");
        Check("our own shimmers", ViewOf(carrier).Shimmers && ViewOf(carrier).Visible);
        Check("the enemy's is gone", !ViewOf(foe).Visible);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(carrier)));
        await Seconds(0.2);
        Check("ours can be selected and says so", game.IsSelected(carrier.Id) && game.StatusText().Contains("hidden"));

        Unit gunner = world.AddUnit(me, sniper, new Cell(open.X + 2, open.Y - 2));
        await Seconds(0.5);
        Vector2 there = game.ScreenPosition(ViewOf(foe));
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(gunner)));
        await Seconds(0.1);
        Click(MouseButton.Right, there);
        await Seconds(0.3);
        Check("nobody can be told to attack what is not seen", gunner.AttackTarget == 0 && gunner.Activity == Activity.Moving && foe.Health == spy.MaxHealth);
        PressKey(Key.X);
        await Until(() => gunner.Activity == Activity.Idle, 3);
        Unit finder = world.AddUnit(me, scout, new Cell(open.X, open.Y - 3));
        await Until(() => ViewOf(foe).Visible, 2);
        Check("a scout finds it", ViewOf(foe).Visible && foe.IsHidden);
        Shot("132-found");
        await Until(() => foe.Health == 0, 15);
        Check("and then it is shot", foe.Health == 0);

        game.Issue(new MoveCommand(Scenario.Human, carrier.Id, new Cell(open.X + 3, open.Y + 3)));
        await Until(() => carrier.NextCell != null, 3);
        await Seconds(0.2);
        Check("moving gives it away", !carrier.IsHidden && !ViewOf(carrier).Shimmers);
        Shot("133-moving");
        if (Sounds.Available(Main.GameData))
            Check("going into hiding and coming out is heard", game.Sounds!.Played.GetValueOrDefault("Stealth") > 0 && game.Sounds.Played.GetValueOrDefault("UnStealth") > 0);
    }

    /// <summary>The Deviator turns a tank, which then takes orders until its time is up.</summary>
    private async Task Deviating()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Ordos, enemy: House.Harkonnen);
        await Seconds(0.5);
        World world = game.World;
        UnitType Type(string name) => world.Buildings.SelectMany(b => b.Type.Produces ?? []).First(u => u.Name == name);
        Check("the gas works for 500 ticks, infantry is immune", Type("ORDeviator").Weapon!.DeviateTicks == 500 && Type("HKAssault").CanBeDeviated && !Type("HKTrooper").CanBeDeviated);
        Cell open = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 20).First(c => Placement.Around(c, 7).All(n => world.Map.CanPass(n, MoveClass.Vehicle) && world.OccupantAt(n) == 0));
        Unit deviator = world.AddUnit(world.Players[Scenario.Human], Type("ORDeviator"), new Cell(open.X, open.Y + 3));
        Unit tank = world.AddUnit(world.Players[Scenario.Enemy], Type("HKAssault") with { Weapon = Type("HKAssault").Weapon! with { Damage = 0 }, Second = null }, new Cell(open.X, open.Y - 2));
        game.Rig.Distance = 15;
        game.Rig.LookAtGround(open.X, open.Y);
        await Seconds(0.3);
        Shot("95-before");
        ModelView before = ViewOf(tank).Model!;
        await Until(() => tank.Owner == Scenario.Human, 20);
        Check("the tank changes sides", tank.Owner == Scenario.Human && tank.Home == Scenario.Enemy);
        await Seconds(0.4);
        Check("and its colour", ViewOf(tank).Model != before);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(tank)));
        await Seconds(0.3);
        Check("it can be selected", game.Selection.SequenceEqual(new[] { tank.Id }) && game.StatusText().Contains("deviated"));
        Shot("96-deviated");
        Cell start = tank.Cell;
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(tank)) + new Vector2(140, 0));
        await Until(() => tank.Cell != start, 5);
        Check("and takes orders", tank.Cell != start);
        game.Issue(new MoveCommand(Scenario.Human, deviator.Id, new Cell(open.X, open.Y + 20))); // or it would gas the tank again
        game.Speed = 4;
        await Until(() => tank.Owner == Scenario.Enemy, 30);
        game.Speed = 1;
        await Seconds(0.3);
        Check("it goes back and is no longer selected", tank.Owner == Scenario.Enemy && game.Selection.Count == 0);
        Shot("97-back");
    }

    /// <summary>The Ordos shields take hits, light up and recharge.</summary>
    private async Task Shields()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true, human: House.Ordos, enemy: House.Harkonnen);
        await Seconds(0.5);
        World world = game.World;
        UnitType Type(string name) => world.Buildings.SelectMany(b => b.Type.Produces ?? []).First(u => u.Name == name);
        Cell open = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 20).First(c => Placement.Around(c, 6).All(n => world.Map.CanPass(n, MoveClass.Vehicle) && world.OccupantAt(n) == 0));
        // Unarmed, so that nobody interferes.
        string[] names = ["ORLaserTank", "ORAPC", "ORDeviator"];
        var shielded = names.Select((n, i) => world.AddUnit(world.Players[Scenario.Human], Type(n) with { Weapon = null, Second = null }, new Cell(open.X - 4 + 4 * i, open.Y))).ToList();
        Check("shields as in the rules", shielded.Select(u => u.Type.MaxShield).SequenceEqual(new[] { 300, 500, 800 }) && shielded.All(u => u.Type is { ShieldRepair: 1, SelfRepair: 1 }));
        Check("the others have none", !world.Units.Any(u => u.Type.MaxShield > 0 && !shielded.Contains(u)) && Type("HKBuzzsaw").SelfRepair == 0);
        game.Rig.Distance = 14;
        game.Rig.LookAtGround(open.X, open.Y + 1);
        await Seconds(0.5);
        Check("no bubble without a hit", shielded.All(u => !ViewOf(u).Model!.ShieldShows));
        var gunners = shielded.Select(u => world.AddUnit(world.Players[Scenario.Enemy], Type("HKBuzzsaw"), new Cell(u.Cell.X, u.Cell.Y + 4))).ToList();
        for (int i = 0; i < 3; i++) game.Issue(new AttackCommand(Scenario.Enemy, gunners[i].Id, shielded[i].Id));
        var lit = new HashSet<int>();
        bool pictured = false;
        for (ulong end = Time.GetTicksMsec() + 15_000; lit.Count < 3 && Time.GetTicksMsec() < end;)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            foreach (Unit u in shielded) if (world.Units.Contains(u) && ViewOf(u).Model!.ShieldShows) lit.Add(u.Id);
            if (lit.Count > 0 && !pictured) { pictured = true; Shot("90-shield"); }
        }
        Check($"every shield lights up when hit ({lit.Count})", lit.Count == 3);
        await Until(() => shielded.All(u => u.Shield < u.Type.MaxShield), 5);
        Shot("91-shield-bars");
        foreach (Unit g in gunners) game.Issue(new MoveCommand(Scenario.Enemy, g.Id, new Cell(g.Cell.X, g.Cell.Y + 14)));
        game.Speed = 8;
        await Until(() => shielded.All(u => u.Shield == u.Type.MaxShield && u.Health == u.Type.MaxHealth), 40);
        game.Speed = 1;
        Check("shields and health come back", shielded.All(u => u.Shield == u.Type.MaxShield && u.Health == u.Type.MaxHealth));
        await Seconds(1);
        Check("the bubbles are gone", shielded.All(u => !ViewOf(u).Model!.ShieldShows));
    }

    /// <summary>Every house can be played, and chosen in the menu.</summary>
    private async Task Houses()
    {
        game.OpponentActive = false;
        foreach (House house in House.All)
        {
            House enemy = house == House.Ordos ? House.Ordos : House.All.First(h => h != house); // once against its own kind
            game.Load("M8", fullBase: true, human: house, enemy: enemy);
            await Seconds(1.5);
            World world = game.World;
            string code = house.Code;
            Check($"{house.Name}: own buildings and units", world.Buildings.Concat<Entity>(world.Units).All(e =>
                (e is Unit u ? u.Type.Name : ((Building)e).Type.Name) is var n && (n is "Harvester" or "Carryall" || n.StartsWith(game.Houses[e.Owner].Code))));
            Check($"{house.Name}: everything has its original model", game.Views.All(v => v.Model != null));
            if (game.Sounds is { } sounds)
            {
                Check($"{house.Name}: its music plays ({sounds.Track})", sounds.TrackGroup?.Contains(house.Name) == true);
                foreach (string type in new[] { house.Escort[0], house.Escort[^1], "Harvester" })
                {
                    Unit unit = type != "Harvester" ? world.Units.First(u => u.Owner == Scenario.Human && u.Type.Name == type)
                        : world.AddUnit(world.Players[Scenario.Human], world.AllUnits.First(u => u.Type.Name == type).Type, // the others may be hanging from carryalls
                            Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 12).First(c => world.Map.CanPass(c, MoveClass.Vehicle) && world.OccupantAt(c) == 0));
                    if (type == "Harvester") await Seconds(0.2);
                    string reply = (type == "Harvester" ? code : "") + type + "Selection";
                    int before = sounds.Played.GetValueOrDefault(reply);
                    game.Rig.LookAtGround(ViewOf(unit).Position.X, ViewOf(unit).Position.Z);
                    await Seconds(0.2);
                    Click(MouseButton.Left, game.ScreenPosition(ViewOf(unit)));
                    await Seconds(0.2);
                    Check($"{house.Name}: {type} answers in its own voice", sounds.Played.GetValueOrDefault(reply) == before + 1);
                }
            }
            // One of everything that can be built, side by side, to look at.
            Building yard = world.Buildings.First(b => b.Owner == Scenario.Human && b.Type.Builds != null);
            foreach (int owner in new[] { Scenario.Human, Scenario.Enemy })
            {
                var types = yard.Type.Builds!.SelectMany(b => b.Produces ?? []).Where(t => !t.MoveClass.Flies).ToList();
                var middle = new Cell(world.Map.Width / 2, world.Map.Height / 2 + owner * 6);
                foreach (UnitType type in types)
                    if (Placement.Around(middle, 12).Where(c => world.Map.CanPass(c, type.MoveClass) && Placement.Around(c, 1).All(n => world.OccupantAt(n) == 0)).Cast<Cell?>().FirstOrDefault() is { } spot)
                        world.AddUnit(world.Players[owner], type with { Weapon = null, Second = null }, spot);
            }
            game.Rig.Distance = 20;
            game.Rig.LookAtGround(world.Map.Width / 2, world.Map.Height / 2 + 3);
            await Seconds(0.6);
            Shot("80-units-" + house.Name);
            Check($"{house.Name}: every vehicle and soldier has a model", game.Views.All(v => v.Model != null));
            game.Rig.Distance = 34;
            game.Rig.LookAtGround(yard.Origin.X, yard.Origin.Y);
            await Seconds(0.4);
            Shot("81-base-" + house.Name);
        }
        Check("the opponent of the same house has another colour", EntityView.PlayerColours[0] != EntityView.PlayerColours[1]);

        int tick = game.World.Tick;
        Push(new InputEventKey { Keycode = Key.G, Pressed = true });
        await Seconds(0.3);
        tick = game.World.Tick;
        Check("G opens the menu with the current choices", game.Menu.Visible && House.All[game.Menu.Mine.Selected] == House.Ordos && game.Menu.FullBase.ButtonPressed && game.Menu.Level.Selected == (int)Difficulty.Normal && game.Menu.Sight.Selected == (int)Sight.All && !game.Menu.Worms.ButtonPressed);
        Shot("82-menu");
        await Seconds(0.3);
        Check("the game waits meanwhile", game.World.Tick == tick);
        game.Menu.Mine.Select(1);
        game.Menu.Theirs.Select(2);
        game.Menu.Map.Select(2);
        game.Menu.FullBase.ButtonPressed = false;
        game.Menu.Tech.Value = 3;
        game.Menu.Level.Select((int)Difficulty.Hard);
        game.Menu.Sight.Select((int)Sight.Fog);
        game.Menu.Worms.ButtonPressed = true;
        Click(MouseButton.Left, game.Menu.Start.GetGlobalRect().GetCenter());
        await Seconds(1);
        Check("the menu starts what was chosen", !game.Menu.Visible && game.Houses.SequenceEqual(new[] { House.Harkonnen, House.Ordos }) && game.TechLevel == 3 && game.Sight == Sight.Fog && game.Worms &&
            game.MapId != "M8" && !game.World.Buildings.Any() && game.World.Units.Any(u => u.Type.Name == "ORDustScout"));
        Check("and it runs", game.World.Tick > 0);
        // The original's numbers: on hard a person pays 125% and waits 125%, the computer 50% and 75%.
        BuildingType[] traps = [.. game.World.Players.Select(p => p.Yard!.Builds!.First(b => b.PowerGenerated > 0))];
        game.Load("M8", enemy: House.Atreides);
        BuildingType normal = game.World.Players[0].Yard!.Builds!.First(b => b.PowerGenerated > 0);
        Check("hard makes building dear for the player and cheap for the computer", game.Difficulty == Difficulty.Normal &&
            traps[0].Cost == normal.Cost * 125 / 100 && traps[1].Cost == normal.Cost / 2 && traps[0].BuildTicks == normal.BuildTicks * 125 / 100 && traps[1].BuildTicks == normal.BuildTicks * 75 / 100);
        Check("on normal both pay the same", game.World.Players[1].Yard!.Builds!.First(b => b.PowerGenerated > 0).Cost == normal.Cost);
    }

    /// <summary>Plays a small fight and records what is heard.</summary>
    private async Task Sound()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true);
        if (game.Sounds is not { } sounds)
        {
            GD.Print("     no sound files, nothing to check");
            Check("without sound files the game stays silent", true);
            return;
        }
        var recorder = new AudioEffectRecord { Format = AudioStreamWav.FormatEnum.Format16Bits };
        AudioServer.AddBusEffect(0, recorder);
        recorder.SetRecordingActive(true);
        World world = game.World;
        await Seconds(0.5);
        int Heard(string name) => sounds.Played.GetValueOrDefault(name);
        Check($"music plays ({sounds.Track})", sounds.Track != null);
        Push(new InputEventKey { Keycode = Key.M, Pressed = true });
        await Seconds(0.2);
        Check("M turns it off", sounds.Track == null);

        UnitType Type(string name) => world.Buildings.SelectMany(b => b.Type.Produces ?? []).First(u => u.Name == name);
        Cell open = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 20).First(c => Placement.Around(c, 8).All(n => world.Map.CanPass(n, MoveClass.Vehicle) && world.OccupantAt(n) == 0));
        Unit walker = world.AddUnit(world.Players[Scenario.Human], Type("ATMongoose"), new Cell(open.X - 7, open.Y));
        Unit prey = world.AddUnit(world.Players[Scenario.Enemy], Type("HKBuzzsaw") with { Weapon = null, MaxHealth = 1500 }, new Cell(open.X + 4, open.Y));
        game.Rig.Distance = 18;
        game.Rig.LookAtGround(open.X, open.Y);
        await Seconds(0.4);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(walker)));
        await Seconds(1.2);
        Check("a selected unit reports", Heard("ATMongooseSelection") == 1);
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(walker)) + new Vector2(330, 60));
        await Seconds(3);
        Check("it confirms an order to move", Heard("ATMongooseMove") == 1);
        Check($"its steps are heard ({Heard("ATThumpStep")})", Heard("ATThumpStep") >= 2);
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(prey)));
        await Seconds(0.5);
        Check("and an order to attack", Heard("ATMongooseAttack") == 1);
        await Until(() => prey.Health <= 0, 30);
        await Seconds(1.5);
        Check($"its gun is heard once per shot ({Heard("ATMongooseMissile")})", Heard("ATMongooseMissile") == Mathf.CeilToInt(1500f / walker.Type.Weapon!.DamageTo(prey.Type.Armour)));
        Check("the animation adds no second gun", Heard("ATCannonSingleLoudShot") + Heard("CannonSingleLoudShot") == 0);
        Check("the wreck explodes loudly", sounds.Played.Keys.Any(k => k.Contains("Small", StringComparison.OrdinalIgnoreCase) || k.Contains("bang", StringComparison.OrdinalIgnoreCase)));
        Check("the enemy's loss is not announced", Heard("UnitLost") == 0);

        Building yard = world.Buildings.First(b => b.Owner == Scenario.Human && b.Type.Builds != null);
        Push(new InputEventKey { Keycode = Key.B, Pressed = true });
        await Seconds(0.2);
        game.Train(0);
        await Seconds(0.3);
        Check("a building order is announced", Heard("Building") == 1);
        game.Speed = 8;
        await Until(() => yard.Ready != null, 40);
        game.Speed = 1;
        await Seconds(3);
        Check("and that it is complete", Heard("ConstructionComplete") == 1);
        Push(new InputEventKey { Keycode = Key.N, Pressed = true });
        int before = sounds.Played.Values.Sum();
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(walker)));
        await Seconds(0.3);
        Check("N silences the rest", sounds.Played.Values.Sum() == before);
        Push(new InputEventKey { Keycode = Key.N, Pressed = true });

        recorder.SetRecordingActive(false);
        AudioStreamWav heard = recorder.GetRecording();
        heard.SaveToWav($"{folder}/70-fight.wav");
        byte[] samples = heard.Data; // a copy each time
        int peak = 0;
        for (int i = 0; i + 1 < samples.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(samples, i)));
        GD.Print("     " + string.Join(", ", sounds.Played.Select(p => $"{p.Key} {p.Value}")));
        Check($"something came out of the mixer (peak {100 * peak / 32768}%)", peak is > 2000 and < 32000);
    }

    /// <summary>Has several kinds of weapons fire at a tank that cannot shoot back.</summary>
    private async Task Shots()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true);
        World world = game.World;
        await Seconds(0.3);
        var made = new[] { "ATFactory", "HKFactory" }.SelectMany(n => world.Buildings.First(b => b.Type.Name == n).Type.Produces!).ToList();
        UnitType Type(string name) => made.First(u => u.Name == name);
        Cell open = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 20).First(c => Placement.Around(c, 8).All(n => world.Map.CanPass(n, MoveClass.Vehicle) && world.OccupantAt(n) == 0));
        UnitType prey = Type("Harvester") with { MaxHealth = 60000 };
        int number = 46;
        foreach (string name in new[] { "HKMissile", "ATMinotaurus", "HKDevastator", "HKFlame", "ATSonicTank", "HKBuzzsaw" })
        {
            Unit target = world.AddUnit(world.Players[Scenario.Enemy], prey, new Cell(open.X + 3, open.Y));
            game.Issue(new StopCommand(Scenario.Enemy, target.Id));
            game.Rig.Distance = 15;
            game.Rig.LookAtGround(open.X, open.Y);
            await Seconds(0.5);
            game.Speed = 0.5;
            int flashes = game.FlashCount;
            // Only now, because it opens fire on its own.
            Unit gun = world.AddUnit(world.Players[Scenario.Human], Type(name), new Cell(open.X - (name == "HKFlame" ? 0 : 3), open.Y));
            game.Issue(new AttackCommand(Scenario.Human, gun.Id, target.Id));
            bool flies = gun.Type.Weapon!.Speed > 0 && name != "HKFlame"; // its jets are drawn like flashes
            if (flies)
            {
                await Until(() => game.Shots.Any(), 10);
                Check($"{name}: the shot is seen and does no harm yet", game.Shots.Any() && target.Health == prey.MaxHealth);
                if (name == "HKDevastator") Check("its rockets fly along with the plasma", world.Projectiles.Any(p => p.Weapon == gun.Type.Second) && game.Shots.Count() > 1);
                await Until(() => !game.Shots.Any() || world.Projectiles.Any(p => p.Travelled > 3 * World.CellSize), 5);
            }
            else
            {
                await Until(() => game.FlashCount > flashes, 10);
                if (name == "HKFlame") await Seconds(0.4);
            }
            Shot($"{number++}-{name}");
            await Until(() => target.Health < prey.MaxHealth, 10);
            await Seconds(0.05);
            Check($"{name}: it hits", target.Health < prey.MaxHealth);
            Shot($"{number++}-{name}-hit");
            game.Speed = 1;
            game.Issue(new MoveCommand(Scenario.Human, gun.Id, new Cell(open.X - 8, open.Y + 8)));
            game.Issue(new MoveCommand(Scenario.Enemy, target.Id, new Cell(open.X + 8, open.Y - 8)));
            await Until(() => gun.Cell.Y > open.Y + 2 && target.Cell.Y < open.Y - 2, 20);
            game.Load("M8", fullBase: true); // clears the field
            world = game.World;
            await Seconds(0.3);
        }

        Unit killer = world.AddUnit(world.Players[Scenario.Human], Type("HKBuzzsaw"), new Cell(open.X - 8, open.Y)); // out of range at first
        game.Rig.Distance = 22;
        game.Rig.LookAtGround(open.X, open.Y);
        await Seconds(0.3);
        int before = game.ExplosionCount;
        Unit doomed = world.AddUnit(world.Players[Scenario.Enemy], prey with { MaxHealth = 1 }, new Cell(open.X + 1, open.Y));
        await Seconds(0.2);
        game.Issue(new AttackCommand(Scenario.Human, killer.Id, doomed.Id));
        await Until(() => doomed.Health <= 0, 10);
        for (int i = 0; i < 4; i++)
        {
            await Seconds(0.2);
            Shot($"58-explosion-{i}");
        }
        Check("a destroyed vehicle explodes with the original's explosion", game.ExplosionCount == before + 1);

        game.Load("M8", fullBase: true);
        world = game.World;
        await Seconds(0.3);
        // Turrets start out pointing up the map; the prey is below them.
        var defences = new[] { "ATConYard", "HKConYard" }.SelectMany(n => world.Buildings.First(b => b.Type.Name == n).Type.Builds!).Where(b => b.Weapon is { TurnRate: > 0 }).ToList();
        int count = defences.Count + 2;
        Cell row = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), world.Map.Width).First(c => Enumerable.Range(0, count).All(i =>
            defences.All(d => world.CanPlace(d, new Cell(c.X + 3 * i, c.Y))) && world.Map.CanPass(new Cell(c.X + 3 * i, c.Y + 4), prey.MoveClass) && world.OccupantAt(new Cell(c.X + 3 * i, c.Y + 4)) == 0));
        var guns = new[] { "ATMongoose", "ATAPC" }.Select((n, i) => (Entity)world.AddUnit(world.Players[Scenario.Human], Type(n), new Cell(row.X + 3 * i, row.Y))).ToList();
        guns.AddRange(defences.Select((d, i) => world.AddBuilding(world.Players[Scenario.Human], d with { WeaponNeedsPower = false }, new Cell(row.X + 6 + 3 * i, row.Y))));
        game.Rig.Distance = 19;
        game.Rig.LookAtGround(row.X + 3 * count / 2 - 1, row.Y + 2);
        await Seconds(0.4);
        Shot("60-turrets-before");
        var bait = guns.Select((_, i) => world.AddUnit(world.Players[Scenario.Enemy], prey, new Cell(row.X + 3 * i, row.Y + 4))).ToList();
        foreach (Unit b in bait) game.Issue(new StopCommand(Scenario.Enemy, b.Id));
        int Target(Entity e) => e is Unit u ? u.AttackTarget : ((Building)e).AttackTarget;
        await Until(() => guns.All(g => Target(g) != 0), 10);
        await Seconds(0.3);
        Shot("61-turrets-turning");
        await Seconds(5);
        Shot("62-turrets-aimed");
        foreach (Entity g in guns)
        {
            Entity at = bait.First(b => b.Id == Target(g));
            var ends = ViewOf(g).Model!.Muzzles;
            Vector3 barrel = ends.Aggregate(Vector3.Zero, (sum, e) => sum + e.GlobalPosition) / ends.Count - ViewOf(g).Position, way = ViewOf(at).Position - ViewOf(g).Position;
            float off = Mathf.RadToDeg(new Vector2(barrel.X, barrel.Z).AngleTo(new Vector2(way.X, way.Z)));
            string name = g is Unit u ? u.Type.Name : ((Building)g).Type.Name;
            Check($"{name} points its barrel at the target ({off:F0} degrees off)", ends.Count > 0 && Math.Abs(off) < 30); // the APC's sits beside the middle
        }
    }

    /// <summary>Has a factory shot at in steps, repaired a little and then destroyed.</summary>
    private async Task Damage()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true);
        World world = game.World;
        await Seconds(1);
        Building factory = world.Buildings.First(b => b.Type.Name == "ATFactory");
        game.Rig.Distance = 30;
        game.Rig.LookAtGround(factory.Origin.X + 3, factory.Origin.Y + 4);
        EntityView view = ViewOf(factory);
        Check("a whole factory smokes from its chimneys", view.Damage == 0 && view.EmitterCount > 0);
        await Seconds(1);
        Shot("40-whole");
        UnitType type = world.Buildings.First(b => b.Type.Name == "HKFactory").Type.Produces!.First(u => u.Name == "HKDevastator") with { Second = null }; // damage in small steps
        var guns = Placement.Around(new Cell(factory.Origin.X + 3, factory.Origin.Y + 12), 12).Where(c => world.Map.CanPass(c, type.MoveClass) && world.OccupantAt(c) == 0 && (c.X + c.Y) % 3 == 0)
            .Take(3).Select(c => world.AddUnit(world.Players[Scenario.Enemy], type, c)).ToList();
        Cell away = world.Buildings.First(b => b.Type.Name == "HKFactory").ExitCell!.Value;
        async Task ShootUntil(Entity target, Func<bool> done)
        {
            foreach (Unit g in guns) game.Issue(new AttackCommand(Scenario.Enemy, g.Id, target.Id));
            await Until(done, 90);
            foreach (Unit g in guns) game.Issue(new MoveCommand(Scenario.Enemy, g.Id, away)); // standing still they would go on shooting
        }
        await ShootUntil(factory, () => view.Damage == 1);
        await Seconds(0.5);
        Shot("41-damaged");
        Check("a damaged factory looks damaged", view.Damage == 1 && factory.Health * 3 <= factory.Type.MaxHealth * 2);
        await ShootUntil(factory, () => view.Damage == 2);
        await Seconds(1);
        Shot("42-burning");
        Check("a badly damaged one burns", view.Damage == 2 && view.EmitterCount > 4);
        game.Issue(new RepairCommand(Scenario.Human, factory.Id, true));
        game.Speed = 8;
        await Until(() => view.Damage < 2, 60);
        Check("repairs put the fire out", view.Damage == 1);
        game.Issue(new RepairCommand(Scenario.Human, factory.Id, false));
        game.Speed = 1;
        await ShootUntil(factory, () => factory.Health <= 0);
        await Seconds(0.8);
        Shot("43-collapsing");
        Check("it collapses when destroyed", IsInstanceValid(view) && view.Model is { Playing: "Explode" });
        await Seconds(5);
        Check("and is gone afterwards", !IsInstanceValid(view));

        UnitType tank = factory.Type.Produces!.First(u => u.Name == "ATMinotaurus");
        Unit victim = world.AddUnit(world.Players[Scenario.Human], tank, Placement.Around(guns[0].Cell, 12).First(c => world.Map.CanPass(c, tank.MoveClass) && world.OccupantAt(c) == 0));
        game.Rig.Distance = 20;
        await ShootUntil(victim, () => victim.Health * 3 <= victim.Type.MaxHealth);
        game.Rig.LookAtGround(victim.Cell.X, victim.Cell.Y);
        await Seconds(0.7);
        Shot("44-unit-burning");
        Check("a badly damaged vehicle burns", victim.Health > 0 && ViewOf(victim).EmitterCount == 2);
        await ShootUntil(victim, () => victim.Health <= 0);
        await Seconds(0.4);
        Shot("45-unit-exploding");
    }

    /// <summary>Has a tank shot at and repaired.</summary>
    private async Task Mending()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true);
        World world = game.World;
        await Seconds(0.3);
        var made = world.Buildings.First(b => b.Type.Name == "ATFactory").Type.Produces!;
        UnitType type = made.First(u => u.Name == "ATRepairUnit");
        Cell open = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 20).First(c => Placement.Around(c, 6).All(n => world.Map.CanPass(n, type.MoveClass) && world.OccupantAt(n) == 0));
        Unit tank = world.AddUnit(world.Players[Scenario.Human], made.First(u => u.Name == "ATMinotaurus"), open);
        Unit foe = world.AddUnit(world.Players[Scenario.Enemy], world.Units.First(u => u.Type.Name == "HKLightInf").Type, new Cell(open.X + 3, open.Y));
        game.Issue(new AttackCommand(Scenario.Enemy, foe.Id, tank.Id));
        await Until(() => foe.Health <= 0, 60);
        int hurt = tank.Health;
        Unit repairer = world.AddUnit(world.Players[Scenario.Human], type, new Cell(open.X, open.Y + 5));
        game.Rig.Distance = 20;
        game.Rig.LookAtGround(open.X, open.Y + 2);
        await Seconds(0.2);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(repairer)));
        await Seconds(0.1);
        Check("a repair vehicle can be selected", game.Selection.SequenceEqual(new[] { repairer.Id }) && ViewOf(repairer).Model != null);
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(tank)));
        await Until(() => World.IsMending(repairer, tank), 15);
        await Seconds(1.2);
        Shot("39-mending");
        Check("a right click has it repair a tank", hurt < tank.Type.MaxHealth && tank.Health > hurt && repairer.Patient == tank.Id);
        game.Speed = 8;
        await Until(() => tank.Health == tank.Type.MaxHealth, 60);
        await Seconds(0.2);
        game.Speed = 1;
        Check("until it is whole", tank.Health == tank.Type.MaxHealth && repairer.Activity == Activity.Idle);
    }

    /// <summary>Watches a harvester being carried, then ferries a trike by hand.</summary>
    private async Task Carryalls()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true);
        World world = game.World;
        bool Mine(Unit u) => u.Owner == Scenario.Human;
        Check("harvesters come with carryalls", world.Units.Count(u => Mine(u) && u.Type.Name == "Carryall") == world.Units.Count(u => Mine(u) && u.Type.IsHarvester));
        game.Speed = 4;
        Unit? Loaded() => world.Units.FirstOrDefault(u => Mine(u) && u.Load != null && u.Activity == Activity.Carrying);
        await Until(() => Loaded() != null, 120);
        game.Speed = 1;
        Check("a carryall picks up a harvester on its own", Loaded()?.Load?.Type.IsHarvester == true);
        if (Loaded() is not { } lifter) return;
        Unit cargo = lifter.Load!;
        game.Rig.Distance = 24;
        await Seconds(0.5);
        game.Rig.LookAtGround(ViewOf(lifter).Position.X, ViewOf(lifter).Position.Z);
        await Seconds(0.1);
        Shot("35-carryall");
        Check("the harvester hangs below it", lifter.Load != cargo || (ViewOf(cargo).Carrier == ViewOf(lifter) && ViewOf(cargo).Position.Y < ViewOf(lifter).Position.Y));
        await Until(() => world.Units.Contains(cargo), 60);
        Check("it is set down again", world.Units.Contains(cargo) && ViewOf(cargo).Carrier == null);

        // No short way to an advanced one: hangar, upgrade and tech level 6 all come first. So it is put on the map.
        UnitType type = world.Buildings.First(b => b.Type.Builds != null).Type.Builds!.First(b => b.Name == "ATHanger").Produces!.First(u => u.Name == "ATADVCarryall");
        Unit trike = world.Units.First(u => Mine(u) && u.Type.Name == "ATTrike");
        Unit ferry = world.AddUnit(world.Players[Scenario.Human], type, new Cell(trike.Cell.X + 4, trike.Cell.Y));
        await Seconds(0.3);
        game.Rig.LookAtGround(trike.Cell.X, trike.Cell.Y);
        await Seconds(0.3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(ferry)));
        await Seconds(0.2);
        Check("an advanced carryall can be selected", game.Selection.SequenceEqual(new[] { ferry.Id }));
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(trike)));
        await Until(() => ferry.Activity == Activity.Lifting && ferry.LiftLeft < 5, 20);
        Shot("36-lifting");
        await Until(() => ferry.Load == trike, 5);
        await Seconds(1.5);
        Check("a right click picks up a unit", ferry.Load == trike && game.StatusText().Contains("carrying ATTrike"));
        Shot("37-carrying");
        Cell from = trike.Cell, goal = Placement.Around(new Cell(from.X, from.Y - 6), 12).First(c => world.Map.CanPass(c, trike.Type.MoveClass) && world.OccupantAt(c) == 0 && world.Map.BuildingAt(c) == 0);
        game.Rig.LookAtGround(goal.X, goal.Y);
        await Seconds(0.3);
        Click(MouseButton.Right, ScreenOf(goal.X + 0.5f, goal.Y + 0.5f));
        await Until(() => ferry.Load == null, 20);
        await Seconds(0.3);
        Check("a right click on the ground sets it down there", world.Units.Contains(trike) && trike.Cell == goal);
        Shot("38-set-down");
        // Away from its friends, as they would shoot down a carryall that hovers over it.
        UnitType buzzsaw = world.Units.First(u => u.Owner == Scenario.Enemy && u.Type.Name == "HKBuzzsaw").Type;
        Cell lonely = Placement.Around(new Cell(world.Map.Width / 2, world.Map.Height / 2), 20).First(c => world.Map.CanPass(c, buzzsaw.MoveClass) && world.OccupantAt(c) == 0);
        Unit prey = world.AddUnit(world.Players[Scenario.Enemy], buzzsaw, lonely);
        game.Issue(new CarryCommand(Scenario.Human, ferry.Id, prey.Id));
        game.Speed = 4;
        await Until(() => ferry.Load == prey, 60);
        game.Speed = 1;
        Check("enemy units can be taken as well", ferry.Load == prey);
    }

    /// <summary>Builds a hangar, a helipad and an ornithopter, and sends it on a strike.</summary>
    private async Task Aircraft()
    {
        game.OpponentActive = false;
        game.Load("M8", fullBase: true);
        await Seconds(0.5);
        World world = game.World;
        Building yard = world.Buildings.First(b => b.Type.Name == "ATConYard");
        async Task<Building> Add(string name)
        {
            int item = yard.Type.Builds!.ToList().FindIndex(b => b.Name == name);
            game.Issue(new TrainCommand(Scenario.Human, yard.Id, item));
            game.Speed = 8;
            await Until(() => yard.Ready != null, 60);
            BuildingType type = yard.Type.Builds![item];
            int before = world.Buildings.Count;
            Cell site = Placement.Find(world, type, yard.Origin, 1, 40, c => world.IsNearBase(Scenario.Human, type, c))!.Value;
            game.Issue(new PlaceCommand(Scenario.Human, yard.Id, site));
            await Until(() => world.Buildings.Count > before, 5);
            Building built = world.Buildings.Last(b => b.Type.Name == name);
            await Until(() => ViewOf(built).Rising == null, 15);
            return built;
        }
        await Add("ATSmWindtrap");
        Building hangar = await Add("ATHanger");
        Building pad = await Add("ATHelipad");
        Check("hangar and helipad can be built", hangar.Owner == Scenario.Human && pad.Type.IsHelipad);
        game.Rig.Distance = 48;
        game.Rig.LookAtGround(hangar.Origin.X, hangar.Origin.Y);
        await Seconds(0.3);
        Click(MouseButton.Left, ScreenOf(hangar.Origin.X + 2.5f, hangar.Origin.Y + 6.5f));
        await Seconds(0.3);
        Check("the hangar lists its aircraft", game.SelectedBuilding == hangar && game.Sidebar.Find("ATOrni") != null);
        Shot("31-hangar");
        Push(new InputEventKey { Keycode = Key.U, Pressed = true });
        await Until(() => hangar.Upgraded, 60);
        game.Issue(new TrainCommand(Scenario.Human, hangar.Id, hangar.Type.Produces!.ToList().FindIndex(u => u.Name == "ATOrni")));
        await Until(() => world.Units.Any(u => u.Type.Name == "ATOrni"), 60);
        game.Speed = 1;
        Unit orni = world.Units.First(u => u.Type.Name == "ATOrni");
        await Until(() => ViewOf(orni).Position.Y > game.Heights.OnGround(orni.Cell.X, orni.Cell.Y).Y + 3, 10);
        Vector3 at = ViewOf(orni).Position;
        game.Rig.Distance = 24;
        game.Rig.LookAtGround(at.X, at.Z);
        await Seconds(0.3);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(orni)));
        await Seconds(0.2);
        Check("a flying aircraft can be selected", game.Selection.SequenceEqual(new[] { orni.Id }) && ViewOf(orni).Model != null);
        Check("the status shows its shots", game.StatusText().Contains($"shots {orni.Type.Ammo}/{orni.Type.Ammo}"));
        Shot("32-ornithopter");

        // Harvesters have no weapons, so the strike can be watched in peace.
        Unit prey = world.Units.First(u => u.Owner == Scenario.Enemy && u.Type.IsHarvester);
        game.Issue(new StopCommand(Scenario.Enemy, prey.Id));
        game.Rig.LookAtGround(prey.Cell.X, prey.Cell.Y);
        await Seconds(0.3);
        Click(MouseButton.Right, game.ScreenPosition(ViewOf(prey)));
        game.Speed = 4;
        await Until(() => orni.Ammo < orni.Type.Ammo, 30);
        at = ViewOf(orni).Position;
        game.Rig.LookAtGround(at.X, at.Z);
        game.Speed = 1;
        await Seconds(0.3);
        Shot("33-strike");
        await Until(() => prey.Health < prey.Type.MaxHealth, 5); // the rocket needs a moment
        Check("it strikes from the air", orni.Ammo < orni.Type.Ammo && prey.Health < prey.Type.MaxHealth);
        game.Speed = 8;
        await Until(() => orni.Activity == Activity.Rearming || orni.Health == 0, 60);
        game.Speed = 1;
        await Seconds(3);
        at = ViewOf(orni).Position;
        game.Rig.LookAtGround(at.X, at.Z);
        await Seconds(0.3);
        Shot("34-rearming");
        Check("it returns to the helipad to rearm", orni.Activity == Activity.Rearming && orni.Helipad == pad.Id);
    }

    /// <summary>Upgrades the factory of a full base, then looks at a game with a low tech level.</summary>
    private async Task Upgrades()
    {
        async Task<Building> Open(int techLevel)
        {
            game.Load("M8", fullBase: true, techLevel);
            await Seconds(0.5);
            Building b = game.World.Buildings.First(b => b.Type.Name == "ATFactory");
            game.Rig.LookAtGround(b.Origin.X, b.Origin.Y);
            await Seconds(0.3);
            Click(MouseButton.Left, game.ScreenPosition(ViewOf(b)));
            await Seconds(0.3);
            return b;
        }
        Building factory = await Open(World.MaxTechLevel);
        int Item(string name) => factory.Type.Produces!.ToList().FindIndex(u => u.Name == name);
        Check("the factory offers an upgrade", game.World.CanUpgrade(factory) && IsLocked(Item("ATMinotaurus")) && !IsLocked(Item("ATMongoose")));
        Vector2 sonic = ButtonOf(Item("ATSonicTank"));
        Push(new InputEventMouseMotion { Position = sonic, GlobalPosition = sonic });
        await Seconds(0.2);
        Check("a unit names the building it needs", game.Sidebar.Tip().Contains("Needs Atreides Starport"));
        if (!game.Sidebar.Tip().Contains("Needs Atreides Starport")) GD.Print("     " + game.Sidebar.Tip());
        Check("the pictures are on screen", MenuFits());
        Shot("27-tip");
        Click(MouseButton.Left, game.Sidebar.TabArea(SidebarTab.Upgrade).GetCenter());
        await Seconds(0.2);
        Check("the upgrade tab shows the factory", game.Sidebar.Tab == SidebarTab.Upgrade && game.Sidebar.Find("ATFactory") != null);
        Click(MouseButton.Left, game.Sidebar.SlotArea(game.Sidebar.Items.ToList().FindIndex(i => i.Name == "ATFactory")).GetCenter());
        await Until(() => factory.UpgradeProgress > 40, 5);
        Shot("27-upgrading");
        Check("a click starts it", factory.Upgrading);
        game.Speed = 8;
        await Until(() => factory.Upgraded, 60);
        game.Speed = 1;
        await Seconds(0.3);
        Check("then it is gone from there", game.Sidebar.Find("ATFactory") == null);
        Click(MouseButton.Left, game.Sidebar.TabArea(SidebarTab.Vehicles).GetCenter());
        await Seconds(0.2);
        Check("then the better units can be built", factory.Upgraded && !IsLocked(Item("ATMinotaurus")));
        Shot("28-upgraded");
        Click(MouseButton.Left, ButtonOf(Item("ATMinotaurus")));
        await Until(() => factory.Queue.Count == 1, 2);
        Check("and ordered", factory.Queue.SequenceEqual(new[] { Item("ATMinotaurus") }));

        Building yard = game.World.Buildings.First(b => b.Type.Name == "ATConYard");
        Push(new InputEventKey { Keycode = Key.B, Pressed = true });
        await Seconds(0.3);
        Check("the yard offers the hangar and the starport", new[] { "ATHanger", "ATStarport" }.All(n => game.Sidebar.Find(n) != null));
        Check("its pictures are on screen", MenuFits());
        Push(new InputEventKey { Keycode = Key.U, Pressed = true });
        await Until(() => yard.Upgrading, 2);
        Check("U upgrades too", yard.Upgrading);
        Shot("29-yard-upgrade");

        factory = await Open(3);
        Check("a low tech level hides the better units and the upgrade", game.Sidebar.Find("ATMinotaurus") == null && game.Sidebar.Find("ATMongoose") != null && !game.World.CanUpgrade(factory));
        Shot("30-tech-3");
    }

    /// <summary>Lets a raid damage a building, then repairs and sells with the mouse.</summary>
    private async Task RepairAndSell()
    {
        World world = game.World;
        Player me = world.Players[Scenario.Human];
        Building plant = world.Buildings.Last(b => b.Owner == Scenario.Human && b.Type.PowerGenerated > 0);
        var raiders = world.Units.Where(u => u.Owner == Scenario.Enemy && u.Type.Weapon != null).ToList();
        foreach (Unit u in raiders) game.Issue(new AttackCommand(u.Owner, u.Id, plant.Id));
        game.Speed = 8;
        await Until(() => plant.Health < plant.Type.MaxHealth * 9 / 10, 120);
        Cell away = world.Buildings.FirstOrDefault(b => b.Owner == Scenario.Enemy)?.ExitCell ?? new Cell(world.Map.Width / 2, world.Map.Height / 2);
        foreach (Unit u in raiders) game.Issue(new MoveCommand(u.Owner, u.Id, away));
        await Seconds(1);
        game.Speed = 1;
        Check("a raid damages the windtrap", plant.Health > 0 && plant.Health < plant.Type.MaxHealth);

        game.Rig.Distance = 40;
        game.Rig.LookAtGround(plant.Origin.X, plant.Origin.Y);
        await Seconds(0.3);
        Vector2 at = ScreenOf(plant.Origin.X + plant.Type.Width / 2f, plant.Origin.Y + plant.Type.Height / 2f);
        Click(MouseButton.Left, game.Sidebar.Active ? game.Sidebar.AreaOf("spannerbackground").GetCenter() : game.Tools.ButtonFor(Tool.Repair).GetGlobalRect().GetCenter());
        Push(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        await Seconds(0.3);
        Check("the repair button names a price", game.Tool == Tool.Repair && game.Overlay.Hint.StartsWith("Repair "));
        Check("the buttons are on screen and clear of the help", GetViewport().GetVisibleRect().Encloses(game.Tools.GetGlobalRect()) && !game.Tools.GetGlobalRect().Intersects(game.Overlay.HelpArea));
        int health = plant.Health;
        Click(MouseButton.Left, at);
        await Until(() => plant.Repairing, 2);
        await Seconds(1.5);
        Check("a click repairs", plant.Health > health);
        Shot("24-repairing");
        game.Speed = 8;
        await Until(() => !plant.Repairing, 60);
        game.Speed = 1;
        Check("repairs stop when it is whole", plant.Health == plant.Type.MaxHealth);

        Push(new InputEventKey { Keycode = Key.V, Pressed = true });
        await Seconds(0.3);
        Check("V switches to selling", game.Tool == Tool.Sell && game.Overlay.Hint.StartsWith("Sell "));
        Shot("25-sell");
        EntityView view = ViewOf(plant);
        Click(MouseButton.Left, at);
        await Until(() => plant.SellingLeft > 0, 2);
        await Seconds(1.2);
        Check("a sold building is seen coming down", world.Buildings.Contains(plant) && (!Main.HasGameData || view.Leaving != null));
        Shot("26-selling");
        await Until(() => !world.Buildings.Contains(plant), 10);
        await Seconds(0.3);
        Check("then it is gone and its power too", !world.Buildings.Contains(plant) && !IsInstanceValid(view) && me.PowerGenerated == 0);
        Click(MouseButton.Right, at);
        await Seconds(0.2);
        Check("a right click leaves the mode", game.Tool == Tool.None);
    }

    /// <summary>Deploys the starting vehicle, packs the yard up, drives off and deploys it again.</summary>
    private async Task<Building> Deploying()
    {
        World world = game.World;
        Building? Yard() => world.Buildings.FirstOrDefault(b => b.Owner == Scenario.Human && b.Type.Builds != null);
        Unit Vehicle() => world.Units.First(u => u.Owner == Scenario.Human && u.Type.Deploys);
        async Task Look(Entity e, float distance)
        {
            game.Rig.Distance = distance;
            Vector3 at = ViewOf(e).Position;
            game.Rig.LookAtGround(at.X, at.Z);
            await Seconds(0.3);
        }
        Check("the game starts with a construction vehicle and no buildings", world.Buildings.All(b => b.Owner != Scenario.Human) && Vehicle() != null);
        Unit vehicle = Vehicle();
        Cell start = vehicle.Cell;
        await Look(vehicle, 24);
        Click(MouseButton.Left, game.ScreenPosition(ViewOf(vehicle)));
        await Seconds(0.3);
        Check("clicking the vehicle selects it", game.Selection.SequenceEqual(new[] { vehicle.Id }));
        Shot("20-vehicle");
        Push(new InputEventKey { Keycode = Key.F, Pressed = true });
        await Until(() => Yard() != null, 3);
        Check("F deploys it", Yard() != null && !world.Units.Contains(vehicle));
        if (Yard() is not { } yard) throw new InvalidOperationException("No yard to go on with.");
        await Seconds(4);
        Check("the yard is seen unfolding and stays selected", ViewOf(yard).Rising != null && game.SelectedBuilding == yard);
        Shot("21-deploying");
        game.Speed = 4;
        await Until(() => yard.SetupLeft == 0 && ViewOf(yard).Rising == null, 20);
        game.Speed = 1;

        Cell goal = Placement.Around(start, 14).First(c => Math.Max(Math.Abs(c.X - start.X), Math.Abs(c.Y - start.Y)) >= 8 &&
            world.CanPlace(yard.Type, World.DeployOrigin(yard.Type, c)) && world.OccupantAt(c) == 0);
        await Look(yard, 48);
        Click(MouseButton.Right, ScreenOf(yard.Origin.X + yard.Type.Width / 2f, yard.Origin.Y + yard.Type.Height / 2f));
        await Seconds(0.3);
        Check("a right click on the yard itself does nothing", yard.PackingLeft == 0);
        Click(MouseButton.Right, ScreenOf(goal.X + 0.5f, goal.Y + 0.5f));
        await Until(() => yard.PackingLeft > 0, 3);
        await Seconds(4);
        Check("a right click on the ground packs the yard up", yard.PackingLeft > 0 && ViewOf(yard).Packing != null && !game.Panel.Visible);
        await Look(yard, 24);
        Shot("22-packing");
        game.Speed = 4;
        await Until(() => Yard() == null, 20);
        await Until(() => Vehicle().Cell == goal && Vehicle().Activity == Activity.Idle, 30);
        game.Speed = 1;
        vehicle = Vehicle();
        Check("the vehicle drives to where the click was", vehicle.Cell == goal && game.Selection.SequenceEqual(new[] { vehicle.Id }));
        await Look(vehicle, 48);
        Shot("23-moved");
        Push(new InputEventKey { Keycode = Key.F, Pressed = true });
        await Until(() => Yard() != null, 3);
        Check("it can be deployed again", Yard() != null);
        game.Speed = 4;
        await Until(() => Yard() is { SetupLeft: 0 } y && ViewOf(y).Rising == null, 20);
        game.Speed = 1;
        return Yard()!;
    }

    private async Task Production()
    {
        long credits = game.World.Players[Scenario.Human].Credits;
        Building barracks = game.World.Buildings.First(b => b.Owner == Scenario.Human && b.Type == Scenario.Barracks);
        Building factory = game.World.Buildings.First(b => b.Owner == Scenario.Human && b.Type == Scenario.Factory);
        int units = game.World.Units.Count;

        Click(MouseButton.Left, game.ScreenPosition(ViewOf(factory)));
        await Seconds(0.3);
        Check("clicking the factory opens its build panel", game.SelectedBuilding == factory && game.Panel.Visible && game.Panel.Buttons.Count == factory.Type.ItemCount);
        Check("the build panel is on screen", GetViewport().GetVisibleRect().Encloses(game.Panel.GetGlobalRect()));
        float tall = game.Panel.Size.Y;
        Vector2 harvesterButton = game.Panel.Buttons[1].GetGlobalRect().GetCenter();
        Click(MouseButton.Left, harvesterButton);
        await Until(() => factory.Queue.Count == 1, 2);
        Check("a click on a button queues a unit", factory.Queue.SequenceEqual(new[] { 1 }));
        await Seconds(0.3);
        Click(MouseButton.Right, harvesterButton);
        await Until(() => factory.Queue.Count == 0, 2);
        Check("a right click cancels it with a refund", factory.Queue.Count == 0 && game.World.Players[Scenario.Human].Credits == credits);
        Check("clicking the panel keeps the selection", game.SelectedBuilding == factory);

        Click(MouseButton.Left, game.ScreenPosition(ViewOf(barracks)));
        await Seconds(0.3);
        Check("another building shows its own list", game.SelectedBuilding == barracks && game.Panel.Buttons.Count == 1);
        Check("the panel shrinks to fit", game.Panel.Size.Y < tall);
        Click(MouseButton.Right, ScreenOf(8.5f, 27.5f));
        for (int i = 0; i < 2; i++) Push(new InputEventKey { Keycode = Key.Key1, Pressed = true });
        await Until(() => barracks.Progress > 30, 5);
        Shot("1b-production");
        Check("a right click sets the rally point", barracks.Rally == new Cell(8, 27));
        game.Speed = 4;
        await Until(() => game.World.Units.Count == units + 2, 20);
        var recruits = game.World.Units.Where(u => u.Owner == Scenario.Human).TakeLast(2).ToList();
        await Until(() => recruits.All(u => u.Activity == Activity.Idle), 20);
        game.Speed = 1;
        Check("the number key trains units", game.World.Units.Count == units + 2 && recruits.All(u => u.Type == Scenario.Infantry));
        Check("recruits gather at the rally point", recruits.All(u => Math.Abs(u.Cell.X - 8) <= 1 && Math.Abs(u.Cell.Y - 27) <= 1));
        await Seconds(0.3);
    }

    private EntityView ViewOf(Entity e) => game.Views.First(v => v.Entity == e);
    private Vector2 ScreenOf(float x, float z) => game.Camera.UnprojectPosition(game.Heights.OnGround(x, z));

    // The menu is the original's sidebar, or a plain list on the built-in map.
    private string NameOf(int item) => game.SelectedBuilding is { } b ? b.Type.Sells?[item].Name ?? b.Type.Item(item).Name : "";
    private Vector2 ButtonOf(int item)
    {
        if (!game.Sidebar.Active) return game.Panel.Buttons[item].GetGlobalRect().GetCenter();
        return game.Sidebar.SlotArea(game.Sidebar.Items.ToList().FindIndex(i => i.Name == NameOf(item))).GetCenter();
    }
    private bool IsLocked(int item) => game.Sidebar.Active ? game.Sidebar.Find(NameOf(item)) is not { } it || !game.Sidebar.CanOrder(it) : game.Panel.Buttons[item].Disabled;
    private int OfferedBy(Building b) => game.Sidebar.Active ? game.Sidebar.Items.Count(i => i.Makers.Any(m => m.Building == b)) : game.Panel.Visible ? game.Panel.Buttons.Count : 0;
    private bool MenuFits() => game.Sidebar.Active
        ? Enumerable.Range(0, Sidebar.Slots).Select(game.Sidebar.SlotArea).Concat(Enum.GetValues<SidebarTab>().Select(game.Sidebar.TabArea)).Append(game.Sidebar.AreaOf("flareradar")).All(a => a.HasArea() && GetViewport().GetVisibleRect().Encloses(a) && !a.Intersects(game.Overlay.HelpArea))
        : GetViewport().GetVisibleRect().Encloses(game.Panel.GetGlobalRect()) && !game.Panel.GetGlobalRect().Intersects(game.Tools.GetGlobalRect());

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        checks++;
        if (!ok) failures++;
    }

    /// <summary>As the window system would send it: in pixels, however much the window enlarges its contents.</summary>
    private void Push(InputEvent e)
    {
        float scale = GetWindow().ContentScaleFactor;
        if (scale != 1 && e is InputEventMouse m) (m.Position, m.GlobalPosition) = (m.Position * scale, m.GlobalPosition * scale);
        GetViewport().PushInput(e);
    }
    private void Mouse(MouseButton button, Vector2 at, bool pressed) =>
        Push(new InputEventMouseButton { ButtonIndex = button, Position = at, GlobalPosition = at, Pressed = pressed });

    private void Click(MouseButton button, Vector2 at)
    {
        Mouse(button, at, true);
        Mouse(button, at, false);
    }

    private void PressKey(Key key) => Push(new InputEventKey { Keycode = key, Pressed = true });

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Until(Func<bool> done, double timeout)
    {
        ulong end = Time.GetTicksMsec() + (ulong)(timeout * 1000);
        while (!done() && Time.GetTicksMsec() < end) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private void Shot(string name) => GetViewport().GetTexture().GetImage().SavePng($"{folder}/{name}.png");
}
