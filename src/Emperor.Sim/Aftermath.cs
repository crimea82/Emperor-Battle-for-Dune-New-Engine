namespace Emperor.Sim;

/// <summary>What a shot can leave on the ground.</summary>
/// <param name="Poison">Hits everybody in it all the time. Its blast radius is the size of the pool.</param>
/// <param name="Flame">The same once it burns. It cannot burn if left out.</param>
/// <param name="BurnRate">How much sooner it is gone when it burns.</param>
public sealed record PoolType(string Name, int Ticks, Weapon Poison, Weapon? Flame = null, int BurnRate = 1);

public sealed class Pool
{
    public required int Id { get; init; }
    public required int Owner { get; init; }
    public required int Attacker { get; init; }
    public required PoolType Type { get; init; }
    public (int X, int Y) Position { get; init; }
    public int TicksLeft { get; internal set; }
    public bool IsBurning { get; internal set; }
}

/// <summary>Consequences of being hit, or of being about: pools on the ground, vehicles that slow down, spice that is lost, and the Devastator's reactor.</summary>
public sealed partial class World
{
    /// <summary>From the order until the reactor goes off; our own choice. Until then another order stops it.</summary>
    public const int MeltdownTicks = 100;
    private const int PoolInterval = 5; // hits every so often, and all the harder; it costs less time

    private readonly List<Pool> pools = new();
    public IReadOnlyList<Pool> Pools => pools;

    /// <summary>One more on the same spot only makes the old one last longer.</summary>
    private void Spill(PoolType type, int owner, int attacker, (int X, int Y) at)
    {
        var pool = new Pool { Id = nextId++, Owner = owner, Attacker = attacker, Type = type, Position = at, TicksLeft = type.Ticks };
        pools.RemoveAll(p => p.Type == type && p.Owner == owner && DistanceSquared(p.Position, at) < (long)CellSize * CellSize);
        pools.Add(pool);
    }

    private void Ignite((int X, int Y) at)
    {
        foreach (Pool p in pools)
            if (p.Type.Flame != null && DistanceSquared(p.Position, at) <= (long)p.Type.Poison.BlastRadius * p.Type.Poison.BlastRadius) p.IsBurning = true;
    }

    private void Seep()
    {
        for (int i = pools.Count - 1; i >= 0; i--)
        {
            Pool p = pools[i];
            p.TicksLeft -= p.IsBurning ? Math.Max(1, p.Type.BurnRate) : 1;
            if ((Tick + p.Id) % PoolInterval == 0) Blast(p.IsBurning ? p.Type.Flame! : p.Type.Poison, p.Owner, p.Attacker, p.Position, null, 100 * PoolInterval);
            if (p.TicksLeft <= 0) pools.RemoveAt(i);
        }
    }

    private static long DistanceSquared((int X, int Y) a, (int X, int Y) b)
    {
        long dx = a.X - b.X, dy = a.Y - b.Y;
        return dx * dx + dy * dy;
    }

    private void SlowDown(Unit unit)
    {
        if (unit.Type.HurtSlowdown > 0) unit.SlowedUntil = Tick + unit.Type.HurtSlowdownTicks;
    }

    public bool IsSlowed(Unit unit) => unit.SlowedUntil > Tick;

    private int SpeedOf(Unit unit) => IsSlowed(unit) ? Math.Max(1, unit.Type.Speed * (100 - unit.Type.HurtSlowdown) / 100) : unit.Type.Speed;
}
