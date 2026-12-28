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
        [ArmourTypes]
        None
        Heavy
        [UnitTypes]
        Tank
        [UnitTypes]		// reopened
        Truck
        Balloon
        Clerk
        [Tank] // comment
        PrimaryBuilding = Plant, Yard
        Terrain = Rock, Sand
        Cost = 500
        BuildTime = 90 //was 100
        Speed = 2.5		//game coord per update
        Armour = Heavy, 50, InfRock
        Health = 1200
        Size = 2
        TurretAttach = Left, Right
        VeterancyLevel = 8
        Health = 9999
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
        Speed = 9
        TurretAttach = Left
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
        ReloadCount = 40
        [Shell]
        Damage = 30
        MaxRange = 6.5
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
        """;

    private readonly OriginalRules rules = new(RulesFile.Parse(Text.Replace("\n", "\r\n")));

    [Fact]
    public void ConvertsUnits()
    {
        UnitType tank = rules.Unit("tank");
        Assert.Equal((80, 500, 90, 1200, "Heavy", 2), (tank.Speed, tank.Cost, tank.BuildTicks, tank.MaxHealth, tank.Armour, tank.Size));
        Assert.Equal(MoveClass.Over(Terrain.Rock, Terrain.Sand), tank.MoveClass);
        Weapon gun = tank.Weapon!;
        Assert.Equal((60, 6656, 40, true, true), (gun.Damage, gun.Range, gun.ReloadTicks, gun.HitsGround, gun.HitsAir)); // two barrels
        Assert.Equal((12, 66), (gun.DamageTo("None"), gun.DamageTo("Heavy")));
        UnitType truck = rules.Unit("Truck");
        Assert.Equal((true, 700, 3), (truck.IsHarvester, truck.SpiceCapacity, truck.UnloadPerTick));
        Assert.Equal(150, rules.SpiceValue);
    }

    [Fact]
    public void ConvertsBuildings()
    {
        BuildingType plant = rules.Building("Plant");
        Assert.Equal((3, 3, new Cell(1, 0)), (plant.Width, plant.Height, plant.Exit!.Value));
        Assert.True(plant.Blocks(0, 1));
        Assert.False(plant.Blocks(1, 1));
        Assert.Equal(new[] { "Truck", "Tank" }, plant.Produces!.Select(u => u.Name)); // cheapest first; no flyers, nor the unarmed clerk
    }
}
