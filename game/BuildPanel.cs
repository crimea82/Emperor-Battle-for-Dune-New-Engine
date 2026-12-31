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
    private readonly ProgressBar upgradeBar = new() { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore };
    public Button UpgradeButton { get; } = new() { FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 34) };

    public Button SendButton { get; } = new() { FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 34) };

    public Main? Game { get; set; }
    public IReadOnlyList<Button> Buttons => rows.Select(r => r.Button).ToList();

    public override void _Ready()
    {
        list.AddThemeConstantOverride("separation", 6);
        list.AddChild(title);
        UpgradeButton.Pressed += () => Game!.Upgrade(true);
        UpgradeButton.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) Game!.Upgrade(false);
        };
        SendButton.Pressed += () => Game!.SendFrigate();
        list.AddChild(SendButton);
        list.AddChild(UpgradeButton);
        list.AddChild(upgradeBar);
        AddChild(list);
        CustomMinimumSize = new Vector2(210, 0);
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight, LayoutPresetMode.Minsize, 10);
        GrowHorizontal = GrowDirection.Begin;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        Building? building = Game?.SelectedBuilding;
        Visible = !Game!.Sidebar.Active && building is { PackingLeft: 0, SellingLeft: 0 } && ItemsOf(building) > 0;
        if (building == null || !Visible)
        {
            shown = 0;
            return;
        }
        if (shown != building.Id) Rebuild(building);

        SendButton.Visible = building.Type.Sells != null;
        if (Game!.World.TradeOf(building.Owner) is { } trade && building.Type.Sells != null)
        {
            ShowGoods(building, trade);
            return;
        }
        title.Text = $"{building.Type.Name}   {building.Queue.Count}/{World.MaxQueue}" + (building.Upgraded ? "   upgraded" : "");
        World world = Game!.World;
        UpgradeButton.Visible = upgradeBar.Visible = world.CanUpgrade(building);
        UpgradeButton.Text = $"U. Upgrade  {building.Type.UpgradeCost}" + (building.Upgrading ? "   in progress" : "");
        upgradeBar.Value = 100.0 * building.UpgradeProgress / building.Type.UpgradeTicks;
        for (int i = 0; i < rows.Count; i++)
        {
            int count = building.Queue.Count(item => item == i);
            bool active = building.Queue.Count > 0 && building.Queue[0] == i;
            var (name, cost, ticks) = building.Type.Item(i);
            string note = active && building.Ready != null ? "   PLACE IT" : count > 0 ? $"   x{count}" : "";
            OrderLock reason = world.LockOn(building, i);
            if (reason == OrderLock.Upgrade) note = "   needs upgrade";
            if (reason == OrderLock.Building) note = "   needs " + OwnName(world, building, building.Type.Needs(i).Buildings!);
            rows[i].Button.Visible = rows[i].Bar.Visible = reason != OrderLock.TechLevel; // not in this game at all
            rows[i].Button.Disabled = reason != OrderLock.None && count == 0;
            rows[i].Button.Text = $"{i + 1}. {name}  {cost}{note}";
            rows[i].Bar.Value = active ? 100.0 * building.Progress / ticks : 0;
        }
        if (Size.Y > GetCombinedMinimumSize().Y) Size = Vector2.Zero; // rows have gone
    }

    private static int ItemsOf(Building building) => building.Type.Sells?.Count ?? building.Type.ItemCount;

    private void ShowGoods(Building starport, Trade trade)
    {
        int seconds = (Math.Max(0, trade.TicksLeft) + Emperor.Assets.OriginalRules.TicksPerSecond - 1) / Emperor.Assets.OriginalRules.TicksPerSecond;
        bool open = trade.Phase == FrigatePhase.None;
        title.Text = $"{starport.Type.Name}   {trade.Basket.Count}/{Game!.World.Market.MaxOrder}";
        SendButton.Text = trade.Phase switch
        {
            FrigatePhase.None => $"O. Order, paid {trade.Basket.Sum(i => i.Paid)}",
            FrigatePhase.Ordered => $"Frigate lands in {seconds} s",
            FrigatePhase.Unloading => "Frigate is unloading",
            _ => "Frigate is leaving",
        };
        SendButton.Disabled = !open || trade.Basket.Count == 0;
        for (int i = 0; i < rows.Count && i < trade.Goods.Count; i++)
        {
            int count = trade.Basket.Count(b => b.Item == i);
            rows[i].Bar.Visible = false;
            rows[i].Button.Visible = trade.Goods[i].TechLevel <= Game.World.Players[starport.Owner].TechLevel;
            rows[i].Button.Disabled = !Game.World.CanBuy(starport, i) && count == 0;
            rows[i].Button.Text = (i < 9 ? $"{i + 1}. " : "    ") + $"{trade.Goods[i].Name}  {trade.PriceOf(i)}  ({trade.Stock[i]} left)" + (count > 0 ? $"   x{count}" : "");
            // Green below the normal price, red above it.
            rows[i].Button.Modulate = trade.Percent[i] < 100 ? new Color(0.75f, 1f, 0.7f) : trade.Percent[i] > 100 ? new Color(1f, 0.8f, 0.7f) : Colors.White;
        }
        UpgradeButton.Visible = upgradeBar.Visible = false;
        if (Size.Y > GetCombinedMinimumSize().Y) Size = Vector2.Zero;
    }

    /// <summary>Any house's building will do; name the one that this player can build.</summary>
    public static string OwnName(World world, Building building, IReadOnlyList<string> names) =>
        world.Players[building.Owner].Yard?.Builds?.FirstOrDefault(b => names.Contains(b.Name, StringComparer.OrdinalIgnoreCase))?.Name ?? names[0];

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
        int items = ItemsOf(building);
        bool slim = items > 9, tiny = items > 12; // or it would not fit on a small screen
        list.AddThemeConstantOverride("separation", tiny ? 2 : slim ? 4 : 6);
        for (int i = 0; i < ItemsOf(building); i++)
        {
            int item = i;
            // No keyboard focus: Space must keep pausing the game instead of pressing the last button.
            var button = new Button { FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, tiny ? 24 : slim ? 28 : 34) };
            if (tiny) button.AddThemeFontSizeOverride("font_size", 12);
            button.Pressed += () => Game!.Train(item);
            button.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) Game!.CancelTrain(item);
            };
            var bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, tiny ? 3 : slim ? 4 : 6), MouseFilter = MouseFilterEnum.Ignore };
            list.AddChild(button);
            list.AddChild(bar);
            rows.Add((button, bar));
        }
        UpgradeButton.Visible = upgradeBar.Visible = Game!.World.CanUpgrade(building);
        Size = Vector2.Zero; // shrink back to fit after showing a longer list
    }
}
