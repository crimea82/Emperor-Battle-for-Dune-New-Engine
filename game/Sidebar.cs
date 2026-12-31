using System.Numerics;
using Emperor.Assets;
using Emperor.Sim;
using Godot;
using Vector2 = Godot.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Emperor.Game;

public enum SidebarTab { Infantry, Vehicles, Buildings, Upgrade, Starport }

/// <summary>One picture in the sidebar: something that can be ordered, a building that can be upgraded, or the palace's weapon.</summary>
/// <param name="Makers">The buildings it can be ordered from, and its number there.</param>
public sealed record SidebarItem(string Name, int Cost, IReadOnlyList<(Building Building, int Item)> Makers, bool IsUpgrade = false, bool IsGoods = false, bool IsStrike = false);

/// <summary>
/// The original's sidebar, drawn from its own model: tabs, three by five pictures, the ring around the map, credits and power.
/// It offers what the whole base can make. Left click orders or places, right click cancels.
/// </summary>
public partial class Sidebar : Control
{
    public const int Slots = 15;
    private const float ScreenWidth = 600, ScreenHeight = 450; // of the original's screen, in the units of its model
    private const int GlyphFaces = 16;                         // with more it is a solid thing instead of a flat one

    private sealed record Piece(IReadOnlyList<(Mesh Mesh, string Texture)> Parts, Rect2 Box);

    private readonly Dictionary<string, Piece> pieces = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture2D?> textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Control glow = Layer(new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }), front = Layer(null);
    private IReadOnlyDictionary<string, string> names = new Dictionary<string, string>();
    private ModelLibrary? library; // whose pictures are in use
    private bool tried;
    private int lastSelected;
    private string? hovered;
    private Control canvas = null!;

    public Main? Game { get; set; }
    public SidebarTab Tab { get; private set; } = SidebarTab.Buildings;
    public int Page { get; private set; }
    /// <summary>What the open tab offers, on all of its pages.</summary>
    public IReadOnlyList<SidebarItem> Items { get; private set; } = [];
    /// <summary>Whether it takes the place of the plain lists, which are there for games without the original's files.</summary>
    public bool Active => Game is { MapId: not Main.BuiltIn, Models: not null } && pieces.Count > 0;

    private static Control Layer(Material? material) => new() { MouseFilter = MouseFilterEnum.Ignore, Material = material };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Visible = false;
        foreach (Control layer in new[] { glow, front })
        {
            AddChild(layer);
            layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        glow.Draw += DrawGlow;
        front.Draw += DrawFront;
        MouseExited += () => hovered = null;
    }

    // ---- The model ----

    private void Load()
    {
        tried = true;
        string file = Path.Combine(Main.GameData, "UI0001", "SIDEBAR", "SIDEBAR1.XBF");
        if (!File.Exists(file)) return;
        try
        {
            XbfModel model = XbfModel.Parse(File.ReadAllBytes(file));
            if (model.AllNodes.FirstOrDefault(n => n.Name == "~~0hide#") is not { } outer || outer.Children.FirstOrDefault(n => n.Name == "#openradar") is not { } inner) return;
            // The inner part is modelled folded away to the side. Unfolded, it stands where the outer one does.
            foreach (XbfNode child in inner.Children) Add(model, child, Matrix4x4.CreateTranslation(outer.Transform.M41, outer.Transform.M42 + inner.Transform.M42, 0));
            string texts = Path.Combine(Main.GameData, "STRINGS0001");
            if (Directory.Exists(texts)) names = MissionTexts.Section(texts, "ObjectTips");
        }
        catch (InvalidDataException e)
        {
            GD.PushWarning($"{file}: {e.Message}");
            pieces.Clear();
        }
    }

    private void Add(XbfModel model, XbfNode node, Matrix4x4 above)
    {
        Matrix4x4 here = node.Transform * above;
        Vector2[] points = node.Vertices.Select(v => Vector3.Transform(v.Position, here)).Select(p => new Vector2(p.X, ScreenHeight / 2 - p.Y)).ToArray();
        var parts = new List<(Mesh, string)>();
        foreach (var group in node.Faces.Where(f => f.Texture >= 0 && f.Texture < model.Textures.Count).GroupBy(f => f.Texture))
        {
            // Without depth, the far side of a solid thing would shine through.
            var faces = group.Where(f => node.Faces.Length <= GlyphFaces || (points[f.B] - points[f.A]).Cross(points[f.C] - points[f.A]) > 0).ToList();
            if (faces.Count == 0) continue;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = faces.SelectMany(f => new[] { points[f.A], points[f.B], points[f.C] }).ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = faces.SelectMany(f => new[] { f.UvA, f.UvB, f.UvC }).Select(uv => new Vector2(uv.X, uv.Y)).ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            parts.Add((mesh, model.Textures[group.Key]));
        }
        if (points.Length > 0)
        {
            var box = new Rect2(points[0], Vector2.Zero);
            foreach (Vector2 p in points) box = box.Expand(p);
            pieces.TryAdd(node.Name, new Piece(parts, box));
        }
        foreach (XbfNode child in node.Children) Add(model, child, here);
    }

    private float Zoom => Size.Y / ScreenHeight;
    private Transform2D OnScreen => new(0, new Vector2(Zoom, Zoom), 0, new Vector2(Size.X - ScreenWidth / 2 * Zoom, 0));

    /// <summary>Where a part of the original's model is on the screen.</summary>
    public Rect2 AreaOf(string piece) => pieces.TryGetValue(piece, out Piece? p) ? OnScreen * p.Box : default;
    public Rect2 SlotArea(int slot) => AreaOf($"icon{slot:00}");
    private static string TabPiece(SidebarTab tab) => tab switch
    {
        SidebarTab.Infantry => "infantrytab", SidebarTab.Vehicles => "tanktab", SidebarTab.Buildings => "buildingtab", SidebarTab.Upgrade => "upgradetab", _ => "starporttab",
    };
    public Rect2 TabArea(SidebarTab tab) => AreaOf(TabPiece(tab));
    /// <summary>For the map, whose corners touch the ring.</summary>
    public Rect2 MapArea(Vector2 shape)
    {
        Rect2 ring = AreaOf("Radar");
        Vector2 size = shape * (ring.Size.X * 1.12f / shape.Length());
        return new Rect2(ring.GetCenter() - size / 2, size);
    }

    // ---- What there is to order ----

    public override void _Process(double delta)
    {
        if (!tried && Game?.Models != null) Load();
        if (library != Game?.Models)
        {
            library = Game?.Models;
            textures.Clear();
        }
        Visible = Active && !Game!.InMenu;
        if (!Active) return;
        if (Game!.SelectedBuilding?.Id is var selected && selected != lastSelected)
        {
            lastSelected = selected ?? 0;
            if (Game.SelectedBuilding is { Owner: Scenario.Human } b && TabOf(b) is { } its) Open(its);
        }
        Items = ItemsOf(Tab);
        Page = Math.Clamp(Page, 0, Pages - 1);
        foreach (Control layer in new[] { this, glow, front }) layer.QueueRedraw();
    }

    public int Pages => Math.Max(1, (Items.Count + Slots - 1) / Slots);
    private IEnumerable<SidebarItem> Shown => Items.Skip(Page * Slots).Take(Slots);

    public void Open(SidebarTab tab)
    {
        (Tab, Page) = (tab, 0);
        Items = ItemsOf(tab);
    }

    private IEnumerable<Building> Base => Game!.World.Buildings.Where(b => b is { Owner: Scenario.Human, SellingLeft: 0, PackingLeft: 0, SetupLeft: 0 });

    /// <summary>The original's art index says on which tab a thing belongs.</summary>
    private SidebarTab TabFor(string name, bool isBuilding) => library?.SidebarType(name) switch
    {
        "Infantry" => SidebarTab.Infantry, "Units" => SidebarTab.Vehicles, "Buildings" => SidebarTab.Buildings, _ => isBuilding ? SidebarTab.Buildings : SidebarTab.Vehicles,
    };

    private SidebarTab? TabOf(Building b) => b.Type.Sells != null ? SidebarTab.Starport : b.Type.ItemCount > 0 ? TabFor(b.Type.Item(0).Name, b.Type.Builds != null) : null;

    private IReadOnlyList<SidebarItem> ItemsOf(SidebarTab tab)
    {
        World world = Game!.World;
        if (tab == SidebarTab.Upgrade)
            return Base.Where(b => world.CanUpgrade(b)).Select(b => new SidebarItem(b.Type.Name, b.Type.UpgradeCost, [(b, 0)], IsUpgrade: true)).ToList();
        if (tab == SidebarTab.Starport)
            return Base.FirstOrDefault(b => b.Type.Sells != null) is not { } port || world.TradeOf(Scenario.Human) is not { } trade ? [] :
                Enumerable.Range(0, trade.Goods.Count).Where(i => trade.Goods[i].TechLevel <= world.Players[Scenario.Human].TechLevel)
                    .Select(i => new SidebarItem(trade.Goods[i].Name, trade.PriceOf(i), [(port, i)], IsGoods: true)).ToList();
        var found = Base.Where(b => b.Type.ItemCount > 0)
            .SelectMany(b => Enumerable.Range(0, b.Type.ItemCount).Where(i => world.LockOn(b, i) != OrderLock.TechLevel).Select(i => (Building: b, Item: i)))
            .Where(m => TabFor(m.Building.Type.Item(m.Item).Name, m.Building.Type.Builds != null) == tab)
            .GroupBy(m => m.Building.Type.Item(m.Item).Name)
            .Select(g => new SidebarItem(g.Key, g.First().Building.Type.Item(g.First().Item).Cost, g.ToList())).ToList();
        if (tab == SidebarTab.Buildings && Game.Palace is { } palace) found.Add(new SidebarItem(palace.Type.Special!.Name, 0, [(palace, 0)], IsStrike: true));
        return found;
    }

    private bool HasAny(SidebarTab tab) => tab == Tab ? Items.Count > 0 : tab switch
    {
        SidebarTab.Upgrade => Base.Any(b => Game!.World.CanUpgrade(b)),
        SidebarTab.Starport => Base.Any(b => b.Type.Sells != null),
        _ => Base.Any(b => b.Type.ItemCount > 0 && TabOf(b) == tab),
    };

    public SidebarItem? Find(string name) => Items.FirstOrDefault(i => i.Name == name);
    public OrderLock LockOn(SidebarItem item) => item.IsUpgrade || item.IsGoods || item.IsStrike ? OrderLock.None : item.Makers.Min(m => Game!.World.LockOn(m.Building, m.Item));

    /// <summary>Whether a click on it would do something.</summary>
    public bool CanOrder(SidebarItem item) => item.IsStrike ? World.IsCharged(item.Makers[0].Building)
        : item.IsGoods ? Game!.World.CanBuy(item.Makers[0].Building, item.Makers[0].Item)
        : LockOn(item) == OrderLock.None;

    /// <summary>The building that gets the next order: one with it ready, the selected one, or the one with the least to do.</summary>
    private (Building Building, int Item) MakerOf(SidebarItem item) => item.IsGoods || item.IsUpgrade || item.IsStrike ? item.Makers[0] : item.Makers
        .OrderByDescending(m => IsReady(m)).ThenByDescending(m => Game!.World.LockOn(m.Building, m.Item) == OrderLock.None)
        .ThenByDescending(m => Game!.IsSelected(m.Building.Id)).ThenBy(m => m.Building.Queue.Count).ThenBy(m => m.Building.Id).First();

    private static bool IsReady((Building Building, int Item) m) => m.Building.Ready != null && m.Building.Queue[0] == m.Item;

    public int CountOf(SidebarItem item) => item.IsGoods ? Game!.World.TradeOf(Scenario.Human)!.Basket.Count(b => b.Item == item.Makers[0].Item)
        : item.IsUpgrade || item.IsStrike ? 0 : item.Makers.Sum(m => m.Building.Queue.Count(i => i == m.Item));

    /// <summary>From 0 to 1, or null when nothing is being done.</summary>
    private float? ProgressOf(SidebarItem item)
    {
        Building first = item.Makers[0].Building;
        if (item.IsStrike) return World.IsCharged(first) ? null : first.Charge / (float)first.Type.Special!.ChargeTicks;
        if (item.IsUpgrade) return first.Upgrading ? first.UpgradeProgress / (float)first.Type.UpgradeTicks : null;
        if (item.IsGoods) return null;
        var busy = item.Makers.Where(m => m.Building.Queue.Count > 0 && m.Building.Queue[0] == m.Item).ToList();
        return busy.Count == 0 ? null : busy.Max(m => Math.Min(1, m.Building.Progress / (float)m.Building.Type.Item(m.Item).Ticks));
    }

    public void Order(SidebarItem item)
    {
        if (item.IsStrike)
        {
            if (CanOrder(item)) Game!.Toggle(Tool.Strike);
            return;
        }
        if (item.IsUpgrade)
        {
            Game!.Upgrade(item.Makers[0].Building, true);
            return;
        }
        if (!CanOrder(item)) return;
        var (building, number) = MakerOf(item);
        Game!.Train(building, number);
    }

    public void Cancel(SidebarItem item)
    {
        if (item.IsUpgrade) Game!.Upgrade(item.Makers[0].Building, false);
        else if (!item.IsStrike && CountOf(item) > 0)
        {
            var (building, number) = item.IsGoods ? item.Makers[0] : item.Makers.MaxBy(m => (m.Building.Queue.Count(i => i == m.Item), -m.Building.Id));
            Game!.CancelTrain(building, number);
        }
    }

    // ---- Mouse ----

    private const string Buy = "purchase", PutBack = "cancel", Next = "rarrow", Previous = "larrow", Repair = "spannerbackground", Sell = "sellbackground";
    private static readonly string[] Tabs = Enum.GetValues<SidebarTab>().Select(TabPiece).ToArray();
    private bool Trades => Tab == SidebarTab.Starport && Items.Count > 0;

    private string? PieceAt(Vector2 at)
    {
        for (int i = 0; i < Shown.Count(); i++)
            if (SlotArea(i).HasPoint(at)) return $"icon{i:00}";
        string[] others = [.. Tabs, Repair, Sell, .. Trades ? new[] { Buy, PutBack } : [], .. Pages > 1 && !Trades ? new[] { Next, Previous } : []];
        return others.FirstOrDefault(p => AreaOf(p).HasPoint(at));
    }

    private SidebarItem? ItemAt(string? piece) => piece != null && piece.StartsWith("icon") ? Shown.ElementAtOrDefault(int.Parse(piece[4..])) : null;

    /// <summary>Between its parts the battlefield can be clicked, but not between the pictures.</summary>
    public override bool _HasPoint(Vector2 point) => PieceAt(point) != null || (Shown.Any() && SlotArea(0).Merge(SlotArea(Math.Max(2, Shown.Count() - 1))).HasPoint(point));

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion motion) hovered = PieceAt(motion.Position);
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            Page = Math.Clamp(Page + (wheel.ButtonIndex == MouseButton.WheelDown ? 1 : -1), 0, Pages - 1);
            AcceptEvent();
            return;
        }
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } click) return;
        AcceptEvent();
        string? piece = PieceAt(click.Position);
        if (ItemAt(piece) is { } item)
        {
            if (click.ButtonIndex == MouseButton.Left) Order(item);
            else Cancel(item);
            return;
        }
        if (click.ButtonIndex != MouseButton.Left || piece == null) return;
        int tab = Array.IndexOf(Tabs, piece);
        if (tab >= 0 && (SidebarTab)tab == Tab) Turn(1); // the starport has no room for arrows
        else if (tab >= 0) Open((SidebarTab)tab);
        else if (piece == Repair) Game!.Toggle(Tool.Repair);
        else if (piece == Sell) Game!.Toggle(Tool.Sell);
        else if (piece == Buy) Game!.SendFrigate(Items[0].Makers[0].Building);
        else if (piece == PutBack)
        {
            foreach (SidebarItem goods in Items)
                for (int i = CountOf(goods); i > 0; i--) Cancel(goods);
        }
        else Turn(piece == Next ? 1 : -1);
    }

    private void Turn(int pages) => Page = (Page + pages + Pages) % Pages;

    // ---- Drawing ----

    private Texture2D? Picture(string name)
    {
        if (!textures.TryGetValue(name, out Texture2D? found)) textures[name] = found = library!.Texture(name);
        return found;
    }

    /// <param name="texture">In place of its own.</param>
    private void Put(string name, Color? colour = null, string? texture = null)
    {
        if (!pieces.TryGetValue(name, out Piece? piece)) return;
        foreach (var (mesh, own) in piece.Parts) canvas.DrawMesh(mesh, Picture(texture ?? own), OnScreen, colour ?? Colors.White);
    }

    private static readonly Color Pane = new(1, 1, 1, 0.72f), Lines = new(1, 1, 1, 0.45f);
    private const string Blue = "@!testbackJ.tga", Red = "!06%redglow.TGA";

    /// <summary>What lies at the bottom: dark panes and lines.</summary>
    public override void _Draw()
    {
        canvas = this;
        Put("RadarBackground01");
        Put("numberbackground", Pane);
        Put("sidebar", Lines);
        foreach (string pane in new[] { "sheildbackground", "flagbackground", Repair, Sell }.Concat(Tabs)) Put(pane, Pane);
        foreach (string glyph in new[] { "sheild", "flagpole", "flag", "concreteicon" }) Put(glyph, Lines, Blue); // the original's other orders, which are not in this engine
        foreach (SidebarTab tab in Enum.GetValues<SidebarTab>())
            if (!HasAny(tab))
                foreach (string glyph in Glyphs(tab)) Put(glyph, Lines, Blue);
    }

    private static string[] Glyphs(SidebarTab tab) => tab switch
    {
        SidebarTab.Infantry => ["infantrybody"], SidebarTab.Vehicles => ["vehiclebody"], SidebarTab.Buildings => ["buildingbody"], SidebarTab.Upgrade => ["upgradebuildings", "upgradearrow"], _ => ["Star01", "rocket"],
    };

    /// <summary>What shines.</summary>
    private void DrawGlow()
    {
        canvas = glow;
        Put("sidebar01");
        if (!Game!.World.HasRadar(Scenario.Human)) Put("Radar", texture: Game.Houses[Scenario.Human].Code + "logoSB.tga");
        Put("flareradar");
        foreach (SidebarTab tab in Enum.GetValues<SidebarTab>())
        {
            if (tab == Tab) Put(TabPiece(tab) + "01");
            if (hovered == TabPiece(tab)) Put(tab switch { SidebarTab.Infantry => "glowinfantry", SidebarTab.Vehicles => "glowtank", SidebarTab.Buildings => "glowbuilding", SidebarTab.Upgrade => "glowupgrade", _ => "glowstarport" });
            if (HasAny(tab))
                foreach (string glyph in Glyphs(tab)) Put(glyph, texture: "!06%crimsonglow.tga");
        }
        if (Game.Tool == Tool.Repair) Put("repairtab");
        if (Game.Tool == Tool.Sell) Put("selltab");
        Put("spanner");
        Put("dollar");
        if (ItemAt(hovered) != null) Put("glow" + hovered![4..]);
        if (Trades)
        {
            Put(Buy);
            Put(PutBack);
        }
        else
        {
            Put(Previous, Pages > 1 ? null : Lines);
            Put(Next, Pages > 1 ? null : Lines);
        }
        DrawCredits();
    }

    private void DrawCredits()
    {
        if (Picture("solidblackbits.tga") is not { } digits) return;
        long left = Math.Min(999_999, Game!.World.Players[Scenario.Human].Credits);
        for (int place = 0; place < 6; place++, left /= 10)
        {
            // In the picture they stand below each other: 0, 9, 8 and so on down to 1.
            int row = (int)((10 - left % 10) % 10);
            canvas.DrawTextureRectRegion(digits, AreaOf($"#number{place:00}"), new Rect2(4.7f, 9 + 23.95f * row, 16, 21));
        }
    }

    /// <summary>Pictures and writing.</summary>
    private void DrawFront()
    {
        canvas = front;
        DrawPower();
        Font font = GetThemeDefaultFont();
        int slot = 0, big = (int)(9 * Zoom), small = (int)(7 * Zoom);
        foreach (SidebarItem item in Shown)
        {
            Rect2 area = SlotArea(slot++);
            bool open = CanOrder(item) || CountOf(item) > 0;
            float? done = ProgressOf(item);
            // While it is made, the colours rise in the grey picture.
            if (library!.Icon(item.Name, !open || done != null) is { } picture) front.DrawTextureRect(picture, area, false);
            else front.DrawRect(area, new Color(0.15f, 0.13f, 0.4f, 0.8f));
            if (done is { } part)
            {
                float height = area.Size.Y * part;
                var risen = new Rect2(area.Position.X, area.End.Y - height, area.Size.X, height);
                if (library.Icon(item.Name, false) is { } lit) front.DrawTextureRectRegion(lit, risen, new Rect2(0, lit.GetHeight() * (1 - part), lit.GetWidth(), lit.GetHeight() * part));
                front.DrawLine(risen.Position, risen.Position + new Vector2(risen.Size.X, 0), Colors.Orange, 1);
            }
            else if (library.Icon(item.Name, false) == null) Write(font, item.Name, area.Position + new Vector2(2, small), small, Colors.White);
            front.DrawRect(area, new Color(0.2f, 0.2f, 0.75f), false, 1);
            if (item.Makers.Any(IsReady) || (item.IsStrike && CanOrder(item)))
            {
                front.DrawRect(area, Colors.Orange, false, 2);
                Write(font, "READY", area.Position + new Vector2(3, area.Size.Y - 4), small, Colors.Orange);
            }
            else if (done is { } share) Write(font, $"{(int)(100 * share)}%", area.Position + new Vector2(3, area.Size.Y - 4), small, Colors.Orange);
            if (CountOf(item) is > 0 and var count && (count > 1 || item.IsGoods)) Write(font, $"{count}", new Vector2(area.End.X - 3 - font.GetStringSize($"{count}", fontSize: big).X, area.Position.Y + big), big, Colors.White);
        }
        if (Trades) WriteTrade(font, small);
        if (hovered != null) DrawTip(font, (int)(8 * Zoom));
    }

    private void Write(Font font, string text, Vector2 at, int size, Color colour)
    {
        front.DrawStringOutline(font, at, text, fontSize: size, size: 4, modulate: Colors.Black);
        front.DrawString(font, at, text, fontSize: size, modulate: colour);
    }

    private void WriteTrade(Font font, int size)
    {
        Trade trade = Game!.World.TradeOf(Scenario.Human)!;
        int seconds = (Math.Max(0, trade.TicksLeft) + OriginalRules.TicksPerSecond - 1) / OriginalRules.TicksPerSecond;
        string text = trade.Phase switch
        {
            FrigatePhase.None => trade.Basket.Count == 0 ? "" : $"{trade.Basket.Count} of {Game.World.Market.MaxOrder}, paid {trade.Basket.Sum(i => i.Paid)}",
            FrigatePhase.Ordered => $"Lands in {seconds} s",
            FrigatePhase.Unloading => "Unloading",
            _ => "Leaving",
        };
        if (text != "") Write(font, text, new Vector2(AreaOf(Buy).Position.X, AreaOf(Buy).End.Y + size + 2), size, Colors.Orange);
    }

    /// <summary>The marker is in the middle when as much power is used as there is, and in the red when there is too little.</summary>
    private void DrawPower()
    {
        Player me = Game!.World.Players[Scenario.Human];
        for (int i = 1; i <= 15; i++) Put($"power{i:00}", new Color(1, 1, 1, me.LowPower && Time.GetTicksMsec() % 800 < 400 ? 0.45f : 0.9f));
        int all = me.PowerGenerated + me.PowerUsed;
        float share = all == 0 ? 0.5f : me.PowerGenerated / (float)all;
        Rect2 ring = AreaOf("flareradar");
        Vector2 middle = ring.GetCenter();
        float angle = Mathf.Pi + (share - 0.5f) * 1.9f, radius = ring.Size.X / 2;
        Vector2 inward = -Vector2.FromAngle(angle), side = inward.Orthogonal(), tip = middle - inward * radius * 0.97f;
        front.DrawColoredPolygon([tip, tip - inward * 8 * Zoom + side * 5 * Zoom, tip - inward * 8 * Zoom - side * 5 * Zoom], Colors.Yellow);
    }

    public string NameOf(string type) => names.GetValueOrDefault(type, type);

    /// <summary>What is written beside the thing under the mouse.</summary>
    public string Tip()
    {
        if (ItemAt(hovered) is not { } item) return hovered switch
        {
            null => "", Repair => "Repair Building", Sell => "Sell Building", Buy => "Purchase Order", PutBack => "Cancel Order", Next => "Next Page", Previous => "Previous Page",
            _ => new[] { "Infantry", "Vehicles", "Buildings", "Upgrade Buildings", "Order from Starport" }[Array.IndexOf(Tabs, hovered)],
        };
        if (item.IsStrike) return ToolBar.NameOf(item.Makers[0].Building.Type.Special!);
        string text = NameOf(item.Name) + $"\n${item.Cost}";
        if (item.IsUpgrade) return "Upgrade " + text;
        if (item.IsGoods) return text + $"\n{Game!.World.TradeOf(Scenario.Human)!.Stock[item.Makers[0].Item]} left";
        var (building, number) = MakerOf(item);
        return LockOn(item) switch
        {
            OrderLock.Upgrade => text + $"\nNeeds an upgrade: {NameOf(building.Type.Name)}",
            OrderLock.Building => text + $"\nNeeds {NameOf(BuildPanel.OwnName(Game!.World, building, building.Type.Needs(number).Buildings!))}",
            _ => text,
        };
    }

    private void DrawTip(Font font, int size)
    {
        string[] lines = Tip().Split('\n');
        Rect2 area = AreaOf(hovered!);
        float width = lines.Max(l => font.GetStringSize(l, fontSize: size).X) + 10, height = lines.Length * (size + 3) + 6;
        var box = new Rect2(Math.Min(area.Position.X, TabArea(SidebarTab.Buildings).Position.X) - width - 6, area.GetCenter().Y - height / 2, width, height);
        front.DrawRect(box, new Color(0, 0, 0, 0.7f));
        for (int i = 0; i < lines.Length; i++) front.DrawString(font, box.Position + new Vector2(5, (i + 1) * (size + 3)), lines[i], fontSize: size, modulate: new Color(1f, 0.92f, 0.6f));
    }
}
