using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class RepairAndSellTests
{
    private static readonly BuildingType Plant = new("Plant", 2, 2, MaxHealth: 1000, Cost: 501, BuildTicks: 20, PowerGenerated: 50);
    private static readonly BuildingType Factory = new("Factory", 2, 2, MaxHealth: 1000, Cost: 400,
        Produces: new[] { TestMaps.Tank with { Cost = 100, BuildTicks = 50 } }, Exit: new Cell(0, 2));
    private static readonly BuildingType Gun = new("Gun", 1, 1, MaxHealth: 500, Cost: 200, Weapon: TestMaps.Cannon);

    private static (World World, Player Player, Building Building) Setup(BuildingType type, long credits = 1000)
    {
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer(credits);
        return (world, player, world.AddBuilding(player, type, new(5, 1)));
    }

    [Fact]
    public void RepairingHealsInStepsAndCostsHalfThePrice()
    {
        var (world, player, plant) = Setup(Plant);
        plant.Health = 1;
        int quote = World.RepairCost(plant);
        world.Step(new[] { new RepairCommand(0, plant.Id, true) });
        Assert.Equal(13, plant.Health);
        world.Run(10);
        Assert.Equal(25, plant.Health);
        world.Run(1000);
        Assert.Equal((1000, false), (plant.Health, plant.Repairing));
        Assert.Equal(250, quote);
        Assert.Equal(1000 - quote, player.Credits);
    }

    [Fact]
    public void RepairingCanBeStoppedAndWaitsForMoney()
    {
        var (world, player, plant) = Setup(Plant, credits: 10);
        plant.Health = 100;
        world.Step(new[] { new RepairCommand(0, plant.Id, true) });
        world.Run(500);
        int reached = plant.Health;
        Assert.InRange(reached, 101, 200);
        Assert.InRange(player.Credits, 0, 3);
        Assert.True(plant.Repairing);
        player.Credits = 1000;
        world.Run(20);
        Assert.True(plant.Health > reached);
        world.Step(new[] { new RepairCommand(0, plant.Id, false) });
        reached = plant.Health;
        world.Run(50);
        Assert.Equal(reached, plant.Health);
    }

    [Fact]
    public void AnUndamagedBuildingIsNotRepaired()
    {
        var (world, player, plant) = Setup(Plant);
        world.Step(new[] { new RepairCommand(0, plant.Id, true) });
        Assert.False(plant.Repairing);
        Assert.Equal(1000, player.Credits);
    }

    [Fact]
    public void SellingFreesTheGroundAndPaysByHealth()
    {
        var (world, player, plant) = Setup(Plant);
        plant.Health = 500;
        world.Step(new[] { new SellCommand(0, plant.Id) });
        world.Run(World.SellTicks - 2);
        Assert.Single(world.Buildings);
        Assert.Equal((1000, 50), (player.Credits, player.PowerGenerated));
        world.Step();
        Assert.Empty(world.Buildings);
        Assert.Equal((1125, 0), (player.Credits, player.PowerGenerated));
        Assert.Equal(new Sold(plant, 125), Assert.Single(world.Events));
        Assert.True(world.CanPlace(Plant, new(5, 1)));
    }

    [Fact]
    public void ASoldFactoryRefundsItsProductionAndTakesNoOrders()
    {
        var (world, player, factory) = Setup(Factory);
        world.Step(new[] { new TrainCommand(0, factory.Id, 0) });
        world.Run(20);
        Assert.True(player.Credits < 1000);
        world.Step(new Command[] { new SellCommand(0, factory.Id), new TrainCommand(0, factory.Id, 0), new RepairCommand(0, factory.Id, true) });
        Assert.Equal(1000, player.Credits);
        Assert.Empty(factory.Queue);
        world.Step(new[] { new SellCommand(0, factory.Id) }); // a second order does not start it again
        world.Run(World.SellTicks);
        Assert.Equal(1200, player.Credits);
        Assert.Empty(world.Units);
    }

    [Fact]
    public void WhatIsDestroyedWhileBeingSoldBringsNothing()
    {
        var (world, player, plant) = Setup(Plant);
        plant.Health = 1;
        world.AddUnit(world.AddPlayer(), TestMaps.Tank, new(8, 1));
        world.Step(new[] { new SellCommand(0, plant.Id) });
        world.Run(World.SellTicks);
        Assert.Empty(world.Buildings);
        Assert.Equal(1000, player.Credits);
    }

    [Fact]
    public void ASoldTurretStopsShooting()
    {
        var (world, _, gun) = Setup(Gun);
        var target = world.AddUnit(world.AddPlayer(), TestMaps.Harvester with { MaxHealth = 5000 }, new(7, 1));
        world.Run(30);
        int health = target.Health;
        Assert.True(health < 5000);
        world.Step(new[] { new SellCommand(0, gun.Id) });
        health = target.Health;
        world.Run(World.SellTicks + 10);
        Assert.Equal(health, target.Health);
    }

    [Fact]
    public void OnlyTheOwnerMayRepairOrSell()
    {
        var (world, _, plant) = Setup(Plant);
        world.AddPlayer();
        plant.Health = 500;
        world.Step(new Command[] { new RepairCommand(1, plant.Id, true), new SellCommand(1, plant.Id) });
        Assert.Equal((false, 0), (plant.Repairing, plant.SellingLeft));
    }

    [Fact]
    public void TheComputerRepairsWithSpareMoneyOnly()
    {
        var (world, player, plant) = Setup(Plant);
        var ai = new ComputerPlayer(0);
        plant.Health = 400;
        for (int i = 0; i < 30; i++) world.Step(ai.Think(world));
        Assert.True(plant.Repairing);
        world.Step(new[] { new RepairCommand(0, plant.Id, false) });
        player.Credits = 100;
        for (int i = 0; i < 60; i++) world.Step(ai.Think(world));
        Assert.False(plant.Repairing);
    }
}
