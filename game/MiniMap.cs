using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>The whole map in a corner, for whoever has an outpost with power. A click moves the view there, a right click sends the selected units.</summary>
public partial class MiniMap : Control
{
    private const int Longest = 190;      // pixels
    private const double Refresh = 0.25;  // seconds
    private const float AlertSeconds = 6;

    private static readonly Vector2 Corner = new(10, 118); // below the status text

    private Image? picture;
    private ImageTexture? texture;
    private byte[] pixels = [];
    private Color[] ground = [];
    private World? world;
    private double due, now, alertUntil;
    private bool dragging;

    public Main? Game { get; set; }
    /// <summary>Where the last attack on the base was.</summary>
    public Vector2? Alert { get; private set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        ClipContents = true;
    }

    public void ShowAlert(Vector3 at)
    {
        Alert = new Vector2(at.X, at.Z);
        alertUntil = now + AlertSeconds;
    }

    public override void _Process(double delta)
    {
        now += delta;
        bool on = Game is { InMenu: false } && Game.World.HasRadar(Scenario.Human);
        if (on != Visible) Game!.RadarChanged(on);
        Visible = on;
        if (!on) return;
        if (world != Game!.World)
        {
            world = Game.World;
            GridMapReady();
        }
        var shape = new Vector2(world.Map.Width, world.Map.Height);
        (Position, Size) = Game.Sidebar.Active && Game.Sidebar.MapArea(shape) is var ring ? (ring.Position, ring.Size) : (Corner, shape * (Longest / Math.Max(shape.X, shape.Y)));
        if ((due -= delta) <= 0)
        {
            due = Refresh;
            Paint();
        }
        QueueRedraw();
    }

    private void GridMapReady()
    {
        var map = world!.Map;
        ground = Enumerable.Range(0, map.CellCount).Select(i => MapView.ColourOf(map.TerrainAt(new Cell(i % map.Width, i / map.Width)))).ToArray();
        pixels = new byte[map.CellCount * 3];
        picture = null;
        due = 0;
        Alert = null;
    }

    private void Paint()
    {
        var map = world!.Map;
        for (int i = 0; i < ground.Length; i++)
        {
            var c = new Cell(i % map.Width, i / map.Width);
            Color colour = map.SpiceAt(c) > 0 ? new Color(0.95f, 0.45f, 0.1f) : ground[i];
            Dot(i, !world.IsExplored(Scenario.Human, c) ? Colors.Black : world.IsVisible(Scenario.Human, c) ? colour : colour.Darkened(0.4f));
        }
        foreach (Building b in world.Buildings)
            if (world.Knows(Scenario.Human, b))
                for (int y = 0; y < b.Type.Height; y++)
                    for (int x = 0; x < b.Type.Width; x++)
                        if (b.Type.Blocks(x, y)) Dot(map.Index(new Cell(b.Origin.X + x, b.Origin.Y + y)), EntityView.ColourOf(b.Owner));
        foreach (Unit u in world.Units)
            if (world.CanSee(Scenario.Human, u)) Dot(map.Index(u.Cell), EntityView.ColourOf(u.Owner).Lightened(0.35f));
        foreach (Worm w in world.Worms)
            if (world.CanSee(Scenario.Human, w)) Dot(map.Index(w.Cell), Colors.White);
        if (picture == null) texture = ImageTexture.CreateFromImage(picture = Image.CreateFromData(map.Width, map.Height, false, Image.Format.Rgb8, pixels));
        else
        {
            picture.SetData(map.Width, map.Height, false, Image.Format.Rgb8, pixels);
            texture!.Update(picture);
        }

        void Dot(int i, Color c) => (pixels[3 * i], pixels[3 * i + 1], pixels[3 * i + 2]) = ((byte)c.R8, (byte)c.G8, (byte)c.B8);
    }

    /// <summary>What it shows on a tile.</summary>
    public Color ColourAt(Cell c) => picture?.GetPixel(c.X, c.Y) ?? Colors.Black;

    private float PerTile => Size.X / world!.Map.Width;

    public override void _Draw()
    {
        if (texture == null || world == null) return;
        DrawTextureRect(texture, new Rect2(Vector2.Zero, Size), false);
        // What the camera shows, as far as its corners meet the ground.
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        var corners = new[] { Vector2.Zero, new Vector2(screen.X, 0), screen, new Vector2(0, screen.Y) }.Select(Game!.GroundAt).Select(p => p * PerTile).ToArray();
        for (int i = 0; i < 4; i++) DrawLine(corners[i], corners[(i + 1) % 4], Colors.White, 1);
        if (Alert is { } alert && now < alertUntil) DrawArc(alert * PerTile, 5 + 12 * (float)(now % 1), 0, Mathf.Tau, 24, Colors.Red, 2);
        if (!Game.Sidebar.Active) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.1f, 0.08f, 0.05f), false, 2);
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                if (left.Pressed && Game!.Tool == Tool.Strike)
                {
                    Vector2 at = left.Position / PerTile;
                    Game.StrikeAt(new Cell((int)at.X, (int)at.Y));
                    break;
                }
                dragging = left.Pressed;
                if (dragging) Go(left.Position);
                break;
            case InputEventMouseMotion motion when dragging:
                Go(motion.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right:
                Vector2 to = right.Position / PerTile;
                Game!.SendTo(new Cell((int)to.X, (int)to.Y));
                break;
            default: return;
        }
        AcceptEvent();
    }

    private void Go(Vector2 at) => Game!.Rig.LookAtGround(at.X / PerTile, at.Y / PerTile);
}
