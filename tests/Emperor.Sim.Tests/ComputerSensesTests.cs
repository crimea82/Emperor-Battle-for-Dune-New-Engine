using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class ComputerSensesTests
{
    private static readonly WormRules Never = new(1, 1, 1, 400, 400, 25, int.MaxValue, 32, 12, 160, 5000, new("Jaws", 1000, World.CellSize, 100));

    private static World Desert()
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('.', 33) + new string('#', 7), 30).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        world.SetWorms(Never, 1);
        return world;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LeavesWhereAWormComesUp(bool careful)
    {
        World world = Desert();
        var truck = TestMaps.Tank with { TastyToWorms = true, WormAttraction = 3 };
        for (int i = 0; i < 3; i++) world.AddUnit(world.Players[0], truck, new(15 + i, 15));
        var ai = new ComputerPlayer(0, new ComputerSettings(AvoidsWorms: careful));
        world.AddWorm(WormKind.Big, new(16, 15));
        for (int i = 0; i < 200; i++) world.Step(ai.Think(world));
        Assert.Equal(careful ? 3 : 0, world.Units.Count);
    }

    [Fact]
    public void AScaredHarvesterGoesBackToWork()
    {
        var world = new World(TestMaps.Parse(100, Enumerable.Repeat(new string('#', 8) + new string('*', 32), 30).ToArray()));
        Player me = world.AddPlayer();
        world.SetWorms(Never, 1);
        world.AddBuilding(me, TestMaps.Refinery, new(3, 3));
        Unit harvester = world.AddUnit(me, TestMaps.Harvester with { TastyToWorms = true, WormAttraction = 2 }, new(20, 15));
        var ai = new ComputerPlayer(0);
        for (int i = 0; i < 30; i++) world.Step(ai.Think(world));
        world.AddWorm(WormKind.Small, harvester.Cell);
        for (int i = 0; i < 100; i++) world.Step(ai.Think(world));
        Assert.False(harvester.AutoHarvest);
        for (int i = 0; i < 500; i++) world.Step(ai.Think(world));
        Assert.True(world.Units.Contains(harvester) && harvester.AutoHarvest);
    }

    [Fact]
    public void AScoutGoesWithTheAttackers()
    {
        World world = Desert();
        UnitType scout = new("Scout", MoveClass.Infantry, 250, DetectionRange: 5 * World.CellSize);
        Unit eyes = world.AddUnit(world.Players[0], scout, new(2, 2));
        for (int i = 0; i < 7; i++) world.AddUnit(world.Players[0], TestMaps.Tank, new(4, 5 + i));
        world.AddBuilding(world.Players[1], Scenario.Windtrap with { MaxHealth = 100000 }, new(34, 20));
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0));
        for (int i = 0; i < 500; i++) world.Step(ai.Think(world));
        Assert.True(Math.Abs(eyes.Cell.X - 34) < 9, $"{eyes.Cell}");
    }
}
