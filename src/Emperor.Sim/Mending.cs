namespace Emperor.Sim;

/// <summary>Repair vehicles. Speed as for buildings, from the original rules; found no price there, so it costs nothing.</summary>
public sealed partial class World
{
    private const int MendReach = 2;   // tiles; our own choice
    private const int MendRadius = 10; // tiles in which it looks for work; RepairTileRange in the original rules
    private const int MendGiveUp = 100;

    public static bool CanMend(Unit repairer, Unit target) => repairer.Type.Repairs && target.Id != repairer.Id && target.Owner == repairer.Owner &&
        target.Type.CanBeRepaired && (target.Health < target.Type.MaxHealth || target.Larva != null);

    /// <summary>Whether there is anything left to decide for the repair vehicle this tick.</summary>
    private bool Mend(Unit unit)
    {
        if (unit.Activity == Activity.Idle)
        {
            if (unit.RetryIn > 0) unit.RetryIn--;
            else if ((Tick + unit.Id) % GuardInterval == 0 && units.Where(u => CanMend(unit, u) && u.NextCell == null && Tiles(unit.Cell, u.Cell) <= MendRadius)
                         .MinBy(u => (Tiles(unit.Cell, u.Cell), u.Id)) is { } near) StartMending(unit, near, ordered: false);
            return true;
        }
        if (unit.Activity != Activity.Repairing) return false;
        if (units.Find(u => u.Id == unit.Patient) is not { } target || !CanMend(unit, target) || (!unit.Pursue && Tiles(unit.Cell, target.Cell) > MendRadius))
        {
            Halt(unit);
            return true;
        }
        if (Tiles(unit.PathStart, target.Cell) <= MendReach)
        {
            unit.Path.Clear();
            unit.PathIndex = 0;
            unit.RetryIn = 0;
            if (IsMending(unit, target)) target.Larva = null; // pulled out at once
            if (IsMending(unit, target) && Tick % RepairInterval == 0) target.Health = Math.Min(target.Type.MaxHealth, target.Health + RepairStep);
            return true;
        }
        if (unit.RetryIn > 0)
        {
            unit.RetryIn--;
            return true;
        }
        if (unit.HasPath && unit.Target is { } end && Tiles(end, target.Cell) <= MendReach)
        {
            unit.RetryIn = ChaseInterval; // still going to the right place
            return true;
        }
        if (searches++ >= SearchesPerTick) return true;
        bool Blocked(Cell c) => IsOccupiedByOther(unit, c);
        var path = pathfinder.FindNearest(unit.PathStart, c => Tiles(c, target.Cell) <= MendReach && !Blocked(c), unit.Type.MoveClass, Blocked,
            c => Math.Max(0, Tiles(c, target.Cell) - MendReach) * Pathfinder.Straight);
        if (path is not { Count: > 0 })
        {
            Halt(unit);
            unit.RetryIn = MendGiveUp;
            return true;
        }
        SetCourse(unit, Activity.Repairing, path[^1], path);
        unit.RetryIn = ChaseInterval;
        return true;
    }

    /// <summary>In place and at work, as opposed to on the way.</summary>
    public static bool IsMending(Unit unit, Unit target) => unit.Activity == Activity.Repairing && unit.Patient == target.Id && unit.NextCell == null &&
        Tiles(unit.Cell, target.Cell) <= MendReach;

    private static void StartMending(Unit unit, Unit target, bool ordered)
    {
        Halt(unit);
        unit.Activity = Activity.Repairing;
        unit.Patient = target.Id;
        unit.Pursue = ordered;
        unit.RetryIn = 0;
    }
}
