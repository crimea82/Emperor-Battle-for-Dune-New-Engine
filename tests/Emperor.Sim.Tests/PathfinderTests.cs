using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class PathfinderTests
{
    private static List<Cell>? Find(GridMap map, Cell a, Cell b, MoveClass? m = null) =>
        new Pathfinder(map).FindPath(a, b, m ?? MoveClass.Vehicle);

    [Fact]
    public void GoesAroundCliffsWithoutCuttingCorners()
    {
        var map = TestMaps.Parse(".....", "..X..", "..X..", "..X..");
        var path = Find(map, new(1, 1), new(3, 1))!;
        Assert.Equal(new Cell[] { new(1, 0), new(2, 0), new(3, 0), new(3, 1) }, path);
    }

    [Fact]
    public void ReturnsNullWhenUnreachable()
    {
        var map = TestMaps.Parse("..X..", "..X..");
        Assert.Null(Find(map, new(0, 0), new(4, 0)));
        Assert.Null(Find(map, new(0, 0), new(2, 0)));
        Assert.NotNull(Find(map, new(0, 0), new(4, 0), MoveClass.Air));
    }

    [Fact]
    public void OnlyInfantryCrossesInfantryRock()
    {
        var map = TestMaps.Parse("..i..", "..i..");
        Assert.NotNull(Find(map, new(0, 0), new(4, 0), MoveClass.Infantry));
        Assert.Null(Find(map, new(0, 0), new(4, 0)));
    }

    [Fact]
    public void EmptyPathWhenAlreadyThere() => Assert.Empty(Find(TestMaps.Parse("..."), new(1, 0), new(1, 0))!);

    /// <summary>Giving up early on goals that are shut in must not miss a way that a full search finds.</summary>
    [Fact]
    public void ObstaclesNeverHideAWay()
    {
        var random = new Random(2);
        const int size = 30;
        int found = 0, none = 0;
        for (int round = 0; round < 300; round++)
        {
            var map = new GridMap(size, size, Enumerable.Range(0, size * size).Select(_ => random.Next(8) == 0 ? Terrain.Cliff : Terrain.Sand).ToArray(), new int[size * size]);
            var obstacles = Enumerable.Range(0, size * size).Where(_ => random.Next(100) < 38).Select(map.CellAt).ToHashSet();
            Cell start = new(random.Next(size), random.Next(size)), goal = new(random.Next(size), random.Next(size));
            obstacles.Remove(start);
            var finder = new Pathfinder(map);
            var path = finder.FindPath(start, goal, MoveClass.Vehicle, obstacles.Contains);
            var full = finder.FindNearest(start, c => c == goal, MoveClass.Vehicle, obstacles.Contains);
            Assert.Equal(full == null, path == null);
            if (path == null) none++; else found++;
        }
        Assert.True(found > 30 && none > 30);
    }

    /// <summary>Godot's export would otherwise leave this out unnoticed, and the game would run several times slower.</summary>
    [Fact]
    public void TheSimulationIsAlwaysOptimised() => Assert.DoesNotContain(typeof(World).Assembly
        .GetCustomAttributes(typeof(System.Diagnostics.DebuggableAttribute), false).Cast<System.Diagnostics.DebuggableAttribute>(), a => a.IsJITOptimizerDisabled);

    /// <summary>A* must find the same cost as an exhaustive relaxation, on many random maps.</summary>
    [Fact]
    public void PathsAreOptimalAndValid()
    {
        var random = new Random(1);
        const int size = 12;
        for (int round = 0; round < 200; round++)
        {
            var terrain = Enumerable.Range(0, size * size).Select(_ => (Terrain)random.Next(8)).ToArray();
            terrain[0] = terrain[^1] = Terrain.Rock;
            var map = new GridMap(size, size, terrain, new int[size * size]);
            var start = new Cell(0, 0);
            var goal = new Cell(size - 1, size - 1);
            var path = Find(map, start, goal, MoveClass.Infantry);
            int? best = BellmanFord(map, start, goal);
            Assert.Equal(best == null, path == null);
            if (path == null) continue;

            int total = 0;
            Cell at = start;
            foreach (Cell c in path)
            {
                Assert.True(CanStep(map, at, c));
                total += Pathfinder.StepCost(map, at, c, MoveClass.Infantry);
                at = c;
            }
            Assert.Equal(goal, at);
            Assert.Equal(best, total);
        }
    }

    private static bool CanStep(GridMap map, Cell a, Cell b) =>
        a != b && Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) <= 1 && map.CanPass(b, MoveClass.Infantry) &&
        map.CanPass(new Cell(a.X, b.Y), MoveClass.Infantry) && map.CanPass(new Cell(b.X, a.Y), MoveClass.Infantry);

    private static int? BellmanFord(GridMap map, Cell start, Cell goal)
    {
        var cost = new int?[map.CellCount];
        cost[map.Index(start)] = 0;
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < map.CellCount; i++)
            {
                if (cost[i] is not { } g) continue;
                Cell a = map.CellAt(i);
                for (int y = a.Y - 1; y <= a.Y + 1; y++)
                    for (int x = a.X - 1; x <= a.X + 1; x++)
                    {
                        var b = new Cell(x, y);
                        if (!CanStep(map, a, b)) continue;
                        int next = g + Pathfinder.StepCost(map, a, b, MoveClass.Infantry);
                        if (cost[map.Index(b)] is { } old && old <= next) continue;
                        cost[map.Index(b)] = next;
                        changed = true;
                    }
            }
        }
        return cost[map.Index(goal)];
    }
}
