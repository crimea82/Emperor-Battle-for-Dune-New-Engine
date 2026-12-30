namespace Emperor.Sim;

/// <summary>Saboteurs: they walk up to their target, into it if it is a building, and blow themselves up.</summary>
public sealed partial class World
{
    /// <summary>From the order to go off on the spot until it happens: the length of the original animation.</summary>
    public const int PrimeTicks = 30;
    private const int BombReach = CellSize * 3 / 2; // to a unit; the next tile, also across a corner

    /// <summary>On his way through the wall. Nothing can call him back, or he would be left standing inside.</summary>
    private bool IsInside(Unit unit) => unit.Type.Bomb != null && !Map.CanPass(unit.PathStart, unit.Type.MoveClass);

    private void Sabotage(Unit unit)
    {
        if (FindEntity(unit.AttackTarget) is not { } target || target.Owner == unit.Owner || !unit.Type.CanAttack(target))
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
        LayBomb(unit, unit.Type.Bomb!, target);
        hits.Add((unit.Id, int.MaxValue, unit.Id));
    }

    /// <summary>As a shot that is already there, so that it is dealt with like any other.</summary>
    private void LayBomb(Unit unit, Weapon bomb, Entity? target)
    {
        var at = target == null ? unit.Position : AimAt(unit.Position, target);
        projectiles.Add(new Projectile { Id = nextId++, Owner = unit.Owner, Attacker = unit.Id, Weapon = bomb, Target = target?.Id ?? 0, Position = at, Aim = at });
    }
}
