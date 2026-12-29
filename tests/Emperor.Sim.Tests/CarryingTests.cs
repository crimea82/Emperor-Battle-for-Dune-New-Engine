using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class CarryingTests
{
    private static readonly UnitType Carryall = new("Carryall", MoveClass.Air, 512, MaxHealth: 100, Carries: Carries.Harvesters);
    private static readonly UnitType Ferry = new("Ferry", MoveClass.Air, 512, MaxHealth: 100, Carries: Carries.Anything);
    private static readonly UnitType Digger = new("Digger", MoveClass.Vehicle, 64, SpiceCapacity: 100, HarvestPerTick: 5, UnloadPerTick: 10, MaxHealth: 500);
    private static readonly BuildingType Dock = new("Dock", 2, 2, Dock: new Cell(0, 2));
    private static readonly UnitType Gun = new("Gun", MoveClass.Vehicle, 100, MaxHealth: 1000, Weapon: new("Gun", 5, 4 * World.CellSize, 5));

    private static (World World, Player Me, Player Enemy) Setup(int width = 50, params Cell[] spice)
    {
        var terrain = Enumerable.Repeat(Terrain.Rock, width * 12).ToArray();
        var amounts = new int[width * 12];
        foreach (Cell c in spice) (terrain[c.Y * width + c.X], amounts[c.Y * width + c.X]) = (Terrain.Sand, 100000);
        var world = new World(new GridMap(width, 12, terrain, amounts));
        return (world, world.AddPlayer(1000), world.AddPlayer(1000));
    }

    private static bool Until(World world, Func<bool> done, int ticks)
    {
        for (int i = 0; i < ticks && !done(); i++) world.Step();
        return done();
    }

    [Fact]
    public void CarryallsTakeHarvestersBothWaysAndThatPays()
    {
        long Earn(bool carried)
        {
            var (world, me, _) = Setup(50, new Cell(45, 5));
            world.AddBuilding(me, Dock, new(2, 3));
            var digger = world.AddUnit(me, Digger, new(4, 5));
            var lifter = carried ? world.AddUnit(me, Carryall, new(4, 5)) : null;
            if (carried)
            {
                Assert.True(Until(world, () => lifter!.Load == digger, 200));
                Assert.DoesNotContain(digger, world.Units);
                Assert.Contains(digger, world.AllUnits);
                Assert.True(Until(world, () => digger.Activity == Activity.Harvesting, 300));
                Assert.Equal(new Cell(45, 5), digger.Cell);
                Assert.True(Until(world, () => lifter!.Load == digger && digger.Cargo == 100, 300));
                Assert.True(Until(world, () => digger.Activity == Activity.Unloading, 300));
            }
            world.Run(4000 - world.Tick);
            return me.Credits;
        }
        Assert.True(Earn(true) - 1000 >= 2 * (Earn(false) - 1000));
    }

    [Fact]
    public void ShortTripsAreDriven()
    {
        var (world, me, _) = Setup(50, new Cell(10, 5));
        world.AddBuilding(me, Dock, new(2, 3));
        world.AddUnit(me, Digger, new(4, 5));
        var lifter = world.AddUnit(me, Carryall, new(4, 5));
        Assert.False(Until(world, () => lifter.Load != null, 1000));
        Assert.True(me.Credits > 1000);
    }

    [Fact]
    public void AHarvesterUnderFireIsTakenHome()
    {
        var (world, me, enemy) = Setup(50, new Cell(40, 5));
        world.AddBuilding(me, Dock, new(2, 3));
        var digger = world.AddUnit(me, Digger with { SpiceCapacity = 1000000 }, new(40, 5));
        var lifter = world.AddUnit(me, Carryall with { MaxHealth = 10000 }, new(20, 5));
        world.Run(100);
        Assert.Equal((Activity.Harvesting, null), (digger.Activity, lifter.Load));
        var gun = world.AddUnit(enemy, Gun, new(43, 5));
        world.Step(new[] { new AttackCommand(1, gun.Id, digger.Id) });
        Assert.True(Until(world, () => lifter.Load == digger, 200));
        Assert.True(digger.Health is > 0 and < 500);
        Assert.True(Until(world, () => digger.Activity == Activity.Unloading, 300));
        world.Run(5);
        Assert.True(me.Credits > 1000);
    }

    [Fact]
    public void AHarvesterWithOtherOrdersIsLeftAlone()
    {
        var (world, me, _) = Setup(50, new Cell(45, 5));
        world.AddBuilding(me, Dock, new(2, 3));
        var digger = world.AddUnit(me, Digger, new(4, 6));
        var lifter = world.AddUnit(me, Carryall, new(30, 5));
        Assert.True(Until(world, () => lifter.Passenger == digger.Id, 50));
        world.Step(new[] { new MoveCommand(0, digger.Id, new(4, 11)) });
        Assert.False(Until(world, () => lifter.Load != null, 500));
        Assert.Equal((new Cell(4, 11), Activity.Idle), (digger.Cell, digger.Activity));
        world.Step(new[] { new MoveCommand(0, lifter.Id, new(1, 1)) });
        Assert.Equal(Activity.Idle, lifter.Activity); // takes no orders
    }

    [Fact]
    public void AFerryTakesAnythingAcrossWhatItCannotCross()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 10) + "XXX" + new string('#', 10), 7).ToArray()));
        var me = world.AddPlayer();
        var enemy = world.AddPlayer();
        var tank = world.AddUnit(me, TestMaps.Tank, new(3, 3));
        var foe = world.AddUnit(enemy, TestMaps.Tank, new(6, 6));
        var ferry = world.AddUnit(me, Ferry, new(8, 1));
        world.Step(new[] { new CarryCommand(0, ferry.Id, tank.Id) });
        Assert.True(Until(world, () => ferry.Load == tank, 100));
        int friendly = world.Tick;
        Assert.Equal(0, world.OccupantAt(new(3, 3)));
        world.AddUnit(enemy, TestMaps.Tank, new(18, 3)); // in the way of the landing
        world.Step(new[] { new SetDownCommand(0, ferry.Id, new(18, 3)) });
        Assert.True(Until(world, () => ferry.Load == null, 200));
        Assert.Equal(1, Math.Max(Math.Abs(tank.Cell.X - 18), Math.Abs(tank.Cell.Y - 3)));
        Assert.Equal(tank.Id, world.OccupantAt(tank.Cell));
        world.Step(new[] { new MoveCommand(0, tank.Id, new(20, 0)) });
        Assert.True(Until(world, () => tank.Cell == new Cell(20, 0), 500));

        world.Step(new[] { new CarryCommand(0, ferry.Id, foe.Id) });
        Assert.True(Until(world, () => ferry.Activity == Activity.Lifting, 200));
        int began = world.Tick;
        world.Step(new[] { new MoveCommand(1, foe.Id, new(0, 0)) }); // too late
        Assert.True(Until(world, () => ferry.Load == foe, 100));
        Assert.InRange(world.Tick - began, 55, 65); // twice as long as for our own
        Assert.True(friendly < 100);
        Assert.False(world.IsBeaten(1));
    }

    [Fact]
    public void GroundFireOnlyReachesACarryallNearTheGround()
    {
        var (world, me, enemy) = Setup();
        var tank = world.AddUnit(me, TestMaps.Tank with { MaxHealth = 100000 }, new(10, 5));
        var ferry = world.AddUnit(me, Ferry, new(12, 5));
        var gun = world.AddUnit(enemy, Gun, new(12, 7));
        world.Step(new[] { new AttackCommand(1, gun.Id, ferry.Id) });
        world.Run(60);
        Assert.Equal(100, ferry.Health);
        world.Step(new[] { new CarryCommand(0, ferry.Id, tank.Id) });
        Assert.True(Until(world, () => ferry.Activity == Activity.Lifting, 50));
        world.Step(new[] { new AttackCommand(1, gun.Id, ferry.Id) });
        Assert.True(Until(world, () => ferry.Load != null, 50));
        int health = ferry.Health;
        Assert.True(health < 100);
        world.Run(50);
        Assert.Equal(health, ferry.Health);
        Assert.NotEqual(ferry.Id, gun.AttackTarget);
    }

    [Fact]
    public void TheLoadIsLostWithItsCarryall()
    {
        var (world, me, enemy) = Setup();
        var tank = world.AddUnit(me, TestMaps.Tank, new(10, 5));
        var ferry = world.AddUnit(me, Ferry, new(10, 5));
        world.Step(new[] { new CarryCommand(0, ferry.Id, tank.Id) });
        Assert.True(Until(world, () => ferry.Load != null, 100));
        Assert.False(world.IsBeaten(0));
        var flak = world.AddUnit(enemy, Gun with { Weapon = Gun.Weapon! with { Damage = 1000, HitsAir = true } }, new(12, 5));
        world.Step(new[] { new AttackCommand(1, flak.Id, ferry.Id) });
        world.Step();
        Assert.DoesNotContain(world.AllUnits, u => u.Owner == 0);
        Assert.True(world.IsBeaten(0));
    }

    [Fact]
    public void ANewHarvesterBringsItsCarryall()
    {
        var (world, me, _) = Setup();
        var plant = world.AddBuilding(me, new BuildingType("Plant", 2, 2, Produces: new[] { Digger with { Cost = 100, BuildTicks = 5, ComesWith = Carryall } }, Exit: new Cell(0, 2)), new(5, 3));
        world.Step(new[] { new TrainCommand(0, plant.Id, 0) });
        world.Run(20);
        Assert.Equal(new[] { "Digger", "Carryall" }, world.Units.Select(u => u.Type.Name));
        Assert.Equal(900, me.Credits);
    }

    [Fact]
    public void WhatIsCarriedIsPartOfTheState()
    {
        ulong Hash(int health)
        {
            var (world, me, _) = Setup();
            var tank = world.AddUnit(me, TestMaps.Tank, new(10, 5));
            var ferry = world.AddUnit(me, Ferry, new(10, 5));
            world.Step(new[] { new CarryCommand(0, ferry.Id, tank.Id) });
            Assert.True(Until(world, () => ferry.Load != null, 100));
            tank.Health = health;
            return world.StateHash();
        }
        Assert.Equal(Hash(50), Hash(50));
        Assert.NotEqual(Hash(50), Hash(51));
    }
}
