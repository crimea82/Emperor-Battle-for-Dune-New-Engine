using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class RetreatTests
{
    private static readonly BuildingType Hut = new("Hut", 2, 2, MaxHealth: 100_000);

    /// <summary>Six tanks attack along a corridor; one of them is nearly done for on the way.</summary>
    private static (World World, Unit Hurt, ComputerPlayer Ai) Attack(UnitType type, bool repairer = false)
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 80), 12).ToArray()));
        Player me = world.AddPlayer(), enemy = world.AddPlayer();
        world.AddBuilding(me, Hut, new(2, 5));
        world.AddBuilding(enemy, Hut, new(76, 5));
        var tanks = Enumerable.Range(0, 6).Select(i => world.AddUnit(me, type, new(8 + i, 8))).ToList();
        if (repairer) world.AddUnit(me, new UnitType("Repairer", MoveClass.Vehicle, 200, Repairs: true), new(5, 9));
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0));
        while (tanks[0].Cell.X < 40 && world.Tick < 5000) world.Step(ai.Think(world));
        Assert.Equal(1, ai.Waves);
        tanks[0].Health = type.MaxHealth / 10;
        return (world, tanks[0], ai);
    }

    [Fact]
    public void GoesHomeRecoversAndReturns()
    {
        var (world, hurt, ai) = Attack(Scenario.Tank with { MaxHealth = 1000, SelfRepair = 1 });
        int lowest = 80;
        while (hurt.Health < 740 && world.Tick < 10_000)
        {
            world.Step(ai.Think(world));
            lowest = Math.Min(lowest, hurt.Cell.X);
        }
        Assert.True(lowest <= 12);
        Assert.True(hurt.Cell.X <= 12);
        // The others are still at it.
        Assert.Contains(world.Units, u => u != hurt && u.Cell.X > 60);
    }

    [Fact]
    public void ARepairVehicleIsWorthGoingHomeFor()
    {
        var (world, hurt, ai) = Attack(Scenario.Tank with { MaxHealth = 1000 }, repairer: true);
        while (hurt.Health < 1000 && world.Tick < 10_000) world.Step(ai.Think(world));
        Assert.Equal(1000, hurt.Health);
    }

    [Fact]
    public void WhoeverCannotRecoverFightsOn()
    {
        var (world, hurt, ai) = Attack(Scenario.Tank with { MaxHealth = 1000 });
        int x = hurt.Cell.X;
        for (int i = 0; i < 100; i++) world.Step(ai.Think(world));
        Assert.True(hurt.Cell.X > x);
    }
}
