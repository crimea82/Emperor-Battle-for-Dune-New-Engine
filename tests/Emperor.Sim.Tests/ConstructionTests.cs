using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class ConstructionTests
{
    private static readonly BuildingType Plant = new("Plant", 2, 1, Cost: 100, BuildTicks: 20, PowerGenerated: 50);
    private static readonly BuildingType Refinery = TestMaps.Refinery with { Cost = 200, BuildTicks = 10, PowerUsed = 60, Requires = new[] { "Other plant", "Plant" }, FreeUnit = TestMaps.Harvester };
    private static readonly BuildingType Tower = new("Tower", 1, 1, Cost: 50, BuildTicks: 10, PowerUsed: 10, Weapon: TestMaps.Cannon, WeaponNeedsPower: true);
    private static readonly BuildingType Yard = new("Yard", 2, 2, Builds: new[] { Plant, Refinery, Tower });

    private static (World World, Player Player, Building Yard) Setup(long credits = 1000)
    {
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer(credits);
        return (world, player, world.AddBuilding(player, Yard, new(0, 0)));
    }

    private static void Order(World world, params Command[] commands) => world.Step(commands);

    [Fact]
    public void FinishedBuildingsWaitUntilTheyArePlaced()
    {
        var (world, player, yard) = Setup();
        Order(world, new TrainCommand(0, yard.Id, 0));
        world.Run(18);
        Assert.Null(yard.Ready);
        Order(world, new PlaceCommand(0, yard.Id, new(3, 0)));
        Assert.Single(world.Buildings); // that was one tick too early
        Assert.Equal(Plant, yard.Ready);
        world.Run(50);
        Assert.Equal(900, player.Credits);
        Order(world, new PlaceCommand(0, yard.Id, new(3, 0)));
        Assert.Equal(Plant, world.Buildings[1].Type);
        Assert.Equal(50, player.PowerGenerated);
        Assert.Empty(yard.Queue);
        Order(world, new PlaceCommand(0, yard.Id, new(6, 0)));
        Assert.Equal(2, world.Buildings.Count); // only one was paid for
    }

    [Fact]
    public void PlacingFollowsTheRules()
    {
        var (world, _, yard) = Setup();
        world.AddPlayer();
        var unit = world.AddUnit(world.Players[0], TestMaps.Tank, new(4, 1));
        Order(world, new TrainCommand(0, yard.Id, 0));
        world.Run(20);
        foreach (var (player, cell) in new[] { (0, new Cell(1, 1)), (0, new Cell(4, 1)), (0, new Cell(3, 1)), (0, new Cell(3, 4)), (0, new Cell(9, 0)), (0, new Cell(-1, 0)), (1, new Cell(3, 0)) })
        {
            // Overlap, on a unit (twice), on sand, too far away, off the map, someone else's yard.
            Order(world, new PlaceCommand(player, yard.Id, cell));
            Assert.Single(world.Buildings);
        }
        Order(world, new PlaceCommand(0, yard.Id, new(8, 0))); // exactly six tiles away
        Assert.Equal(2, world.Buildings.Count);
        Assert.True(unit.Health > 0);
    }

    [Fact]
    public void UnitsMayStandOnTheOpenPartOfAFootprint()
    {
        var (world, player, _) = Setup();
        world.AddUnit(player, TestMaps.Tank, new(4, 0));
        var apron = new BuildingType("Apron", 2, 2, Layout: new[] { "ss", "bb" });
        Assert.True(world.CanPlace(apron, new(4, 0)));
        Assert.False(world.CanPlace(apron with { Layout = new[] { "bs", "bb" } }, new(4, 0)));
    }

    [Fact]
    public void SomeBuildingsRequireOthers()
    {
        var (world, player, yard) = Setup();
        Order(world, new TrainCommand(0, yard.Id, 1));
        Assert.Empty(yard.Queue);
        world.AddBuilding(player, Plant, new(3, 0));
        Order(world, new TrainCommand(0, yard.Id, 1));
        Assert.Single(yard.Queue);
    }

    [Fact]
    public void CancellingAFinishedBuildingRefundsIt()
    {
        var (world, player, yard) = Setup();
        Order(world, new TrainCommand(0, yard.Id, 0));
        world.Run(30);
        Order(world, new CancelTrainCommand(0, yard.Id, 0));
        Assert.Equal(1000, player.Credits);
        Assert.Null(yard.Ready);
    }

    [Fact]
    public void ARefineryBringsAWorkingHarvester()
    {
        var (world, player, yard) = Setup();
        world.AddBuilding(player, Plant, new(3, 0));
        Order(world, new TrainCommand(0, yard.Id, 1));
        world.Run(20);
        Order(world, new PlaceCommand(0, yard.Id, new(6, 0)));
        Unit harvester = Assert.Single(world.Units);
        Assert.NotEqual(world.Buildings[^1].DockCell, harvester.Cell);
        long before = player.Credits;
        world.Run(1500);
        Assert.Single(world.Units);
        Assert.True(player.Credits > before);
    }

    [Fact]
    public void LowPowerSlowsProductionUntilItIsFixed()
    {
        var (world, player, yard) = Setup();
        var hungry = world.AddBuilding(player, Tower with { PowerUsed = 30 }, new(4, 0));
        Assert.True(player.LowPower);
        Order(world, new TrainCommand(0, yard.Id, 0));
        world.Run(19);
        Assert.Equal(10, yard.Progress);
        world.AddBuilding(player, Plant, new(6, 0));
        Assert.False(player.LowPower);
        world.Run(10);
        Assert.Equal(20, yard.Progress);
        hungry.Health = 1;
        var enemy = world.AddPlayer();
        world.AddUnit(enemy, TestMaps.Tank, new(4, 2));
        world.Run(30);
        Assert.Equal(0, player.PowerUsed); // destroyed buildings no longer count
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TurretsShootWhilePowered(bool powered)
    {
        var (world, player, _) = Setup();
        world.AddBuilding(player, Tower, new(5, 2));
        if (powered) world.AddBuilding(player, Plant, new(3, 0));
        var enemy = world.AddPlayer();
        var near = world.AddUnit(enemy, TestMaps.Harvester, new(7, 3));
        near.AutoHarvest = false;
        var far = world.AddUnit(enemy, TestMaps.Harvester, new(12, 3));
        far.AutoHarvest = false;
        world.Run(200);
        Assert.Equal(powered, near.Health == 0);
        Assert.Equal(far.Type.MaxHealth, far.Health);
    }

    /// <summary>From a bare yard to a base with income and an army, twice the same way.</summary>
    [Fact]
    public void TheComputerBuildsABaseFromAYard()
    {
        ulong Play()
        {
            var full = Emperor.Game.Scenario.Create();
            var world = new World(full.Map.Copy());
            var player = world.AddPlayer(5000);
            var enemy = world.AddPlayer();
            world.AddBuilding(player, Emperor.Game.Scenario.Yard, new(14, 38));
            world.AddBuilding(enemy, Emperor.Game.Scenario.Windtrap, new(35, 5));
            var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: int.MaxValue));
            for (int i = 0; i < 8000; i++) world.Step(ai.Think(world));
            var names = world.Buildings.Where(b => b.Owner == 0).Select(b => b.Type.Name).ToList();
            foreach (string wanted in new[] { "Windtrap", "Refinery", "Barracks", "Factory", "Turret" }) Assert.Contains(wanted, names);
            Assert.False(player.LowPower);
            Assert.True(world.Units.Count(u => u.Type.Weapon != null) > 3);
            Assert.InRange(world.Units.Count(u => u.Type.IsHarvester), 3, new ComputerSettings().MaxHarvesters); // grows with the base
            return world.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
