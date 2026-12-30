namespace Emperor.Sim;

/// <param name="Range">In fixed-point map units; a tile is <see cref="World.CellSize"/> across.</param>
/// <param name="ReloadTicks">Ticks from one shot to the next.</param>
/// <param name="ArmourPercent">Percent of damage dealt per armour name; armour not listed takes 100.</param>
/// <param name="Speed">Distance a shot covers per tick; zero if it hits at once.</param>
/// <param name="Homing">Shots follow their target.</param>
/// <param name="Arcs">Lobbed high; for drawing only.</param>
/// <param name="BlastRadius">Everything this close to where a shot lands is damaged too.</param>
/// <param name="FriendlyPercent">Part of the blast's damage that the shooter's own side takes.</param>
/// <param name="TurnRate">How far its turret turns per tick, see <see cref="Bearings"/>. Zero if it aims at once, together with the whole unit.</param>
/// <param name="DeviateTicks">How long a unit that is hit fights for the shooter's side.</param>
/// <param name="Pool">What a shot leaves where it lands.</param>
/// <param name="Ignites">Sets fire to pools.</param>
/// <param name="Pierces">Goes on through everything in its way, friends included, to the end of its range.</param>
/// <param name="Fades">The blast's damage falls to nothing at its edge.</param>
public sealed record Weapon(string Name, int Damage, int Range, int ReloadTicks,
    bool HitsGround = true, bool HitsAir = false, IReadOnlyDictionary<string, int>? ArmourPercent = null,
    int Speed = 0, bool Homing = false, bool Arcs = false,
    int BlastRadius = 0, int FriendlyPercent = 100, bool Fades = false,
    int TurnRate = 0, int DeviateTicks = 0,
    PoolType? Pool = null, bool Ignites = true, bool Pierces = false,
    int LeechPerTick = 0, bool LeechesInfantry = false)
{
    public bool CanHit(Entity target) => target is Unit { Type.MoveClass.Flies: true } u ? HitsAir || (HitsGround && u.IsLow) : HitsGround;

    public int DamageTo(string armour) =>
        ArmourPercent != null && ArmourPercent.TryGetValue(armour, out int percent) ? Damage * percent / 100 : Damage;
}

/// <summary>What happened during the last tick, for effects and sound. Output only: never read by the simulation.</summary>
public abstract record SimEvent;
/// <param name="Second">Fired by the attacker's second weapon.</param>
public sealed record ShotFired(int Attacker, int Target, bool Second = false) : SimEvent;
/// <param name="Victim">Id of what was hit, 0 = nothing.</param>
public sealed record Impact(Projectile Projectile, int Victim) : SimEvent;
/// <summary>A unit was deviated, or came back.</summary>
public sealed record ChangedSides(Unit Unit) : SimEvent;
/// <summary>A unit reached one or more new levels.</summary>
public sealed record Promoted(Unit Unit) : SimEvent;
/// <summary>A shield took all or part of a hit.</summary>
public sealed record ShieldHit(Unit Unit, int Absorbed) : SimEvent;
/// <summary>A unit went into hiding or came out of it.</summary>
public sealed record StealthChanged(Unit Unit) : SimEvent;
public sealed record Destroyed(Entity Entity) : SimEvent;
/// <param name="Refund">Credits paid to the owner.</param>
public sealed record Sold(Building Building, int Refund) : SimEvent;
/// <summary>A vehicle became a building or the other way round.</summary>
public sealed record Transformed(Entity From, Entity To) : SimEvent;
