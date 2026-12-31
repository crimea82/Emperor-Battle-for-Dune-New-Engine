using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>What a left click does: something to an own building, aiming the palace's weapon, or what the selected units can do.</summary>
public enum Tool { None, Repair, Sell, Strike, Ability }

/// <summary>The buttons that switch the mouse to repairing, selling or aiming.</summary>
public partial class ToolBar : HBoxContainer
{
    private readonly Dictionary<Tool, Button> buttons = new();

    public Main? Game { get; set; }
    public Button ButtonFor(Tool tool) => buttons[tool];

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 6);
        foreach (var (tool, text) in new[] { (Tool.Strike, ""), (Tool.Repair, "Repair (T)"), (Tool.Sell, "Sell (V)") })
        {
            var button = new Button { Text = text, ToggleMode = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(100, 34) };
            button.Pressed += () => Game!.Toggle(tool);
            buttons[tool] = button;
            AddChild(button);
        }
        SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, LayoutPresetMode.Minsize, 10);
        GrowHorizontal = GrowDirection.Begin;
        GrowVertical = GrowDirection.Begin;
    }

    public static string NameOf(Superweapon special) => special.Kind switch
    {
        StrikeKind.Missile => "Death Hand",
        StrikeKind.Panic => "Hawk Strike",
        _ => "Chaos Lightning",
    };

    public override void _Process(double delta)
    {
        Visible = Game is { Sidebar.Active: false };
        foreach (var (tool, button) in buttons) button.SetPressedNoSignal(Game?.Tool == tool);
        Button strike = buttons[Tool.Strike];
        bool visible = Game?.Palace != null;
        if (strike.Visible != visible)
        {
            strike.Visible = visible;
            Size = Vector2.Zero;
        }
        if (Game?.Palace is not { Type.Special: { } special } palace) return;
        strike.Text = $"{NameOf(special)} (P) " + (World.IsCharged(palace) ? "READY" : $"{100L * palace.Charge / special.ChargeTicks}%");
        strike.Disabled = !World.IsCharged(palace);
    }
}
