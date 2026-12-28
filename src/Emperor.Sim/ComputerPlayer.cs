namespace Emperor.Sim;

/// <param name="ThinkInterval">Ticks between decisions.</param>
/// <param name="Harvesters">How many harvesters to keep.</param>
/// <param name="FirstAttackTick">No attack is started before this.</param>
/// <param name="FirstWave">Units needed for the first attack.</param>
/// <param name="WaveGrowth">Extra units for each further attack.</param>
/// <param name="DefendRadius">Tiles around own buildings in which intruders are attacked.</param>
/// <param name="NoticeRadius">Tiles in which attackers turn on armed enemies before anything else.</param>
public sealed record ComputerSettings(int ThinkInterval = 25, int Harvesters = 2, int FirstAttackTick = 3000,
    int FirstWave = 6, int WaveGrowth = 2, int MaxWave = 16, int DefendRadius = 10, int NoticeRadius = 7);

/// <summary>
/// A computer opponent. It only reads the world and issues ordinary commands, so it plays by the same rules as a person.
/// It sees the whole map. Uses no randomness: the same game always gets the same decisions.
/// </summary>
public sealed class ComputerPlayer
{
    private readonly int player;
    private readonly ComputerSettings settings;
    private readonly SortedSet<int> attackers = new();
    private Pathfinder? pathfinder;

    /// <summary>Attacks started so far.</summary>
    public int Waves { get; private set; }

    public ComputerPlayer(int player, ComputerSettings? settings = null)
    {
        this.player = player;
        this.settings = settings ?? new ComputerSettings();
    }

    /// <summary>Call once before every tick and pass the result to <see cref="World.Step"/>.</summary>
    public List<Command> Think(World world)
    {
        var orders = new List<Command>();
        if (world.Tick % settings.ThinkInterval != 0) return orders;
        var enemies = world.Units.Cast<Entity>().Concat(world.Buildings).Where(e => e.Owner != player).ToList();
        Train(world, enemies, orders);
        Fight(world, enemies, orders);
        return orders;
    }

    private void Train(World world, List<Entity> enemies, List<Command> orders)
    {
        // Counts include what is already queued.
        var counts = new Dictionary<UnitType, int>();
        void Count(UnitType type) => counts[type] = counts.GetValueOrDefault(type) + 1;
        foreach (Unit unit in world.Units)
            if (unit.Owner == player) Count(unit.Type);
        var producers = world.Buildings.Where(b => b.Owner == player && b.Type.Produces != null).ToList();
        foreach (Building b in producers)
            foreach (int item in b.Queue) Count(b.Type.Produces![item]);

        // Money still needed for harvesters in production. Income comes first, so nothing else may touch it.
        long reserved = 0;
        foreach (Building b in producers)
            for (int i = 0; i < b.Queue.Count; i++)
                if (b.Type.Produces![b.Queue[i]] is { IsHarvester: true } type) reserved += type.Cost - (i == 0 ? b.Paid : 0);

        bool hasRefinery = world.Buildings.Any(b => b.Owner == player && b.DockCell != null);
        int harvesters = counts.Where(c => c.Key.IsHarvester).Sum(c => c.Value);
        if (hasRefinery && harvesters < settings.Harvesters && reserved == 0 && world.Map.TotalSpice() > 0 &&
            producers.Find(b => b.Type.Produces!.Any(t => t.IsHarvester)) is { } factory)
        {
            int harvester = IndexOf(factory.Type.Produces!, t => t.IsHarvester);
            orders.Add(new TrainCommand(player, factory.Id, harvester));
            reserved = factory.Type.Produces![harvester].Cost;
        }

        long credits = world.Players[player].Credits;
        foreach (Building b in producers)
        {
            if (b.Rally == null && RallyPoint(world, b, enemies) is { } rally) orders.Add(new RallyCommand(player, b.Id, rally));
            var items = b.Type.Produces!;
            if (reserved > credits)
                foreach (int item in b.Queue)
                    if (!items[item].IsHarvester) orders.Add(new CancelTrainCommand(player, b.Id, item)); // refunds
            if (b.Queue.Count > 0) continue;
            int best = -1;
            for (int i = 0; i < items.Count; i++)
                if (items[i].Weapon != null && items[i].Cost + reserved <= credits &&
                    (best < 0 || counts.GetValueOrDefault(items[i]) < counts.GetValueOrDefault(items[best])))
                    best = i;
            if (best < 0) continue;
            orders.Add(new TrainCommand(player, b.Id, best));
            credits -= items[best].Cost;
        }
    }

    /// <summary>A little way along the road to the nearest enemy.</summary>
    private Cell? RallyPoint(World world, Building b, List<Entity> enemies)
    {
        if (enemies.Count == 0) return null;
        pathfinder ??= new Pathfinder(world.Map);
        var road = pathfinder.FindNearest(b.ExitCell!.Value, c => enemies.Exists(e => DistanceSquared(c, e) <= 4), MoveClass.Vehicle);
        return road is { Count: > 0 } ? road[Math.Min(6, road.Count / 4)] : null;
    }

    private void Fight(World world, List<Entity> enemies, List<Command> orders)
    {
        attackers.RemoveWhere(id => !world.Units.Any(u => u.Id == id));
        var army = world.Units.Where(u => u.Owner == player && u.Type.Weapon != null).ToList();
        var home = army.Where(u => !attackers.Contains(u.Id)).ToList();
        var armed = enemies.Where(e => e is Unit { Type.Weapon: not null }).ToList();

        var threats = armed.Where(e => IsThreat(world, (Unit)e)).ToList();
        if (threats.Count == 0 && enemies.Count > 0 && world.Tick >= settings.FirstAttackTick &&
            home.Count >= Math.Min(settings.MaxWave, settings.FirstWave + Waves * settings.WaveGrowth))
        {
            foreach (Unit u in home) attackers.Add(u.Id);
            home.Clear();
            Waves++;
        }

        foreach (Unit u in home)
            if (!threats.Exists(t => t.Id == u.AttackTarget) && Nearest(u, threats) is { } threat)
                orders.Add(new AttackCommand(player, u.Id, threat.Id));

        foreach (Unit u in army.Where(u => attackers.Contains(u.Id)))
        {
            if (armed.Exists(e => e.Id == u.AttackTarget)) continue; // already fighting something that shoots
            var close = armed.Where(e => DistanceSquared(u.Cell, e) <= settings.NoticeRadius * settings.NoticeRadius).ToList();
            Entity? target = Nearest(u, close);
            if (target == null && u.AttackTarget == 0)
                target = Nearest(u, enemies.Where(e => e is Building).ToList()) ?? Nearest(u, enemies);
            if (target != null) orders.Add(new AttackCommand(player, u.Id, target.Id));
        }
    }

    /// <summary>Close to our base, or shooting at one of our harvesters.</summary>
    private bool IsThreat(World world, Unit enemy) =>
        world.Buildings.Any(b => b.Owner == player && DistanceSquared(enemy.Cell, b) <= settings.DefendRadius * settings.DefendRadius) ||
        (enemy.AttackTarget != 0 && world.Units.Any(u => u.Id == enemy.AttackTarget && u.Owner == player && u.Type.IsHarvester));

    /// <summary>The closest target the unit's weapon can hit; the lowest id wins a tie.</summary>
    private static Entity? Nearest(Unit unit, List<Entity> targets)
    {
        Entity? best = null;
        foreach (Entity e in targets)
            if (unit.Type.Weapon!.CanHit(e) && (best == null ||
                (DistanceSquared(unit.Cell, e), e.Id).CompareTo((DistanceSquared(unit.Cell, best), best.Id)) < 0))
                best = e;
        return best;
    }

    /// <summary>In whole tiles, to the nearest tile of a building.</summary>
    private static int DistanceSquared(Cell from, Entity to)
    {
        Cell c = to switch
        {
            Unit u => u.Cell,
            Building b => new Cell(Math.Clamp(from.X, b.Origin.X, b.Origin.X + b.Type.Width - 1),
                                   Math.Clamp(from.Y, b.Origin.Y, b.Origin.Y + b.Type.Height - 1)),
            _ => throw new ArgumentException("Unknown entity."),
        };
        return (from.X - c.X) * (from.X - c.X) + (from.Y - c.Y) * (from.Y - c.Y);
    }

    private static int IndexOf(IReadOnlyList<UnitType> items, Func<UnitType, bool> match)
    {
        for (int i = 0; i < items.Count; i++)
            if (match(items[i])) return i;
        return -1;
    }
}
