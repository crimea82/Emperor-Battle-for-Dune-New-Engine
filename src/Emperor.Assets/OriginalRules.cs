using Emperor.Sim;

namespace Emperor.Assets;

/// <summary>
/// Turns the original Rules.txt into simulation types. Not covered: what the simulation has no use for.
/// </summary>
/// <param name="minor">Minor houses that are allied with the player.</param>
/// <param name="level">Changes every price and building time, as the rules say for this level.</param>
public sealed class OriginalRules(RulesFile rules, Difficulty level = Difficulty.Normal, IReadOnlyList<MinorHouse>? minor = null)
{
    /// <summary>By most comments in the original files, such as "875 // 35 seconds" in ai_difficulty.ini; two in Rules.txt fit 20 instead.</summary>
    public const int TicksPerSecond = 25;
    public const int UnitsPerTile = 32;   // Rules.txt: "Tile is equal to 32"
    private const int HarvestPerTick = 2; // not found in the rules; same as the harvester's UnloadRate

    private readonly Dictionary<string, UnitType> units = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The rules give a time only for the refinery pad; we use it for all.</summary>
    private const int DefaultUpgradeTicks = 720;

    /// <summary>Credits in one full tile of spice.</summary>
    public int SpiceValue => (int)rules.Number("General", "SpiceValue");

    public UnitType Unit(string name)
    {
        if (units.TryGetValue(name, out var known)) return known;
        bool harvester = rules.Flag(name, "Harvester") == true;
        bool saboteur = rules.Flag(name, "Saboteur") == true;
        bool eye = rules.Flag(name, "EyeInTheSky") == true;
        bool infiltrator = rules.Flag(name, "Infiltrator") == true, projector = rules.Flag(name, "Projector") == true;
        List<Weapon> weapons = WeaponsOf(name);
        if (rules.Flag(name, "AdvancedSardaukar") == true) weapons.AddRange(WeaponsOf(name, dugIn: true).Where(knife => !weapons.Contains(knife))); // the knife, for those next to him
        if (rules.Flag(name, "NiabTank") == true) weapons = weapons.Select(w => w with { Pierces = true }).ToList(); // "goes through everything", says the description, not the rules
        var type = new UnitType(name,
            rules.Flag(name, "CanFly") == true ? MoveClass.Air : MoveClass.Over(rules.List(name, "Terrain").Select(ParseTerrain).ToArray()),
            Speed: ToSim(rules.Number(name, "Speed")),
            SpiceCapacity: harvester ? Whole(name, "SpiceCapacity") : 0,
            HarvestPerTick: harvester ? HarvestPerTick : 0,
            UnloadPerTick: harvester ? Whole(name, "UnloadRate") : 0,
            MaxHealth: Whole(name, "Health"),
            Armour: rules.List(name, "Armour").FirstOrDefault() ?? "None",
            Weapon: weapons.FirstOrDefault(), Second: weapons.Skip(1).FirstOrDefault(),
            Cost: Price(name, "Cost"),
            BuildTicks: Time(Whole(name, "BuildTime")),
            Size: Math.Max(1, Whole(name, "Size")),
            Deploys: rules.Flag(name, "MCV") == true,
            TechLevel: Whole(name, "TechLevel"),
            NeedsUpgrade: rules.Flag(name, "UpgradedPrimaryRequired") == true,
            Requires: rules.List(name, "SecondaryBuilding"),
            Ammo: rules.Flag(name, "Ornithoptor") == true ? ShotsOf(name) : 0,
            Carries: rules.Flag(name, "Carryall") == true ? Carries.Harvesters : rules.Flag(name, "AdvancedCarryall") == true ? Carries.Anything : Carries.Nothing,
            ComesWith: harvester ? HarvesterCarryall() : null,
            Repairs: rules.Flag(name, "Repair") == true,
            CanBeRepaired: rules.Flag(name, "CanBeRepaired") != false,
            MaxShield: Whole(name, "ShieldHealth"), ShieldRepair: Whole(name, "CanSelfRepairShield"), SelfRepair: Whole(name, "CanSelfRepair"),
            CanBeDeviated: rules.Flag(name, "CanBeDeviated") != false,
            Score: Whole(name, "Score"), Promotions: rules.Promotions(name).Select(PromotionOf).ToList(),
            Bomb: (saboteur || eye || infiltrator) && rules.Text(name, "Resource") is { } bomb ? BombOf(bomb) : null,
            DeathBlast: (saboteur || infiltrator) && rules.Text(name, "ExplosionType") is { } blast ? BombOf(blast) : null,
            Pilot: eye ? PilotOf(name) : null,
            HidesWhenStill: rules.Flag(name, "StealthedWhenStill") == true, DetectionRange: DetectionOf(name),
            Spared: rules.Flag(name, "ExcludeFromSkirmishLose") == true, SightRange: SightOf(name),
            TastyToWorms: rules.Flag(name, "TastyToWorms") == true, WormAttraction: Whole(name, "WormAttraction"),
            HeightBonus: rules.Flag(name, "GetsHeightAdvantage") != false,
            Crushes: rules.Flag(name, "Crushes") == true, Crushable: rules.Flag(name, "Crushable") == true, CanBePinned: rules.Flag(name, "CanBeSuppressed") == true,
            Captures: rules.Flag(name, "Engineer") == true,
            OnFoot: rules.Flag(name, "Infantry") == true, Seats: rules.Flag(name, "APC") == true ? Seats : 0,
            HurtSlowdown: Whole(name, "HitSlowDownAmount"), HurtSlowdownTicks: Whole(name, "HitSlowDownDuration"), SpoilsSpice: Whole(name, "RemoveSpice"),
            Meltdown: rules.Flag(name, "Devastator") == true && rules.Text(name, "Resource") is { } reactor ? BombOf(reactor) : null,
            AlwaysHides: rules.Flag(name, "Stealthed") == true, CanBeLeeched: rules.Flag(name, "CantBeLeeched") != true,
            RevealRange: infiltrator ? Whole(name, "BlastRadius") * World.CellSize : 0, RevealTicks: infiltrator ? Whole(name, "Damage") : 0, // that is what the comments say they mean here
            ProjectRange: projector ? weapons.FirstOrDefault()?.Range ?? 0 : 0, ReplicaTicks: projector ? Whole(name, "Lifespan") : 0,
            TeleportSleep: rules.Flag(name, "NiabTank") == true ? Whole(name, "TeleportSleepTime") : 0);
        if (rules.Flag(name, "AdvancedFremen") == true && rules.Text(name, "Resource") is { } worm && rules.Has(worm))
            type = type with { Mount = Unit(worm), RideTicks = Whole("General", "WormRiderLifespan"), MinWormWait = Whole("General", "MinWormRideWaitDelay"), MaxWormWait = Whole("General", "MaxWormRideWaitDelay") };
        if (rules.Flag(name, "DeployInf") == true || rules.Flag(name, "Kobra") == true)
        {
            List<Weapon> big = WeaponsOf(name, dugIn: true);
            type = type with { DugIn = type with { Weapon = big.FirstOrDefault(), Second = big.Skip(1).FirstOrDefault() } };
        }
        else if (rules.Flag(name, "DustScout") == true && rules.Text(name, "SpecialGround") is { } ground) // "invisible to the enemy while submerged"
            type = type with { DigsInOn = ParseTerrain(ground), DugIn = type with { Weapon = null, Second = null, HidesWhenStill = true } };
        return units[name] = type;
    }

    /// <summary>The list of types that names this one, or null.</summary>
    public string? KindOf(string name) => new[] { "BuildingTypes", "UnitTypes", "BulletTypes" }.FirstOrDefault(list => rules.Section(list).Any(l => l.Key.Equals(name, StringComparison.OrdinalIgnoreCase)));

    public InfantryRules Infantry() => new(Whole("General", "SuppressionProb"), Whole("General", "SuppressionDelay"));

    /// <summary>
    /// Every kind of infantry has "Armour = None, 50, InfRock" or the like: only half of the damage gets through there. The rules give it for each,
    /// but as it never differs, one value will do.
    /// </summary>
    public GroundRules Ground() => new(Whole("General", "HeightRangeBonus") * World.CellSize, Whole("General", "InfRockRangeBonus") * World.CellSize,
        Whole("General", "InfDamageRangeBonus"), rules.Section("UnitTypes").Select(l => rules.List(l.Key, "Armour").ToList())
            .FirstOrDefault(a => a.Count >= 3 && a[2].Equals("InfRock", StringComparison.OrdinalIgnoreCase)) is { } armour ? (int)RulesFile.Number(armour[1]) : 100);

    /// <summary>Null if the rules have none. The surface worm bites with the gun that they give it.</summary>
    public WormRules? Worms() => !rules.Has("SurfaceWorm") || WeaponsOf("SurfaceWorm").FirstOrDefault() is not { } bite ? null : new WormRules(
        Whole("General", "MaximumSurfaceWorms"), Math.Max(1, Whole("General", "ChanceOfSurfaceWorm")), Math.Max(1, Whole("General", "ChanceOfVerticalWorm")),
        Whole("General", "SurfaceWormMinLife"), Whole("General", "SurfaceWormMaxLife"), Whole("General", "SurfaceWormDisappearHealth"),
        Whole("General", "MinimumTicksWormCanAppear"), Whole("General", "WormAttractionRadius"), SightOf("SurfaceWorm"),
        ToSim(rules.Number("SurfaceWorm", "Speed")), Whole("SurfaceWorm", "Health"), bite);

    /// <summary>What goes off where it is instead of being fired. It carries the bullet's own name, as there is no gun.</summary>
    public Weapon? BombOf(string bullet) =>
        rules.Has(bullet) && WeaponOf(bullet, 0, bullet, 1, 1) is { } bomb ? bomb with { Speed = 0, Arcs = false } : null;

    private int DetectionOf(string name) => (int)(rules.Number(name, "UnstealthRange") * World.CellSize); // given in tiles

    /// <summary>
    /// "4,8,InfRock" is not explained in the rules. We take the larger number: with the smaller one, most vehicles would shoot much further than they see.
    /// </summary>
    private int SightOf(string name) => rules.List(name, "ViewRange").Select(v => (int)RulesFile.Number(v)).DefaultIfEmpty(0).Max();

    /// <summary>Not covered: "Elite", which the rules do not explain.</summary>
    private static Promotion PromotionOf(IReadOnlyList<(string Key, string Value)> level)
    {
        decimal Value(string key) => level.LastOrDefault(l => l.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value is { } text ? RulesFile.Number(text) : 0;
        return new Promotion((int)Value("VeterancyLevel"), (int)Value("Health"), ToSim(Value("Speed")), (int)Value("CanSelfRepair"),
            (int)Value("ExtraDamage"), (int)Value("ExtraArmour"), (int)Value("ExtraRange"),
            Hides: level.Any(l => l.Key.Equals("StealthedWhenStill", StringComparison.OrdinalIgnoreCase) && l.Value.StartsWith("TRUE", StringComparison.OrdinalIgnoreCase)));
    }

    private const int Seats = 5; // "with space for five foot soldiers", says the description

    /// <summary>"Carryalls are provided free with harvesters", says the original's description. Only one kind can be built.</summary>
    private UnitType? HarvesterCarryall() => rules.Section("UnitTypes").Select(l => l.Key)
        .FirstOrDefault(n => rules.Has(n) && rules.Flag(n, "Carryall") == true && rules.List(n, "PrimaryBuilding").Any()) is { } name ? Unit(name) : null;

    /// <summary>"The pilot, a trained saboteur", says the original's description, but the rules do not name him.</summary>
    private UnitType? PilotOf(string aircraft) => rules.Section("UnitTypes").Select(l => l.Key)
        .FirstOrDefault(n => rules.Has(n) && rules.Flag(n, "Saboteur") == true && rules.Text(n, "House") == rules.Text(aircraft, "House")) is { } name ? Unit(name) : null;

    /// <summary>How many shots an aircraft carries, from its gun.</summary>
    private int ShotsOf(string unit) => rules.List(unit, "TurretAttach").Select(GunOf).FirstOrDefault(g => g != null) is { } gun ? Whole(gun, "TurretBulletCount") : 0;

    public BuildingType Building(string name)
    {
        List<string> layout = rules.All(name, "Occupy");
        if (layout.Count == 0 || layout.Any(row => row.Length != layout[0].Length))
            throw new InvalidDataException($"[{name}] has no usable footprint.");
        // "x,y" where a unit appears, optionally followed by the "x,y" it then drives to.
        Cell? door = rules.All(name, "DeployTile").Select(ParseLastCell).Cast<Cell?>().FirstOrDefault();
        bool refinery = rules.Flag(name, "Refinery") == true;
        List<UnitType> products = refinery ? [] : ProductsOf(name);
        List<UnitType>? goods = rules.Flag(name, "Starport") == true ? GoodsOf(name) : null;
        return new BuildingType(name, layout[0].Length, layout.Count,
            Dock: refinery ? door : null,
            MaxHealth: Whole(name, "Health"),
            Armour: rules.List(name, "Armour").FirstOrDefault() ?? "Building",
            Produces: products.Count > 0 && door != null ? products : null,
            Exit: products.Count > 0 || goods != null ? door : null,
            Layout: layout,
            Cost: Price(name, "Cost"),
            BuildTicks: Time(Whole(name, "BuildTime")),
            PowerGenerated: Whole(name, "PowerGenerated"),
            PowerUsed: Whole(name, "PowerUsed"),
            Builds: rules.Flag(name, "ConYard") == true ? BuildingsOf(name) : null,
            Requires: rules.List(name, "SecondaryBuilding"),
            FreeUnit: refinery && rules.Text(name, "GetUnitWhenBuilt") is { } unit ? Unit(unit) : null,
            Weapon: WeaponsOf(name).FirstOrDefault(),
            WeaponNeedsPower: rules.Flag(name, "DisableWithLowPower") == true,
            PacksInto: rules.Flag(name, "ConYard") == true && rules.Text(name, "Resource") is { } vehicle ? Unit(vehicle) : null,
            TechLevel: Whole(name, "TechLevel"),
            NeedsUpgrade: rules.Flag(name, "UpgradedPrimaryRequired") == true,
            UpgradeCost: products.Count > 0 || rules.Flag(name, "ConYard") == true ? Price(name, "UpgradeCost") : 0, // the others would gain nothing here
            UpgradeTicks: Time((int)rules.Number(name, "UpgradeBuildTime", DefaultUpgradeTicks)),
            UpgradeTechLevel: Whole(name, "UpgradeTechLevel"),
            IsHelipad: rules.Flag(name, "Helipad") == true,
            Score: Whole(name, "Score"), DetectionRange: DetectionOf(name), SightRange: SightOf(name),
            HeightBonus: rules.Flag(name, "GetsHeightAdvantage") != false, CanBeCaptured: rules.Flag(name, "CanBeEngineered") == true,
            Sells: goods is { Count: > 0 } && door != null ? goods : null,
            IsRadar: rules.Flag(name, "Outpost") == true, IsWall: rules.Flag(name, "Wall") == true, IsMinor: MinorHouse.All.Any(m => m.InRules.Equals(rules.Text(name, "House"), StringComparison.OrdinalIgnoreCase)), Special: SpecialOf(name));
    }

    /// <summary>What a construction yard can build, as far as it does something in the simulation.</summary>
    private List<BuildingType> BuildingsOf(string yard)
    {
        var buildings = new List<BuildingType>();
        var idle = new List<BuildingType>(); // do nothing themselves, but others may need them
        foreach (string name in rules.Section("BuildingTypes").Select(l => l.Key).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!rules.Has(name) || !rules.List(name, "PrimaryBuilding").Contains(yard, StringComparer.OrdinalIgnoreCase)) continue;
            // Shared buildings such as the refinery exist once per house and can be built by every yard: keep the yard's own.
            if (!SidesWith(name, yard)) continue;
            BuildingType type = Building(name);
            if (type.IsMinor && type.Produces == null) continue; // Ix has a refinery of its own, and more, for the campaign
            if (type.PowerGenerated > 0 || type.Dock != null || type.Produces != null || type.Weapon != null || type.IsHelipad || type.Sells != null || type.IsRadar || type.IsWall || type.Special != null) buildings.Add(type);
            else idle.Add(type);
        }
        var needed = buildings.SelectMany(b => (b.Requires ?? []).Concat(b.Produces?.SelectMany(u => u.Requires ?? []) ?? [])).ToHashSet(StringComparer.OrdinalIgnoreCase);
        while (idle.Find(b => needed.Contains(b.Name)) is { } step)
        {
            idle.Remove(step);
            buildings.Add(step);
            needed.UnionWith(step.Requires ?? []);
        }
        return buildings.OrderBy(t => t.Weapon != null || t.IsWall).ThenBy(t => t.Cost).ToList();
    }

    /// <summary>
    /// The rules list superweapons as units of the palace. The last thing in "Resource" is what does it. The damage that they give for the hawk and the lightning is left out:
    /// the descriptions speak only of panic and chaos.
    /// </summary>
    private Superweapon? SpecialOf(string palace)
    {
        foreach (string name in rules.Section("UnitTypes").Select(l => l.Key))
        {
            if (!rules.Has(name) || !rules.List(name, "PrimaryBuilding").Contains(palace, StringComparer.OrdinalIgnoreCase)) continue;
            StrikeKind? kind = rules.Flag(name, "DeathHand") == true ? StrikeKind.Missile : rules.Flag(name, "HawkWeapon") == true ? StrikeKind.Panic : rules.Flag(name, "BeamWeapon") == true ? StrikeKind.Madness : null;
            if (kind == null || rules.List(name, "Resource").LastOrDefault() is not { } bullet || BombOf(bullet) is not { } weapon) continue;
            if (rules.Text(name, "ExplosionType") is { } splat && rules.Has(splat)) weapon = weapon with { Pool = SplatOf(splat) };
            return new Superweapon(name, kind.Value, Time(Whole(name, "BuildTime")), weapon,
                kind == StrikeKind.Panic ? Whole("General", "HawkStrikeDuration") : kind == StrikeKind.Madness ? Whole("General", "LightningDuration") : 0, ToSim(rules.Number(name, "Speed")));
        }
        return null;
    }

    private List<UnitType> ProductsOf(string building)
    {
        var products = new List<UnitType>();
        foreach (string name in rules.Section("UnitTypes").Select(l => l.Key).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!rules.Has(name) || !rules.List(name, "PrimaryBuilding").Contains(building, StringComparer.OrdinalIgnoreCase)) continue;
            UnitType type = Unit(name);
            if (IsUseful(type)) products.Add(type);
        }
        return products.OrderBy(t => t.Cost).ToList();
    }

    /// <summary>Only what the simulation can put to use.</summary>
    private static bool IsUseful(UnitType type) => type.Speed > 0 && (type.IsHarvester || type.IsArmed || type.Deploys || type.Carries != Carries.Nothing || type.Repairs || type.DetectionRange > 0);

    /// <summary>Whether something belongs to the same house as the building, to an ally of the player, or to none.</summary>
    private bool SidesWith(string name, string building) => rules.Text(name, "House") is not { } house || house.Equals(rules.Text(building, "House"), StringComparison.OrdinalIgnoreCase) ||
        minor?.Any(m => m.InRules.Equals(house, StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>Everything "Starportable" that the player's houses have.</summary>
    private List<UnitType> GoodsOf(string starport) => rules.Section("UnitTypes").Select(l => l.Key).Distinct(StringComparer.OrdinalIgnoreCase)
        .Where(n => rules.Has(n) && rules.Flag(n, "Starportable") == true && SidesWith(n, starport))
        .Select(Unit).Where(IsUseful).OrderBy(t => t.Cost).ToList();

    public MarketRules Market() => new(Whole("General", "StarportCostUpdateDelay"), Whole("General", "StarportCostVariationPercent"),
        Whole("General", "StarportStockIncreaseDelay"), Whole("General", "StarportStockIncreaseProb"),
        (int)rules.Number("General", "StarportMaxDeliverySingle", 6), (int)rules.Number("General", "FrigateCountdown", 2500), (int)rules.Number("General", "FrigateTimeout", 1000));

    /// <summary>The first weapon only; identical ones, such as the buzzsaw's two guns, are added together.</summary>
    private List<Weapon> WeaponsOf(string unit, bool dugIn = false) => rules.List(unit, "TurretAttach").Select(t => (Turret: t, Gun: GunOf(t)!)).Where(g => g.Gun != null)
        .Where(g => rules.Flag(g.Gun, dugIn ? "TurretDisableIfUnitDeployed" : "TurretDisableIfUnitUndeployed") != true)
        .GroupBy(g => (Bullet: rules.Text(g.Gun, "Bullet")!, Reload: Math.Max(1, Whole(g.Gun, "ReloadCount"))))
        .Select(same => WeaponOf(same.First().Gun, TurnRateOf(same.First().Turret), same.Key.Bullet, same.Key.Reload, same.Count())).OfType<Weapon>().ToList();

    /// <summary>Only for turrets that turn all the way round; with the others the whole unit has to turn. Taken to be degrees per tick.</summary>
    private int TurnRateOf(string turret) =>
        rules.Number(turret, "TurretMinYRotation") <= -180 && rules.Number(turret, "TurretMaxYRotation") >= 180
            ? Math.Max(1, (int)(rules.Number(turret, "TurretYRotationAngle") * Bearings.Circle / 360)) : 0;

    private Weapon? WeaponOf(string gun, int turnRate, string bullet, int reload, int count)
    {
        int damage = Whole(bullet, "Damage") * count, range = (int)(rules.Number(bullet, "MaxRange") * World.CellSize);
        string? warhead = rules.Text(bullet, "Warhead");
        bool leech = rules.Flag(bullet, "Leech") == true; // these have no warhead, so nothing says that any armour helps
        if (damage <= 0 || (range <= 0 && gun != bullet) || (!leech && (warhead == null || !rules.Has(warhead)))) return null;
        var versus = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string armour in rules.Section("ArmourTypes").Select(l => l.Key)) versus[armour] = warhead == null ? 100 : (int)rules.Number(warhead, armour);
        return new Weapon(gun, damage, range, reload,
            HitsGround: rules.Flag(bullet, "AntiGround") ?? true, HitsAir: rules.Flag(bullet, "AntiAircraft") ?? false, versus,
            Speed: SpeedOf(bullet), Homing: rules.Flag(bullet, "Homing") == true, Arcs: rules.Text(bullet, "Speed") == null,
            BlastRadius: ToSim(rules.Number(bullet, "BlastRadius")),
            FriendlyPercent: rules.Flag(bullet, "DamageFriendly") == false ? 0 : (int)rules.Number(bullet, "FriendlyDamageAmount", 100),
            Fades: rules.Flag(bullet, "ReduceDamageWithDistance") != false,
            TurnRate: turnRate,
            LeechPerTick: leech ? Math.Max(1, Whole(bullet, "ShieldHealth")) : 0, LeechesInfantry: rules.Flag(bullet, "Infantry") == true,
            DeviateTicks: rules.Flag(bullet, "Deviate") == true ? Whole("General", "DeviateDuration") : 0,
            Pool: PoolOf(bullet), Ignites: rules.Flag(bullet, "Ignites") != false,
            Pierces: "sound_W".Equals(warhead, StringComparison.OrdinalIgnoreCase)); // "resonates through all targets in its path, enemy or ally"
    }

    /// <summary>The bullet's explosion can leave an object behind that has a life span and bullets of its own.</summary>
    private PoolType? PoolOf(string bullet)
    {
        if (rules.Text(bullet, "ExplosionType") is not { } explosion || !rules.Has(explosion) || rules.Text(explosion, "ExplosionType") is not { } splat || !rules.Has(splat)) return null;
        return SplatOf(splat);
    }

    private PoolType? SplatOf(string splat)
    {
        if (rules.Text(splat, "Resource") is not { } poison || BombOf(poison) is not { } always) return null;
        return new PoolType(splat, Whole(splat, "Lifespan"), always, rules.Text(splat, "ExplosionType") is { } flame ? BombOf(flame) : null, Whole(splat, "Damage"));
    }

    /// <summary>Negative in the rules for what hits at once. Lobbed shells have none, because gravity decides; theirs is ours.</summary>
    private int SpeedOf(string bullet) => rules.Text(bullet, "Speed") == null ? ToSim(LobbedSpeed) : Math.Max(0, ToSim(rules.Number(bullet, "Speed")));
    private const decimal LobbedSpeed = 16;

    /// <summary>Turrets can be chains of joints; the weapon is on the last one.</summary>
    private string? GunOf(string turret)
    {
        for (int depth = 0; depth < 8 && rules.Has(turret); depth++)
        {
            if (rules.Text(turret, "Bullet") is { } bullet) return rules.Has(bullet) ? turret : null;
            if (rules.Text(turret, "TurretNextJoint") is not { } next) return null;
            turret = next;
        }
        return null;
    }

    private int Whole(string section, string key) => (int)rules.Number(section, key);
    private int Price(string section, string key) => Whole(section, key) * Percent("BuildCost") / 100;
    private int Time(int ticks) => Math.Max(1, ticks * Percent("BuildTime") / 100);
    /// <summary>Such as "HardBuildCost".</summary>
    private int Percent(string key) => rules.Has("General") ? (int)rules.Number("General", level + key, 100) : 100;
    private static int ToSim(decimal gameUnits) => (int)(gameUnits * World.CellSize / UnitsPerTile);

    private static Cell ParseLastCell(string value)
    {
        int[] n = value.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        return new Cell(n[^2], n[^1]);
    }

    private static Terrain ParseTerrain(string name) => name.ToLowerInvariant() switch
    {
        "sand" => Terrain.Sand,
        "rock" => Terrain.Rock,
        "cliff" => Terrain.Cliff,
        "nbrock" => Terrain.NonBuildRock,
        "infrock" => Terrain.InfantryRock,
        "dustbowl" => Terrain.Dustbowl,
        "ramp" => Terrain.Ramp,
        _ => throw new InvalidDataException($"Unknown terrain {name}."),
    };
}
