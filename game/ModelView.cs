using Emperor.Assets;
using Godot;

namespace Emperor.Game;

/// <summary>An original model in the scene, playing one of its named animations.</summary>
public partial class ModelView : Node3D
{
    private readonly ModelLibrary? library;
    private readonly ModelData? data;
    private readonly int player;
    private readonly List<(Node3D Node, ModelPart Part)> moving = new();
    private readonly List<(string Name, Node3D Node)> points = new();
    /// <summary>Helpers that mark places on the model, such as where it burns.</summary>
    public IReadOnlyList<(string Name, Node3D Node)> Points => points;
    /// <summary>Ends of the first gun's barrels in firing order: ">>n" below "::0". Later guns are "::1" and so on.</summary>
    public IReadOnlyList<Node3D> Muzzles { get; } = [];
    public IReadOnlyList<Node3D> SecondMuzzles { get; } = [];
    public const string ShieldPart = "{SHIELD}";
    private readonly MeshInstance3D? shield;
    public const string LarvaPart = "{LEECH}";
    private readonly List<MeshInstance3D> larva = new();
    public bool LarvaShows => larva.Exists(l => l.Visible);
    /// <summary>Some models have one that sits on them.</summary>
    public void ShowLarva(bool there) => larva.ForEach(l => l.Visible = there);
    public bool ShieldShows => shield?.Visible == true;

    /// <summary>Lights up the bubble around the model, if it has one. 0 = invisible, 1 = as bright as it gets.</summary>
    public void ShowShield(float glow)
    {
        if (shield == null) return;
        shield.Visible = glow > 0.02f;
        // The texture is added to what is behind it, so darker means fainter.
        for (int s = 0; s < shield.Mesh.GetSurfaceCount(); s++)
        {
            if (shield.GetSurfaceOverrideMaterial(s) is not StandardMaterial3D own)
                shield.SetSurfaceOverrideMaterial(s, own = (StandardMaterial3D)shield.Mesh.SurfaceGetMaterial(s).Duplicate());
            own.AlbedoColor = new Color(glow, glow, glow);
        }
    }

    private readonly Node3D?[] turrets = new Node3D?[2];
    private readonly Transform3D[] rests = new Transform3D[2];
    private float turretYaw;
    private int gun;

    /// <summary>Which of the guns turns: the first one, or the one that has to be set up.</summary>
    public bool SecondGun
    {
        set
        {
            if (gun == (value ? 1 : 0)) return;
            if (turrets[gun] is { } before) before.Transform = rests[gun];
            gun = value ? 1 : 0;
            turretYaw = 0;
        }
    }

    /// <summary>Turns the gun's turret away from where the animation has it.</summary>
    public void Turn(float yaw)
    {
        if (turrets[gun] is not { } turret) return;
        turretYaw = yaw;
        turret.Transform = rests[gun] * new Transform3D(new Basis(Vector3.Up, yaw), Vector3.Zero);
    }

    private XbfAnimation range;
    private string? playing;
    private bool once;
    private double time;
    private int shownFrame = -1;

    /// <summary>Frames per second; the original advances one per tick.</summary>
    public const double FrameRate = OriginalRules.TicksPerSecond;

    public ModelView(ModelLibrary library, ModelData data, int player)
    {
        (this.library, this.data, this.player) = (library, data, player);
        var nodes = new List<Node3D>();
        for (int i = 0; i < data.Parts.Count; i++)
        {
            ModelPart part = data.Parts[i];
            Node3D node = part.Drawn ? new MeshInstance3D { Mesh = library.MeshOf(part, data.Model, player, 0) } : new Node3D();
            node.Transform = ModelLibrary.ToGodot(part.Node.TransformAt(0));
            nodes.Add(node);
            if (node is MeshInstance3D bubble && part.Node.Name.Contains(ShieldPart, StringComparison.OrdinalIgnoreCase))
            {
                shield = bubble;
                shield.Visible = false;
                shield.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            else if (node is MeshInstance3D grub && part.Node.Name.Contains(LarvaPart, StringComparison.OrdinalIgnoreCase))
            {
                grub.Visible = false;
                larva.Add(grub);
            }
            if (part.Node.Name.StartsWith('#')) points.Add((part.Node.Name, node));
            (part.Parent < 0 ? this : nodes[part.Parent]).AddChild(node);
            if (part.Node.KeyMatrices.Length > 1 || part.Node.Shapes.Length > 1) moving.Add((node, part));
        }
        var all = Enumerable.Range(0, nodes.Count).Where(i => data.Parts[i].Node.Name.StartsWith(">>")).ToList();
        bool Below(int i, string gun)
        {
            for (int p = data.Parts[i].Parent; p >= 0; p = data.Parts[p].Parent)
                if (data.Parts[p].Node.Name.TrimStart('#').StartsWith(gun)) return true;
            return false;
        }
        List<Node3D> InOrder(IEnumerable<int> ends) => ends.OrderBy(i => int.TryParse(string.Concat(data.Parts[i].Node.Name.Skip(2).TakeWhile(char.IsAsciiDigit)), out int n) ? n : 0).Select(i => nodes[i]).ToList();
        var first = all.Where(i => Below(i, "::0")).ToList();
        Muzzles = InOrder(first.Count > 0 ? first : all);
        SecondMuzzles = InOrder(all.Where(i => Below(i, "::1")));
        for (int g = 0; g < 2; g++)
        {
            int joint = data.Parts.ToList().FindIndex(p => p.Node.Name.TrimStart('#').StartsWith($"::{g}"));
            if (joint >= 0) (turrets[g], rests[g]) = (nodes[joint], nodes[joint].Transform);
        }
        Play("Stationary");
    }

    public ModelView() { }

    public bool Has(string animation) => data!.Model.Animations.ContainsKey(animation);
    public string? Playing => playing;
    public int Frame => shownFrame;
    /// <summary>Frames in the current animation.</summary>
    public int Length => range.End - range.Start + 1;
    public bool Finished => once && time * FrameRate > range.End - range.Start;

    /// <summary>Starts an animation unless it is already running. Falls back to standing still.</summary>
    public void Play(string animation, bool once = false, bool restart = false)
    {
        if (data == null || (playing == animation && !restart)) return;
        playing = animation;
        this.once = once;
        time = 0;
        cued = -1;
        range = data.Model.Animations.TryGetValue(animation, out var ranges) || data.Model.Animations.TryGetValue("Stationary", out ranges) ? ranges[0] : default;
        Show(range.Start);
    }

    public void Advance(double seconds)
    {
        time += seconds;
        int length = range.End - range.Start + 1, frame = (int)(time * FrameRate);
        Cue(frame, length);
        Show(range.Start + (once ? Math.Min(frame, length - 1) : frame % length));
    }

    private List<(MeshInstance3D Shape, int Surface, IReadOnlyList<Material> Frames)>? films;

    /// <summary>For effects: runs the films on their textures once in the course of the animation.</summary>
    public void RunFilms()
    {
        if (films == null)
        {
            films = new();
            foreach (MeshInstance3D shape in FindChildren("*", nameof(MeshInstance3D), owned: false).Cast<MeshInstance3D>())
                for (int s = 0; s < shape.Mesh.GetSurfaceCount(); s++)
                    if (library!.Film(shape.Mesh.SurfaceGetMaterial(s)) is { } frames) films.Add((shape, s, frames));
        }
        double part = Math.Clamp(time * FrameRate / Length, 0, 1);
        foreach (var (shape, surface, frames) in films)
            shape.SetSurfaceOverrideMaterial(surface, frames[Math.Min(frames.Count - 1, (int)(part * frames.Count))]);
    }

    /// <summary>The gun has a sound of its own, so the animation must not add another.</summary>
    public bool QuietFire { get; set; }
    private int cued = -1; // the last frame since the start whose sounds were played

    private void Cue(int frame, int length)
    {
        if (data!.Model.Cues.Count > 0 && library!.Cued is { } play && !(QuietFire && playing!.StartsWith("Fire")) && IsInsideTree())
            foreach (XbfCue cue in data.Model.Cues)
            {
                int at = cue.Frame - range.Start;
                if (at < 0 || at >= length) continue;
                // The latest time that this frame was passed. An animation of one frame is no repetition.
                int last = once || length == 1 ? at : frame - ((frame - at) % length + length) % length;
                if (last > cued && last <= frame) play(GlobalPosition, cue.Sound);
            }
        cued = frame;
    }

    /// <summary>Shows one moment of an animation, 0 = first frame, 1 = last.</summary>
    public void Pose(string animation, float part)
    {
        Play(animation, once: true);
        Show(range.Start + (int)Math.Round(Math.Clamp(part, 0f, 1f) * (range.End - range.Start)));
    }

    private void Show(int frame)
    {
        if (frame == shownFrame) return;
        shownFrame = frame;
        foreach (var (node, part) in moving)
        {
            if (part.Node.KeyMatrices.Length > 1)
            {
                node.Transform = ModelLibrary.ToGodot(part.Node.TransformAt(frame));
                int joint = Array.IndexOf(turrets, node);
                if (joint >= 0) rests[joint] = node.Transform;
            }
            if (node is MeshInstance3D shape && part.Node.ShapeAt(frame) is > -1 and var index) shape.Mesh = library!.MeshOf(part, data!.Model, player, index);
        }
        if (turretYaw != 0) Turn(turretYaw);
    }
}
