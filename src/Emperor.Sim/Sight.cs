namespace Emperor.Sim;

/// <summary>What a player gets to see of the map.</summary>
public enum Sight : byte
{
    /// <summary>Everything, always.</summary>
    All,
    /// <summary>Dark until somebody has been there, then in view for good.</summary>
    Explored,
    /// <summary>Only what is around the player's own units and buildings.</summary>
    Fog,
}

/// <summary>
/// Units and buildings see the tiles in a circle around them, as far as no hill is in the way. Those higher up see further, and aircraft see over everything. Units out of sight cannot be aimed at.
/// Buildings do not move, so a player who has seen one knows where it is from then on.
/// </summary>
public sealed partial class World
{
    public const int SightInterval = 5; // ticks between updates; our own choice

    private sealed class Vision(Sight mode, int allFrom, int cells)
    {
        public readonly Sight Mode = mode;
        public readonly int AllFrom = allFrom;
        public readonly bool[] Explored = new bool[cells], Visible = new bool[cells];
        /// <summary>Where aircraft are seen: no hill hides them.</summary>
        public readonly bool[] Sky = new bool[cells];
    }

    private readonly SortedDictionary<int, Vision> visions = new(); // players who are not in here see everything

    /// <param name="allFrom">The tick from which this player sees everything after all.</param>
    public void SetSight(Player player, Sight mode, int allFrom = int.MaxValue)
    {
        visions.Remove(player.Id);
        if (mode != Sight.All) visions[player.Id] = new Vision(mode, allFrom, Map.CellCount);
        LookAround();
    }

    private Vision? Limits(int player) => visions.TryGetValue(player, out Vision? v) && Tick < v.AllFrom ? v : null;

    /// <summary>Whether a player sees what happens on this tile now.</summary>
    public bool IsVisible(int player, Cell c) => Limits(player) is not { } v || (Map.Contains(c) && v.Visible[Map.Index(c)]);
    public bool IsExplored(int player, Cell c) => Limits(player) is not { } v || (Map.Contains(c) && v.Explored[Map.Index(c)]);

    /// <summary>Whether a player knows that this is there: what can be seen, and buildings that once were.</summary>
    public bool Knows(int player, Entity e) => (e is Building b && b.SeenBy.Contains(player)) || CanSee(player, e);

    private bool IsInView(int player, Entity e) => Limits(player) is not { } v || (e switch
    {
        Unit u => (u.Type.MoveClass.Flies ? v.Sky : v.Visible)[Map.Index(u.Cell)],
        Worm w => v.Visible[Map.Index(w.Cell)],
        Building b => Footprint(b.Type, b.Origin).Any(c => v.Visible[Map.Index(c)]),
        _ => true,
    });

    private void LookAround()
    {
        foreach (var (player, v) in visions)
        {
            if (v.Mode == Sight.Fog)
            {
                Array.Clear(v.Visible);
                Array.Clear(v.Sky);
            }
            foreach (Unit u in units)
                if (SharesSight(u.Owner, player)) Reveal(v, u.Cell, u.Type.SightRange, u.Type.MoveClass.Flies ? null : EyeHeight);
            foreach (Building b in buildings)
                if (SharesSight(b.Owner, player)) Reveal(v, new Cell(b.Origin.X + b.Type.Width / 2, b.Origin.Y + b.Type.Height / 2), b.Type.SightRange, BuildingEyeHeight);
            if (player == 0)
            {
                shownPlaces.RemoveAll(p => p.Until <= Tick);
                foreach (var (at, radius, _) in shownPlaces) Reveal(v, at, radius, null);
            }
            foreach (Building b in buildings)
                if (b.Owner != player && !b.SeenBy.Contains(player) && Footprint(b.Type, b.Origin).Any(c => v.Visible[Map.Index(c)])) b.SeenBy.Add(player);
        }
    }

    // Our own choices. Dunes do not hide anybody, but a plateau, which is two tiles high, does.
    private const int EyeHeight = CellSize, BuildingEyeHeight = 2 * CellSize;
    private const int MostViews = 4000;
    private readonly Dictionary<(Cell, int, int), int[]> views = new(); // worked out once per place, as hills do not move; not part of the state

    /// <param name="eye">Height above the ground, or null for somebody in the air.</param>
    private void Reveal(Vision v, Cell centre, int range, int? eye)
    {
        if (eye != null) range += Map.LevelAt(centre) * Ground.HeightRange / CellSize;
        if (eye is { } height && !Map.IsFlat)
        {
            foreach (int i in ViewFrom(centre, range, height)) v.Visible[i] = v.Explored[i] = true;
            Circle(centre, range, (start, length) => Array.Fill(v.Sky, true, start, length));
        }
        else Circle(centre, range, (start, length) =>
        {
            Array.Fill(v.Visible, true, start, length);
            Array.Fill(v.Explored, true, start, length);
            Array.Fill(v.Sky, true, start, length);
        });
    }

    private void Circle(Cell centre, int range, Action<int, int> row)
    {
        for (int y = Math.Max(0, centre.Y - range); y <= Math.Min(Map.Height - 1, centre.Y + range); y++)
        {
            int dy = y - centre.Y, half = (int)Root(range * range + range - dy * dy); // a little more than the radius looks rounder
            int from = Math.Max(0, centre.X - half), to = Math.Min(Map.Width - 1, centre.X + half);
            row(Map.Index(new Cell(from, y)), to - from + 1);
        }
    }

    private int[] ViewFrom(Cell centre, int range, int eye)
    {
        if (views.TryGetValue((centre, range, eye), out int[]? known)) return known;
        if (views.Count >= MostViews) views.Clear();
        var seen = new List<int>();
        Circle(centre, range, (start, length) =>
        {
            for (int i = start; i < start + length; i++)
                if (HasView(centre, Map.CellAt(i), eye)) seen.Add(i);
        });
        return views[(centre, range, eye)] = seen.ToArray();
    }

    /// <summary>Whether no ground in between rises above the line from one's eyes to the top of somebody standing there.</summary>
    private bool HasView(Cell from, Cell to, int eye)
    {
        int dx = to.X - from.X, dy = to.Y - from.Y, steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        long begin = Map.GroundAt(from) + eye, end = Map.GroundAt(to) + EyeHeight;
        for (int i = 1; i < steps; i++)
        {
            var between = new Cell(from.X + Nearest(dx * i, steps), from.Y + Nearest(dy * i, steps));
            if (Map.GroundAt(between) * (long)steps > begin * (steps - i) + end * i) return false;
        }
        return true;

        static int Nearest(int n, int of) => (2 * Math.Abs(n) + of) / (2 * of) * Math.Sign(n);
    }
}
