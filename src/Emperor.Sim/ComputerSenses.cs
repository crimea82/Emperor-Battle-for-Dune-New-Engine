namespace Emperor.Sim;

/// <summary>How the computer deals with the land: worms, high ground and enemies in hiding.</summary>
public sealed partial class ComputerPlayer
{
    private const int WormMargin = 2;       // tiles beyond a worm's mouth
    private const int SurfaceWormFear = 9;  // tiles at which the unarmed run from one that hunts
    private const int HighGroundRadius = 6;
    private const int EscortDistance = 3;
    private readonly SortedSet<int> scared = new(); // harvesters that stopped working because of a worm
    private bool metHidden;

    /// <summary>Has the last word: whoever stands where a worm is about to come up leaves, whatever else he was told.</summary>
    private void AvoidWorms(World world, List<Command> orders)
    {
        if (!settings.AvoidsWorms) return;
        scared.RemoveWhere(id => !world.Units.Any(u => u.Id == id && u.Owner == player));
        var bursts = world.Worms.Where(w => w.Kind != WormKind.Surface && (w.Phase == WormPhase.Sign || w.PhaseTicks < World.WormBiteTick) && world.CanSee(player, w)).ToList();
        var hunters = world.Worms.Where(w => w.Kind == WormKind.Surface && w.Phase != WormPhase.Leaving && world.CanSee(player, w)).ToList();
        if (bursts.Count == 0 && hunters.Count == 0 && scared.Count == 0) return;
        bool Near(Cell c, Worm w, int radius) => Square(c.X - w.Cell.X) + Square(c.Y - w.Cell.Y) <= radius * radius;
        bool Sand(Cell c) => world.Map.TerrainAt(c) == Terrain.Sand;
        foreach (Unit u in world.Units)
        {
            if (u.Owner != player || !u.Type.TastyToWorms || u.Type.MoveClass.Flies || u.Activity is Activity.Falling or Activity.Deploying) continue;
            bool Safe(Cell c, int extra) => !Sand(c) || (!bursts.Exists(w => Near(c, w, World.MouthOf(w.Kind) / World.CellSize + WormMargin + extra)) &&
                (u.Type.Weapon != null || !hunters.Exists(w => Near(c, w, SurfaceWormFear + extra)))); // the others can shoot at it
            if (Safe(u.Cell, 0) && (u.NextCell is not { } next || Safe(next, 0)))
            {
                if (scared.Contains(u.Id) && Safe(u.Cell, 2) && bursts.Count + hunters.Count == 0)
                {
                    scared.Remove(u.Id);
                    orders.RemoveAll(o => o is UnitCommand c && c.Unit == u.Id);
                    orders.Add(new HarvestCommand(player, u.Id));
                }
                continue;
            }
            if (u.Type.IsHarvester && u.AutoHarvest) scared.Add(u.Id);
            orders.RemoveAll(o => o is UnitCommand c && c.Unit == u.Id);
            if (u.Activity == Activity.Moving && u.Target is { } goal && Safe(goal, 0)) continue; // on the way out
            pathfinder ??= new Pathfinder(world.Map);
            if (pathfinder.FindNearest(u.Cell, c => Safe(c, 1) && world.OccupantAt(c) == 0, u.Type.MoveClass) is { Count: > 0 } way) orders.Add(new MoveCommand(player, u.Id, way[^1]));
        }
    }

    private static int Square(int n) => n * n;

    /// <summary>The nearest place on a higher level that is not far off, or else the same place.</summary>
    private Cell HighGroundNear(World world, Cell place)
    {
        if (!settings.UsesHighGround || world.Ground.HeightRange == 0) return place;
        int level = world.Map.LevelAt(place);
        Cell best = place;
        foreach (Cell c in Placement.Around(place, HighGroundRadius)) // nearest first
            if (world.Map.Contains(c) && world.Map.CanPass(c, MoveClass.Vehicle) && world.Map.BuildingAt(c) == 0 && world.Map.LevelAt(c) > level) (best, level) = (c, world.Map.LevelAt(c));
        // Up there, but around half the map: no.
        return best != place && pathfinder!.FindPath(place, best, MoveClass.Vehicle) is { } way && way.Count <= 3 * HighGroundRadius ? best : place;
    }

    /// <summary>Whether to have somebody along who finds those in hiding: only once any have been met.</summary>
    private bool NeedsScout(List<Entity> enemies) => settings.Scouts > 0 && (metHidden |= enemies.Exists(e => e is Unit { Type.HidesWhenStill: true }));

    private static bool IsScout(UnitType t) => t is { DetectionRange: > 0, Weapon: null, Bomb: null, MoveClass.Flies: false };

    /// <summary>Scouts go with the attackers, right behind the first.</summary>
    private void Escort(World world, List<Unit> wave, List<Entity> enemies, List<Command> orders)
    {
        foreach (Unit scout in world.Units.Where(u => u.Owner == player && IsScout(u.Type)))
        {
            var enemyHome = enemies.Where(e => e is Building).ToList();
            Unit? first = wave.Count == 0 ? null : wave.MinBy(u => (enemyHome.Count == 0 ? 0 : enemyHome.Min(e => DistanceSquared(u.Cell, e)), u.Id));
            if (first == null)
            {
                if (scout.Activity == Activity.Idle) GoHome(world, scout, world.Buildings.Where(b => b.Owner == player).ToList(), orders);
            }
            else if (DistanceSquared(scout.Cell, first) > EscortDistance * EscortDistance &&
                Placement.Around(first.Cell, EscortDistance).Where(c => world.Map.CanPass(c, scout.Type.MoveClass) && world.OccupantAt(c) == 0).Cast<Cell?>().FirstOrDefault() is { } spot)
                orders.Add(new MoveCommand(player, scout.Id, spot));
        }
    }

    private const int DigInMargin = 2; // tiles that the enemy may move on meanwhile

    /// <summary>Sets up big guns where they reach somebody. Says who is busy with that, or already has somebody to shoot at.</summary>
    private HashSet<int> DigIn(World world, List<Unit> army, List<Entity> enemies, List<Command> orders)
    {
        var busy = new HashSet<int>();
        if (!settings.DigsIn) return busy;
        foreach (Unit u in army)
        {
            if (u.BaseType.DugIn?.Weapon is not { } gun) continue;
            int range = gun.Range / World.CellSize - (u.IsDugIn ? 0 : DigInMargin);
            bool reaches = enemies.Exists(e => gun.CanHit(e) && DistanceSquared(u.Cell, e) <= range * range && (u.IsDugIn || world.CanSee(player, e)));
            if (u.DigLeft > 0 || reaches) busy.Add(u.Id);
            if (reaches && u is { IsDugIn: false, DigLeft: 0 } && u.Activity != Activity.Deploying && !recovering.Contains(u.Id)) orders.Add(new DeployCommand(player, u.Id));
        }
        return busy;
    }

    /// <summary>What to break down first if the target is walled in. Null if there is a way.</summary>
    private Building? WallInTheWay(World world, Unit unit, Entity target)
    {
        var walls = world.Buildings.Where(b => b.Type.IsWall && b.Owner == target.Owner && world.CanSee(player, b) && unit.Type.WeaponFor(b) != null).ToList();
        if (walls.Count == 0 || unit.Type.MoveClass.Flies) return null;
        pathfinder ??= new Pathfinder(world.Map);
        int range = Math.Max(1, unit.Type.WeaponFor(target)!.Range / World.CellSize);
        if (pathfinder.FindNearest(unit.PathStart, c => DistanceSquared(c, target) <= range * range, unit.Type.MoveClass) != null) return null;
        return walls.MinBy(b => (DistanceSquared(unit.Cell, b), b.Id));
    }

    private int rival = -1;

    /// <summary>With several enemies it takes on one after the other, the closest first. The rest only count while they are at the door.</summary>
    private void ChooseRival(World world, List<Entity> enemies)
    {
        if (enemies.Exists(e => e.Owner == rival) && !world.IsBeaten(rival)) return;
        Entity? home = (Entity?)world.Buildings.FirstOrDefault(b => b.Owner == player) ?? world.Units.FirstOrDefault(u => u.Owner == player);
        if (home == null || enemies.Count == 0) return;
        Cell from = Middle(home);
        rival = enemies.MinBy(e => (world.IsBeaten(e.Owner) ? 1 : 0, e is Building ? 0 : 1, DistanceSquared(from, e), e.Id))!.Owner;
    }
}
