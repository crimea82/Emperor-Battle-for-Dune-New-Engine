namespace Emperor.Sim;

/// <param name="SurfaceChance">One in this many ticks brings a surface worm.</param>
/// <param name="BurstChance">The same for those that come straight up from below.</param>
/// <param name="MinLife">Ticks that a surface worm stays, at least.</param>
/// <param name="LeavesAtPercent">With this much of its health left a surface worm goes away.</param>
/// <param name="FirstTick">No worms before this.</param>
/// <param name="AttractionRadius">From how many tiles away a surface worm is drawn to units.</param>
/// <param name="SightRange">Closer than this it goes for them first.</param>
/// <param name="Speed">Distance a surface worm covers per tick.</param>
public sealed record WormRules(int MaxSurface, int SurfaceChance, int BurstChance, int MinLife, int MaxLife, int LeavesAtPercent,
    int FirstTick, int AttractionRadius, int SightRange, int Speed, int Health, Weapon Bite);

/// <summary>The surface kind hunts along the sand. The others burst out of the ground once, swallow what is there and sink back.</summary>
public enum WormKind : byte { Surface, Small, Big }

/// <summary>First only the sign shows, then the worm itself.</summary>
public enum WormPhase : byte { Sign, Up, Leaving }

/// <summary>Belongs to nobody and is everybody's enemy. Lives on sand only.</summary>
public sealed class Worm : Entity
{
    public override string Armour => "None";
    public required WormKind Kind { get; init; }
    public Cell Cell { get; internal set; }
    public Cell? NextCell { get; internal set; }
    internal int Progress { get; set; }
    public WormPhase Phase { get; internal set; }
    /// <summary>Ticks since the phase began.</summary>
    public int PhaseTicks { get; internal set; }
    /// <summary>Ticks until a surface worm has had enough.</summary>
    internal int LifeLeft { get; set; }
    /// <summary>Id of the unit it is after, 0 = none.</summary>
    public int Prey { get; internal set; }
    /// <summary>Ticks until it can bite again.</summary>
    public int Reload { get; internal set; }
    internal int RetryIn { get; set; }
    internal List<Cell> Path { get; set; } = new();
    /// <summary>Only a surface worm can be hit, and only while it shows.</summary>
    public bool CanBeHit => Kind == WormKind.Surface && Phase == WormPhase.Up;

    public (int X, int Y) Position
    {
        get
        {
            int x = Cell.X * World.CellSize + World.CellSize / 2, y = Cell.Y * World.CellSize + World.CellSize / 2;
            if (NextCell is not { } n) return (x, y);
            int along = World.CellSize * Progress / World.StepLength(Cell, n);
            return (x + (n.X - Cell.X) * along, y + (n.Y - Cell.Y) * along);
        }
    }
}

/// <summary>Something is coming up here.</summary>
public sealed record WormSign(Worm Worm) : SimEvent;
/// <summary>A surface worm bit a unit, or another kind swallowed it.</summary>
public sealed record WormBite(Worm Worm, Unit Unit) : SimEvent;

public sealed partial class World
{
    public const int WormSignTicks = 75;  // from the sign until the worm shows; the durations and sizes here are our own choice
    public const int WormBiteTick = 70;   // when one from below closes its mouth, by the look of the animation
    public const int WormBurstTicks = 370; // the length of that animation
    public const int WormLeaveTicks = 50; // the same for a surface worm
    private const int BigWormPercent = 25; // of those from below
    private const int WormMinDistance = 8, WormMaxDistance = 20; // tiles from its prey at which a surface worm starts
    private static readonly MoveClass OnSand = MoveClass.Over(Terrain.Sand);

    private readonly List<Worm> worms = new();
    private WormRules? wormRules;
    private ulong chance = 1; // the only randomness in the simulation, and part of its state

    public IReadOnlyList<Worm> Worms => worms;

    /// <param name="seed">The same seed and the same commands always give the same game.</param>
    public void SetWorms(WormRules rules, ulong seed) => (wormRules, chance) = (rules, seed == 0 ? 1 : seed);

    /// <summary>How close to where it comes up a worm swallows units.</summary>
    public static int MouthOf(WormKind kind) => kind == WormKind.Big ? 3 * CellSize : CellSize * 3 / 2;

    internal static int StepLength(Cell from, Cell to) => from.X != to.X && from.Y != to.Y ? CellSize * Pathfinder.Diagonal / 100 : CellSize;

    /// <summary>From 0 up to, but not including, the limit.</summary>
    private int Random(int below)
    {
        chance ^= chance << 13;
        chance ^= chance >> 7;
        chance ^= chance << 17;
        return (int)((chance >> 33) % (ulong)below);
    }

    private bool IsPrey(Unit u) => u.Health > 0 && u.Type.TastyToWorms && !u.Type.MoveClass.Flies && Map.TerrainAt(u.Cell) == Terrain.Sand &&
        !repellers.Exists(r => InRange(r.Position, u, RepelRadius));
    private List<Unit> repellers = new(); // looked up once a tick

    private void StirWorms()
    {
        if (wormRules is not { } rules) return;
        repellers = units.Where(u => u.Type.WormAttraction < 0).ToList();
        if (Tick >= rules.FirstTick)
        {
            // Both are always drawn, so that one does not depend on the other.
            bool surface = Random(rules.SurfaceChance) == 0, burst = Random(rules.BurstChance) == 0;
            if (surface && worms.Count(w => w.Kind == WormKind.Surface) < rules.MaxSurface && Lure() is { } prey && BeginNear(prey.Cell) is { } place) AddWorm(WormKind.Surface, place);
            if (burst && Lure() is { } victim) AddWorm(Random(100) < BigWormPercent ? WormKind.Big : WormKind.Small, victim.Cell);
        }
        foreach (Worm worm in worms) Live(worm, rules);
        worms.RemoveAll(w => w.PhaseTicks >= (w.Kind != WormKind.Surface ? WormBurstTicks : WormLeaveTicks) && w.Phase == (w.Kind != WormKind.Surface ? WormPhase.Up : WormPhase.Leaving));
    }

    /// <summary>Makes a worm come up. They also come on their own once there are <see cref="SetWorms">rules</see> for them.</summary>
    public Worm AddWorm(WormKind kind, Cell cell)
    {
        if (wormRules is not { } rules) throw new InvalidOperationException("There are no rules for worms.");
        var worm = new Worm { Id = nextId++, Owner = -1, Kind = kind, Cell = cell, Health = rules.Health };
        worms.Add(worm);
        events.Add(new WormSign(worm));
        return worm;
    }

    /// <summary>A unit on the sand by chance, the more attractive the more likely.</summary>
    private Unit? Lure()
    {
        int total = units.Where(IsPrey).Sum(u => u.Type.WormAttraction);
        if (total == 0) return null;
        int draw = Random(total);
        foreach (Unit u in units.Where(IsPrey))
            if ((draw -= u.Type.WormAttraction) < 0) return u;
        return null;
    }

    private Cell? BeginNear(Cell prey)
    {
        for (int i = 0; i < 20; i++)
        {
            int dx = Random(2 * WormMaxDistance + 1) - WormMaxDistance, dy = Random(2 * WormMaxDistance + 1) - WormMaxDistance;
            var c = new Cell(prey.X + dx, prey.Y + dy);
            if (dx * dx + dy * dy < WormMinDistance * WormMinDistance || !Map.CanPass(c, OnSand)) continue;
            if (pathfinder.FindPath(c, prey, OnSand) != null) return c;
        }
        return null;
    }

    private void Live(Worm worm, WormRules rules)
    {
        worm.PhaseTicks++;
        if (worm.Phase == WormPhase.Sign)
        {
            if (worm.PhaseTicks < WormSignTicks) return;
            worm.Phase = WormPhase.Up;
            worm.PhaseTicks = 0;
            worm.LifeLeft = rules.MinLife + Random(rules.MaxLife - rules.MinLife + 1);
        }
        else if (worm.Kind != WormKind.Surface)
        {
            if (worm.PhaseTicks != WormBiteTick) return;
            foreach (Unit u in units)
                if (IsPrey(u) && InRange(worm.Position, u, MouthOf(worm.Kind)))
                {
                    u.Swallowed = true;
                    hits.Add((u.Id, Swallow, worm.Id));
                    events.Add(new WormBite(worm, u));
                }
        }
        else if (worm.Phase == WormPhase.Up) Hunt(worm, rules);
    }

    private const int Swallow = 10_000_000; // more than anybody's health

    private void Hunt(Worm worm, WormRules rules)
    {
        if (worm.Reload > 0) worm.Reload--;
        if (worm.RetryIn > 0) worm.RetryIn--;
        if (--worm.LifeLeft <= 0 || worm.Health * 100L <= (long)rules.Health * rules.LeavesAtPercent)
        {
            if (worm.NextCell != null) Glide(worm, rules); // not between two tiles
            if (worm.NextCell != null) return;
            worm.Phase = WormPhase.Leaving;
            worm.PhaseTicks = worm.Prey = 0;
            return;
        }
        if (worm.Reload == 0 && units.Where(u => IsPrey(u) && InRange(worm.Position, u, rules.Bite.Range)).MinBy(u => (DistanceSquared(worm.Position, u), u.Id)) is { } bitten)
        {
            worm.Reload = rules.Bite.ReloadTicks;
            hits.Add((bitten.Id, rules.Bite.DamageTo(bitten.Armour), worm.Id));
            events.Add(new WormBite(worm, bitten));
        }
        if (worm.NextCell == null && worm.RetryIn == 0)
        {
            worm.RetryIn = ChaseInterval;
            var close = units.Where(u => IsPrey(u) && InRange(worm.Position, u, rules.AttractionRadius * CellSize)).ToList();
            worm.Path.Clear();
            worm.Prey = 0;
            // What it sees comes before what it only feels from far away.
            foreach (Unit u in close.OrderBy(u => InRange(worm.Position, u, rules.SightRange * CellSize) ? 0 : 1).ThenByDescending(u => u.Type.WormAttraction).ThenBy(u => DistanceSquared(worm.Position, u)).ThenBy(u => u.Id).Take(3))
            {
                if (pathfinder.FindPath(worm.Cell, u.Cell, OnSand) is not { } path) continue;
                worm.Path = path;
                worm.Prey = u.Id;
                break;
            }
            if (worm.Prey == 0) // roams about
            {
                var somewhere = new Cell(worm.Cell.X + Random(9) - 4, worm.Cell.Y + Random(9) - 4);
                worm.Path = pathfinder.FindPath(worm.Cell, somewhere, OnSand) ?? new();
                worm.RetryIn += 2 * ChaseInterval;
            }
        }
        Glide(worm, rules);
    }

    /// <summary>Through the sand, below everything that stands on it.</summary>
    private void Glide(Worm worm, WormRules rules)
    {
        if (worm.NextCell == null && !Next()) return;
        worm.Progress += Math.Max(1, rules.Speed);
        while (worm.NextCell is { } next && worm.Progress >= StepLength(worm.Cell, next))
        {
            worm.Progress -= StepLength(worm.Cell, next);
            worm.Cell = next;
            worm.NextCell = null;
            if (worm.RetryIn == 0 || !Next()) worm.Progress = 0; // looks again before it goes on
        }

        bool Next()
        {
            if (worm.Path.Count == 0) return false;
            worm.NextCell = worm.Path[0];
            worm.Path.RemoveAt(0);
            return true;
        }
    }
}
