using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class DeployTests
{
    private static readonly UnitType Vehicle = new("Vehicle", MoveClass.Vehicle, 256, MaxHealth: 200, Deploys: true);
    private static readonly BuildingType Plant = new("Plant", 2, 1, Cost: 100, BuildTicks: 20, PowerGenerated: 50);
    private static readonly BuildingType Yard = new("Yard", 3, 3, MaxHealth: 1000, Builds: new[] { Plant }, PacksInto: Vehicle);

    private static (World World, Player Player, Unit Vehicle) Setup(Cell cell)
    {
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer(1000, Yard);
        return (world, player, world.AddUnit(player, Vehicle, cell));
    }

    [Fact]
    public void AVehicleBecomesAYard()
    {
        var (world, player, vehicle) = Setup(new(5, 1));
        vehicle.Health = 100;
        world.Step(new[] { new DeployCommand(0, vehicle.Id) });
        Building yard = Assert.Single(world.Buildings);
        Assert.Equal((Yard, new Cell(4, 0), 500), (yard.Type, yard.Origin, yard.Health));
        Assert.Empty(world.Units);
        Assert.Equal(0, world.OccupantAt(new(5, 1)));
        Assert.Equal(new Transformed(vehicle, yard), Assert.Single(world.Events));

        // Orders are taken at once, but work starts when it stands.
        world.Step(new[] { new TrainCommand(0, yard.Id, 0) });
        world.Run(World.DeployTicks - 2);
        Assert.Equal((0, 1000), (yard.Progress, player.Credits));
        world.Run(20);
        Assert.Equal(Plant, yard.Ready);
    }

    [Theory]
    [InlineData(5, 3)]  // sand below
    [InlineData(0, 1)]  // edge of the map
    [InlineData(11, 1)] // a tank in the way
    public void WithoutRoomItStaysAVehicle(int x, int y)
    {
        var (world, player, vehicle) = Setup(new(x, y));
        world.AddUnit(player, TestMaps.Tank, new(12, 2));
        world.Step(new[] { new DeployCommand(0, vehicle.Id) });
        world.Run(5);
        Assert.Empty(world.Buildings);
        Assert.Equal(Activity.Idle, vehicle.Activity);
    }

    [Fact]
    public void OnlyItsOwnerCanDeployItAndOnlyIfItIsAVehicle()
    {
        var (world, player, vehicle) = Setup(new(5, 1));
        world.AddPlayer(0, Yard);
        var tank = world.AddUnit(player, TestMaps.Tank, new(9, 1));
        world.Step(new[] { new DeployCommand(1, vehicle.Id), new DeployCommand(0, tank.Id) });
        world.Run(5);
        Assert.Empty(world.Buildings);
    }

    [Fact]
    public void AMovingVehicleFinishesItsStepFirst()
    {
        var (world, _, vehicle) = Setup(new(2, 1));
        world.Step(new[] { new MoveCommand(0, vehicle.Id, new(12, 1)) });
        world.Step();
        Assert.NotNull(vehicle.NextCell);
        world.Step(new[] { new DeployCommand(0, vehicle.Id) });
        world.Run(10);
        Assert.Equal(new Cell(2, 0), Assert.Single(world.Buildings).Origin);
        Assert.All(Enumerable.Range(0, world.Map.CellCount), i => Assert.Equal(0, world.OccupantAt(world.Map.CellAt(i))));
    }

    [Fact]
    public void AYardPacksUpRefundsAndDrivesOff()
    {
        var (world, player, vehicle) = Setup(new(5, 1));
        world.Step(new[] { new DeployCommand(0, vehicle.Id) });
        Building yard = world.Buildings[0];
        world.Step(new[] { new PackCommand(0, yard.Id, new(12, 1)) }); // not while it is being set up
        Assert.Equal(0, yard.PackingLeft);
        world.Run(World.DeployTicks);
        world.Step(new[] { new TrainCommand(0, yard.Id, 0) });
        world.Run(10);
        Assert.True(player.Credits < 1000);
        yard.Health = 250;
        world.Step(new[] { new PackCommand(0, yard.Id, new(12, 1)) });
        Assert.Equal(1000, player.Credits);
        world.Step(new[] { new TrainCommand(0, yard.Id, 0) }); // too late
        world.Run(World.DeployTicks - 3);
        Assert.Single(world.Buildings);
        world.Step();
        Assert.Empty(world.Buildings);
        Unit again = Assert.Single(world.Units);
        Assert.Equal((new Cell(5, 1), 50), (again.Cell, again.Health));
        Assert.True(world.CanPlace(new BuildingType("Block", 1, 1), new(4, 0)));
        world.Run(100);
        Assert.Equal(new Cell(12, 1), again.Cell);
    }

    [Fact]
    public void AYardCanBeDestroyedWhilePacking()
    {
        var (world, player, vehicle) = Setup(new(5, 1));
        world.Step(new[] { new DeployCommand(0, vehicle.Id) });
        world.Run(World.DeployTicks);
        world.Step(new[] { new PackCommand(0, world.Buildings[0].Id, new(12, 1)) });
        world.Buildings[0].Health = 1;
        world.AddUnit(world.AddPlayer(), TestMaps.Tank, new(8, 1));
        world.Run(300);
        Assert.Empty(world.Buildings);
        Assert.DoesNotContain(world.Units, u => u.Owner == player.Id);
    }

    [Fact]
    public void TheComputerDeploysItsVehicleAndReplacesALostYard()
    {
        ulong Play()
        {
            var world = Scenario.Create();
            var old = world.Buildings.First(b => b.Owner == Scenario.Enemy && b.Type == Scenario.Yard);
            var enemyOfAi = world.Players[Scenario.Human];
            var ai = new ComputerPlayer(Scenario.Enemy, new ComputerSettings(FirstAttackTick: int.MaxValue));
            old.Health = 1;
            var raider = world.AddUnit(enemyOfAi, Scenario.Tank, new(41, 15));
            world.Step(new[] { new AttackCommand(Scenario.Human, raider.Id, old.Id) });
            for (int i = 0; i < 20000 && (world.Buildings.Contains(old) || !world.Buildings.Any(b => b.Owner == Scenario.Enemy && b.Type == Scenario.Yard)); i++) world.Step(ai.Think(world));
            Assert.DoesNotContain(old, world.Buildings);
            Assert.Single(world.Buildings, b => b.Owner == Scenario.Enemy && b.Type == Scenario.Yard);
            return world.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
