using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class InfantryTests
{
    private static readonly UnitType Heavy = new("Heavy", MoveClass.Vehicle, 200, MaxHealth: 500, Crushes: true);
    private static readonly UnitType Light = Heavy with { Name = "Light", Crushes = false };
    private static readonly UnitType Man = new("Man", MoveClass.Infantry, 100, MaxHealth: 500, Crushable: true, CanBePinned: true, Score: 3);
    private static readonly UnitType Gunner = new("Gunner", MoveClass.Vehicle, 100, Weapon: new("Gun", 1, 9 * World.CellSize, 5));

    /// <summary>A corridor one tile wide, so that nobody can drive around.</summary>
    private static World Corridor(InfantryRules? rules = null)
    {
        var world = new World(TestMaps.Parse(0, new string('X', 24), new string('#', 24), new string('X', 24))) { Infantry = rules ?? new() };
        world.AddPlayer();
        world.AddPlayer();
        return world;
    }

    private static void Drive(World world, Unit unit, int x, int ticks)
    {
        world.Step(new[] { new MoveCommand(unit.Owner, unit.Id, new(x, 1)) });
        world.Run(ticks);
    }

    [Theory]
    [InlineData(true, 1, true)]
    [InlineData(false, 1, false)] // too light
    [InlineData(true, 0, false)]  // nobody runs over his own
    public void HeavyVehiclesRunOverEnemiesOnFoot(bool heavy, int owner, bool dies)
    {
        World world = Corridor();
        Unit tank = world.AddUnit(world.Players[0], heavy ? Heavy : Light, new(2, 1)), man = world.AddUnit(world.Players[owner], Man, new(8, 1));
        Drive(world, tank, 14, 100);
        Assert.Equal(dies, !world.Units.Contains(man));
        Assert.Equal(dies, man.Crushed);
        Assert.Equal(dies, tank.Cell == new Cell(14, 1));
        Assert.Equal(dies ? 3 : 0, tank.Experience);
        if (dies) Assert.True(world.OccupantAt(new(14, 1)) == tank.Id && Enumerable.Range(0, 14).All(x => world.OccupantAt(new(x, 1)) == 0));
    }

    [Fact]
    public void ARowOfThemDoesNotStopItEither()
    {
        World world = Corridor();
        Unit tank = world.AddUnit(world.Players[0], Heavy, new(2, 1));
        for (int x = 5; x < 10; x++) world.AddUnit(world.Players[1], Man, new(x, 1));
        Drive(world, tank, 14, 100);
        Assert.Equal(tank, Assert.Single(world.Units));
    }

    [Fact]
    public void FirePinsDown()
    {
        int Distance(InfantryRules rules)
        {
            World world = Corridor(rules);
            Unit man = world.AddUnit(world.Players[0], Man, new(2, 1));
            world.AddUnit(world.Players[1], Gunner, new(8, 1));
            world.Run(30);
            Assert.Equal(rules.PinChance > 0, world.IsPinned(man));
            world.Step(new[] { new MoveCommand(0, man.Id, new(7, 1)) });
            world.Run(40);
            return man.Position.X - 2 * World.CellSize;
        }
        int free = Distance(new()), pinned = Distance(new(1, 200));
        Assert.InRange(pinned - 512, (free - 512) * 4 / 10, (free - 512) * 6 / 10);
    }

    [Fact]
    public void ItWearsOff()
    {
        World world = Corridor(new(1, 50));
        Unit man = world.AddUnit(world.Players[0], Man, new(2, 1)), gunner = world.AddUnit(world.Players[1], Gunner with { MaxHealth = 1 }, new(8, 1));
        world.AddUnit(world.Players[0], Gunner with { Weapon = new("Big", 100, 9 * World.CellSize, 60, Speed: 100) }, new(3, 1));
        world.Run(80);
        Assert.DoesNotContain(gunner, world.Units);
        world.Run(80);
        Assert.False(world.IsPinned(man));
    }
}
