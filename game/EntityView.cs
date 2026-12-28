using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>A placeholder shape for one unit or building. Smooths between ticks but never changes simulation state.</summary>
public partial class EntityView : Node3D
{
    public static readonly Color[] PlayerColours = { new(0.20f, 0.45f, 0.90f), new(0.85f, 0.18f, 0.15f) };

    private readonly MeshInstance3D ring = new();
    private readonly Node3D body = new();
    private MeshInstance3D? cargo;
    private Vector3 previous, current;

    public Entity Entity { get; }
    /// <summary>Height of the health bar and of shots.</summary>
    public float Top { get; private set; }

    public bool Selected { set => ring.Visible = value; }

    public EntityView(Entity entity)
    {
        Entity = entity;
        previous = current = PositionOf(entity);
    }

    public EntityView() : this(new Unit { Id = 0, Owner = 0, Type = Scenario.Tank }) { }

    public static Vector3 PositionOf(Entity entity)
    {
        if (entity is Building b) return new Vector3(b.Origin.X + b.Type.Width / 2f, 0, b.Origin.Y + b.Type.Height / 2f);
        var unit = (Unit)entity;
        var (x, y) = unit.Position;
        return new Vector3(x / (float)World.CellSize, unit.Type.MoveClass == MoveClass.Air ? 2f : 0f, y / (float)World.CellSize);
    }

    public override void _Ready()
    {
        Position = current;
        AddChild(body);
        Color colour = PlayerColours[Entity.Owner % PlayerColours.Length];
        Color dark = colour.Darkened(0.45f), metal = new(0.32f, 0.32f, 0.34f);
        float radius;
        switch (Entity)
        {
            case Building b:
                float w = b.Type.Width, d = b.Type.Height;
                Box(new(w - 0.15f, 0.8f, d - 0.15f), new(0, 0.4f, 0), colour);
                if (b.Type.Dock != null) // refinery: silo
                {
                    Box(new(w * 0.45f, 0.6f, d * 0.6f), new(-w * 0.2f, 1.1f, 0), dark);
                    Part(new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.35f, Height = 1.3f }, new(w * 0.28f, 1.2f, 0), metal);
                }
                else // anything that builds units: a long roof
                    Box(new(w * 0.8f, 0.45f, d * 0.45f), new(0, 1.0f, -d * 0.15f), dark);
                if (b.Type.Exit is { } exit)
                    Box(new(0.75f, 0.6f, 0.1f), new(exit.X + 0.5f - w / 2, 0.3f, d / 2 - 0.05f), metal);
                Top = 2f;
                radius = 0f; // a building is marked by its health bar
                break;
            case Unit { Type.IsHarvester: true }:
                Box(new(0.7f, 0.4f, 1.0f), new(0, 0.3f, 0), colour);
                Box(new(0.6f, 0.25f, 0.3f), new(0, 0.6f, -0.3f), dark);
                Box(new(0.8f, 0.2f, 0.15f), new(0, 0.12f, -0.55f), metal);
                cargo = Box(new(0.55f, 0.3f, 0.5f), new(0, 0.5f, 0.15f), new(0.85f, 0.33f, 0.08f));
                Top = 0.95f;
                radius = 0.65f;
                break;
            case Unit { Type.MoveClass: MoveClass.Infantry }:
                Part(new CapsuleMesh { Radius = 0.13f, Height = 0.55f }, new(0, 0.28f, 0), colour);
                Box(new(0.05f, 0.05f, 0.4f), new(0.13f, 0.33f, -0.12f), metal);
                Top = 0.75f;
                radius = 0.3f;
                break;
            default:
                Box(new(0.6f, 0.25f, 0.85f), new(0, 0.2f, 0), colour);
                Box(new(0.38f, 0.2f, 0.4f), new(0, 0.42f, 0.05f), dark);
                Box(new(0.08f, 0.08f, 0.6f), new(0, 0.44f, -0.4f), metal);
                Top = 0.8f;
                radius = 0.55f;
                break;
        }
        ring.Mesh = new TorusMesh { InnerRadius = Math.Max(0.01f, radius - 0.05f), OuterRadius = radius + 0.02f, Rings = 24, RingSegments = 6 };
        ring.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 1f, 0.4f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        ring.Position = Vector3.Up * 0.05f;
        ring.Visible = false;
        if (radius > 0) AddChild(ring);
    }

    private MeshInstance3D Box(Vector3 size, Vector3 at, Color colour) => Part(new BoxMesh { Size = size }, at, colour);

    private MeshInstance3D Part(PrimitiveMesh mesh, Vector3 at, Color colour)
    {
        mesh.Material = new StandardMaterial3D { AlbedoColor = colour, Roughness = 0.7f };
        var part = new MeshInstance3D { Mesh = mesh, Position = at };
        body.AddChild(part);
        return part;
    }

    /// <summary>Call after every simulation tick.</summary>
    public void Ticked()
    {
        previous = current;
        current = PositionOf(Entity);
    }

    /// <param name="alpha">How far the display is between the last two ticks, 0 to 1.</param>
    /// <param name="lookAt">What the unit is aiming at, if anything.</param>
    public void Draw(float alpha, float delta, Vector3? lookAt)
    {
        Position = previous.Lerp(current, alpha);
        if (Entity is not Unit unit) return;
        Vector3 direction = current - previous;
        if (direction.LengthSquared() < 1e-6f && lookAt is { } target) direction = target - Position;
        direction.Y = 0;
        if (direction.LengthSquared() > 1e-6f)
        {
            float yaw = Mathf.Atan2(-direction.X, -direction.Z);
            body.Rotation = new Vector3(0, Mathf.LerpAngle(body.Rotation.Y, yaw, 1f - Mathf.Exp(-12f * delta)), 0);
        }
        if (cargo != null)
        {
            float full = unit.Cargo / (float)unit.Type.SpiceCapacity;
            cargo.Visible = full > 0;
            cargo.Scale = new Vector3(1, Math.Max(0.05f, full), 1);
        }
    }
}
