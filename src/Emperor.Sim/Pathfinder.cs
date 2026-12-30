using System.Runtime.CompilerServices;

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
    private readonly PriorityQueue<int, long> open = new(); // ordered by estimated cost, then index
    private readonly Dictionary<MoveClass, (int Version, int[] Prices)> entrances = new();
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
        map.CanPass(goal, m) && !IsShutIn(goal, start, m, blocked) ? Search(start, c => c == goal, c => Octile(c, goal), m, blocked) : null;

    private const int ShutInTiles = 200;
    private readonly List<int> pocket = new();

    /// <summary>
    /// Whether a goal is taken, or in a small pocket that cannot be left. A search from the other end would only find that out
    /// after looking at the whole map. Steps are possible both ways or not at all, so this changes no result.
    /// </summary>
    private bool IsShutIn(Cell goal, Cell start, MoveClass m, Func<Cell, bool>? blocked)
    {
        if (blocked == null || goal == start) return false;
        if (blocked(goal)) return true;
        generation++;
        pocket.Clear();
        pocket.Add(map.Index(goal));
        visit[pocket[0]] = generation;
        for (int i = 0; i < pocket.Count; i++)
        {
            if (pocket.Count > ShutInTiles) return false;
            Cell cell = map.CellAt(pocket[i]);
            foreach (var (dx, dy) in Directions)
            {
                var next = new Cell(cell.X + dx, cell.Y + dy);
                if (!CanStep(cell, dx, dy, m)) continue;
                if (next == start) return false;
                int n = map.Index(next);
                if (visit[n] == generation || blocked(next)) continue;
                visit[n] = generation;
                pocket.Add(n);
            }
        }
        return true;
    }

    /// <summary>Never across the corner of an impassable tile.</summary>
    private bool CanStep(Cell from, int dx, int dy, MoveClass m) => map.CanPass(new Cell(from.X + dx, from.Y + dy), m) &&
        (dx == 0 || dy == 0 || (map.CanPass(new Cell(from.X + dx, from.Y), m) && map.CanPass(new Cell(from.X, from.Y + dy), m)));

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

    /// <summary>Per tile, what a straight step onto it costs; 0 = impassable. Kept until a building comes or goes.</summary>
    private int[] Entrances(MoveClass m)
    {
        bool known = entrances.TryGetValue(m, out var kept);
        if (known && kept.Version == map.Version) return kept.Prices;
        int[] prices = known ? kept.Prices : new int[map.CellCount];
        for (int i = 0; i < prices.Length; i++) prices[i] = map.CanPassAt(i, m) ? TerrainRules.Cost(map.TerrainOf(i), m) : 0;
        entrances[m] = (map.Version, prices);
        return prices;
    }

    // Optimised from the first call on: the first searches of a game are among the longest.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private List<Cell>? Search(Cell start, Func<Cell, bool> isGoal, Func<Cell, int> heuristic, MoveClass m, Func<Cell, bool>? blocked)
    {
        if (!map.Contains(start)) return null;
        generation++;
        open.Clear();
        int width = map.Width, height = map.Height;
        int[] enter = Entrances(m);
        int first = map.Index(start);
        cost[first] = 0;
        parent[first] = -1;
        visit[first] = generation;
        open.Enqueue(first, Priority(heuristic(start), first));

        while (open.TryDequeue(out int index, out _))
        {
            if (closed[index] == generation) continue;
            closed[index] = generation;
            Cell cell = map.CellAt(index);
            if (isGoal(cell)) return Trace(index);

            foreach (var (dx, dy) in Directions)
            {
                int x = cell.X + dx, y = cell.Y + dy;
                if (x < 0 || y < 0 || x >= width || y >= height) continue;
                int n = index + dy * width + dx, price = enter[n];
                if (price == 0 || closed[n] == generation) continue;
                bool diagonal = dx != 0 && dy != 0;
                if (diagonal && (enter[index + dx] == 0 || enter[index + dy * width] == 0)) continue; // see CanStep
                int g = cost[index] + (diagonal ? Diagonal : Straight) * price / 100;
                if (visit[n] == generation && g >= cost[n]) continue;
                var next = new Cell(x, y);
                if (blocked?.Invoke(next) == true) continue;
                visit[n] = generation;
                cost[n] = g;
                parent[n] = index;
                open.Enqueue(n, Priority(g + heuristic(next), n));
            }
        }
        return null;
    }

    private static long Priority(int estimate, int index) => (long)estimate << 32 | (uint)index;

    private List<Cell> Trace(int index)
    {
        var path = new List<Cell>();
        for (; parent[index] >= 0; index = parent[index]) path.Add(map.CellAt(index));
        path.Reverse();
        return path;
    }
}
