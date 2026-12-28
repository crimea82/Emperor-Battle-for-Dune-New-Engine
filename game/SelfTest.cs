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
        GD.Print($"fps {Engine.GetFramesPerSecond()}, tick {game.World.Tick}");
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
    private Vector2 ScreenOf(float x, float z) => game.Camera.UnprojectPosition(new Vector3(x, 0, z));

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
