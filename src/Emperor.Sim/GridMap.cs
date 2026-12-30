namespace Emperor.Sim;

public readonly record struct Cell(int X, int Y);

public sealed class GridMap
{
    private readonly Terrain[] terrain;
    private readonly int[] spice;
    private readonly int[] building; // id of the building whose footprint covers the tile, 0 = none
    private readonly bool[] solid;   // footprints can include open ground such as aprons and docks

    public int Width { get; }
    public int Height { get; }
    public int CellCount => terrain.Length;

    public GridMap(int width, int height, ReadOnlySpan<Terrain> terrain, ReadOnlySpan<int> spice)
    {
        if (width <= 0 || height <= 0 || terrain.Length != width * height || spice.Length != width * height)
            throw new ArgumentException("Terrain and spice must both hold width * height tiles.");
        foreach (int s in spice)
            if (s < 0) throw new ArgumentException("Spice cannot be negative.");
        Width = width;
        Height = height;
        this.terrain = terrain.ToArray();
        this.spice = spice.ToArray();
        building = new int[terrain.Length];
        solid = new bool[terrain.Length];
    }

    /// <summary>The same ground and spice without the buildings.</summary>
    public GridMap Copy() => new(Width, Height, terrain, spice);

    public bool Contains(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < Width && c.Y < Height;
    public int Index(Cell c) => c.Y * Width + c.X;
    public Cell CellAt(int index) => new(index % Width, index / Width);

    public Terrain TerrainAt(Cell c) => terrain[Index(c)];
    public int SpiceAt(Cell c) => spice[Index(c)];
    public int BuildingAt(Cell c) => building[Index(c)];

    public bool IsBuildable(Cell c) => Contains(c) && BuildingAt(c) == 0 && TerrainRules.IsBuildable(TerrainAt(c));

    public bool CanPass(Cell c, MoveClass m) =>
        Contains(c) && TerrainRules.CanPass(TerrainAt(c), m) && (m.Flies || !solid[Index(c)]);

    internal Terrain TerrainOf(int index) => terrain[index];
    internal bool CanPassAt(int index, MoveClass m) => TerrainRules.CanPass(terrain[index], m) && (m.Flies || !solid[index]);

    public long TotalSpice()
    {
        long total = 0;
        foreach (int s in spice) total += s;
        return total;
    }

    internal int TakeSpice(Cell c, int amount)
    {
        int taken = Math.Min(amount, spice[Index(c)]);
        spice[Index(c)] -= taken;
        return taken;
    }

    /// <summary>Changes whenever a building comes or goes.</summary>
    internal int Version { get; private set; }

    internal void SetBuilding(Cell c, int id, bool blocks)
    {
        Version++;
        building[Index(c)] = id;
        solid[Index(c)] = blocks;
    }
}
