using Godot;

namespace Emperor.Game;

/// <summary>Looks at a point on the ground. Pan: WASD, arrows or screen edge. Zoom: wheel. Turn: Q/E or middle drag.</summary>
public partial class CameraRig : Node3D
{
    private const float MinDistance = 7f, MaxDistance = 90f, EdgePixels = 6f;

    private float distance = 22f;
    private float yaw;
    private bool turning;

    public Camera3D Camera { get; } = new() { Fov = 45f, Far = 400f };
    public Vector2 MapSize { get; set; } = new(1, 1);
    public HeightField Heights { get; set; } = new(1, 1);
    public bool EdgeScroll { get; set; } = true;
    public float Distance { get => distance; set => distance = Mathf.Clamp(value, MinDistance, MaxDistance); }

    private (Vector2 From, Vector2 To, double Seconds, double Passed)? glide;

    /// <summary>Moves there by itself, unless the player goes somewhere else.</summary>
    public void GlideTo(Vector2 goal, double seconds)
    {
        glide = null;
        if (seconds <= 0) LookAtGround(goal.X, goal.Y);
        else glide = (new Vector2(Position.X, Position.Z), goal, seconds, 0);
    }

    /// <summary>What to stay with, until the player goes somewhere else.</summary>
    public Func<Vector3?>? Following { get; set; }

    public override void _Ready()
    {
        AddChild(Camera);
        Apply();
    }

    public void LookAtGround(float x, float z)
    {
        Position = Heights.OnGround(Mathf.Clamp(x, 0, MapSize.X), Mathf.Clamp(z, 0, MapSize.Y));
        Apply();
    }

    public override void _Process(double delta)
    {
        Vector2 pan = Vector2.Zero;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) pan.X--;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) pan.X++;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) pan.Y--;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) pan.Y++;
        if (EdgeScroll && !turning && GetWindow().HasFocus())
        {
            Vector2 mouse = GetViewport().GetMousePosition(), size = GetViewport().GetVisibleRect().Size;
            if (mouse.X >= 0 && mouse.Y >= 0 && mouse.X <= size.X && mouse.Y <= size.Y)
            {
                if (mouse.X < EdgePixels) pan.X--;
                if (mouse.X > size.X - EdgePixels) pan.X++;
                if (mouse.Y < EdgePixels) pan.Y--;
                if (mouse.Y > size.Y - EdgePixels) pan.Y++;
            }
        }
        if (Input.IsKeyPressed(Key.Q)) yaw += 1.8f * (float)delta;
        if (Input.IsKeyPressed(Key.E)) yaw -= 1.8f * (float)delta;

        if (pan != Vector2.Zero) (glide, Following) = (null, null);
        else if (glide is { } g)
        {
            g.Passed = Math.Min(g.Seconds, g.Passed + delta);
            glide = g.Passed < g.Seconds ? g : null;
            Vector2 at = g.From.Lerp(g.To, Mathf.SmoothStep(0f, 1f, (float)(g.Passed / g.Seconds)));
            LookAtGround(at.X, at.Y);
        }
        else if (Following?.Invoke() is { } target) LookAtGround(target.X, target.Z);
        Vector3 move = new Vector3(pan.X, 0, pan.Y).LimitLength(1f).Rotated(Vector3.Up, yaw) * distance * 0.9f * (float)delta;
        LookAtGround(Position.X + move.X, Position.Z + move.Z);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                distance = Math.Max(MinDistance, distance * 0.9f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                distance = Math.Min(MaxDistance, distance / 0.9f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } button:
                turning = button.Pressed;
                break;
            case InputEventMouseMotion motion when turning:
                yaw -= motion.Relative.X * 0.006f;
                break;
        }
    }

    private void Apply()
    {
        Rotation = new Vector3(0, yaw, 0);
        const float pitch = 0.95f; // radians above the horizon
        Camera.Position = new Vector3(0, Mathf.Sin(pitch), Mathf.Cos(pitch)) * distance;
        Camera.Rotation = new Vector3(-pitch, 0, 0);
    }
}
