using Emperor.Assets;
using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>
/// Plays a short scripted game through real input events, saves screenshots and exits with 0 or 1.
/// Run with: ./play.sh --selftest=/some/folder
/// </summary>
public partial class SelfTest : Node
{
    private readonly Main game;
    private readonly string folder;
    private int failures;

    public SelfTest(Main game, string folder) => (this.game, this.folder) = (game, folder);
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
        GD.Print(failures == 0 ? "SELFTEST PASSED" : $"SELFTEST FAILED ({failures})");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    private async Task Run()
    {
        await Seconds(1);
        Shot("1-start");
        Check("the help text is on screen", GetViewport().GetVisibleRect().Encloses(game.Overlay.HelpArea));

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

        if (Main.HasGameData) await OriginalMap();
        else GD.Print("skip original map: no game files");
        GD.Print($"fps {Engine.GetFramesPerSecond()}, tick {game.World.Tick}");
    }

    /// <summary>The same controls on real terrain, where the ground is not flat.</summary>
    private async Task OriginalMap()
    {
        game.OpponentActive = false;
        game.Speed = 1;
        game.Load("M8");
        await Seconds(1);
        Shot("9-original");
        World world = game.World;
        Check("original types are used", world.Units.Any(u => u.Type.Name == "ATTrike") && world.Buildings.Any(b => b.Type.Name == "HKFactory"));
        Check("the ground has height", !game.Heights.IsFlat);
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
        Check("the original factory lists its vehicles", game.Panel.Buttons.Count > 5 && GetViewport().GetVisibleRect().Encloses(game.Panel.GetGlobalRect()));
        Shot("10-original-factory");
        int units = world.Units.Count;
        Push(new InputEventKey { Keycode = Key.Key1, Pressed = true });
        game.Speed = 8;
        await Until(() => world.Units.Count > units, 30);
        Check("it builds one", world.Units.Count > units && world.Units[^1].Type == factory.Type.Produces![0]);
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

    private async Task Production()
    {
        long credits = game.World.Players[Scenario.Human].Credits;
        Building barracks = game.World.Buildings.First(b => b.Owner == Scenario.Human && b.Type == Scenario.Barracks);
        Building factory = game.World.Buildings.First(b => b.Owner == Scenario.Human && b.Type == Scenario.Factory);
        int units = game.World.Units.Count;

        Click(MouseButton.Left, game.ScreenPosition(ViewOf(factory)));
        await Seconds(0.3);
        Check("clicking the factory opens its build panel", game.SelectedBuilding == factory && game.Panel.Visible && game.Panel.Buttons.Count == 2);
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

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok) failures++;
    }

    private void Push(InputEvent e) => GetViewport().PushInput(e);
    private void Mouse(MouseButton button, Vector2 at, bool pressed) =>
        Push(new InputEventMouseButton { ButtonIndex = button, Position = at, GlobalPosition = at, Pressed = pressed });

    private void Click(MouseButton button, Vector2 at)
    {
        Mouse(button, at, true);
        Mouse(button, at, false);
    }

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Until(Func<bool> done, double timeout)
    {
        ulong end = Time.GetTicksMsec() + (ulong)(timeout * 1000);
        while (!done() && Time.GetTicksMsec() < end) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private void Shot(string name) => GetViewport().GetTexture().GetImage().SavePng($"{folder}/{name}.png");
}
