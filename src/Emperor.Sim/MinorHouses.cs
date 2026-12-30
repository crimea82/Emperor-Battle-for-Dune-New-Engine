namespace Emperor.Sim;

/// <summary>Tells a projector to make a likeness of a unit, anybody's.</summary>
public sealed record ProjectCommand(int Player, int Unit, int Target) : UnitCommand(Player, Unit);
/// <summary>Folds space: the unit is at the goal at once, and sleeps there for a while.</summary>
public sealed record TeleportCommand(int Player, int Unit, Cell Goal) : UnitCommand(Player, Unit);

/// <summary>A soldier has been turned into one of those who touched him.</summary>
public sealed record Infected(Unit From, Unit To) : SimEvent;
/// <summary>A larva has eaten its way through a vehicle.</summary>
public sealed record Hatched(Unit Unit) : SimEvent;
public sealed record Teleported(Unit Unit, Cell From) : SimEvent;
/// <summary>A likeness is gone.</summary>
public sealed record Vanished(Unit Unit) : SimEvent;
/// <summary>Has climbed on a worm, or off it.</summary>
public sealed record Mounted(Unit Unit) : SimEvent;

/// <summary>What only the units of the minor houses can do.</summary>
public sealed partial class World
{
    public const int LarvaHealth = 200;       // Leech_B in the original rules
    private const int LarvaInterval = 5;      // bites every so often, and all the harder
    public const int ProjectTicks = 20;       // ReplicaProjectionTime in the original rules
    private const int RepelRadius = 6 * CellSize; // around units that worms cannot stand; our own choice
    private const int TeleportSearch = 4;     // tiles around the goal in which it looks for a free one; our own choice

    private readonly List<(Unit Victim, int Owner, UnitType By, bool Larva)> leeched = new();
    private readonly List<(Unit Projector, UnitType Of, int Health)> projections = new();

    public static bool CanLeech(Weapon weapon, Entity target) => weapon.LeechPerTick > 0 && target is Unit { Type: { CanBeLeeched: true, MoveClass.Flies: false } type, IsReplica: false } && type.OnFoot == weapon.LeechesInfantry;

    public bool IsAsleep(Unit unit) => unit.AsleepUntil > Tick;

    /// <summary>After the damage of a tick: infects soldiers, puts larvae on vehicles, and lets those hatch whose host is dead.</summary>
    private void Leech()
    {
        foreach (var (victim, owner, by, larva) in leeched)
        {
            if (!units.Contains(victim)) continue;
            if (larva)
            {
                if (victim.Larva == null) (victim.Larva, victim.LarvaOwner, victim.LarvaLeft) = (by, owner, LarvaHealth);
                continue;
            }
            Remove(victim);
            Unit born = AddUnit(players[owner], by, victim.NextCell ?? victim.Cell);
            events.Add(new Infected(victim, born));
        }
        leeched.Clear();
        foreach (var (unit, of, health) in projections)
            if (units.Contains(unit)) Appear(unit, of, health);
        projections.Clear();
        foreach (Unit u in units)
            if (u.Larva != null && (Tick + u.Id) % LarvaInterval == 0) hits.Add((u.Id, u.LarvaPerTick * LarvaInterval, 0));
        foreach (Destroyed gone in events.OfType<Destroyed>().ToList())
            if (gone.Entity is Unit { Larva: { } larva } host && OccupantAt(host.Cell) == 0 && Map.CanPass(host.Cell, larva.MoveClass)) events.Add(new Hatched(AddUnit(players[host.LarvaOwner], larva, host.Cell)));
        foreach (Unit u in units.Where(u => u.IsReplica && Tick >= u.ReplicaUntil).ToList()) Vanish(u);
    }

    private void Remove(Unit unit)
    {
        Vacate(unit, unit.Cell);
        if (unit.NextCell is { } next) Vacate(unit, next);
        units.Remove(unit);
    }

    /// <summary>Shots at the host hit the larva too.</summary>
    private static void HurtLarva(Unit host, int damage)
    {
        if (host.Larva != null && (host.LarvaLeft -= damage) <= 0) host.Larva = null;
    }

    // ---- Likenesses ----

    public bool CanProject(Unit projector, Unit target) => projector.Type.ReplicaTicks > 0 && target != projector && !target.Type.MoveClass.Flies && !target.IsReplica && CanSee(projector.Owner, target);

    /// <summary>It looks and drives like the original, and even shoots, but none of it does any harm. Nothing else of what the original can do is left.</summary>
    private static UnitType Hollow(UnitType type)
    {
        static Weapon? Harmless(Weapon? w) => w == null ? null : w with { Damage = 0, DeviateTicks = 0, LeechPerTick = 0, Pool = null, Ignites = false };
        return new UnitType(type.Name, type.MoveClass, type.Speed, MaxHealth: type.MaxHealth, Armour: type.Armour, Weapon: Harmless(type.Weapon), Second: Harmless(type.Second), Size: type.Size,
            CanBeRepaired: false, CanBeDeviated: false, Spared: true, SightRange: type.SightRange, HeightBonus: type.HeightBonus, Crushable: type.Crushable, CanBeLeeched: false, IsHollow: true);
    }

    private void Project(Unit unit)
    {
        if (units.Find(u => u.Id == unit.Patient) is not { } target || !CanProject(unit, target))
        {
            Halt(unit);
            return;
        }
        int range = unit.Type.ProjectRange;
        if (!InRange(Centre(unit.PathStart), target, range))
        {
            unit.Reload = ProjectTicks;
            if (unit.RetryIn > 0) unit.RetryIn--;
            else Chase(unit, target, range, c => InRange(Centre(c), target, range));
            return;
        }
        unit.Path.Clear();
        unit.PathIndex = 0;
        if (unit.NextCell != null || unit.Reload > 0) return; // Reload is counted down by Think
        Halt(unit);
        projections.Add((unit, target.BaseType, target.Health)); // this is called while going through all units
    }

    private void Appear(Unit unit, UnitType of, int health)
    {
        UnitType hollow = Hollow(of);
        if (pathfinder.FindNearest(unit.Cell, c => OccupantAt(c) == 0 && Map.CanPass(c, hollow.MoveClass), MoveClass.Air) is not { } way || way.Count == 0) return;
        foreach (Unit old in units.Where(u => u.IsReplica && u.Projector == unit.Id).ToList()) Vanish(old); // one at a time; our own choice
        Unit replica = AddUnit(players[unit.Owner], hollow, way[^1]);
        (replica.ReplicaUntil, replica.Projector) = (Tick + unit.Type.ReplicaTicks, unit.Id);
        replica.Health = replica.ReplicaHealth = Math.Min(health, hollow.MaxHealth);
    }

    private void Vanish(Unit replica)
    {
        Remove(replica);
        events.Add(new Vanished(replica));
    }

    // ---- Folding space ----

    private void Teleport(Unit unit, Cell goal)
    {
        if (unit.Type.TeleportSleep == 0 || IsAsleep(unit) || IsHeld(unit) || !Map.Contains(goal) || !IsExplored(unit.Owner, goal)) return;
        Cell? place = Placement.Around(goal, TeleportSearch).Where(c => Map.CanPass(c, unit.Type.MoveClass) && OccupantAt(c) == 0).Cast<Cell?>().FirstOrDefault();
        if (place is not { } there) return;
        Cell from = unit.Cell;
        Vacate(unit, unit.Cell);
        if (unit.NextCell is { } next) Vacate(unit, next);
        unit.NextCell = null;
        unit.Progress = 0;
        unit.Cell = there;
        Occupy(unit, there);
        Halt(unit);
        unit.AsleepUntil = Tick + unit.Type.TeleportSleep;
        events.Add(new Teleported(unit, from));
    }

    // ---- Riding worms ----

    public bool CanCallWorm(Unit unit) => unit.BaseType.Mount != null && !unit.IsRiding && Map.TerrainAt(unit.PathStart) == Terrain.Sand;

    /// <summary>Up for a while, with the worm's health and teeth; then down again as he was before.</summary>
    private void Mount(Unit unit)
    {
        unit.IsRiding = !unit.IsRiding;
        UnitType before = unit.Type;
        Vacate(unit, unit.Cell);
        unit.Type = TypeOf(unit, unit.Level);
        Occupy(unit, unit.Cell);
        if (unit.IsRiding) (unit.HealthOnFoot, unit.Health, unit.RideLeft) = (unit.Health, unit.Type.MaxHealth, unit.BaseType.RideTicks);
        else (unit.Health, unit.RideLeft) = (Math.Max(1, unit.HealthOnFoot), 0);
        unit.Reload = unit.SecondReload = 0;
        Halt(unit);
        if (before != unit.Type) events.Add(new Mounted(unit));
    }

    /// <summary>True if there is nothing else to decide for this unit.</summary>
    private bool Ride(Unit unit)
    {
        if (unit.IsRiding)
        {
            if (unit.RideLeft > 0) unit.RideLeft--;
            if (unit.NextCell != null || (unit.RideLeft > 0 && unit.Activity != Activity.Deploying)) return false;
            Mount(unit);
            return true;
        }
        if (unit.Activity != Activity.Deploying || unit.BaseType.Mount == null) return false;
        if (unit.NextCell != null || --unit.RetryIn > 0) return true;
        Mount(unit);
        return true;
    }
}
