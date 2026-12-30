using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class HighGroundTests
{
    private const int Tile = World.CellSize;
    private static readonly GroundRules Rules = new(HeightRange: Tile, RockRange: 2 * Tile, RockDamage: 50, RockDamageTaken: 50);
    private static readonly Weapon Gun = new("Gun", 10, 5 * Tile, 1000);
    private static readonly UnitType Tank = new("Tank", MoveClass.Vehicle, 256, MaxHealth: 500, Weapon: Gun, SightRange: 12);
    private static readonly UnitType Truck = new("Truck", MoveClass.Vehicle, 256, MaxHealth: 500, SightRange: 12);
    private static readonly UnitType Soldier = new("Soldier", MoveClass.Infantry, 256, MaxHealth: 500, Weapon: Gun, SightRange: 12);
    private static readonly UnitType Man = new("Man", MoveClass.Infantry, 256, MaxHealth: 500, SightRange: 12);
    private static readonly UnitType Flyer = new("Flyer", MoveClass.Air, 256, MaxHealth: 500, SightRange: 12);

    /// <summary>One digit per column: its height in tiles.</summary>
    private static World Land(string profile, char tile = '#', GroundRules? rules = null)
    {
        GridMap flat = TestMaps.Parse(0, Enumerable.Repeat(new string(tile, profile.Length), 9).ToArray());
        var cells = Enumerable.Range(0, flat.CellCount).ToArray();
        var world = new World(new GridMap(flat.Width, flat.Height, cells.Select(i => flat.TerrainAt(flat.CellAt(i))).ToArray(), new int[cells.Length],
            cells.Select(i => (profile[i % profile.Length] - '0') * Tile).ToArray())) { Ground = rules ?? new() };
        world.SetSight(world.AddPlayer(), Sight.Fog);
        world.SetSight(world.AddPlayer(), Sight.Fog);
        return world;
    }

    private static Unit Add(World world, int player, UnitType type, int x) => world.AddUnit(world.Players[player], type, new(x, 4));

    [Theory]
    [InlineData("0000000000000", true)]  // open
    [InlineData("0000002000000", false)] // a ridge in between
    [InlineData("0000000000022", true)]  // the edge of a plateau
    [InlineData("0002222222222", false)] // well behind that edge
    public void HillsBlockTheViewBothWays(string profile, bool seen)
    {
        World world = Land(profile);
        Unit one = Add(world, 0, Truck, 1), other = Add(world, 1, Truck, 11);
        world.Step();
        Assert.Equal(seen, world.CanSee(0, other));
        Assert.Equal(seen, world.CanSee(1, one));
        Assert.True(world.IsVisible(0, new(5, 4)));
    }

    [Fact]
    public void AircraftSeeOverHillsAndAreSeenOverThem()
    {
        World world = Land("0000002000000");
        Unit truck = Add(world, 0, Truck, 1), flyer = Add(world, 1, Flyer, 11), hidden = Add(world, 1, Truck, 11);
        world.Step();
        Assert.True(world.CanSee(1, truck) && world.CanSee(0, flyer));
        Assert.False(world.CanSee(0, hidden));
    }

    [Fact]
    public void ThoseHigherUpSeeFurther()
    {
        World world = Land("4444444444444444444444444", rules: Rules);
        Add(world, 0, Truck, 2);
        world.Step();
        Assert.True(world.IsVisible(0, new(16, 4))); // 12 and one for each of two levels
        Assert.False(world.IsVisible(0, new(17, 4)));
    }

    [Theory]
    [InlineData("2222220000000", 6, true)]
    [InlineData("4444440000000", 7, true)]
    [InlineData("4444440000000", 8, false)]
    [InlineData("0000002222222", 6, false)] // uphill
    [InlineData("2222222222222", 6, false)] // both are up there
    public void ShotsCarryFurtherDownhill(string profile, int distance, bool hits)
    {
        World world = Land(profile, rules: Rules);
        world.SetSight(world.Players[0], Sight.All);
        Unit tank = Add(world, 0, Tank, 3), foe = Add(world, 1, Truck, 3 + distance);
        world.Run(30);
        Assert.Equal(hits, foe.Health < 500);
        world.Step(new[] { new AttackCommand(0, tank.Id, foe.Id) });
        world.Run(60);
        Assert.True(foe.Health < 500); // drives closer if it has to
        Assert.Equal(hits, tank.Cell.X == 3);
    }

    [Fact]
    public void NotEverybodyGainsFromHeight()
    {
        World world = Land("2222220000000", rules: Rules);
        world.SetSight(world.Players[0], Sight.All);
        Add(world, 0, Tank with { HeightBonus = false }, 3);
        Unit foe = Add(world, 1, Truck, 9);
        world.Run(30);
        Assert.Equal(500, foe.Health);
    }

    [Fact]
    public void InfantryIsStrongerOnItsRock()
    {
        World world = Land("0000000000000", 'i', Rules);
        Unit soldier = Add(world, 0, Soldier, 1), foe = Add(world, 1, Man, 8); // two tiles further than the gun carries
        world.Run(30);
        Assert.Equal((500 - 7, 1), (foe.Health, soldier.Cell.X)); // 10, half as much again, and half of that gets through

        World open = Land("0000000000000", '#', Rules);
        Add(open, 0, Soldier, 1);
        Unit far = Add(open, 1, Man, 8), near = Add(open, 1, Man, 5);
        open.Run(30);
        Assert.Equal((500, 490), (far.Health, near.Health));
    }

    [Fact]
    public void HeightsMustFitTheMap() => Assert.Throws<ArgumentException>(() => new GridMap(2, 1, new Terrain[2], new int[2], new int[3]));
}
