using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>A rocket, shell or ball of plasma on its way.</summary>
public partial class ShotView : Node3D
{
    private readonly Projectile shot;
    private readonly HeightField heights;
    private readonly Vector3 start;
    private readonly ModelView? model;
    private readonly CpuParticles3D? trail;
    private Vector3 previous, current;
    private double fading;

    /// <param name="start">The muzzle it left.</param>
    public ShotView(Projectile shot, HeightField heights, Vector3 start, ModelLibrary models, ShotArt art)
    {
        (this.shot, this.heights, this.start) = (shot, heights, start);
        previous = current = start;
        if (art.Model != null) AddChild(model = models.Show(art.Model, shot.Owner));
        trail = art.Trail ? models.Effects.Smoke(0.4f, 0.8f) : null;
        if (trail == null) return;
        trail.Preprocess = 0;
        trail.Lifetime = 0.7;
        trail.Amount = 50;
        trail.InitialVelocityMin = trail.InitialVelocityMax = 0;
        AddChild(trail);
    }

    public ShotView() : this(null!, null!, default, null!, null!) { }

    public override void _Ready() => Position = start;

    public bool Finished { get; private set; }
    public Vector3 Current => current;
    public Vector3 Start => start;

    /// <param name="target">Middle of what it was fired at, if that is still there.</param>
    public void Ticked(Vector3? target)
    {
        previous = current;
        float left = new Vector2(shot.Aim.X - shot.Position.X, shot.Aim.Y - shot.Position.Y).Length();
        float done = shot.Travelled / Math.Max(1f, shot.Travelled + left);
        Vector3 end = heights.OnGround(shot.Aim.X / (float)World.CellSize, shot.Aim.Y / (float)World.CellSize);
        end.Y = target?.Y ?? end.Y + 0.4f;
        current = start.Lerp(end, done);
        if (shot.Weapon.Arcs) current.Y += start.DistanceTo(end) * done * (1 - done);
    }

    /// <summary>It has arrived: the smoke stays for a moment.</summary>
    public void Finish()
    {
        Finished = true;
        if (model != null) model.Visible = false;
        if (trail != null) trail.Emitting = false;
        fading = trail?.Lifetime ?? 0;
    }

    public void Draw(float alpha, double delta)
    {
        if (trail != null) trail.SpeedScale = EntityView.Pace;
        if (Finished)
        {
            if ((fading -= delta) <= 0) QueueFree();
            return;
        }
        Position = previous.Lerp(current, alpha);
        Vector3 way = current - previous;
        if (way.LengthSquared() > 1e-6f) LookAt(GlobalPosition + way, Math.Abs(way.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
        model?.Advance(delta);
    }
}

/// <summary>A muzzle flash, hit or explosion: plays the original model once and disappears.</summary>
public partial class FlashView : Node3D
{
    private readonly ModelView model;
    private readonly double pace;

    public FlashView(ModelView model, double pace)
    {
        this.pace = pace;
        this.model = model;
        model.Play("Stationary", once: true, restart: true);
        AddChild(model);
        model.RunFilms();
    }

    public FlashView() : this(new ModelView(), 1) { }

    public override void _Process(double delta)
    {
        model.Advance(delta * EntityView.Pace * pace);
        model.RunFilms();
        if (model.Finished) QueueFree();
    }
}
