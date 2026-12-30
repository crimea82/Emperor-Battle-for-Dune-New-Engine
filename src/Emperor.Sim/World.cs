namespace Emperor.Sim;

/// <summary>
/// The whole game state. Advances only through <see cref="Step"/>, one fixed tick at a time, using integers only.
/// Entities are always processed in id order.
/// </summary>
public sealed partial class World
{
    public const int CellSize = 1024;
    public const int CreditsPerSpice = 1; // placeholder until the original rules are imported

    public const int MaxTechLevel = 8; // the highest in the original rules
    public const int MaxQueue = 10;
    public const int MaxPlacementDistance = 6; // tiles from an own building; MaxBuildingPlacementTileDist in the original rules
    /// <summary>For turning a vehicle into a yard or back: the length of the original animations.</summary>
    public const int DeployTicks = 191;
    /// <summary>From the order to sell until the building is gone; our own choice.</summary>
    public const int SellTicks = 60;
    private const int RepairInterval = 10; // ticks between steps of a repair
    private const int RepairStep = 12;     // health per step; RepairRate in the original rules
    private const int RepairPercent = 50;  // of the price for a full repair; our own choice
    private const int SellPercent = 50;    // of the price for an undamaged building; our own choice
    private const int RearmTicks = 50;     // per shot; RearmRate in the original rules, whose unit is not given
    private const int LowPowerSlowdown = 2;    // our own choice; the original's effect on production is unknown
    private const int MaxExitDistance = 3; // how far from a blocked exit a new unit may appear, in tiles
    private const int RepathAfter = 10;   // ticks blocked before looking for a way around
    private const int GiveUpAfter = 60;   // ticks blocked before a move order ends
    private const int RetryInterval = 30; // ticks between attempts when a harvester has nowhere to go

    private const int ChaseInterval = 10; // ticks between path updates while pursuing a target
    private const int SearchesPerTick = 4; // chases and detours beyond this wait for the next tick
    private const int GuardInterval = 8;  // ticks between an idle unit's looks for enemies

    private readonly List<(int Target, int Damage, int Attacker)> hits = new(); // this tick's damage, applied after everyone has acted
    private readonly List<SimEvent> events = new();
    private readonly List<Player> players = new();
    private readonly List<Unit> units = new();
    private readonly List<Building> buildings = new();
    private readonly int[] occupant; // ground unit id per tile, 0 = none; a moving unit holds two tiles
    private readonly Pathfinder pathfinder;
    private int nextId = 1;
    private int searches; // this tick's, not part of the state

    public GridMap Map { get; }
    public int Tick { get; private set; }
    public IReadOnlyList<Player> Players => players;
    public IReadOnlyList<Unit> Units => units;
    public IReadOnlyList<Building> Buildings => buildings;
    /// <summary>Events of the last tick; replaced on every step.</summary>
    public IReadOnlyList<SimEvent> Events => events;

    public World(GridMap map)
    {
        Map = map;
        occupant = new int[map.CellCount];
        soft = new int[map.CellCount];
        pathfinder = new Pathfinder(map);
    }

    // ---- Setup ----

    /// <param name="yard">What the player's construction vehicles become.</param>
    /// <param name="team">Alone if left out, unless somebody else takes a team of this number.</param>
    public Player AddPlayer(long credits = 0, BuildingType? yard = null, int techLevel = MaxTechLevel, int? team = null)
    {
        var player = new Player { Id = players.Count, Team = team ?? players.Count, Credits = credits, Yard = yard, TechLevel = techLevel };
        players.Add(player);
        return player;
    }

    /// <summary>They do not shoot at each other. Goes for a player and himself too, but for nobody and the worms.</summary>
    /// <param name="player">Whose view counts, if it is not mutual: that happens in missions only.</param>
    public bool AreAllies(int one, int player) => one == player || (one >= 0 && player >= 0 && (relations?[player, one] ?? Relation.ByTeam) switch
    {
        Relation.ByTeam => players[one].Team == players[player].Team,
        Relation.Enemy => false,
        _ => true,
    });

    /// <summary>Whether all enemies of a player are beaten.</summary>
    public bool HasWon(int player) => players.Exists(p => !AreAllies(p.Id, player)) && players.TrueForAll(p => AreAllies(p.Id, player) || IsBeaten(p.Id));

    public Unit AddUnit(Player owner, UnitType type, Cell cell)
    {
        if (!Map.CanPass(cell, type.MoveClass) || (type.MoveClass != MoveClass.Air && OccupantAt(cell) != 0))
            throw new InvalidOperationException($"Cannot place {type.Name} at {cell}.");
        var unit = new Unit { Id = nextId++, Owner = owner.Id, Home = owner.Id, BaseType = type, Cell = cell, Health = type.MaxHealth, Shield = type.MaxShield, AutoHarvest = type.IsHarvester, Ammo = type.Ammo };
        units.Add(unit);
        Occupy(unit, cell);
        return unit;
    }

    /// <param name="ignore">Id of a unit that will not be in the way.</param>
    public bool CanPlace(BuildingType type, Cell origin, int ignore = 0)
    {
        foreach (Cell c in Footprint(type, origin))
            if (!IsFree(type, origin, c, ignore)) return false;
        return IsOpen(type.Dock) && IsOpen(type.Exit);

        bool IsOpen(Cell? door) => door is not { } c ||
            (!type.Blocks(c.X, c.Y) && Map.CanPass(new Cell(origin.X + c.X, origin.Y + c.Y), MoveClass.Vehicle));
    }

    /// <summary>Whether one tile of a new building's footprint could be used. Units may stand where it leaves the ground open.</summary>
    public bool IsFree(BuildingType type, Cell origin, Cell c, int ignore = 0) =>
        Map.IsBuildable(c) && (OccupantAt(c) == 0 || OccupantAt(c) == ignore || !type.Blocks(c.X - origin.X, c.Y - origin.Y)) &&
        !buildings.Exists(b => b.DockCell == c || b.ExitCell == c);

    /// <summary>Top-left tile of the yard that a vehicle on this tile would become.</summary>
    public static Cell DeployOrigin(BuildingType yard, Cell cell) => new(cell.X - yard.Width / 2, cell.Y - yard.Height / 2);

    /// <summary>A deviated vehicle cannot, or the yard would be stolen for good. Our own choice.</summary>
    public bool CanDeploy(Unit unit) => unit.Type.Deploys && !unit.IsDeviated && players[unit.Owner].Yard is { } yard && CanPlace(yard, DeployOrigin(yard, unit.Cell), unit.Id);

    /// <summary>Players may only build close to what they already have.</summary>
    public bool IsNearBase(int player, BuildingType type, Cell origin) => buildings.Exists(b => b.Owner == player && !b.Type.IsWall &&
        Math.Max(Gap(b.Origin.X, b.Type.Width, origin.X, type.Width), Gap(b.Origin.Y, b.Type.Height, origin.Y, type.Height)) <= MaxPlacementDistance);

    private static int Gap(int a, int aSize, int b, int bSize) => Math.Max(0, Math.Max(b - (a + aSize), a - (b + bSize)));

    /// <summary>What keeps this item from being ordered, the most lasting reason first.</summary>
    public OrderLock LockOn(Building building, int item)
    {
        var (level, upgrade, any) = building.Type.Needs(item);
        return level > players[building.Owner].TechLevel ? OrderLock.TechLevel
            : upgrade && !building.Upgraded ? OrderLock.Upgrade
            : !HasAny(building.Owner, any) ? OrderLock.Building : OrderLock.None;
    }

    public bool CanUpgrade(Building b) => b.Type.UpgradeCost > 0 && !b.Upgraded && b.Type.UpgradeTechLevel <= players[b.Owner].TechLevel;

    public bool HasAny(int player, IReadOnlyList<string>? names) =>
        names is not { Count: > 0 } any || buildings.Exists(b => b.Owner == player && any.Contains(b.Type.Name, StringComparer.OrdinalIgnoreCase));

    public Building AddBuilding(Player owner, BuildingType type, Cell origin)
    {
        if ((type.Produces ?? type.Sells) != null && type.Exit == null) throw new ArgumentException($"{type.Name} produces units but has no exit.");
        if (!CanPlace(type, origin)) throw new InvalidOperationException($"Cannot place {type.Name} at {origin}.");
        var building = new Building { Id = nextId++, Owner = owner.Id, Type = type, Origin = origin, Health = type.MaxHealth };
        buildings.Add(building);
        foreach (Cell c in Footprint(type, origin)) Map.SetBuilding(c, building.Id, type.Blocks(c.X - origin.X, c.Y - origin.Y));
        CountPower();
        OpenMarket(building);
        return building;
    }

    /// <summary>Nothing left but aircraft and scouts, which do not count in the original either.</summary>
    public bool IsBeaten(int player) => !buildings.Exists(b => b.Owner == player && !b.Type.IsWall) && !AllUnits.Any(u => u.Home == player && !u.Type.MoveClass.Flies && !u.Type.Spared);

    public int OccupantAt(Cell c) => occupant[Map.Index(c)];

    // ---- Simulation ----

    /// <summary>Applies the commands in the given order, then advances one tick.</summary>
    public void Step(IEnumerable<Command>? commands = null)
    {
        events.Clear();
        searches = 0;
        if (commands != null)
            foreach (Command command in commands) Apply(command);
        RunMission();
        foreach (Unit unit in units)
        {
            unit.Shield = Math.Min(unit.Type.MaxShield, unit.Shield + unit.Type.ShieldRepair);
            unit.Health = Math.Min(unit.Type.MaxHealth, unit.Health + unit.Type.SelfRepair);
            Think(unit);
            Move(unit);
            Hide(unit);
        }
        LiftAndLand();
        GetInAndOut();
        LandPilots();
        DeployVehicles();
        foreach (Building building in buildings)
        {
            if (building.SellingLeft > 0) continue;
            if (building.Repairing && Tick % RepairInterval == 0) Repair(building);
            if (building.SetupLeft > 0) building.SetupLeft--;
            else if (building.PackingLeft == 0)
            {
                Produce(building);
                if (building.Upgrading) Upgrade(building);
                if (building.Type.Special is { } special) ChargeUp(building, special);
            }
            if (building.OwesUnit && TryDeliver(building, building.Type.FreeUnit!)) building.OwesUnit = false;
            if (building.Type.Weapon != null) Defend(building);
        }
        PackYards();
        Deal();
        StirWorms();
        FlyProjectiles();
        Strike();
        Seep();
        ApplyHits();
        TakeOver();
        Leech();
        Deviate();
        FinishSales();
        JudgeMission();
        if (visions.Count > 0 && Tick % SightInterval == 0) LookAround();
        Tick++;
    }

    /// <summary>Invalid orders are ignored, since on a network they can legitimately arrive too late.</summary>
    private void Apply(Command command)
    {
        switch (command)
        {
            case UnitCommand c: Apply(c); break;
            case BuildingCommand c: Apply(c); break;
        }
    }

    private void Apply(BuildingCommand command)
    {
        Building? building = buildings.Find(b => b.Id == command.Building);
        if (building == null || building.Owner != command.Player || building.PackingLeft > 0 || building.SellingLeft > 0) return;
        switch (command)
        {
            case RepairCommand repair:
                building.Repairing = repair.On && building.Health < building.Type.MaxHealth;
                return;
            case UpgradeCommand upgrade when !upgrade.On:
                CancelUpgrade(building);
                return;
            case UpgradeCommand:
                building.Upgrading = CanUpgrade(building);
                return;
            case StrikeCommand strike:
                Launch(building, strike.Target);
                return;
            case SellCommand:
                ClearProduction(building);
                building.Repairing = false;
                building.AttackTarget = 0;
                building.SellingLeft = SellTicks;
                return;
        }
        if (command is TradeCommand trade)
        {
            Apply(trade, building);
            return;
        }
        if (command is RallyCommand meeting && building.Type.Sells != null)
        {
            if (meeting.Goal is not { } there || Map.Contains(there)) building.Rally = meeting.Goal;
            return;
        }
        if (building.Type.ItemCount == 0) return;
        switch (command)
        {
            case TrainCommand train when train.Item >= 0 && train.Item < building.Type.ItemCount && building.Items.Count < MaxQueue:
                if (LockOn(building, train.Item) != OrderLock.None) return;
                building.Items.Add(train.Item);
                break;
            case PlaceCommand place when building.Ready is { } type && CanPlace(type, place.Origin) && IsNearBase(command.Player, type, place.Origin):
                building.Items.RemoveAt(0);
                building.Progress = building.Paid = 0;
                Building put = AddBuilding(players[command.Player], type, place.Origin);
                put.OwesUnit = type.FreeUnit != null;
                if (mission != null) making.Add((put.Owner, put.Id, false));
                break;
            case PlaceWallCommand wall when building.Ready is { IsWall: true } type && Map.Contains(wall.From) && Map.Contains(wall.To):
                BuildWall(building, type, wall.From, wall.To);
                break;
            case PackCommand pack when building.Type.PacksInto != null && building.SetupLeft == 0 && Map.Contains(pack.Goal):
                ClearProduction(building);
                building.Repairing = false;
                building.PackingLeft = DeployTicks;
                building.PackGoal = pack.Goal;
                break;
            case CancelTrainCommand cancel:
                int index = building.Items.LastIndexOf(cancel.Item);
                if (index < 0) return;
                building.Items.RemoveAt(index);
                if (index > 0) return;
                players[building.Owner].Credits += building.Paid;
                building.Progress = building.Paid = 0;
                break;
            case RallyCommand rally when rally.Goal is not { } goal || Map.Contains(goal):
                building.Rally = rally.Goal;
                break;
        }
    }

    private void Apply(UnitCommand command)
    {
        Unit? unit = units.Find(u => u.Id == command.Unit);
        if (unit == null || unit.Owner != command.Player || unit.Type.Carries == Carries.Harvesters || IsInside(unit) || IsOutOfControl(unit)) return;
        switch (command)
        {
            case MoveCommand move:
                if (!Map.Contains(move.Goal)) return;
                var path = pathfinder.FindPath(unit.PathStart, move.Goal, unit.Type.MoveClass);
                if (path == null) return;
                unit.AutoHarvest = false;
                Halt(unit);
                SetCourse(unit, Activity.Moving, move.Goal, path);
                break;
            case AttackCommand attack:
                if (FindEntity(attack.Target) is not { } target || AreAllies(target.Owner, unit.Owner) || !unit.Type.CanAttack(target) || !Knows(unit.Owner, target)) return;
                Halt(unit);
                unit.AutoHarvest = false;
                Engage(unit, target, pursue: true);
                break;
            case DeployCommand when unit.Type.Deploys:
                Halt(unit);
                unit.Activity = Activity.Deploying; // a step in progress is finished first
                break;
            case DeployCommand when unit.IsDugIn || CanDigIn(unit):
                if (unit.DigLeft > 0) return;
                Halt(unit);
                unit.Activity = Activity.Deploying;
                break;
            case ProjectCommand project:
                if (units.Find(u => u.Id == project.Target) is not { } model || !CanProject(unit, model)) return;
                Halt(unit);
                unit.Activity = Activity.Projecting;
                unit.Patient = model.Id;
                unit.Reload = ProjectTicks;
                unit.RetryIn = 0;
                break;
            case TeleportCommand jump:
                Teleport(unit, jump.Goal);
                break;
            case DeployCommand when unit.BaseType.Mount != null:
                if (unit.Activity == Activity.Deploying || (!unit.IsRiding && !CanCallWorm(unit))) return;
                Halt(unit);
                unit.Activity = Activity.Deploying;
                unit.RetryIn = unit.IsRiding ? 0 : unit.BaseType.MinWormWait + Random(unit.BaseType.MaxWormWait - unit.BaseType.MinWormWait + 1); // nobody knows when it comes
                break;
            case DeployCommand when unit.Type.Bomb != null || unit.Type.Meltdown != null:
                if (unit.Type.Meltdown != null && unit.Activity == Activity.Deploying) return; // no need to say it twice
                Halt(unit);
                unit.Activity = Activity.Deploying;
                unit.RetryIn = unit.Type.MoveClass.Flies ? 0 : unit.Type.Bomb == null ? MeltdownTicks : PrimeTicks; // "may be detonated at any time"
                break;
            case DeployCommand when unit.Riders.Count > 0:
                Halt(unit);
                unit.Activity = Activity.Deploying; // see GetInAndOut
                break;
            case BoardCommand board:
                if (units.Find(u => u.Id == board.Target) is not { } vehicle || !CanBoard(unit, vehicle)) return;
                Halt(unit);
                unit.Activity = Activity.Boarding;
                unit.Vehicle = vehicle.Id;
                unit.RetryIn = 0;
                break;
            case HarvestCommand when unit.Type.IsHarvester:
                Halt(unit);
                unit.AutoHarvest = true;
                break;
            case MendCommand mend:
                if (units.Find(u => u.Id == mend.Target) is { } patient && CanMend(unit, patient)) StartMending(unit, patient, ordered: true);
                break;
            case CarryCommand carry when unit.Type.Carries == Carries.Anything && unit.Load == null:
                if (units.Find(u => u.Id == carry.Target) is { } passenger && CanLift(passenger) && CanSee(unit.Owner, passenger)) Fetch(unit, passenger);
                break;
            case SetDownCommand down when unit.Load != null && Map.Contains(down.Goal):
                Deliver(unit, down.Goal);
                break;
            case StopCommand:
                Halt(unit);
                unit.AutoHarvest = false;
                break;
        }
    }

    private void Think(Unit unit)
    {
        if (unit.Reload > 0 && !LosesThisTick(unit)) unit.Reload--;
        if (unit.SecondReload > 0 && !LosesThisTick(unit)) unit.SecondReload--;
        if (IsAsleep(unit) || Dig(unit) || LoseControl(unit) || Ride(unit)) return;
        if (unit.Activity == Activity.Projecting)
        {
            Project(unit);
            return;
        }
        if (unit is { AttackTarget: 0, NextCell: { } ahead, Type.Weapon.TurnRate: > 0 and var rate })
            unit.Bearing = Bearings.Turn(unit.Bearing, Bearings.Of(ahead.X - unit.Cell.X, ahead.Y - unit.Cell.Y), rate);
        if (unit.Activity == Activity.Attacking)
        {
            if (unit.Type is { Bomb: not null, MoveClass.Flies: true }) FlyOver(unit);
            else if (unit.Type.Bomb != null) Sabotage(unit);
            else if (FindEntity(unit.AttackTarget) is Building goal && CanCapture(unit, goal)) Seize(unit, goal);
            else Attack(unit);
            return;
        }
        if (unit.Activity == Activity.Boarding)
        {
            Board(unit);
            return;
        }
        if (unit.Type.Carries != Carries.Nothing && Carry(unit)) return;
        if (unit.Type.Repairs && Mend(unit)) return;
        if (unit is { Activity: Activity.Deploying, Type: { Bomb: not null, MoveClass.Flies: true } })
        {
            Detonate(unit, null); // wherever it is
            return;
        }
        if (unit.NextCell != null) return; // other decisions are made on tile centres
        bool arrived = unit.Cell == unit.Target;
        switch (unit.Activity)
        {
            case Activity.Moving when arrived || unit.BlockedTicks >= GiveUpAfter:
                Halt(unit);
                break;
            case Activity.Deploying when unit.Type.Bomb != null || unit.Type.Meltdown != null:
                if (--unit.RetryIn <= 0) Detonate(unit, null);
                break;
            case Activity.Idle when unit.AutoHarvest:
                if (unit.RetryIn > 0) unit.RetryIn--;
                else PlanHarvest(unit);
                break;
            case Activity.Idle when unit.Ammo < unit.Type.Ammo:
                if (unit.RetryIn > 0) unit.RetryIn--;
                else FlyToHelipad(unit, resume: 0);
                break;
            case Activity.ToHelipad when !IsUsable(unit.Helipad, unit.Owner):
                FlyToHelipad(unit, unit.ResumeTarget);
                break;
            case Activity.ToHelipad when arrived:
                unit.Activity = Activity.Rearming;
                unit.RetryIn = RearmTicks;
                break;
            case Activity.Rearming:
                Rearm(unit);
                break;
            case Activity.Idle when unit.Type.Weapon != null && (Tick + unit.Id) % GuardInterval == 0:
                if ((NearestEnemyInRange(unit, unit.Position, unit.Type.Weapon) ?? (unit.Type.Second is { } second ? NearestEnemyInRange(unit, unit.Position, second) : null)) is { } enemy) Engage(unit, enemy, pursue: false);
                break;
            case Activity.SeekingSpice when arrived:
                unit.Activity = Activity.Harvesting;
                break;
            case Activity.SeekingSpice when unit.BlockedTicks >= GiveUpAfter || Map.SpiceAt(unit.Target!.Value) == 0:
                PlanHarvest(unit);
                break;
            case Activity.Harvesting:
                int room = unit.Type.SpiceCapacity - unit.Cargo;
                unit.Cargo += Map.TakeSpice(unit.Cell, Math.Min(room, unit.Type.HarvestPerTick));
                if (unit.Cargo == unit.Type.SpiceCapacity || Map.SpiceAt(unit.Cell) == 0) PlanHarvest(unit);
                break;
            case Activity.Returning when arrived:
                if (IsDock(unit.Cell, unit.Owner)) unit.Activity = Activity.Unloading;
                else PlanHarvest(unit); // the refinery was destroyed on the way
                break;
            case Activity.Unloading when !IsDock(unit.Cell, unit.Owner):
                PlanHarvest(unit);
                break;
            case Activity.Unloading:
                int amount = Math.Min(unit.Cargo, unit.Type.UnloadPerTick);
                unit.Cargo -= amount;
                players[unit.Owner].Credits += (long)amount * CreditsPerSpice;
                if (unit.Cargo == 0) PlanHarvest(unit);
                break;
        }
    }

    /// <summary>To the nearest free one. Without any the aircraft waits where it is and tries again.</summary>
    private void FlyToHelipad(Unit unit, int resume)
    {
        Halt(unit);
        unit.ResumeTarget = resume;
        unit.RetryIn = RetryInterval;
        Building? pad = null;
        long best = long.MaxValue;
        foreach (Building b in buildings)
        {
            if (!IsUsable(b.Id, unit.Owner) || units.Exists(u => u.Helipad == b.Id)) continue;
            long distance = DistanceSquared(unit.Position, b);
            if (distance >= best) continue;
            (pad, best) = (b, distance);
        }
        if (pad == null) return;
        var middle = new Cell(pad.Origin.X + pad.Type.Width / 2, pad.Origin.Y + pad.Type.Height / 2);
        SetCourse(unit, Activity.ToHelipad, middle, pathfinder.FindPath(unit.PathStart, middle, unit.Type.MoveClass) ?? new List<Cell>());
        unit.Helipad = pad.Id;
    }

    private bool IsUsable(int helipad, int owner) => buildings.Exists(b => b.Id == helipad && b.Owner == owner && b.Type.IsHelipad && b.SellingLeft == 0);

    private void Rearm(Unit unit)
    {
        if (!IsUsable(unit.Helipad, unit.Owner))
        {
            FlyToHelipad(unit, unit.ResumeTarget);
            return;
        }
        if (--unit.RetryIn > 0) return;
        unit.RetryIn = RearmTicks;
        if (++unit.Ammo < unit.Type.Ammo) return;
        int resume = unit.ResumeTarget;
        Halt(unit); // stays above the pad, but others may use it now
        unit.RetryIn = 0;
        if (FindEntity(resume) is { } target) Engage(unit, target, pursue: true);
    }

    /// <summary>Full: go and unload. Otherwise: nearest free spice, else unload what we have, else clear the dock.</summary>
    private void PlanHarvest(Unit unit)
    {
        if (unit.Cargo < unit.Type.SpiceCapacity)
        {
            var toSpice = Map.TotalSpice() == 0 ? null : pathfinder.FindNearest(unit.Cell, c => Map.SpiceAt(c) > 0 && !IsTaken(unit, c), unit.Type.MoveClass);
            if (toSpice != null)
            {
                SetCourse(unit, Activity.SeekingSpice, toSpice.Count > 0 ? toSpice[^1] : unit.Cell, toSpice);
                return;
            }
        }
        if (unit.Cargo > 0)
        {
            var toDock = pathfinder.FindNearest(unit.Cell, c => IsDock(c, unit.Owner), unit.Type.MoveClass);
            if (toDock != null)
            {
                SetCourse(unit, Activity.Returning, toDock.Count > 0 ? toDock[^1] : unit.Cell, toDock);
                return;
            }
        }
        else if (IsDock(unit.Cell, unit.Owner))
        {
            var away = pathfinder.FindNearest(unit.Cell, c => !IsDock(c, unit.Owner) && !IsTaken(unit, c), unit.Type.MoveClass, c => IsTaken(unit, c));
            if (away is { Count: > 0 })
            {
                SetCourse(unit, Activity.Moving, away[^1], away);
                unit.RetryIn = RetryInterval;
                return;
            }
        }
        Halt(unit);
        unit.RetryIn = RetryInterval;
    }

    private void Move(Unit unit)
    {
        if (unit.NextCell == null && !TryStartStep(unit)) return;
        int budget = SpeedOf(unit) * 100 / TerrainRules.Cost(Map.TerrainAt(unit.NextCell!.Value), unit.Type.MoveClass);
        if (LosesThisTick(unit)) return;
        unit.Progress += Math.Max(1, budget);
        while (unit.NextCell is { } next && unit.Progress >= unit.StepLength)
        {
            int left = unit.Progress - unit.StepLength;
            Vacate(unit, unit.Cell);
            unit.Cell = next;
            if (unit.Type.SpoilsSpice > 0) Map.TakeSpice(next, unit.Type.SpoilsSpice);
            unit.NextCell = null;
            unit.Progress = 0;
            // Carry the remainder into the next tile so that speed does not depend on tile boundaries.
            if (TryStartStep(unit)) unit.Progress = left;
        }
    }

    private bool TryStartStep(Unit unit)
    {
        if (!unit.HasPath || IsAsleep(unit) || IsRooted(unit) || IsHeld(unit)) return false;
        Cell next = unit.Path[unit.PathIndex];
        if (!CanStep(unit, next))
        {
            unit.BlockedTicks++;
            if (unit.BlockedTicks % RepathAfter != 0 || searches++ >= SearchesPerTick) return false;
            var detour = pathfinder.FindPath(unit.Cell, unit.Target!.Value, unit.Type.MoveClass, c => IsOccupiedByOther(unit, c));
            if (detour is not { Count: > 0 }) return false;
            unit.Path = detour;
            unit.PathIndex = 0;
            next = detour[0];
        }
        unit.PathIndex++;
        unit.BlockedTicks = 0;
        unit.NextCell = next;
        RunOver(unit, next);
        Occupy(unit, next);
        return true;
    }

    // ---- Construction vehicles ----

    /// <summary>Damage carries over in proportion.</summary>
    private static int Converted(int health, int max, int newMax) => Math.Max(1, (int)((long)health * newMax / max));

    private void DeployVehicles()
    {
        for (int i = units.Count - 1; i >= 0; i--)
        {
            Unit unit = units[i];
            if (unit.Activity != Activity.Deploying || !unit.Type.Deploys || unit.NextCell != null) continue;
            if (!CanDeploy(unit))
            {
                Halt(unit);
                continue;
            }
            Vacate(unit, unit.Cell);
            units.RemoveAt(i);
            BuildingType yard = players[unit.Owner].Yard!;
            Building building = AddBuilding(players[unit.Owner], yard, DeployOrigin(yard, unit.Cell));
            building.Health = Converted(unit.Health, unit.Type.MaxHealth, yard.MaxHealth);
            building.SetupLeft = DeployTicks;
            building.Upgraded = unit.Upgraded;
            events.Add(new Transformed(unit, building));
        }
    }

    private void PackYards()
    {
        for (int i = buildings.Count - 1; i >= 0; i--)
        {
            Building yard = buildings[i];
            if (yard.PackingLeft == 0 || --yard.PackingLeft > 0) continue;
            UnitType type = yard.Type.PacksInto!;
            var middle = new Cell(yard.Origin.X + yard.Type.Width / 2, yard.Origin.Y + yard.Type.Height / 2);
            buildings.RemoveAt(i);
            foreach (Cell c in Footprint(yard.Type, yard.Origin)) Map.SetBuilding(c, 0, false);
            CountPower();
            // Usually the middle. Where a yard was solid nobody can be standing.
            Cell cell = Footprint(yard.Type, yard.Origin).Where(c => OccupantAt(c) == 0 && Map.CanPass(c, type.MoveClass))
                .MinBy(c => ((c.X - middle.X) * (c.X - middle.X) + (c.Y - middle.Y) * (c.Y - middle.Y), Map.Index(c)));
            Unit unit = AddUnit(players[yard.Owner], type, cell);
            unit.Upgraded = yard.Upgraded;
            unit.Health = Converted(yard.Health, yard.Type.MaxHealth, type.MaxHealth);
            if (pathfinder.FindPath(cell, yard.PackGoal!.Value, type.MoveClass) is { } path) SetCourse(unit, Activity.Moving, yard.PackGoal.Value, path);
            events.Add(new Transformed(yard, unit));
        }
    }

    // ---- Repairing and selling ----

    /// <summary>What repairing from nothing up to this health costs, so that the steps add up exactly.</summary>
    private static long RepairPrice(BuildingType type, int health) => (long)type.Cost * RepairPercent * health / (100L * type.MaxHealth);

    public static int RepairCost(Building b) => (int)(RepairPrice(b.Type, b.Type.MaxHealth) - RepairPrice(b.Type, b.Health));

    /// <summary>What selling the building now would bring, without what is refunded from its production.</summary>
    public static int SaleValue(Building b) => (int)((long)b.Type.Cost * SellPercent * b.Health / (100L * b.Type.MaxHealth));

    /// <summary>Waits while the owner cannot pay for the next step.</summary>
    private void Repair(Building building)
    {
        int health = Math.Min(building.Type.MaxHealth, building.Health + RepairStep);
        long due = RepairPrice(building.Type, health) - RepairPrice(building.Type, building.Health);
        Player owner = players[building.Owner];
        if (owner.Credits < due) return;
        owner.Credits -= due;
        building.Health = health;
        if (health == building.Type.MaxHealth) building.Repairing = false;
    }

    /// <summary>Also gives up an unfinished upgrade.</summary>
    private void ClearProduction(Building building)
    {
        CancelUpgrade(building);
        players[building.Owner].Credits += building.Paid;
        building.Items.Clear();
        building.Progress = building.Paid = 0;
    }

    /// <summary>Runs after the tick's damage: what is destroyed before it is gone brings nothing.</summary>
    private void FinishSales()
    {
        for (int i = buildings.Count - 1; i >= 0; i--)
        {
            Building building = buildings[i];
            if (building.SellingLeft == 0 || --building.SellingLeft > 0) continue;
            int refund = SaleValue(building);
            players[building.Owner].Credits += refund;
            buildings.RemoveAt(i);
            foreach (Cell c in Footprint(building.Type, building.Origin)) Map.SetBuilding(c, 0, false);
            CountPower();
            events.Add(new Sold(building, refund));
        }
    }

    // ---- Production ----

    /// <summary>The price is paid bit by bit while building; work halts while the player cannot afford the next bit.</summary>
    private void Produce(Building building)
    {
        if (building.Items.Count == 0) return;
        var (_, cost, total) = building.Type.Item(building.Items[0]);
        if (building.Progress < total)
        {
            Player player = players[building.Owner];
            if (player.LowPower && Tick % LowPowerSlowdown != 0) return;
            int due = (int)((long)cost * (building.Progress + 1) / total) - building.Paid;
            if (player.Credits < due) return;
            player.Credits -= due;
            building.Paid += due;
            building.Progress++;
        }
        if (building.Progress < total || building.Type.Produces is not { } units) return; // buildings wait to be placed
        if (!TryDeliver(building, units[building.Items[0]])) return; // waits for room at the exit
        building.Items.RemoveAt(0);
        building.Progress = building.Paid = 0;
    }

    /// <summary>Paid for like production, and as slow when power is short.</summary>
    private void Upgrade(Building building)
    {
        BuildingType type = building.Type;
        Player player = players[building.Owner];
        if (player.LowPower && Tick % LowPowerSlowdown != 0) return;
        int due = (int)((long)type.UpgradeCost * (building.UpgradeProgress + 1) / type.UpgradeTicks) - building.UpgradePaid;
        if (player.Credits < due) return;
        player.Credits -= due;
        building.UpgradePaid += due;
        if (++building.UpgradeProgress < type.UpgradeTicks) return;
        building.Upgraded = true;
        building.Upgrading = false;
        building.UpgradeProgress = building.UpgradePaid = 0;
    }

    private void CancelUpgrade(Building building)
    {
        players[building.Owner].Credits += building.UpgradePaid;
        building.Upgrading = false;
        building.UpgradeProgress = building.UpgradePaid = 0;
    }

    /// <param name="alone">Without the carryall that a new harvester brings.</param>
    private bool TryDeliver(Building building, UnitType type, bool alone = false)
    {
        bool IsFree(Cell c) => (type.MoveClass == MoveClass.Air ? !units.Exists(u => u.Type.MoveClass.Flies && u.Cell == c) : OccupantAt(c) == 0) && !buildings.Exists(b => b.DockCell == c) && Map.CanPass(c, type.MoveClass); // a script may have built with the door against a cliff
        Cell exit = (building.ExitCell ?? building.DockCell)!.Value;
        var way = pathfinder.FindNearest(exit, IsFree, type.MoveClass);
        if (way == null || way.Count > MaxExitDistance) return false;
        Unit unit = AddUnit(players[building.Owner], type, way.Count > 0 ? way[^1] : exit);
        if (mission != null) making.Add((unit.Owner, unit.Id, false));
        if (!alone && type.ComesWith is { } extra) AddUnit(players[building.Owner], extra, unit.Cell);
        // New harvesters start working on their own instead.
        if (building.Rally is { } rally && !type.IsHarvester &&
            pathfinder.FindPath(unit.Cell, rally, type.MoveClass) is { } path)
            SetCourse(unit, Activity.Moving, rally, path);
        return true;
    }

    private void CountPower()
    {
        foreach (Player p in players) p.PowerGenerated = p.PowerUsed = 0;
        foreach (Building b in buildings)
        {
            players[b.Owner].PowerGenerated += b.Type.PowerGenerated;
            players[b.Owner].PowerUsed += b.Type.PowerUsed;
        }
    }

    // ---- Combat ----

    /// <summary>Turrets shoot at whatever comes into range.</summary>
    private void Defend(Building turret)
    {
        Weapon weapon = turret.Type.Weapon!;
        if (turret.Reload > 0) turret.Reload--;
        if (turret.Type.WeaponNeedsPower && players[turret.Owner].LowPower)
        {
            turret.AttackTarget = 0;
            return;
        }
        (int, int) at = Centre(turret);
        if (FindEntity(turret.AttackTarget) is not { } target || AreAllies(target.Owner, turret.Owner) || !weapon.CanHit(target) || !Reaches(turret, at, target, weapon) || !CanSee(turret.Owner, target))
        {
            turret.AttackTarget = 0;
            if ((Tick + turret.Id) % GuardInterval != 0 || NearestEnemyInRange(turret, at, weapon) is not { } enemy) return;
            turret.AttackTarget = enemy.Id;
            target = enemy;
        }
        (turret.Bearing, bool aimed) = Aim(turret.Bearing, at, target, weapon);
        if (turret.Reload > 0 || !aimed) return;
        turret.Reload = weapon.ReloadTicks;
        Shoot(turret, at, target, weapon);
    }

    /// <summary>Turns the turret towards the target. It may fire once it points there, or nearly.</summary>
    private static (int Bearing, bool Aimed) Aim(int bearing, (int X, int Y) from, Entity target, Weapon weapon)
    {
        if (weapon.TurnRate == 0) return (bearing, true);
        var to = AimAt(from, target);
        int wanted = Bearings.Of(to.X - from.X, to.Y - from.Y);
        bearing = Bearings.Turn(bearing, wanted, weapon.TurnRate);
        return (bearing, Math.Abs(Bearings.Between(bearing, wanted)) <= AimTolerance);
    }

    private const int AimTolerance = Bearings.Circle / 72; // five degrees; our own choice

    private static void Engage(Unit unit, Entity target, bool pursue)
    {
        unit.Activity = Activity.Attacking;
        unit.AttackTarget = target.Id;
        unit.Pursue = pursue;
        unit.RetryIn = 0;
    }

    /// <summary>Runs in mid-step too, so that a pursuer reacts to its target instead of finishing a stale path.</summary>
    private void Attack(Unit unit)
    {
        if (FindEntity(unit.AttackTarget) is not { } target || (AreAllies(target.Owner, unit.Owner) && !IsMad(unit)) || unit.Type.WeaponFor(target) is not { } weapon || !Knows(unit.Owner, target))
        {
            Halt(unit);
            return;
        }
        (unit.Bearing, bool aimed) = Aim(unit.Bearing, unit.Position, target, weapon);
        if (unit.Type.Ammo > 0 && unit.Ammo == 0)
        {
            if (unit.NextCell == null) FlyToHelipad(unit, unit.Pursue ? target.Id : 0);
            return;
        }
        if (Reaches(unit, unit.Position, target, weapon))
        {
            unit.Path.Clear();
            unit.PathIndex = 0;
            unit.RetryIn = 0;
            if (unit.NextCell != null) return; // fires standing still only
            if (unit.Reload == 0 && aimed && weapon == unit.Type.Weapon)
            {
                unit.Reload = weapon.ReloadTicks;
                if (unit.Type.Ammo > 0) unit.Ammo--;
                Shoot(unit, unit.Position, target, weapon);
            }
            if (unit.SecondReload == 0 && unit.Type.Second is { } second && second.CanHit(target) && Reaches(unit, unit.Position, target, second))
            {
                unit.SecondReload = second.ReloadTicks;
                Shoot(unit, unit.Position, target, second, second: true);
            }
            return;
        }
        if (!unit.Pursue)
        {
            Halt(unit);
            return;
        }
        if (unit.RetryIn > 0)
        {
            unit.RetryIn--;
            return;
        }
        Chase(unit, target, LongestReach(unit, target, weapon), c => Reaches(unit, Centre(c), target, weapon));
    }

    /// <param name="range">No tile further away than this can satisfy <paramref name="reaches"/>.</param>
    private void Chase(Unit unit, Entity target, int range, Func<Cell, bool> reaches)
    {
        if (unit.HasPath && unit.Target is { } end && reaches(end))
        {
            unit.RetryIn = ChaseInterval; // the way we are going still leads into range
            return;
        }
        if (searches++ >= SearchesPerTick) return;
        bool Blocked(Cell c) => IsOccupiedByOther(unit, c);
        var path = pathfinder.FindNearest(unit.PathStart, c => reaches(c) && !Blocked(c) && !IsCrowded(unit, c), unit.Type.MoveClass, Blocked,
            c => Math.Max(0, AxisDistance(Centre(c), target) - range) * Pathfinder.Straight / CellSize);
        SetCourse(unit, unit.Activity, path is { Count: > 0 } ? path[^1] : unit.PathStart, path ?? new List<Cell>());
        unit.RetryIn = path == null ? RetryInterval : ChaseInterval; // a failed search is the expensive kind
    }

    /// <summary>All of a tick's damage lands at once, so shooting first in id order gives no advantage.</summary>
    private void ApplyHits()
    {
        foreach (var (id, dealt, attacker) in hits)
        {
            if (dealt <= 0 || FindEntity(id) is not { Health: > 0 } target) continue;
            int damage = target is Unit { Type: var type } ? (int)((long)dealt * type.DamageTaken / 100) : dealt;
            if (target is Unit man && IsOnInfantryRock(man, man.Position)) damage = (int)((long)damage * Ground.RockDamageTaken / 100);
            int absorbed = 0;
            if (target is Unit { Shield: > 0 } shielded && damage > 0)
            {
                absorbed = Math.Min(shielded.Shield, damage);
                shielded.Shield -= absorbed;
                events.Add(new ShieldHit(shielded, absorbed));
            }
            target.Health = Math.Max(target is Worm ? 1 : 0, target.Health - (damage - absorbed)); // a worm goes away before it dies
            if (target.Health == 0) Credit(attacker, target);
            else if (target is Unit hurt)
            {
                Pin(hurt, damage);
                if (attacker != 0) HurtLarva(hurt, damage);
                if (damage > absorbed) SlowDown(hurt);
            }
            if (target is Unit { Type.IsHarvester: true } harvester) harvester.ThreatenedUntil = Tick + ThreatTicks;
            if (mission != null && FindAny(attacker) is { } offender) fights.Add((attacker, offender.Owner, target.Owner));
        }
        if (hits.Count == 0) return;
        hits.Clear();
        foreach (Unit fake in units.Where(u => u.IsReplica && u.Health < u.ReplicaHealth).ToList()) Vanish(fake); // "can be revealed by shooting at it"
        foreach (Unit unit in units)
        {
            if (unit.Health > 0) continue;
            Vacate(unit, unit.Cell);
            if (unit.NextCell is { } next) Vacate(unit, next);
            events.Add(new Destroyed(unit));
            foreach (Unit inside in Inside(unit)) events.Add(new Destroyed(inside));
            if (unit.Type.DeathBlast is { } blast && !unit.Detonated && !unit.Swallowed) LayBomb(unit, blast, null); // lands in the next tick
        }
        foreach (Building building in buildings)
        {
            if (building.Health > 0) continue;
            foreach (Cell c in Footprint(building.Type, building.Origin)) Map.SetBuilding(c, 0, false);
            events.Add(new Destroyed(building));
        }
        units.RemoveAll(u => u.Health <= 0);
        if (buildings.RemoveAll(b => b.Health <= 0) > 0) CountPower();
        Promote();
    }

    /// <summary>Every other player is an enemy. Units are preferred to buildings, then the closest, then the lowest id.</summary>
    private Entity? NearestEnemyInRange(Entity shooter, (int X, int Y) from, Weapon weapon)
    {
        int owner = shooter.Owner;
        IEnumerable<Building> targets = IsScripted(owner) ? buildings.Where(b => b.Type.Weapon != null) : buildings;
        Entity? Closest(IEnumerable<Entity> candidates)
        {
            Entity? best = null;
            long bestDistance = long.MaxValue;
            foreach (Entity e in candidates)
            {
                if (AreAllies(e.Owner, owner) || !weapon.CanHit(e) || e is Building { Type.IsWall: true } || (e is Building && shooter is Unit { Type.Captures: true })) continue;
                long distance = DistanceSquared(from, e);
                if (distance >= bestDistance) continue;
                long reach = ReachOf(shooter, from, e, weapon);
                if (distance > reach * reach || !CanSee(owner, e)) continue;
                best = e;
                bestDistance = distance;
            }
            return best;
        }
        // Turning harvesters again and again would only keep everybody else from shooting them.
        if (weapon.LeechPerTick > 0 && Closest(units.Where(u => u.Larva == null && CanLeech(weapon, u))) is { } host) return host;
        if (weapon.DeviateTicks > 0) return Closest(units.Where(u => u.Type.Weapon != null && CanDeviate(weapon, u))) ?? Closest(units.Where(u => !CanDeviate(weapon, u))) ?? Closest(targets);
        return Closest(units) ?? Closest(worms.Where(w => w.CanBeHit)) ?? Closest(targets);
    }

    private static bool InRange((int X, int Y) from, Entity target, int range) =>
        DistanceSquared(from, target) <= (long)range * range;

    /// <summary>To a unit's position, or to the nearest point of a building's footprint.</summary>
    private static long DistanceSquared((int X, int Y) from, Entity target)
    {
        var to = NearestPoint(from, target);
        long dx = from.X - to.X, dy = from.Y - to.Y;
        return dx * dx + dy * dy;
    }

    /// <summary>The larger of the horizontal and vertical distance; never more than the real distance.</summary>
    private static int AxisDistance((int X, int Y) from, Entity target)
    {
        var to = NearestPoint(from, target);
        return Math.Max(Math.Abs(from.X - to.X), Math.Abs(from.Y - to.Y));
    }

    private static (int X, int Y) NearestPoint((int X, int Y) from, Entity target) => target switch
    {
        Unit u => u.Position,
        Worm w => w.Position,
        Building b => (Math.Clamp(from.X, b.Origin.X * CellSize, (b.Origin.X + b.Type.Width) * CellSize),
                       Math.Clamp(from.Y, b.Origin.Y * CellSize, (b.Origin.Y + b.Type.Height) * CellSize)),
        _ => throw new ArgumentException("Unknown entity."),
    };

    private Entity? FindEntity(int id) => (Entity?)units.Find(u => u.Id == id) ?? (Entity?)buildings.Find(b => b.Id == id) ?? worms.Find(w => w.Id == id && w.CanBeHit);

    // ---- Helpers ----

    private static (int X, int Y) Centre(Building b) =>
        ((2 * b.Origin.X + b.Type.Width) * CellSize / 2, (2 * b.Origin.Y + b.Type.Height) * CellSize / 2);
    private static (int X, int Y) Centre(Cell c) => (c.X * CellSize + CellSize / 2, c.Y * CellSize + CellSize / 2);

    /// <summary>Rechecks the terrain too: a building may have gone up since the path was found.</summary>
    private bool CanStep(Unit unit, Cell next)
    {
        MoveClass m = unit.Type.MoveClass;
        return Map.CanPass(next, m) && !IsOccupiedByOther(unit, next) &&
            Map.CanPass(new Cell(next.X, unit.Cell.Y), m) && Map.CanPass(new Cell(unit.Cell.X, next.Y), m);
    }

    private bool IsOccupiedByOther(Unit unit, Cell c) =>
        unit.Type.MoveClass != MoveClass.Air && OccupantAt(c) is var id && id != 0 && id != unit.Id && !CanRunOver(unit, c);

    /// <summary>Aircraft can share a tile, but should not end up inside each other.</summary>
    private bool IsCrowded(Unit unit, Cell c) => unit.Type.MoveClass.Flies &&
        units.Exists(u => u.Id != unit.Id && u.Type.MoveClass.Flies && (u.Target ?? u.Cell) == c);

    /// <summary>Occupied, or already claimed as another harvester's spice tile.</summary>
    private bool IsTaken(Unit unit, Cell c)
    {
        if (IsOccupiedByOther(unit, c)) return true;
        foreach (Unit other in AllUnits)
            if (other.Id != unit.Id && other.Activity == Activity.SeekingSpice && other.Target == c) return true;
        return false;
    }

    private bool IsDock(Cell c, int owner)
    {
        foreach (Building b in buildings)
            if (b.Owner == owner && b.DockCell == c) return true;
        return false;
    }

    private static void SetCourse(Unit unit, Activity activity, Cell target, List<Cell> path)
    {
        unit.Activity = activity;
        unit.Target = target;
        unit.Path = path;
        unit.PathIndex = 0;
        unit.BlockedTicks = 0;
        unit.RetryIn = 0;
    }

    private static void Halt(Unit unit)
    {
        int retry = unit.RetryIn;
        SetCourse(unit, Activity.Idle, unit.PathStart, new List<Cell>());
        unit.Target = null;
        unit.AttackTarget = 0;
        unit.Helipad = unit.ResumeTarget = unit.Passenger = unit.Patient = unit.Vehicle = 0;
        unit.RetryIn = retry;
    }

    private void Occupy(Unit unit, Cell c)
    {
        if (unit.Type.MoveClass == MoveClass.Air) return;
        occupant[Map.Index(c)] = unit.Id;
        soft[Map.Index(c)] = unit.Type.Crushable ? unit.Owner + 1 : 0;
    }

    private void Vacate(Unit unit, Cell c)
    {
        if (unit.Type.MoveClass == MoveClass.Air || occupant[Map.Index(c)] != unit.Id) return; // whoever ran him over is there already
        occupant[Map.Index(c)] = soft[Map.Index(c)] = 0;
    }

    private static IEnumerable<Cell> Footprint(BuildingType t, Cell origin)
    {
        for (int y = 0; y < t.Height; y++)
            for (int x = 0; x < t.Width; x++)
                yield return new Cell(origin.X + x, origin.Y + y);
    }

    /// <summary>FNV-1a hash of everything that can influence later ticks. Compare between peers or replays to find desyncs.</summary>
    public ulong StateHash()
    {
        ulong hash = 14695981039346656037;
        void Add(long value)
        {
            for (int i = 0; i < 64; i += 8) hash = unchecked((hash ^ (byte)(value >> i)) * 1099511628211);
        }
        void AddCell(Cell? c) => Add(c is { } v ? Map.Index(v) : -1);

        Add(Tick);
        Add(nextId);
        foreach (Player p in players) { Add(p.Credits); Add(p.TechLevel); }
        foreach (var (player, v) in visions)
        {
            Add(player); Add((long)v.Mode); Add(v.AllFrom);
            for (int i = 0; i < Map.CellCount; i++) hash = unchecked((hash ^ (byte)((v.Explored[i] ? 1 : 0) | (v.Visible[i] ? 2 : 0) | (v.Sky[i] ? 4 : 0))) * 1099511628211);
        }
        for (int i = 0; i < Map.CellCount; i++)
        {
            Cell c = Map.CellAt(i);
            Add((long)Map.SpiceAt(c) << 8 | (byte)Map.TerrainAt(c));
            Add(Map.BuildingAt(c));
            Add(occupant[i]);
        }
        foreach (Building b in buildings)
        {
            Add(b.Id); Add(b.Owner); Add(b.Health); Add(b.Progress); Add(b.Paid); Add(b.Charge);
            AddCell(b.Origin); AddCell(b.DockCell); AddCell(b.ExitCell); AddCell(b.Rally);
            Add(b.SetupLeft); Add(b.PackingLeft); AddCell(b.PackGoal);
            Add(b.Repairing ? 1 : 0); Add(b.SellingLeft);
            Add(b.Upgraded ? 1 : 0); Add(b.Upgrading ? 1 : 0); Add(b.UpgradeProgress); Add(b.UpgradePaid);
            Add(b.OwesUnit ? 1 : 0); Add(b.AttackTarget); Add(b.Reload); Add(b.Bearing);
            Add(b.Items.Count);
            foreach (int item in b.Items) Add(item);
            Add(b.SeenBy.Count);
            foreach (int p in b.SeenBy) Add(p);
        }
        foreach (Unit u in units) AddUnit(u);
        Add(falling.Count);
        foreach (Unit u in falling) AddUnit(u);
        Add(unchecked((long)chance));
        foreach (Worm w in worms)
        {
            Add(w.Id); Add((long)w.Kind); Add((long)w.Phase); Add(w.PhaseTicks); Add(w.LifeLeft); Add(w.Health); Add(w.Prey); Add(w.Reload); Add(w.RetryIn); Add(w.Progress);
            AddCell(w.Cell); AddCell(w.NextCell);
            foreach (Cell c in w.Path) AddCell(c);
        }
        foreach (Projectile p in projectiles)
        {
            Add(p.Id); Add(p.Owner); Add(p.Attacker); Add(p.Target); Add(p.Travelled);
            Add(p.Position.X); Add(p.Position.Y); Add(p.Aim.X); Add(p.Aim.Y);
            Add(p.Weapon.Damage); Add(p.Weapon.Speed);
            foreach (int id in p.Pierced) Add(id);
        }
        foreach (var (player, t) in trades)
        {
            Add(player); Add((long)t.Phase); Add(t.TicksLeft); Add(t.Starport);
            foreach (int n in t.Percents) Add(n);
            foreach (int n in t.Stocks) Add(n);
            foreach (var (item, paid) in t.Items) { Add(item); Add(paid); }
        }
        foreach (Strike s in strikes) { Add(s.Id); Add(s.Owner); Add(s.Aim.X); Add(s.Aim.Y); Add(s.TicksLeft); }
        foreach (long value in MissionState()) Add(value);
        foreach (Pool p in pools)
        {
            Add(p.Id); Add(p.Owner); Add(p.Position.X); Add(p.Position.Y); Add(p.TicksLeft); Add(p.IsBurning ? 1 : 0);
        }
        return hash;

        void AddUnit(Unit u)
        {
            Add(u.Id); Add(u.Owner); Add((long)u.Activity); Add(u.Cargo); Add(u.Progress);
            Add(u.Home); Add(u.Experience); Add(u.Level); Add(u.DeviatedUntil); Add(u.PinnedUntil); Add(u.PanicUntil); Add(u.MadUntil); Add(u.Fear.X); Add(u.Fear.Y); Add(u.IsDugIn ? 1 : 0); Add(u.DigLeft); Add(u.Health); Add(u.Shield); Add(u.Reload); Add(u.SecondReload); Add(u.Bearing); Add(u.AttackTarget); Add(u.Pursue ? 1 : 0);
            Add(u.Upgraded ? 1 : 0); Add(u.Ammo); Add(u.Helipad); Add(u.ResumeTarget);
            Add(u.BlockedTicks); Add(u.RetryIn); Add(u.AutoHarvest ? 1 : 0);
            AddCell(u.Cell); AddCell(u.NextCell); AddCell(u.Target);
            Add(u.Path.Count - u.PathIndex);
            for (int i = u.PathIndex; i < u.Path.Count; i++) AddCell(u.Path[i]);
            Add(u.IsHidden ? 1 : 0); Add(u.Exposed); Add(u.Passenger); Add(u.Patient); Add(u.ThreatenedUntil); Add(u.Load != null ? 1 : 0);
            if (u.Load != null) AddUnit(u.Load);
            Add(u.Vehicle); Add(u.SlowedUntil); Add(u.Larva != null ? u.LarvaOwner : -1); Add(u.LarvaLeft); Add(u.ReplicaUntil); Add(u.Projector); Add(u.AsleepUntil); Add(u.IsRiding ? 1 : 0); Add(u.RideLeft); Add(u.HealthOnFoot); Add(u.Riders.Count);
            foreach (Unit rider in u.Riders) AddUnit(rider);
        }
    }
}
