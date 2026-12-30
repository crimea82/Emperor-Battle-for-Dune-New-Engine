using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>What a mission's script shows: messages, a clock, and a small second view of some other place.</summary>
public partial class MissionPanel : Control
{
    private const int Most = 3; // messages at a time
    private readonly VBoxContainer messages = new();
    private readonly Label clock = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Queue<(Label Label, double Until, bool Spoken)> shown = new();
    private readonly SubViewportContainer frame = new() { Stretch = true, Position = new Vector2(10, 318), Size = new Vector2(240, 170), Visible = false };
    private readonly SubViewport second = new() { RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible };
    private readonly Camera3D eye = new() { Fov = 45f, Far = 400f };
    private double now;

    public Main? Game { get; set; }
    public IReadOnlyList<string> Messages => shown.Select(m => m.Label.Text).ToList();
    /// <summary>Those that are written on the screen: all, or without subtitles only what nobody says.</summary>
    public IReadOnlyList<string> Written => shown.Where(m => m.Label.Visible).Select(m => m.Label.Text).ToList();
    public string Clock => clock.Visible ? clock.Text : "";
    public bool ShowsInset => frame.Visible;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        messages.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, 150);
        messages.GrowHorizontal = GrowDirection.Both;
        clock.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, 34);
        clock.GrowHorizontal = GrowDirection.Both;
        clock.AddThemeFontSizeOverride("font_size", 30);
        clock.AddThemeColorOverride("font_outline_color", Colors.Black);
        clock.AddThemeConstantOverride("outline_size", 6);
        clock.Visible = false;
        second.AddChild(eye);
        frame.AddChild(second);
        foreach (Control c in new Control[] { messages, clock, frame }) AddChild(c);
        Ignore(this);

        static void Ignore(Control control)
        {
            control.MouseFilter = MouseFilterEnum.Ignore;
            foreach (Control child in control.GetChildren().OfType<Control>()) Ignore(child);
        }
    }

    public void Clear()
    {
        while (shown.TryDequeue(out var old)) old.Label.QueueFree();
        clock.Visible = frame.Visible = false;
    }

    /// <param name="spoken">Seconds until it has been said, if somebody does.</param>
    public void Say(string text, double spoken = 0)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(560, 0), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0.08f, 0.06f, 0.05f, 0.78f), ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 6, ContentMarginBottom = 6 });
        messages.AddChild(label);
        shown.Enqueue((label, now + Math.Max(5 + text.Length / 14.0, spoken + 1), spoken > 0)); // time to read it
        label.Visible = IsWritten(spoken > 0);
        while (shown.Count > Most) shown.Dequeue().Label.QueueFree();
    }

    private bool IsWritten(bool spoken) => !spoken || Game is not { Screen.Subtitles: false, Sounds.EffectsOn: true };

    /// <summary>Nobody will say the messages that are here now, so they are written.</summary>
    public void Write()
    {
        for (int i = shown.Count; i > 0; i--) shown.Enqueue(shown.Dequeue() with { Spoken = false });
    }

    public void SetClock(int? seconds)
    {
        clock.Visible = seconds != null;
        if (seconds is { } s) clock.Text = $"{Math.Max(0, s) / 60}:{Math.Max(0, s) % 60:00}";
    }

    public void LookAt(Vector3? at)
    {
        frame.Visible = at != null;
        if (at is not { } place) return;
        eye.Position = place + new Vector3(0, 11, 8);
        eye.LookAt(place, Vector3.Up);
    }

    public override void _Process(double delta)
    {
        if (Game is { InMenu: false, Paused: false }) now += delta;
        while (shown.TryPeek(out var first) && first.Until < now) shown.Dequeue().Label.QueueFree();
        foreach (var (label, _, spoken) in shown) label.Visible = IsWritten(spoken);
    }

    public override void _Draw()
    {
        if (frame.Visible) DrawRect(new Rect2(frame.Position, frame.Size).Grow(2), new Color(0.1f, 0.08f, 0.05f), false, 3);
    }
}
