using Emperor.Game;
using Emperor.Sim;
using Xunit.Abstractions;

namespace Emperor.Sim.Tests;

public class ComputerPlayerTests(ITestOutputHelper output)
{
    internal static bool IsBeaten(World w, int player) => !w.Units.Any(u => u.Owner == player) && !w.Buildings.Any(b => b.Owner == player);

    [Fact]
    public void BeatsAnOpponentWhoDoesNothing()
    {
        var world = Scenario.Create();
        var ai = new ComputerPlayer(Scenario.Enemy);
        int firstShot = 0;
        while (!IsBeaten(world, Scenario.Human) && world.Tick < 60000)
        {
            world.Step(ai.Think(world));
            if (firstShot == 0 && world.Events.OfType<ShotFired>().Any()) firstShot = world.Tick;
            Assert.All(world.Players, p => Assert.True(p.Credits >= 0));
            WorldTests.AssertOneUnitPerTile(world);
        }
        output.WriteLine($"first shot at {firstShot}, won at {world.Tick} after {ai.Waves} waves");
        Assert.True(IsBeaten(world, Scenario.Human), $"not beaten after {ai.Waves} waves");
        Assert.True(firstShot >= 3000, "attacked before it was allowed to");
    }

    [Fact]
    public void SpendsItsIncomeOnAnArmy()
    {
        var world = Scenario.Create();
        var ai = new ComputerPlayer(Scenario.Enemy, new ComputerSettings(FirstAttackTick: int.MaxValue));
        for (int i = 0; i < 6000; i++) world.Step(ai.Think(world));
        var types = world.Units.Where(u => u.Owner == Scenario.Enemy).GroupBy(u => u.Type.Name).ToDictionary(g => g.Key, g => g.Count());
        output.WriteLine(string.Join(", ", types.Select(t => $"{t.Value} {t.Key}")) + $", {world.Players[1].Credits} credits");
        Assert.True(types["Tank"] > 3 && types["Infantry"] > 3);
        Assert.Equal(0, ai.Waves);
    }

    [Fact]
    public void ReplacesLostHarvestersFirst()
    {
        var world = Scenario.Create();
        var ai = new ComputerPlayer(Scenario.Enemy);
        // Let the human's tanks finish off weakened harvesters.
        var lost = world.Units.Where(u => u.Owner == Scenario.Enemy && u.Type.IsHarvester).ToList();
        foreach (Unit h in lost) h.Health = 1;
        for (int i = 0; i < 2; i++)
        {
            var killer = world.AddUnit(world.Players[Scenario.Human], Scenario.Tank, new(lost[i].Cell.X - 2, lost[i].Cell.Y));
            world.Step(new[] { new AttackCommand(Scenario.Human, killer.Id, lost[i].Id) });
        }
        Assert.All(lost, h => Assert.Equal(0, h.Health));
        for (int i = 0; i < 8000; i++) world.Step(ai.Think(world));
        Assert.InRange(world.Units.Count(u => u.Owner == Scenario.Enemy && u.Type.IsHarvester), 2, new ComputerSettings().MaxHarvesters);
    }

    [Fact]
    public void DefendsItsBase()
    {
        var world = Scenario.Create();
        var ai = new ComputerPlayer(Scenario.Enemy);
        world.Step(ai.Think(world));
        var raider = world.AddUnit(world.Players[Scenario.Human], Scenario.Tank, new(44, 11)); // out of every weapon's range
        for (int i = 0; i < 1000 && raider.Health > 0; i++) world.Step(ai.Think(world));
        Assert.Equal(0, raider.Health);
        Assert.Equal(0, ai.Waves);
    }
}

/// <summary>In a class of its own so that it runs beside the others.</summary>
public class ReplayTests(ITestOutputHelper output)
{
    private static bool IsBeaten(World w, int player) => ComputerPlayerTests.IsBeaten(w, player);

    [Fact]
    public async Task ComputerVersusComputerReplaysIdentically()
    {
        List<ulong> Play()
        {
            var world = Scenario.Create();
            var players = new[] { new ComputerPlayer(0), new ComputerPlayer(1) };
            var hashes = new List<ulong>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            double worst = 0;
            int slow = 0;
            int most = 0;
            while (world.Tick < 20000 && !IsBeaten(world, 0) && !IsBeaten(world, 1))
            {
                double start = watch.Elapsed.TotalMilliseconds;
                world.Step(players.SelectMany(p => p.Think(world)).ToList());
                double took = watch.Elapsed.TotalMilliseconds - start;
                worst = Math.Max(worst, took);
                if (took > 20) slow++;
                most = Math.Max(most, world.Units.Count);
                if (world.Tick % 50 == 0) hashes.Add(world.StateHash());
            }
            output.WriteLine($"ended at {world.Tick}, waves {players[0].Waves}/{players[1].Waves}, up to {most} units, " +
                $"{watch.Elapsed.TotalMilliseconds / world.Tick:F2} ms per tick, worst {worst:F1} ms, {slow} ticks over 20 ms");
            Assert.Contains(players, p => p.Waves > 0); // the weaker one may rightly stay at home
            return hashes;
        }
        var games = await Task.WhenAll(Task.Run(Play), Task.Run(Play));
        Assert.Equal(games[0], games[1]);
    }
}
