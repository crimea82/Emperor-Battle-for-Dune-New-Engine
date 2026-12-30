namespace Emperor.Sim;

/// <param name="ThinkInterval">Ticks between decisions.</param>
/// <param name="Harvesters">How many harvesters to keep.</param>
/// <param name="MaxHarvesters">How many to grow to while the army holds its own.</param>
/// <param name="Refineries">How many refineries to grow to.</param>
/// <param name="Helipads">How many to build, with one strike aircraft for each.</param>
/// <param name="RepairVehicles">How many to keep once there are a few vehicles to repair.</param>
/// <param name="Deviators">The same for vehicles that turn others.</param>
/// <param name="Saboteurs">How many to keep at home, waiting for an occasion.</param>
/// <param name="Engineers">The same.</param>
/// <param name="Bombers">Aircraft that blow themselves up; the same.</param>
/// <param name="Scouts">To go with the army, once anybody in hiding has been met.</param>
/// <param name="UsesHighGround">Gathers on higher ground if there is any close by.</param>
/// <param name="RetreatPercent">Attackers with less than this of their health and shield left go home, if they can recover there. 0 = never.</param>
/// <param name="FirstAttackTick">No attack is started before this.</param>
/// <param name="FirstWave">Units needed for the first attack.</param>
/// <param name="WaveGrowth">Extra units for each further attack.</param>
/// <param name="DefendRadius">Tiles around own buildings in which intruders are attacked.</param>
/// <param name="UsesMinorHouses">Puts up the buildings of its allies.</param>
/// <param name="Turrets">How many turrets to keep once the rest of the base stands.</param>
/// <param name="NoticeRadius">Tiles in which attackers turn on armed enemies before anything else.</param>
public sealed record ComputerSettings(int ThinkInterval = 25, int Harvesters = 2, int FirstAttackTick = 3000,
    int FirstWave = 6, int WaveGrowth = 2, int MaxWave = 16, int DefendRadius = 10, int NoticeRadius = 7, int Turrets = 2,
    int MaxHarvesters = 5, int Refineries = 2, int Helipads = 2, int RepairVehicles = 1, int Deviators = 3, int RetreatPercent = 35, int Saboteurs = 2, int Bombers = 1, int Engineers = 1,
    int Scouts = 1, bool AvoidsWorms = true, bool UsesHighGround = true, bool DigsIn = true, bool Trades = true, bool UsesSuperweapons = true, bool UsesMinorHouses = true);

/// <summary>
/// A computer opponent. It only reads the world and issues ordinary commands, so it plays by the same rules as a person.
/// It sees what <see cref="World.CanSee"/> lets it see. Uses no randomness: the same game always gets the same decisions.
/// </summary>
public sealed partial class ComputerPlayer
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
        if (world.Tick % settings.ThinkInterval != 0 || player >= world.Players.Count || !world.Players[player].IsComputer) return orders; // a mission may add him later
        var enemies = world.Units.Cast<Entity>().Concat(world.Buildings).Where(e => !world.AreAllies(e.Owner, player) && e is not Building { Type.IsWall: true } && world.CanSee(player, e)).ToList();
        ChooseRival(world, enemies);
        enemies.RemoveAll(e => e.Owner != rival && !(e is Unit u && IsThreat(world, u)));
        long reserved = Construct(world, enemies, orders);
        reserved += Invest(world, enemies, orders, reserved);
        Train(world, enemies, orders, reserved);
        DoBusiness(world, enemies, orders, reserved);
        Fight(world, enemies, orders);
        Mend(world, orders, reserved);
        Strike(world, enemies, orders);
        AvoidWorms(world, orders);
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

    private static bool Turns(Weapon? weapon) => weapon is { DeviateTicks: > 0 } or { LeechPerTick: > 0 };
    /// <summary>Those who can fold space do not walk.</summary>
    private Command Go(World world, Unit u, Cell goal) => u.Type.TeleportSleep > 0 && !world.IsAsleep(u) ? new TeleportCommand(player, u.Id, goal) : new MoveCommand(player, u.Id, goal);
    private const int RepairReserve = 300;
    private const int SaboteurReserve = 1000;

    /// <summary>
    /// Saves up for what pays off later, one thing at a time: harvesters, upgrades, and the buildings that the best units need.
    /// Only while the army holds its own. Returns the money to leave alone.
    /// </summary>
    private long Invest(World world, List<Entity> enemies, List<Command> orders, long reserved)
    {
        var own = world.Buildings.Where(b => b.Owner == player && b.PackingLeft == 0 && b.SellingLeft == 0).ToList();
        if (own.Find(b => b.Upgrading) is { } busy) return busy.Type.UpgradeCost - busy.UpgradePaid;
        if (reserved > 0) return 0;
        if (!own.Exists(b => b.DockCell != null)) return 0;
        Building? factory = own.Find(b => b.Type.Produces?.Any(t => t.IsHarvester) == true);
        if (IsBehind(world, enemies) || enemies.OfType<Unit>().Any(u => u.Type is { IsArmed: true, MoveClass.Flies: false } && IsThreat(world, u))) return 0;

        Player me = world.Players[player];
        Building? yard = own.Find(b => b.Type.Builds != null && b.SetupLeft == 0 && b.Queue.Count == 0);
        int harvesters = world.AllUnits.Count(u => u.Home == player && u.Type.IsHarvester);
        int refineries = own.Count(b => b.DockCell != null);
        bool spice = world.Map.TotalSpice() > 0;

        long Save(long cost, Command order)
        {
            if (me.Credits >= cost) orders.Add(order);
            return cost;
        }
        long Build(Func<BuildingType, bool> match)
        {
            if (yard == null) return 0;
            int item = Find(yard, match);
            if (item < 0) return 0;
            if (me.PowerUsed + yard.Type.Builds![item].PowerUsed > me.PowerGenerated && Find(yard, t => t.PowerGenerated > 0) is >= 0 and var power) item = power;
            return Save(yard.Type.Item(item).Cost, new TrainCommand(player, yard.Id, item));
        }
        int Find(Building b, Func<BuildingType, bool> match)
        {
            for (int i = 0; i < b.Type.Builds!.Count; i++)
                if (match(b.Type.Builds[i]) && world.LockOn(b, i) == OrderLock.None) return i;
            return -1;
        }
        long Harvester(int wanted)
        {
            if (factory == null) return 0;
            int item = IndexOf(factory.Type.Produces!, t => t.IsHarvester);
            if (!spice || harvesters >= Math.Min(wanted, settings.MaxHarvesters) || world.LockOn(factory, item) != OrderLock.None || factory.Queue.Count > 0) return 0;
            return Save(factory.Type.Item(item).Cost, new TrainCommand(player, factory.Id, item));
        }
        long Upgrade(Func<Building, bool> match)
        {
            var next = own.Where(b => match(b) && b.SetupLeft == 0 && world.CanUpgrade(b) && Enumerable.Range(0, b.Type.ItemCount).Any(i => world.LockOn(b, i) == OrderLock.Upgrade))
                .MinBy(b => (b.Type.UpgradeCost, b.Id));
            return next == null ? 0 : Save(next.Type.UpgradeCost, new UpgradeCommand(player, next.Id, true));
        }

        long cost = Harvester(3);
        if (cost == 0) cost = Upgrade(b => b == factory);
        if (cost == 0 && spice && refineries < settings.Refineries) cost = Build(t => t.Dock != null);
        if (cost == 0) cost = Harvester(settings.MaxHarvesters);
        if (cost == 0 && yard != null) cost = Build(t => own.TrueForAll(b => b.Type.Name != t.Name) && Unlocks(world, yard, own, t));
        if (cost == 0) cost = Upgrade(b => b.Type.Produces != null);
        if (cost == 0) cost = Upgrade(_ => true);
        if (cost == 0 && own.Count(b => b.Type.IsHelipad) < settings.Helipads &&
            own.Exists(b => b.Type.Produces != null && Enumerable.Range(0, b.Type.ItemCount).Any(i => b.Type.Produces[i].Ammo > 0 && world.LockOn(b, i) == OrderLock.None)))
            cost = Build(t => t.IsHelipad);
        if (cost == 0 && settings.UsesSuperweapons && !own.Exists(b => b.Type.Special != null)) cost = Build(t => t.Special != null);
        return cost;
    }

    private bool IsBehind(World world, List<Entity> enemies) =>
        world.Units.Where(u => u.Owner == player).Sum(Worth) * 10 < enemies.OfType<Unit>().Sum(Worth) * 9;

    /// <summary>What a fighting unit is worth in a comparison of armies.</summary>
    private static long Worth(Unit u) => u.Type.MoveClass.Flies ? 0 : Strength(u.Type, u.Health + u.Shield); // aircraft fight their own war
    private static long Worth(Building b) => Strength(PerSecond(b.Type.Weapon), b.Health);

    /// <summary>
    /// Grows with both damage and health, so that two of a kind count twice as much as one. Prices would mislead:
    /// some dear units are made for one kind of target. Damage is averaged over soft and heavy armour.
    /// </summary>
    private static long Strength(UnitType type, int health) => Strength(PerSecond((type.DugIn ?? type).Weapon ?? type.Weapon) + PerSecond((type.DugIn ?? type).Second), health);
    private static long Strength(long perSecond, int health) => World.Root(perSecond * health);
    private static long PerSecond(Weapon? weapon) => weapon == null ? 0 : 500L * (weapon.DamageTo("None") + weapon.DamageTo("Heavy")) / weapon.ReloadTicks;

    /// <summary>Whether something that we could make waits for this building, directly or through other buildings.</summary>
    private bool Unlocks(World world, Building yard, List<Building> own, BuildingType type)
    {
        var options = yard.Type.Builds!;
        return own.Exists(b => b.Type.Produces != null && Enumerable.Range(0, b.Type.ItemCount).Any(i =>
            world.LockOn(b, i) == OrderLock.Building && Leads(b.Type.Needs(i).Buildings!, 0)));
        bool Leads(IReadOnlyList<string> goal, int depth) => goal.Contains(type.Name, StringComparer.OrdinalIgnoreCase) ||
            (depth < 4 && options.Any(o => goal.Contains(o.Name, StringComparer.OrdinalIgnoreCase) && o.TechLevel <= world.Players[player].TechLevel &&
                o.Requires is { Count: > 0 } next && !world.HasAny(player, next) && Leads(next, depth + 1)));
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
        if (world.Units.FirstOrDefault(u => u.Owner == player && u.Type.Deploys && !u.IsDeviated) is not { Activity: Activity.Idle } vehicle ||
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
            world.AllUnits.Count(u => u.Home == player && u.Type.IsHarvester) < settings.Harvesters) return null;

        int wanted = -1;
        if (!own.Exists(b => b.DockCell != null) && world.Map.TotalSpice() > 0) wanted = Cheapest(t => t.Dock != null);
        // One of each kind of building that trains units, first the own house's.
        if (wanted < 0) wanted = Cheapest(t => !t.IsMinor && t.Produces?.Any(u => !u.MoveClass.Flies) == true && !own.Exists(b => b.Type.Name == t.Name));
        if (wanted < 0 && settings.UsesMinorHouses && own.Count(b => b.DockCell != null) >= settings.Refineries) wanted = Cheapest(t => t.IsMinor && t.Produces != null && !own.Exists(b => b.Type.Name == t.Name));
        if (wanted < 0 && own.Count(b => b.Type.Weapon != null) < settings.Turrets)
        {
            wanted = Cheapest(t => t.Weapon != null);
            // The army comes first: one turret per attack made, more only when rich.
            if (wanted >= 0 && own.Count(b => b.Type.Weapon != null) >= Waves && me.Credits < 2 * options[wanted].Cost) wanted = -1;
        }
        // Something may be out of reach only because its requirement, a power plant, is gone.
        if (wanted < 0) return power >= 0 && me.PowerGenerated == 0 ? power : null;
        return power >= 0 && me.PowerUsed + options[wanted].PowerUsed > me.PowerGenerated ? power : wanted;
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
        foreach (Unit unit in world.AllUnits)
            if (unit.Home == player) Count(unit.BaseType); // deviated ones will be back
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

        int helipads = world.Buildings.Count(b => b.Owner == player && b.Type.IsHelipad), raiders = enemies.Count(e => e is Unit { Type: { MoveClass.Flies: true, IsArmed: true } });
        reserved += setAside;
        long credits = world.Players[player].Credits;
        // Vehicles first: infantry gets what the factories leave, or it would eat up the money for every tank.
        // Behind the enemy it is the other way round, as infantry is there sooner.
        int order = IsBehind(world, enemies) ? 1 : -1;
        foreach (Building b in producers.OrderBy(b => order * b.Type.Produces!.Max(t => t.Cost)))
        {
            if (b.Rally == null && !b.Type.Produces!.All(t => t.MoveClass.Flies) && RallyPoint(world, b, enemies) is { } rally) orders.Add(new RallyCommand(player, b.Id, rally));
            var items = b.Type.Produces!;
            if (reserved > credits)
                foreach (int item in b.Queue)
                    if (!items[item].IsHarvester && !items[item].Deploys) orders.Add(new CancelTrainCommand(player, b.Id, item)); // refunds
            if (b.Queue.Count > 0)
            {
                credits -= items[b.Queue[0]].Cost - b.Paid;
                continue;
            }
            int best = -1;
            for (int i = 0; i < items.Count; i++)
                if (items[i].IsFighter && world.LockOn(b, i) == OrderLock.None && Useful(items[i]) && (best < 0 || Appeal(items[i]) > Appeal(items[best]))) best = i;
            int repairer = IndexOf(items, t => t.Repairs);
            if (repairer >= 0 && world.LockOn(b, repairer) == OrderLock.None && counts.Where(c => c.Key.Repairs).Sum(c => c.Value) < settings.RepairVehicles &&
                counts.Where(c => c.Key is { Weapon: not null, CanBeRepaired: true, MoveClass.Flies: false }).Sum(c => c.Value) >= MendableArmy) best = repairer;
            // Their damage says nothing about their use, so a fixed number goes along with the army.
            int deviator = IndexOf(items, t => Turns(t.Weapon) && counts.GetValueOrDefault(t) < settings.Deviators);
            if (deviator >= 0 && best != repairer && world.LockOn(b, deviator) == OrderLock.None &&
                counts.Where(c => c.Key is { Weapon: not null, CanBeRepaired: true, MoveClass.Flies: false }).Sum(c => c.Value) >= MendableArmy) best = deviator;
            // They neither defend anything nor win battles, so only next to an army that can, and with money that it does not need.
            int saboteur = IndexOf(items, t => t is { Bomb: not null, MoveClass.Flies: false });
            if (saboteur >= 0 && order < 0 && credits - reserved >= SaboteurReserve && world.LockOn(b, saboteur) == OrderLock.None && counts.Where(c => c.Key is { Bomb: not null, MoveClass.Flies: false }).Sum(c => c.Value) < settings.Saboteurs &&
                counts.Where(c => c.Key is { Weapon: not null, MoveClass.Flies: false }).Sum(c => c.Value) >= settings.FirstWave) best = saboteur;
            int engineer = IndexOf(items, t => t.Captures);
            if (engineer >= 0 && order < 0 && credits - reserved >= items[engineer].Cost + SaboteurReserve && world.LockOn(b, engineer) == OrderLock.None && counts.Where(c => c.Key.Captures).Sum(c => c.Value) < settings.Engineers &&
                counts.Where(c => c.Key is { IsFighter: true, MoveClass.Flies: false }).Sum(c => c.Value) >= settings.FirstWave) best = engineer;
            // Dear for what they destroy, so only for those who have more than they can spend.
            int bomber = IndexOf(items, t => t is { Bomb: not null, MoveClass.Flies: true });
            if (bomber >= 0 && order < 0 && credits - reserved >= items[bomber].Cost + SaboteurReserve && world.LockOn(b, bomber) == OrderLock.None && counts.GetValueOrDefault(items[bomber]) < settings.Bombers &&
                counts.Where(c => c.Key is { Weapon: not null, MoveClass.Flies: false }).Sum(c => c.Value) >= settings.FirstWave) best = bomber;
            int scout = IndexOf(items, IsScout);
            if (scout >= 0 && NeedsScout(enemies) && world.LockOn(b, scout) == OrderLock.None && counts.Where(c => IsScout(c.Key)).Sum(c => c.Value) < settings.Scouts &&
                counts.Where(c => c.Key is { Weapon: not null, MoveClass.Flies: false }).Sum(c => c.Value) >= settings.FirstWave) best = scout;
            if (best < 0 || items[best].Cost + reserved > credits + b.Type.Item(best).Cost / 2) continue; // paid bit by bit, so half is enough to begin
            orders.Add(new TrainCommand(player, b.Id, best));
            credits -= items[best].Cost;
        }

        // One strike aircraft per helipad; air defence only against aircraft.
        bool Useful(UnitType t) => !t.MoveClass.Flies || counts.GetValueOrDefault(t) < (t.Ammo > 0 ? helipads : (raiders + 1) / 2);

        // Fighting strength for the price, less for what we already have many of.
        long Appeal(UnitType t)
        {
            int have = 2 + counts.GetValueOrDefault(t);
            long strength = Strength(t, t.MaxHealth + t.MaxShield);
            return (raiders > 0 && t.HitsAir ? 200 : 100) * strength * strength / Math.Max(1, t.Cost) / (have * have);
        }
    }

    /// <summary>All tiles at most two away from any of them.</summary>
    private static bool[] CloseTo(World world, IEnumerable<Entity> entities)
    {
        var close = new bool[world.Map.CellCount];
        foreach (Entity e in entities)
        {
            var (at, width, height) = e is Building b ? (b.Origin, b.Type.Width, b.Type.Height) : (((Unit)e).Cell, 1, 1);
            for (int y = at.Y - 2; y < at.Y + height + 2; y++)
                for (int x = at.X - 2; x < at.X + width + 2; x++)
                    if (new Cell(x, y) is var c && world.Map.Contains(c) && DistanceSquared(c, e) <= 4) close[world.Map.Index(c)] = true;
        }
        return close;
    }

    /// <summary>A little way along the road to the nearest enemy.</summary>
    private Cell? RallyPoint(World world, Building b, List<Entity> enemies)
    {
        if (enemies.Count == 0) return null;
        pathfinder ??= new Pathfinder(world.Map);
        bool[] near = CloseTo(world, enemies);
        var road = pathfinder.FindNearest(b.ExitCell!.Value, c => near[world.Map.Index(c)], MoveClass.Vehicle);
        return road is { Count: > 0 } ? HighGroundNear(world, road[Math.Min(6, road.Count / 4)]) : null;
    }

    private void Fight(World world, List<Entity> enemies, List<Command> orders)
    {
        attackers.RemoveWhere(id => !world.Units.Any(u => u.Id == id && u.Owner == player));
        var aircraft = world.Units.Where(u => u.Owner == player && u.Type is { Weapon: not null, MoveClass.Flies: true }).ToList();
        var army = world.Units.Where(u => u.Owner == player && u.Type is { IsFighter: true, MoveClass.Flies: false }).ToList();
        Retreat(world, army, orders);
        var home = army.Where(u => !attackers.Contains(u.Id) && !recovering.Contains(u.Id)).ToList();
        var armed = enemies.Where(e => e is Unit { Type.IsArmed: true }).ToList();

        var threats = armed.Where(e => IsThreat(world, (Unit)e)).ToList();
        armed.AddRange(enemies.Where(e => e is Building { Type.Weapon: not null }));
        Fly(world, aircraft, enemies, armed, threats, orders);
        Tend(world, armed, orders);
        Sabotage(world, enemies, armed, orders);
        bool raided = threats.Exists(e => e is Unit { Type.MoveClass.Flies: false }); // aircraft alone do not tie the army down
        int needed = Math.Min(settings.MaxWave, settings.FirstWave + Waves * settings.WaveGrowth);
        long ready = home.Sum(Worth), away = army.Where(u => attackers.Contains(u.Id)).Sum(Worth);
        long defence = enemies.OfType<Unit>().Sum(Worth) + enemies.OfType<Building>().Where(b => b.Type.Weapon != null).Sum(Worth);
        if (!raided && enemies.Count > 0 && world.Tick >= settings.FirstAttackTick)
        {
            // A clear advantage is used at once, before the enemy recovers. Otherwise wait for a large army, unless even that would be hopeless.
            bool strong = home.Count >= settings.FirstWave && ready * 2 > defence * 3;
            bool large = home.Count >= needed && ready > defence;
            // Without income waiting gains nothing either.
            bool last = home.Count > 0 && world.Map.TotalSpice() == 0 && world.Players[player].Credits < LastCredits;
            if (strong || large || last || home.Count >= 2 * settings.MaxWave)
            {
                foreach (Unit u in home) attackers.Add(u.Id);
                home.Clear();
                Waves++;
                Gather(world, enemies);
            }
            else if (gathering == null && home.Count >= ReinforcementSize && away > 0 && ready + away > defence * 3 / 2)
            {
                foreach (Unit u in home) attackers.Add(u.Id); // keep up the pressure
                home.Clear();
            }
        }

        HashSet<int> dug = DigIn(world, army, enemies, orders);
        foreach (Unit u in home)
            if (!dug.Contains(u.Id) && !threats.Exists(t => t.Id == u.AttackTarget) && Nearest(u, threats) is { } threat)
                orders.Add(new AttackCommand(player, u.Id, threat.Id));

        var wave = army.Where(u => attackers.Contains(u.Id)).ToList();
        Escort(world, wave, enemies, orders);
        if (gathering is { } place)
        {
            int there = wave.Count(u => DistanceSquared(place, u) <= GatherRadius * GatherRadius);
            if (wave.Count == 0 || there * 4 >= wave.Count * 3 || world.Tick >= gatherUntil) gathering = null;
        }
        foreach (Unit u in wave)
        {
            if (dug.Contains(u.Id)) continue;
            if (armed.Exists(e => e.Id == u.AttackTarget)) continue; // already fighting something that shoots
            var close = armed.Where(e => DistanceSquared(u.Cell, e) <= settings.NoticeRadius * settings.NoticeRadius).ToList();
            Entity? target = Nearest(u, close);
            if (target == null && gathering is { } spot)
            {
                if (u.Activity == Activity.Idle && DistanceSquared(spot, u) > GatherRadius * GatherRadius / 4) orders.Add(Go(world, u, spot));
                continue;
            }
            if (target == null && u.AttackTarget == 0) // what makes new enemies first
                target = Nearest(u, enemies.Where(e => e is Building { Type: var t } && (t.Produces != null || t.Builds != null)).ToList()) ??
                    Nearest(u, enemies.Where(e => e is Building).ToList()) ?? Nearest(u, enemies);
            if (target != null) orders.Add(new AttackCommand(player, u.Id, (WallInTheWay(world, u, target) ?? target).Id));
        }
    }

    /// <summary>
    /// Strike aircraft go out together, and only with full ammunition, to where the least can shoot back at them.
    /// Air defence takes on enemy aircraft that come close.
    /// </summary>
    private void Fly(World world, List<Unit> aircraft, List<Entity> enemies, List<Entity> armed, List<Entity> threats, List<Command> orders)
    {
        var strike = aircraft.Where(u => u.Type.Ammo > 0).ToList();
        foreach (Unit u in aircraft.Where(u => u.Type.Ammo == 0 && u.AttackTarget == 0))
            if (Nearest(u, threats.Where(e => e is Unit { Type.MoveClass.Flies: true }).ToList()) is { } raider) orders.Add(new AttackCommand(player, u.Id, raider.Id));

        var guards = armed.Where(e => e is Unit u ? u.Type.HitsAir : ((Building)e).Type.Weapon!.HitsAir).ToList();
        int Danger(Entity e)
        {
            Cell at = e is Unit u ? u.Cell : ((Building)e).Origin;
            return guards.Count(g => DistanceSquared(at, g) <= GuardedRadius * GuardedRadius);
        }
        foreach (Unit u in world.Units.Where(u => u.Owner == player && u.Type is { Bomb: not null, MoveClass.Flies: true } && u.AttackTarget == 0 && world.Tick >= settings.FirstAttackTick))
        {
            // The bomb and the pilot's: what they destroy together counts in full, anything else by the damage.
            long Gain(Building b) => (long)b.Type.Cost * Math.Min(b.Health, u.Type.Bomb!.DamageTo(b.Armour) + (u.Type.Pilot?.Bomb?.DamageTo(b.Armour) ?? 0)) / b.Health;
            if (enemies.OfType<Building>().Where(b => Danger(b) <= 1).MaxBy(b => (Gain(b), -b.Id)) is { } victim) orders.Add(new AttackCommand(player, u.Id, victim.Id));
        }
        if (strike.Count == 0 || !strike.TrueForAll(u => u.Activity == Activity.Idle && u.Ammo == u.Type.Ammo)) return;
        Cell from = strike[0].Cell;
        var target = enemies.Where(e => strike[0].Type.WeaponFor(e) != null && e is Building or Unit { Type.IsHarvester: true })
            .Concat(threats.Where(e => e is Unit { Type.MoveClass.Flies: false }))
            .MinBy(e => (Danger(e), e is Unit ? 0 : 1, DistanceSquared(from, e), e.Id));
        if (target == null || Danger(target) > MaxGuards) return;
        foreach (Unit u in strike) orders.Add(new AttackCommand(player, u.Id, target.Id));
    }

    private const int SaboteurGap = 60; // ticks between two of them, or the first one's bomb would kill the second
    private const int SaboteurStride = 10; // tiles to go before the next look at the way
    private const int SaboteurRun = 12; // tiles that he covers whatever happens
    private readonly SortedDictionary<int, (int Building, int Risk)> missions = new(); // by saboteur
    private int nextSaboteur;

    /// <summary>
    /// Saboteurs and engineers go one after the other to where they destroy the most, once there are enough of them or while the army keeps the enemy busy.
    /// Alone and on foot they would not get past anybody, so they only set out if there is a way around all guns, or all but one.
    /// </summary>
    private void Sabotage(World world, List<Entity> enemies, List<Entity> armed, List<Command> orders)
    {
        var men = world.Units.Where(u => u.Owner == player && (u.Type is { Bomb: not null, MoveClass.Flies: false } || u.Type.Captures)).ToList();
        foreach (int id in missions.Where(m => !men.Exists(u => u.Id == m.Key) || !enemies.Exists(e => e.Id == m.Value.Building)).Select(m => m.Key).ToList()) missions.Remove(id);
        if (men.Count == 0) return;
        pathfinder ??= new Pathfinder(world.Map);
        int[]? guns = null; // how many cover each tile
        int Guns(Cell c) => (guns ??= Covered(world, armed))[world.Map.Index(c)];

        foreach (Unit u in men)
        {
            if (!missions.TryGetValue(u.Id, out var mission)) continue;
            var goal = (Building)enemies.Find(e => e.Id == mission.Building)!;
            var way = pathfinder.FindNearest(u.Cell, c => DistanceSquared(c, goal) <= 1, u.Type.MoveClass, c => Guns(c) > mission.Risk,
                c => Math.Max(0, Math.Max(Math.Max(goal.Origin.X - c.X - 1, c.X - goal.Origin.X - goal.Type.Width), Math.Max(goal.Origin.Y - c.Y - 1, c.Y - goal.Origin.Y - goal.Type.Height))) * Pathfinder.Straight);
            if (way != null && way.Count > SaboteurStride) orders.Add(new MoveCommand(player, u.Id, way[SaboteurStride]));
            else if (way == null && Guns(u.Cell) == 0 && DistanceSquared(u.Cell, goal) > SaboteurRun * SaboteurRun)
            {
                missions.Remove(u.Id); // somebody has moved into the way: stop and look again
                orders.Add(new StopCommand(player, u.Id));
            }
            // Near the end, or once he is in range anyway, there is nothing left but to run.
            else if (u.AttackTarget != goal.Id) orders.Add(new AttackCommand(player, u.Id, goal.Id));
        }

        var waiting = men.Where(u => !missions.ContainsKey(u.Id) && u.Activity != Activity.Attacking).ToList(); // a pilot already knows where to go
        foreach (Unit u in waiting.Where(u => u.Activity == Activity.Idle)) GoHome(world, u, world.Buildings.Where(b => b.Owner == player).ToList(), orders);
        if (waiting.Count == 0 || world.Tick < nextSaboteur || world.Tick < settings.FirstAttackTick) return;
        bool distracted = attackers.Count > 0 && gathering == null;
        if (!distracted && missions.Count == 0 && waiting.Count < settings.Saboteurs) return;
        nextSaboteur = world.Tick + SaboteurGap;
        Unit next = waiting[0];
        Weapon? bomb = next.Type.Bomb; // an engineer has none
        int radius = (bomb?.BlastRadius ?? 0) / World.CellSize + 1;
        var targets = enemies.OfType<Building>().Where(b => Gain(b) > 0 && (bomb == null ||
            !world.Units.Any(u => u.Owner == player && !men.Contains(u) && !u.Type.MoveClass.Flies && DistanceSquared(u.Cell, b) <= radius * radius))).ToDictionary(b => b.Id);
        for (int risk = 0; risk <= 1; risk++)
        {
            // One search finds everything that can be reached: it goes on until nothing is missing.
            var reached = new SortedSet<int>();
            pathfinder.FindNearest(next.Cell, c =>
            {
                foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
                    if (new Cell(c.X + dx, c.Y + dy) is var side && world.Map.Contains(side) && targets.ContainsKey(world.Map.BuildingAt(side))) reached.Add(world.Map.BuildingAt(side));
                return reached.Count == targets.Count;
            }, next.Type.MoveClass, c => Guns(c) > risk);
            if (reached.Count == 0) continue;
            missions[next.Id] = (reached.MaxBy(id => (Gain(targets[id]), -id)), risk);
            return; // he starts with the next thought
        }

        // Destroying something is worth twice as much as the same damage to a building that is left standing and gets repaired.
        long Gain(Building b)
        {
            if (bomb == null) return b.Type.CanBeCaptured && !missions.Values.Any(m => m.Building == b.Id) ? 200L * b.Type.Cost + 1 : 0;
            int damage = bomb.DamageTo(b.Armour), health = b.Health - missions.Values.Count(m => m.Building == b.Id) * damage;
            return health <= 0 ? 0 : damage >= health ? 200L * b.Type.Cost : 100L * b.Type.Cost * damage / b.Type.MaxHealth;
        }
    }

    /// <summary>For every tile, how many enemies could soon shoot at somebody there.</summary>
    private static int[] Covered(World world, List<Entity> armed)
    {
        var guns = new int[world.Map.CellCount];
        foreach (Entity e in armed)
        {
            var (first, second) = e is Unit u ? (u.Type.Weapon, u.Type.Second) : (((Building)e).Type.Weapon, null);
            int range = Math.Max(first is { HitsGround: true } ? first.Range : 0, second is { HitsGround: true } ? second.Range : 0);
            if (range == 0) continue;
            int reach = range / World.CellSize + (e is Unit ? 2 : 1);
            Cell at = e is Unit unit ? unit.Cell : ((Building)e).Origin;
            for (int y = -reach; y <= reach; y++)
                for (int x = -reach; x <= reach; x++)
                    if (x * x + y * y <= reach * reach && new Cell(at.X + x, at.Y + y) is var c && world.Map.Contains(c)) guns[world.Map.Index(c)]++;
        }
        return guns;
    }

    private readonly SortedSet<int> recovering = new();
    private const int RetreatRadius = 8;

    /// <summary>Badly damaged attackers drive home and stay out of attacks until they have recovered, by themselves or in the care of a repair vehicle.</summary>
    private void Retreat(World world, List<Unit> army, List<Command> orders)
    {
        bool repairs = army.Count > 0 && world.Units.Any(u => u.Owner == player && u.Type.Repairs);
        bool CanRecover(Unit u) => !u.IsDeviated && (u.Type.SelfRepair > 0 || (repairs && u.Type.CanBeRepaired));
        recovering.RemoveWhere(id => army.Find(u => u.Id == id) is not { } u || !CanRecover(u) || u.Health * 4L >= u.Type.MaxHealth * 3L);
        var shelters = world.Buildings.Where(b => b.Owner == player && b.Type.Weapon == null).ToList();
        if (shelters.Count == 0)
        {
            recovering.Clear();
            return;
        }
        foreach (Unit u in army)
        {
            if (attackers.Contains(u.Id) && CanRecover(u) && (u.Health + u.Shield) * 100L < (long)settings.RetreatPercent * (u.Type.MaxHealth + u.Type.MaxShield))
            {
                attackers.Remove(u.Id);
                recovering.Add(u.Id);
            }
            else if (!recovering.Contains(u.Id) || u.Activity != Activity.Idle) continue;
            GoHome(world, u, shelters, orders);
        }
    }

    private void GoHome(World world, Unit u, List<Building> shelters, List<Command> orders)
    {
        if (shelters.MinBy(b => (DistanceSquared(u.Cell, b), b.Id)) is not { } shelter || DistanceSquared(u.Cell, shelter) <= RetreatRadius * RetreatRadius) return;
        if (Placement.Around(shelter.Origin, RetreatRadius).Where(c => world.Map.CanPass(c, u.Type.MoveClass) && world.OccupantAt(c) == 0).Cast<Cell?>().FirstOrDefault() is { } spot)
            orders.Add(Go(world, u, spot));
    }

    /// <summary>The repair vehicle goes to whoever needs it, the army included, but stays away from the fighting.</summary>
    private void Tend(World world, List<Entity> armed, List<Command> orders)
    {
        foreach (Unit u in world.Units)
        {
            if (u.Owner != player || !u.Type.Repairs) continue;
            bool Safe(Unit t) => !armed.Exists(e => DistanceSquared(t.Cell, e) <= GuardedRadius * GuardedRadius);
            if (u.Patient != 0 && world.Units.FirstOrDefault(t => t.Id == u.Patient) is { } now && Safe(now)) continue;
            var hurt = world.Units.Where(t => World.CanMend(u, t) && t.Health < t.Type.MaxHealth / 4 * 3 && Safe(t)).MinBy(t => (DistanceSquared(u.Cell, t), t.Id));
            if (hurt != null) orders.Add(new MendCommand(player, u.Id, hurt.Id));
            else if (u.Patient != 0) orders.Add(new StopCommand(player, u.Id));
        }
    }

    private const int MendableArmy = 4;
    private const int GuardedRadius = 10;
    private const int MaxGuards = 3;
    private const int LastCredits = 500;
    private const int ReinforcementSize = 4;
    private const int GatherRadius = 8;
    private const int GatherDistance = 30; // tiles of road left to the enemy
    private Cell? gathering;
    private int gatherUntil;

    /// <summary>The wave meets before the enemy's base, so that fast units do not arrive alone.</summary>
    private void Gather(World world, List<Entity> enemies)
    {
        gathering = null;
        if (world.Buildings.FirstOrDefault(b => b.Owner == player && b.ExitCell != null) is not { } from) return;
        pathfinder ??= new Pathfinder(world.Map);
        bool[] near = CloseTo(world, enemies.Where(e => e is Building));
        var road = pathfinder.FindNearest(from.ExitCell!.Value, c => near[world.Map.Index(c)], MoveClass.Vehicle);
        if (road == null || road.Count < 2 * GatherDistance) return;
        gathering = HighGroundNear(world, road[^GatherDistance]);
        gatherUntil = world.Tick + 4 * 20 * road.Count / 10; // plenty for the slowest, but not for ever
    }

    private const int SaboteurNoticed = 10; // tiles; what most buildings see in the original rules. A lone man does not alarm the base from further away.

    /// <summary>Close to our base, or shooting at one of our harvesters.</summary>
    private bool IsThreat(World world, Unit enemy)
    {
        int radius = enemy.Type.Bomb != null || enemy.Type.Captures ? Math.Min(SaboteurNoticed, settings.DefendRadius) : settings.DefendRadius;
        return world.Buildings.Any(b => b.Owner == player && DistanceSquared(enemy.Cell, b) <= radius * radius) ||
            (enemy.AttackTarget != 0 && world.Units.Any(u => u.Id == enemy.AttackTarget && u.Owner == player && u.Type.IsHarvester));
    }

    /// <summary>The closest target the unit's weapon can hit; the lowest id wins a tie.</summary>
    private static Entity? Nearest(Unit unit, List<Entity> targets)
    {
        // Deviators look for somebody armed to turn, but must not keep others from shooting at the unarmed.
        if (unit.Type.Weapon is { DeviateTicks: > 0 } gas)
        {
            bool Worthwhile(Entity e) => World.CanDeviate(gas, e) && e is Unit { Type.Weapon: not null };
            targets = targets.Exists(Worthwhile) ? targets.Where(Worthwhile).ToList() : targets.Where(e => !World.CanDeviate(gas, e)).ToList();
        }
        else if (unit.Type.Weapon is { LeechPerTick: > 0 } bite && targets.Exists(e => World.CanLeech(bite, e) && e is Unit { Larva: null }))
            targets = targets.Where(e => World.CanLeech(bite, e) && e is Unit { Larva: null }).ToList();
        Entity? best = null;
        foreach (Entity e in targets)
            if (unit.Type.WeaponFor(e) != null && (best == null ||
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
