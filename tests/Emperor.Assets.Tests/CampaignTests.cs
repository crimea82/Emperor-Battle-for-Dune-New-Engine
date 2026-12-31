using System.Text;
using Emperor.Sim;

namespace Emperor.Assets.Tests;

/// <summary>With invented scripts, lists and maps.</summary>
public class CampaignTests
{
    private static readonly Dictionary<string, int> Words = new()
    {
        ["ModelTick"] = 0, ["Random"] = 1, ["GetPlayerSide"] = 14, ["NewObject"] = 21, ["int"] = 162, ["if"] = 165, ["else"] = 166, ["endif"] = 167, ["=="] = 168, [">"] = 172, ["&&"] = 174, ["TRUE"] = 177, ["+"] = 178, ["="] = 180,
    };

    /// <summary>Words separated by spaces; v3 is a variable, #7 an object type.</summary>
    private static byte[] Script(params string[] lines)
    {
        var file = new List<byte>(new byte[8]);
        foreach (string line in lines)
        {
            foreach (string word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (Words.TryGetValue(word, out int n)) file.AddRange([0x80, (byte)(n & 127 | 128), (byte)(n >> 7 | 128)]);
                else if (word[0] == 'v') file.AddRange([0x81, (byte)(int.Parse(word[1..]) | 128)]);
                else if (word[0] == '#') file.AddRange([0x82, (byte)(int.Parse(word[1..]) & 127 | 128), (byte)(int.Parse(word[1..]) >> 7 | 128)]);
                else file.AddRange(Encoding.ASCII.GetBytes(word));
            file.Add(0);
        }
        return file.ToArray();
    }

    [Fact]
    public void NamesAreFoundByTheirKeys()
    {
        string folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "a.txt"), "Tips\nSell\t{Sell it}\n[END]\nNames\nBox\t{Big Box}\t\nEmpty\t\n[END]\n");
            File.WriteAllText(Path.Combine(folder, "b.txt"), "Names\nbox\t{Another}\nCan\t{Can}\n[END]\n");
            var names = MissionTexts.Section(folder, "Names");
            Assert.Equal(("Big Box", "Can", 2), (names["BOX"], names["Can"], names.Count));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void ReadsScripts()
    {
        var steps = MissionFile.Parse(Script("int ( v0 )", "v0 = Random ( 3 ) + 10", "if ( ( ModelTick ( ) == 5 ) && ( v0 > 2 ) )", "v1 = NewObject ( GetPlayerSide ( ) , #300 , 7 )", "else", "v1 = TRUE", "endif"));
        Assert.Equal(2, steps.Count);
        var set = Assert.IsType<ScriptStep.Set>(steps[0]);
        Assert.Equal((0, "+"), (set.Variable, ((ScriptValue.Operation)set.Value).Operator));
        var choice = Assert.IsType<ScriptStep.If>(steps[1]);
        Assert.Equal("&&", ((ScriptValue.Operation)choice.Condition).Operator);
        var made = (ScriptValue.Call)((ScriptStep.Set)choice.Then.Single()).Value;
        Assert.Equal(("NewObject", 3), (made.Function, made.Arguments.Count));
        Assert.Equal(new ScriptValue.Number(1), ((ScriptStep.Set)choice.Else.Single()).Value);
        Assert.Equal([300], MissionFile.ThingsIn(steps));
    }

    [Theory]
    [InlineData("v0 = ( ")]
    [InlineData("v0 = #1 #2")]
    [InlineData("if")]
    [InlineData("v0 #1")]
    [InlineData("v0 = +")]
    public void RefusesNonsense(string line) => Assert.Throws<InvalidDataException>(() => MissionFile.Parse(Script(line)));

    [Fact]
    public void RefusesFilesThatEndTooEarly()
    {
        Assert.Throws<InvalidDataException>(() => MissionFile.Parse(new byte[3]));
        Assert.Throws<InvalidDataException>(() => MissionFile.Parse([.. new byte[8], 0x80, 0x81]));
        Assert.Throws<InvalidDataException>(() => MissionEntry.ParseAll([9, 0, 0, 0, 1, 2]));
    }

    [Fact]
    public void NumbersTypesInTheOrderOfTheRules() =>
        Assert.Equal(["Bang", "Shell", "Yard", "Tank"], MissionFile.NamesIn("[ExplosionTypes]\nBang\n[BulletTypes]\nShell // comment\n[BuildingTypes]\nYard\n[UnitTypes]\nTank\n[Tank]\nSpeed = 3\n").Where(n => n.Length > 0));

    [Fact]
    public void CleansTexts()
    {
        Assert.Equal("Attack now!", MissionTexts.Clean("\"{Mentat : Attack  now!}\""));
        Assert.Equal("Guide: Follow me.", MissionTexts.Clean("{Guide : Follow me.}"));
        Assert.Null(MissionTexts.Of(["", "x"], 0));
        Assert.Null(MissionTexts.Of(["", "x"], 9));
    }

    [Fact]
    public void FindsTheVoicesOfTexts()
    {
        VoiceTable table = VoiceTable.Parse("Debriefing\t\r\nWon\tKK-D002E\r\nWon \tKK-D004E\r\nBoth\tKK-D006E\r\n[END]\t\r\n\r\nMIssionMessages\r\n; nothing\r\nBoth\tKK-G001\r\nSilent\r\n[END]\r\n");
        Assert.Equal(["KK-D002", "KK-D004"], table.Of("debriefing", "WON"));
        Assert.Equal(["KK-G001"], table.Of("MissionMessages", "Both"));
        Assert.Equal(["KK-D002", "KK-D004"], table.Of("MiniBriefing", "Won")); // under another heading
        Assert.Empty(table.Of("MissionMessages", "Silent"));
        Assert.Empty(table.Of("Nowhere", "Nobody"));
    }

    [Fact]
    public void NumbersVoicesLikeTheTexts()
    {
        string folder = Directory.CreateTempSubdirectory("emperor-texts").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "a.txt"), "MissionMessages\nOne\t{Mentat : First.}\n;Gone\t{No.}\nTwo\t{Second.}\n[END]\nBriefing\nGo\t{Go.}\n[END]\n");
            File.WriteAllText(Path.Combine(folder, "b.txt"), "MissionMessages\nThree\t{Third.}\n[END]\n");
            string voices = Path.Combine(folder, "sounds.lst");
            File.WriteAllText(voices, "MissionMessages\nThree\tX-3E\nOne\tX-1E\n[END]\nBriefing\nGo\tX-7E\nGo\tX-8E\n[END]\n");
            MissionTexts texts = MissionTexts.Load(folder, voices);
            Assert.Equal(["First.", "Second.", "Third."], texts.Messages);
            Assert.Equal(["X-1"], texts.SpokenMessage(0));
            Assert.Empty(texts.SpokenMessage(1));
            Assert.Equal(["X-3"], texts.SpokenMessage(2));
            Assert.Equal(["X-7", "X-8"], texts.SpokenBriefing(0));
            Assert.Empty(texts.SpokenMessage(-1));
            Assert.Empty(texts.SpokenDebriefing(0));
            Assert.Empty(MissionTexts.Load(folder).SpokenMessage(0));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // ---- The campaign ----

    private const string Phases = """
        [Phase 1] // comment
        Battles 2
        Captured 1
        MaxBattles 3
        JumpToChoice1 10
        [Phase 2]
        Battles 2
        Captured 1
        MaxBattles 2
        JumpToChoice1 11
        [Phase 3]
        JumpPoint 1
        JumpToChoice1 12
        Warning 3
        Lose 5
        [Tech Level 1]
        Phase 1
        [Tech Level 2]
        Captured 1
        [Tech Level 3]
        Phase 2
        """;

    /// <summary>All territories in a row, each next to the following one: 1 Harkonnen's capital, 31 the Ordos', 33 the Atreides'.</summary>
    private static CampaignRules Rules => CampaignRules.Parse(Phases, string.Join('\n', Enumerable.Range(1, CampaignRules.Territories).Select(t => t == 33 ? "15" : $"{t + 1}")));

    private static MissionEntry Entry(int number, string name, int phase, House house, House enemy, bool defends = false, int next = -1, string? ally = null) =>
        new(number, name, phase, house, [enemy], defends, -1, -1, -1, -1, next, ally == null ? [] : [MinorHouse.Find(ally)!], []);

    private static readonly House At = House.Atreides, Hk = House.Harkonnen, Or = House.Ordos;
    private static readonly MissionEntry[] Missions =
    [
        Entry(0, "Landing", CampaignRules.Start, At, Hk),
        Entry(1, "Guide", 1, At, Hk, next: 3, ally: "Fremen"),
        Entry(2, "Smugglers", 1, At, Or, next: 3),
        Entry(3, "Return", 1, At, Hk, defends: true, ally: "Fremen"),
        Entry(4, "ReturnFail", 1, At, Hk, defends: true),
        Entry(5, "Flight", CampaignRules.Heighliner, At, Hk),
        Entry(6, "Duke", CampaignRules.HomeDefence, At, Hk),
        Entry(7, "HKjump_test", 20, At, Hk),
        Entry(8, "Capital", CampaignRules.HomeAttack, At, Hk),
        Entry(9, "Capital2", CampaignRules.HomeAttack, At, Or),
        Entry(10, "Worm", CampaignRules.End, At, Hk),
    ];

    private static Campaign Begin(int seed = 1) => Campaign.Begin(Rules, Missions, At, Difficulty.Normal, seed);

    private static Campaign Landed(int seed = 1)
    {
        Campaign c = Begin(seed);
        c.Finish(c.Offers().Single(), true, true);
        return c;
    }

    [Fact]
    public void ReadsPhasesAndTheMap()
    {
        Assert.Equal((2, 1, 3, 10), (Rules.Phases[1].Battles, Rules.Phases[1].Captured, Rules.Phases[1].MostBattles, Rules.Phases[1].Then));
        Assert.Equal((true, 3, 5), (Rules.Phases[3].JumpPoint, Rules.Phases[3].Warning, Rules.Phases[3].Lose));
        Assert.Equal([new(1, 1, 0), new(2, 1, 1), new CampaignRules.TechRule(3, 2, 0)], Rules.TechLevels);
        Assert.Equal([3, 5], Rules.Neighbours[4]); // both ways, though listed once
        Assert.Throws<InvalidDataException>(() => CampaignRules.Parse("", ""));
    }

    [Fact]
    public void EverybodyBeginsAroundTheirCapital()
    {
        CampaignState s = Begin().State;
        Assert.All(House.All, h => Assert.Equal(h.Code, s.Owners[CampaignRules.CapitalOf(h)]));
        Assert.All(House.All, h => Assert.InRange(s.Owners.Count(o => o == h.Code), 5, 17));
    }

    [Fact]
    public void AfterTheLandingTerritoriesAtTheBorderCanBeAttacked()
    {
        Campaign c = Begin();
        MissionOffer landing = c.Offers().Single();
        Assert.Equal(("U1", false), (landing.Start.Map, landing.Start.IsBattle));
        c.Finish(landing, false, false);
        Assert.Equal(CampaignRules.Start, c.State.Phase); // once more
        c.Finish(landing, true, true);
        Assert.Equal(1, c.State.Phase);
        Assert.NotEmpty(c.Offers());
        Assert.All(c.Offers(), o =>
        {
            Assert.NotEqual("AT", c.State.Owners[o.Territory]);
            Assert.Contains(c.Rules.Neighbours[o.Territory], n => c.State.Owners[n] == "AT");
            Assert.Equal($"T{o.Territory + 1}", o.Start.Map);
        });
        Assert.Equal(c.Offers().Select(o => o.Entry), c.Offers().Select(o => o.Entry)); // looking twice changes nothing
    }

    [Theory]
    [InlineData(true, 3, true)]
    [InlineData(false, 4, false)]
    public void TheGoalOfAMissionDecidesWhatFollowsThere(bool goal, int next, bool friends)
    {
        Campaign c = Landed();
        MissionOffer offer = c.Offers().First(o => o.Entry != null);
        c.Finish(offer, true, goal);
        Assert.Equal("AT", c.State.Owners[offer.Territory]);
        Assert.Equal(next, c.State.Follows[offer.Territory]);
        Assert.Equal(friends, c.State.Friends.Contains("Fremen"));
        Assert.Equal(2, c.State.Tech);
    }

    [Fact]
    public void ALostBattleChangesNothingOnTheMapButCounts()
    {
        Campaign c = Landed();
        MissionOffer offer = c.Offers()[0];
        c.Finish(offer, false, false);
        Assert.NotEqual("AT", c.State.Owners[offer.Territory]);
        Assert.Equal((1, 0, 1, 1), (c.State.Battles, c.State.Captured, c.State.Idle, c.State.Tech));
    }

    [Fact]
    public void EnemiesStrikeBackNowAndThen()
    {
        int struck = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            Campaign c = Landed(seed);
            c.Finish(c.Offers()[0], true, true);
            if (c.State.Threat < 0) continue;
            struck++;
            MissionOffer offer = c.Offers().Single();
            Assert.True(offer.Start.Defends);
            Assert.Equal("AT", c.State.Owners[offer.Territory]);
            string aggressor = c.State.Aggressor!;
            c.Finish(offer, false, false);
            Assert.Equal(-1, c.State.Threat);
            Assert.Equal(aggressor, c.State.Owners[offer.Territory]);
        }
        Assert.InRange(struck, 5, 30);
    }

    [Fact]
    public void ItCanBeWonFromBeginningToEnd()
    {
        foreach (int seed in Enumerable.Range(0, 20))
        {
            Campaign c = Begin(seed);
            var phases = new List<int>();
            for (int i = 0; i < 200 && !c.State.Won; i++)
            {
                if (phases.LastOrDefault(-1) != c.State.Phase) phases.Add(c.State.Phase);
                IReadOnlyList<MissionOffer> offers = c.Offers();
                Assert.False(c.State.Lost);
                Assert.NotEmpty(offers);
                c.Finish(offers.MinBy(o => House.All.Where(h => h != At).Min(h => Math.Abs(o.Territory - CampaignRules.CapitalOf(h))))!, true, true);
            }
            Assert.True(c.State.Won);
            Assert.Equal([0, 1, 10, 2, 11, 3, 12, 13], phases);
            Assert.Empty(c.Offers());
        }
    }

    [Fact]
    public void WithoutAnyGainInTheLastPhaseItIsLost()
    {
        Campaign c = Landed();
        for (int i = 0; i < 100 && c.State.Phase != 3; i++) c.Finish(c.Offers()[0], true, true);
        for (int i = 0; i < 5; i++)
        {
            Assert.False(c.State.Lost);
            MissionOffer offer = c.Offers()[0];
            c.Finish(offer, offer.Start.Defends, true);
        }
        Assert.True(c.State.Lost);
    }
}
