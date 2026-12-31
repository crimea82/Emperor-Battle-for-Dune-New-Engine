namespace Emperor.Sim;

/// <summary>An expression in a mission's script. All values are whole numbers: truth is 1 or 0, see <see cref="World.StartMission"/> for the rest.</summary>
public abstract record ScriptValue
{
    public sealed record Number(long Value) : ScriptValue;
    public sealed record Variable(int Index) : ScriptValue;
    /// <summary>A kind of unit, building or bomb, by its number in <see cref="MissionSetup.Things"/>.</summary>
    public sealed record Thing(int Id) : ScriptValue;
    public sealed record Call(string Function, IReadOnlyList<ScriptValue> Arguments) : ScriptValue;
    public sealed record Operation(string Operator, ScriptValue Left, ScriptValue Right) : ScriptValue;
}

public abstract record ScriptStep
{
    public sealed record Set(int Variable, ScriptValue Value) : ScriptStep;
    public sealed record Do(ScriptValue Value) : ScriptStep;
    public sealed record If(ScriptValue Condition, IReadOnlyList<ScriptStep> Then, IReadOnlyList<ScriptStep> Else) : ScriptStep;
}

/// <summary>What a number in a script stands for. At most one of the three is set.</summary>
public sealed record MissionThing(string Name, UnitType? Unit = null, BuildingType? Building = null, Weapon? Bomb = null);

/// <summary>Units that arrive now and then for one side.</summary>
/// <param name="Times">How often they come.</param>
public sealed record Reserves(int Player, IReadOnlyList<UnitType> Group, int Interval, int Times);

/// <summary>Something that is on the map from the beginning.</summary>
/// <param name="Thing">A unit or a building; null for a crate.</param>
public sealed record MissionObject(int Player, Cell Cell, MissionThing? Thing, Crate? Crate = null);

/// <summary>A mission: its script runs from top to bottom in every tick.</summary>
/// <param name="Things">What the numbers of <see cref="ScriptValue.Thing"/> stand for.</param>
/// <param name="ScriptPoints">Named by number in the map, from 1; missing ones are null.</param>
/// <param name="BasePoints">Places for a base. The first ones belong to the players who are there from the beginning.</param>
/// <param name="Entrances">Where units come onto the map.</param>
/// <param name="IsBattle">Won when the second player is beaten. Otherwise the script alone decides.</param>
public sealed record MissionSetup(IReadOnlyList<ScriptStep> Script, IReadOnlyDictionary<int, MissionThing> Things,
    IReadOnlyList<Cell?> ScriptPoints, IReadOnlyList<Cell> BasePoints, IReadOnlyList<Cell> Entrances, bool IsBattle, IReadOnlyList<Reserves> Reserves, IReadOnlyList<MissionObject> Objects);

public enum MissionResult : byte { Open, Won, Lost }

/// <summary>What a script tells the person; none of it changes the game.</summary>
/// <param name="Text">Number of a message, see the setup's origin.</param>
public sealed record MissionMessage(int Text) : SimEvent;
/// <param name="Seconds">Null to hide the clock.</param>
public sealed record MissionClock(int? Seconds) : SimEvent;
public sealed record MissionAlert(Cell At) : SimEvent;
public enum CameraMove : byte { LookAt, PanTo, Track, Store, Restore, Release }
/// <param name="Inset">For the small second picture, not the whole screen.</param>
/// <param name="Target">Id of what to follow.</param>
public sealed record MissionCamera(CameraMove Move, bool Inset, Cell? At = null, int Target = 0, int Ticks = 0) : SimEvent;
/// <summary>Reserves have come onto the map.</summary>
public sealed record Arrived(int Player, Cell At) : SimEvent;
/// <summary>Lies on the ground until somebody drives over it.</summary>
public sealed record Crate(int Id, Cell Cell, int Credits, UnitType? Unit);
public sealed record CrateFound(Crate Crate, int Player) : SimEvent;

/// <summary>Runs the script of a mission. What the original's functions do is worked out from their names and from how the scripts use them.</summary>
public sealed partial class World
{
    private const int MissionVariables = 128; // as many as the original format can name
    private const int NearRange = 8 * CellSize;      // "near to", in the scripts; our own choice
    private const int NearBaseRange = 16 * CellSize; // the same for a base
    private const int ArrivalRadius = 12, BuildingRadius = 10; // tiles in which to look for room
    public const int CrateCash = 1000; // our own choice, as the scripts do not say
    private const int RevealTicks = 250; // how long a place that a script shows stays in view; our own choice

    private MissionSetup? mission;
    private readonly long[] variables = new long[MissionVariables];
    private readonly List<Crate> crates = new();
    private int usedBases;
    private int[] reservesLeft = [], reservesPercent = [];
    // What happened in the tick before, for the script to ask about.
    private readonly SortedSet<(int Attacker, int From, int To)> fights = new();
    private readonly SortedSet<int> fallen = new();
    private readonly List<(int Player, int Id, bool Delivered)> made = new(), making = new();
    private readonly List<(int Player, MissionThing Thing, int Ready)> workshop = new(); // what scripts have ordered

    /// <summary>A mission's own goal beside the battle, such as saving somebody. Null until its script says anything about it.</summary>
    public bool? MissionGoal { get; private set; }
    /// <summary>Only counts as reached once the script has said so. A mission without any such goal has nothing to miss.</summary>
    public bool ReachedGoal => MissionGoal ?? !(mission != null && Mentions(mission.Script, "MissionOutcome"));
    public MissionResult MissionResult { get; private set; }
    public bool IsMission => mission != null;
    public IReadOnlyList<Crate> Crates => crates;

    /// <summary>
    /// The player with number 0 is the person, 1 the enemy, 2 the neutral side; the script adds more.
    /// In the script a side is its player's number + 1, a position is the tile's index + 1, and 0 is nobody and nowhere.
    /// </summary>
    public void StartMission(MissionSetup setup, ulong seed)
    {
        if (players.Count != 2) throw new InvalidOperationException("A mission begins with two players.");
        mission = setup;
        chance = seed == 0 ? 1 : seed;
        AddPlayer().IsComputer = false;
        for (int p = 0; p < 2; p++)
        {
            Relate(2, p, Relation.Neutral);
            Relate(p, 2, Relation.Neutral);
        }
        usedBases = Math.Min(2, setup.BasePoints.Count);
        reservesLeft = setup.Reserves.Select(r => r.Times).ToArray();
        reservesPercent = setup.Reserves.Select(_ => 100).ToArray();
        // Buildings first, so that nobody stands in their way.
        foreach (MissionObject o in setup.Objects.OrderBy(o => o.Thing?.Building != null ? 0 : 1))
            if (o.Crate is { } crate) crates.Add(crate with { Id = nextId++, Cell = o.Cell });
            else Create(players[Math.Clamp(o.Player, 0, 2)], o.Thing, o.Cell, exact: true);
        players[1].IsComputer = setup.IsBattle;
    }

    private static bool Mentions(IReadOnlyList<ScriptStep> steps, string function) => steps.Any(s => s switch
    {
        ScriptStep.Do { Value: ScriptValue.Call call } => call.Function == function,
        ScriptStep.If choice => Mentions(choice.Then, function) || Mentions(choice.Else, function),
        _ => false,
    });

    private void RunMission()
    {
        if (mission == null) return;
        if (MissionResult == MissionResult.Open) Run(mission.Script);
        // An enemy with nothing to build with only does what the script says.
        if (!players[1].IsComputer && (buildings.Exists(b => b.Owner == 1 && b.Type.Builds != null) || units.Exists(u => u.Owner == 1 && u.Type.Name == players[1].Yard?.PacksInto?.Name))) players[1].IsComputer = true;
        fights.Clear();
        fallen.Clear();
        made.Clear();
        made.AddRange(making);
        making.Clear();
        foreach (var (player, thing, _) in workshop.Where(w => w.Ready <= Tick))
        {
            Building? shop = buildings.Find(b => b.Owner == player && b.Type.Produces?.Any(t => t.Name == thing.Name) == true);
            Deliver(player, thing, shop?.ExitCell ?? BaseOf(player), false);
        }
        workshop.RemoveAll(w => w.Ready <= Tick);
        BringReserves();
        FindCrates();
        DirectSides();
    }

    /// <summary>At the end of a tick.</summary>
    private void JudgeMission()
    {
        if (mission == null) return;
        foreach (SimEvent e in events)
            if (e is Destroyed { Entity.Id: var id }) fallen.Add(id);
        if (MissionResult != MissionResult.Open) return;
        if (!mission.IsBattle) return;
        if (IsBeaten(0)) MissionResult = MissionResult.Lost;
        else if (IsBeaten(1)) MissionResult = MissionResult.Won;
    }

    private void Run(IReadOnlyList<ScriptStep> steps)
    {
        foreach (ScriptStep step in steps)
            switch (step)
            {
                case ScriptStep.Set set: variables[set.Variable] = Value(set.Value); break;
                case ScriptStep.Do act: Value(act.Value); break;
                case ScriptStep.If choice: Run(Value(choice.Condition) != 0 ? choice.Then : choice.Else); break;
            }
    }

    private long Value(ScriptValue value)
    {
        switch (value)
        {
            case ScriptValue.Number n: return n.Value;
            case ScriptValue.Variable v: return variables[v.Index];
            case ScriptValue.Thing t: return t.Id;
            case ScriptValue.Call call: return Call(call.Function, call.Arguments);
            case ScriptValue.Operation { Operator: "&&" } and: return Value(and.Left) != 0 && Value(and.Right) != 0 ? 1 : 0;
            case ScriptValue.Operation { Operator: "||" } or: return Value(or.Left) != 0 || Value(or.Right) != 0 ? 1 : 0;
            case ScriptValue.Operation o:
                long a = Value(o.Left), b = Value(o.Right);
                return o.Operator switch
                {
                    "+" => unchecked(a + b), "-" => unchecked(a - b),
                    "==" => a == b ? 1 : 0, "!=" => a != b ? 1 : 0, ">" => a > b ? 1 : 0, "<" => a < b ? 1 : 0, ">=" => a >= b ? 1 : 0, "<=" => a <= b ? 1 : 0,
                    _ => throw new InvalidOperationException($"Unknown operator {o.Operator}."),
                };
            default: throw new InvalidOperationException("Unknown expression.");
        }
    }

    // ---- What scripts can do ----

    private long Call(string function, IReadOnlyList<ScriptValue> given)
    {
        long[] a = new long[given.Count];
        for (int i = 0; i < a.Length; i++) a[i] = Value(given[i]);
        long Arg(int i) => i < a.Length ? a[i] : 0;
        int side = (int)Arg(0) - 1, other = (int)Arg(1) - 1; // where these are sides
        bool known = side >= 0 && side < players.Count, both = known && other >= 0 && other < players.Count;
        static long Truth(bool b) => b ? 1 : 0;
        long Done(Action act) { act(); return 0; }
        long Tell(SimEvent e) { events.Add(e); return 0; }
        long Look(Cell at, SimEvent e)
        {
            if (showsAround) ShowPlace(at, LookRadius);
            return Tell(e);
        }
        MissionThing? Thing(int i) => mission!.Things.GetValueOrDefault((int)Arg(i));
        long Order(SideMode mode, Cell? goal = null, int target = 0) => known ? Done(() => orders[side] = new SideOrder { Mode = mode, Goal = goal, Target = target, Ignores = orders.GetValueOrDefault(side)?.Ignores ?? false }) : 0;

        switch (function)
        {
            // Numbers
            case "ModelTick": return Tick;
            case "Random": return Arg(0) > 0 ? Random((int)Math.Min(int.MaxValue, Arg(0))) : 0;
            case "Neg": return -Arg(0);
            case "SetValue": return Arg(0);
            case "Multiplayer": return 0;

            // Places
            case "GetPlayerSide" or "GetSecondPlayerSide": return 1;
            case "GetEnemySide": return 2;
            case "GetNeutralSide": return 3;
            case "GetScriptPoint": return Place(Arg(0) >= 1 && Arg(0) <= mission!.ScriptPoints.Count ? mission.ScriptPoints[(int)Arg(0) - 1] : null);
            case "SetTilePos" or "CentreCursor": return Place(new Cell((int)Math.Clamp(Arg(0), 0, Map.Width - 1), (int)Math.Clamp(Arg(1), 0, Map.Height - 1)));
            case "GetUnusedBasePoint" or "GetIsolatedEntrance" or "GetHideOut" or "GetValley" or "GetIsolatedInfantryRock":
                if (mission!.BasePoints.Count == 0) return 0;
                return Place(mission.BasePoints[Math.Min(usedBases++, mission.BasePoints.Count - 1)]); // the last one again if there are not enough
            case "GetSideBasePoint": return known ? Place(BaseOf(side)) : 0;
            case "GetSidePosition": return known ? Place(MiddleOf(side) ?? BaseOf(side)) : 0;
            case "GetObjectPosition": return FindAny((int)Arg(0)) is { } there ? Place(CellOf(there)) : 0;
            case "GetEntrancePoint" or "GetExitPoint": return known ? Place(EntranceNear(BaseOf(side))) : 0;
            case "GetEntranceNearToPos": return Place(EntranceNear(CellAt(Arg(0))));
            case "GetEntranceFarFromPos": return Place(EntranceFar(CellAt(Arg(0))));
            case "GetEntrancePointByIndex": return mission!.Entrances.Count == 0 ? 0 : Place(mission.Entrances[(int)(Math.Abs(Arg(0)) % mission.Entrances.Count)]);
            case "GetNeutralEntrancePoint" or "GetNeutralExitPoint": return Place(NeutralEntrance());

            // Sides
            case "CreateSide":
                Player added = AddPlayer(techLevel: players[0].TechLevel);
                added.IsComputer = false;
                for (int p = 0; p < added.Id; p++)
                {
                    Relate(p, added.Id, Relation.Neutral);
                    Relate(added.Id, p, Relation.Neutral);
                }
                return added.Id + 1;
            case "SideFriendTo": return both ? Done(() => Relate(side, other, Relation.Friend)) : 0;
            case "SideNeutralTo": return both ? Done(() => Relate(side, other, Relation.Neutral)) : 0;
            case "SideEnemyTo": return both ? Done(() => Relate(side, other, Relation.Enemy)) : 0;
            case "SetSideColor": return known ? Done(() => players[side].Colour = (int)Arg(1)) : 0;
            case "GetSideColor": return known ? players[side].Colour ?? 0 : 0;
            case "AddSideCash": return known ? Done(() => players[side].Credits = Math.Max(0, players[side].Credits + Arg(1))) : 0;
            case "SetSideCash": return known ? Done(() => players[side].Credits = Math.Max(0, Arg(1))) : 0;
            case "GetSideCash" or "GetSideSpice": return known ? players[side].Credits : 0;
            case "SetReinforcements":
                for (int i = 0; i < reservesPercent.Length; i++)
                    if (mission!.Reserves[i].Player == side) reservesPercent[i] = (int)Math.Clamp(Arg(1), 0, 400);
                return 0;
            case "SideUnitCount": return UnitsOf(side).Count();
            case "SideBuildingCount": return buildings.Count(b => b.Owner == side && !b.Type.IsWall);
            case "SideObjectCount":
                string wanted = Thing(1)?.Name ?? "";
                return UnitsOf(side).Count(u => u.BaseType.Name == wanted) + buildings.Count(b => b.Owner == side && b.Type.Name == wanted);
            case "NormalConditionLose": return Truth(known && IsBeaten(side));
            case "SideChangeSide":
                if (!both) return 0;
                foreach (Entity e in Of(side).ToList()) GiveTo(e, other);
                return 0;

            // Things
            case "NewObject": return known ? Create(players[side], Thing(1), CellAt(Arg(2))) : 0;
            case "NewObjectOffsetOrientation":
                return known && CellAt(Arg(2)) is { } from ? Create(players[side], Thing(1), new Cell((int)Math.Clamp(from.X + Arg(3), 0, Map.Width - 1), (int)Math.Clamp(from.Y + Arg(4), 0, Map.Height - 1)), exact: true) : 0;
            case "NewObjectInAPC":
                if (!known || Thing(1)?.Unit is not { } rider || units.Find(u => u.Id == Arg(2)) is not { } carrier) return 0;
                if (carrier.Riders.Count >= carrier.Type.Seats) return Create(players[side], Thing(1), carrier.Cell);
                Unit seated = Make(players[side], rider, carrier.Cell);
                carrier.RiderList.Add(seated);
                return seated.Id;
            case "BuildObject": // at the building that makes it, if there is one
                if (!known) return 0;
                if (Thing(1) is not { Unit: not null } ordered) return 0;
                workshop.Add((side, ordered, Tick + Math.Max(1, ordered.Unit.BuildTicks))); // takes its time, but costs nothing
                return 0;
            case "CarryAllDelivery": return known ? Deliver(side, Thing(1), CellAt(Arg(2)), true) : 0;
            case "Delivery" or "StarportDelivery":
                for (int i = 2; known && i < a.Length; i++) Deliver(side, Thing(i), CellAt(Arg(1)), true);
                return 0;
            case "AirStrike":
                if (!known || CellAt(Arg(1)) is not { } sky) return 0;
                for (int i = 3; i < a.Length; i++) Create(players[side], Thing(i), sky);
                orders[side] = new SideOrder { Mode = SideMode.Raid, Goal = sky, Target = (int)Arg(2) - 1 };
                return 0;
            case "AirStrikeDone": return Truth(known && orders.GetValueOrDefault(side) is not { Mode: SideMode.Raid });
            case "NewCrateCash": return CellAt(Arg(0)) is { } purse ? Done(() => crates.Add(new Crate(nextId++, purse, CrateCash, null))) : 0;
            case "NewCrateUnit": return CellAt(Arg(0)) is { } box && Thing(1)?.Unit is { } gift ? Done(() => crates.Add(new Crate(nextId++, box, 0, gift))) : 0;
            case "ObjectValid": return Truth(FindAny((int)Arg(0)) != null);
            case "ObjectDestroyed": return Truth(Arg(0) != 0 && FindAny((int)Arg(0)) == null);
            case "ObjectIsCarried": return Truth(FindAny((int)Arg(0)) is Unit hung && !units.Contains(hung));
            case "GetObjectSide": return FindAny((int)Arg(0)) is { } owned ? owned.Owner + 1 : 0;
            case "ObjectGetHealth": return FindAny((int)Arg(0))?.Health ?? 0;
            case "ObjectMaxHealth": return FindAny((int)Arg(0)) is { } full ? MaxHealthOf(full) : 0;
            case "ObjectSetHealth": return FindAny((int)Arg(0)) is { } patient ? Done(() => patient.Health = (int)Math.Clamp(Arg(1), 1, MaxHealthOf(patient))) : 0;
            case "ObjectChangeSide": return FindAny((int)Arg(0)) is { } turned && other >= 0 && other < players.Count ? Done(() => GiveTo(turned, other)) : 0;
            case "ObjectChange":
                if (FindEntity((int)Arg(0)) is not { } old || Arg(2) < 1 || Arg(2) > players.Count) return Arg(0);
                Cell spot = old is Building b2 ? b2.Origin : ((Unit)old).PathStart;
                TakeAway(old);
                return Create(players[(int)Arg(2) - 1], Thing(1), spot, exact: true);
            case "ObjectInfect":
                if (units.Find(u => u.Id == Arg(0)) is { Type: { CanBeLeeched: true, MoveClass.Flies: false } } victim && Thing(1)?.Unit is { } pest && Arg(2) >= 1 && Arg(2) <= players.Count)
                    leeched.Add((victim, (int)Arg(2) - 1, pest, !victim.Type.OnFoot));
                return 0;
            case "ObjectDetonate":
                if (FindEntity((int)Arg(0)) is not { } fuse) return 0;
                var centre = NearestPoint(fuse is Building pile ? Centre(pile) : (0, 0), fuse);
                if (Thing(1)?.Bomb is { } bomb) projectiles.Add(new Projectile { Id = nextId++, Owner = fuse.Owner, Attacker = fuse.Id, Weapon = bomb, Target = 0, Position = centre, Aim = centre });
                hits.Add((fuse.Id, Swallow, 0));
                return 0;
            case "ObjectSell":
                if (FindEntity((int)Arg(0)) is Building sold)
                {
                    if (sold.SellingLeft == 0 && sold.PackingLeft == 0) Apply(new SellCommand(sold.Owner, sold.Id));
                }
                else if (FindEntity((int)Arg(0)) is { } scrap) TakeAway(scrap);
                return 0;
            case "ObjectRemove": return FindEntity((int)Arg(0)) is { } gone ? Done(() => TakeAway(gone)) : 0;
            case "ObjectDeploy" or "ObjectUndeploy":
                if (units.Find(u => u.Id == Arg(0)) is { } gun && gun.IsDugIn == (function == "ObjectUndeploy")) Apply(new DeployCommand(gun.Owner, gun.Id));
                return 0;
            case "SetVeterancy":
                if (FindAny((int)Arg(0)) is Unit veteran)
                {
                    veteran.Level = (int)Math.Clamp(Arg(1), 0, veteran.BaseType.Promotions?.Count ?? 0);
                    veteran.Experience = veteran.Level == 0 ? 0 : Math.Max(veteran.Experience, veteran.BaseType.Promotions![veteran.Level - 1].Score);
                    veteran.Type = TypeOf(veteran, veteran.Level);
                    veteran.Health = veteran.Type.MaxHealth;
                }
                return 0;
            case "FireSpecialWeapon":
                if (known && CellAt(Arg(1)) is { } aim && buildings.Find(b => b.Owner == side && b.Type.Special != null) is { } palace)
                {
                    palace.Charge = palace.Type.Special!.ChargeTicks;
                    Launch(palace, aim);
                }
                return 0;
            case "ForceWormStrike": return wormRules != null && CellAt(Arg(0)) is { } sand && Map.CanPass(sand, OnSand) ? Done(() => AddWorm(WormKind.Big, sand)) : 0;

            // Who is where
            case "ObjectVisibleToSide": return Truth(FindEntity((int)Arg(0)) is { } shown && other >= 0 && other < players.Count && Seen(other, shown));
            case "ObjectTypeVisibleToSide":
                string kind = Thing(0)?.Name ?? "";
                return Truth(other >= 0 && other < players.Count && (units.Exists(u => u.BaseType.Name == kind && Seen(other, u)) || buildings.Exists(b => b.Type.Name == kind && Seen(other, b))));
            case "SideVisibleToSide": return Truth(both && Of(side).Any(e => Seen(other, e)));
            case "SideNearToSide": return Truth(both && Of(side).Any(e => IsNearSide(e, other)));
            case "SideNearToSideBase": return Truth(both && BaseOf(other) is { } home && UnitsOf(side).Any(u => InRange(Centre(home), u, NearBaseRange)));
            case "SideNearToPoint": return Truth(known && CellAt(Arg(1)) is { } point && UnitsOf(side).Any(u => InRange(Centre(point), u, NearRange)));
            case "ObjectNearToSide": return Truth(FindEntity((int)Arg(0)) is { } near && other >= 0 && IsNearSide(near, other));
            case "ObjectNearToSideBase": return Truth(FindEntity((int)Arg(0)) is { } guest && other >= 0 && other < players.Count && BaseOf(other) is { } house && InRange(Centre(house), guest, NearBaseRange));
            case "ObjectNearToObject": return Truth(FindEntity((int)Arg(0)) is { } one && FindEntity((int)Arg(1)) is { } two && InRange(PositionOf(one), two, NearRange));

            // What has just happened
            case "EventSideAttacksSide": return Truth(fights.Any(f => f.From == side && f.To == other));
            case "EventObjectAttacksSide": return Truth(fights.Any(f => f.Attacker == Arg(0) && f.To == other));
            case "EventObjectDestroyed": return Truth(fallen.Contains((int)Arg(0)));
            case "EventObjectConstructed": return Report(side, null, false, given, 1);
            case "EventObjectTypeConstructed": return Report(side, Thing(1)?.Name, false, given, 2);
            case "EventObjectDelivered": return Report(side, null, true, given, 1);

            // Orders for a side
            case "SideAIControl": return known && side > 0 ? Done(() => { players[side].IsComputer = true; orders.Remove(side); }) : 0;
            case "SideAIAggressive" or "SideAIBehaviourAggressive": return Order(SideMode.Hunt, target: -1);
            case "SideAIAggressiveTowards": return Order(SideMode.Hunt, target: other);
            case "SideAIAttackObject": return Order(SideMode.Attack, target: (int)Arg(1));
            case "SideAIGuardObject": return Order(SideMode.Guard, target: (int)Arg(1));
            case "SideAIEnterBuilding": return Order(SideMode.Enter, target: (int)Arg(1));
            case "SideAIMove": return CellAt(Arg(1)) is { } goal ? Order(SideMode.Move, goal) : 0;
            case "SideAIExitMap": return Order(SideMode.Leave);
            case "SideAIBehaviourRetreat": return known ? Order(SideMode.Move, BaseOf(side)) : 0;
            case "SideAIHeadlessChicken" or "SideAIShuffle": return Order(SideMode.Wander, known ? MiddleOf(side) : null);
            case "SideAIStop" or "SideAIBehaviourNormal" or "SideAIBehaviourDefensive":
                foreach (Unit u in units.Where(u => u.Owner == side && !IsOutOfControl(u))) Halt(u);
                return Order(SideMode.None);
            case "SideAIEncounterAttack" or "SideAIEncounterIgnore":
                if (known) (orders.TryGetValue(side, out SideOrder? now) ? now : orders[side] = new SideOrder()).Ignores = function == "SideAIEncounterIgnore";
                return 0;
            case "SideAIDone": return Truth(!known || orders.GetValueOrDefault(side) is not { IsDone: false });

            // The end
            case "MissionOutcome": return Done(() => MissionGoal = Arg(0) != 0);
            case "EndGameWin": return Done(() => MissionResult = MissionResult.Won);
            case "EndGameLose": return Done(() => MissionResult = MissionResult.Lost);

            // For the person's eyes. What is shown stays the same in a replay, as sight is part of the game.
            case "Message": return Tell(new MissionMessage((int)Arg(0)));
            case "TimerMessage": return Tell(new MissionClock((int)Arg(0)));
            case "TimerMessageRemove": return Tell(new MissionClock(null));
            case "RadarAlert": return CellAt(Arg(0)) is { } alarm ? Tell(new MissionAlert(alarm)) : 0;
            case "RadarEnabled": return Truth(HasRadar(0));
            case "RemoveShroud": return CellAt(Arg(0)) is { } dark ? Done(() => ShowPlace(dark, (int)Math.Clamp(Arg(1), 1, 60))) : 0;
            case "ReplaceShroud": return CellAt(Arg(0)) is { } light ? Done(() => HidePlace(light, (int)Math.Clamp(Arg(1), 1, 60))) : 0;
            case "RemoveMapShroud": return Done(() => showsAround = true); // see Look
            case "CameraLookAtPoint" or "PIPCameraLookAtPoint": return CellAt(Arg(0)) is { } look ? Look(look, new MissionCamera(CameraMove.LookAt, function[0] == 'P', look)) : 0;
            case "CameraPanToPoint" or "CameraScrollToPoint" or "PIPCameraPanToPoint" or "PIPCameraScrollToPoint":
                return CellAt(Arg(0)) is { } pan ? Look(pan, new MissionCamera(CameraMove.PanTo, function[0] == 'P', pan, Ticks: (int)Math.Clamp(Arg(1), 1, 1000))) : 0;
            case "CameraTrackObject" or "PIPCameraTrackObject": return Tell(new MissionCamera(CameraMove.Track, function[0] == 'P', Target: (int)Arg(0)));
            case "CameraStopTrack": return Tell(new MissionCamera(CameraMove.Release, false));
            case "CameraStore": return Tell(new MissionCamera(CameraMove.Store, false));
            case "CameraRestore": return Tell(new MissionCamera(CameraMove.Restore, false, Ticks: (int)Math.Clamp(Arg(0), 1, 1000)));
            case "PIPRelease" or "PIPCameraStopTrack": return Tell(new MissionCamera(CameraMove.Release, true));

            default: return 0; // turning cameras, freezing the game and the like: nothing depends on it
        }
    }

    private long Place(Cell? c) => c is { } there && Map.Contains(there) ? Map.Index(there) + 1 : 0;
    private Cell? CellAt(long place) => place >= 1 && place <= Map.CellCount ? Map.CellAt((int)place - 1) : null;

    private IEnumerable<Unit> UnitsOf(int player) => AllUnits.Where(u => u.Owner == player && !u.IsReplica);
    private IEnumerable<Entity> Of(int player) => UnitsOf(player).Cast<Entity>().Concat(buildings.Where(b => b.Owner == player));
    /// <summary>Also those who are being carried.</summary>
    private Entity? FindAny(int id) => id == 0 ? null : (Entity?)AllUnits.FirstOrDefault(u => u.Id == id) ?? (Entity?)buildings.Find(b => b.Id == id) ?? falling.Find(u => u.Id == id);
    private static int MaxHealthOf(Entity e) => e is Building b ? b.Type.MaxHealth : e is Unit u ? u.Type.MaxHealth : e.Health;
    private static Cell CellOf(Entity e) => e is Building b ? new Cell(b.Origin.X + b.Type.Width / 2, b.Origin.Y + b.Type.Height / 2) : ((Unit)e).Cell;
    private static (int X, int Y) PositionOf(Entity e) => e is Building b ? Centre(b) : ((Unit)e).Position;
    /// <summary>With somebody's own eyes. What a player gets to know otherwise does not count: the computer sees everything after a while.</summary>
    private bool Seen(int player, Entity e)
    {
        if (e.Owner == player) return true;
        if (!CanSee(player, e)) return false;
        var at = PositionOf(e);
        return units.Exists(u => SharesSight(u.Owner, player) && InRange(at, u, u.Type.SightRange * CellSize)) || buildings.Exists(b => SharesSight(b.Owner, player) && InRange(at, b, b.Type.SightRange * CellSize));
    }
    private bool IsNearSide(Entity e, int player)
    {
        var from = PositionOf(e);
        return units.Exists(u => u.Owner == player && u != e && InRange(from, u, NearRange)) || buildings.Exists(b => b.Owner == player && b != e && InRange(from, b, NearRange));
    }

    /// <summary>Whoever is closest to the average of all; the average itself may be in the middle of nowhere.</summary>
    private Cell? MiddleOf(int player)
    {
        List<Cell> all = units.Where(u => u.Owner == player).Select(u => u.Cell).ToList();
        if (all.Count == 0) all = buildings.Where(b => b.Owner == player).Select(CellOf).ToList();
        if (all.Count == 0) return null;
        int x = all.Sum(c => c.X) / all.Count, y = all.Sum(c => c.Y) / all.Count;
        return all.MinBy(c => ((c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y), Map.Index(c)));
    }

    private Cell? BaseOf(int player) => player < Math.Min(2, mission!.BasePoints.Count) ? mission.BasePoints[player]
        : buildings.Find(b => b.Owner == player && !b.Type.IsWall) is { } first ? CellOf(first) : MiddleOf(player);

    private static int Apart(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
    private Cell? EntranceNear(Cell? c) => mission!.Entrances.Count == 0 ? c : c is { } near ? mission.Entrances.MinBy(e => (Apart(e, near), Map.Index(e))) : mission.Entrances[0];
    private Cell? EntranceFar(Cell? c) => mission!.Entrances.Count == 0 ? c : c is { } from ? mission.Entrances.MaxBy(e => (Apart(e, from), Map.Index(e))) : mission.Entrances[^1];
    /// <summary>Always the same one, as groups are put there one by one: as far as possible from both bases.</summary>
    private Cell? NeutralEntrance() => mission!.Entrances.Count == 0 ? null
        : mission.Entrances.MaxBy(e => (mission.BasePoints.Take(2).Select(b => Apart(e, b)).DefaultIfEmpty(0).Min(), Map.Index(e)));

    // ---- Coming and going ----

    private Unit Make(Player owner, UnitType type, Cell cell) =>
        new() { Id = nextId++, Owner = owner.Id, Home = owner.Id, BaseType = type, Cell = cell, Health = type.MaxHealth, Shield = type.MaxShield, AutoHarvest = type.IsHarvester, Ammo = type.Ammo };

    /// <param name="exact">Buildings go up right there, whatever the ground, unless something else is in the way.</param>
    private long Create(Player owner, MissionThing? thing, Cell? near, bool exact = false)
    {
        if (near is not { } at) return 0;
        if (thing?.Unit is { } type)
        {
            foreach (Cell c in Placement.Around(at, ArrivalRadius))
                if (Map.Contains(c) && Map.CanPass(c, type.MoveClass) && (type.MoveClass.Flies ? !units.Exists(u => u.Type.MoveClass.Flies && u.Cell == c) : OccupantAt(c) == 0 && !buildings.Exists(b => b.DockCell == c)))
                    return AddUnit(owner, type, c).Id;
            return 0;
        }
        if (thing?.Building is not { } plan) return 0;
        if (exact && HasRoom(plan, at)) return Raise(owner, plan, at).Id;
        var corner = new Cell(at.X - plan.Width / 2, at.Y - plan.Height / 2);
        foreach (Cell c in Placement.Around(exact ? at : corner, BuildingRadius))
            if (HasRoom(plan, c)) return Raise(owner, plan, c).Id;
        return 0;
    }

    /// <summary>Scripts build on any ground. Nobody has to be able to get to the door.</summary>
    private bool HasRoom(BuildingType type, Cell origin) =>
        Footprint(type, origin).All(c => Map.Contains(c) && Map.BuildingAt(c) == 0 && (OccupantAt(c) == 0 || !type.Blocks(c.X - origin.X, c.Y - origin.Y)));

    private Building Raise(Player owner, BuildingType type, Cell origin)
    {
        var building = new Building { Id = nextId++, Owner = owner.Id, Type = type, Origin = origin, Health = type.MaxHealth };
        buildings.Add(building);
        foreach (Cell c in Footprint(type, origin)) Map.SetBuilding(c, building.Id, type.Blocks(c.X - origin.X, c.Y - origin.Y));
        CountPower();
        OpenMarket(building);
        return building;
    }

    private long Deliver(int player, MissionThing? thing, Cell? at, bool delivered)
    {
        long id = Create(players[player], thing, at);
        if (id != 0) making.Add((player, (int)id, delivered));
        return id;
    }

    /// <summary>Puts the id of the next thing that has been made into a variable of the script.</summary>
    private long Report(int player, string? type, bool delivered, IReadOnlyList<ScriptValue> given, int variable)
    {
        int next = made.FindIndex(m => m.Player == player && m.Delivered == delivered && FindAny(m.Id) is { } e && (type == null || (e is Building b ? b.Type.Name : ((Unit)e).BaseType.Name) == type));
        if (next < 0) return 0;
        if (given.Count > variable && given[variable] is ScriptValue.Variable v) variables[v.Index] = made[next].Id;
        made.RemoveAt(next);
        return 1;
    }

    /// <summary>For good.</summary>
    private void GiveTo(Entity e, int player)
    {
        if (e.Owner == player) return;
        if (e is Unit unit)
        {
            (unit.Home, unit.DeviatedUntil) = (player, 0);
            if (unit.Riders.Count > 0) foreach (Unit rider in unit.Riders) (rider.Owner, rider.Home) = (player, player);
            ChangeSides(unit, player);
            if (units.Contains(unit)) Occupy(unit, unit.Cell);
        }
        else if (e is Building building)
        {
            ClearProduction(building);
            int from = building.Owner;
            building.Owner = player;
            building.Rally = null;
            building.AttackTarget = building.Charge = 0;
            CountPower();
            OpenMarket(building);
            events.Add(new Captured(building, from, null));
        }
    }

    /// <summary>Without a trace.</summary>
    private void TakeAway(Entity e)
    {
        if (e is Unit unit) Remove(unit);
        else if (e is Building building)
        {
            buildings.Remove(building);
            foreach (Cell c in Footprint(building.Type, building.Origin)) Map.SetBuilding(c, 0, false);
            CountPower();
        }
    }

    private void BringReserves()
    {
        for (int i = 0; i < mission!.Reserves.Count; i++)
        {
            Reserves r = mission.Reserves[i];
            if (reservesLeft[i] == 0 || Tick == 0 || Tick % r.Interval != 0 || IsBeaten(r.Player) || EntranceNear(BaseOf(r.Player)) is not { } gate) continue;
            reservesLeft[i]--;
            int count = r.Group.Count * reservesPercent[i] / 100;
            for (int n = 0; n < count; n++) Create(players[r.Player], new MissionThing("", r.Group[n % r.Group.Count]), gate);
            if (count > 0) events.Add(new Arrived(r.Player, gate));
        }
    }

    private void FindCrates()
    {
        for (int i = crates.Count - 1; i >= 0; i--)
        {
            Crate crate = crates[i];
            if (units.Find(u => u.Id == OccupantAt(crate.Cell)) is not { } finder) continue;
            crates.RemoveAt(i);
            players[finder.Owner].Credits += crate.Credits;
            if (crate.Unit != null) Create(players[finder.Owner], new MissionThing(crate.Unit.Name, crate.Unit), crate.Cell);
            events.Add(new CrateFound(crate, finder.Owner));
        }
    }

    // ---- Sight ----

    private readonly List<(Cell At, int Radius, int Until)> shownPlaces = new();

    private const int LookRadius = 14; // about what the camera shows; our own choice
    /// <summary>Four missions uncover the whole map for their opening scene. There is fog in ours: only the places that the camera is sent to are shown.</summary>
    private bool showsAround;

    private void ShowPlace(Cell at, int radius)
    {
        if (!visions.TryGetValue(0, out Vision? v)) return;
        shownPlaces.RemoveAll(p => p.Radius <= radius && Apart(p.At, at) <= 4); // scripts often follow somebody, tick by tick
        shownPlaces.Add((at, radius, Tick + RevealTicks));
        Reveal(v, at, radius, null);
    }

    private void HidePlace(Cell at, int radius)
    {
        shownPlaces.RemoveAll(p => Apart(p.At, at) <= radius * radius);
        if (visions.TryGetValue(0, out Vision? v)) Circle(at, radius, (start, length) => Array.Fill(v.Explored, false, start, length));
    }

    private IEnumerable<long> MissionState()
    {
        if (mission == null) yield break;
        foreach (long v in variables) yield return v;
        yield return usedBases;
        yield return showsAround ? 1 : 0;
        yield return MissionGoal is { } goal ? goal ? 1 : 2 : 0;
        yield return (long)MissionResult;
        foreach (int n in reservesLeft) yield return n;
        foreach (int n in reservesPercent) yield return n;
        foreach (Crate c in crates) { yield return c.Id; yield return Map.Index(c.Cell); }
        foreach (var (attacker, from, to) in fights) { yield return attacker; yield return from; yield return to; }
        foreach (int id in fallen) yield return id;
        foreach (var (player, id, _) in made.Concat(making)) { yield return player; yield return id; }
        foreach (var (player, _, ready) in workshop) { yield return player; yield return ready; }
        foreach (var (at, radius, until) in shownPlaces) { yield return Map.Index(at); yield return radius; yield return until; }
        foreach (Player p in players) { yield return p.IsComputer ? 1 : 0; yield return p.Colour ?? -1; }
        for (int i = 0; i < players.Count; i++)
            for (int j = 0; j < players.Count; j++) yield return (long)relations![i, j];
        foreach (var (player, o) in orders) { yield return player; yield return (long)o.Mode; yield return o.Goal is { } g ? Map.Index(g) : -1; yield return o.Target; yield return o.Ignores ? 1 : 0; yield return o.IsDone ? 1 : 0; yield return o.Rounds; }
    }
}
