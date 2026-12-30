using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class CaptureTests
{
    private static readonly UnitType Engineer = new("Engineer", MoveClass.Infantry, 200, MaxHealth: 400, Captures: true);
    private static readonly UnitType Tank = TestMaps.Tank with { Cost = 100, BuildTicks = 50 };
    private static readonly BuildingType Works = new("Works", 2, 2, Exit: new(2, 0), Produces: new[] { Tank }, PowerUsed: 10, CanBeCaptured: true);
    private static readonly BuildingType Tower = new("Tower", 1, 1, Weapon: TestMaps.Cannon with { Damage = 1 });

    private static (World, Unit, Building) Field(BuildingType type)
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 24), 12).ToArray()));
        world.AddPlayer(1000);
        world.AddPlayer(1000);
        return (world, world.AddUnit(world.Players[0], Engineer, new(2, 5)), world.AddBuilding(world.Players[1], type, new(14, 5)));
    }

    [Fact]
    public void TheBuildingWorksForItsNewOwner()
    {
        var (world, engineer, works) = Field(Works);
        world.Step(new Command[] { new TrainCommand(1, works.Id, 0), new AttackCommand(0, engineer.Id, works.Id) });
        world.Run(20);
        Assert.True(world.Players[1].Credits < 1000);
        Captured? captured = null;
        for (int i = 0; i < 100 && captured == null; i++)
        {
            world.Step();
            captured = world.Events.OfType<Captured>().FirstOrDefault();
        }
        Assert.Equal((works, 1, engineer), (captured!.Building, captured.From, captured.Engineer));
        Assert.Equal(0, works.Owner);
        Assert.Empty(works.Queue);
        Assert.Empty(world.Units); // the engineer stays inside
        Assert.True(Enumerable.Range(0, 24).All(x => world.OccupantAt(new(x, 5)) == 0));
        Assert.Equal((10, 0), (world.Players[0].PowerUsed, world.Players[1].PowerUsed));
        // Paid back, except that the tank may have been finished before.
        Assert.True(world.Players[1].Credits is 1000 or 900);
        world.Step(new Command[] { new TrainCommand(1, works.Id, 0), new TrainCommand(0, works.Id, 0) });
        world.Run(300);
        Assert.Equal(0, Assert.Single(world.Units).Owner);
    }

    [Fact]
    public void TurretsCannotBeTaken()
    {
        var (world, engineer, tower) = Field(Tower);
        world.Step(new[] { new AttackCommand(0, engineer.Id, tower.Id) });
        world.Run(150);
        Assert.Equal((1, new Cell(2, 5)), (tower.Owner, engineer.Cell));
    }

    [Fact]
    public void OnlyOneOfTwoIsUsedUp()
    {
        var (world, engineer, works) = Field(Works);
        Unit second = world.AddUnit(world.Players[0], Engineer, new(2, 6));
        world.Step(new[] { new AttackCommand(0, engineer.Id, works.Id), new AttackCommand(0, second.Id, works.Id) });
        world.Run(150);
        Assert.Equal(0, works.Owner);
        Assert.Equal(Activity.Idle, Assert.Single(world.Units).Activity);
    }

    [Fact]
    public void ArmedOnesStillShootAtUnits()
    {
        var (world, engineer, works) = Field(Works);
        Unit armed = world.AddUnit(world.Players[0], Engineer with { Weapon = TestMaps.Cannon }, new(10, 2)), foe = world.AddUnit(world.Players[1], TestMaps.Harvester, new(12, 2));
        world.Run(60);
        Assert.True(foe.Health < foe.Type.MaxHealth);
        Assert.Equal((1, works.Type.MaxHealth), (works.Owner, works.Health)); // does not walk off to buildings by himself, nor shoot at them
    }

    [Fact]
    public void TheComputerSendsItsEngineersToo()
    {
        var (world, engineer, works) = Field(Works);
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0, Saboteurs: 1));
        for (int i = 0; i < 300; i++) world.Step(ai.Think(world));
        Assert.Equal(0, works.Owner);
    }
}
