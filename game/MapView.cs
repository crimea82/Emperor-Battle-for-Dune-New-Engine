using Emperor.Sim;
using Godot;
using GridMap = Emperor.Sim.GridMap;

namespace Emperor.Game;

/// <summary>Draws the terrain once and the spice whenever it changes. One tile is one world unit.</summary>
public partial class MapView : Node3D
{
    private readonly GridMap map;
    private readonly MultiMesh spice = new();
    private readonly HeightField heights;
    private long shownSpice = -1;
    private int fullTile = 1;

    /// <summary>The original ground, when the map has one.</summary>
    public GroundView? Ground { get; }

    public MapView(GridMap map, HeightField heights, GroundView? ground = null) => (this.map, this.heights, Ground) = (map, heights, ground);

    // Godot needs a parameterless constructor to be able to reload scripts.
    public MapView() : this(new GridMap(1, 1, new Terrain[1], new int[1]), new HeightField(1, 1)) { }

    public static float HeightOf(Terrain t) => t switch
    {
        Terrain.Cliff => 1.2f,
        Terrain.InfantryRock => 0.12f,
        _ => 0f,
    };

    private static Color ColourOf(Terrain t) => t switch
    {
        Terrain.Sand => new Color(0.80f, 0.62f, 0.38f),
        Terrain.Rock => new Color(0.47f, 0.40f, 0.36f),
        Terrain.Cliff => new Color(0.42f, 0.27f, 0.19f),
        Terrain.NonBuildRock => new Color(0.40f, 0.35f, 0.32f),
        Terrain.InfantryRock => new Color(0.55f, 0.44f, 0.34f),
        Terrain.Dustbowl => new Color(0.88f, 0.76f, 0.55f),
        Terrain.Ramp => new Color(0.62f, 0.50f, 0.38f),
        _ => new Color(0.15f, 0.12f, 0.10f),
    };

    public override void _Ready()
    {
        if (Ground != null)
        {
            AddChild(Ground);
            return;
        }
        AddChild(new MeshInstance3D { Mesh = heights.IsFlat ? BuildTerrain() : BuildHills() });

        var crystal = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.42f, Height = 0.35f, RadialSegments = 6, Rings = 1 };
        crystal.Material = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.33f, 0.08f), Roughness = 0.6f };
        spice.TransformFormat = MultiMesh.TransformFormatEnum.Transform3D;
        spice.Mesh = crystal;
        AddChild(new MultiMeshInstance3D { Multimesh = spice });
        Refresh();
    }

    public void Refresh()
    {
        long total = map.TotalSpice();
        if (total == shownSpice) return;
        shownSpice = total;
        if (Ground != null)
        {
            Ground.RefreshSpice();
            return;
        }
        int full = 1;
        for (int i = 0; i < map.CellCount; i++) full = Math.Max(full, map.SpiceAt(map.CellAt(i)));
        fullTile = Math.Max(fullTile, full);
        var transforms = new List<Transform3D>();
        for (int i = 0; i < map.CellCount; i++)
        {
            Cell c = map.CellAt(i);
            int amount = map.SpiceAt(c);
            if (amount == 0) continue;
            float size = 0.35f + 0.65f * Math.Min(1f, amount / (float)fullTile);
            var basis = new Basis(Vector3.Up, i * 0.7f).Scaled(Vector3.One * size);
            transforms.Add(new Transform3D(basis, heights.OnGround(c.X + 0.5f, c.Y + 0.5f) + Vector3.Up * 0.17f * size));
        }
        spice.InstanceCount = transforms.Count;
        for (int i = 0; i < transforms.Count; i++) spice.SetInstanceTransform(i, transforms[i]);
    }

    /// <summary>The real ground shape, coloured by tile type.</summary>
    private ArrayMesh BuildHills()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Normal(int x, int y) => new Vector3(
            heights.Corner(x - 1, y) - heights.Corner(x + 1, y), 2f, heights.Corner(x, y - 1) - heights.Corner(x, y + 1)).Normalized();
        for (int i = 0; i < map.CellCount; i++)
        {
            Cell c = map.CellAt(i);
            tool.SetColor(ColourOf(map.TerrainAt(c)).Darkened((c.X * 7 + c.Y * 13) % 5 * 0.012f));
            foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) }) // clockwise from above
            {
                tool.SetNormal(Normal(c.X + dx, c.Y + dy));
                tool.AddVertex(new Vector3(c.X + dx, heights.Corner(c.X + dx, c.Y + dy), c.Y + dy));
            }
        }
        tool.SetMaterial(GroundMaterial());
        return tool.Commit();
    }

    private static StandardMaterial3D GroundMaterial() => new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1f };

    private ArrayMesh BuildTerrain()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < map.CellCount; i++)
        {
            Cell c = map.CellAt(i);
            Terrain t = map.TerrainAt(c);
            float h = HeightOf(t);
            // Slight variation so that tiles, and movement over them, are visible.
            Color colour = ColourOf(t).Darkened((c.X * 7 + c.Y * 13) % 5 * 0.012f);
            Quad(tool, colour, Vector3.Up, new(c.X, h, c.Y), new(c.X + 1, h, c.Y), new(c.X + 1, h, c.Y + 1), new(c.X, h, c.Y + 1));

            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var n = new Cell(c.X + dx, c.Y + dy);
                float low = map.Contains(n) ? HeightOf(map.TerrainAt(n)) : -1f;
                if (low >= h) continue;
                var normal = new Vector3(dx, 0, dy);
                Vector3 mid = new Vector3(c.X + 0.5f, 0, c.Y + 0.5f) + normal * 0.5f;
                Vector3 side = new Vector3(dy, 0, dx) * 0.5f;
                Quad(tool, colour.Darkened(0.15f), normal,
                    mid - side + Vector3.Up * h, mid + side + Vector3.Up * h, mid + side + Vector3.Up * low, mid - side + Vector3.Up * low);
            }
        }
        tool.SetMaterial(GroundMaterial());
        return tool.Commit();
    }

    private static void Quad(SurfaceTool tool, Color colour, Vector3 normal, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        // Godot's front faces wind clockwise; flip the quad if it would face away from its normal.
        if ((c - a).Cross(b - a).Dot(normal) < 0) (b, d) = (d, b);
        foreach (Vector3 v in new[] { a, b, c, a, c, d })
        {
            tool.SetNormal(normal);
            tool.SetColor(colour);
            tool.AddVertex(v);
        }
    }
}
