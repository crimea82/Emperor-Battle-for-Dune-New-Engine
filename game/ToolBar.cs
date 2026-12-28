using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>What a left click on an own building does.</summary>
public enum Tool { None, Repair, Sell }

/// <summary>The two buttons that switch the mouse to repairing or selling.</summary>
public partial class ToolBar : HBoxContainer
{
    private readonly Dictionary<Tool, Button> buttons = new();

    public Main? Game { get; set; }
    public Button ButtonFor(Tool tool) => buttons[tool];

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 6);
        foreach (var (tool, text) in new[] { (Tool.Repair, "Repair (T)"), (Tool.Sell, "Sell (V)") })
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

    public override void _Process(double delta)
    {
        foreach (var (tool, button) in buttons) button.SetPressedNoSignal(Game?.Tool == tool);
    }
}
