using Emperor.Assets;
using Emperor.Sim;

namespace Emperor.Assets.Tests;

public class RulesTests
{
    private const string Text = """
        // invented rules in the original's format
        [General]
        SpiceValue = 100
        SpiceValue = 150 // the last one counts
        EasyBuildCost = 40
        EasyBuildTime = 70
        HardBuildCost = 130
        HardBuildTime = 150
        [ArmourTypes]
        None
        Heavy
        [UnitTypes]
        Tank
        [UnitTypes]		// reopened
        Truck
        Balloon
        Clerk
        Lifter
        Ferry
        [Tank] // comment
        PrimaryBuilding = Plant, Yard
        SecondaryBuilding = Port
        UpgradedPrimaryRequired = TRUE
        TechLevel = 5
        Terrain = Rock, Sand
        Cost = 500
        BuildTime = 90 //was 100
        Speed = 2.5		//game coord per update
        ViewRange = 4, 9,InfRock //was 3
        Armour = Heavy, 50, InfRock
        Health = 1200
        Size = 2
        TurretAttach = Left, Right
        Score = 3
        VeterancyLevel = 8	// score required
        Health = 9999
        VeterancyLevel = 20
        ExtraDamage = 50 // percent
        ExtraRange = 25
        Speed = 4.0
        VeterancyLevel = 40
        CanSelfRepair = 1
        ExtraArmour = 75
        Elite = TRUE
        [Truck]
        PrimaryBuilding = Plant
        Terrain = Sand
        Harvester = TRUE
        SpiceCapacity = 700
        UnloadRate = 3
        Cost = 300
        Speed = 1
        [Balloon]
        PrimaryBuilding = Plant
        CanFly = TRUE
        Ornithoptor = TRUE
        Speed = 9
        TurretAttach = Left
        [Lifter]
        PrimaryBuilding = Port
        CanFly = TRUE
        Carryall = TRUE
        Speed = 9
        [Ferry]
        PrimaryBuilding = Port
        CanFly = TRUE
        AdvancedCarryall = TRUE
        Speed = 9
        Repair = true
        CanBeRepaired = FALSE
        [Clerk]
        PrimaryBuilding = Plant
        Speed = 1
        Terrain = Rock
        [Left]
        TurretNextJoint = Barrel
        [Right]
        TurretNextJoint = Barrel
        [Barrel]
        Bullet = Shell
        TurretBulletCount = 6
        ReloadCount = 40
        [Shell]
        Damage = 30
        MaxRange = 6.5
        Homing = true
        Warhead = Boom
        AntiAircraft = true
        [Boom]
        None = 20
        Heavy = 110
        [Plant]
        Occupy = sss
        Occupy = bsb
        Occupy = bbb
        DeployTile = 1,1 1,0
        Health = 4000
        PrimaryBuilding = Yard
        UpgradeCost = 700
        UpgradeTechLevel = 4
        [BuildingTypes]
        Plant
        Hangar
        Port
        Museum
        [Yard]
        ConYard = TRUE
        Occupy = b
        [Hangar]
        ViewRange = 12  //was 10
        PrimaryBuilding = Yard
        Helipad = true
        Occupy = b
        Cost = 20
        [Port]
        PrimaryBuilding = Yard
        SecondaryBuilding = Hangar
        Occupy = b
        Cost = 30
        [Museum]
        PrimaryBuilding = Yard
        Occupy = b
        """;

    private readonly OriginalRules rules = new(RulesFile.Parse(Text.Replace("\n", "\r\n")));

    [Fact]
    public void ReadsPromotions()
    {
        UnitType tank = rules.Unit("Tank");
        Assert.Equal(3, tank.Score);
        Assert.Equal(new Promotion[] { new(8, MaxHealth: 9999), new(20, Speed: 128, ExtraDamage: 50, ExtraRange: 25), new(40, SelfRepair: 1, ExtraArmour: 75) }, tank.Promotions);
        Assert.Empty(rules.Unit("Truck").Promotions!);
    }

    [Fact]
    public void ConvertsUnits()
    {
        UnitType tank = rules.Unit("tank");
        Assert.Equal((80, 500, 90, 1200, "Heavy", 2), (tank.Speed, tank.Cost, tank.BuildTicks, tank.MaxHealth, tank.Armour, tank.Size));
        Assert.Equal(MoveClass.Over(Terrain.Rock, Terrain.Sand), tank.MoveClass);
        Weapon gun = tank.Weapon!;
        Assert.Equal((512, true, true), (gun.Speed, gun.Arcs, gun.Homing)); // no speed given: lobbed
        Assert.Equal((60, 6656, 40, true, true), (gun.Damage, gun.Range, gun.ReloadTicks, gun.HitsGround, gun.HitsAir)); // two barrels
        Assert.Equal((12, 66), (gun.DamageTo("None"), gun.DamageTo("Heavy")));
        UnitType truck = rules.Unit("Truck");
        Assert.Equal((true, 700, 3), (truck.IsHarvester, truck.SpiceCapacity, truck.UnloadPerTick));
        Assert.Equal(150, rules.SpiceValue);
    }

    [Fact]
    public void ConvertsSecondWeaponsAndBlasts()
    {
        UnitType walker = new OriginalRules(RulesFile.Parse("""
            [ArmourTypes]
            None
            [Walker]
            TurretAttach = Dug, Left, Pod, Right
            [Dug]
            TurretDisableIfUnitUndeployed = TRUE
            Bullet = Dart
            [Left]
            TurretMinYRotation = -45
            TurretMaxYRotation = 45
            TurretYRotationAngle = 5
            Bullet = Ball
            ReloadCount = 60
            [Right]
            Bullet = Ball
            ReloadCount = 60
            [Pod]
            TurretMinYRotation = -190.0
            TurretMaxYRotation = 190.0
            TurretYRotationAngle = 4.5
            Bullet = Dart
            ReloadCount = 80
            [Ball]
            Damage = 100
            MaxRange = 9
            Speed = -1
            BlastRadius = 64
            ReduceDamageWithDistance = False
            FriendlyDamageAmount = 50
            Warhead = Boom
            [Dart]
            Damage = 70
            MaxRange = 9
            Speed = 32
            BlastRadius = 32
            DamageFriendly = False
            AntiAircraft = true
            Warhead = Boom
            [Boom]
            None = 100
            """)).Unit("Walker");
        Weapon first = walker.Weapon!, second = walker.Second!;
        Assert.Equal(("Left", 200, 60, 2048, 50, false), (first.Name, first.Damage, first.ReloadTicks, first.BlastRadius, first.FriendlyPercent, first.Fades));
        Assert.Equal(("Pod", 70, 80, 1024, 0, true), (second.Name, second.Damage, second.ReloadTicks, second.BlastRadius, second.FriendlyPercent, second.Fades));
        Assert.Equal((0, 819), (first.TurnRate, second.TurnRate)); // only the pod turns all the way
        Assert.True(walker.HitsAir && !first.HitsAir);
        Assert.Null(rules.Unit("Tank").Second);
    }

    [Fact]
    public void ConvertsAircraftWithABombAndAPilotOfTheSameHouse()
    {
        UnitType eye = new OriginalRules(RulesFile.Parse("""
            [ArmourTypes]
            None
            [UnitTypes]
            Stranger
            Fanatic
            Eye
            [Stranger]
            House = Reds
            Saboteur = TRUE
            Terrain = Rock
            [Fanatic]
            House = Greens
            Saboteur = TRUE
            Terrain = Rock
            [Eye]
            House = Greens
            EyeInTheSky = TRUE
            CanFly = TRUE
            Terrain = Rock
            Speed = 7
            Resource = Drop
            ExplosionType = Drop
            PrimaryBuilding = Hut
            [Drop]
            MaxRange = 16
            Speed = 8
            Damage = 300
            BlastRadius = 64
            Warhead = Boom
            [Boom]
            None = 100
            [Hut]
            Occupy = b
            DeployTile = 0,1
            """)).Building("Hut").Produces!.Single();
        Assert.True(eye.MoveClass.Flies && eye.IsArmed);
        Assert.Equal(("Drop", 300, 2048, 0, true), (eye.Bomb!.Name, eye.Bomb.Damage, eye.Bomb.BlastRadius, eye.Bomb.Speed, eye.Bomb.Fades));
        Assert.Equal("Fanatic", eye.Pilot!.Name);
        Assert.Null(eye.DeathBlast);
        Assert.Null(eye.Pilot.Pilot);
    }

    [Fact]
    public void ConvertsStealth()
    {
        var invented = new OriginalRules(RulesFile.Parse("""
            [ArmourTypes]
            None
            [UnitTypes]
            Spy
            Clerk
            Veteran
            [Spy]
            PrimaryBuilding = Hut
            Terrain = Rock
            Speed = 5
            StealthedWhenStill = TRUE   // stealth
            UnstealthRange = 5
            ExcludeFromSkirmishLose = TRUE
            [Clerk]
            PrimaryBuilding = Hut
            Terrain = Rock
            Speed = 5
            [Veteran]
            Terrain = Rock
            VeterancyLevel = 4
            ExtraArmour = 50
            VeterancyLevel = 9
            StealthedWhenStill = TRUE   // stealth
            [Hut]
            Occupy = b
            DeployTile = 0,1
            UnstealthRange = 3
            """));
        BuildingType hut = invented.Building("Hut");
        UnitType spy = Assert.Single(hut.Produces!), veteran = invented.Unit("Veteran"); // a spy is of use without a weapon
        Assert.Equal((true, 5 * World.CellSize, true), (spy.HidesWhenStill, spy.DetectionRange, spy.Spared));
        Assert.Equal(3 * World.CellSize, hut.DetectionRange);
        Assert.Equal((false, false, true), (veteran.HidesWhenStill, veteran.AtLevel(1).HidesWhenStill, veteran.AtLevel(2).HidesWhenStill));
    }

    [Fact]
    public void OffersWhatAlliedMinorHousesHave()
    {
        RulesFile text = RulesFile.Parse("""
            [ArmourTypes]
            None
            [UnitTypes]
            Nomad
            Toucher
            Serpent
            [BuildingTypes]
            Tent
            Vat
            Purse
            [Yard]
            House = Atreides
            ConYard = TRUE
            Occupy = b
            [Tent]
            House = Fremen
            PrimaryBuilding = Yard
            Occupy = b
            Occupy = s
            DeployTile = 0,1
            [Purse]
            House = Fremen
            PrimaryBuilding = Yard
            PowerGenerated = 10
            Occupy = b
            [Vat]
            House = Tleilaxu
            PrimaryBuilding = Yard
            Occupy = b
            Occupy = s
            DeployTile = 0,1
            [Nomad]
            AdvancedFremen = TRUE
            Stealthed = TRUE
            PrimaryBuilding = Tent
            Terrain = Sand
            Speed = 5
            Resource = Serpent
            TurretAttach = Gun
            [Serpent]
            Terrain = Sand
            Speed = 5
            TurretAttach = Gun
            [Toucher]
            PrimaryBuilding = Vat
            CantBeLeeched = TRUE
            Terrain = Sand
            Speed = 5
            TurretAttach = Hand
            [Gun]
            Bullet = Shot
            [Hand]
            Bullet = Touch
            [Shot]
            MaxRange = 2
            Damage = 5
            Warhead = Lead
            [Touch]
            MaxRange = 1
            Damage = 10
            Leech = TRUE
            Infantry = TRUE
            ShieldHealth = 100
            [Lead]
            None = 100
            [General]
            WormRiderLifespan = 70
            """);
        Assert.Empty(new OriginalRules(text).Building("Yard").Builds!);
        var rules = new OriginalRules(text, minor: [MinorHouse.Find("Fremen")!, MinorHouse.Find("tleilaxu")!]);
        Assert.Equal(new[] { "Tent", "Vat" }, rules.Building("Yard").Builds!.Select(b => b.Name).Order()); // no use for the others, which train nobody
        Assert.All(rules.Building("Yard").Builds!, b => Assert.True(b.IsMinor));
        UnitType nomad = rules.Unit("Nomad"), toucher = rules.Unit("Toucher");
        Assert.Equal((true, "Serpent", 70), (nomad.AlwaysHides, nomad.Mount!.Name, nomad.RideTicks));
        Assert.Equal((100, true, 10, false), (toucher.Weapon!.LeechPerTick, toucher.Weapon.LeechesInfantry, toucher.Weapon.DamageTo("None"), toucher.CanBeLeeched));
    }

    [Fact]
    public void ConvertsSaboteurs()
    {
        var invented = new OriginalRules(RulesFile.Parse("""
            [ArmourTypes]
            None
            Building
            [UnitTypes]
            Fanatic
            Clerk
            [Fanatic]
            Saboteur = TRUE
            PrimaryBuilding = Hut
            Terrain = Rock
            Speed = 5
            Resource = Charge
            ExplosionType = Pin
            [Clerk]
            PrimaryBuilding = Hut
            Terrain = Rock
            Speed = 5
            Resource = Charge
            ExplosionType = Pin
            [Charge]
            MaxRange = 0
            Damage = 2000
            BlastRadius = 80
            ReduceDamageWithDistance = False
            Warhead = Boom
            [Pin]
            MaxRange = 0
            Damage = 700
            BlastRadius = 16
            Warhead = Boom
            [Boom]
            None = 100
            Building = 60
            [Hut]
            Occupy = b
            DeployTile = 0,1
            """));
        UnitType fanatic = Assert.Single(invented.Building("Hut").Produces!); // the clerk has no use for his
        Weapon bomb = fanatic.Bomb!, pin = fanatic.DeathBlast!;
        Assert.Equal(("Charge", 1200, 2560, 0, false, 100), (bomb.Name, bomb.DamageTo("Building"), bomb.BlastRadius, bomb.Speed, bomb.Fades, bomb.FriendlyPercent));
        Assert.Equal(("Pin", 700, 512, true), (pin.Name, pin.Damage, pin.BlastRadius, pin.Fades));
        Assert.True(fanatic.IsArmed && fanatic.Weapon == null && !bomb.HitsAir);
        Assert.Null(invented.Unit("Clerk").Bomb ?? invented.Unit("Clerk").DeathBlast);
    }

    [Theory]
    [InlineData(Difficulty.Easy, Difficulty.Hard, 200, 63, 280, 504)]
    [InlineData(Difficulty.Normal, Difficulty.Normal, 500, 90, 700, 720)] // not in the file: unchanged
    [InlineData(Difficulty.Hard, Difficulty.Easy, 650, 135, 910, 1080)]
    public void DifficultyChangesPricesAndTimes(Difficulty level, Difficulty computer, int cost, int ticks, int upgrade, int upgradeTicks)
    {
        var changed = new OriginalRules(RulesFile.Parse(Text), level);
        UnitType tank = changed.Unit("Tank");
        Assert.Equal((cost, ticks), (tank.Cost, tank.BuildTicks));
        BuildingType plant = changed.Building("Plant");
        Assert.Equal((upgrade, upgradeTicks), (plant.UpgradeCost, plant.UpgradeTicks));
        Assert.Equal(cost, plant.Produces!.Single(u => u.Name == "Tank").Cost);
        Assert.Equal(rules.Unit("Tank").MaxHealth, tank.MaxHealth); // and nothing else
        Assert.Equal(1, changed.Unit("Clerk").BuildTicks);
        Assert.Equal(computer, level.ForComputer());
    }

    [Fact]
    public void ReadsViewRanges()
    {
        Assert.Equal(9, rules.Unit("Tank").SightRange); // the larger one
        Assert.Equal(12, rules.Building("Hangar").SightRange);
        Assert.Equal(0, rules.Building("Port").SightRange);
    }

    [Fact]
    public void ConvertsUpgradesAndTechLevels()
    {
        UnitType tank = rules.Unit("Tank");
        Assert.Equal((5, true, "Port"), (tank.TechLevel, tank.NeedsUpgrade, Assert.Single(tank.Requires!)));
        BuildingType plant = rules.Building("Plant");
        Assert.Equal((700, 720, 4), (plant.UpgradeCost, plant.UpgradeTicks, plant.UpgradeTechLevel));
        // The port is needed by the tank and the hangar by the port; nothing needs the museum.
        Assert.Equal(new[] { "Hangar", "Plant", "Port" }, rules.Building("Yard").Builds!.Select(b => b.Name).Order());
    }

    [Fact]
    public void ConvertsBuildings()
    {
        BuildingType plant = rules.Building("Plant");
        Assert.Equal((3, 3, new Cell(1, 0)), (plant.Width, plant.Height, plant.Exit!.Value));
        Assert.True(plant.Blocks(0, 1));
        Assert.False(plant.Blocks(1, 1));
        Assert.Equal(new[] { "Balloon", "Truck", "Tank" }, plant.Produces!.Select(u => u.Name)); // cheapest first; not the unarmed clerk
        Assert.False(plant.IsHelipad);
        Assert.Equal((true, false, false, true), (rules.Unit("Ferry").Repairs, rules.Unit("Ferry").CanBeRepaired, rules.Unit("Tank").Repairs, rules.Unit("Tank").CanBeRepaired));
        Assert.Equal((Carries.Harvesters, Carries.Anything, Carries.Nothing), (rules.Unit("Lifter").Carries, rules.Unit("Ferry").Carries, rules.Unit("Balloon").Carries));
        Assert.Equal(("Lifter", null), (rules.Unit("Truck").ComesWith?.Name, rules.Unit("Tank").ComesWith?.Name));
        Assert.True(rules.Building("Hangar").IsHelipad);
        Assert.Equal((6, 0), (rules.Unit("Balloon").Ammo, rules.Unit("Tank").Ammo)); // only this kind of aircraft runs out
    }
}
