namespace Emperor.Sim;

/// <summary>Looks for good places for buildings. Used by the computer and for starting bases.</summary>
public static class Placement
{
    /// <summary>The spot closest to a tile with a free strip of the given width all around, so that units can get through.</summary>
    public static Cell? Find(World world, BuildingType type, Cell near, int gap, int radius, Func<Cell, bool>? allowed = null, int ignore = 0)
    {
        var padded = new BuildingType(type.Name, type.Width + 2 * gap, type.Height + 2 * gap);
        foreach (Cell c in Around(new Cell(near.X - type.Width / 2, near.Y - type.Height / 2), radius))
            if (world.CanPlace(type, c, ignore) && world.CanPlace(padded, new Cell(c.X - gap, c.Y - gap), ignore) && (allowed == null || allowed(c))) return c;
        return null;
    }

    /// <summary>Tiles in growing rings; they may be off the map.</summary>
    public static IEnumerable<Cell> Around(Cell centre, int radius)
    {
        for (int r = 0; r <= radius; r++)
            for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) == r) yield return new Cell(centre.X + x, centre.Y + y);
    }
}
