using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>The missile of a superweapon on its way: up from the palace and down on the target. The path is ours.</summary>
public partial class StrikeView : Node3D
{
    private const float LeastHeight = 12, MostHeight = 30;

    private readonly Strike strike = null!;
    private readonly ModelView? model;
    private readonly CpuParticles3D? trail;
    private readonly Vector3 from, to;
    private readonly float height;

    public StrikeView(Strike strike, HeightField heights, ModelLibrary models)
    {
        this.strike = strike;
        Vector3 At((int X, int Y) p) => heights.OnGround(p.X / (float)World.CellSize, p.Y / (float)World.CellSize);
        (from, to) = (At(strike.From) + Vector3.Up * 2, At(strike.Aim));
        height = Math.Clamp(from.DistanceTo(to) / 2, LeastHeight, MostHeight);
        if (models.For(strike.Type.Name, strike.Owner) is { } data)
        {
            AddChild(model = models.Show(data, strike.Owner));
            model.Play("Move");
        }
        trail = models.Effects.Smoke(0.8f, 1.2f);
        trail.Lifetime = 1.5;
        trail.Amount = 60;
        trail.InitialVelocityMin = trail.InitialVelocityMax = 0;
        AddChild(trail);
    }

    public StrikeView() { }

    public bool IsShown => model != null;

    private Vector3 PlaceAt(float part) => from.Lerp(to, part * part) + Vector3.Up * height * 4 * part * (1 - part); // slowly at first

    public void Draw(float alpha, double delta)
    {
        float part = Math.Clamp((strike.Ticks - strike.TicksLeft + alpha) / strike.Ticks, 0, 1);
        Position = PlaceAt(part);
        Vector3 way = PlaceAt(Math.Min(1, part + 0.01f)) - PlaceAt(Math.Max(0, part - 0.01f));
        if (way.LengthSquared() > 1e-6f) LookAt(GlobalPosition + way, Math.Abs(way.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
        if (trail != null) trail.SpeedScale = EntityView.Pace;
        model?.Advance(delta);
    }
}
