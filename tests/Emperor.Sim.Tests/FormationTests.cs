using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class FormationTests
{
    [Fact]
    public void EveryUnitGetsItsOwnPassableTile()
    {
        var world = new World(TestMaps.Parse("........", "...X....", "...X....", "........"));
        var player = world.AddPlayer();
        var tanks = Enumerable.Range(0, 6).Select(x => world.AddUnit(player, TestMaps.Tank, new(x, 0))).ToArray();
        var goals = Formation.Spread(world.Map, tanks, new(3, 2));
        Assert.Equal(6, goals.Select(g => g.Unit).Distinct().Count());
        Assert.Equal(6, goals.Select(g => g.Goal).Distinct().Count());
        Assert.All(goals, g => Assert.True(world.Map.CanPass(g.Goal, MoveClass.Vehicle)));
    }
}
