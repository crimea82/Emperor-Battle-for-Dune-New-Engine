using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

/// <summary>What the computer opponent spends on, and when it attacks.</summary>
public class ComputerStrategyTests
{
    private static readonly BuildingType Port = new("Port", 1, 1, Cost: 300, BuildTicks: 20, Requires: new[] { "Hangar" });
    private static readonly BuildingType Hangar = new("Hangar", 1, 1, Cost: 200, BuildTicks: 20);
    private static readonly BuildingType Museum = new("Museum", 1, 1, Cost: 10, BuildTicks: 20);
    private static readonly UnitType Light = Scenario.Tank with { Name = "Light", Cost = 200, BuildTicks = 40 };
    private static readonly UnitType Best = Scenario.Tank with { Name = "Best", Cost = 400, BuildTicks = 40, MaxHealth = 3000, Requires = new[] { "Port" } };
    private static readonly BuildingType Works = Scenario.Factory with { Name = "Works", Produces = new[] { Light, Scenario.Harvester, Best }, PowerUsed = 0, Requires = null };
    private static readonly BuildingType Yard = Scenario.Yard with { Builds = new[] { Scenario.Windtrap, Museum, Hangar, Port, Works, Scenario.Refinery } };

    private static (World World, Player Player) Base(long credits)
    {
        var world = new World(Scenario.Create().Map.Copy());
        var player = world.AddPlayer(credits, Yard);
        world.AddBuilding(player, Yard, new(14, 38));
        world.AddBuilding(player, Scenario.Refinery, new(8, 34));
        world.AddBuilding(player, Works, new(8, 39));
        world.AddBuilding(player, Scenario.Windtrap, new(4, 35));
        for (int i = 0; i < 2; i++) world.AddUnit(player, Scenario.Harvester, new(13, 34 + 2 * i));
        return (world, player);
    }

    [Fact]
    public void BuildsWhatItsBestUnitsNeedAndNothingUseless()
    {
        var (world, _) = Base(3000);
        var ai = new ComputerPlayer(0);
        for (int i = 0; i < 12000; i++) world.Step(ai.Think(world));
        var names = world.Buildings.Select(b => b.Type.Name).ToList();
        Assert.Contains("Port", names);
        Assert.DoesNotContain("Museum", names);
        Assert.Contains(world.Units, u => u.Type == Best);
        Assert.Equal(new ComputerSettings().Refineries, world.Buildings.Count(b => b.DockCell != null));
        Assert.Equal(new ComputerSettings().MaxHarvesters, world.Units.Count(u => u.Type.IsHarvester));
    }

    [Fact]
    public void AnArmyComesBeforeInvestmentsWhenTheEnemyIsStronger()
    {
        var (world, _) = Base(1000);
        var enemy = world.AddPlayer();
        for (int i = 0; i < 6; i++) world.AddUnit(enemy, Scenario.Tank, new(34 + 2 * i, 8));
        var ai = new ComputerPlayer(0);
        var orders = new List<Command>();
        for (int i = 0; i < 400; i++)
        {
            var now = ai.Think(world);
            orders.AddRange(now);
            world.Step(now);
        }
        Assert.All(orders.OfType<TrainCommand>(), t => Assert.Equal(0, t.Item)); // light tanks only
        Assert.Contains(world.Units, u => u.Type == Light);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(14, false)]
    public void AttacksOnlyWithAnAdvantage(int defenders, bool attacks)
    {
        var world = new World(Scenario.Create().Map.Copy());
        Player me = world.AddPlayer(), enemy = world.AddPlayer();
        for (int i = 0; i < 9; i++) world.AddUnit(me, Scenario.Tank, new(4 + 2 * (i % 5), 40 + 2 * (i / 5)));
        for (int i = 0; i < defenders; i++) world.AddUnit(enemy, Scenario.Tank, new(32 + 2 * (i % 7), 4 + 2 * (i / 7)));
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0));
        for (int i = 0; i < 100; i++) world.Step(ai.Think(world));
        Assert.Equal(attacks ? 1 : 0, ai.Waves);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5000, 0)]
    public void AttacksAnywayOnceNothingMoreCanBeEarned(long credits, int waves)
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 60), 12).ToArray())); // no spice
        Player me = world.AddPlayer(credits), enemy = world.AddPlayer();
        for (int i = 0; i < 8; i++)
        {
            world.AddUnit(me, Scenario.Tank, new(2 + i, 5));
            world.AddUnit(enemy, Scenario.Tank, new(50 + i, 5));
        }
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0));
        for (int i = 0; i < 100; i++) world.Step(ai.Think(world));
        Assert.Equal(waves, ai.Waves);
    }

    [Fact]
    public void AWaveGathersBeforeItStrikesAndFactoriesComeFirst()
    {
        // A long corridor: fast and slow units would arrive far apart.
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 120), 12).ToArray()));
        Player me = world.AddPlayer(), enemy = world.AddPlayer();
        world.AddBuilding(me, TestBarracks, new(1, 1));
        world.AddBuilding(enemy, new BuildingType("Hut", 2, 2, MaxHealth: 5000), new(100, 5));
        var factory = world.AddBuilding(enemy, TestBarracks with { MaxHealth = 5000 }, new(112, 5));
        var slow = Scenario.Tank with { Speed = 60 };
        var fast = Scenario.Tank with { Speed = 240 };
        for (int i = 0; i < 6; i++) world.AddUnit(me, i < 3 ? slow : fast, new(5 + i, 8));
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0));
        int closest = 0, spread = 0;
        while (factory.Health == factory.Type.MaxHealth && world.Tick < 6000)
        {
            world.Step(ai.Think(world));
            var xs = world.Units.Where(u => u.Owner == 0).Select(u => u.Cell.X).ToList();
            closest = Math.Max(closest, xs.Max());
            if (xs.Max() == 90) spread = Math.Max(spread, xs.Max() - xs.Min());
        }
        Assert.Equal(1, ai.Waves);
        Assert.True(factory.Health < factory.Type.MaxHealth, $"never reached the factory, got to {closest}");
        Assert.InRange(spread, 1, 45);
        Assert.Equal(5000, world.Buildings.First(b => b.Type.Name == "Hut").Health);
    }

    private static readonly BuildingType TestBarracks = new("Barracks", 2, 2, Produces: new[] { Scenario.Infantry with { Cost = 1_000_000 } }, Exit: new Cell(0, 2));
}
