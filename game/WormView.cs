using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>A sandworm: nothing at first but the lightning that announces it, then the original's animated model.</summary>
public partial class WormView : Node3D
{
    private readonly HeightField heights;
    private readonly ModelView? model;
    private Vector3 previous, current;
    private WormPhase shown = WormPhase.Sign;
    private bool surfacing;
    private int bites;

    public Worm Worm { get; }
    public ModelView? Model => model;
    public Vector3 Middle => Position + Vector3.Up * 0.6f;
    /// <summary>The model is on show, not just the sign.</summary>
    public bool IsUp => model?.Visible == true;
    /// <summary>Bites it was seen taking.</summary>
    public int Bites => bites;

    public static string TypeOf(WormKind kind) => kind switch { WormKind.Surface => "SurfaceWorm", WormKind.Small => "SmallWorm", _ => "BigWorm" };

    public WormView(Worm worm, HeightField heights, ModelLibrary? models)
    {
        (Worm, this.heights) = (worm, heights);
        if (models?.For(TypeOf(worm.Kind), 0) is { } data)
        {
            model = models.Show(data, 0);
            model.Visible = false;
            AddChild(model);
        }
        previous = current = Place();
    }

    public WormView() : this(new Worm { Id = 0, Kind = WormKind.Surface }, new HeightField(1, 1), null) { }

    public override void _Ready() => Position = current;

    private Vector3 Place() => heights.OnGround(Worm.Position.X / (float)World.CellSize, Worm.Position.Y / (float)World.CellSize);

    public void Bite() => bites++;

    public void Ticked()
    {
        previous = current;
        current = Place();
    }

    public void Draw(float alpha, double delta)
    {
        Position = previous.Lerp(current, alpha);
        Vector3 way = current - previous;
        if (way.LengthSquared() > 1e-6f)
            Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, Mathf.Atan2(-way.X, -way.Z), 1f - Mathf.Exp(-8f * (float)delta)), 0);
        if (model == null || Worm.Phase == WormPhase.Sign) return;
        if (shown != Worm.Phase)
        {
            shown = Worm.Phase;
            model.Visible = true;
            surfacing = Worm.Kind == WormKind.Surface && shown == WormPhase.Up;
            // The two kinds that stay in one place have everything from the first tremor to the last in one animation.
            model.Play(Worm.Kind != WormKind.Surface ? "Stationary" : surfacing ? "Move Start" : "Move Stop", once: true, restart: true);
            model.Advance(Worm.PhaseTicks / ModelView.FrameRate); // more than none only in a loaded game
        }
        else if (surfacing && model.Finished)
        {
            surfacing = false;
            model.Play("Move");
        }
        model.Advance(delta);
    }
}
