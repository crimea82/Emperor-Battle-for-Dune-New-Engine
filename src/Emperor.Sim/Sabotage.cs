namespace Emperor.Sim;

/// <summary>Saboteurs: they walk up to their target, into it if it is a building, and blow themselves up. Some come by air.</summary>
public sealed partial class World
{
    /// <summary>From the order to go off on the spot until it happens: the length of the original animation.</summary>
    public const int PrimeTicks = 30;
    private const int BombReach = CellSize * 3 / 2; // to a unit; the next tile, also across a corner

    /// <summary>On his way through the wall. Nothing can call him back, or he would be left standing inside.</summary>
    private bool IsInside(Unit unit) => unit.Type.Bomb != null && !Map.CanPass(unit.PathStart, unit.Type.MoveClass);

    private void Sabotage(Unit unit)
    {
        if (FindEntity(unit.AttackTarget) is not { } target || AreAllies(target.Owner, unit.Owner) || !unit.Type.CanAttack(target) || !Knows(unit.Owner, target))
        {
            Halt(unit);
            return;
        }
        var building = target as Building;
        bool Reaches(Cell c) => building == null ? InRange(Centre(c), target, BombReach) : WayIn(c, building) != null;
        bool inside = building != null && Map.BuildingAt(unit.PathStart) == building.Id && IsInside(unit);
        if (!inside && !Reaches(unit.PathStart))
        {
            if (unit.RetryIn > 0) unit.RetryIn--;
            else Chase(unit, target, building == null ? BombReach : CellSize / 2, Reaches);
            return;
        }
        unit.Path.Clear();
        unit.PathIndex = 0;
        unit.RetryIn = 0;
        if (unit.NextCell != null) return;
        if (!inside && building != null && WayIn(unit.Cell, building) is { } door && OccupantAt(door) == 0 && TerrainRules.CanPass(Map.TerrainAt(door), unit.Type.MoveClass) && !IsHeld(unit))
        {
            unit.NextCell = door;
            Occupy(unit, door);
            return;
        }
        Detonate(unit, target);
    }

    // ---- By air ----

    /// <summary>How long the pilot hangs on his parachute, out of everybody's reach; our own choice.</summary>
    public const int FallTicks = 60;
    private readonly List<Unit> falling = new(); // not part of the units until they land

    /// <summary>An aircraft with a bomb goes off right above its target, so that its pilot comes down there too.</summary>
    private void FlyOver(Unit unit)
    {
        if (FindEntity(unit.AttackTarget) is not { } target || AreAllies(target.Owner, unit.Owner) || !unit.Type.CanAttack(target) || !Knows(unit.Owner, target))
        {
            Halt(unit);
            return;
        }
        bool Reaches(Cell c) => target is Building b ? b.Type.Blocks(c.X - b.Origin.X, c.Y - b.Origin.Y) : InRange(Centre(c), target, HitRadius);
        if (target is Building ? unit.NextCell == null && Reaches(unit.Cell) : InRange(unit.Position, target, HitRadius)) Detonate(unit, target);
        else if (Reaches(unit.PathStart))
        {
            unit.Path.Clear();
            unit.PathIndex = 0;
            unit.RetryIn = 0;
        }
        else if (unit.RetryIn > 0) unit.RetryIn--;
        else Chase(unit, target, target is Building ? CellSize / 2 : HitRadius, Reaches);
    }

    /// <summary>
    /// Whoever comes down on an enemy building falls into it, and there is only one thing left to do there.
    /// Elsewhere he looks for the nearest free tile, and then goes on to what the aircraft was sent to.
    /// </summary>
    private void LandPilots()
    {
        for (int i = 0; i < falling.Count; i++)
        {
            Unit man = falling[i];
            if (--man.RetryIn > 0) continue;
            Entity? target = FindEntity(man.AttackTarget);
            if (!Map.CanPass(man.Cell, man.Type.MoveClass) && OccupantAt(man.Cell) == 0 &&
                buildings.Find(b => b.Id == Map.BuildingAt(man.Cell)) is { } below && !AreAllies(below.Owner, man.Owner)) target = below;
            else if (pathfinder.FindNearest(man.Cell, c => CanLand(man, c), MoveClass.Air) is { } way)
            {
                if (way.Count > 0) man.Cell = way[^1];
            }
            else
            {
                man.RetryIn = RetryInterval;
                continue;
            }
            falling.RemoveAt(i--);
            units.Add(man);
            Occupy(man, man.Cell);
            Halt(man);
            man.RetryIn = 0;
            if (target != null && !AreAllies(target.Owner, man.Owner) && man.Type.CanAttack(target)) Engage(man, target, pursue: true);
        }
    }

    /// <summary>The solid tile of the building next to this one. The open ground around some buildings does not count.</summary>
    private Cell? WayIn(Cell from, Building building)
    {
        foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
            if (building.Type.Blocks(from.X + dx - building.Origin.X, from.Y + dy - building.Origin.Y)) return new Cell(from.X + dx, from.Y + dy);
        return null;
    }

    /// <summary>The bomb lands within the same tick, together with all other damage.</summary>
    private void Detonate(Unit unit, Entity? target)
    {
        unit.Detonated = true;
        if (unit.Type.Pilot is { } pilot)
            falling.Add(new Unit
            {
                Id = nextId++, Owner = unit.Owner, Home = unit.Owner, BaseType = pilot, Cell = unit.Cell, Health = pilot.MaxHealth, Shield = pilot.MaxShield,
                Activity = Activity.Falling, RetryIn = FallTicks, AttackTarget = unit.AttackTarget,
            });
        LayBomb(unit, (unit.Type.Bomb ?? unit.Type.Meltdown)!, target);
        if (unit.Type.RevealRange > 0)
            foreach (Unit u in units)
                if (!AreAllies(u.Owner, unit.Owner) && InRange(unit.Position, u, unit.Type.RevealRange)) Expose(u, unit.Type.RevealTicks);
        hits.Add((unit.Id, int.MaxValue, unit.Id));
    }

    /// <summary>As a shot that is already there, so that it is dealt with like any other.</summary>
    private void LayBomb(Unit unit, Weapon bomb, Entity? target)
    {
        var at = target == null ? unit.Position : AimAt(unit.Position, target);
        projectiles.Add(new Projectile { Id = nextId++, Owner = unit.Owner, Attacker = unit.Id, Weapon = bomb, Target = target?.Id ?? 0, Position = at, Aim = at });
    }
}
