using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class UpgradeTests
{
    private static readonly UnitType Light = TestMaps.Tank with { Name = "Light", Cost = 10, BuildTicks = 5 };
    private static readonly UnitType Heavy = TestMaps.Tank with { Name = "Heavy", Cost = 20, BuildTicks = 5, NeedsUpgrade = true, TechLevel = 4 };
    private static readonly UnitType Elite = TestMaps.Tank with { Name = "Elite", Cost = 30, BuildTicks = 5, TechLevel = 7, Requires = new[] { "Port" } };
    private static readonly BuildingType Port = new("Port", 1, 1, Cost: 50, BuildTicks: 5);
    private static readonly BuildingType Factory = new("Factory", 2, 2, Cost: 400, Produces: new[] { Light, Heavy, Elite }, Exit: new Cell(0, 2),
        UpgradeCost: 100, UpgradeTicks: 50, UpgradeTechLevel: 4);

    private static (World World, Player Player, Building Factory) Setup(int techLevel = World.MaxTechLevel, long credits = 1000)
    {
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer(credits, techLevel: techLevel);
        return (world, player, world.AddBuilding(player, Factory, new(5, 0)));
    }

    [Fact]
    public void AnUpgradeUnlocksUnitsAndIsPaidGradually()
    {
        var (world, player, factory) = Setup();
        Assert.Equal(new[] { OrderLock.None, OrderLock.Upgrade, OrderLock.Building }, Enumerable.Range(0, 3).Select(i => world.LockOn(factory, i)));
        world.Step(new[] { new TrainCommand(0, factory.Id, 1) });
        Assert.Empty(factory.Queue);
        world.Step(new[] { new UpgradeCommand(0, factory.Id, true) });
        world.Run(24);
        Assert.Equal((950, 25, false), (player.Credits, factory.UpgradeProgress, factory.Upgraded));
        world.Run(25);
        Assert.Equal((900, true, false), (player.Credits, factory.Upgraded, factory.Upgrading));
        world.Step(new[] { new TrainCommand(0, factory.Id, 1), new TrainCommand(0, factory.Id, 1) });
        world.Run(30);
        Assert.Equal(2, world.Units.Count(u => u.Type == Heavy));
        world.Step(new[] { new UpgradeCommand(0, factory.Id, true) }); // only once
        Assert.False(factory.Upgrading);
    }

    [Fact]
    public void CancellingRefundsAndSellingToo()
    {
        var (world, player, factory) = Setup();
        world.Step(new[] { new UpgradeCommand(0, factory.Id, true) });
        world.Run(20);
        world.Step(new[] { new UpgradeCommand(0, factory.Id, false) });
        Assert.Equal((1000, 0), (player.Credits, factory.UpgradeProgress));
        world.Step(new[] { new UpgradeCommand(0, factory.Id, true) });
        world.Run(20);
        world.Step(new[] { new SellCommand(0, factory.Id) });
        Assert.Equal(1000, player.Credits);
    }

    [Fact]
    public void TheTechLevelLimitsUnitsAndUpgrades()
    {
        var (world, player, factory) = Setup(techLevel: 3);
        world.AddBuilding(player, Port, new(10, 1));
        Assert.Equal(new[] { OrderLock.None, OrderLock.TechLevel, OrderLock.TechLevel }, Enumerable.Range(0, 3).Select(i => world.LockOn(factory, i)));
        world.Step(new Command[] { new UpgradeCommand(0, factory.Id, true), new TrainCommand(0, factory.Id, 2) });
        Assert.False(factory.Upgrading);
        Assert.Empty(factory.Queue);
    }

    [Fact]
    public void ARequiredBuildingUnlocksAUnitUntilItIsLost()
    {
        var (world, player, factory) = Setup();
        var port = world.AddBuilding(player, Port, new(10, 1));
        Assert.Equal(OrderLock.None, world.LockOn(factory, 2));
        world.Step(new[] { new SellCommand(0, port.Id) });
        world.Run(World.SellTicks);
        Assert.Equal(OrderLock.Building, world.LockOn(factory, 2));
    }

    [Fact]
    public void AnUpgradedYardStaysUpgradedWhenItMoves()
    {
        var vehicle = new UnitType("Vehicle", MoveClass.Vehicle, 256, Deploys: true);
        var yardType = new BuildingType("Yard", 3, 3, Builds: new[] { Port with { NeedsUpgrade = true } }, PacksInto: vehicle, UpgradeCost: 10, UpgradeTicks: 5);
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer(1000, yardType);
        var yard = world.AddBuilding(player, yardType, new(4, 0));
        world.Step(new[] { new UpgradeCommand(0, yard.Id, true) });
        world.Run(10);
        world.Step(new[] { new PackCommand(0, yard.Id, new(10, 1)) });
        world.Run(World.DeployTicks + 60);
        world.Step(new[] { new DeployCommand(0, world.Units[0].Id) });
        world.Run(2);
        Assert.Equal(OrderLock.None, world.LockOn(Assert.Single(world.Buildings), 0));
    }

    [Theory]
    [InlineData(World.MaxTechLevel, true)]
    [InlineData(3, false)]
    public void TheComputerUpgradesWhenItCanAndNeverOrdersLockedUnits(int techLevel, bool upgrades)
    {
        var (world, player, factory) = Setup(techLevel);
        world.AddBuilding(player, TestMaps.Refinery, new(9, 0));
        var ai = new ComputerPlayer(0);
        for (int i = 0; i < 600; i++)
        {
            var orders = ai.Think(world);
            Assert.All(orders.OfType<TrainCommand>(), t => Assert.Equal(OrderLock.None, world.LockOn(factory, t.Item)));
            world.Step(orders);
        }
        Assert.Equal(upgrades, factory.Upgraded);
        Assert.Equal(upgrades, world.Units.Any(u => u.Type == Heavy));
        Assert.Contains(world.Units, u => u.Type == Light);
    }
}
