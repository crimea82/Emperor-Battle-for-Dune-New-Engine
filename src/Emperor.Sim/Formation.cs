namespace Emperor.Sim;

public static class Formation
{
    /// <summary>
    /// Gives each unit of a group its own destination: the goal itself, then tiles in growing rings around it.
    /// Units left without a suitable tile get the goal.
    /// </summary>
    public static List<(Unit Unit, Cell Goal)> Spread(GridMap map, IReadOnlyList<Unit> units, Cell goal)
    {
        var result = new List<(Unit, Cell)>();
        var waiting = new List<Unit>(units);
        int maxRadius = Math.Max(map.Width, map.Height);
        for (int r = 0; r <= maxRadius && waiting.Count > 0; r++)
            for (int y = goal.Y - r; y <= goal.Y + r && waiting.Count > 0; y++)
                for (int x = goal.X - r; x <= goal.X + r && waiting.Count > 0; x++)
                {
                    if (Math.Max(Math.Abs(x - goal.X), Math.Abs(y - goal.Y)) != r) continue;
                    var cell = new Cell(x, y);
                    int i = waiting.FindIndex(u => map.CanPass(cell, u.Type.MoveClass));
                    if (i < 0) continue;
                    result.Add((waiting[i], cell));
                    waiting.RemoveAt(i);
                }
        foreach (Unit unit in waiting) result.Add((unit, goal));
        return result;
    }
}
