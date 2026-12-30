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
/// Units and buildings see the tiles in a circle around them; hills do not block the view. Units out of sight cannot be aimed at.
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
        Unit u => v.Visible[Map.Index(u.Cell)],
        Worm w => v.Visible[Map.Index(w.Cell)],
        Building b => Footprint(b.Type, b.Origin).Any(c => v.Visible[Map.Index(c)]),
        _ => true,
    });

    private void LookAround()
    {
        foreach (var (player, v) in visions)
        {
            if (v.Mode == Sight.Fog) Array.Clear(v.Visible);
            foreach (Unit u in units)
                if (u.Owner == player) Reveal(v, u.Cell, u.Type.SightRange);
            foreach (Building b in buildings)
                if (b.Owner == player) Reveal(v, new Cell(b.Origin.X + b.Type.Width / 2, b.Origin.Y + b.Type.Height / 2), b.Type.SightRange);
            foreach (Building b in buildings)
                if (b.Owner != player && !b.SeenBy.Contains(player) && Footprint(b.Type, b.Origin).Any(c => v.Visible[Map.Index(c)])) b.SeenBy.Add(player);
        }
    }

    private void Reveal(Vision v, Cell centre, int range)
    {
        for (int y = Math.Max(0, centre.Y - range); y <= Math.Min(Map.Height - 1, centre.Y + range); y++)
        {
            int dy = y - centre.Y, half = (int)Root(range * range + range - dy * dy); // a little more than the radius looks rounder
            int from = Math.Max(0, centre.X - half), to = Math.Min(Map.Width - 1, centre.X + half);
            int start = Map.Index(new Cell(from, y));
            Array.Fill(v.Visible, true, start, to - from + 1);
            Array.Fill(v.Explored, true, start, to - from + 1);
        }
    }
}
