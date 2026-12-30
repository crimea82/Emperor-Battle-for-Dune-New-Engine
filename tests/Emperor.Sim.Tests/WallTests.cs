using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class WallTests
{
    private static readonly BuildingType Wall = new("Wall", 1, 1, MaxHealth: 100, Cost: 20, BuildTicks: 5, IsWall: true);
    private static readonly BuildingType Yard = new("Yard", 2, 2, Builds: new[] { Wall }), Outpost = new("Outpost", 2, 2, PowerUsed: 50, IsRadar: true), Plant = new("Plant", 1, 1, PowerGenerated: 60);

    private static (World, Building) Field(int credits)
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 24), 14).ToArray()));
        world.AddPlayer(credits);
        world.AddPlayer();
        Building yard = world.AddBuilding(world.Players[0], Yard, new(5, 5));
        world.Step(new[] { new TrainCommand(0, yard.Id, 0) });
        world.Run(10);
        return (world, yard);
    }

    private static int Walls(World world) => world.Buildings.Count(b => b.Type.IsWall);

    [Fact]
    public void AStretchIsPaidByThePiece()
    {
        var (world, yard) = Field(1000);
        world.Step(new[] { new PlaceWallCommand(0, yard.Id, new(3, 9), new(9, 10)) });
        Assert.Equal((7, 1000L - 7 * 20), (Walls(world), world.Players[0].Credits));
        Assert.All(world.Buildings.Where(b => b.Type.IsWall), b => Assert.Equal(9, b.Origin.Y));
        Assert.Empty(yard.Queue);
    }

    [Theory]
    [InlineData(70, 12, 3)]   // the money runs out
    [InlineData(1000, 20, 11)] // too far from the base; walls do not count as one
    public void ItEndsWhereItMust(int credits, int end, int pieces)
    {
        var (world, yard) = Field(credits);
        world.Step(new[] { new PlaceWallCommand(0, yard.Id, new(3, 9), new(end, 9)) });
        Assert.Equal(pieces, Walls(world));
    }

    [Fact]
    public void WhatIsInTheWayIsLeftOut()
    {
        var (world, yard) = Field(1000);
        world.AddUnit(world.Players[0], TestMaps.Tank, new(6, 9));
        world.Step(new[] { new PlaceWallCommand(0, yard.Id, new(4, 9), new(8, 9)) });
        Assert.Equal((4, 1000L - 80), (Walls(world), world.Players[0].Credits));
    }

    [Fact]
    public void WallsKeepNobodyInTheGame()
    {
        World world = new(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 10), 5).ToArray()));
        world.AddPlayer();
        world.AddBuilding(world.Players[0], Wall, new(2, 2));
        Assert.True(world.IsBeaten(0));
    }

    [Fact]
    public void NobodyShootsAtThemUnasked()
    {
        var (world, yard) = Field(1000);
        world.Step(new[] { new PlaceWallCommand(0, yard.Id, new(8, 9), new(8, 9)) });
        Building wall = world.Buildings.Single(b => b.Type.IsWall);
        Unit tank = world.AddUnit(world.Players[1], TestMaps.Tank, new(10, 11));
        world.Run(50);
        Assert.Equal(100, wall.Health);
        world.Step(new[] { new AttackCommand(1, tank.Id, wall.Id) });
        world.Run(100);
        Assert.DoesNotContain(wall, world.Buildings);
    }

    [Fact]
    public void RadarNeedsAnOutpostAndPower()
    {
        var (world, _) = Field(1000);
        Assert.False(world.HasRadar(0));
        world.AddBuilding(world.Players[0], Outpost, new(10, 5));
        Assert.False(world.HasRadar(0));
        world.AddBuilding(world.Players[0], Plant, new(14, 5));
        Assert.True(world.HasRadar(0));
        Assert.False(world.HasRadar(1));
    }

    [Fact]
    public void TheComputerBreaksThrough()
    {
        World world = new(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 24), 9).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        Building prize = world.AddBuilding(world.Players[1], Plant, new(20, 4));
        for (int y = 0; y < 9; y++) world.AddBuilding(world.Players[1], Wall, new(12, y));
        world.AddUnit(world.Players[0], TestMaps.Tank, new(2, 4));
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0, FirstWave: 1));
        for (int i = 0; i < 1500 && world.Buildings.Contains(prize); i++) world.Step(ai.Think(world));
        Assert.DoesNotContain(prize, world.Buildings);
        Assert.InRange(Walls(world), 6, 8);
    }
}
