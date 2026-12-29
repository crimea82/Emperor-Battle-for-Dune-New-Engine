using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class AircraftTests
{
    private static readonly Weapon Missile = new("Missile", Damage: 10, Range: 3 * World.CellSize, ReloadTicks: 10, HitsAir: true);
    private static readonly UnitType Striker = new("Striker", MoveClass.Air, 512, MaxHealth: 100, Weapon: Missile, Cost: 100, BuildTicks: 20, Ammo: 4);
    private static readonly UnitType Interceptor = new("Interceptor", MoveClass.Air, 512, MaxHealth: 100, Cost: 100, BuildTicks: 20,
        Weapon: new("Flak", 50, 3 * World.CellSize, 10, HitsGround: false, HitsAir: true));
    private static readonly BuildingType Pad = new("Pad", 2, 3, MaxHealth: 500, Cost: 100, BuildTicks: 20, IsHelipad: true);
    private static readonly BuildingType Target = new("Target", 2, 2, MaxHealth: 75);

    private static (World World, Player Me, Player Enemy) Setup()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 40), 12).ToArray()));
        return (world, world.AddPlayer(1000), world.AddPlayer(1000));
    }

    [Fact]
    public void StrikesUntilEmptyThenRearmsAndComesBack()
    {
        var (world, me, enemy) = Setup();
        var pad = world.AddBuilding(me, Pad, new(2, 2));
        var target = world.AddBuilding(enemy, Target, new(30, 5));
        var plane = world.AddUnit(me, Striker, new(3, 3));
        world.Step(new[] { new AttackCommand(0, plane.Id, target.Id) });
        int shots = 0;
        while (plane.Ammo > 0 && world.Tick < 1000) { world.Step(); shots += world.Events.OfType<ShotFired>().Count(); }
        Assert.Equal((4, 35), (shots, target.Health));
        int empty = world.Tick;
        while (plane.Activity != Activity.Rearming && world.Tick < 1000) world.Step();
        Assert.Equal(pad.Id, plane.Helipad);
        Assert.InRange(plane.Cell.X, 2, 3);
        while (target.Health > 0 && world.Tick < 3000) world.Step();
        Assert.Equal(0, target.Health);
        Assert.True(world.Tick - empty >= 200, "rearmed too fast");
        world.Run(600);
        Assert.Equal((4, Activity.Idle), (plane.Ammo, plane.Activity)); // goes home to fill up on its own
    }

    [Fact]
    public void APadServesOneAtATimeAndItsLossIsNoticed()
    {
        var (world, me, _) = Setup();
        var pad = world.AddBuilding(me, Pad, new(2, 2));
        var planes = Enumerable.Range(0, 2).Select(i => world.AddUnit(me, Striker, new(10 + i, 5))).ToList();
        foreach (Unit p in planes) p.Ammo = 0;
        for (int i = 0; i < 100; i++)
        {
            world.Step();
            Assert.InRange(planes.Count(p => p.Helipad == pad.Id), 0, 1);
        }
        world.Run(500);
        Assert.All(planes, p => Assert.Equal(4, p.Ammo));
        planes[0].Ammo = 0;
        world.Run(80);
        Assert.Equal(Activity.Rearming, planes[0].Activity);
        world.Step(new[] { new SellCommand(0, pad.Id) });
        world.Run(100);
        Assert.Equal((Activity.Idle, 0), (planes[0].Activity, planes[0].Helipad));
    }

    [Fact]
    public void AnOrderInterruptsRearming()
    {
        var (world, me, _) = Setup();
        world.AddBuilding(me, Pad, new(2, 2));
        var plane = world.AddUnit(me, Striker, new(5, 5));
        plane.Ammo = 1;
        world.Run(90);
        Assert.Equal(Activity.Rearming, plane.Activity);
        world.Step(new[] { new MoveCommand(0, plane.Id, new(20, 5)) });
        Assert.Equal((Activity.Moving, 0), (plane.Activity, plane.Helipad));
    }

    [Fact]
    public void AircraftDoNotEndUpOnTheSameTile()
    {
        var (world, me, enemy) = Setup();
        var target = world.AddBuilding(enemy, Target with { MaxHealth = 100000 }, new(30, 5));
        var planes = Enumerable.Range(0, 4).Select(i => world.AddUnit(me, Striker with { Ammo = 0 }, new(2, 2 + i))).ToList();
        world.Step(planes.Select(p => new AttackCommand(0, p.Id, target.Id)));
        world.Run(200);
        Assert.Equal(4, planes.Select(p => p.Cell).Distinct().Count());
    }

    [Fact]
    public void AircraftAloneDoNotKeepAPlayerInTheGame()
    {
        var (world, me, _) = Setup();
        world.AddUnit(me, Striker, new(2, 2));
        Assert.True(world.IsBeaten(0));
        world.AddUnit(me, TestMaps.Tank, new(4, 4));
        Assert.False(world.IsBeaten(0));
    }

    [Fact]
    public void TheComputerBuildsPadsAndStrikesFromTheAir()
    {
        var hangar = new BuildingType("Hangar", 2, 2, Cost: 200, BuildTicks: 20, Produces: new[] { Striker, Interceptor }, Exit: new Cell(0, 2));
        var yard = Scenario.Yard with { Builds = new[] { Scenario.Windtrap, Pad } };
        var world = new World(Scenario.Create().Map.Copy());
        Player me = world.AddPlayer(3000, yard), enemy = world.AddPlayer();
        world.AddBuilding(me, yard, new(14, 38));
        world.AddBuilding(me, Scenario.Refinery, new(8, 34));
        world.AddBuilding(me, hangar, new(8, 39));
        world.AddBuilding(me, Scenario.Windtrap, new(4, 35));
        var target = world.AddBuilding(enemy, Target, new(37, 9));
        var ai = new ComputerPlayer(0);
        int hitsFromAir = 0;
        for (int i = 0; i < 4000 && target.Health > 0; i++)
        {
            world.Step(ai.Think(world));
            hitsFromAir += world.Events.OfType<ShotFired>().Count(s => s.Target == target.Id);
        }
        Assert.Equal(0, target.Health);
        Assert.True(hitsFromAir > 0);
        Assert.Equal(new ComputerSettings().Helipads, world.Buildings.Count(b => b.Type.IsHelipad));
        Assert.Equal(new ComputerSettings().Helipads, world.Units.Count(u => u.Type == Striker));
        Assert.DoesNotContain(world.Units, u => u.Type == Interceptor); // the enemy has no aircraft
        world.AddUnit(enemy, Striker, new(37, 9));
        for (int i = 0; i < 500; i++) world.Step(ai.Think(world));
        Assert.Contains(world.Units, u => u.Type == Interceptor);
    }
}
