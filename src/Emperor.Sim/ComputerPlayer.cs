namespace Emperor.Sim;

/// <param name="ThinkInterval">Ticks between decisions.</param>
/// <param name="Harvesters">How many harvesters to keep.</param>
/// <param name="FirstAttackTick">No attack is started before this.</param>
/// <param name="FirstWave">Units needed for the first attack.</param>
/// <param name="WaveGrowth">Extra units for each further attack.</param>
/// <param name="DefendRadius">Tiles around own buildings in which intruders are attacked.</param>
/// <param name="Turrets">How many turrets to keep once the rest of the base stands.</param>
/// <param name="NoticeRadius">Tiles in which attackers turn on armed enemies before anything else.</param>
public sealed record ComputerSettings(int ThinkInterval = 25, int Harvesters = 2, int FirstAttackTick = 3000,
    int FirstWave = 6, int WaveGrowth = 2, int MaxWave = 16, int DefendRadius = 10, int NoticeRadius = 7, int Turrets = 2);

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
        long reserved = Construct(world, enemies, orders);
        reserved += Upgrade(world, orders, reserved);
        Train(world, enemies, orders, reserved);
        Fight(world, enemies, orders);
        Mend(world, orders, reserved);
        return orders;
    }

    /// <summary>Repairs what is badly damaged, but only with money that nothing more urgent needs.</summary>
    private void Mend(World world, List<Command> orders, long reserved)
    {
        long spare = world.Players[player].Credits - reserved;
        foreach (Building b in world.Buildings)
        {
            if (b.Owner != player || b.PackingLeft > 0 || b.SellingLeft > 0) continue;
            if (b.Repairing && spare < 0) orders.Add(new RepairCommand(player, b.Id, false));
            else if (!b.Repairing && spare >= RepairReserve && b.Health < b.Type.MaxHealth / 4 * 3) orders.Add(new RepairCommand(player, b.Id, true));
        }
    }

    private const int RepairReserve = 300;

    /// <summary>One upgrade at a time, once the base earns money. Returns what is still to be paid for it.</summary>
    private long Upgrade(World world, List<Command> orders, long reserved)
    {
        var own = world.Buildings.Where(b => b.Owner == player && b.PackingLeft == 0 && b.SellingLeft == 0).ToList();
        if (own.Find(b => b.Upgrading) is { } busy) return busy.Type.UpgradeCost - busy.UpgradePaid;
        if (!own.Exists(b => b.DockCell != null)) return 0;
        // Units first, as they win the game; the cheapest upgrade among those.
        var next = own.Where(b => b.SetupLeft == 0 && world.CanUpgrade(b) && Enumerable.Range(0, b.Type.ItemCount).Any(i => world.LockOn(b, i) == OrderLock.Upgrade))
            .OrderBy(b => b.Type.Produces == null).ThenBy(b => b.Type.UpgradeCost).ThenBy(b => b.Id).FirstOrDefault();
        if (next == null || world.Players[player].Credits - reserved < next.Type.UpgradeCost * 3 / 2) return 0;
        orders.Add(new UpgradeCommand(player, next.Id, true));
        return next.Type.UpgradeCost;
    }

    /// <summary>Keeps a base: power, income, then production, then turrets. Returns the money that should be left for it.</summary>
    private long Construct(World world, List<Entity> enemies, List<Command> orders)
    {
        if (world.Buildings.FirstOrDefault(b => b.Owner == player && b.Type.Builds != null) is not { } yard)
        {
            SettleDown(world, orders);
            return 0;
        }
        if (yard.Ready is { } ready)
        {
            if (Site(world, yard, ready, enemies) is { } site) orders.Add(new PlaceCommand(player, yard.Id, site));
            else orders.Add(new CancelTrainCommand(player, yard.Id, yard.Queue[0])); // no room, take the money back
            return 0;
        }
        if (yard.Queue.Count > 0) return yard.Type.Item(yard.Queue[0]).Cost - yard.Paid;
        if (NextBuilding(world, yard) is not { } next) return 0;
        orders.Add(new TrainCommand(player, yard.Id, next));
        return yard.Type.Item(next).Cost;
    }

    /// <summary>Without a yard: drives a construction vehicle to the nearest place with enough room and deploys it.</summary>
    private void SettleDown(World world, List<Command> orders)
    {
        if (world.Units.FirstOrDefault(u => u.Owner == player && u.Type.Deploys) is not { Activity: Activity.Idle } vehicle ||
            world.Players[player].Yard is not { } type) return;
        // Leave a way around the yard if possible.
        if ((Placement.Find(world, type, vehicle.Cell, 2, YardRadius, ignore: vehicle.Id) ?? Placement.Find(world, type, vehicle.Cell, 0, YardRadius, ignore: vehicle.Id)) is not { } site) return;
        var goal = new Cell(site.X + type.Width / 2, site.Y + type.Height / 2);
        if (goal == vehicle.Cell || (goal == lastYardGoal && world.CanDeploy(vehicle))) orders.Add(new DeployCommand(player, vehicle.Id));
        else orders.Add(new MoveCommand(player, vehicle.Id, goal));
        lastYardGoal = goal;
    }

    private const int YardRadius = 40;
    private Cell? lastYardGoal;

    private int? NextBuilding(World world, Building yard)
    {
        var options = yard.Type.Builds!;
        var own = world.Buildings.Where(b => b.Owner == player).ToList();
        Player me = world.Players[player];
        int Cheapest(Func<BuildingType, bool> match)
        {
            int best = -1;
            for (int i = 0; i < options.Count; i++)
                if (match(options[i]) && world.LockOn(yard, i) == OrderLock.None && (best < 0 || options[i].Cost < options[best].Cost)) best = i;
            return best;
        }
        int power = Cheapest(t => t.PowerGenerated > 0);
        if (me.LowPower && power >= 0) return power;

        // Replacing lost harvesters comes before any new building; Train sees to that.
        if (world.Map.TotalSpice() > 0 && own.Exists(b => b.DockCell != null) && own.Exists(b => b.Type.Produces?.Any(t => t.IsHarvester) == true) &&
            world.Units.Count(u => u.Owner == player && u.Type.IsHarvester) < settings.Harvesters) return null;

        int wanted = -1;
        if (!own.Exists(b => b.DockCell != null) && world.Map.TotalSpice() > 0) wanted = Cheapest(t => t.Dock != null);
        // One of each kind of building that trains units.
        if (wanted < 0) wanted = Cheapest(t => t.Produces != null && !own.Exists(b => b.Type.Name == t.Name));
        if (wanted < 0 && own.Count(b => b.Type.Weapon != null) < settings.Turrets)
        {
            wanted = Cheapest(t => t.Weapon != null);
            // The army comes first: one turret per attack made, more only when rich.
            if (wanted >= 0 && own.Count(b => b.Type.Weapon != null) >= Waves && me.Credits < 2 * options[wanted].Cost) wanted = -1;
        }
        if (wanted < 0)
        {
            // Rich enough for what the best units need, one step of the chain at a time.
            wanted = Cheapest(t => own.TrueForAll(b => b.Type.Name != t.Name) && Unlocks(t));
            if (wanted >= 0 && me.Credits < 2 * options[wanted].Cost) wanted = -1;
        }
        // Something may be out of reach only because its requirement, a power plant, is gone.
        if (wanted < 0) return power >= 0 && me.PowerGenerated == 0 ? power : null;
        return power >= 0 && me.PowerUsed + options[wanted].PowerUsed > me.PowerGenerated ? power : wanted;

        // Whether something waits for this building, directly or through other buildings.
        bool Unlocks(BuildingType t) => own.Exists(b => b.Type.Produces != null && Enumerable.Range(0, b.Type.ItemCount).Any(i =>
            world.LockOn(b, i) == OrderLock.Building && Leads(t, b.Type.Needs(i).Buildings!, 0)));
        bool Leads(BuildingType t, IReadOnlyList<string> goal, int depth) => goal.Contains(t.Name, StringComparer.OrdinalIgnoreCase) ||
            (depth < 4 && options.Any(o => goal.Contains(o.Name, StringComparer.OrdinalIgnoreCase) && o.TechLevel <= me.TechLevel && o.Requires is { Count: > 0 } next &&
                !world.HasAny(player, next) && Leads(t, next, depth + 1)));
    }

    /// <summary>Close to the yard; turrets a little way towards the enemy.</summary>
    private Cell? Site(World world, Building yard, BuildingType type, List<Entity> enemies)
    {
        var near = new Cell(yard.Origin.X + yard.Type.Width / 2, yard.Origin.Y + yard.Type.Height / 2);
        if (type.Weapon != null && enemies.OfType<Building>().MinBy(e => (DistanceSquared(near, e), e.Id)) is { } enemy)
        {
            int dx = enemy.Origin.X - near.X, dy = enemy.Origin.Y - near.Y, length = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
            near = new Cell(near.X + dx * TurretDistance / length, near.Y + dy * TurretDistance / length);
        }
        bool Allowed(Cell c) => world.IsNearBase(player, type, c);
        return Placement.Find(world, type, near, 2, SiteRadius, Allowed) ?? Placement.Find(world, type, near, 1, SiteRadius, Allowed);
    }

    private const int SiteRadius = 24;
    private const int TurretDistance = 12;

    /// <param name="setAside">Money for the building under construction.</param>
    private void Train(World world, List<Entity> enemies, List<Command> orders, long setAside)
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

        bool Can(Building b, Func<UnitType, bool> match) => IndexOf(b.Type.Produces!, match) is >= 0 and var i && world.LockOn(b, i) == OrderLock.None;
        bool hasRefinery = world.Buildings.Any(b => b.Owner == player && b.DockCell != null);
        int harvesters = counts.Where(c => c.Key.IsHarvester).Sum(c => c.Value);
        if (hasRefinery && harvesters < settings.Harvesters && reserved == 0 && world.Map.TotalSpice() > 0 &&
            producers.Find(b => Can(b, t => t.IsHarvester)) is { } factory)
        {
            int harvester = IndexOf(factory.Type.Produces!, t => t.IsHarvester);
            orders.Add(new TrainCommand(player, factory.Id, harvester));
            reserved = factory.Type.Produces![harvester].Cost;
        }

        // A lost yard is replaced as well, but the barracks keep working meanwhile.
        if (reserved == 0 && !counts.Keys.Any(t => t.Deploys) && !world.Buildings.Any(b => b.Owner == player && b.Type.Builds != null) &&
            producers.Find(b => Can(b, t => t.Deploys)) is { } workshop)
        {
            foreach (int item in workshop.Queue) orders.Add(new CancelTrainCommand(player, workshop.Id, item));
            orders.Add(new TrainCommand(player, workshop.Id, IndexOf(workshop.Type.Produces!, t => t.Deploys)));
        }

        reserved += setAside;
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
                if (items[i].Weapon != null && world.LockOn(b, i) == OrderLock.None && items[i].Cost + reserved <= credits &&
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
        armed.AddRange(enemies.Where(e => e is Building { Type.Weapon: not null }));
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
