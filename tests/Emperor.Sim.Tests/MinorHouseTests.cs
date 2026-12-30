using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class MinorHouseTests
{
    private const int Tile = World.CellSize;
    private static readonly UnitType Soldier = TestMaps.Infantry with { OnFoot = true, MaxHealth = 100, Crushable = true };
    private static readonly UnitType Contaminator = TestMaps.Infantry with { Name = "Contaminator", OnFoot = true, CanBeLeeched = false, Weapon = new("Touch", 10, Tile, 10, LeechPerTick: 10000, LeechesInfantry: true) };
    private static readonly UnitType LeechUnit = TestMaps.Tank with { Name = "Leech", CanBeLeeched = false, Weapon = new("Spit", 100, 7 * Tile, 30, Speed: 512, Arcs: true, LeechPerTick: 2) };
    private static readonly BuildingType Hut = new("Hut", 2, 2);

    private static World Field(string row = "#", bool worms = false)
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(string.Concat(Enumerable.Repeat(row, 40)), 20).ToArray()));
        world.AddPlayer(1000);
        world.AddPlayer(1000);
        return world;
    }

    [Fact]
    public void ATouchTurnsASoldier()
    {
        World world = Field();
        Unit man = world.AddUnit(world.Players[1], Soldier, new(12, 10));
        world.AddUnit(world.Players[0], Contaminator, new(10, 10));
        world.Step(new[] { new AttackCommand(0, world.Units[1].Id, man.Id) });
        world.Run(60);
        Assert.Equal(2, world.Units.Count(u => u.Type.Name == "Contaminator" && u.Owner == 0));
        Assert.DoesNotContain(man, world.Units);
        Assert.Equal(world.Units.Count, Enumerable.Range(0, 800).Count(i => world.OccupantAt(new(i % 40, i / 40)) != 0));
    }

    [Fact]
    public void ALarvaEatsAVehicleAndHatches()
    {
        World world = Field();
        Unit tank = world.AddUnit(world.Players[1], TestMaps.Harvester with { MaxHealth = 300 }, new(14, 10));
        world.AddUnit(world.Players[0], LeechUnit, new(10, 10));
        world.Run(40);
        Assert.NotNull(tank.Larva);
        world.Run(170);
        Assert.DoesNotContain(tank, world.Units);
        Assert.Equal(2, world.Units.Count(u => u.Type.Name == "Leech" && u.Owner == 0));
    }

    [Fact]
    public void ARepairVehicleRemovesIt()
    {
        World world = Field();
        Unit victim = world.AddUnit(world.Players[1], TestMaps.Harvester with { MaxHealth = 900 }, new(14, 10));
        Unit leech = world.AddUnit(world.Players[0], LeechUnit, new(9, 10));
        world.Run(40);
        Assert.NotNull(victim.Larva);
        world.Step(new[] { new MoveCommand(0, leech.Id, new(1, 10)) });
        world.AddUnit(world.Players[1], TestMaps.Tank with { Weapon = null, Repairs = true }, new(16, 10));
        world.Run(100);
        Assert.Null(victim.Larva);
        Assert.Contains(victim, world.Units);
    }

    [Fact]
    public void ALikenessIsHarmlessAndGivenAwayByAShot()
    {
        World world = Field();
        UnitType projector = TestMaps.Tank with { Weapon = null, ProjectRange = 5 * Tile, ReplicaTicks = 200 };
        Unit maker = world.AddUnit(world.Players[0], projector, new(5, 10)), tank = world.AddUnit(world.Players[0], TestMaps.Tank, new(15, 10));
        world.Step(new[] { new ProjectCommand(0, maker.Id, tank.Id) });
        world.Run(80);
        Unit fake = world.Units.Single(u => u.IsReplica);
        Assert.Equal(("Tank", 0), (fake.Type.Name, fake.Owner));
        Building hut = world.AddBuilding(world.Players[1], Hut, new(20, 4));
        world.Step(new[] { new AttackCommand(0, fake.Id, hut.Id) });
        world.Run(60);
        Assert.Equal((hut.Type.MaxHealth, Activity.Attacking), (hut.Health, fake.Activity));
        world.AddUnit(world.Players[1], TestMaps.Tank, new(fake.Cell.X, fake.Cell.Y + 2));
        world.Run(30);
        Assert.DoesNotContain(fake, world.Units);
        world.Step(new[] { new ProjectCommand(0, maker.Id, tank.Id) });
        world.Run(300);
        Assert.DoesNotContain(world.Units, u => u.IsReplica); // it does not last
    }

    [Fact]
    public void ATeleportIsInstantButTiring()
    {
        World world = Field();
        Unit niab = world.AddUnit(world.Players[0], TestMaps.Tank with { TeleportSleep = 50 }, new(5, 10));
        world.Step(new[] { new TeleportCommand(0, niab.Id, new(30, 5)) });
        Assert.Equal((new Cell(30, 5), 0, niab.Id), (niab.Cell, world.OccupantAt(new(5, 10)), world.OccupantAt(new(30, 5))));
        world.Step(new[] { new TeleportCommand(0, niab.Id, new(5, 5)) });
        Assert.Equal(new Cell(30, 5), niab.Cell);
        world.Step(new[] { new MoveCommand(0, niab.Id, new(35, 5)) });
        world.Run(40);
        Assert.Equal(new Cell(30, 5), niab.Cell);
        world.Run(100);
        Assert.Equal(new Cell(35, 5), niab.Cell);
    }

    [Fact]
    public void AWormCanBeRiddenForAWhile()
    {
        World world = Field(".");
        UnitType worm = new("Rider", MoveClass.Over(Terrain.Sand), 300, MaxHealth: 5000, Weapon: TestMaps.Cannon);
        Unit man = world.AddUnit(world.Players[0], Soldier with { Mount = worm, RideTicks = 100, MinWormWait = 10, MaxWormWait = 30 }, new(5, 10));
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(8);
        Assert.False(man.IsRiding);
        world.Run(25);
        Assert.Equal((true, 5000, "Rider"), (man.IsRiding, man.Health, man.Type.Name));
        world.Step(new[] { new MoveCommand(0, man.Id, new(20, 10)) });
        world.Run(100);
        Assert.Equal((false, 100, "Infantry"), (man.IsRiding, man.Health, man.Type.Name));
        Assert.True(man.Cell.X > 15);
    }

    [Fact]
    public void SomeHideOnTheMoveAndAPulseFindsThem()
    {
        World world = Field();
        world.AddBuilding(world.Players[0], Hut, new(1, 1));
        world.AddBuilding(world.Players[1], Hut, new(37, 1));
        Unit fremen = world.AddUnit(world.Players[0], Soldier with { AlwaysHides = true }, new(5, 10));
        world.Run(40);
        world.Step(new[] { new MoveCommand(0, fremen.Id, new(30, 10)) });
        world.Run(40);
        Assert.True(fremen.IsHidden && fremen.NextCell != null && !world.CanSee(1, fremen));
        Unit drone = world.AddUnit(world.Players[1], TestMaps.Tank with { Weapon = null, Bomb = new("Bomb", 10, 0, 1, BlastRadius: Tile), RevealRange = 10 * Tile, RevealTicks = 100 }, new(15, 14));
        world.Step(new[] { new DeployCommand(1, drone.Id) });
        world.Run(40);
        Assert.True(world.CanSee(1, fremen));
        world.Run(120);
        Assert.False(world.CanSee(1, fremen));
    }

    [Fact]
    public void ABoltGoesThroughEverybody()
    {
        World world = Field();
        Unit niab = world.AddUnit(world.Players[0], TestMaps.Tank with { Weapon = new("Bolt", 50, 9 * Tile, 1000, Pierces: true) }, new(5, 10));
        var row = Enumerable.Range(0, 3).Select(i => world.AddUnit(world.Players[1], TestMaps.Harvester, new(8 + 2 * i, 10))).ToList();
        world.Step(new[] { new AttackCommand(0, niab.Id, row[0].Id) });
        world.Run(5);
        Assert.All(row, u => Assert.Equal(u.Type.MaxHealth - 50, u.Health));
    }

    [Fact]
    public void WormsKeepAwayFromAMaker()
    {
        World world = Field(".");
        world.SetWorms(new WormRules(1, 1, 1, 100, 100, 0, 0, 30, 20, 200, 1000, new Weapon("Bite", 1000, Tile, 10)), 5);
        world.AddUnit(world.Players[0], TestMaps.Harvester with { TastyToWorms = true, WormAttraction = 10 }, new(10, 10));
        world.AddUnit(world.Players[0], TestMaps.Harvester with { TastyToWorms = true, WormAttraction = -20 }, new(12, 10));
        world.Run(600);
        Assert.Equal(2, world.Units.Count);
        Assert.Empty(world.Worms);
    }
}
