using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>The merchants' ship: comes down on the starport when an order arrives, and leaves again. How it moves is ours.</summary>
public partial class FrigateView : Node3D
{
    private const float Height = 14, Distance = 12;

    private readonly Trade trade = null!;
    private readonly ModelView? model;
    private float height = Height;
    /// <summary>1 while far away, 0 on the ground.</summary>
    public float Above => height / Height;
    public bool IsShown => model is { Visible: true };

    public FrigateView(Trade trade, ModelLibrary models, int player)
    {
        this.trade = trade;
        if (models.For("Frigate", player, "H0") is not { } data) return;
        model = models.Show(data, player);
        model.Visible = false;
        AddChild(model);
    }

    public FrigateView() { }

    /// <param name="pad">The middle of the place in front of the starport.</param>
    public void Draw(Vector3 pad, float alpha, double delta)
    {
        if (model == null) return;
        float left = trade.Phase switch
        {
            FrigatePhase.Ordered => Math.Clamp((trade.TicksLeft - alpha) / World.FrigateLandingTicks, 0, 1),
            FrigatePhase.Unloading => 0,
            FrigatePhase.Leaving => 1 - Math.Clamp((trade.TicksLeft - alpha) / World.FrigateLandingTicks, 0, 1),
            _ => 1,
        };
        model.Visible = left < 1;
        height = Height * left * left; // slower towards the ground
        Position = pad + new Vector3(0, height, Distance * left * left);
        model.Advance(delta);
    }
}
