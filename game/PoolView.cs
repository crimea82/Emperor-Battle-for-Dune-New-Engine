using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>Something nasty on the ground: the original's picture of it, with flames of ours when it burns.</summary>
public partial class PoolView : Node3D
{
    private const int FadeTicks = 100; // HomingDelay in the original rules, "length of fade animation"
    private const float Above = 0.06f;
    private const int Flames = 7;
    private const double SpreadTime = 0.5;

    private readonly Pool pool = null!;
    private readonly ModelLibrary models = null!;
    private readonly Vector3 place;
    private readonly float radius;
    private readonly StandardMaterial3D? look;
    private bool burning;
    private double age;

    public PoolView(Pool pool, HeightField heights, ModelLibrary models)
    {
        (this.pool, this.models) = (pool, models);
        place = heights.OnGround(pool.Position.X / (float)World.CellSize, pool.Position.Y / (float)World.CellSize) + Vector3.Up * Above;
        radius = pool.Type.Poison.BlastRadius / (float)World.CellSize;
        if (models.Splat(pool.Type.Name) is not { } picture) return;
        look = new StandardMaterial3D
        {
            AlbedoTexture = picture, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.6f,
        };
        AddChild(new MeshInstance3D { Mesh = Patch(heights), MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>Follows the ground, relative to its own place.</summary>
    private ArrayMesh Patch(HeightField heights)
    {
        int cells = Math.Max(4, (int)(radius * 4));
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (int y = 0; y <= cells; y++)
            for (int x = 0; x <= cells; x++)
            {
                var part = new Vector2(x / (float)cells, y / (float)cells);
                float dx = (part.X * 2 - 1) * radius, dz = (part.Y * 2 - 1) * radius;
                surface.SetUV(part);
                surface.SetNormal(Vector3.Up);
                surface.AddVertex(new Vector3(dx, heights.At(place.X + dx, place.Z + dz) + Above - place.Y, dz));
            }
        for (int y = 0; y < cells; y++)
            for (int x = 0; x < cells; x++)
            {
                int a = y * (cells + 1) + x, b = a + cells + 1;
                foreach (int i in new[] { a, a + 1, b, b, a + 1, b + 1 }) surface.AddIndex(i);
            }
        return surface.Commit();
    }

    public PoolView() { }

    public override void _Ready() => Position = place;

    public bool IsShown => look != null;

    public override void _Process(double delta)
    {
        if (pool == null) return;
        age += delta * EntityView.Pace;
        float size = (float)Math.Min(1, 0.3 + age / SpreadTime);
        Scale = new Vector3(size, 1, size);
        if (look != null) look.AlbedoColor = new Color(1, 1, 1, Math.Clamp(pool.TicksLeft / (float)FadeTicks, 0f, 1f));
        if (!pool.IsBurning || burning) return;
        burning = true;
        for (int i = 0; i < Flames; i++)
        {
            CpuParticles3D flame = models.Effects.Flame(0.8f);
            AddChild(flame);
            float angle = i * Mathf.Tau / (Flames - 1);
            if (i > 0) flame.Position = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius * 0.6f;
        }
    }
}
