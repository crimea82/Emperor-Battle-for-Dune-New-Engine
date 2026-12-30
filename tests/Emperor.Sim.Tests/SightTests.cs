using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class SightTests
{
    private const int Tile = World.CellSize;
    private static readonly UnitType Tank = new("Tank", MoveClass.Vehicle, 256, MaxHealth: 500, Weapon: new("Gun", 10, 10 * Tile, 20), SightRange: 5);
    private static readonly UnitType Truck = new("Truck", MoveClass.Vehicle, 256, MaxHealth: 500, SightRange: 5);
    private static readonly UnitType Scout = new("Scout", MoveClass.Infantry, 256, SightRange: 8);
    private static readonly BuildingType Hut = new("Hut", 2, 2, MaxHealth: 500, SightRange: 4);

    private static World Field(Sight mode, int allFrom = int.MaxValue)
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 60), 21).ToArray()));
        world.SetSight(world.AddPlayer(), mode, allFrom);
        world.AddPlayer();
        return world;
    }

    private static Unit Add(World world, int player, UnitType type, int x, int y = 10) => world.AddUnit(world.Players[player], type, new(x, y));

    private static void MoveTo(World world, Unit unit, int x)
    {
        world.Step(new[] { new MoveCommand(unit.Owner, unit.Id, new(x, 10)) });
        while (unit.Activity != Activity.Idle) world.Step();
        world.Run(World.SightInterval);
    }

    [Fact]
    public void SeesACircleAroundEverythingOfItsOwn()
    {
        World world = Field(Sight.Fog);
        Add(world, 0, Truck, 10);
        world.AddBuilding(world.Players[0], Hut, new(30, 10));
        world.Step();
        Assert.True(world.IsVisible(0, new(15, 10)) && world.IsVisible(0, new(10, 5)) && world.IsVisible(0, new(5, 10)));
        Assert.False(world.IsVisible(0, new(16, 10)) || world.IsVisible(0, new(15, 5)));
        Assert.True(world.IsVisible(0, new(35, 11)) && !world.IsVisible(0, new(36, 11)));
        Assert.True(world.IsVisible(1, new(50, 10))); // no limits were set for the other one
        Assert.False(world.IsVisible(0, new(-1, 10)));
    }

    [Theory]
    [InlineData(Sight.Fog, false)]
    [InlineData(Sight.Explored, true)]
    public void WhatWasSeenIsRememberedOrStaysInView(Sight mode, bool stays)
    {
        World world = Field(mode);
        Unit truck = Add(world, 0, Truck, 6), foe = Add(world, 1, Truck, 9);
        world.Step();
        Assert.True(world.CanSee(0, foe));
        MoveTo(world, truck, 30);
        Assert.True(world.IsExplored(0, new(6, 10)));
        Assert.False(world.IsExplored(0, new(50, 10)));
        Assert.Equal(stays, world.IsVisible(0, new(6, 10)));
        Assert.Equal(stays, world.CanSee(0, foe));
    }

    [Fact]
    public void NobodyShootsAtWhatHisSideDoesNotSee()
    {
        World world = Field(Sight.Fog);
        Unit tank = Add(world, 0, Tank, 10), foe = Add(world, 1, Truck, 19);
        world.Run(30);
        world.Step(new[] { new AttackCommand(0, tank.Id, foe.Id) });
        Assert.Equal((Activity.Idle, foe.Type.MaxHealth), (tank.Activity, foe.Health));
        Add(world, 0, Scout, 12, 14); // sees it for the tank
        world.Run(30);
        Assert.True(foe.Health < foe.Type.MaxHealth);
    }

    [Fact]
    public void BuildingsAreRememberedAndCanBeAttacked()
    {
        World world = Field(Sight.Fog);
        Building hut = world.AddBuilding(world.Players[1], Hut, new(14, 10));
        Unit tank = Add(world, 0, Tank, 40);
        world.Step();
        world.Step(new[] { new AttackCommand(0, tank.Id, hut.Id) });
        Assert.False(world.Knows(0, hut) || tank.Activity == Activity.Attacking);
        Unit truck = Add(world, 0, Truck, 11);
        world.Run(World.SightInterval);
        Assert.True(world.CanSee(0, hut));
        MoveTo(world, truck, 30);
        Assert.False(world.CanSee(0, hut));
        Assert.True(world.Knows(0, hut));
        world.Step(new[] { new AttackCommand(0, tank.Id, hut.Id) });
        while (hut.Health == hut.Type.MaxHealth && world.Tick < 1000) world.Step();
        Assert.True(hut.Health < hut.Type.MaxHealth);
    }

    [Fact]
    public void SomePlayersSeeEverythingAfterAWhile()
    {
        World world = Field(Sight.Fog, allFrom: 20);
        Add(world, 0, Truck, 10);
        Unit foe = Add(world, 1, Truck, 50);
        world.Run(19);
        Assert.False(world.CanSee(0, foe));
        world.Step();
        Assert.True(world.CanSee(0, foe) && world.IsVisible(0, new(59, 0)));
    }

    [Fact]
    public void SightIsPartOfTheState()
    {
        ulong Hash(Sight mode)
        {
            World world = Field(mode);
            MoveTo(world, Add(world, 0, Truck, 10), 30);
            return world.StateHash();
        }
        Assert.Equal(Hash(Sight.Fog), Hash(Sight.Fog));
        Assert.Equal(3, new[] { Sight.All, Sight.Explored, Sight.Fog }.Select(Hash).Distinct().Count());
    }
}
