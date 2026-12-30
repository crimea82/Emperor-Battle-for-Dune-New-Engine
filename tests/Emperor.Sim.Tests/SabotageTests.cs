using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class SabotageTests
{
    private static readonly Weapon Bomb = new("Bomb", 3000, 0, 1, BlastRadius: 3 * World.CellSize, ArmourPercent: new Dictionary<string, int> { ["Building"] = 70, ["Heavy"] = 30 });
    private static readonly Weapon Pin = new("Pin", 1500, 0, 1, BlastRadius: World.CellSize, ArmourPercent: new Dictionary<string, int> { ["Heavy"] = 30 });
    private static readonly UnitType Saboteur = new("Saboteur", MoveClass.Infantry, 192, MaxHealth: 600, CanBeDeviated: false, Bomb: Bomb, DeathBlast: Pin);
    private static readonly UnitType Dummy = new("Dummy", MoveClass.Vehicle, 100, MaxHealth: 5000, Armour: "Heavy");
    private static readonly BuildingType Hut = new("Hut", 3, 3, MaxHealth: 2100);

    private static World Field()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 40), 15).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        return world;
    }

    private static Unit Add(World world, int player, UnitType type, int x, int y) => world.AddUnit(world.Players[player], type, new(x, y));

    /// <summary>Until the unit is gone; returns the events of that tick.</summary>
    private static List<SimEvent> UntilDead(World world, Unit unit, int limit = 1000)
    {
        for (int i = 0; i < limit && world.Units.Contains(unit); i++) world.Step();
        Assert.DoesNotContain(unit, world.Units);
        return world.Events.ToList();
    }

    [Fact]
    public void WalksIntoABuildingAndBlowsItUp()
    {
        var world = Field();
        Unit man = Add(world, 0, Saboteur, 3, 7);
        Building hut = world.AddBuilding(world.Players[1], Hut, new(20, 6));
        world.Step(new[] { new AttackCommand(0, man.Id, hut.Id) });
        while (world.Map.CanPass(man.Cell, MoveClass.Infantry) && world.Tick < 1000)
        {
            Assert.Equal(hut.Type.MaxHealth, hut.Health);
            world.Step();
        }
        Assert.Equal(new Cell(20, 7), man.Cell);
        var events = UntilDead(world, man, 1);
        Assert.Empty(world.Buildings);
        Assert.Equal(hut.Id, Assert.Single(events.OfType<Impact>()).Victim);
        Assert.Equal(new Entity[] { man, hut }, events.OfType<Destroyed>().Select(d => d.Entity));
        Assert.True(world.Map.CanPass(new(20, 7), MoveClass.Infantry));
        Assert.Equal(0, world.OccupantAt(new(20, 7)));
        world.Step();
        Assert.Empty(world.Events); // no second explosion for dying
    }

    [Fact]
    public void CannotBeCalledBackFromInside()
    {
        var world = Field();
        Unit man = Add(world, 0, Saboteur, 3, 7);
        Building hut = world.AddBuilding(world.Players[1], Hut, new(6, 6));
        world.Step(new[] { new AttackCommand(0, man.Id, hut.Id) });
        while (man.NextCell is not { X: 6 } && world.Tick < 100) world.Step();
        world.Step(new Command[] { new StopCommand(0, man.Id), new MoveCommand(0, man.Id, new(1, 1)) });
        UntilDead(world, man, 10);
        Assert.Empty(world.Buildings);
    }

    [Fact]
    public void UsesTheOpenGroundOfABuildingToGetToTheWall()
    {
        var world = Field();
        Unit man = Add(world, 0, Saboteur, 3, 7);
        Building hut = world.AddBuilding(world.Players[1], new BuildingType("Hall", 6, 3, MaxHealth: 9999, Layout: new[] { "ssssbb", "ssssbb", "ssssbb" }), new(8, 6));
        world.Step(new[] { new AttackCommand(0, man.Id, hut.Id) });
        while (man.Cell.X < 11) world.Step();
        Assert.Equal(9999, hut.Health);
        UntilDead(world, man, 20);
        Assert.Equal((new Cell(12, 7), 9999 - 2100), (man.Cell, hut.Health));
    }

    [Fact]
    public void RunsAfterVehiclesAndHurtsEverybodyAround()
    {
        var world = Field();
        Unit man = Add(world, 0, Saboteur, 3, 7), friend = Add(world, 0, Dummy, 16, 5);
        Unit prey = Add(world, 1, Dummy, 9, 7), near = Add(world, 1, Dummy, 16, 7), far = Add(world, 1, Dummy, 21, 7);
        world.Step(new Command[] { new AttackCommand(0, man.Id, prey.Id), new MoveCommand(1, prey.Id, new(15, 7)) });
        UntilDead(world, man);
        Assert.Equal((4100, 4100, 4100, 5000), (prey.Health, near.Health, friend.Health, far.Health));
    }

    [Fact]
    public void PullsThePinWhenKilled()
    {
        var world = Field();
        Unit man = Add(world, 0, Saboteur, 10, 7), close = Add(world, 1, Dummy, 11, 7), off = Add(world, 1, Dummy, 12, 7);
        Unit gunner = Add(world, 1, Dummy with { Weapon = new Weapon("Gun", 600, 9 * World.CellSize, 100) }, 17, 7);
        world.Step(new[] { new AttackCommand(1, gunner.Id, man.Id) });
        Assert.DoesNotContain(man, world.Units);
        Assert.Equal(5000, close.Health);
        world.Step();
        Assert.Equal((4550, 5000), (close.Health, off.Health));
        world.Step();
        Assert.Equal(4550, close.Health);
    }

    [Fact]
    public void GoesOffOnTheSpotUnlessStoppedInTime()
    {
        var world = Field();
        Unit man = Add(world, 0, Saboteur, 10, 7), close = Add(world, 1, Dummy, 12, 7);
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(World.PrimeTicks - 5);
        world.Step(new[] { new StopCommand(0, man.Id) });
        world.Run(100);
        Assert.Equal((600, 5000), (man.Health, close.Health));
        world.Step(new[] { new DeployCommand(0, man.Id) });
        world.Run(World.PrimeTicks);
        Assert.DoesNotContain(man, world.Units);
        Assert.Equal(4100, close.Health);
    }

    [Fact]
    public void StaysQuietByItselfAndIgnoresAircraftAndFriends()
    {
        var world = Field();
        Unit man = Add(world, 0, Saboteur, 10, 7), flyer = Add(world, 1, TestMaps.Flyer, 13, 7), friend = Add(world, 0, Dummy, 9, 7);
        Add(world, 1, Dummy, 11, 7);
        world.Step(new Command[] { new AttackCommand(0, man.Id, flyer.Id), new AttackCommand(0, man.Id, friend.Id) });
        world.Run(100);
        Assert.Equal((Activity.Idle, new Cell(10, 7)), (man.Activity, man.Cell));
    }

    [Fact]
    public void GivesUpWhenTheTargetIsGone()
    {
        var world = Field();
        Unit first = Add(world, 0, Saboteur, 15, 7), second = Add(world, 0, Saboteur, 2, 7);
        Building hut = world.AddBuilding(world.Players[1], Hut, new(20, 6));
        world.Step(new[] { new AttackCommand(0, first.Id, hut.Id), new AttackCommand(0, second.Id, hut.Id) });
        UntilDead(world, first);
        world.Run(2);
        Assert.Equal((Activity.Idle, 600), (second.Activity, second.Health));
    }

    [Fact]
    public void TheComputerPicksWhatIsUndefendedAndSendsThemOneByOne()
    {
        var world = Field();
        var guard = Dummy with { Weapon = new Weapon("Gun", 1, 4 * World.CellSize, 100) };
        for (int i = 0; i < 5; i++) Add(world, 1, guard, 30 + i, 5);
        Building guarded = world.AddBuilding(world.Players[1], Hut with { Cost = 5000 }, new(31, 1));
        Building open = world.AddBuilding(world.Players[1], Hut with { Cost = 1000, MaxHealth = 4000 }, new(20, 11));
        world.AddBuilding(world.Players[1], Hut with { Cost = 100 }, new(20, 1));
        Unit one = Add(world, 0, Saboteur, 2, 7);
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0));
        for (int i = 0; i < 100; i++) world.Step(ai.Think(world));
        Assert.Equal(Activity.Idle, one.Activity); // waits for the second
        Unit two = Add(world, 0, Saboteur, 2, 9);
        for (int i = 0; i < 51; i++) world.Step(ai.Think(world));
        Assert.Equal((Activity.Moving, Activity.Idle), (one.Activity, two.Activity));
        for (int i = 0; i < 400; i++) world.Step(ai.Think(world));
        Assert.DoesNotContain(open, world.Buildings);
        Assert.Contains(guarded, world.Buildings);
        Assert.DoesNotContain(world.Units, u => u.Owner == 0);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void TheComputerKeepsThemHomeWhenThereIsNoWayPastTheGuns(int guns, bool goes)
    {
        var world = Field();
        for (int i = 0; i < guns; i++) Add(world, 1, Dummy with { Weapon = new Weapon("Gun", 1, 9 * World.CellSize, 100) }, 20, 6 + i); // covers the whole width
        world.AddBuilding(world.Players[1], Hut with { Cost = 1000 }, new(35, 6));
        Unit one = Add(world, 0, Saboteur, 2, 7), two = Add(world, 0, Saboteur, 2, 9);
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 0));
        for (int i = 0; i < 60; i++) world.Step(ai.Think(world));
        Assert.Equal(goes, one.Cell != new Cell(2, 7) || two.Cell != new Cell(2, 9));
    }

    [Fact]
    public void TheComputerTrainsAFewNextToAnArmy()
    {
        var world = Field();
        var rifle = new UnitType("Rifle", MoveClass.Infantry, 90, Weapon: new Weapon("Gun", 1, 1024, 10), Cost: 50, BuildTicks: 20);
        world.Players[0].Credits = 100_000;
        world.AddBuilding(world.Players[0], new BuildingType("Barracks", 2, 2, Produces: new[] { rifle, Saboteur with { Cost = 60, BuildTicks = 20 } }, Exit: new Cell(0, 2)), new(4, 4));
        var ai = new ComputerPlayer(0);
        while (world.Units.Count(u => u.Type.Weapon != null) < new ComputerSettings().FirstWave - 1) world.Step(ai.Think(world));
        Assert.DoesNotContain(world.Units, u => u.Type.Bomb != null);
        for (int i = 0; i < 500; i++) world.Step(ai.Think(world));
        Assert.Equal(new ComputerSettings().Saboteurs, world.Units.Count(u => u.Type.Bomb != null));
    }

    [Fact]
    public void TheComputerShootsAtThoseThatCome()
    {
        var world = Field();
        world.AddBuilding(world.Players[0], Hut, new(2, 6));
        Unit tank = Add(world, 0, TestMaps.Tank, 5, 2), man = Add(world, 1, Saboteur, 12, 9);
        var ai = new ComputerPlayer(0);
        world.Step(ai.Think(world));
        Assert.Equal(man.Id, tank.AttackTarget);
    }

    [Fact]
    public void ReplaysGiveTheSameState()
    {
        ulong Play()
        {
            var world = Field();
            Unit man = Add(world, 0, Saboteur, 3, 7), other = Add(world, 0, Saboteur, 3, 9);
            Building hut = world.AddBuilding(world.Players[1], Hut, new(20, 6));
            Add(world, 1, TestMaps.Tank with { Weapon = TestMaps.Cannon with { Damage = 1500 } }, 21, 10);
            world.Step(new[] { new AttackCommand(0, man.Id, hut.Id), new AttackCommand(0, other.Id, hut.Id) });
            ulong hash = 0;
            for (int i = 0; i < 300; i++)
            {
                world.Step();
                hash = unchecked(hash * 31 + world.StateHash());
            }
            return hash;
        }
        Assert.Equal(Play(), Play());
    }
}
