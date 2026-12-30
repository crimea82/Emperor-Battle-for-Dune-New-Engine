using Emperor.Sim;

namespace Emperor.Sim.Tests;

/// <summary>Aircraft that blow themselves up while their pilot parachutes down.</summary>
public class BomberTests
{
    private static readonly Dictionary<string, int> Armour = new() { ["Building"] = 70 };
    private static readonly UnitType Pilot = new("Pilot", MoveClass.Infantry, 192, MaxHealth: 600, Bomb: new("Charge", 3000, 0, 1, BlastRadius: 3 * World.CellSize, ArmourPercent: Armour));
    private static readonly UnitType Bomber = new("Bomber", MoveClass.Air, 224, MaxHealth: 1750, Bomb: new("Drop", 400, 0, 1, BlastRadius: 2 * World.CellSize, Fades: true, ArmourPercent: Armour), Pilot: Pilot);
    private static readonly UnitType Dummy = new("Dummy", MoveClass.Vehicle, 100, MaxHealth: 9000);
    private static readonly BuildingType Hut = new("Hut", 3, 3, MaxHealth: 5000);

    private static World Field(string row = "########################################")
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(row, 15).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        return world;
    }

    private static Unit Add(World world, int player, UnitType type, int x, int y) => world.AddUnit(world.Players[player], type, new(x, y));
    private static Unit? Falling(World world) => world.AllUnits.SingleOrDefault(u => u.Activity == Activity.Falling);

    private static void Until(World world, Func<bool> done, int limit = 1000)
    {
        for (int i = 0; i < limit && !done(); i++) world.Step();
        Assert.True(done());
    }

    [Fact]
    public void GoesOffAboveABuildingAndThePilotFinishesTheJobInside()
    {
        var world = Field();
        Unit plane = Add(world, 0, Bomber, 3, 7);
        Building hut = world.AddBuilding(world.Players[1], Hut, new(20, 6));
        world.Step(new[] { new AttackCommand(0, plane.Id, hut.Id) });
        Until(world, () => !world.Units.Contains(plane));
        Assert.Equal(5000 - 280, hut.Health);
        Assert.Equal(world.Map.BuildingAt(plane.Cell), hut.Id);
        Unit man = Falling(world)!;
        Assert.Equal((0, Pilot), (man.Owner, man.Type));
        Assert.DoesNotContain(man, world.Units); // out of reach
        int start = world.Tick;
        Until(world, () => hut.Health < 5000 - 280);
        Assert.InRange(world.Tick - start, World.FallTicks - 1, World.FallTicks + 2);
        Assert.Equal(5000 - 280 - 2100, hut.Health);
        Assert.Empty(world.AllUnits);
    }

    [Fact]
    public void OnOrderItGoesOffAtOnceEvenInMidFlight()
    {
        var world = Field();
        Unit plane = Add(world, 0, Bomber, 3, 7), below = Add(world, 1, Dummy, 9, 7), far = Add(world, 1, Dummy, 14, 7);
        world.Step(new[] { new MoveCommand(0, plane.Id, new(30, 7)) });
        Until(world, () => plane.Cell.X == 8 && plane.NextCell != null && plane.Progress > 600);
        world.Step(new[] { new DeployCommand(0, plane.Id) });
        Assert.DoesNotContain(plane, world.Units);
        Assert.Equal((9000 - 400, 9000), (below.Health, far.Health));
        Unit man = Falling(world)!;
        Until(world, () => world.Units.Contains(man));
        Assert.Equal((new Cell(8, 7), Activity.Idle), (man.Cell, man.Activity));
        Assert.Equal(man.Id, world.OccupantAt(man.Cell));
        world.Run(200);
        Assert.Contains(man, world.Units); // he waits for orders, and takes them
        world.Step(new[] { new MoveCommand(0, man.Id, new(4, 4)) });
        Until(world, () => man.Cell == new Cell(4, 4));
    }

    [Fact]
    public void ThePilotGoesAfterTheUnitItWasSentTo()
    {
        var world = Field();
        Unit plane = Add(world, 0, Bomber, 3, 7), prey = Add(world, 1, Dummy, 12, 7);
        world.Step(new Command[] { new AttackCommand(0, plane.Id, prey.Id), new MoveCommand(1, prey.Id, new(38, 7)) });
        Until(world, () => !world.Units.Contains(plane));
        Assert.Equal(9000 - 400, prey.Health);
        Until(world, () => prey.Health == 9000 - 400 - 3000);
        Assert.DoesNotContain(world.AllUnits, u => u.Owner == 0);
    }

    [Fact]
    public void ShotDownItTakesPilotAndBombAlong()
    {
        var world = Field();
        Unit plane = Add(world, 0, Bomber with { MaxHealth = 10 }, 10, 7), below = Add(world, 1, Dummy, 10, 7);
        Add(world, 1, new("Flak", MoveClass.Vehicle, 0, Weapon: new("Flak", 50, 5 * World.CellSize, 10, HitsAir: true)), 12, 7);
        Until(world, () => !world.Units.Contains(plane));
        world.Run(100);
        Assert.Equal(9000, below.Health);
        Assert.DoesNotContain(world.AllUnits, u => u.Owner == 0);
    }

    [Fact]
    public void ThePilotLandsBesideOwnBuildingsAndOffTheCliffs()
    {
        var world = Field("##########XXXXXX########################");
        Building own = world.AddBuilding(world.Players[0], Hut, new(3, 6));
        Unit home = Add(world, 0, Bomber, 4, 7), cliff = Add(world, 0, Bomber, 12, 3);
        world.Step(new[] { new DeployCommand(0, home.Id), new DeployCommand(0, cliff.Id) });
        Until(world, () => world.Units.Count == 2);
        Assert.All(world.Units, u => Assert.True(world.Map.CanPass(u.Cell, MoveClass.Infantry)));
        int health = own.Health;
        world.Run(100);
        Assert.Equal((2, health), (world.Units.Count, own.Health));
    }

    [Fact]
    public void NobodyIsBeatenWhileAPilotIsStillInTheAir()
    {
        var world = Field();
        Unit plane = Add(world, 0, Bomber, 10, 7);
        Assert.True(world.IsBeaten(0)); // aircraft do not count
        world.Step(new[] { new DeployCommand(0, plane.Id) });
        Assert.NotNull(Falling(world));
        Assert.False(world.IsBeaten(0));
        ulong hash = world.StateHash();
        world.Step();
        Assert.NotEqual(hash, world.StateHash());
    }

    [Fact]
    public void TakesNoOrdersAgainstAircraft()
    {
        var world = Field();
        Unit plane = Add(world, 0, Bomber, 3, 7), other = Add(world, 1, Bomber, 12, 7);
        world.Step(new[] { new AttackCommand(0, plane.Id, other.Id) });
        Assert.Equal(Activity.Idle, plane.Activity);
    }

    [Fact]
    public void TheComputerSendsItToWhereItDestroysMostUnlessGunsWait()
    {
        var world = Field();
        Unit plane = Add(world, 0, Bomber, 3, 7);
        world.AddBuilding(world.Players[1], Hut with { Cost = 300 }, new(12, 2));
        Building dear = world.AddBuilding(world.Players[1], Hut with { Name = "Hall", Cost = 2000 }, new(32, 9));
        var computer = new ComputerPlayer(0, new(FirstAttackTick: 0));
        var flak = new UnitType("Flak", MoveClass.Vehicle, 0, Weapon: new("Flak", 50, 5 * World.CellSize, 10, HitsAir: true));
        foreach (int y in new[] { 7, 13 }) Add(world, 1, flak, 38, y);
        Assert.NotEqual(dear.Id, Assert.Single(computer.Think(world).OfType<AttackCommand>(), a => a.Unit == plane.Id).Target);

        var open = Field();
        plane = Add(open, 0, Bomber, 3, 7);
        open.AddBuilding(open.Players[1], Hut with { Cost = 300 }, new(12, 2));
        dear = open.AddBuilding(open.Players[1], Hut with { Name = "Hall", Cost = 2000 }, new(32, 9));
        Assert.Equal(dear.Id, Assert.Single(new ComputerPlayer(0, new(FirstAttackTick: 0)).Think(open).OfType<AttackCommand>(), a => a.Unit == plane.Id).Target);
    }
}
