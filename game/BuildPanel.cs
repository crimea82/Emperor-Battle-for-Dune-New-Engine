using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>Buttons for what the selected building can make. Left click orders or places, right click cancels.</summary>
public partial class BuildPanel : PanelContainer
{
    private readonly VBoxContainer list = new();
    private readonly Label title = new();
    private readonly List<(Button Button, ProgressBar Bar)> rows = new();
    private int shown;

    public Main? Game { get; set; }
    public IReadOnlyList<Button> Buttons => rows.Select(r => r.Button).ToList();

    public override void _Ready()
    {
        list.AddThemeConstantOverride("separation", 6);
        list.AddChild(title);
        AddChild(list);
        CustomMinimumSize = new Vector2(210, 0);
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight, LayoutPresetMode.Minsize, 10);
        GrowHorizontal = GrowDirection.Begin;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        Building? building = Game?.SelectedBuilding;
        Visible = building is { PackingLeft: 0, SellingLeft: 0, Type.ItemCount: > 0 };
        if (building == null || !Visible)
        {
            shown = 0;
            return;
        }
        if (shown != building.Id) Rebuild(building);

        title.Text = $"{building.Type.Name}   {building.Queue.Count}/{World.MaxQueue}";
        for (int i = 0; i < rows.Count; i++)
        {
            int count = building.Queue.Count(item => item == i);
            bool active = building.Queue.Count > 0 && building.Queue[0] == i;
            var (name, cost, ticks) = building.Type.Item(i);
            string note = active && building.Ready != null ? "   PLACE IT" : count > 0 ? $"   x{count}" : "";
            if (building.Type.Builds is { } builds && !Game!.World.HasRequirement(building.Owner, builds[i]))
                note = "   needs " + builds[i].Requires![0];
            rows[i].Button.Disabled = note.StartsWith("   needs") && count == 0;
            rows[i].Button.Text = $"{i + 1}. {name}  {cost}{note}";
            rows[i].Bar.Value = active ? 100.0 * building.Progress / ticks : 0;
        }
    }

    private void Rebuild(Building building)
    {
        foreach (var (button, bar) in rows)
        {
            list.RemoveChild(button); // freed only later, but must not count towards the size now
            list.RemoveChild(bar);
            button.QueueFree();
            bar.QueueFree();
        }
        rows.Clear();
        shown = building.Id;
        for (int i = 0; i < building.Type.ItemCount; i++)
        {
            int item = i;
            // No keyboard focus: Space must keep pausing the game instead of pressing the last button.
            var button = new Button { FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 34) };
            button.Pressed += () => Game!.Train(item);
            button.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) Game!.CancelTrain(item);
            };
            var bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore };
            list.AddChild(button);
            list.AddChild(bar);
            rows.Add((button, bar));
        }
        Size = Vector2.Zero; // shrink back to fit after showing a longer list
    }
}
