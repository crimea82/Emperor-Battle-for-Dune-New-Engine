namespace Emperor.Sim;

/// <summary>
/// Integer A* on an 8-connected grid. Equal-cost candidates are ordered by cell index, so results do not
/// depend on heap internals and are identical on every machine.
/// </summary>
public sealed class Pathfinder
{
    public const int Straight = 100;
    public const int Diagonal = 141;

    private static readonly (int X, int Y)[] Directions =
        { (0, -1), (1, 0), (0, 1), (-1, 0), (1, -1), (1, 1), (-1, 1), (-1, -1) };

    private readonly GridMap map;
    private readonly int[] cost;
    private readonly int[] parent;
    private readonly int[] visit; // generation stamps, so arrays need no clearing between searches
    private readonly int[] closed;
    private readonly PriorityQueue<int, (int F, int Index)> open = new();
    private int generation;

    public Pathfinder(GridMap map)
    {
        this.map = map;
        cost = new int[map.CellCount];
        parent = new int[map.CellCount];
        visit = new int[map.CellCount];
        closed = new int[map.CellCount];
    }

    /// <summary>Cheapest path to a cell, excluding the start. Empty if already there, null if unreachable.</summary>
    public List<Cell>? FindPath(Cell start, Cell goal, MoveClass m, Func<Cell, bool>? blocked = null) =>
        map.CanPass(goal, m) ? Search(start, c => c == goal, c => Octile(c, goal), m, blocked) : null;

    /// <summary>Cheapest path to the nearest cell (by travel cost) that satisfies the predicate.</summary>
    /// <param name="atLeast">
    /// Optional lower bound on the remaining cost, to search in the right direction. Must never be too high, nor
    /// drop by more than <see cref="Straight"/> from one tile to the next.
    /// </param>
    public List<Cell>? FindNearest(Cell start, Func<Cell, bool> isGoal, MoveClass m, Func<Cell, bool>? blocked = null,
        Func<Cell, int>? atLeast = null) =>
        Search(start, isGoal, atLeast ?? (static _ => 0), m, blocked);

    public static int StepCost(GridMap map, Cell from, Cell to, MoveClass m) =>
        (from.X != to.X && from.Y != to.Y ? Diagonal : Straight) * TerrainRules.Cost(map.TerrainAt(to), m) / 100;

    private static int Octile(Cell a, Cell b)
    {
        int dx = Math.Abs(a.X - b.X), dy = Math.Abs(a.Y - b.Y);
        return Straight * Math.Max(dx, dy) + (Diagonal - Straight) * Math.Min(dx, dy);
    }

    private List<Cell>? Search(Cell start, Func<Cell, bool> isGoal, Func<Cell, int> heuristic, MoveClass m, Func<Cell, bool>? blocked)
    {
        if (!map.Contains(start)) return null;
        generation++;
        open.Clear();
        int first = map.Index(start);
        cost[first] = 0;
        parent[first] = -1;
        visit[first] = generation;
        open.Enqueue(first, (heuristic(start), first));

        while (open.TryDequeue(out int index, out _))
        {
            if (closed[index] == generation) continue;
            closed[index] = generation;
            Cell cell = map.CellAt(index);
            if (isGoal(cell)) return Trace(index);

            foreach (var (dx, dy) in Directions)
            {
                var next = new Cell(cell.X + dx, cell.Y + dy);
                if (!map.CanPass(next, m) || blocked?.Invoke(next) == true) continue;
                // No cutting across the corner of an impassable tile.
                if (dx != 0 && dy != 0 &&
                    (!map.CanPass(new Cell(cell.X + dx, cell.Y), m) || !map.CanPass(new Cell(cell.X, cell.Y + dy), m)))
                    continue;

                int n = map.Index(next);
                int g = cost[index] + StepCost(map, cell, next, m);
                if (visit[n] == generation && g >= cost[n]) continue;
                visit[n] = generation;
                cost[n] = g;
                parent[n] = index;
                open.Enqueue(n, (g + heuristic(next), n));
            }
        }
        return null;
    }

    private List<Cell> Trace(int index)
    {
        var path = new List<Cell>();
        for (; parent[index] >= 0; index = parent[index]) path.Add(map.CellAt(index));
        path.Reverse();
        return path;
    }
}
