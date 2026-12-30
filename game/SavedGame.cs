using System.Text.Json;
using Emperor.Assets;
using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <param name="Team">0 for the player's allies.</param>
/// <param name="Minor">Names of the minor houses on its side.</param>
public sealed record Rival(string House, int Team, IReadOnlyList<string> Minor);

/// <summary>Everything that is chosen before a game begins. The same setup always gives the same world.</summary>
/// <param name="Map">Id of an original map such as "M8", or <see cref="Main.BuiltIn"/>.</param>
/// <param name="Others">Everybody else; the player is in team 0.</param>
/// <param name="Minor">The player's minor houses.</param>
/// <param name="Seed">For the sandworms.</param>
/// <param name="Mission">Of the campaign; then it decides about everything but difficulty, sight and seed.</param>
/// <param name="Opponent">Whether the computer plays; it does not in most self-tests.</param>
public sealed record GameSetup(string Map, bool FullBase, int TechLevel, string House, IReadOnlyList<Rival> Others, Difficulty Difficulty, Sight Sight, bool Worms, ulong Seed, IReadOnlyList<string> Minor, bool Opponent = true, MissionStart? Mission = null)
{
    /// <param name="Match">Null on the built-in map.</param>
    public sealed record Game(World World, IReadOnlyList<ComputerPlayer> Computers, OriginalSkirmish? Match);

    /// <summary>Does not touch the scene, so it can run beside it.</summary>
    public Game Create()
    {
        if (Map == Main.BuiltIn) return new(Scenario.Create(), [new ComputerPlayer(Scenario.Enemy)], null);
        if (Mission != null)
        {
            OriginalSkirmish mission = OriginalMission.Create(Main.GameData, Mission, Difficulty, Seed);
            mission.World.SetSight(mission.World.Players[Scenario.Human], Sight);
            mission.World.SetSight(mission.World.Players[Scenario.Enemy], Sight, OriginalSkirmish.ComputerSeesAllFrom);
            return new(mission.World, OriginalMission.Computers(Mission), mission);
        }
        House Side(string name) => Assets.House.Find(name) ?? throw new InvalidDataException($"There is no house {name}.");
        List<MinorHouse> Minors(IReadOnlyList<string> names) => names.Select(n => MinorHouse.Find(n) ?? throw new InvalidDataException($"There is no minor house {n}.")).ToList();
        var match = OriginalSkirmish.Create(Main.GameData, Map, Others.Select(o => new Seat(Side(o.House), o.Team, Minors(o.Minor))).Prepend(new Seat(Side(House), 0, Minors(Minor))).ToList(), FullBase, TechLevel, Difficulty);
        match.World.SetSight(match.World.Players[Scenario.Human], Sight);
        foreach (Player p in match.World.Players.Skip(1)) match.World.SetSight(p, Sight, OriginalSkirmish.ComputerSeesAllFrom);
        if (Worms && match.Worms is { } rules) match.World.SetWorms(rules, Seed);
        return new(match.World, match.World.Players.Skip(1).Select(p => new ComputerPlayer(p.Id, OriginalSkirmish.Computer)).ToList(), match);
    }
}

/// <param name="Hash">Fingerprint of the world at that tick.</param>
/// <param name="Campaign">How it stood before the mission that is being played.</param>
/// <param name="View">Where the camera was: x, z and distance.</param>
public sealed record SavedGame(int Format, GameSetup Setup, int Tick, ulong Hash, float[] View, Recording Recording, CampaignState? Campaign = null)
{
    public const int CurrentFormat = 4;
    public const string Quick = "Quick save";
    /// <summary>Another one for the self-test, which must not touch the player's.</summary>
    public static string Folder { get; set; } = ProjectSettings.GlobalizePath("user://saves");

    private static string PathOf(string name) => Path.Combine(Folder, name + ".json");

    /// <summary>Names of the saved games, newest first.</summary>
    public static IReadOnlyList<string> Names => !Directory.Exists(Folder) ? [] :
        new DirectoryInfo(Folder).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Select(f => Path.GetFileNameWithoutExtension(f.Name)).ToList();

    public void Write(string name)
    {
        Directory.CreateDirectory(Folder);
        // Only a complete file takes the place of an older one.
        string half = PathOf(name) + ".part";
        File.WriteAllText(half, JsonSerializer.Serialize(this, Recording.Json));
        File.Move(half, PathOf(name), overwrite: true);
    }

    /// <exception cref="InvalidDataException">It is not a saved game that this version understands.</exception>
    public static SavedGame Read(string name)
    {
        try
        {
            SavedGame? game = JsonSerializer.Deserialize<SavedGame>(File.ReadAllText(PathOf(name)), Recording.Json);
            if (game is not { Format: CurrentFormat, Setup: not null, Recording: not null, View.Length: 3, Tick: >= 0 }) throw new InvalidDataException("It has another format.");
            return game;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException(e.Message, e);
        }
    }

    /// <summary>Plays it again up to where it was saved.</summary>
    /// <param name="progress">From 0 to 1.</param>
    /// <exception cref="InvalidDataException">It turned out differently: the rules or the engine have changed since.</exception>
    public GameSetup.Game Replay(Action<float> progress)
    {
        GameSetup.Game game = Setup.Create();
        if (!Recording.Replay(game.World, Setup.Opponent ? game.Computers : [], Tick, t => progress(t / (float)Math.Max(1, Tick))) || game.World.StateHash() != Hash)
            throw new InvalidDataException("It was made by another version of the game.");
        return game;
    }
}
