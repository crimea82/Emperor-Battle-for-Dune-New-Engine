using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class TurretTests
{
    private const int Quarter = Bearings.Circle / 4;
    private static readonly Weapon Gun = new("Gun", 10, 10 * World.CellSize, 5, TurnRate: Quarter / 10);
    private static readonly UnitType Tank = new("Tank", MoveClass.Vehicle, 100, MaxHealth: 1000, Weapon: Gun);
    private static readonly UnitType Prey = new("Prey", MoveClass.Vehicle, 100, MaxHealth: 1000);

    private readonly World world = new(TestMaps.Parse(Enumerable.Repeat(new string('#', 40), 20).ToArray()));
    private readonly Player me, enemy;
    public TurretTests() => (me, enemy) = (world.AddPlayer(), world.AddPlayer());

    [Fact]
    public void BearingsMatchTheRealAngles()
    {
        Assert.Equal(new[] { 0, Quarter, 2 * Quarter, 3 * Quarter }, new[] { (0, -5), (-5, 0), (0, 5), (5, 0) }.Select(d => (Bearings.Of(d.Item1, d.Item2) + 4) / 8 * 8 % Bearings.Circle));
        for (int degree = 0; degree < 360; degree += 7)
        {
            double angle = degree * Math.PI / 180;
            int found = Bearings.Of((long)(-Math.Sin(angle) * 5000), (long)(-Math.Cos(angle) * 5000));
            Assert.InRange(Math.Abs(Bearings.Between(found, degree * Bearings.Circle / 360)), 0, 40); // a fifth of a degree
        }
    }

    [Fact]
    public void TurnsTheShortWayRound()
    {
        Assert.Equal(Bearings.Circle - 50, Bearings.Turn(50, 40000, 100));
        Assert.Equal(20, Bearings.Turn(Bearings.Circle - 80, 5000, 100));
        Assert.Equal(300, Bearings.Turn(280, 300, 100));
    }

    [Theory]
    [InlineData(20, 5, 0)] // straight ahead
    [InlineData(20, 15, 19)] // behind: twenty steps, less the tolerance
    public void FiresOnceItPointsAtTheTarget(int x, int y, int wait)
    {
        var tank = world.AddUnit(me, Tank, new(20, 10));
        var prey = world.AddUnit(enemy, Prey, new(x, y));
        world.Step(new[] { new AttackCommand(0, tank.Id, prey.Id) });
        int ticks = 0;
        for (; prey.Health == 1000 && ticks < 100; ticks++) world.Step();
        Assert.InRange(ticks, Math.Max(0, wait - 1), wait + 1);
    }

    [Fact]
    public void ATowerTurnsToo()
    {
        var tower = world.AddBuilding(me, new BuildingType("Tower", 1, 1, Weapon: Gun), new(20, 10));
        var prey = world.AddUnit(enemy, Prey, new(20, 15));
        world.Run(15);
        Assert.Equal(1000, prey.Health);
        world.Run(25);
        Assert.True(prey.Health < 1000);
        Assert.InRange(Math.Abs(Bearings.Between(tower.Bearing, 2 * Quarter)), 0, 10);
    }

    [Fact]
    public void WithoutATargetItFollowsTheRoadAhead()
    {
        var tank = world.AddUnit(me, Tank, new(20, 10));
        world.Step(new[] { new MoveCommand(0, tank.Id, new(10, 10)) });
        world.Run(40);
        Assert.InRange(Math.Abs(Bearings.Between(tank.Bearing, Quarter)), 0, 10);
    }
}
