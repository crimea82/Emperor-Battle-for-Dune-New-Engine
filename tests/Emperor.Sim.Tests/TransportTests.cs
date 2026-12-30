using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class TransportTests
{
    private static readonly UnitType Carrier = new("Carrier", MoveClass.Vehicle, 250, MaxHealth: 200, Seats: 2, Score: 1);
    private static readonly UnitType Man = new("Man", MoveClass.Infantry, 200, MaxHealth: 100, OnFoot: true, Weapon: TestMaps.Cannon, Score: 2);

    private static World Field()
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 24), 9).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        return world;
    }

    private static (World, Unit, Unit[]) Loaded()
    {
        World world = Field();
        Unit car = world.AddUnit(world.Players[0], Carrier, new(8, 4));
        Unit[] men = Enumerable.Range(0, 3).Select(i => world.AddUnit(world.Players[0], Man, new(2, 3 + i))).ToArray();
        world.Step(men.Select(m => new BoardCommand(0, m.Id, car.Id)));
        world.Run(100);
        return (world, car, men);
    }

    [Fact]
    public void TheyGetInUntilItIsFull()
    {
        var (world, car, men) = Loaded();
        Assert.Equal(2, car.Riders.Count);
        Unit left = Assert.Single(world.Units, u => u.Type == Man);
        Assert.Equal(Activity.Idle, left.Activity);
        Assert.Equal(4, world.AllUnits.Count());
        Assert.Equal(2, Enumerable.Range(0, 24 * 9).Count(i => world.OccupantAt(new(i % 24, i / 24)) != 0));
        Assert.Contains(left, men);
    }

    [Fact]
    public void TheyGetOutWhereItStands()
    {
        var (world, car, _) = Loaded();
        world.Step(new[] { new MoveCommand(0, car.Id, new(20, 4)) });
        world.Run(80);
        var riders = car.Riders.ToList();
        world.Step(new[] { new DeployCommand(0, car.Id) });
        world.Run(3);
        Assert.Empty(car.Riders);
        Assert.All(riders, r => Assert.InRange(r.Cell.X, 18, 22));
        Assert.All(riders, r => Assert.Equal(r.Id, world.OccupantAt(r.Cell)));
        world.Step(new[] { new MoveCommand(0, riders[0].Id, new(12, 1)) });
        world.Run(100);
        Assert.Equal(new Cell(12, 1), riders[0].Cell);
    }

    [Fact]
    public void TheyDieWithIt()
    {
        var (world, car, _) = Loaded();
        Unit killer = world.AddUnit(world.Players[1], TestMaps.Tank with { Weapon = TestMaps.Cannon with { Damage = 1000 }, Promotions = new[] { new Promotion(5) } }, new(10, 4));
        world.Run(15);
        Assert.DoesNotContain(car, world.Units);
        Assert.Equal(5, killer.Experience); // 1 for the vehicle and 2 for each man
        Assert.DoesNotContain(world.AllUnits, u => car.Riders.Contains(u));
    }

    [Fact]
    public void NobodyBoardsTheEnemy()
    {
        World world = Field();
        Unit car = world.AddUnit(world.Players[1], Carrier, new(8, 4)), man = world.AddUnit(world.Players[0], Man with { Weapon = null }, new(2, 4));
        world.Step(new[] { new BoardCommand(0, man.Id, car.Id) });
        Assert.Equal(Activity.Idle, man.Activity);
    }
}
