namespace Emperor.Sim;

/// <summary>A shot on its way. Its damage is dealt where and when it arrives.</summary>
public sealed class Projectile
{
    public required int Id { get; init; }
    public required int Owner { get; init; }
    public required int Attacker { get; init; }
    public required Weapon Weapon { get; init; }
    /// <summary>What it was fired at; it may be gone by now.</summary>
    public required int Target { get; init; }
    public (int X, int Y) Position { get; internal set; }
    /// <summary>Where it is heading. Changes only if it is homing.</summary>
    public (int X, int Y) Aim { get; internal set; }
    /// <summary>Percent of the weapon's damage, for whoever shot from a good place.</summary>
    public int Power { get; init; } = 100;
    /// <summary>Distance covered so far.</summary>
    public int Travelled { get; internal set; }
    /// <summary>Ids of those it has already gone through.</summary>
    internal List<int> Pierced { get; } = new();
}

public sealed partial class World
{
    private const int HitRadius = CellSize * 3 / 4; // how close to a unit's position a shot has to land; our own choice

    private readonly List<Projectile> projectiles = new();
    public IReadOnlyList<Projectile> Projectiles => projectiles;

    private void Shoot(Entity attacker, (int X, int Y) from, Entity target, Weapon weapon, bool second = false)
    {
        if (attacker is Unit shooter) Expose(shooter, StealthDelayFiring);
        events.Add(new ShotFired(attacker.Id, target.Id, second));
        int power = 100 + (IsOnInfantryRock(attacker, from) ? Ground.RockDamage : 0);
        if (weapon.Speed == 0 && weapon.Pierces) PierceAll(attacker, from, target, weapon, power);
        else if (weapon.Speed == 0) Land(weapon, attacker.Owner, attacker.Id, AimAt(from, target), target, power);
        else projectiles.Add(new Projectile
        {
            Id = nextId++, Owner = attacker.Owner, Attacker = attacker.Id, Weapon = weapon, Target = target.Id, Position = from, Aim = weapon.Pierces ? EndOf(from, target, weapon) : AimAt(from, target), Power = power,
        });
    }

    /// <summary>Half a tile inside the edge of a building, so that shots visibly reach it.</summary>
    private static (int X, int Y) AimAt((int X, int Y) from, Entity target)
    {
        if (target is Worm w) return w.Position;
        if (target is not Building b) return ((Unit)target).Position;
        int half = CellSize / 2;
        return (Math.Clamp(from.X, b.Origin.X * CellSize + half, (b.Origin.X + b.Type.Width) * CellSize - half),
                Math.Clamp(from.Y, b.Origin.Y * CellSize + half, (b.Origin.Y + b.Type.Height) * CellSize - half));
    }

    private void FlyProjectiles()
    {
        for (int i = 0; i < projectiles.Count; i++)
        {
            Projectile p = projectiles[i];
            if (p.Weapon.Homing && FindEntity(p.Target) is { } goal) p.Aim = AimAt(p.Position, goal);
            long dx = p.Aim.X - p.Position.X, dy = p.Aim.Y - p.Position.Y;
            long distance = Root(dx * dx + dy * dy);
            if (distance > p.Weapon.Speed)
            {
                p.Position = ((int)(p.Position.X + dx * p.Weapon.Speed / distance), (int)(p.Position.Y + dy * p.Weapon.Speed / distance));
                p.Travelled += p.Weapon.Speed;
                if (p.Weapon.Pierces) Pierce(p);
                continue;
            }
            Entity? victim = p.Weapon.Pierces ? null : VictimOf(p);
            if (p.Weapon.Pierces) Pierce(p);
            Land(p.Weapon, p.Owner, p.Attacker, p.Aim, victim, p.Power);
            events.Add(new Impact(p, victim?.Id ?? 0));
        }
        projectiles.RemoveAll(p => events.Exists(e => e is Impact hit && hit.Projectile == p));
    }

    /// <summary>In the direction of the target, as far as the weapon reaches.</summary>
    private (int X, int Y) EndOf((int X, int Y) from, Entity target, Weapon weapon)
    {
        var to = AimAt(from, target);
        long dx = to.X - from.X, dy = to.Y - from.Y, distance = Math.Max(1, Root(dx * dx + dy * dy)), length = Math.Max(distance, weapon.Range);
        return ((int)(from.X + dx * length / distance), (int)(from.Y + dy * length / distance));
    }

    private void Pierce(Projectile p)
    {
        foreach (Entity e in units.Cast<Entity>().Concat(buildings).Concat(worms.Where(w => w.CanBeHit)))
        {
            if (e.Id == p.Attacker || p.Pierced.Contains(e.Id) || !p.Weapon.CanHit(e) || DistanceSquared(p.Position, e) > (long)PierceRadius * PierceRadius) continue;
            p.Pierced.Add(e.Id);
            int damage = p.Weapon.DamageTo(e.Armour) * p.Power / 100 * (AreAllies(e.Owner, p.Owner) ? p.Weapon.FriendlyPercent : 100) / 100;
            if (damage > 0) hits.Add((e.Id, damage, p.Attacker));
        }
    }

    /// <summary>A bolt that is there at once: goes through everybody in line.</summary>
    private void PierceAll(Entity attacker, (int X, int Y) from, Entity target, Weapon weapon, int power)
    {
        var end = EndOf(from, target, weapon);
        var bolt = new Projectile { Id = 0, Owner = attacker.Owner, Attacker = attacker.Id, Weapon = weapon, Target = target.Id, Aim = end, Power = power };
        long dx = end.X - from.X, dy = end.Y - from.Y;
        int steps = Math.Max(1, (int)(Root(dx * dx + dy * dy) / PierceRadius));
        for (int i = 1; i <= steps; i++)
        {
            bolt.Position = ((int)(from.X + dx * i / steps), (int)(from.Y + dy * i / steps));
            Pierce(bolt);
        }
    }

    private const int PierceRadius = CellSize / 2; // how wide a wave is; our own choice

    /// <summary>What was hit takes the full damage; the blast reaches the others nearby, except whoever fired.</summary>
    private void Land(Weapon weapon, int owner, int attacker, (int X, int Y) at, Entity? victim, int power)
    {
        if (victim is Unit host && CanLeech(weapon, host) && units.Find(u => u.Id == attacker) is { } parasite) leeched.Add((host, owner, parasite.BaseType, !weapon.LeechesInfantry));
        else if (victim != null) hits.Add((victim.Id, weapon.DamageTo(victim.Armour) * power / 100, attacker));
        if (victim is Unit target && CanDeviate(weapon, target)) gassed.Add((target, owner, weapon.DeviateTicks));
        if (weapon.Ignites) Ignite(at);
        if (weapon.Pool is { } pool) Spill(pool, owner, attacker, at);
        Blast(weapon, owner, attacker, at, victim, power);
    }

    private void Blast(Weapon weapon, int owner, int attacker, (int X, int Y) at, Entity? victim, int power)
    {
        if (weapon.BlastRadius == 0) return;
        foreach (Entity e in units.Cast<Entity>().Concat(buildings).Concat(worms.Where(w => w.CanBeHit)))
        {
            if (e == victim || e.Id == attacker || !weapon.CanHit(e)) continue;
            long distance = DistanceSquared(at, e);
            if (distance > (long)weapon.BlastRadius * weapon.BlastRadius) continue;
            long damage = (long)weapon.DamageTo(e.Armour) * power / 100;
            if (weapon.Fades) damage = damage * (weapon.BlastRadius - Root(distance)) / weapon.BlastRadius;
            if (AreAllies(e.Owner, owner)) damage = damage * weapon.FriendlyPercent / 100;
            if (damage > 0) hits.Add((e.Id, (int)damage, attacker));
        }
    }

    /// <summary>The target if it is still there, otherwise an enemy that got in the way.</summary>
    private Entity? VictimOf(Projectile p)
    {
        const long Close = (long)HitRadius * HitRadius;
        if (FindEntity(p.Target) is { } target && DistanceSquared(p.Aim, target) <= Close) return target;
        Unit? unit = units.Where(u => !AreAllies(u.Owner, p.Owner) && p.Weapon.CanHit(u) && DistanceSquared(p.Aim, u) <= Close).MinBy(u => (DistanceSquared(p.Aim, u), u.Id));
        if (unit != null || !p.Weapon.HitsGround) return unit;
        var cell = new Cell(p.Aim.X / CellSize, p.Aim.Y / CellSize);
        int id = Map.Contains(cell) ? Map.BuildingAt(cell) : 0;
        return id == 0 ? null : buildings.Find(b => b.Id == id && !AreAllies(b.Owner, p.Owner));
    }

    /// <summary>Integer square root, rounded down.</summary>
    internal static long Root(long n)
    {
        long root = 0;
        for (long bit = 1L << 30; bit > 0; bit >>= 1)
            if ((root + bit) * (root + bit) <= n) root += bit;
        return root;
    }
}
