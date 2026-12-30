using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class DiggingInTests
{
    private static readonly UnitType Gunner = Make();
    private static readonly UnitType Target = new("Target", MoveClass.Vehicle, 100, MaxHealth: 1000);

    private static UnitType Make()
    {
        var type = new UnitType("Gunner", MoveClass.Infantry, 200, MaxHealth: 100, Weapon: new("Pistol", 1, 3 * World.CellSize, 10), Promotions: new[] { new Promotion(5, MaxHealth: 150, ExtraDamage: 100) }, CanBeDeviated: true);
        return type with { DugIn = type with { Weapon = new("Big", 50, 10 * World.CellSize, 10) } };
    }

    private static World Field(string ground = "######################")
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(ground, 7).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        return world;
    }

    [Fact]
    public void TheBigGunReachesFurther()
    {
        World world = Field();
        Unit man = world.AddUnit(world.Players[0], Gunner, new(3, 3)), foe = world.AddUnit(world.Players[1], Target, new(11, 3));
        world.Run(60);
        Assert.Equal(1000, foe.Health);
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(World.DigTicks - 5);
        Assert.True(man is { IsDugIn: false, DigLeft: > 0 });
        world.Run(60);
        Assert.True(man.IsDugIn);
        Assert.True(foe.Health < 1000);
    }

    [Fact]
    public void ItIsPackedUpBeforeMoving()
    {
        World world = Field();
        Unit man = world.AddUnit(world.Players[0], Gunner, new(3, 3));
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(80);
        world.Step(new[] { new MoveCommand(0, man.Id, new(8, 3)) });
        world.Run(World.DigTicks - 5);
        Assert.Equal((new Cell(3, 3), null), (man.Cell, man.NextCell));
        world.Run(60);
        Assert.Equal((new Cell(8, 3), false, "Pistol"), (man.Cell, man.IsDugIn, man.Type.Weapon!.Name));
    }

    [Fact]
    public void TheSameKeyPacksItUp()
    {
        World world = Field();
        Unit man = world.AddUnit(world.Players[0], Gunner, new(3, 3));
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(80);
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(80);
        Assert.False(man.IsDugIn);
        Assert.Equal(Activity.Idle, man.Activity);
    }

    [Fact]
    public void PromotionsCountForBothRoles()
    {
        World world = Field();
        Unit man = world.AddUnit(world.Players[0], Gunner, new(3, 3));
        world.AddUnit(world.Players[1], Target with { MaxHealth = 60, Score = 5 }, new(11, 3));
        world.AddUnit(world.Players[1], Target, new(20, 6));
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(120);
        Assert.Equal((1, "Big", 100), (man.Level, man.Type.Weapon!.Name, man.Type.Weapon.Damage));
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(80);
        Assert.Equal(("Pistol", 2, 150), (man.Type.Weapon!.Name, man.Type.Weapon.Damage, man.Type.MaxHealth));
    }

    [Fact]
    public void DustScoutsDiveInDustbowlsOnly()
    {
        UnitType scout = new("Scout", MoveClass.Vehicle, 300, Weapon: TestMaps.Cannon, DigsInOn: Terrain.Dustbowl);
        scout = scout with { DugIn = scout with { Weapon = null, HidesWhenStill = true } };
        GridMap map = TestMaps.Parse(0, Enumerable.Repeat(new string('#', 22), 7).ToArray());
        var ground = Enumerable.Range(0, map.CellCount).Select(i => i % 22 >= 12 ? Terrain.Dustbowl : Terrain.Rock).ToArray();
        var world = new World(new GridMap(22, 7, ground, new int[ground.Length]));
        world.AddPlayer();
        world.AddPlayer();
        world.AddBuilding(world.Players[0], new BuildingType("Home", 1, 1), new(1, 1));
        Unit u = world.AddUnit(world.Players[0], scout, new(5, 3)), foe = world.AddUnit(world.Players[1], Target, new(17, 3));
        world.Step(new[] { new DeployCommand(0, u.Id) });
        world.Run(80);
        Assert.False(u.IsDugIn);
        Assert.False(world.CanDigIn(u));
        world.Step(new[] { new MoveCommand(0, u.Id, new(13, 3)) });
        world.Run(60);
        world.Step(new[] { new DeployCommand(0, u.Id) });
        world.Run(120);
        Assert.True(u is { IsDugIn: true, IsHidden: true });
        Assert.False(world.CanSee(1, u));
        world.Step(new[] { new MoveCommand(0, u.Id, new(5, 3)) });
        world.Run(150);
        Assert.Equal((new Cell(5, 3), false, false), (u.Cell, u.IsDugIn, u.IsHidden));
        Assert.NotNull(foe);
    }

    [Fact]
    public void TheComputerSetsThemUpInRange()
    {
        World world = Field();
        Unit man = world.AddUnit(world.Players[0], Gunner, new(3, 3)), foe = world.AddUnit(world.Players[1], Target, new(10, 3));
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0, FirstWave: 1));
        for (int i = 0; i < 150; i++) world.Step(ai.Think(world));
        Assert.True(man.IsDugIn);
        Assert.Equal(new Cell(3, 3), man.Cell);
        Assert.True(foe.Health < 1000);
    }
}
