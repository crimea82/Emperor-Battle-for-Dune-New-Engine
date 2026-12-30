using System.Text.Json;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class RecordingTests
{
    private static World Fresh()
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 40), 20).ToArray()));
        for (int p = 0; p < 2; p++)
        {
            Player player = world.AddPlayer(1000);
            for (int i = 0; i < 4; i++) world.AddUnit(player, TestMaps.Tank, new(5 + 28 * p, 4 + 3 * i));
        }
        return world;
    }

    /// <summary>A small battle that the first player starts.</summary>
    private static (World World, Recording Recording) Play(int ticks)
    {
        World world = Fresh();
        var computer = new ComputerPlayer(1);
        var recording = new Recording();
        for (int t = 0; t < ticks; t++)
        {
            var mine = new List<Command>();
            if (t is 10 or 700) mine.AddRange(world.Units.Where(u => u.Owner == 0).Select(u => new MoveCommand(0, u.Id, new(t == 10 ? 25 : 8, u.Cell.Y))));
            recording.Add(world, mine);
            mine.AddRange(computer.Think(world));
            world.Step(mine);
        }
        return (world, recording);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(500)] // right at a check
    [InlineData(1234)]
    public void AReplayIsTheSameGame(int ticks)
    {
        var (world, recording) = Play(ticks);
        World again = Fresh();
        Assert.True(recording.Replay(again, [new ComputerPlayer(1)], ticks));
        Assert.Equal((world.Tick, world.StateHash()), (again.Tick, again.StateHash()));
    }

    [Fact]
    public void ADifferentGameIsNoticed()
    {
        var (_, recording) = Play(1234);
        recording.Turns.RemoveAt(0);
        World other = Fresh();
        Assert.False(recording.Replay(other, [new ComputerPlayer(1)], 1234));
        Assert.Equal(Recording.CheckInterval, other.Tick); // at the first occasion
    }

    [Fact]
    public void EveryCommandSurvivesAFile()
    {
        Command[] all =
        [
            new MoveCommand(0, 1, new(2, 3)), new AttackCommand(0, 1, 2), new HarvestCommand(0, 1), new StopCommand(0, 1), new DeployCommand(0, 1), new MendCommand(0, 1, 2),
            new CarryCommand(0, 1, 2), new BoardCommand(0, 1, 2), new BuyCommand(0, 1, 2), new PutBackCommand(0, 1, 2), new SendFrigateCommand(0, 1), new ProjectCommand(0, 1, 2), new TeleportCommand(0, 1, new(2, 3)), new StrikeCommand(0, 1, new(2, 3)), new PlaceWallCommand(0, 1, new(2, 3), new(4, 5)), new SetDownCommand(0, 1, new(2, 3)), new TrainCommand(0, 1, 2), new PlaceCommand(0, 1, new(2, 3)), new PackCommand(0, 1, new(2, 3)),
            new UpgradeCommand(0, 1, true), new RepairCommand(0, 1, true), new SellCommand(0, 1), new CancelTrainCommand(0, 1, 2), new RallyCommand(0, 1, new(2, 3)), new RallyCommand(0, 1, null),
        ];
        Assert.Equal(typeof(Command).Assembly.GetTypes().Count(t => t.IsSealed && t.IsSubclassOf(typeof(Command))), all.Select(c => c.GetType()).Distinct().Count());
        var recording = new Recording { Turns = { new(7, all) }, Checks = { new(0, ulong.MaxValue) } };
        Recording read = JsonSerializer.Deserialize<Recording>(JsonSerializer.Serialize(recording, Recording.Json), Recording.Json)!;
        Assert.Equal(all, read.Turns.Single().Commands);
        Assert.Equal((7, ulong.MaxValue), (read.Turns.Single().Tick, read.Checks.Single().Hash));
    }

    [Fact]
    public void UnknownCommandsAreRefused() =>
        Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize<Command>("""{"Kind":"System.Object","Player":0}""", Recording.Json));
}
