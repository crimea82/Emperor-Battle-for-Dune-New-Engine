using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class CombatTests
{
    private static World Field(int width = 20, int height = 5)
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', width), height).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        return world;
    }

    [Fact]
    public void AttackOrderChasesAndDestroys()
    {
        var world = Field();
        var tank = world.AddUnit(world.Players[0], TestMaps.Tank, new(0, 2));
        var prey = world.AddUnit(world.Players[1], TestMaps.Infantry, new(12, 2));
        world.Step(new Command[] { new AttackCommand(0, tank.Id, prey.Id), new MoveCommand(1, prey.Id, new(19, 2)) });
        bool died = false;
        for (int i = 0; i < 600; i++)
        {
            world.Step();
            died |= world.Events.OfType<Destroyed>().Any(d => d.Entity == prey);
        }
        Assert.True(died);
        Assert.Equal(new[] { tank }, world.Units);
        Assert.Equal(Activity.Idle, tank.Activity);
        for (int x = 0; x < 20; x++)
            for (int y = 0; y < 5; y++)
                Assert.Equal(new Cell(x, y) == tank.Cell ? tank.Id : 0, world.OccupantAt(new(x, y)));
    }

    [Fact]
    public void DamageDependsOnArmourAndReloadIsRespected()
    {
        var world = Field();
        var tank = world.AddUnit(world.Players[0], TestMaps.Tank, new(0, 2));
        var infantry = world.AddUnit(world.Players[1], TestMaps.Infantry, new(3, 2));
        world.Step(new[] { new AttackCommand(0, tank.Id, infantry.Id) });
        Assert.Equal(80, infantry.Health); // 40 damage at 50 percent
        world.Run(19);
        Assert.Equal(80, infantry.Health);
        world.Step();
        Assert.Equal(60, infantry.Health);
    }

    [Fact]
    public void IdleUnitsDefendThemselvesButDoNotChase()
    {
        var world = Field();
        var tank = world.AddUnit(world.Players[0], TestMaps.Tank, new(5, 2));
        var near = world.AddUnit(world.Players[1], TestMaps.Infantry, new(7, 2));
        world.AddUnit(world.Players[1], TestMaps.Infantry, new(10, 2)); // out of range
        world.AddUnit(world.Players[0], TestMaps.Infantry, new(5, 3));  // friendly
        world.Run(400);
        Assert.DoesNotContain(near, world.Units);
        Assert.Equal(3, world.Units.Count);
        Assert.All(world.Units, u => Assert.Equal(u.Type.MaxHealth, u.Health));
        Assert.Equal(new Cell(5, 2), tank.Cell);
    }

    [Fact]
    public void EqualTanksDestroyEachOtherOnTheSameTick()
    {
        var world = Field();
        var a = world.AddUnit(world.Players[0], TestMaps.Tank, new(5, 2));
        var b = world.AddUnit(world.Players[1], TestMaps.Tank, new(7, 2));
        world.Step(new Command[] { new AttackCommand(0, a.Id, b.Id), new AttackCommand(1, b.Id, a.Id) });
        world.Run(400);
        Assert.Empty(world.Units);
    }

    [Fact]
    public void WeaponsOnlyHitWhatTheyCan()
    {
        var world = Field();
        var tank = world.AddUnit(world.Players[0], TestMaps.Tank, new(5, 2));
        var flak = world.AddUnit(world.Players[0], TestMaps.FlakTrack, new(5, 3));
        var infantry = world.AddUnit(world.Players[1], TestMaps.Infantry, new(7, 3)); // in the tank's range
        var flyer = world.AddUnit(world.Players[1], TestMaps.Flyer, new(6, 1));
        world.Step(new Command[] { new AttackCommand(0, tank.Id, flyer.Id), new AttackCommand(0, flak.Id, infantry.Id) });
        Assert.All(world.Units, u => Assert.Equal(u.Type.MaxHealth, u.Health));
        world.Run(300);
        Assert.Equal(new[] { tank, flak }, world.Units);
    }

    [Fact]
    public void InvalidAttacksAreIgnored()
    {
        var world = Field();
        var tank = world.AddUnit(world.Players[0], TestMaps.Tank, new(0, 0));
        var friend = world.AddUnit(world.Players[0], TestMaps.Tank, new(2, 0));
        var enemy = world.AddUnit(world.Players[1], TestMaps.Infantry, new(15, 0));
        world.Step(new[] { new AttackCommand(0, tank.Id, friend.Id), new AttackCommand(0, tank.Id, 999),
            new AttackCommand(1, tank.Id, enemy.Id), new AttackCommand(1, enemy.Id, tank.Id) });
        world.Run(100);
        Assert.All(world.Units, u => Assert.Equal((Activity.Idle, u.Type.MaxHealth), (u.Activity, u.Health)));
    }

    [Fact]
    public void UnreachableTargetIsHarmless()
    {
        var world = new World(TestMaps.Parse("..X.......", "..X......."));
        var tank = world.AddUnit(world.AddPlayer(), TestMaps.Tank, new(0, 0));
        var enemy = world.AddUnit(world.AddPlayer(), TestMaps.Infantry, new(9, 0));
        world.Step(new[] { new AttackCommand(0, tank.Id, enemy.Id) });
        world.Run(200);
        Assert.Equal(new Cell(0, 0), tank.Cell);
        Assert.Equal(100, enemy.Health);
    }

    [Fact]
    public void DestroyedRefineryFreesItsTilesAndTakesNoMoreSpice()
    {
        var world = new World(TestMaps.Base());
        var owner = world.AddPlayer();
        var raider = world.AddPlayer();
        var refinery = world.AddBuilding(owner, TestMaps.Refinery, new(1, 1));
        var harvester = world.AddUnit(owner, TestMaps.Harvester, new(10, 8));
        while (harvester.Activity != Activity.Returning && world.Tick < 2000) world.Step();
        Assert.Equal(Activity.Returning, harvester.Activity);
        // Enough tanks to finish the refinery before the harvester gets home.
        var tanks = Enumerable.Range(4, 8).Select(x => world.AddUnit(raider, TestMaps.Tank, new(x, 0))).ToArray();
        world.Step(tanks.Select(t => new AttackCommand(raider.Id, t.Id, refinery.Id)));
        while (world.Buildings.Count > 0 && world.Tick < 4000)
        {
            world.Step();
            foreach (var t in tanks) Assert.NotEqual(refinery.Id, world.Map.BuildingAt(t.Cell));
        }
        Assert.Empty(world.Buildings);
        Assert.Equal(0, world.Map.BuildingAt(new(1, 1)));
        long credits = owner.Credits;
        world.Run(1000);
        Assert.Equal(credits, owner.Credits);
    }

    /// <summary>The first milestone's rules in one game: harvesting and a battle, replayed from the same command log.</summary>
    [Fact]
    public void BattleReplaysIdentically()
    {
        World a = Battle(), b = Battle();
        Random inputA = new(3), inputB = new(3);
        int shots = 0;
        for (int i = 0; i < 3000; i++)
        {
            a.Step(Orders(a, inputA));
            b.Step(Orders(b, inputB));
            shots += a.Events.OfType<ShotFired>().Count();
            Assert.Equal(a.StateHash(), b.StateHash());
            WorldTests.AssertOneUnitPerTile(a);
        }
        Assert.True(shots > 20, $"only {shots} shots");
        Assert.True(a.Units.Count < 12, "nobody died");
        Assert.True(a.Players[0].Credits > 0);
    }

    private static World Battle()
    {
        var world = WorldTests.BusyWorld(); // 8 units for player 0
        var enemy = world.AddPlayer();
        for (int x = 0; x < 4; x++) world.AddUnit(enemy, TestMaps.Tank, new(12 + x, 0));
        return world;
    }

    private static List<Command> Orders(World world, Random random)
    {
        var orders = new List<Command>();
        if (random.Next(10) != 0 || world.Units.Count == 0) return orders;
        Unit unit = world.Units[random.Next(world.Units.Count)], target = world.Units[random.Next(world.Units.Count)];
        if (unit.Type.IsHarvester) return orders;
        orders.Add(random.Next(2) == 0
            ? new AttackCommand(unit.Owner, unit.Id, target.Id)
            : new MoveCommand(unit.Owner, unit.Id, new Cell(random.Next(world.Map.Width), random.Next(world.Map.Height))));
        return orders;
    }
}
