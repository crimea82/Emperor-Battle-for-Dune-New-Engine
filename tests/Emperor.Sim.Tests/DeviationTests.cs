using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class DeviationTests
{
    private const int Ticks = 100;
    private static readonly Weapon Gas = new("Gas", 10, 6 * World.CellSize, 1000, DeviateTicks: Ticks);
    private static readonly UnitType Deviator = new("Deviator", MoveClass.Vehicle, 100, MaxHealth: 1000, Weapon: Gas);
    private static readonly Weapon Gun = new("Gun", 1, 6 * World.CellSize, 10);
    private static readonly UnitType Tank = new("Tank", MoveClass.Vehicle, 100, MaxHealth: 1000, Weapon: Gun);

    private static World Field()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 30), 9).ToArray()));
        world.AddPlayer(yard: new BuildingType("Yard", 3, 3));
        world.AddPlayer(yard: new BuildingType("Yard", 3, 3));
        return world;
    }

    private static Unit Add(World world, int player, UnitType type, int x, int y = 4) => world.AddUnit(world.Players[player], type, new(x, y));

    [Fact]
    public void TurnsAUnitForAWhile()
    {
        var world = Field();
        Unit deviator = Add(world, 0, Deviator, 2), tank = Add(world, 1, Tank, 6);
        world.Step(new Command[] { new AttackCommand(0, deviator.Id, tank.Id), new AttackCommand(1, tank.Id, deviator.Id) });
        Assert.Equal((0, 1, 990), (tank.Owner, tank.Home, tank.Health));
        Assert.Same(tank, Assert.Single(world.Events.OfType<ChangedSides>()).Unit);
        world.Step();
        Assert.Equal((0, 0), (tank.AttackTarget, deviator.AttackTarget)); // friends now
        world.Step(new[] { new MoveCommand(1, tank.Id, new(20, 4)) });
        Assert.Equal(Activity.Idle, tank.Activity);
        world.Step(new[] { new MoveCommand(0, tank.Id, new(6, 6)) }); // only the new master is obeyed
        Assert.Equal(Activity.Moving, tank.Activity);
        world.Run(Ticks - 4);
        Assert.Equal(0, tank.Owner);
        world.Step();
        Assert.Equal((1, false), (tank.Owner, tank.IsDeviated));
        Assert.Single(world.Events.OfType<ChangedSides>());
    }

    [Fact]
    public void OldFriendsFightIt()
    {
        var world = Field();
        Unit deviator = Add(world, 0, Deviator with { MaxHealth = 100_000 }, 2), tank = Add(world, 1, Tank, 7), friend = Add(world, 1, Tank, 9);
        world.Step(new[] { new AttackCommand(0, deviator.Id, tank.Id) });
        Assert.Equal(990, tank.Health);
        world.Run(Ticks / 2);
        Assert.True(tank.Health < 990 && friend.Health < 1000);
    }

    [Fact]
    public void SomeAreImmune()
    {
        var world = Field();
        Unit deviator = Add(world, 0, Deviator, 2), soldier = Add(world, 1, Tank with { CanBeDeviated = false }, 5);
        world.Step(new[] { new AttackCommand(0, deviator.Id, soldier.Id) });
        Assert.Equal((1, 990), (soldier.Owner, soldier.Health));
    }

    [Fact]
    public void PicksSomebodyItCanTurn()
    {
        var world = Field();
        Add(world, 1, Tank with { CanBeDeviated = false }, 4);
        Unit tank = Add(world, 1, Tank, 7);
        Add(world, 0, Deviator, 2);
        world.Run(30);
        Assert.Equal(0, tank.Owner);
    }

    [Fact]
    public void LeavesTheUnarmedAloneUnlessOrdered()
    {
        var world = Field();
        Unit unarmed = Add(world, 1, Tank with { Weapon = null }, 5), deviator = Add(world, 0, Deviator, 2);
        world.Run(50);
        Assert.Equal((1, 1000), (unarmed.Owner, unarmed.Health));
        world.Step(new[] { new AttackCommand(0, deviator.Id, unarmed.Id) });
        Assert.Equal(0, unarmed.Owner);
    }

    [Fact]
    public void LosingUnitsToGasIsNoDefeat()
    {
        var world = Field();
        Unit deviator = Add(world, 0, Deviator, 2), tank = Add(world, 1, Tank, 6);
        world.Step(new[] { new AttackCommand(0, deviator.Id, tank.Id) });
        Assert.Equal(0, tank.Owner);
        Assert.False(world.IsBeaten(1));
    }

    [Fact]
    public void OwnGasBringsAUnitBack()
    {
        var world = Field();
        Unit thief = Add(world, 0, Deviator, 2), tank = Add(world, 1, Tank with { Weapon = null }, 6), saviour = Add(world, 1, Deviator with { CanBeDeviated = false }, 10);
        world.Step(new[] { new AttackCommand(0, thief.Id, tank.Id) });
        Assert.Equal(0, tank.Owner);
        world.Step(new[] { new AttackCommand(1, saviour.Id, tank.Id) });
        Assert.Equal((1, false), (tank.Owner, tank.IsDeviated));
    }

    [Fact]
    public void AStolenVehicleCannotFoundABase()
    {
        var world = Field();
        Unit thief = Add(world, 0, Deviator, 2), vehicle = Add(world, 1, Tank with { Weapon = null, Deploys = true }, 6);
        Assert.True(world.CanDeploy(vehicle));
        world.Step(new[] { new AttackCommand(0, thief.Id, vehicle.Id) });
        world.Step(new[] { new DeployCommand(0, vehicle.Id) });
        world.Run(10);
        Assert.Empty(world.Buildings);
        world.Run(Ticks);
        Assert.True(world.CanDeploy(vehicle));
    }

    [Fact]
    public void AHarvesterGoesBackToWorkAtHome()
    {
        var world = Field();
        Unit thief = Add(world, 0, Deviator, 2), harvester = Add(world, 1, new UnitType("Harvester", MoveClass.Vehicle, 100, SpiceCapacity: 100, HarvestPerTick: 1, UnloadPerTick: 1), 6);
        world.Step(new[] { new AttackCommand(0, thief.Id, harvester.Id) });
        Assert.False(harvester.AutoHarvest);
        world.Run(Ticks + 1);
        Assert.True(harvester.Owner == 1 && harvester.AutoHarvest);
    }
}
