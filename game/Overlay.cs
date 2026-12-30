using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>2D layer on top of the scene: health bars, shots, selection box and text.</summary>
public partial class Overlay : Control
{
    private const double ShotSeconds = 0.12;
    private const float DeviationShown = 500; // ticks for a full bar; what the original rules give

    private readonly Label status = new() { Position = new Vector2(12, 8) };
    private readonly Label help = new();
    private readonly Label banner = new();
    private readonly Label hint = new();
    public string Hint => hint.Visible ? hint.Text : "";
    private readonly List<(Vector3 From, Vector3 To, double Until)> shots = new();
    private double now;

    public Main? Game { get; set; }
    public Rect2? SelectionBox { get; set; }
    public string Banner { get => banner.Text; set => banner.Text = value; }
    public Rect2 HelpArea => help.GetGlobalRect();
    public bool HelpShown => help.Visible;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        foreach (Label label in new[] { status, help, banner, hint })
        {
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", 5);
            label.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(label);
        }
        help.Text = "Left: select (drag for a group, Shift adds)   Right: move / attack / harvest   H: harvest   X: stop   B: construction yard\n" +
                    "Building: 1-9 build, U upgrade, right click sets rally point   T: repair buildings   V: sell buildings\n" +
                    "F: deploy, set up a gun, dive or blow up, see the text above   Yard: right click moves it\n" +
                    "Advanced carryall: right click a unit, then where to set it down   Repair vehicle: right click a vehicle\n" +
                    "WASD, arrows or edge: pan   Wheel: zoom   Q/E or middle drag: turn   Space: pause   +/-: speed   M: music   N: sound   J: last attack\n" +
                    "F5: quick save   F9: quick load   R: restart   Esc: menu   F11: full screen   F1: hide or show this   F2: subtitles";
        help.AddThemeFontSizeOverride("font_size", 13);
        help.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, 10);
        help.GrowVertical = GrowDirection.Begin;
        banner.AddThemeFontSizeOverride("font_size", 48);
        banner.HorizontalAlignment = HorizontalAlignment.Center;
        banner.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, 90);
        banner.GrowHorizontal = GrowDirection.Both;
    }

    public void AddShot(Vector3 from, Vector3 to) => shots.Add((from, to, now + ShotSeconds));

    public override void _Process(double delta)
    {
        now += delta;
        shots.RemoveAll(s => s.Until < now);
        if (Game != null) {
            status.Text = Game.StatusText();
            help.Visible = Game.Screen.ShowsHelp;
            hint.Visible = Game.ToolHint() != null;
            if (Game.ToolHint() is { } tool) (hint.Position, hint.Text) = (tool.At + new Vector2(18, 6), tool.Text);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Game == null) return;
        Camera3D camera = Game.Camera;
        foreach (var (from, to, _) in shots)
            if (!camera.IsPositionBehind(from) && !camera.IsPositionBehind(to))
                DrawLine(camera.UnprojectPosition(from), camera.UnprojectPosition(to), new Color(1f, 0.9f, 0.4f), 2f, true);

        var patients = Game.World.Units.Where(u => u.Patient != 0 && Game.World.Units.Any(t => World.IsMending(u, t))).Select(u => u.Patient).ToHashSet();
        foreach (EntityView view in Game.Views)
        {
            if (!view.Visible || view.Dimmed) continue; // nobody knows how a building out of sight is doing
            bool selected = Game.IsSelected(view.Entity.Id);
            int max = view.Entity is Unit u ? u.Type.MaxHealth : ((Building)view.Entity).Type.MaxHealth;
            Vector3 at = view.Position + Vector3.Up * (view.Top + 0.25f);
            if (view.Entity is Unit { Level: > 0 } hero && !camera.IsPositionBehind(at) && Game.Models?.Chevrons(hero.Level) is { } chevrons)
                DrawTextureRect(chevrons, new Rect2(camera.UnprojectPosition(at) + new Vector2(-37, -10), new Vector2(18, 18)), false);
            if ((!selected && view.Entity.Health == max && !(view.Entity is Unit h && (h.Shield < h.Type.MaxShield || h.IsDeviated || (h.IsDugIn && h.Type.DigsInOn != null) || h.MeltdownLeft > 0))) || camera.IsPositionBehind(at)) continue;
            float part = view.Entity.Health / (float)max, width = view.Entity is Building ? 70 : 34;
            Vector2 corner = camera.UnprojectPosition(at) - new Vector2(width / 2, 0);
            DrawRect(new Rect2(corner - Vector2.One, new Vector2(width + 2, 6)), selected ? Colors.White : Colors.Black);
            DrawRect(new Rect2(corner, new Vector2(width, 4)), new Color(0.15f, 0.15f, 0.15f));
            DrawRect(new Rect2(corner, new Vector2(width * part, 4)), part > 0.5f ? Colors.LimeGreen : part > 0.25f ? Colors.Orange : Colors.Red);
            if (view.Entity is Unit { Type.MaxShield: > 0 } s)
            {
                DrawRect(new Rect2(corner - new Vector2(1, 6), new Vector2(width + 2, 5)), selected ? Colors.White : Colors.Black);
                DrawRect(new Rect2(corner - new Vector2(0, 5), new Vector2(width, 3)), new Color(0.15f, 0.15f, 0.15f));
                DrawRect(new Rect2(corner - new Vector2(0, 5), new Vector2(width * s.Shield / s.Type.MaxShield, 3)), new Color(0.35f, 0.75f, 1f));
            }
            if (view.Entity is Unit { IsDeviated: true } lent)
            {
                float left = Math.Clamp((lent.DeviatedUntil - Game.World.Tick) / DeviationShown, 0, 1);
                DrawRect(new Rect2(corner + new Vector2(-1, 5), new Vector2(width + 2, 5)), Colors.Black);
                DrawRect(new Rect2(corner + new Vector2(0, 6), new Vector2(width * left, 3)), new Color(0.85f, 0.4f, 1f));
            }
            if (view.Entity is Unit { MeltdownLeft: > 0 and var fuse })
            {
                DrawRect(new Rect2(corner + new Vector2(-1, 5), new Vector2(width + 2, 5)), Colors.Black);
                DrawRect(new Rect2(corner + new Vector2(0, 6), new Vector2(width * fuse / World.MeltdownTicks, 3)), now % 0.4 < 0.2 ? Colors.Red : Colors.Yellow);
            }
            if (view.Entity is Unit man && Game.World.IsPinned(man)) // an arrow pointing down
            {
                Vector2 tip = corner + new Vector2(width + 8, 8);
                DrawColoredPolygon([tip, tip + new Vector2(-5, -8), tip + new Vector2(5, -8)], Colors.Gold);
            }
            if (view.Entity is Building { Repairing: true } || patients.Contains(view.Entity.Id)) // a green cross that blinks
            {
                Vector2 middle = corner + new Vector2(width + 14, 2);
                Color green = now % 1.0 < 0.6 ? Colors.LimeGreen : Colors.DarkGreen;
                DrawRect(new Rect2(middle - new Vector2(7, 2.5f), new Vector2(14, 5)), green);
                DrawRect(new Rect2(middle - new Vector2(2.5f, 7), new Vector2(5, 14)), green);
            }
        }

        if (Game.SelectedBuilding is { Rally: { } rally } home)
        {
            Vector3 start = EntityView.PositionOf(home, Game.Heights), end = Game.Heights.OnGround(rally.X + 0.5f, rally.Y + 0.5f);
            if (!camera.IsPositionBehind(start) && !camera.IsPositionBehind(end))
            {
                DrawDashedLine(camera.UnprojectPosition(start), camera.UnprojectPosition(end), new Color(0.5f, 1f, 0.4f, 0.8f), 2f, 8f);
                DrawCircle(camera.UnprojectPosition(end), 6f, new Color(0.5f, 1f, 0.4f));
            }
        }

        if (SelectionBox is { } box)
        {
            DrawRect(box, new Color(0.5f, 1f, 0.4f, 0.12f));
            DrawRect(box, new Color(0.5f, 1f, 0.4f), false, 1.5f);
        }
    }
}
