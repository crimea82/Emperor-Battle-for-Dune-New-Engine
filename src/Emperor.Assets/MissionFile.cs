using System.Buffers.Binary;
using System.Text;
using Emperor.Sim;

namespace Emperor.Assets;

/// <summary>
/// A mission's script (.tok): lines of text in which every name is replaced by a number.
/// Two numbers, the length and the count of lines; then the lines, each ended by a zero. 80 = function or keyword, 81 = variable, 82 = object type,
/// 83 = message, 84 = label; all numbers behind these have seven bits per byte. Anything else is a plain character.
/// </summary>
public static class MissionFile
{
    private static readonly string[] Functions = (
        "ModelTick Random Multiplayer GetUnusedBasePoint GetSideBasePoint GetScriptPoint GetEntrancePoint GetExitPoint GetNeutralEntrancePoint " +
        "GetEntrancePointByIndex GetEntranceNearToPos GetEntranceFarFromPos GetSidePosition GetObjectPosition GetPlayerSide GetSecondPlayerSide " +
        "GetEnemySide GetObjectSide CreateSide GetSideCash GetSideSpice NewObject ObjectValid ObjectDestroyed ObjectNearToSide ObjectNearToSideBase " +
        "ObjectNearToObject ObjectVisibleToSide ObjectTypeVisibleToSide ObjectGetHealth ObjectMaxHealth SideVisibleToSide SideNearToSide " +
        "SideNearToSideBase SideNearToPoint SideUnitCount SideBuildingCount SideObjectCount SideAIDone EventObjectDelivered EventObjectConstructed " +
        "EventObjectTypeConstructed EventSideAttacksSide EventObjectAttacksSide EventObjectDestroyed Message GiftingMessage TimerMessage " +
        "TimerMessageRemove CarryAllDelivery Delivery StarportDelivery BuildObject ObjectChangeSide ObjectSetHealth ObjectInfect ObjectDetonate " +
        "ObjectChange ObjectToolTip SideFriendTo SideEnemyTo SideNeutralTo AddSideCash SideAIControl SideAIAggressive SideAIAggressiveTowards " +
        "SideAIBehaviourAggressive SideAIBehaviourRetreat SideAIBehaviourNormal SideAIEncounterIgnore SideAIEncounterAttack SideAIMove SideAIStop " +
        "SideAIAttackObject SideAIGuardObject SideAIExitMap SideAIEnterBuilding SideAIBehaviourDefensive SideAIHeadlessChicken SideAIShuffle " +
        "SideAttractsWorms SideRepelsWorms ForceWormStrike MissionOutcome EndGameWin EndGameLose NewCrateUnit NewCrateBomb NewCrateStealth " +
        "NewCrateCash NewCrateShroud SideChangeSide SetReinforcements SideNuke SideNukeAll RadarEnabled RadarAlert RemoveShroud ReplaceShroud " +
        "RemoveMapShroud CameraLookAtPoint CameraPanToPoint CameraScrollToPoint CameraZoomTo CameraViewFrom CameraStartRotate CameraStopRotate " +
        "CameraTrackObject CameraStopTrack CameraIsPanning CameraIsScrolling CameraIsSpinning CameraStore CameraRestore PIPCameraLookAtPoint " +
        "PIPCameraPanToPoint PIPCameraScrollToPoint PIPCameraZoomTo PIPCameraViewFrom PIPCameraStartRotate PIPCameraStopRotate PIPCameraTrackObject " +
        "PIPCameraStopTrack PIPCameraIsPanning PIPCameraIsScrolling PIPCameraIsSpinning PIPCameraStore PIPCameraRestore PIPRelease FreezeGame " +
        "UnFreezeGame DisableUI EnableUI ObjectDeploy ObjectUndeploy ObjectSell ObjectRemove NewObjectInAPC ObjectIsCarried " +
        "NewObjectOffsetOrientation GetNeutralSide GetNeutralExitPoint PlaySound Neg SetValue GetIsolatedEntrance GetHideOut " +
        "GetConvoyWayPointFunction GetValley GetIsolatedInfantryRock SetSideColor GetSideColor SetSideCash AirStrike AirStrikeDone SetThreatLevel " +
        "SetVeterancy FireSpecialWeapon SetTilePos CentreCursor BreakPoint NormalConditionLose").Split(' ');

    private const int Declaration = 162, FirstWord = 165; // int, Obj and Pos come first, but all variables hold numbers
    private static readonly string[] Words = ["if", "else", "endif", "==", "!=", ">=", "<=", ">", "<", "&&", "||", "FALSE", "TRUE", "+", "-", "="];

    private enum Kind { Word, Function, Variable, Thing, Number, Declaration }
    private readonly record struct Token(Kind Kind, string Text, int Value);

    /// <exception cref="InvalidDataException">It is not such a script, or uses something unknown.</exception>
    public static IReadOnlyList<ScriptStep> Parse(ReadOnlySpan<byte> file)
    {
        if (file.Length < 8) throw new InvalidDataException("Not a mission script.");
        List<List<Token>> lines = Lines(file[8..]);
        int at = 0;
        List<ScriptStep> steps = Block(lines, ref at, nested: false);
        return steps;
    }

    /// <summary>Numbers of all object types that a script mentions.</summary>
    public static IReadOnlySet<int> ThingsIn(IReadOnlyList<ScriptStep> steps)
    {
        var found = new SortedSet<int>();
        void In(ScriptValue v)
        {
            if (v is ScriptValue.Thing t) found.Add(t.Id);
            else if (v is ScriptValue.Call c) foreach (ScriptValue a in c.Arguments) In(a);
            else if (v is ScriptValue.Operation o) { In(o.Left); In(o.Right); }
        }
        void Steps(IReadOnlyList<ScriptStep> all)
        {
            foreach (ScriptStep s in all)
                switch (s)
                {
                    case ScriptStep.Set set: In(set.Value); break;
                    case ScriptStep.Do act: In(act.Value); break;
                    case ScriptStep.If choice: In(choice.Condition); Steps(choice.Then); Steps(choice.Else); break;
                }
        }
        Steps(steps);
        return found;
    }

    private static List<List<Token>> Lines(ReadOnlySpan<byte> data)
    {
        var lines = new List<List<Token>>();
        var line = new List<Token>();
        for (int i = 0; i < data.Length;)
        {
            byte b = data[i];
            if (b == 0)
            {
                if (line.Count > 0) lines.Add(line);
                line = new();
                i++;
                continue;
            }
            if (b == 0x81)
            {
                if (i + 1 >= data.Length) throw new InvalidDataException("The script ends in the middle of a variable.");
                line.Add(new(Kind.Variable, "", data[i + 1] & 127));
                i += 2;
            }
            else if (b is 0x80 or 0x82 or 0x83 or 0x84)
            {
                if (i + 2 >= data.Length) throw new InvalidDataException("The script ends in the middle of a name.");
                int n = (data[i + 1] & 127) | (data[i + 2] & 127) << 7;
                i += 3;
                if (b == 0x82) line.Add(new(Kind.Thing, "", n));
                else if (b != 0x80) line.Add(new(Kind.Number, "", n));
                else if (n < Functions.Length) line.Add(new(Kind.Function, Functions[n], n));
                else if (n is >= Declaration and < FirstWord) line.Add(new(Kind.Declaration, "", n));
                else if (n >= FirstWord && n - FirstWord < Words.Length)
                    line.Add(Words[n - FirstWord] switch { "TRUE" => new(Kind.Number, "", 1), "FALSE" => new(Kind.Number, "", 0), var word => new(Kind.Word, word, n) });
                else throw new InvalidDataException($"Unknown word {n} in the script.");
            }
            else if (b is >= (byte)'0' and <= (byte)'9')
            {
                long n = 0;
                for (; i < data.Length && data[i] is >= (byte)'0' and <= (byte)'9'; i++) n = Math.Min(int.MaxValue, n * 10 + data[i] - '0');
                line.Add(new(Kind.Number, "", (int)n));
            }
            else
            {
                if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r')) line.Add(new(Kind.Word, ((char)b).ToString(), b));
                i++;
            }
        }
        if (line.Count > 0) lines.Add(line);
        return lines;
    }

    private static List<ScriptStep> Block(List<List<Token>> lines, ref int at, bool nested)
    {
        var steps = new List<ScriptStep>();
        while (at < lines.Count)
        {
            List<Token> line = lines[at];
            Token first = line[0];
            if (first is { Kind: Kind.Word, Text: "else" or "endif" })
            {
                if (nested) return steps;
                at++; // one too many; the original does not mind either
                continue;
            }
            at++;
            if (first.Kind == Kind.Declaration) continue;
            int next = 0;
            if (first is { Kind: Kind.Word, Text: "if" })
            {
                next = 1;
                ScriptValue condition = Either(line, ref next);
                End(line, next);
                List<ScriptStep> then = Block(lines, ref at, nested: true), otherwise = [];
                if (at < lines.Count && lines[at][0].Text == "else")
                {
                    at++;
                    otherwise = Block(lines, ref at, nested: true);
                }
                at++; // endif
                steps.Add(new ScriptStep.If(condition, then, otherwise));
            }
            else if (first.Kind == Kind.Variable && line.Count > 1 && line[1].Text == "=")
            {
                next = 2;
                ScriptValue value = Either(line, ref next);
                End(line, next);
                steps.Add(new ScriptStep.Set(first.Value, value));
            }
            else
            {
                ScriptValue act = Either(line, ref next);
                End(line, next);
                steps.Add(new ScriptStep.Do(act));
            }
        }
        return steps;
    }

    private static void End(List<Token> line, int at)
    {
        while (at < line.Count && line[at].Text == ")") at++; // some lines have one too many
        if (at < line.Count) throw new InvalidDataException($"Cannot make sense of a line of the script, at word {at + 1}: {string.Join(' ', line.Select(t => t.Text.Length > 0 ? t.Text : t.Value.ToString()))}");
    }

    private static ScriptValue Either(List<Token> line, ref int at) => Chain(line, ref at, ["||"], (List<Token> l, ref int a) => Chain(l, ref a, ["&&"], Comparison));
    private static ScriptValue Comparison(List<Token> line, ref int at) => Chain(line, ref at, ["==", "!=", ">=", "<=", ">", "<", "="], Sum); // one script has a single = there
    private static ScriptValue Sum(List<Token> line, ref int at) => Chain(line, ref at, ["+", "-"], Single);

    private delegate ScriptValue Reader(List<Token> line, ref int at);

    private static ScriptValue Chain(List<Token> line, ref int at, string[] operators, Reader part)
    {
        ScriptValue left = part(line, ref at);
        while (at < line.Count && line[at].Kind == Kind.Word && operators.Contains(line[at].Text))
        {
            string op = line[at++].Text is "=" ? "==" : line[at - 1].Text;
            left = new ScriptValue.Operation(op, left, part(line, ref at));
        }
        return left;
    }

    private static ScriptValue Single(List<Token> line, ref int at)
    {
        if (at >= line.Count) throw new InvalidDataException("A line of the script ends too early.");
        Token t = line[at++];
        switch (t.Kind)
        {
            case Kind.Number: return new ScriptValue.Number(t.Value);
            case Kind.Variable:
                if (at + 1 < line.Count && line[at].Text == "(" && line[at + 1].Text == ")") at += 2; // a slip in some scripts
                return new ScriptValue.Variable(t.Value);
            case Kind.Thing: return new ScriptValue.Thing(t.Value);
            case Kind.Word when t.Text == "-": return new ScriptValue.Operation("-", new ScriptValue.Number(0), Single(line, ref at));
            case Kind.Word when t.Text == "(":
                ScriptValue inside = Either(line, ref at);
                if (at < line.Count && line[at].Text == ")") at++;
                return inside;
            case Kind.Function:
                var arguments = new List<ScriptValue>();
                if (at < line.Count && line[at].Text == "(")
                {
                    at++;
                    while (at < line.Count && line[at].Text != ")")
                    {
                        arguments.Add(Either(line, ref at));
                        if (at < line.Count && line[at].Text == ",") at++;
                    }
                    at++;
                }
                return new ScriptValue.Call(t.Text, arguments);
            default: throw new InvalidDataException($"Unexpected \"{t.Text}\" in the script.");
        }
    }

    // ---- What the numbers of object types mean ----

    private static readonly string[] Numbered = ["ExplosionTypes", "SpiceMoundTypes", "SplatTypes", "CrateTypes", "DebrisTypes", "BulletTypes", "BuildingTypes", "UnitTypes"];

    /// <summary>All types that the rules list, in the order in which the original counts them.</summary>
    public static IReadOnlyList<string> NamesIn(string rules)
    {
        var names = new List<string>();
        bool counts = false;
        foreach (string raw in rules.Split('\n'))
        {
            string line = raw.Split("//")[0].Trim();
            if (line.StartsWith('[')) counts = Numbered.Contains(line.Trim('[', ']', ' '), StringComparer.OrdinalIgnoreCase);
            else if (counts && line.Length > 0) names.Add(line.Split([' ', '\t', '='], 2)[0]);
        }
        return names;
    }
}

/// <summary>One entry of the original's list of missions.</summary>
/// <param name="Phase">Of the campaign, see <see cref="CampaignRules"/>.</param>
/// <param name="House">Who can get it.</param>
/// <param name="Enemies">Against whom.</param>
/// <param name="Hint">Number of the text on the map, -1 for none; the others are texts too.</param>
/// <param name="Next">Number of the mission that may follow in the same place, -1 for none.</param>
/// <param name="Allies">Minor houses that fight for the player in it.</param>
/// <param name="Rivals">Minor houses that do not.</param>
public sealed record MissionEntry(int Number, string Name, int Phase, House? House, IReadOnlyList<House> Enemies, bool Defends,
    int Hint, int Briefing, int Win, int Lose, int Next, IReadOnlyList<MinorHouse> Allies, IReadOnlyList<MinorHouse> Rivals)
{
    private const int Size = 232;
    private static readonly House[] Order = [House.Atreides, House.Ordos, House.Harkonnen];
    // The names of the fields are in the original program; which is where was found by comparing all the entries.
    private static readonly MinorHouse[] Friends = new[] { "Ix", "Tleilaxu", "Fremen", "Sardaukar", "Guild" }.Select(n => MinorHouse.Find(n)!).ToArray();

    /// <summary>Reads header.tok.</summary>
    public static IReadOnlyList<MissionEntry> ParseAll(byte[] file)
    {
        int count = file.Length < 4 ? -1 : BinaryPrimitives.ReadInt32LittleEndian(file);
        if (count < 0 || file.Length < 4 + (long)count * Size) throw new InvalidDataException("Not a list of missions.");
        var all = new List<MissionEntry>();
        for (int i = 0; i < count; i++)
        {
            byte[] e = file.AsSpan(4 + i * Size, Size).ToArray();
            int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(e.AsSpan(at));
            int end = Array.IndexOf(e, (byte)0);
            string name = Encoding.Latin1.GetString(e, 0, Math.Clamp(end, 0, 64));
            all.Add(new MissionEntry(i, name, Int(72), Order.Where((_, h) => e[76 + h] != 0).FirstOrDefault(), Order.Where((_, h) => e[86 + h] != 0).ToList(), e[97] != 0,
                Int(104), Int(108), Int(112), Int(116), Int(120),
                Friends.Where((_, m) => e[219 + m] == 1).ToList(), Friends.Where((_, m) => e[219 + m] == 255).ToList()));
        }
        return all;
    }
}
