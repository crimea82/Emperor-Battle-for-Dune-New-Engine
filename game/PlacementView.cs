using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>The outline of a building about to be placed: red tiles are in the way, faint ones stay open ground.</summary>
public partial class PlacementView : MeshInstance3D
{
    private readonly ImmediateMesh tiles = new();

    public PlacementView()
    {
        Mesh = tiles;
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
        };
    }

    /// <summary>Red where nothing will be built.</summary>
    public void ShowWall(World world, HeightField heights, int player, BuildingType type, IReadOnlyList<Cell> cells)
    {
        Visible = true;
        tiles.ClearSurfaces();
        tiles.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        foreach (Cell cell in cells) Tile(heights, cell, world.CanPlace(type, cell) && world.IsNearBase(player, type, cell) ? new Color(0.3f, 1f, 0.4f, 0.55f) : new Color(1f, 0.15f, 0.1f, 0.55f));
        tiles.SurfaceEnd();
    }

    /// <summary>All that a superweapon would reach, if it does not miss.</summary>
    public void ShowArea(World world, HeightField heights, Cell centre, int radius)
    {
        Visible = true;
        tiles.ClearSurfaces();
        tiles.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
                if (x * x + y * y <= radius * radius + radius && new Cell(centre.X + x, centre.Y + y) is var cell && world.Map.Contains(cell)) Tile(heights, cell, new Color(1f, 0.35f, 0.1f, 0.35f));
        tiles.SurfaceEnd();
    }

    private void Tile(HeightField heights, Cell cell, Color colour)
    {
        tiles.SurfaceSetColor(colour);
        Vector3 At(float dx, float dz) => heights.OnGround(cell.X + dx, cell.Y + dz) + Vector3.Up * 0.06f;
        const float a = 0.04f, b = 0.96f;
        foreach (Vector3 corner in new[] { At(a, a), At(b, a), At(b, b), At(a, a), At(b, b), At(a, b) }) tiles.SurfaceAddVertex(corner);
    }

    /// <param name="vehicle">Id of the vehicle that would turn into the building; it needs no base nearby.</param>
    public void Show(World world, HeightField heights, int player, BuildingType type, Cell origin, int vehicle = 0)
    {
        Visible = true;
        bool near = vehicle != 0 || world.IsNearBase(player, type, origin);
        tiles.ClearSurfaces();
        tiles.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int y = 0; y < type.Height; y++)
            for (int x = 0; x < type.Width; x++)
            {
                var cell = new Cell(origin.X + x, origin.Y + y);
                bool door = type.Dock == new Cell(x, y) || type.Exit == new Cell(x, y);
                Color colour = !near || !world.IsFree(type, origin, cell, vehicle) ? new Color(1f, 0.15f, 0.1f) : door ? new Color(1f, 0.9f, 0.3f) : new Color(0.3f, 1f, 0.4f);
                colour.A = type.Blocks(x, y) || door ? 0.55f : 0.22f;
                Tile(heights, cell, colour);
            }
        tiles.SurfaceEnd();
    }
}
