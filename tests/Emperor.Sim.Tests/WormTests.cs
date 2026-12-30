using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class WormTests
{
    private const int Tile = World.CellSize;
    private static readonly WormRules Rules = new(MaxSurface: 1, SurfaceChance: 1, BurstChance: 1_000_000_000, MinLife: 200, MaxLife: 300, LeavesAtPercent: 25,
        FirstTick: 100, AttractionRadius: 32, SightRange: 12, Speed: 160, Health: 5000, Bite: new("Jaws", 1000, Tile, 100));
    private static readonly WormRules Never = Rules with { FirstTick = int.MaxValue };
    private static readonly UnitType Truck = new("Truck", MoveClass.Vehicle, 100, MaxHealth: 500, TastyToWorms: true, WormAttraction: 3);
    private static readonly UnitType Flyer = new("Flyer", MoveClass.Air, 100, MaxHealth: 500, TastyToWorms: true, WormAttraction: 3);
    private static readonly UnitType Tank = new("Tank", MoveClass.Vehicle, 100, MaxHealth: 500000, Weapon: new("Gun", 100, 20 * Tile, 5), TastyToWorms: true, WormAttraction: 3);

    /// <summary>Sand on the left, rock from column 30 on.</summary>
    private static World Desert(WormRules rules, ulong seed = 7)
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('.', 30) + new string('#', 15), 30).ToArray()));
        world.AddPlayer();
        world.SetWorms(rules, seed);
        return world;
    }

    private static Unit Add(World world, UnitType type, int x, int y = 15) => world.AddUnit(world.Players[0], type, new(x, y));

    [Fact]
    public void ASurfaceWormHuntsWhoeverIsOnTheSand()
    {
        World world = Desert(Never);
        Unit truck = Add(world, Truck, 20), safe = Add(world, Truck, 35);
        Worm worm = world.AddWorm(WormKind.Surface, new(5, 15));
        world.Run(World.WormSignTicks - 1);
        Assert.Equal((WormPhase.Sign, new Cell(5, 15)), (worm.Phase, worm.Cell));
        Assert.False(worm.CanBeHit);
        world.Run(150);
        Assert.DoesNotContain(truck, world.Units);
        Assert.Contains(safe, world.Units);
        world.Run(400);
        Assert.Empty(world.Worms); // it has had enough
        Assert.Contains(safe, world.Units);
    }

    [Fact]
    public void WormsStayOnTheSand()
    {
        World world = Desert(Never);
        Add(world, Truck, 31);
        Worm worm = world.AddWorm(WormKind.Surface, new(27, 15));
        for (int i = 0; i < 280; i++)
        {
            world.Step();
            Assert.Equal(Terrain.Sand, world.Map.TerrainAt(worm.Cell));
        }
        Assert.Single(world.Units);
    }

    [Theory]
    [InlineData(WormKind.Small, 3, true)]
    [InlineData(WormKind.Big, 3, false)]
    public void OthersSwallowWhatIsAboveThemOnce(WormKind kind, int away, bool survives)
    {
        World world = Desert(Never);
        Unit above = Add(world, Tank, 15), near = Add(world, Truck, 15 + away), flyer = Add(world, Flyer, 15, 16);
        Worm worm = world.AddWorm(kind, new(15, 15));
        world.Run(World.WormSignTicks + World.WormBiteTick - 1);
        Assert.Equal(3, world.Units.Count);
        world.Step();
        Assert.DoesNotContain(above, world.Units); // whatever its health
        Assert.True(above.Swallowed && !worm.CanBeHit);
        Assert.Equal(survives, world.Units.Contains(near));
        Assert.Contains(flyer, world.Units);
        Add(world, Truck, 14);
        int left = world.Units.Count;
        world.Run(World.WormBurstTicks);
        Assert.Equal(left, world.Units.Count);
        Assert.Empty(world.Worms);
    }

    [Fact]
    public void WhoeverLeavesInTimeIsSafe()
    {
        World world = Desert(Never);
        Unit truck = Add(world, Truck, 15);
        world.AddWorm(WormKind.Small, new(15, 15));
        world.Step(new[] { new MoveCommand(0, truck.Id, new(20, 15)) });
        world.Run(200);
        Assert.Equal(truck.Type.MaxHealth, truck.Health);
        Assert.Single(world.Units);
    }

    [Fact]
    public void EnoughFireDrivesASurfaceWormAway()
    {
        World world = Desert(Never with { MinLife = 5000, MaxLife = 5000 });
        for (int y = 13; y < 18; y++) Add(world, Tank, 34, y); // on the rock, but in range of the sand
        Worm worm = world.AddWorm(WormKind.Surface, new(28, 15));
        Assert.Equal(-1, worm.Owner);
        world.Run(World.WormSignTicks);
        Assert.Equal(Rules.Health, worm.Health);
        world.Run(150);
        Assert.InRange(worm.Health, 1, Rules.Health / 4);
        world.Run(World.WormLeaveTicks);
        Assert.Empty(world.Worms);
    }

    [Fact]
    public void ComesOnItsOwnButNotTooEarlyAndOneAtATime()
    {
        World world = Desert(Rules);
        for (int y = 5; y < 25; y += 2) Add(world, Tank with { Weapon = null }, 20, y);
        world.Run(98);
        Assert.Empty(world.Worms);
        world.Run(10);
        Worm worm = Assert.Single(world.Worms);
        Assert.Equal(WormKind.Surface, worm.Kind);
        Assert.True(world.Units.Min(u => Math.Abs(u.Cell.X - worm.Cell.X) + Math.Abs(u.Cell.Y - worm.Cell.Y)) > 1); // not right on top of anyone
        world.Run(100);
        Assert.Single(world.Worms);
    }

    [Fact]
    public void NoneComeWhileNobodyIsOnTheSand()
    {
        World world = Desert(Rules with { BurstChance = 1 });
        Add(world, Truck, 35);
        Add(world, Flyer, 10);
        world.Run(400);
        Assert.Empty(world.Worms);
    }

    [Fact]
    public void TheSameSeedGivesTheSameWorms()
    {
        ulong Play(ulong seed)
        {
            World world = Desert(Rules with { SurfaceChance = 60, BurstChance = 40 }, seed);
            for (int y = 3; y < 27; y += 3) Add(world, Truck, 15, y);
            world.Run(600);
            return world.StateHash();
        }
        Assert.Equal(Play(3), Play(3));
        Assert.NotEqual(Play(3), Play(4));
    }
}
