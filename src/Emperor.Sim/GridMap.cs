namespace Emperor.Sim;

public readonly record struct Cell(int X, int Y);

public sealed class GridMap
{
    private readonly Terrain[] terrain;
    private readonly int[] spice;
    private readonly int[] building; // id of the building whose footprint covers the tile, 0 = none
    private readonly bool[] solid;   // footprints can include open ground such as aprons and docks

    private readonly int[] ground;   // height, in the same units as positions
    /// <summary>From one plateau to the next, as the original's maps are built.</summary>
    public const int LevelHeight = 2 * World.CellSize;
    /// <summary>The highest level on which anything can stand.</summary>
    public int TopLevel { get; }

    public int Width { get; }
    public int Height { get; }
    public int CellCount => terrain.Length;

    /// <param name="ground">Height of each tile, <see cref="World.CellSize"/> being as high as a tile is wide. Flat when left out.</param>
    public GridMap(int width, int height, ReadOnlySpan<Terrain> terrain, ReadOnlySpan<int> spice, ReadOnlySpan<int> ground = default)
    {
        if (width <= 0 || height <= 0 || terrain.Length != width * height || spice.Length != width * height)
            throw new ArgumentException("Terrain and spice must both hold width * height tiles.");
        if (ground.Length != 0 && ground.Length != terrain.Length) throw new ArgumentException("Heights must cover every tile.");
        foreach (int s in spice)
            if (s < 0) throw new ArgumentException("Spice cannot be negative.");
        Width = width;
        Height = height;
        this.terrain = terrain.ToArray();
        this.spice = spice.ToArray();
        building = new int[terrain.Length];
        solid = new bool[terrain.Length];
        this.ground = ground.Length == 0 ? new int[terrain.Length] : ground.ToArray();
        for (int i = 0; i < terrain.Length; i++)
        {
            IsFlat &= this.ground[i] == this.ground[0];
            if (TerrainRules.CanPass(terrain[i], MoveClass.Infantry)) TopLevel = Math.Max(TopLevel, LevelAt(CellAt(i)));
        }
    }

    /// <summary>The same ground and spice without the buildings.</summary>
    public GridMap Copy() => new(Width, Height, terrain, spice, ground);

    public bool Contains(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < Width && c.Y < Height;
    public int Index(Cell c) => c.Y * Width + c.X;
    public Cell CellAt(int index) => new(index % Width, index / Width);

    public Terrain TerrainAt(Cell c) => terrain[Index(c)];
    public bool IsFlat { get; } = true;
    public int GroundAt(Cell c) => ground[Index(c)];
    /// <summary>0 for the open desert and everything below it, 1 for the first plateau and so on.</summary>
    public int LevelAt(Cell c) => Math.Max(0, (ground[Index(c)] + LevelHeight / 2) / LevelHeight);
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
