using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Emperor.Sim;

/// <summary>
/// What the person playing did, tick by tick. Together with the setup that is the whole game: the computer decides the same way again.
/// Fingerprints of the world along the way tell whether a replay is still the same game.
/// </summary>
public sealed class Recording
{
    public const int CheckInterval = 500; // ticks

    public sealed record Turn(int Tick, IReadOnlyList<Command> Commands);
    public sealed record Check(int Tick, ulong Hash);

    public List<Turn> Turns { get; init; } = new();
    public List<Check> Checks { get; init; } = new();

    /// <summary>Call before every tick, with the person's commands only.</summary>
    public void Add(World world, IReadOnlyCollection<Command> commands)
    {
        if (world.Tick % CheckInterval == 0) Checks.Add(new(world.Tick, world.StateHash()));
        if (commands.Count > 0) Turns.Add(new(world.Tick, commands.ToArray()));
    }

    /// <summary>Plays a fresh world up to a tick. False as soon as it turns out differently from what was recorded.</summary>
    /// <param name="computers">Also fresh; empty if nobody played against the person.</param>
    /// <param name="progress">Gets the tick reached, now and then.</param>
    public bool Replay(World world, IReadOnlyList<ComputerPlayer> computers, int until, Action<int>? progress = null)
    {
        int turn = 0, check = 0;
        while (true)
        {
            if (check < Checks.Count && Checks[check].Tick == world.Tick)
            {
                if (Checks[check++].Hash != world.StateHash()) return false;
                progress?.Invoke(world.Tick);
            }
            if (world.Tick >= until) return turn == Turns.Count && check == Checks.Count;
            var commands = new List<Command>();
            if (turn < Turns.Count && Turns[turn].Tick == world.Tick) commands.AddRange(Turns[turn++].Commands);
            foreach (ComputerPlayer computer in computers) commands.AddRange(computer.Think(world));
            world.Step(commands);
        }
    }

    /// <summary>For writing commands to a file: each carries the name of its kind.</summary>
    public static JsonSerializerOptions Json { get; } = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                info =>
                {
                    if (info.Type != typeof(Command)) return;
                    info.PolymorphismOptions = new JsonPolymorphismOptions { TypeDiscriminatorPropertyName = "Kind", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization };
                    foreach (Type type in typeof(Command).Assembly.GetTypes().Where(t => t.IsSealed && t.IsSubclassOf(typeof(Command))))
                        info.PolymorphismOptions.DerivedTypes.Add(new JsonDerivedType(type, type.Name));
                },
            },
        },
        Converters = { new JsonStringEnumConverter() },
    };
}
