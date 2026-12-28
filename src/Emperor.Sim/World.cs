namespace Emperor.Sim;

/// <summary>
/// The whole game state. Advances only through <see cref="Step"/>, one fixed tick at a time, using integers only.
/// Entities are always processed in id order.
/// </summary>
public sealed class World
{
    public const int CellSize = 1024;
    public const int CreditsPerSpice = 1; // placeholder until the original rules are imported

    public const int MaxQueue = 10;
    private const int MaxExitDistance = 3; // how far from a blocked exit a new unit may appear, in tiles
    private const int RepathAfter = 10;   // ticks blocked before looking for a way around
    private const int GiveUpAfter = 60;   // ticks blocked before a move order ends
    private const int RetryInterval = 30; // ticks between attempts when a harvester has nowhere to go

    private const int ChaseInterval = 10; // ticks between path updates while pursuing a target
    private const int SearchesPerTick = 4; // chases and detours beyond this wait for the next tick
    private const int GuardInterval = 8;  // ticks between an idle unit's looks for enemies

    private readonly List<(int Target, int Damage)> hits = new(); // this tick's damage, applied after everyone has acted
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
        pathfinder = new Pathfinder(map);
    }

    // ---- Setup ----

    public Player AddPlayer(long credits = 0)
    {
        var player = new Player { Id = players.Count, Credits = credits };
        players.Add(player);
        return player;
    }

    public Unit AddUnit(Player owner, UnitType type, Cell cell)
    {
        if (!Map.CanPass(cell, type.MoveClass) || (type.MoveClass != MoveClass.Air && OccupantAt(cell) != 0))
            throw new InvalidOperationException($"Cannot place {type.Name} at {cell}.");
        var unit = new Unit { Id = nextId++, Owner = owner.Id, Type = type, Cell = cell, Health = type.MaxHealth, AutoHarvest = type.IsHarvester };
        units.Add(unit);
        Occupy(unit, cell);
        return unit;
    }

    public bool CanPlace(BuildingType type, Cell origin)
    {
        foreach (Cell c in Footprint(type, origin))
            if (!Map.IsBuildable(c) || OccupantAt(c) != 0) return false;
        foreach (Building b in buildings)
            if ((b.DockCell is { } d && Covers(type, origin, d)) || (b.ExitCell is { } e && Covers(type, origin, e))) return false;
        return IsOpen(type.Dock) && IsOpen(type.Exit);

        bool IsOpen(Cell? door) => door is not { } c ||
            (!type.Blocks(c.X, c.Y) && Map.CanPass(new Cell(origin.X + c.X, origin.Y + c.Y), MoveClass.Vehicle));
    }

    public Building AddBuilding(Player owner, BuildingType type, Cell origin)
    {
        if (type.Produces != null && type.Exit == null) throw new ArgumentException($"{type.Name} produces units but has no exit.");
        if (!CanPlace(type, origin)) throw new InvalidOperationException($"Cannot place {type.Name} at {origin}.");
        var building = new Building { Id = nextId++, Owner = owner.Id, Type = type, Origin = origin, Health = type.MaxHealth };
        buildings.Add(building);
        foreach (Cell c in Footprint(type, origin)) Map.SetBuilding(c, building.Id, type.Blocks(c.X - origin.X, c.Y - origin.Y));
        return building;
    }

    public int OccupantAt(Cell c) => occupant[Map.Index(c)];

    // ---- Simulation ----

    /// <summary>Applies the commands in the given order, then advances one tick.</summary>
    public void Step(IEnumerable<Command>? commands = null)
    {
        events.Clear();
        searches = 0;
        if (commands != null)
            foreach (Command command in commands) Apply(command);
        foreach (Unit unit in units)
        {
            Think(unit);
            Move(unit);
        }
        foreach (Building building in buildings) Produce(building);
        ApplyHits();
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
        if (building == null || building.Owner != command.Player || building.Type.Produces is not { } produces) return;
        switch (command)
        {
            case TrainCommand train when train.Item >= 0 && train.Item < produces.Count && building.Items.Count < MaxQueue:
                building.Items.Add(train.Item);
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
        if (unit == null || unit.Owner != command.Player) return;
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
                if (unit.Type.Weapon is not { } weapon || FindEntity(attack.Target) is not { } target ||
                    target.Owner == unit.Owner || !weapon.CanHit(target)) return;
                Halt(unit);
                unit.AutoHarvest = false;
                Engage(unit, target, pursue: true);
                break;
            case HarvestCommand when unit.Type.IsHarvester:
                Halt(unit);
                unit.AutoHarvest = true;
                break;
            case StopCommand:
                Halt(unit);
                unit.AutoHarvest = false;
                break;
        }
    }

    private void Think(Unit unit)
    {
        if (unit.Reload > 0) unit.Reload--;
        if (unit.Activity == Activity.Attacking)
        {
            Attack(unit);
            return;
        }
        if (unit.NextCell != null) return; // other decisions are made on tile centres
        bool arrived = unit.Cell == unit.Target;
        switch (unit.Activity)
        {
            case Activity.Moving when arrived || unit.BlockedTicks >= GiveUpAfter:
                Halt(unit);
                break;
            case Activity.Idle when unit.AutoHarvest:
                if (unit.RetryIn > 0) unit.RetryIn--;
                else PlanHarvest(unit);
                break;
            case Activity.Idle when unit.Type.Weapon != null && (Tick + unit.Id) % GuardInterval == 0:
                if (NearestEnemyInRange(unit) is { } enemy) Engage(unit, enemy, pursue: false);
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

    /// <summary>Full: go and unload. Otherwise: nearest free spice, else unload what we have, else clear the dock.</summary>
    private void PlanHarvest(Unit unit)
    {
        if (unit.Cargo < unit.Type.SpiceCapacity)
        {
            var toSpice = pathfinder.FindNearest(unit.Cell, c => Map.SpiceAt(c) > 0 && !IsTaken(unit, c), unit.Type.MoveClass);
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
        int budget = unit.Type.Speed * 100 / TerrainRules.Cost(Map.TerrainAt(unit.NextCell!.Value), unit.Type.MoveClass);
        unit.Progress += Math.Max(1, budget);
        while (unit.NextCell is { } next && unit.Progress >= unit.StepLength)
        {
            int left = unit.Progress - unit.StepLength;
            Vacate(unit, unit.Cell);
            unit.Cell = next;
            unit.NextCell = null;
            unit.Progress = 0;
            // Carry the remainder into the next tile so that speed does not depend on tile boundaries.
            if (TryStartStep(unit)) unit.Progress = left;
        }
    }

    private bool TryStartStep(Unit unit)
    {
        if (!unit.HasPath) return false;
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
        Occupy(unit, next);
        return true;
    }

    // ---- Production ----

    /// <summary>The price is paid bit by bit while building; work halts while the player cannot afford the next bit.</summary>
    private void Produce(Building building)
    {
        if (building.Items.Count == 0) return;
        UnitType type = building.Type.Produces![building.Items[0]];
        int total = Math.Max(1, type.BuildTicks);
        if (building.Progress < total)
        {
            Player player = players[building.Owner];
            int due = (int)((long)type.Cost * (building.Progress + 1) / total) - building.Paid;
            if (player.Credits < due) return;
            player.Credits -= due;
            building.Paid += due;
            building.Progress++;
        }
        if (building.Progress < total || !TryDeliver(building, type)) return; // waits for room at the exit
        building.Items.RemoveAt(0);
        building.Progress = building.Paid = 0;
    }

    private bool TryDeliver(Building building, UnitType type)
    {
        bool IsFree(Cell c) => (type.MoveClass == MoveClass.Air || OccupantAt(c) == 0) && !buildings.Exists(b => b.DockCell == c);
        Cell exit = building.ExitCell!.Value;
        var way = pathfinder.FindNearest(exit, IsFree, type.MoveClass);
        if (way == null || way.Count > MaxExitDistance) return false;
        Unit unit = AddUnit(players[building.Owner], type, way.Count > 0 ? way[^1] : exit);
        // New harvesters start working on their own instead.
        if (building.Rally is { } rally && !type.IsHarvester &&
            pathfinder.FindPath(unit.Cell, rally, type.MoveClass) is { } path)
            SetCourse(unit, Activity.Moving, rally, path);
        return true;
    }

    // ---- Combat ----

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
        if (FindEntity(unit.AttackTarget) is not { } target)
        {
            Halt(unit);
            return;
        }
        Weapon weapon = unit.Type.Weapon!;
        if (InRange(unit.Position, target, weapon.Range))
        {
            unit.Path.Clear();
            unit.PathIndex = 0;
            unit.RetryIn = 0;
            if (unit.NextCell != null || unit.Reload > 0) return; // fires standing still only
            unit.Reload = weapon.ReloadTicks;
            hits.Add((target.Id, weapon.DamageTo(target.Armour)));
            events.Add(new ShotFired(unit.Id, target.Id));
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
        if (unit.HasPath && unit.Target is { } end && InRange(Centre(end), target, weapon.Range))
        {
            unit.RetryIn = ChaseInterval; // the way we are going still leads into range
            return;
        }
        if (searches++ >= SearchesPerTick) return;
        bool Blocked(Cell c) => IsOccupiedByOther(unit, c);
        var path = pathfinder.FindNearest(unit.PathStart, c => InRange(Centre(c), target, weapon.Range) && !Blocked(c), unit.Type.MoveClass, Blocked,
            c => Math.Max(0, AxisDistance(Centre(c), target) - weapon.Range) * Pathfinder.Straight / CellSize);
        SetCourse(unit, Activity.Attacking, path is { Count: > 0 } ? path[^1] : unit.PathStart, path ?? new List<Cell>());
        unit.RetryIn = path == null ? RetryInterval : ChaseInterval; // a failed search is the expensive kind
    }

    /// <summary>All of a tick's damage lands at once, so shooting first in id order gives no advantage.</summary>
    private void ApplyHits()
    {
        foreach (var (id, damage) in hits)
            if (FindEntity(id) is { } target) target.Health = Math.Max(0, target.Health - damage);
        if (hits.Count == 0) return;
        hits.Clear();
        foreach (Unit unit in units)
        {
            if (unit.Health > 0) continue;
            Vacate(unit, unit.Cell);
            if (unit.NextCell is { } next) Vacate(unit, next);
            events.Add(new Destroyed(unit));
        }
        foreach (Building building in buildings)
        {
            if (building.Health > 0) continue;
            foreach (Cell c in Footprint(building.Type, building.Origin)) Map.SetBuilding(c, 0, false);
            events.Add(new Destroyed(building));
        }
        units.RemoveAll(u => u.Health <= 0);
        buildings.RemoveAll(b => b.Health <= 0);
    }

    /// <summary>Every other player is an enemy. Units are preferred to buildings, then the closest, then the lowest id.</summary>
    private Entity? NearestEnemyInRange(Unit unit)
    {
        Weapon weapon = unit.Type.Weapon!;
        Entity? Closest(IEnumerable<Entity> candidates)
        {
            Entity? best = null;
            long bestDistance = (long)weapon.Range * weapon.Range;
            foreach (Entity e in candidates)
            {
                if (e.Owner == unit.Owner || !weapon.CanHit(e)) continue;
                long distance = DistanceSquared(unit.Position, e);
                if (distance > bestDistance || (best != null && distance == bestDistance)) continue;
                best = e;
                bestDistance = distance;
            }
            return best;
        }
        return Closest(units) ?? Closest(buildings);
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
        Building b => (Math.Clamp(from.X, b.Origin.X * CellSize, (b.Origin.X + b.Type.Width) * CellSize),
                       Math.Clamp(from.Y, b.Origin.Y * CellSize, (b.Origin.Y + b.Type.Height) * CellSize)),
        _ => throw new ArgumentException("Unknown entity."),
    };

    private Entity? FindEntity(int id) => (Entity?)units.Find(u => u.Id == id) ?? buildings.Find(b => b.Id == id);

    // ---- Helpers ----

    private static (int X, int Y) Centre(Cell c) => (c.X * CellSize + CellSize / 2, c.Y * CellSize + CellSize / 2);

    /// <summary>Rechecks the terrain too: a building may have gone up since the path was found.</summary>
    private bool CanStep(Unit unit, Cell next)
    {
        MoveClass m = unit.Type.MoveClass;
        return Map.CanPass(next, m) && !IsOccupiedByOther(unit, next) &&
            Map.CanPass(new Cell(next.X, unit.Cell.Y), m) && Map.CanPass(new Cell(unit.Cell.X, next.Y), m);
    }

    private bool IsOccupiedByOther(Unit unit, Cell c) =>
        unit.Type.MoveClass != MoveClass.Air && OccupantAt(c) is var id && id != 0 && id != unit.Id;

    /// <summary>Occupied, or already claimed as another harvester's spice tile.</summary>
    private bool IsTaken(Unit unit, Cell c)
    {
        if (IsOccupiedByOther(unit, c)) return true;
        foreach (Unit other in units)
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
        unit.RetryIn = retry;
    }

    private void Occupy(Unit unit, Cell c)
    {
        if (unit.Type.MoveClass != MoveClass.Air) occupant[Map.Index(c)] = unit.Id;
    }

    private void Vacate(Unit unit, Cell c)
    {
        if (unit.Type.MoveClass != MoveClass.Air) occupant[Map.Index(c)] = 0;
    }

    private static bool Covers(BuildingType t, Cell origin, Cell c) =>
        c.X >= origin.X && c.Y >= origin.Y && c.X < origin.X + t.Width && c.Y < origin.Y + t.Height;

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
        foreach (Player p in players) Add(p.Credits);
        for (int i = 0; i < Map.CellCount; i++)
        {
            Cell c = Map.CellAt(i);
            Add((long)Map.SpiceAt(c) << 8 | (byte)Map.TerrainAt(c));
            Add(Map.BuildingAt(c));
            Add(occupant[i]);
        }
        foreach (Building b in buildings)
        {
            Add(b.Id); Add(b.Owner); Add(b.Health); Add(b.Progress); Add(b.Paid);
            AddCell(b.Origin); AddCell(b.DockCell); AddCell(b.ExitCell); AddCell(b.Rally);
            Add(b.Items.Count);
            foreach (int item in b.Items) Add(item);
        }
        foreach (Unit u in units)
        {
            Add(u.Id); Add(u.Owner); Add((long)u.Activity); Add(u.Cargo); Add(u.Progress);
            Add(u.Health); Add(u.Reload); Add(u.AttackTarget); Add(u.Pursue ? 1 : 0);
            Add(u.BlockedTicks); Add(u.RetryIn); Add(u.AutoHarvest ? 1 : 0);
            AddCell(u.Cell); AddCell(u.NextCell); AddCell(u.Target);
            Add(u.Path.Count - u.PathIndex);
            for (int i = u.PathIndex; i < u.Path.Count; i++) AddCell(u.Path[i]);
        }
        return hash;
    }
}
