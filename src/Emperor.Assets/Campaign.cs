namespace Emperor.Assets;

/// <summary>When the campaign goes on to its next phase, and what can be built: the original's PhaseRules.txt.</summary>
public sealed record CampaignRules(IReadOnlyDictionary<int, CampaignRules.PhaseRule> Phases, IReadOnlyList<CampaignRules.TechRule> TechLevels, IReadOnlyList<IReadOnlyList<int>> Neighbours)
{
    /// <param name="Battles">Fought before it ends.</param>
    /// <param name="Captured">Territories taken before it ends, unless there have been <paramref name="MostBattles"/>.</param>
    /// <param name="JumpPoint">Ends when an enemy's capital is taken.</param>
    /// <param name="Then">The phase of the mission that comes before the next one, -1 for none.</param>
    /// <param name="Lose">Battles without any gain after which all is lost, 0 = never.</param>
    public sealed record PhaseRule(int Battles, int Captured, int MostBattles, bool JumpPoint, int Then, int Warning, int Lose);
    public sealed record TechRule(int Level, int Phase, int Captured);

    /// <summary>The number of territories on Arrakis that have a map.</summary>
    public const int Territories = 33;
    public const int Start = 0, Heighliner = 10, HomeDefence = 11, HomeAttack = 12, End = 13, CivilAttack = 14, CivilDefence = 15;
    /// <summary>Capitals on Arrakis, in the order Atreides, Harkonnen, Ordos; by "Forced Missions.txt".</summary>
    public static int CapitalOf(House house) => house == House.Atreides ? 32 : house == House.Harkonnen ? 0 : 30;

    public static CampaignRules Load(string data)
    {
        string Text(string name) => File.ReadAllText(Path.Combine(data, "CAMPAIGN0001", name));
        return Parse(Text("PhaseRules.txt"), Text("arrakis connections.txt"));
    }

    /// <param name="connections">A line for each territory with the numbers of its neighbours, from 1.</param>
    public static CampaignRules Parse(string phases, string connections)
    {
        var rules = new Dictionary<int, PhaseRule>();
        var levels = new List<TechRule>();
        string kind = "";
        int number = 0, phase = 0;
        var values = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        void Close()
        {
            int Get(string key, int otherwise = 0) => values.GetValueOrDefault(key, otherwise);
            if (kind == "Phase") rules[number] = new(Get("Battles"), Get("Captured"), Get("MaxBattles"), Get("JumpPoint") > 0, Get("JumpToChoice1", -1), Get("Warning"), Get("Lose"));
            // A level that is reached by capturing belongs to the phase of the one before it.
            else if (kind == "Tech Level") levels.Add(new(number, phase = Get("Phase", phase), Get("Captured")));
            values.Clear();
        }
        foreach (string raw in phases.Split('\n'))
        {
            string line = raw.Split("//")[0].Trim();
            if (line.Length == 0) continue;
            int space = line.TrimEnd(']').LastIndexOf(' ');
            if (space < 0 || !int.TryParse(line.TrimEnd(']')[(space + 1)..], out int value)) continue;
            if (line[0] == '[')
            {
                Close();
                (kind, number) = (line[1..space].Trim(), value);
            }
            else values[line[..space].Trim()] = value;
        }
        Close();
        List<IReadOnlyList<int>> map = connections.Split('\n').Take(Territories).Select(l => (IReadOnlyList<int>)l.Split([',', ' ', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(n => int.TryParse(n, out int t) ? t - 1 : -1).Where(t => t is >= 0 and < Territories).ToList()).ToList();
        if (map.Count < Territories || !rules.ContainsKey(1)) throw new InvalidDataException("The rules of the campaign are incomplete.");
        // Not every connection is listed at both ends.
        return new CampaignRules(rules, levels, map.Select((n, t) => (IReadOnlyList<int>)n.Concat(Enumerable.Range(0, map.Count).Where(o => map[o].Contains(t))).Where(o => o != t).Distinct().Order().ToList()).ToList());
    }
}

/// <summary>How far somebody has come. Everything else follows from the original's files.</summary>
/// <param name="Owners">House of each territory, by code.</param>
/// <param name="Battles">In this phase.</param>
/// <param name="Captured">In this phase.</param>
/// <param name="Idle">Battles since the last gain.</param>
/// <param name="Follows">What the player left behind in a territory: number of the mission that comes up if it is attacked.</param>
/// <param name="Played">Numbers of the missions that have been played.</param>
/// <param name="Friends">Minor houses on the player's side.</param>
/// <param name="Threat">The territory that an enemy is attacking, -1 for none.</param>
/// <param name="Target">The enemy whose capital has been taken.</param>
public sealed record CampaignState(string House, Difficulty Difficulty, int Phase, IReadOnlyList<string> Owners, int Battles, int Captured, int Idle,
    IReadOnlyDictionary<int, int> Follows, IReadOnlyList<int> Played, IReadOnlyList<string> Friends, int Threat, string? Aggressor, string? Target, int Tech, int Seed, bool Lost = false, bool Won = false)
{
    public House Player => Assets.House.Find(House)!;
}

/// <summary>A mission that can be played now.</summary>
/// <param name="Territory">-1 if it is somewhere else.</param>
public sealed record MissionOffer(MissionStart Start, MissionEntry? Entry, int Territory, House Enemy);

/// <summary>
/// The campaign for Arrakis: whoever plays takes territories one by one, enemies strike back, and some missions come up in between.
/// The original's files tell the phases, the map and the missions. Who owns what at first, how enemies move and which mission comes where are our own choices.
/// </summary>
public sealed class Campaign(CampaignRules rules, IReadOnlyList<MissionEntry> missions, CampaignState state)
{
    public CampaignState State { get; private set; } = state;
    public CampaignRules Rules => rules;
    public IReadOnlyList<MissionEntry> Missions => missions;
    private const int StrikeBack = 40; // percent

    public static Campaign Begin(CampaignRules rules, IReadOnlyList<MissionEntry> missions, House house, Difficulty difficulty, int seed) =>
        new(rules, missions, new CampaignState(house.Code, difficulty, CampaignRules.Start, Divide(rules), 0, 0, 0, new Dictionary<int, int>(), [], [], -1, null, null, 1, seed));

    public static Campaign Load(string data, CampaignState state) => new(CampaignRules.Load(data), MissionEntry.ParseAll(File.ReadAllBytes(Path.Combine(data, "MISSIONS0001", "header.tok"))), state);

    /// <summary>Each territory belongs to the house whose capital is closest, by borders to cross; if that is not clear, to whoever has less.</summary>
    private static List<string> Divide(CampaignRules rules)
    {
        var steps = House.All.ToDictionary(h => h, h => Steps(rules, CampaignRules.CapitalOf(h)));
        var owners = new string[CampaignRules.Territories];
        foreach (int t in Enumerable.Range(0, owners.Length).OrderBy(t => House.All.Min(h => steps[h][t])).ThenBy(t => t))
            owners[t] = House.All.OrderBy(h => steps[h][t]).ThenBy(h => owners.Count(o => o == h.Code)).First().Code;
        return owners.ToList();
    }

    private static int[] Steps(CampaignRules rules, int from)
    {
        int[] steps = Enumerable.Repeat(1000, CampaignRules.Territories).ToArray();
        var queue = new Queue<int>([from]);
        steps[from] = 0;
        while (queue.TryDequeue(out int t))
            foreach (int n in rules.Neighbours[t])
                if (steps[n] > steps[t] + 1)
                {
                    steps[n] = steps[t] + 1;
                    queue.Enqueue(n);
                }
        return steps;
    }

    private House Me => State.Player;
    private IEnumerable<int> Owned(string code) => Enumerable.Range(0, State.Owners.Count).Where(t => State.Owners[t] == code);
    public bool IsOnMap => State is { Phase: >= 1 and <= 3, Won: false, Lost: false };
    private bool IsLastPhase => rules.Phases.TryGetValue(State.Phase, out var p) && p.JumpPoint;

    /// <summary>Always the same for the same state, so that nobody gets another mission by starting again.</summary>
    private int Draw(int salt, int below) => below <= 0 ? 0 : (int)((uint)Mix(State.Seed, State.Played.Count, State.Battles, State.Phase, salt) % (uint)below);
    private static int Mix(params int[] values)
    {
        uint h = 2166136261;
        foreach (int v in values)
            for (int i = 0; i < 32; i += 8) h = unchecked((h ^ (byte)(v >> i)) * 16777619);
        return unchecked((int)((h ^ h >> 15) * 2654435769) >> 3);
    }

    /// <summary>What can be done now. On the map: one for each territory that can be attacked, or the only one if an enemy attacks.</summary>
    public IReadOnlyList<MissionOffer> Offers()
    {
        if (State.Won || State.Lost) return [];
        if (!IsOnMap) return Specials().ToList();
        if (State.Threat >= 0)
        {
            House foe = House.Find(State.Aggressor!)!;
            MissionEntry? entry = State.Follows.TryGetValue(State.Threat, out int next) ? missions[next]
                : Pick(missions.Where(m => m.Phase == State.Phase && m.Defends && !IsFollowUp(m) && m.House == Me && m.Enemies.Contains(foe)), State.Threat);
            return [OnMap(State.Threat, foe, entry, defends: true)];
        }
        var offers = new List<MissionOffer>();
        foreach (int t in Owned(Me.Code).SelectMany(t => rules.Neighbours[t]).Distinct().Where(t => State.Owners[t] != Me.Code).Order())
        {
            House foe = House.Find(State.Owners[t])!;
            bool capital = House.All.Any(h => h != Me && CampaignRules.CapitalOf(h) == t);
            if (capital && !IsLastPhase) continue; // too strong for now
            MissionEntry? entry = capital ? missions.FirstOrDefault(m => m.Name.Contains("jump", StringComparison.OrdinalIgnoreCase) && m.Name.StartsWith(House.All.First(h => CampaignRules.CapitalOf(h) == t).Code, StringComparison.OrdinalIgnoreCase) && m.House == Me)
                : Pick(missions.Where(m => m.Phase == State.Phase && !m.Defends && m.House == Me && m.Enemies.Contains(foe)), t);
            offers.Add(OnMap(t, foe, entry, defends: false));
        }
        return offers;
    }

    private MissionEntry? Pick(IEnumerable<MissionEntry> from, int salt)
    {
        List<MissionEntry> fresh = from.Where(m => !State.Played.Contains(m.Number)).ToList();
        return fresh.Count == 0 ? null : fresh[Draw(salt, fresh.Count)];
    }

    private bool IsFollowUp(MissionEntry entry) => entry.Name.EndsWith("Fail", StringComparison.OrdinalIgnoreCase) || entry.Name.EndsWith("Win", StringComparison.OrdinalIgnoreCase) || missions.Any(m => m.Next == entry.Number);

    private MissionOffer OnMap(int territory, House foe, MissionEntry? entry, bool defends)
    {
        int Next(string code) => Math.Min(3, rules.Neighbours[territory].Count(n => State.Owners[n] == code));
        return new(new MissionStart($"T{territory + 1}", entry?.Name, Me.Code, foe.Code, true, defends, State.Tech, MinorFor(entry), [Next(Me.Code), Next(foe.Code)]), entry, territory, foe);
    }

    private List<string> MinorFor(MissionEntry? entry) =>
        (entry?.Allies ?? []).Select(a => a.Name).Concat(State.Friends.Where(f => entry?.Rivals.Any(r => r.Name == f) != true)).Distinct().Take(MinorHouse.Most).ToList();

    /// <summary>Those that do not take place on the map of territories. The Harkonnen may have to choose a side.</summary>
    private IEnumerable<MissionOffer> Specials()
    {
        int[] phases = State.Phase == CampaignRules.HomeDefence && Me == House.Harkonnen ? [CampaignRules.CivilAttack, CampaignRules.CivilDefence] : [State.Phase];
        foreach (MissionEntry entry in missions.Where(m => phases.Contains(m.Phase) && m.House == Me))
        {
            House foe = State.Target is { } t && entry.Phase >= CampaignRules.HomeAttack && entry.Phase <= CampaignRules.End ? House.Find(t)! : entry.Enemies.FirstOrDefault(e => e != Me) ?? House.All.First(h => h != Me);
            if (entry.Phase == CampaignRules.HomeAttack && !entry.Enemies.Contains(foe)) continue;
            string map = entry.Phase switch
            {
                CampaignRules.Start => Of("U1", "U3", "U2", Me),
                CampaignRules.Heighliner => Of("H1", "H3", "H2", Me),
                CampaignRules.HomeDefence => Of("D1", "V1", "D2", Me),
                CampaignRules.HomeAttack => Of("A1", "A3", "A2", foe),
                CampaignRules.CivilAttack => "C1",
                CampaignRules.CivilDefence => "V1",
                _ => "E1",
            };
            yield return new(new MissionStart(map, entry.Name, Me.Code, foe.Code, false, false, State.Tech, MinorFor(entry), []), entry, -1, foe);
        }
        static string Of(string atreides, string harkonnen, string ordos, House h) => h == House.Atreides ? atreides : h == House.Harkonnen ? harkonnen : ordos;
    }

    /// <summary>After a mission has been played.</summary>
    /// <param name="goal">Whether its own goal was reached; true if it had none.</param>
    public void Finish(MissionOffer offer, bool won, bool goal)
    {
        CampaignState s = State;
        if (!IsOnMap)
        {
            if (!won) return; // try again
            State = s with { Played = Played() };
            if (s.Phase == CampaignRules.End) State = State with { Won = true };
            else Enter(s.Phase switch { CampaignRules.Start => 1, CampaignRules.Heighliner => 2, CampaignRules.HomeAttack => CampaignRules.End, _ => 3 });
            return;
        }
        bool defended = s.Threat >= 0;
        string[] owners = s.Owners.ToArray();
        var follows = new Dictionary<int, int>(s.Follows);
        IReadOnlyList<string> friends = s.Friends;
        follows.Remove(offer.Territory);
        if (won != defended) owners[offer.Territory] = won ? Me.Code : offer.Enemy.Code;
        bool gained = won && !defended;
        if (gained && offer.Entry is { Next: >= 0 } entry && FollowUp(entry, goal) is { } next)
        {
            follows[offer.Territory] = next.Number;
            // Whoever fights for the player there has become a friend.
            friends = next.Allies.Select(a => a.Name).Concat(friends.Where(f => next.Rivals.All(r => r.Name != f))).Distinct().Take(MinorHouse.Most).ToList();
        }
        State = s with
        {
            Owners = owners, Follows = follows, Friends = friends, Played = Played(), Battles = s.Battles + 1, Captured = s.Captured + (gained ? 1 : 0), Idle = gained ? 0 : s.Idle + 1, Threat = -1, Aggressor = null,
        };
        RaiseTech();
        CampaignRules.PhaseRule phase = rules.Phases[s.Phase];
        bool capital = gained && House.All.Any(h => h != Me && CampaignRules.CapitalOf(h) == offer.Territory);
        if (!owners.Contains(Me.Code) || (phase.Lose > 0 && State.Idle >= phase.Lose)) State = State with { Lost = true };
        else if (phase.JumpPoint ? capital : State.Battles >= phase.Battles && (State.Captured >= phase.Captured || (phase.MostBattles > 0 && State.Battles >= phase.MostBattles)))
        {
            State = State with { Target = phase.JumpPoint ? offer.Enemy.Code : null };
            Enter(phase.Then >= 0 ? phase.Then : s.Phase + 1);
        }
        else MoveEnemies(afterAttack: !defended);

        IReadOnlyList<int> Played() => offer.Entry is { } e && !s.Played.Contains(e.Number) ? s.Played.Append(e.Number).ToList() : s.Played;
    }

    /// <summary>"…Fail" and "…Win" are the other outcome of a mission with otherwise the same name.</summary>
    private MissionEntry? FollowUp(MissionEntry entry, bool reached)
    {
        if (entry.Next >= missions.Count) return null;
        MissionEntry named = missions[entry.Next];
        string stem = named.Name;
        foreach (string ending in new[] { "Fail", "Win" })
            if (stem.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) stem = stem[..^ending.Length];
        MissionEntry? With(string ending) => missions.FirstOrDefault(m => m.Name.Equals(stem + ending, StringComparison.OrdinalIgnoreCase));
        return reached ? With("Win") ?? With("") ?? named : With("Fail") ?? With("") ?? named;
    }

    private void Enter(int phase)
    {
        State = State with { Phase = phase, Battles = 0, Captured = 0, Idle = 0, Threat = -1, Aggressor = null };
        RaiseTech();
    }

    private void RaiseTech()
    {
        int level = rules.TechLevels.Where(t => t.Phase == State.Phase && State.Captured >= t.Captured).Select(t => t.Level).DefaultIfEmpty(0).Max();
        State = State with { Tech = Math.Max(State.Tech, level) };
    }

    /// <summary>The other two take from each other, and sometimes attack the player; never twice in a row.</summary>
    private void MoveEnemies(bool afterAttack)
    {
        House[] others = House.All.Where(h => h != Me).ToArray();
        House attacker = others[Draw(1000, 2)], victim = others.First(h => h != attacker);
        int[] Border(House from, string to) => Enumerable.Range(0, State.Owners.Count).Where(t => State.Owners[t] == to && House.All.All(h => CampaignRules.CapitalOf(h) != t) && rules.Neighbours[t].Any(n => State.Owners[n] == from.Code)).ToArray();
        if (Border(attacker, victim.Code) is { Length: > 0 } taken)
        {
            string[] owners = State.Owners.ToArray();
            owners[taken[Draw(1001, taken.Length)]] = attacker.Code;
            State = State with { Owners = owners };
        }
        if (!afterAttack || Draw(1002, 100) >= StrikeBack) return;
        House foe = others[Draw(1003, 2)];
        int[] goals = Border(foe, Me.Code);
        if (goals.Length == 0) goals = Border(foe = others.First(h => h != foe), Me.Code);
        if (goals.Length == 0) return;
        // Where the player has left something behind there is a story to go on with.
        int[] stories = goals.Where(t => State.Follows.TryGetValue(t, out int m) && missions[m].Enemies.Contains(foe)).ToArray();
        if (stories.Length > 0) goals = stories;
        State = State with { Threat = goals[Draw(1004, goals.Length)], Aggressor = foe.Code };
    }
}
