namespace Emperor.Sim;

/// <summary>Carryalls. What is carried leaves the map: it cannot be shot at, seen or given orders until it is set down.</summary>
public sealed partial class World
{
    private const int LiftTicks = 30;         // to pick up or set down; our own choice
    private const int EnemyLiftTicks = 60;    // AdvCarryallPickupEnemyDelay in the original rules
    private const int MinCarryDistance = 10;  // tiles; MinCarryTileDist in the original rules
    private const int HoldDistance = 3;       // tiles at which our own units stop and wait for the carryall
    private const int ThreatTicks = 200;      // how long a harvester that was hit wants to get away
    private const int CarryInterval = 10;

    /// <summary>Everything a player has, including what is being carried and who hangs on a parachute.</summary>
    public IEnumerable<Unit> AllUnits => units.Concat(units.SelectMany(Inside)).Concat(falling);

    private static int Tiles(Cell a, Cell b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    /// <summary>All that a unit carries, however deep.</summary>
    private static IEnumerable<Unit> Inside(Unit unit) => unit.Load is { } load ? Inside(load).Prepend(load) : unit.Riders;

    public static bool CanLift(Unit target) => !target.Type.MoveClass.Flies && target.Activity != Activity.Deploying && !target.Detonated && !target.IsRiding && !IsRooted(target);

    /// <summary>A carryall is about to take this unit, so it stays where it is.</summary>
    private bool IsHeld(Unit unit) => !unit.Type.MoveClass.Flies &&
        units.Exists(c => c.Passenger == unit.Id && Tiles(c.Cell, unit.Cell) <= (c.Owner == unit.Owner ? HoldDistance : 1));

    /// <summary>Whether there is anything left to decide for the carryall this tick.</summary>
    private bool Carry(Unit unit)
    {
        bool onItsOwn = unit.Type.Carries == Carries.Harvesters;
        switch (unit.Activity)
        {
            case Activity.Fetching or Activity.Lifting:
                if (units.Find(u => u.Id == unit.Passenger) is not { } target || !CanLift(target) || !CanSee(unit.Owner, target) || (onItsOwn && !WantsLift(target, HoldDistance)))
                {
                    Halt(unit);
                    return true;
                }
                if (unit.Activity == Activity.Lifting)
                {
                    if (unit.RetryIn > 0) unit.RetryIn--;
                }
                else if (unit.NextCell == null && target.NextCell == null && unit.Cell == target.Cell)
                {
                    SetCourse(unit, Activity.Lifting, unit.Cell, new List<Cell>());
                    unit.RetryIn = target.Owner == unit.Owner ? LiftTicks : EnemyLiftTicks;
                }
                else if (unit.Target != target.PathStart)
                    SetCourse(unit, Activity.Fetching, target.PathStart, pathfinder.FindPath(unit.PathStart, target.PathStart, unit.Type.MoveClass) ?? new List<Cell>());
                return true;
            case Activity.Carrying when unit.NextCell == null && unit.Cell == unit.Target:
                if (CanLand(unit.Load!, unit.Cell))
                {
                    SetCourse(unit, Activity.Lowering, unit.Cell, new List<Cell>());
                    unit.RetryIn = LiftTicks;
                }
                else Deliver(unit, unit.Cell);
                return true;
            case Activity.Lowering:
                if (unit.RetryIn > 0) unit.RetryIn--;
                return true;
            case Activity.Idle when unit.Load != null && onItsOwn: // there was no room
                if (unit.RetryIn > 0) unit.RetryIn--;
                else Deliver(unit, unit.Load.Target ?? unit.Cell);
                return true;
            case Activity.Idle when onItsOwn && (Tick + unit.Id) % CarryInterval == 0:
                Unit? best = null;
                foreach (Unit u in units)
                {
                    if (u.Owner != unit.Owner || !WantsLift(u, MinCarryDistance) || units.Exists(c => c.Passenger == u.Id)) continue;
                    if (best == null || Order(u).CompareTo(Order(best)) < 0) best = u;
                }
                if (best != null) Fetch(unit, best);
                return true;
        }
        return false;

        (int, int, int) Order(Unit u) => (IsThreatened(u) ? 0 : 1, Tiles(unit.Cell, u.Cell), u.Id);
    }

    private void Fetch(Unit unit, Unit target)
    {
        Halt(unit);
        SetCourse(unit, Activity.Fetching, target.PathStart, pathfinder.FindPath(unit.PathStart, target.PathStart, unit.Type.MoveClass) ?? new List<Cell>());
        unit.Passenger = target.Id;
    }

    private bool IsThreatened(Unit unit) => Tick < unit.ThreatenedUntil;

    /// <summary>Harvesters with a long way to go, or under fire away from home.</summary>
    private bool WantsLift(Unit unit, int distance)
    {
        if (!unit.AutoHarvest || unit.Activity is not (Activity.SeekingSpice or Activity.Returning or Activity.Harvesting)) return false;
        if (unit.Activity != Activity.Harvesting && unit.Path.Count - unit.PathIndex > distance) return true;
        return IsThreatened(unit) && NearestDock(unit) is { } dock && Tiles(unit.Cell, dock) > distance;
    }

    private Cell? NearestDock(Unit unit)
    {
        Cell? best = null;
        foreach (Building b in buildings)
            if (b.Owner == unit.Owner && b.SellingLeft == 0 && b.DockCell is { } dock && (best is not { } c || Tiles(unit.Cell, dock) < Tiles(unit.Cell, c))) best = dock;
        return best;
    }

    private bool CanLand(Unit load, Cell c) => Map.CanPass(c, load.Type.MoveClass) && OccupantAt(c) == 0 &&
        !buildings.Exists(b => b.DockCell == c && !(load.Activity == Activity.Returning && b.Owner == load.Owner));

    /// <summary>Flies to the free tile closest to the goal, by a way that the unit could go itself if possible.</summary>
    private void Deliver(Unit unit, Cell goal)
    {
        Unit load = unit.Load!;
        List<Cell>? way = Map.CanPass(goal, load.Type.MoveClass) ? pathfinder.FindNearest(goal, c => CanLand(load, c), load.Type.MoveClass) : null;
        way ??= pathfinder.FindNearest(goal, c => CanLand(load, c), MoveClass.Air);
        if (way == null)
        {
            Halt(unit);
            unit.RetryIn = RetryInterval;
            return;
        }
        Cell place = way.Count > 0 ? way[^1] : goal;
        SetCourse(unit, Activity.Carrying, place, pathfinder.FindPath(unit.PathStart, place, unit.Type.MoveClass) ?? new List<Cell>());
    }

    /// <summary>Runs after all units have moved, because it takes units off the map and puts them back.</summary>
    private void LiftAndLand()
    {
        for (int i = units.Count - 1; i >= 0; i--)
        {
            Unit unit = units[i];
            if (unit.RetryIn > 0) continue;
            // Checked again: it may have been taken by another carryall, or have been given other orders.
            if (unit.Activity == Activity.Lifting && units.Find(u => u.Id == unit.Passenger) is { NextCell: null } target && target.Cell == unit.Cell && CanLift(target))
            {
                Vacate(target, target.Cell);
                units.Remove(target);
                unit.Load = target;
                Expose(target, StealthDelay);
                bool flee = IsThreatened(target);
                if (unit.Type.Carries == Carries.Harvesters)
                {
                    if (flee && NearestDock(target) is { } dock) SetCourse(target, Activity.Returning, dock, new List<Cell>());
                    unit.Passenger = 0;
                    Deliver(unit, target.Target ?? target.Cell);
                }
                else
                {
                    Halt(target);
                    Halt(unit);
                }
            }
            else if (unit.Activity == Activity.Lowering && unit.Load is { } load)
            {
                if (!CanLand(load, unit.Cell))
                {
                    Deliver(unit, unit.Cell);
                    continue;
                }
                unit.Load = null;
                Halt(unit);
                load.Cell = unit.Cell;
                Occupy(load, load.Cell);
                units.Add(load);
                // Harvesters go on with what they were doing.
                if (load.Target is { } goal && pathfinder.FindPath(load.Cell, goal, load.Type.MoveClass) is { } path) SetCourse(load, load.Activity, goal, path);
                else Halt(load);
                load.RetryIn = 0;
            }
        }
    }
}
