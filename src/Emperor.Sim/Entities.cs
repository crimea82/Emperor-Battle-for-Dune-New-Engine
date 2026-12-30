namespace Emperor.Sim;

/// <param name="Speed">Distance per tick on cost-100 terrain; a tile is <see cref="World.CellSize"/> across.</param>
/// <param name="Size">Width in tiles, for drawing and spacing. Units still occupy a single tile.</param>
/// <param name="Deploys">Can turn into its owner's <see cref="Player.Yard"/>.</param>
/// <param name="TechLevel">The player's tech level must be at least this.</param>
/// <param name="NeedsUpgrade">Only an upgraded building can make this.</param>
/// <param name="Requires">Names of building types of which the player needs any one.</param>
/// <param name="Ammo">Shots until it has to return to a helipad; zero for unlimited.</param>
/// <param name="Carries">What a carryall can pick up.</param>
/// <param name="ComesWith">Another unit that is delivered along with this one for free.</param>
/// <param name="Repairs">Repairs other units.</param>
/// <param name="CanBeRepaired">Infantry cannot in the original.</param>
/// <param name="Second">Another weapon that fires at the same target, in its own rhythm. Only next to a first one.</param>
/// <param name="MaxShield">Takes damage before the health does.</param>
/// <param name="ShieldRepair">What the shield regains per tick, even under fire.</param>
/// <param name="SelfRepair">The same for health.</param>
/// <param name="CanBeDeviated">Can be made to change sides for a while.</param>
/// <param name="Score">What destroying it counts towards a promotion.</param>
/// <param name="DamageTaken">Percent of the damage that gets through.</param>
/// <param name="Promotions">What it gains with experience, lowest level first.</param>
/// <param name="Bomb">What a saboteur carries: it goes off at the target and kills him too.</param>
/// <param name="DeathBlast">Goes off where the unit is killed.</param>
/// <param name="Pilot">Jumps out when an aircraft with a bomb blows itself up, and comes down below it.</param>
/// <param name="HidesWhenStill">Enemies cannot see it while it stands still.</param>
/// <param name="DetectionRange">How far away it finds hidden enemies.</param>
/// <param name="Spared">A player with nothing else left is beaten. Goes for all aircraft anyway.</param>
/// <param name="WormAttraction">The higher, the sooner a worm goes for it. Less than zero drives them away.</param>
/// <param name="SightRange">How far it sees, in tiles.</param>
/// <param name="HeightBonus">Shoots further from above, see <see cref="GroundRules"/>.</param>
/// <param name="Crushes">Runs over enemies that are <paramref name="Crushable"/>.</param>
/// <param name="DugIn">What it is while it stands still for good, see <see cref="World.CanDigIn"/>.</param>
/// <param name="DigsInOn">Only on this kind of ground; anywhere if left out.</param>
/// <param name="OnFoot">May get into vehicles that have <paramref name="Seats"/>.</param>
/// <param name="HurtSlowdown">Percent of speed lost for a while after damage.</param>
/// <param name="SpoilsSpice">How much of it is gone from every tile it drives over.</param>
/// <param name="Meltdown">The blast when it is told to destroy itself.</param>
/// <param name="AlwaysHides">Like <paramref name="HidesWhenStill"/>, but on the move too.</param>
/// <param name="RevealRange">When its bomb goes off, hidden enemies this close show for <paramref name="RevealTicks"/>.</param>
/// <param name="CanBeLeeched">By larvae, or infected if on foot.</param>
/// <param name="IsHollow">A likeness, see <see cref="ProjectCommand"/>.</param>
/// <param name="ProjectRange">How close it has to be to make a likeness, which lasts for <paramref name="ReplicaTicks"/>.</param>
/// <param name="TeleportSleep">Ticks of rest after a <see cref="TeleportCommand"/>; 0 if it cannot do that.</param>
/// <param name="Mount">The worm that it can call on sand and ride for <paramref name="RideTicks"/>.</param>
/// <param name="Captures">Takes over enemy buildings instead of shooting at them.</param>
/// <param name="CanBePinned">Under fire, see <see cref="InfantryRules"/>.</param>
/// <param name="SpiceCapacity">Zero for anything that is not a harvester.</param>
public sealed record UnitType(string Name, MoveClass MoveClass, int Speed,
    int SpiceCapacity = 0, int HarvestPerTick = 0, int UnloadPerTick = 0,
    int MaxHealth = 100, string Armour = "None", Weapon? Weapon = null,
    int Cost = 0, int BuildTicks = 1, int Size = 1, bool Deploys = false,
    int TechLevel = 0, bool NeedsUpgrade = false, IReadOnlyList<string>? Requires = null,
    int Ammo = 0, Carries Carries = Carries.Nothing, UnitType? ComesWith = null,
    bool Repairs = false, bool CanBeRepaired = true, Weapon? Second = null,
    int MaxShield = 0, int ShieldRepair = 0, int SelfRepair = 0, bool CanBeDeviated = true,
    int Score = 0, int DamageTaken = 100, IReadOnlyList<Promotion>? Promotions = null,
    Weapon? Bomb = null, Weapon? DeathBlast = null, UnitType? Pilot = null,
    bool HidesWhenStill = false, int DetectionRange = 0, bool Spared = false, int SightRange = 6,
    bool TastyToWorms = false, int WormAttraction = 0, bool HeightBonus = true,
    bool Crushes = false, bool Crushable = false, bool CanBePinned = false, bool Captures = false,
    UnitType? DugIn = null, Terrain? DigsInOn = null,
    bool OnFoot = false, int Seats = 0, int HurtSlowdown = 0, int HurtSlowdownTicks = 0, int SpoilsSpice = 0, Weapon? Meltdown = null,
    bool AlwaysHides = false, int RevealRange = 0, int RevealTicks = 0, bool CanBeLeeched = true, bool IsHollow = false,
    int ProjectRange = 0, int ReplicaTicks = 0, int TeleportSleep = 0, UnitType? Mount = null, int RideTicks = 0, int MinWormWait = 1, int MaxWormWait = 1)
{
    /// <summary>This type with everything that its first promotions bring.</summary>
    public UnitType AtLevel(int level)
    {
        UnitType type = this;
        int damage = 0, armour = 0, range = 0;
        foreach (Promotion p in (Promotions ?? []).Take(level))
        {
            // The larger one, so that a promotion never makes anything worse.
            (damage, armour, range) = (Math.Max(damage, p.ExtraDamage), Math.Max(armour, p.ExtraArmour), Math.Max(range, p.ExtraRange));
            type = type with
            {
                MaxHealth = Math.Max(type.MaxHealth, p.MaxHealth), Speed = Math.Max(type.Speed, p.Speed), SelfRepair = Math.Max(type.SelfRepair, p.SelfRepair), HidesWhenStill = type.HidesWhenStill || p.Hides,
            };
        }
        Weapon? Better(Weapon? w) => w == null ? null : w with { Damage = w.Damage * (100 + damage) / 100, Range = w.Range * (100 + range) / 100 };
        return level == 0 ? this : type with { DamageTaken = DamageTaken * (100 - armour) / 100, Weapon = Better(Weapon), Second = Better(Second) };
    }

    public bool IsHarvester => SpiceCapacity > 0;
    public bool HitsAir => Weapon?.HitsAir == true || Second?.HitsAir == true;
    public bool IsArmed => Weapon != null || Bomb != null || Captures;
    /// <summary>Made to fight, and not just for one job at the end.</summary>
    public bool IsFighter => Weapon != null && !Captures;
    /// <summary>Whether an order to attack this makes sense. Nobody carries a bomb up to an aircraft.</summary>
    public bool CanAttack(Entity target) => Captures && target is Building ? target is Building { Type.CanBeCaptured: true } : WeaponFor(target) != null || (Bomb?.CanHit(target) == true && target is not Unit { Type.MoveClass.Flies: true });
    /// <summary>The first weapon if it can hit this, otherwise the second. Null if neither can.</summary>
    public Weapon? WeaponFor(Entity target) => Captures && target is Building ? null : Weapon?.CanHit(target) == true ? Weapon : Second?.CanHit(target) == true ? Second : null;
}

/// <param name="Dock">Where harvesters unload, relative to the top-left tile; must not be on a solid tile.</param>
/// <param name="Layout">Rows of the footprint, 'b' where it is solid. All solid when left out.</param>
/// <param name="Produces">Units that can be built here. Requires an exit.</param>
/// <param name="Exit">Where new units appear, given like the dock.</param>
/// <param name="Builds">Buildings that can be built here. They wait here until they are placed.</param>
/// <param name="Requires">Names of building types of which the player needs any one before building this.</param>
/// <param name="FreeUnit">Comes with the building, next to its dock or exit.</param>
/// <param name="Weapon">For turrets.</param>
/// <param name="UpgradeCost">Zero if it cannot be upgraded.</param>
/// <param name="UpgradeTechLevel">The player's tech level must be at least this to upgrade.</param>
/// <param name="IsHelipad">Aircraft get new ammunition here, one at a time.</param>
/// <param name="PacksInto">The vehicle this can turn into when it has to move.</param>
/// <param name="Score">What destroying it counts towards a promotion.</param>
/// <param name="DetectionRange">How far away it finds hidden enemies.</param>
/// <param name="IsMinor">Belongs to a minor house that is allied with the player.</param>
/// <param name="Special">What a palace is there for.</param>
/// <param name="IsRadar">Shows its owner the map, see <see cref="World.HasRadar"/>.</param>
/// <param name="IsWall">Built in stretches. Nobody shoots at it without an order, and it keeps nobody in the game.</param>
/// <param name="Sells">For starports, see <see cref="Trade"/>. Requires an exit.</param>
/// <param name="WeaponNeedsPower">The weapon stops when the player is short of power.</param>
public sealed record BuildingType(string Name, int Width, int Height, Cell? Dock = null,
    int MaxHealth = 1000, string Armour = "Building",
    IReadOnlyList<UnitType>? Produces = null, Cell? Exit = null,
    IReadOnlyList<string>? Layout = null,
    int Cost = 0, int BuildTicks = 1, int PowerGenerated = 0, int PowerUsed = 0,
    IReadOnlyList<BuildingType>? Builds = null, IReadOnlyList<string>? Requires = null, UnitType? FreeUnit = null,
    Weapon? Weapon = null, bool WeaponNeedsPower = false, UnitType? PacksInto = null,
    int TechLevel = 0, bool NeedsUpgrade = false, int UpgradeCost = 0, int UpgradeTicks = 1, int UpgradeTechLevel = 0,
    bool IsHelipad = false,
    int Score = 0, int DetectionRange = 0, int SightRange = 6, bool HeightBonus = true, bool CanBeCaptured = false,
    IReadOnlyList<UnitType>? Sells = null, bool IsRadar = false, bool IsWall = false, Superweapon? Special = null, bool IsMinor = false)
{
    /// <summary>What can be ordered here: units, or buildings.</summary>
    public int ItemCount => Produces?.Count ?? Builds?.Count ?? 0;
    public (string Name, int Cost, int Ticks) Item(int index) => Produces is { } units
        ? (units[index].Name, units[index].Cost, Math.Max(1, units[index].BuildTicks))
        : (Builds![index].Name, Builds[index].Cost, Math.Max(1, Builds[index].BuildTicks));

    /// <summary>What an item needs before it can be ordered.</summary>
    public (int TechLevel, bool Upgrade, IReadOnlyList<string>? Buildings) Needs(int index) => Produces is { } units
        ? (units[index].TechLevel, units[index].NeedsUpgrade, units[index].Requires)
        : (Builds![index].TechLevel, Builds[index].NeedsUpgrade, Builds[index].Requires);

    /// <summary>Whether a tile, relative to the top-left one, is solid.</summary>
    public bool Blocks(int x, int y) =>
        x >= 0 && y >= 0 && x < Width && y < Height && (Layout == null || Layout[y][x] == 'b');
}

public enum Activity : byte { Idle, Moving, SeekingSpice, Harvesting, Returning, Unloading, Attacking, Deploying, ToHelipad, Rearming, Fetching, Lifting, Carrying, Lowering, Repairing, Falling, Boarding, Projecting }

/// <summary>Those that carry harvesters do so on their own and take no orders.</summary>
public enum Carries : byte { Nothing, Harvesters, Anything }

/// <summary>Why something cannot be ordered.</summary>
public enum OrderLock : byte { None, TechLevel, Upgrade, Building }

public sealed class Player
{
    public required int Id { get; init; }
    /// <summary>Players of the same team are allies.</summary>
    public required int Team { get; init; }
    public long Credits { get; internal set; }
    /// <summary>What this player's construction vehicles become.</summary>
    public BuildingType? Yard { get; init; }
    /// <summary>Limits what can be built during the whole game.</summary>
    public int TechLevel { get; init; } = World.MaxTechLevel;
    /// <summary>Plays on its own, see <see cref="ComputerPlayer"/>. Off for those who only follow a mission's script.</summary>
    public bool IsComputer { get; internal set; } = true;
    /// <summary>What a mission's script wants it to look like, 0 to 7; null if it did not say.</summary>
    public int? Colour { get; internal set; }
    public int PowerGenerated { get; internal set; }
    public int PowerUsed { get; internal set; }
    public bool LowPower => PowerUsed > PowerGenerated;
}

/// <summary>Anything that can be shot at.</summary>
public abstract class Entity
{
    public required int Id { get; init; }
    /// <summary>Changes for a while when a unit is deviated, see <see cref="Unit.Home"/>.</summary>
    public int Owner { get; internal set; }
    public int Health { get; internal set; }
    public abstract string Armour { get; }
}

public sealed class Building : Entity
{
    public override string Armour => Type.Armour;
    public required BuildingType Type { get; init; }
    public required Cell Origin { get; init; }
    public Cell? DockCell => Type.Dock is { } d ? new Cell(Origin.X + d.X, Origin.Y + d.Y) : null;
    public Cell? ExitCell => Type.Exit is { } e ? new Cell(Origin.X + e.X, Origin.Y + e.Y) : null;

    /// <summary>Items being built, as indexes into Type.Produces or Type.Builds. The first one is in progress.</summary>
    public IReadOnlyList<int> Queue => Items;
    internal List<int> Items { get; } = new();
    /// <summary>Ticks of work done on the first item.</summary>
    public int Progress { get; internal set; }
    /// <summary>Credits already spent on the first item.</summary>
    public int Paid { get; internal set; }
    public Cell? Rally { get; internal set; }
    /// <summary>Ticks of work done on the superweapon.</summary>
    public int Charge { get; internal set; }
    /// <summary>The finished building that waits to be placed, if any.</summary>
    public BuildingType? Ready => Type.Builds is { } b && Items.Count > 0 && Progress >= Type.Item(Items[0]).Ticks ? b[Items[0]] : null;
    /// <summary>The unit that comes with the building has not appeared yet.</summary>
    internal bool OwesUnit { get; set; }
    /// <summary>Enemies who have had it in view, see <see cref="World.Knows"/>.</summary>
    internal SortedSet<int> SeenBy { get; } = new();
    /// <summary>Ticks until a building that a vehicle turned into can be used.</summary>
    public int SetupLeft { get; internal set; }
    /// <summary>Ticks until the building has turned into a vehicle, 0 = not packing.</summary>
    public int PackingLeft { get; internal set; }
    internal Cell? PackGoal { get; set; }
    public bool Upgraded { get; internal set; }
    public bool Upgrading { get; internal set; }
    /// <summary>Ticks of work done on the upgrade.</summary>
    public int UpgradeProgress { get; internal set; }
    public int UpgradePaid { get; internal set; }
    public bool Repairing { get; internal set; }
    /// <summary>Ticks until a sold building is gone, 0 = not sold. It does nothing any more meanwhile.</summary>
    public int SellingLeft { get; internal set; }
    /// <summary>What the turret shoots at, 0 = nothing.</summary>
    public int AttackTarget { get; internal set; }
    /// <summary>Ticks until the turret can fire again.</summary>
    public int Reload { get; internal set; }
    /// <summary>Where the turret points, see <see cref="Bearings"/>.</summary>
    public int Bearing { get; internal set; }
}

public sealed class Unit : Entity
{
    public override string Armour => Type.Armour;
    /// <summary>With what its promotions brought.</summary>
    public UnitType Type { get; internal set; } = null!;
    private readonly UnitType baseType = null!;
    /// <summary>As it left the factory.</summary>
    public required UnitType BaseType { get => baseType; init => Type = baseType = value; }
    /// <summary>Points for the enemies it has destroyed.</summary>
    public int Experience { get; internal set; }
    /// <summary>Promotions so far.</summary>
    public int Level { get; internal set; }

    public int Shield { get; internal set; }
    /// <summary>The player it really belongs to.</summary>
    public int Home { get; internal set; }
    /// <summary>Tick at which a deviated unit goes back to its own side, 0 = not deviated.</summary>
    public int DeviatedUntil { get; internal set; }
    /// <summary>Runs away from <see cref="Fear"/> until then, see <see cref="World.IsPanicked"/>.</summary>
    public int PanicUntil { get; internal set; }
    internal (int X, int Y) Fear { get; set; }
    /// <summary>Shoots at anybody until then, see <see cref="World.IsMad"/>.</summary>
    public int MadUntil { get; internal set; }
    public bool IsDeviated => DeviatedUntil > 0;

    /// <summary>What hatches when a larva on this vehicle has killed it, null = no larva.</summary>
    public UnitType? Larva { get; internal set; }
    internal int LarvaOwner { get; set; }
    internal int LarvaLeft { get; set; }
    internal int LarvaPerTick => Larva?.Weapon?.LeechPerTick ?? 0;
    public bool IsReplica => ReplicaUntil > 0;
    /// <summary>The tick at which a likeness fades, 0 = it is real.</summary>
    public int ReplicaUntil { get; internal set; }
    internal int Projector { get; set; }
    /// <summary>What it began with: the first scratch gives a likeness away.</summary>
    internal int ReplicaHealth { get; set; }
    /// <summary>Rests until this tick, after a teleport.</summary>
    public int AsleepUntil { get; internal set; }
    public bool IsRiding { get; internal set; }
    /// <summary>Ticks until the worm has had enough.</summary>
    public int RideLeft { get; internal set; }
    internal int HealthOnFoot { get; set; }

    /// <summary>The tile the unit stands on, or is leaving while <see cref="NextCell"/> is set.</summary>
    public Cell Cell { get; internal set; }
    public Cell? NextCell { get; internal set; }
    /// <summary>Distance covered from Cell towards NextCell, out of <see cref="StepLength"/>.</summary>
    public int Progress { get; internal set; }
    public Activity Activity { get; internal set; }
    public int Cargo { get; internal set; }
    /// <summary>Destination tile of the current activity.</summary>
    public Cell? Target { get; internal set; }

    internal List<Cell> Path { get; set; } = new();
    internal int PathIndex { get; set; }
    internal int BlockedTicks { get; set; }
    /// <summary>Harvester keeps working on its own until given another order.</summary>
    internal bool AutoHarvest { get; set; }
    internal int RetryIn { get; set; }
    /// <summary>A construction vehicle remembers that its yard was upgraded.</summary>
    internal bool Upgraded { get; set; }
    /// <summary>Id of the entity under attack, 0 = none.</summary>
    public int AttackTarget { get; internal set; }
    /// <summary>True when ordered to attack or repair; false when merely dealing with what is in range.</summary>
    internal bool Pursue { get; set; }
    /// <summary>Ticks until the weapon can fire again.</summary>
    public int Reload { get; internal set; }
    public int SecondReload { get; internal set; }
    /// <summary>Where the turret points, whichever way the unit itself faces. Means nothing without a turret.</summary>
    public int Bearing { get; internal set; }
    /// <summary>Shots left, for types that carry a limited number.</summary>
    public int Ammo { get; internal set; }
    /// <summary>Id of the helipad that is flown to or used, 0 = none. Nobody else can use it meanwhile.</summary>
    public int Helipad { get; internal set; }
    /// <summary>Id of the unit that a carryall is fetching, 0 = none.</summary>
    public int Passenger { get; internal set; }
    /// <summary>Id of the vehicle that a soldier is getting into, 0 = none.</summary>
    public int Vehicle { get; internal set; }
    /// <summary>Those inside. They are not part of <see cref="World.Units"/> meanwhile.</summary>
    public IReadOnlyList<Unit> Riders => RiderList;
    internal List<Unit> RiderList { get; } = new();
    /// <summary>The tick until which damage slows it down.</summary>
    public int SlowedUntil { get; internal set; }
    /// <summary>Id of the unit that a repair vehicle takes care of, 0 = none.</summary>
    public int Patient { get; internal set; }
    /// <summary>The unit that a carryall holds. It is not part of <see cref="World.Units"/> meanwhile.</summary>
    public Unit? Load { get; internal set; }
    /// <summary>Ticks until a carryall has picked up or set down its load.</summary>
    public int LiftLeft => IsLow ? RetryIn : 0;
    /// <summary>Ticks until its reactor goes off, 0 = nobody asked for that.</summary>
    public int MeltdownLeft => Type.Meltdown != null && Activity == Activity.Deploying ? RetryIn : 0;
    /// <summary>Ticks until somebody on a parachute touches the ground.</summary>
    public int FallLeft => Activity == Activity.Falling ? RetryIn : 0;
    /// <summary>A carryall close to the ground, where any weapon can hit it.</summary>
    public bool IsLow => Activity is Activity.Lifting or Activity.Lowering;
    /// <summary>Out of sight for enemies that are not close enough, see <see cref="World.CanSee"/>.</summary>
    public bool IsHidden { get; internal set; }
    /// <summary>Ticks until it can hide.</summary>
    internal int Exposed { get; set; } = World.StealthDelay;
    /// <summary>A harvester that was hit wants to be taken away until this tick.</summary>
    internal int ThreatenedUntil { get; set; }
    /// <summary>One whose bomb went off in this tick. It is dead before it ends, so this is not part of the state.</summary>
    public bool Detonated { get; internal set; }
    /// <summary>Run over in this tick; not part of the state either.</summary>
    public bool Crushed { get; internal set; }
    /// <summary>Its big gun stands ready, or it has dived.</summary>
    public bool IsDugIn { get; internal set; }
    /// <summary>Ticks until that has changed, 0 = nothing going on.</summary>
    public int DigLeft { get; internal set; }
    /// <summary>The tick until which fire keeps him down.</summary>
    public int PinnedUntil { get; internal set; }
    /// <summary>Gone without a trace in this tick; not part of the state either.</summary>
    public bool Swallowed { get; internal set; }
    /// <summary>What to attack again once rearmed, 0 = nothing.</summary>
    internal int ResumeTarget { get; set; }

    /// <summary>Where the next path has to start: a step in progress is always finished.</summary>
    internal Cell PathStart => NextCell ?? Cell;
    internal bool HasPath => PathIndex < Path.Count;

    public int StepLength => NextCell is { } n && n.X != Cell.X && n.Y != Cell.Y
        ? World.CellSize * Pathfinder.Diagonal / 100 : World.CellSize;

    /// <summary>Position in fixed-point map units (tile centre = tile * CellSize + CellSize / 2).</summary>
    public (int X, int Y) Position
    {
        get
        {
            int x = Cell.X * World.CellSize + World.CellSize / 2, y = Cell.Y * World.CellSize + World.CellSize / 2;
            if (NextCell is not { } n) return (x, y);
            int along = World.CellSize * Progress / StepLength;
            return (x + (n.X - Cell.X) * along, y + (n.Y - Cell.Y) * along);
        }
    }
}
