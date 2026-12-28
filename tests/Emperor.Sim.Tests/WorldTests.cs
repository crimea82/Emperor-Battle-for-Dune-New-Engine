using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class WorldTests
{
    [Fact]
    public void UnitMovesToGoalThenIdles()
    {
        var world = new World(TestMaps.Base());
        var tank = world.AddUnit(world.AddPlayer(), TestMaps.Tank, new(5, 6));
        world.Step(new[] { new MoveCommand(0, tank.Id, new(5, 4)) });
        world.Run(200);
        Assert.Equal(new Cell(5, 4), tank.Cell);
        Assert.Equal(Activity.Idle, tank.Activity);
    }

    [Fact]
    public void SpeedDependsOnTerrain()
    {
        int TicksToCross(string row)
        {
            var world = new World(TestMaps.Parse(row));
            var tank = world.AddUnit(world.AddPlayer(), TestMaps.Tank, new(0, 0));
            world.Step(new[] { new MoveCommand(0, tank.Id, new(row.Length - 1, 0)) });
            while (tank.Activity != Activity.Idle && world.Tick < 1000) world.Step();
            return world.Tick;
        }
        Assert.True(TicksToCross("##########") < TicksToCross(".........."));
        Assert.True(TicksToCross("..........") < TicksToCross("dddddddddd"));
    }

    [Fact]
    public void OrdersForOtherPlayersUnitsAreIgnored()
    {
        var world = new World(TestMaps.Base());
        var tank = world.AddUnit(world.AddPlayer(), TestMaps.Tank, new(0, 4));
        world.AddPlayer();
        world.Step(new Command[] { new MoveCommand(1, tank.Id, new(5, 4)), new StopCommand(0, 999), new MoveCommand(0, tank.Id, new(-1, 50)) });
        world.Run(50);
        Assert.Equal(new Cell(0, 4), tank.Cell);
    }

    [Fact]
    public void UnitsMeetingHeadOnPassEachOther()
    {
        var world = new World(TestMaps.Parse("..........", ".........."));
        var player = world.AddPlayer();
        var a = world.AddUnit(player, TestMaps.Tank, new(0, 0));
        var b = world.AddUnit(player, TestMaps.Tank, new(9, 0));
        world.Step(new[] { new MoveCommand(0, a.Id, new(9, 0)), new MoveCommand(0, b.Id, new(0, 0)) });
        world.Run(300);
        Assert.Equal(new Cell(9, 0), a.Cell);
        Assert.Equal(new Cell(0, 0), b.Cell);
    }

    [Fact]
    public void BuildingPlacedOnAPathIsNotDrivenThrough()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat("############", 7).ToArray()));
        var player = world.AddPlayer();
        var tank = world.AddUnit(player, TestMaps.Tank, new(0, 3));
        world.Step(new[] { new MoveCommand(0, tank.Id, new(11, 3)) });
        world.AddBuilding(player, TestMaps.Refinery, new(5, 2));
        for (int i = 0; i < 300; i++)
        {
            world.Step();
            Assert.Equal(0, world.Map.BuildingAt(tank.Cell));
        }
        Assert.Equal(new Cell(11, 3), tank.Cell);
    }

    [Fact]
    public void BuildingsNeedFreeRock()
    {
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer();
        Assert.True(world.CanPlace(TestMaps.Refinery, new(1, 1)));
        Assert.False(world.CanPlace(TestMaps.Refinery, new(1, 3)));  // reaches onto sand
        Assert.False(world.CanPlace(TestMaps.Refinery, new(14, 0))); // off the map
        world.AddBuilding(player, TestMaps.Refinery, new(1, 1));
        Assert.False(world.CanPlace(TestMaps.Refinery, new(3, 1)));  // overlaps
        Assert.False(world.CanPlace(TestMaps.Refinery, new(2, 3)));  // covers the first one's dock
    }

    [Fact]
    public void FootprintsCanHaveOpenTiles()
    {
        // A refinery whose dock lies in a notch of its own footprint.
        var type = new BuildingType("Notched", 3, 3, Dock: new Cell(1, 2), Layout: new[] { "bbb", "bbb", "bdb" });
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer();
        var building = world.AddBuilding(player, type, new(1, 1));
        Assert.False(world.Map.CanPass(new(1, 3), MoveClass.Vehicle));
        Assert.True(world.Map.CanPass(new(2, 3), MoveClass.Vehicle));
        Assert.False(world.Map.IsBuildable(new(2, 3)));
        Assert.Equal(building.Id, world.Map.BuildingAt(new(2, 3)));
        world.AddUnit(player, TestMaps.Harvester, new(5, 4));
        world.Run(5000);
        Assert.Equal(900, player.Credits);
        Assert.False(world.CanPlace(type with { Dock = new Cell(0, 2) }, new(8, 0))); // the dock would be inside a wall
    }

    [Fact]
    public void TerrainIsPassablePerUnit()
    {
        var map = TestMaps.Parse("..d..", "..d..");
        var picky = MoveClass.Over(Terrain.Sand, Terrain.Rock);
        Assert.Null(new Pathfinder(map).FindPath(new(0, 0), new(4, 0), picky));
        Assert.NotNull(new Pathfinder(map).FindPath(new(0, 0), new(4, 0), MoveClass.Vehicle));
    }

    [Fact]
    public void HarvestersClearTheWholeFieldAndAllSpiceBecomesCredits()
    {
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer(credits: 1000);
        world.AddBuilding(player, TestMaps.Refinery, new(1, 1));
        var harvesters = new[] { new Cell(1, 4), new Cell(3, 4), new Cell(5, 4) }
            .Select(c => world.AddUnit(player, TestMaps.Harvester, c)).ToArray();

        long spice = world.Map.TotalSpice();
        Assert.Equal(900, spice);
        for (int i = 0; i < 5000; i++)
        {
            world.Step();
            Assert.Equal(1000 + spice, player.Credits + world.Map.TotalSpice() + harvesters.Sum(h => h.Cargo));
            AssertOneUnitPerTile(world);
        }
        Assert.Equal(1000 + spice, player.Credits);
        Assert.All(harvesters, h => Assert.Equal(Activity.Idle, h.Activity));
        Assert.DoesNotContain(harvesters, h => h.Cell == world.Buildings[0].DockCell);
    }

    [Fact]
    public void HarvesterObeysMoveAndResumesWhenTold()
    {
        var world = new World(TestMaps.Base());
        var player = world.AddPlayer();
        world.AddBuilding(player, TestMaps.Refinery, new(1, 1));
        var h = world.AddUnit(player, TestMaps.Harvester, new(5, 4));
        world.Run(20);
        world.Step(new[] { new MoveCommand(0, h.Id, new(0, 9)) });
        world.Run(500);
        Assert.Equal((new Cell(0, 9), Activity.Idle), (h.Cell, h.Activity));
        world.Step(new[] { new HarvestCommand(0, h.Id) });
        world.Run(5000);
        Assert.Equal(900, player.Credits);
    }

    [Fact]
    public void SameInputsGiveSameStateOnEveryTick()
    {
        World a = BusyWorld(), b = BusyWorld();
        Random inputA = new(7), inputB = new(7);
        for (int i = 0; i < 3000; i++)
        {
            a.Step(RandomCommands(a, inputA));
            b.Step(RandomCommands(b, inputB));
            Assert.Equal(a.StateHash(), b.StateHash());
            AssertOneUnitPerTile(a);
        }
        Assert.True(a.Players[0].Credits > 0, "the scenario should exercise the harvest loop");
    }

    [Fact]
    public void ADifferentInputChangesTheHash()
    {
        World a = BusyWorld(), b = BusyWorld();
        Assert.Equal(a.StateHash(), b.StateHash());
        a.Step();
        b.Step(new[] { new MoveCommand(0, b.Units[^1].Id, new(8, 9)) });
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }

    internal static World BusyWorld()
    {
        var world = new World(TestMaps.Base(spice: 1000));
        var player = world.AddPlayer();
        world.AddBuilding(player, TestMaps.Refinery, new(1, 1));
        world.AddUnit(player, TestMaps.Harvester, new(3, 4));
        world.AddUnit(player, TestMaps.Harvester, new(5, 4));
        world.AddUnit(player, TestMaps.Infantry, new(0, 8));
        world.AddUnit(player, TestMaps.Flyer, new(0, 9));
        for (int x = 0; x < 4; x++) world.AddUnit(player, TestMaps.Tank, new(x, 6));
        return world;
    }

    /// <summary>Random moves for everything except the two harvesters.</summary>
    private static List<Command> RandomCommands(World world, Random random)
    {
        var commands = new List<Command>();
        if (random.Next(10) == 0)
            commands.Add(new MoveCommand(0, world.Units[random.Next(2, world.Units.Count)].Id,
                new Cell(random.Next(world.Map.Width), random.Next(world.Map.Height))));
        return commands;
    }

    internal static void AssertOneUnitPerTile(World world)
    {
        var used = new HashSet<Cell>();
        foreach (Unit u in world.Units.Where(u => u.Type.MoveClass != MoveClass.Air))
        {
            Assert.True(used.Add(u.Cell), $"tick {world.Tick}: two units on {u.Cell}");
            if (u.NextCell is { } n) Assert.True(used.Add(n), $"tick {world.Tick}: two units entering {n}");
        }
    }
}
