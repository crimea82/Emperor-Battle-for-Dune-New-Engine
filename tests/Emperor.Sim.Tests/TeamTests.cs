using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class TeamTests
{
    private static World Field(params int[] teams)
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 40), 20).ToArray()));
        foreach (int team in teams) world.AddPlayer(1000, team: team);
        return world;
    }

    [Fact]
    public void AlliesLeaveEachOtherAlone()
    {
        World world = Field(0, 0, 1);
        Unit one = world.AddUnit(world.Players[0], TestMaps.Tank, new(5, 5)), friend = world.AddUnit(world.Players[1], TestMaps.Tank, new(6, 5));
        world.Step(new[] { new AttackCommand(0, one.Id, friend.Id) });
        world.Run(60);
        Assert.Equal((300, 300), (one.Health, friend.Health));
        Unit enemy = world.AddUnit(world.Players[2], TestMaps.Tank, new(7, 6));
        world.Run(60);
        Assert.True(enemy.Health < 100 + 200); // both shoot at it
        Assert.Contains(one.Id, world.Units.Select(u => u.Id));
    }

    [Fact]
    public void AlliesShareWhatTheySee()
    {
        World world = Field(0, 0, 1);
        world.AddUnit(world.Players[1], TestMaps.Tank, new(30, 10));
        Unit enemy = world.AddUnit(world.Players[2], TestMaps.Harvester, new(33, 10));
        world.SetSight(world.Players[0], Sight.Fog);
        Assert.True(world.CanSee(0, enemy));
        Assert.False(world.IsVisible(0, new(5, 5)));
    }

    [Fact]
    public void AllEnemiesHaveToBeBeaten()
    {
        World world = Field(0, 1, 2);
        world.AddUnit(world.Players[0], TestMaps.Tank, new(5, 5));
        Unit one = world.AddUnit(world.Players[1], TestMaps.Harvester, new(7, 5));
        Assert.True(world.IsBeaten(2));
        Assert.False(world.HasWon(0));
        world.Run(400);
        Assert.DoesNotContain(one, world.Units);
        Assert.True(world.HasWon(0));
    }

    [Fact]
    public void TheComputerTakesOnTheCloserEnemyFirst()
    {
        World world = Field(0, 1, 2);
        var hut = new BuildingType("Hut", 2, 2, MaxHealth: 400);
        world.AddBuilding(world.Players[0], hut, new(2, 9));
        Building far = world.AddBuilding(world.Players[1], hut, new(36, 9)), close = world.AddBuilding(world.Players[2], hut, new(18, 9));
        for (int i = 0; i < 3; i++) world.AddUnit(world.Players[0], TestMaps.Tank, new(6, 8 + i));
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0, FirstWave: 1));
        int first = 0;
        for (int i = 0; i < 3000 && !world.HasWon(0); i++)
        {
            world.Step(ai.Think(world));
            if (first == 0 && world.Events.OfType<Destroyed>().FirstOrDefault() is { } gone) first = gone.Entity.Id;
        }
        Assert.Equal(close.Id, first);
        Assert.True(world.HasWon(0));
        Assert.DoesNotContain(far, world.Buildings);
    }
}
