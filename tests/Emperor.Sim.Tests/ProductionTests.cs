using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class ProductionTests
{
    private static readonly UnitType Trooper = TestMaps.Infantry with { Name = "Trooper", Cost = 100, BuildTicks = 30 };
    private static readonly UnitType Buggy = TestMaps.Tank with { Name = "Buggy", Cost = 70, BuildTicks = 40 };
    private static readonly UnitType NewHarvester = TestMaps.Harvester with { Cost = 50, BuildTicks = 10 };
    private static readonly BuildingType Factory =
        new("Factory", 2, 2, Produces: new[] { Trooper, Buggy, NewHarvester }, Exit: new Cell(0, 2));

    private static (World World, Player Player, Building Factory) Setup(long credits)
    {
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer(credits);
        return (world, player, world.AddBuilding(player, Factory, new(1, 1)));
    }

    [Fact]
    public void BuildsInOrderForTheExactPrice()
    {
        var (world, player, factory) = Setup(1000);
        world.Step(new[] { new TrainCommand(0, factory.Id, 0), new TrainCommand(0, factory.Id, 1) });
        world.Run(28);
        Assert.Empty(world.Units);
        world.Step(); // tick 30
        Assert.Equal(new[] { Trooper }, world.Units.Select(u => u.Type));
        Assert.Equal(900, player.Credits);
        world.Run(40);
        Assert.Equal(new[] { Trooper, Buggy }, world.Units.Select(u => u.Type));
        Assert.Equal(830, player.Credits);
        Assert.Empty(factory.Queue);
        WorldTests.AssertOneUnitPerTile(world);
    }

    [Fact]
    public void WaitsForMoneyAndNeverGoesNegative()
    {
        var (world, player, factory) = Setup(60);
        world.Step(new[] { new TrainCommand(0, factory.Id, 0) });
        for (int i = 0; i < 200; i++)
        {
            world.Step();
            Assert.True(player.Credits >= 0);
        }
        Assert.Empty(world.Units);
        Assert.Equal(60, player.Credits + factory.Paid);
        player.Credits += 40;
        world.Run(30);
        Assert.Single(world.Units);
        Assert.Equal(0, player.Credits);
    }

    [Fact]
    public void CancellingRefundsWhatWasPaid()
    {
        var (world, player, factory) = Setup(1000);
        world.Step(new[] { new TrainCommand(0, factory.Id, 0), new TrainCommand(0, factory.Id, 1), new TrainCommand(0, factory.Id, 0) });
        world.Run(10);
        world.Step(new[] { new CancelTrainCommand(0, factory.Id, 0) }); // the last one, not the one in progress
        Assert.Equal(new[] { 0, 1 }, factory.Queue);
        Assert.True(player.Credits < 1000);
        world.Step(new Command[] { new CancelTrainCommand(0, factory.Id, 0), new CancelTrainCommand(0, factory.Id, 1), new CancelTrainCommand(0, factory.Id, 1) });
        Assert.Empty(factory.Queue);
        Assert.Equal(1000, player.Credits);
        world.Run(100);
        Assert.Empty(world.Units);
    }

    [Fact]
    public void BadOrdersAreIgnoredAndTheQueueIsLimited()
    {
        var (world, player, factory) = Setup(0);
        world.AddPlayer(1000);
        world.Step(new Command[] { new TrainCommand(1, factory.Id, 0), new TrainCommand(0, factory.Id, -1), new TrainCommand(0, factory.Id, 3),
            new TrainCommand(0, 999, 0), new RallyCommand(0, factory.Id, new(-1, 0)), new CancelTrainCommand(0, factory.Id, 7) });
        Assert.Empty(factory.Queue);
        Assert.Null(factory.Rally);
        world.Step(Enumerable.Repeat(new TrainCommand(0, factory.Id, 0), 25));
        Assert.Equal(World.MaxQueue, factory.Queue.Count);
    }

    [Fact]
    public void NewUnitsGoToTheRallyPointAndHarvestersGoToWork()
    {
        var (world, player, factory) = Setup(1000);
        world.AddBuilding(player, TestMaps.Refinery, new(6, 0));
        world.Step(new Command[] { new RallyCommand(0, factory.Id, new(0, 9)), new TrainCommand(0, factory.Id, 1), new TrainCommand(0, factory.Id, 2) });
        world.Run(6000);
        Assert.Equal(new Cell(0, 9), world.Units[0].Cell);
        Assert.Equal(1000 - 70 - 50 + 900, player.Credits);
    }

    [Fact]
    public void ABlockedExitDelaysDeliveryWithoutLosingTheUnit()
    {
        // The factory's exit opens into a sealed pocket of three tiles.
        var world = new World(TestMaps.Parse("##XXX", "##XXX", "###XX", "XXXXX", "....."));
        var player = world.AddPlayer(1000);
        var factory = world.AddBuilding(player, Factory, new(0, 0));
        world.Step(Enumerable.Repeat(new TrainCommand(0, factory.Id, 0), 4));
        world.Run(300);
        Assert.Equal(3, world.Units.Count);
        Assert.Equal(new[] { 0 }, factory.Queue);
        Assert.Equal(600, player.Credits);
        WorldTests.AssertOneUnitPerTile(world);
    }

    [Fact]
    public void ExitsCannotBeBuiltOver()
    {
        var (world, _, _) = Setup(0);
        Assert.False(world.CanPlace(Factory with { Exit = new(0, -1) }, new(1, 3))); // on sand, and over the exit
        Assert.False(world.CanPlace(new BuildingType("Block", 1, 1), new(1, 3)));
        Assert.True(world.CanPlace(new BuildingType("Block", 1, 1), new(2, 3)));
    }

    [Fact]
    public void ProductionReplaysIdentically()
    {
        ulong[] Play()
        {
            var (world, player, factory) = Setup(3000);
            world.AddBuilding(player, TestMaps.Refinery, new(6, 0));
            var random = new Random(5);
            var hashes = new ulong[2000];
            for (int i = 0; i < hashes.Length; i++)
            {
                Command? order = random.Next(60) switch
                {
                    0 => new TrainCommand(0, factory.Id, random.Next(3)),
                    1 => new CancelTrainCommand(0, factory.Id, random.Next(3)),
                    2 => new RallyCommand(0, factory.Id, new(random.Next(16), random.Next(10))),
                    _ => null,
                };
                world.Step(order == null ? null : new[] { order });
                WorldTests.AssertOneUnitPerTile(world);
                hashes[i] = world.StateHash();
            }
            Assert.True(world.Units.Count > 5);
            return hashes;
        }
        Assert.Equal(Play(), Play());
    }
}
