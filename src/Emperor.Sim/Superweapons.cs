namespace Emperor.Sim;

public enum StrikeKind : byte
{
    /// <summary>Flies there and goes off, somewhere near the target.</summary>
    Missile,
    /// <summary>Enemies in the area run away and obey nobody.</summary>
    Panic,
    /// <summary>Enemies in the area shoot at each other.</summary>
    Madness,
}

/// <summary>What a palace gets ready again and again, at no cost.</summary>
/// <param name="Weapon">The missile's bomb. For the others only its blast radius counts.</param>
/// <param name="EffectTicks">How long panic or madness lasts.</param>
/// <param name="Speed">Of a missile, per tick.</param>
public sealed record Superweapon(string Name, StrikeKind Kind, int ChargeTicks, Weapon Weapon, int EffectTicks = 0, int Speed = 0);

/// <summary>A superweapon that has been used.</summary>
public sealed class Strike
{
    public required int Id { get; init; }
    public required int Owner { get; init; }
    public required Superweapon Type { get; init; }
    public required (int X, int Y) From { get; init; }
    /// <summary>Where it really comes down.</summary>
    public required (int X, int Y) Aim { get; init; }
    public required int Ticks { get; init; }
    public int TicksLeft { get; internal set; }
}

public sealed record StrikeLaunched(Strike Strike) : SimEvent;
/// <summary>A missile has gone off.</summary>
public sealed record StrikeLanded(Strike Strike) : SimEvent;

/// <summary>Uses the superweapon of a palace that has it ready.</summary>
public sealed record StrikeCommand(int Player, int Building, Cell Target) : BuildingCommand(Player, Building);

public sealed partial class World
{
    // The rules only say how long the effects last and how fast the missile is; the rest is our own choice.
    private const int MissileRise = 50;   // ticks before it is on its way
    private const int StrikeDelay = 30;   // ticks until an area strike takes effect, when the hawk screeches
    private const int StrikeTicks = 100;  // ticks until it is over
    private const int StrikeInterval = 5;
    /// <summary>"Accuracy is poor": the missile misses by up to this many tiles each way.</summary>
    public const int MissileScatter = 3;
    private const int FleeDistance = 10;  // tiles from the middle of the strike

    private readonly List<Strike> strikes = new();
    public IReadOnlyList<Strike> Strikes => strikes;

    public static bool IsCharged(Building b) => b.Type.Special is { } special && b.SellingLeft == 0 && b.Charge >= special.ChargeTicks;

    public bool IsPanicked(Unit unit) => unit.PanicUntil > Tick;
    public bool IsMad(Unit unit) => unit.MadUntil > Tick;
    /// <summary>Takes no orders at the moment.</summary>
    public bool IsOutOfControl(Unit unit) => IsPanicked(unit) || IsMad(unit);

    private void ChargeUp(Building palace, Superweapon special)
    {
        if (palace.Charge >= special.ChargeTicks || (players[palace.Owner].LowPower && Tick % LowPowerSlowdown != 0)) return;
        palace.Charge++;
    }

    private void Launch(Building palace, Cell target)
    {
        if (!IsCharged(palace) || !Map.Contains(target) || !IsExplored(palace.Owner, target)) return;
        Superweapon special = palace.Type.Special!;
        palace.Charge = 0;
        (int X, int Y) from = Centre(palace), aim = Centre(target);
        int ticks = StrikeTicks;
        if (special.Kind == StrikeKind.Missile)
        {
            int Miss(int at, int size) => Math.Clamp(at + Random(2 * MissileScatter * CellSize + 1) - MissileScatter * CellSize, 0, size * CellSize - 1);
            aim = (Miss(aim.X, Map.Width), Miss(aim.Y, Map.Height));
            ticks = MissileRise + (int)(Root(DistanceSquared(from, aim)) / Math.Max(1, special.Speed));
        }
        var strike = new Strike { Id = nextId++, Owner = palace.Owner, Type = special, From = from, Aim = aim, Ticks = ticks, TicksLeft = ticks };
        strikes.Add(strike);
        events.Add(new StrikeLaunched(strike));
    }

    private void Strike()
    {
        foreach (Strike s in strikes)
        {
            s.TicksLeft--;
            if (s.Type.Kind == StrikeKind.Missile)
            {
                if (s.TicksLeft > 0) continue;
                Land(s.Type.Weapon, s.Owner, 0, s.Aim, null, 100);
                events.Add(new StrikeLanded(s));
            }
            else if (s.Ticks - s.TicksLeft >= StrikeDelay && s.TicksLeft % StrikeInterval == 0) Confuse(s);
        }
        strikes.RemoveAll(s => s.TicksLeft <= 0);
    }

    private void Confuse(Strike s)
    {
        long radius = s.Type.Weapon.BlastRadius;
        foreach (Unit u in units)
        {
            // Carryalls are left alone: what they hold would have to go somewhere.
            if (AreAllies(u.Owner, s.Owner) || u.Type.Carries != Carries.Nothing || IsHeld(u) || DistanceSquared(s.Aim, u.Position) > radius * radius) continue;
            if (s.Type.Kind == StrikeKind.Madness)
            {
                if (u.Type.Weapon == null) continue;
                if (!IsOutOfControl(u)) Halt(u);
                (u.MadUntil, u.PanicUntil) = (Tick + s.Type.EffectTicks, 0);
            }
            else
            {
                if (!IsPanicked(u)) Halt(u);
                (u.PanicUntil, u.MadUntil, u.Fear) = (Tick + s.Type.EffectTicks, 0, s.Aim);
            }
            u.RetryIn = 0;
        }
    }

    /// <summary>Whether the unit does something else than what it was told.</summary>
    private bool LoseControl(Unit unit)
    {
        if (unit.PanicUntil == 0 && unit.MadUntil == 0) return false;
        if (!IsOutOfControl(unit))
        {
            unit.PanicUntil = unit.MadUntil = 0;
            Halt(unit);
            unit.RetryIn = 0;
            return false;
        }
        if (unit.IsDugIn && unit.DigLeft == 0 && IsPanicked(unit))
        {
            unit.Activity = Activity.Deploying; // gets out first
            return true;
        }
        if (IsMad(unit))
        {
            if (unit.Activity == Activity.Attacking && FindEntity(unit.AttackTarget) is Unit) return false;
            if ((Tick + unit.Id) % GuardInterval != 0) return unit.Activity != Activity.Attacking;
            Unit? victim = null;
            long best = (long)unit.Type.SightRange * unit.Type.SightRange * CellSize * CellSize;
            foreach (Unit u in units)
            {
                if (u == unit || unit.Type.WeaponFor(u) == null || !Knows(unit.Owner, u)) continue;
                long distance = DistanceSquared(unit.Position, u.Position);
                if (distance >= best) continue;
                (victim, best) = (u, distance);
            }
            if (victim != null) Engage(unit, victim, pursue: true);
            return true;
        }
        if (unit.NextCell != null) return true;
        if (unit.HasPath && unit.BlockedTicks < GiveUpAfter) return true;
        if (unit.RetryIn > 0)
        {
            unit.RetryIn--;
            return true;
        }
        const long Far = (long)FleeDistance * CellSize * FleeDistance * CellSize;
        unit.RetryIn = RetryInterval;
        if (DistanceSquared(unit.Fear, unit.Position) >= Far || searches++ >= SearchesPerTick) return true;
        bool Blocked(Cell c) => IsOccupiedByOther(unit, c);
        if (pathfinder.FindNearest(unit.PathStart, c => DistanceSquared(unit.Fear, Centre(c)) >= Far && !Blocked(c), unit.Type.MoveClass, Blocked) is not { Count: > 0 } way) return true;
        SetCourse(unit, Activity.Moving, way[^1], way);
        return true;
    }
}
