using Emperor.Assets;
using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>A placeholder shape for one unit or building. Smooths between ticks but never changes simulation state.</summary>
public partial class EntityView : Node3D
{
    /// <summary>Colour of each player. Models already made keep theirs.</summary>
    public static Color ColourOf(int player) => PlayerColours[player % PlayerColours.Length];
    public static Color[] PlayerColours { get; private set; } = { Blue, Red };
    private static Color Blue => new(0.20f, 0.45f, 0.90f);
    private static Color Red => new(0.85f, 0.18f, 0.15f);

    /// <summary>Everyone gets the colour of the house; whoever comes later with the same house gets another one.</summary>
    public static void ColourAs(IReadOnlyList<House> houses)
    {
        var spare = new Queue<Color>([new(0.62f, 0.30f, 0.80f), new(0.95f, 0.80f, 0.15f), new(0.15f, 0.75f, 0.80f), new(0.95f, 0.50f, 0.10f), new(0.95f, 0.55f, 0.75f), new(0.80f, 0.80f, 0.80f), new(0.45f, 0.30f, 0.15f)]);
        PlayerColours = houses.Select((h, i) => houses.Take(i).Contains(h) ? spare.Dequeue() : ColourOf(h)).ToArray();
    }

/// <summary>In a mission, whose script decides about everybody but the first two.</summary>
    /// <returns>Who has another colour than before.</returns>
    public static IReadOnlyList<int> ColourAs(IReadOnlyList<Player> players, House mine, House enemy)
    {
        // By the numbers in the scripts.
        Color[] named = [Blue, Red, ColourOf(House.Ordos), new(0.62f, 0.30f, 0.80f), new(0.65f, 0.65f, 0.65f), new(0.75f, 0.62f, 0.42f), new(0.95f, 0.50f, 0.10f), new(0.95f, 0.80f, 0.15f)];
        Color[] before = PlayerColours;
        PlayerColours = players.Select(p => p.Colour is { } c ? named[Math.Clamp(c, 0, named.Length - 1)] : p.Id == 0 ? ColourOf(mine) : p.Id == 1 ? ColourOf(enemy) : named[4]).ToArray();
        return players.Select(p => p.Id).Where(p => p >= before.Length || before[p] != PlayerColours[p]).ToList();
    }

    public static Color ColourOf(House h) => h == House.Atreides ? Blue : h == House.Harkonnen ? Red : new Color(0.20f, 0.70f, 0.25f);

    private const double ShimmerFrame = 0.1; // seconds; our own choice
    private double shimmerTime;
    private ModelView? covered; // the model that is drawn as hidden
    public bool Shimmers => covered != null;

    /// <summary>Our own hidden units stay visible, but only just.</summary>
    private void ShowStealth(double delta, bool dying = false)
    {
        bool hidden = !dying && Entity is Unit { IsHidden: true } && Model != null && models != null;
        if (!hidden && covered == null) return;
        shimmerTime += delta;
        Material? cover = hidden ? models!.Shimmer[(int)(shimmerTime / ShimmerFrame) % models.Shimmer.Count] : null;
        foreach (MeshInstance3D shape in Model!.FindChildren("*", nameof(MeshInstance3D), owned: false).Cast<MeshInstance3D>())
        {
            shape.MaterialOverride = cover;
            shape.CastShadow = hidden ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
        }
        covered = hidden ? Model : null;
    }

    private const double ShieldSeconds = 0.5;
    private double shieldGlow; // seconds left

    /// <summary>The shield was hit and lights up for a moment.</summary>
    public void FlashShield() => shieldGlow = ShieldSeconds;

    private readonly MeshInstance3D ring = new();
    private readonly Node3D body = new();
    private MeshInstance3D? cargo;
    private readonly HeightField heights;
    private Vector3 previous, current;

    public Entity Entity { get; }
    /// <summary>Height of the health bar and of shots.</summary>
    public float Top { get; private set; }

    public bool Selected { set => ring.Visible = value; }

    private static StandardMaterial3D? dusk;
    private bool dimmed;
    /// <summary>A building that is remembered but out of sight, as dark as the ground around it.</summary>
    public bool Dimmed
    {
        get => dimmed;
        set
        {
            if (dimmed == value) return;
            dimmed = value;
            dusk ??= new StandardMaterial3D { AlbedoColor = new Color(0, 0, 0, 1 - GroundView.Remembered / 255f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
            foreach (MeshInstance3D shape in FindChildren("*", nameof(MeshInstance3D), owned: false).Cast<MeshInstance3D>()) shape.MaterialOverlay = value ? dusk : null;
        }
    }

    /// <summary>The original model, when there is one.</summary>
    public ModelView? Model { get; private set; }
    private ModelData? modelData;

    /// <summary>What a building looks like: 0 = whole, 1 and 2 = damaged. The limits are ours, the rules give none.</summary>
    public int Damage { get; private set; }
    private int DamageNow => (Entity.Health * 3L) switch
    {
        var h when h > 2L * MaxHealth => 0,
        var h when h > MaxHealth => 1,
        _ => 2,
    };
    private int MaxHealth => Entity is Unit u ? u.Type.MaxHealth : ((Building)Entity).Type.MaxHealth;
    private bool effectsShown;
    private readonly List<CpuParticles3D> emitters = new();
    /// <summary>Flames and smoke that are showing.</summary>
    public int EmitterCount => emitters.Count;
    /// <summary>How fast the game runs, so that flames and smoke keep pace and stop with it.</summary>
    public static float Pace { get; set; } = 1;

    /// <summary>Shows a new building going up; gone once it stands.</summary>
    public ModelView? Rising { get; private set; }
    /// <summary>Shows a building folding up into a vehicle.</summary>
    public ModelView? Packing { get; private set; }
    /// <summary>Shows a sold building coming down.</summary>
    public ModelView? Leaving { get; private set; }
    private readonly ModelLibrary? models;
    private float rise = 1f; // the same for placeholder shapes, 0 to 1

    /// <param name="isNew">Just built, as opposed to being there when the game starts.</param>
    public EntityView(Entity entity, HeightField heights, ModelLibrary? models = null, bool isNew = false)
    {
        string type = entity is Unit u ? u.Type.Name : ((Building)entity).Type.Name;
        modelData = models?.For(type, entity.Owner);
        if (modelData != null) Model = models!.Show(modelData, entity.Owner);
        if (isNew && entity is Building)
        {
            if (Model != null && models!.For(type, entity.Owner, "HC") is { } rising && rising.Model.Animations.ContainsKey("Construct"))
            {
                Rising = models.Show(rising, entity.Owner);
                Rising.Play("Construct", once: true);
            }
            else rise = 0.05f;
        }
        this.models = models;
        Entity = entity;
        this.heights = heights;
        previous = current = PositionOf(entity, heights);
    }

    public EntityView() : this(new Unit { Id = 0, BaseType = Scenario.Tank }, new HeightField(1, 1)) { }

    private const float FlightHeight = 5f; // tiles above the ground, clear of all buildings; our own choice
    /// <summary>The carryall that holds this unit, if any.</summary>
    public EntityView? Carrier { get; set; }
    /// <summary>How far below a carryall its load hangs.</summary>
    public float Hang { get; set; } = 1.5f;

    private const float PadHeight = 2.3f;  // the roof of the original helipads

    public static Vector3 PositionOf(Entity entity, HeightField heights)
    {
        if (entity is Building b) return heights.OnGround(b.Origin.X + b.Type.Width / 2f, b.Origin.Y + b.Type.Height / 2f);
        var unit = (Unit)entity;
        var (x, y) = unit.Position;
        return heights.OnGround(x / (float)World.CellSize, y / (float)World.CellSize) +
            Vector3.Up * (unit.Activity == Activity.Falling ? FlightHeight * unit.FallLeft / World.FallTicks : !unit.Type.MoveClass.Flies ? 0f : unit.Activity == Activity.Rearming ? PadHeight : FlightHeight);
    }

    /// <summary>The original files have no parachute, so this one is ours.</summary>
    private MeshInstance3D? parachute;
    public bool HasParachute => parachute != null;

    private void ShowParachute(bool falling)
    {
        if (falling == HasParachute) return;
        if (!falling)
        {
            parachute!.QueueFree();
            parachute = null;
            return;
        }
        var cloth = new StandardMaterial3D { AlbedoColor = PlayerColours[Entity.Owner % PlayerColours.Length].Lightened(0.3f), CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        parachute = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.7f, Height = 0.7f, IsHemisphere = true, RadialSegments = 16, Rings = 6, Material = cloth }, Position = Vector3.Up * (Top + 0.7f) };
        var cord = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.85f, 0.8f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        for (int i = 0; i < 6; i++)
        {
            Vector3 rim = new Vector3(0.68f, 0, 0).Rotated(Vector3.Up, i * Mathf.Tau / 6), hands = Vector3.Down * 0.9f, way = rim - hands;
            parachute.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.012f, Height = way.Length(), RadialSegments = 4, Rings = 1, Material = cord },
                Position = (rim + hands) / 2, Quaternion = new Quaternion(Vector3.Up, way.Normalized()),
            });
        }
        AddChild(parachute);
    }

    public override void _Ready()
    {
        Position = current;
        AddChild(body);
        Color colour = PlayerColours[Entity.Owner % PlayerColours.Length];
        Color dark = colour.Darkened(0.45f), metal = new(0.32f, 0.32f, 0.34f);
        float radius;
        switch (Entity)
        {
            case var _ when Model != null:
                body.AddChild(Model);
                if (Rising != null)
                {
                    body.AddChild(Rising);
                    Model.Visible = false;
                }
                Top = modelData!.Bounds.End.Y;
                radius = Entity is Unit unit ? 0.35f + 0.45f * unit.Type.Size : 0f;
                break;
            case Building { Type.Layout: not null } b:
                BuildFootprint(b, colour, dark, metal);
                Top = 2.4f;
                radius = 0f;
                break;
            case Building b:
                float w = b.Type.Width, d = b.Type.Height;
                Box(new(w - 0.15f, 0.8f, d - 0.15f), new(0, 0.4f, 0), colour);
                if (b.Type.Dock != null) // refinery: silo
                {
                    Box(new(w * 0.45f, 0.6f, d * 0.6f), new(-w * 0.2f, 1.1f, 0), dark);
                    Part(new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.35f, Height = 1.3f }, new(w * 0.28f, 1.2f, 0), metal);
                }
                else // anything that builds units: a long roof
                    Box(new(w * 0.8f, 0.45f, d * 0.45f), new(0, 1.0f, -d * 0.15f), dark);
                if (b.Type.Exit is { } exit)
                    Box(new(0.75f, 0.6f, 0.1f), new(exit.X + 0.5f - w / 2, 0.3f, d / 2 - 0.05f), metal);
                Top = 2f;
                radius = 0f; // a building is marked by its health bar
                break;
            case Unit { Type.IsHarvester: true }:
                Box(new(0.7f, 0.4f, 1.0f), new(0, 0.3f, 0), colour);
                Box(new(0.6f, 0.25f, 0.3f), new(0, 0.6f, -0.3f), dark);
                Box(new(0.8f, 0.2f, 0.15f), new(0, 0.12f, -0.55f), metal);
                cargo = Box(new(0.55f, 0.3f, 0.5f), new(0, 0.5f, 0.15f), new(0.85f, 0.33f, 0.08f));
                Top = 0.95f;
                radius = 0.65f;
                break;
            case Unit u when TerrainRules.CanPass(Terrain.InfantryRock, u.Type.MoveClass) && !u.Type.MoveClass.Flies:
                Part(new CapsuleMesh { Radius = 0.13f, Height = 0.55f }, new(0, 0.28f, 0), colour);
                Box(new(0.05f, 0.05f, 0.4f), new(0.13f, 0.33f, -0.12f), metal);
                Top = 0.75f;
                radius = 0.3f;
                break;
            default:
                Box(new(0.6f, 0.25f, 0.85f), new(0, 0.2f, 0), colour);
                Box(new(0.38f, 0.2f, 0.4f), new(0, 0.42f, 0.05f), dark);
                Box(new(0.08f, 0.08f, 0.6f), new(0, 0.44f, -0.4f), metal);
                Top = 0.8f;
                radius = 0.55f;
                break;
        }
        if (Model == null && Entity is Unit { Type.Size: > 1 } big)
        {
            float scale = big.Type.IsHarvester ? big.Type.Size * 0.8f : big.Type.Size;
            body.Scale = Vector3.One * scale;
            Top *= scale;
            radius *= scale;
        }
        ring.Mesh = new TorusMesh { InnerRadius = Math.Max(0.01f, radius - 0.05f), OuterRadius = radius + 0.02f, Rings = 24, RingSegments = 6 };
        ring.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 1f, 0.4f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        ring.Position = Vector3.Up * 0.05f;
        ring.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        ring.Visible = false;
        if (radius > 0) AddChild(ring);
    }

    /// <summary>Shows exactly which tiles are solid, on a slab as large as the whole footprint.</summary>
    private void BuildFootprint(Building b, Color colour, Color dark, Color metal)
    {
        BuildingType type = b.Type;
        var corner = new Vector3(-type.Width / 2f, 0, -type.Height / 2f);
        Box(new(type.Width - 0.2f, 0.1f, type.Height - 0.2f), new(0, 0.03f, 0), new Color(0.38f, 0.36f, 0.35f));
        for (int y = 0; y < type.Height; y++)
            for (int x = 0; x < type.Width; x++)
            {
                int end = x;
                while (type.Blocks(end, y)) end++;
                if (end == x) continue;
                Box(new(end - x, 1.5f, 1f), corner + new Vector3((x + end) / 2f, 0.75f, y + 0.5f), colour);
                if (end - x > 2) Box(new(end - x - 1.4f, 0.4f, 1f), corner + new Vector3((x + end) / 2f, 1.7f, y + 0.5f), dark);
                x = end;
            }
        if ((type.Dock ?? type.Exit) is { } door)
            Box(new(2.4f, 0.06f, 2.4f), corner + new Vector3(door.X + 0.5f, 0.1f, door.Y + 0.5f), metal);
    }

    private MeshInstance3D Box(Vector3 size, Vector3 at, Color colour) => Part(new BoxMesh { Size = size }, at, colour);

    private MeshInstance3D Part(PrimitiveMesh mesh, Vector3 at, Color colour)
    {
        mesh.Material = new StandardMaterial3D { AlbedoColor = colour, Roughness = 0.7f };
        var part = new MeshInstance3D { Mesh = mesh, Position = at };
        body.AddChild(part);
        return part;
    }

    private void ShowDamage()
    {
        if (Model == null) return;
        // Not while it is going up, being packed or taken down: those show models of their own.
        bool standing = Rising == null && Packing == null && Leaving == null && Entity is not Building { SellingLeft: > 0 } and not Building { PackingLeft: > 0 };
        int now = DamageNow;
        if (standing && now != Damage)
        {
            Damage = now;
            if (Entity is Building b) Replace(ModelOf(b, now) ?? modelData!);
            effectsShown = false;
        }
        if (standing == effectsShown) return;
        ClearEffects();
        effectsShown = standing;
        if (standing) AddEffects();
    }

    private ModelData? ModelOf(Building b, int damage) => !b.Type.IsWall ? models!.For(b.Type.Name, b.Owner, $"H{damage}")
        : models!.For(b.Type.Name, b.Owner, $"{WallShape.Of(joins).Piece}_H{damage}".TrimStart('_')) ?? models.For(b.Type.Name, b.Owner, $"{WallShape.Of(joins).Piece}_H0".TrimStart('_'));

    private int joins;
    /// <summary>The neighbours a wall is joined to, see <see cref="WallShape"/>.</summary>
    public int Joins
    {
        get => joins;
        set
        {
            if (joins == value) return;
            joins = value;
            if (Model == null || ModelOf((Building)Entity, Damage) is not { } piece) return;
            modelData = piece;
            Replace(piece);
            body.Rotation = new Vector3(0, WallShape.Of(joins).Turns * Mathf.Pi / 2, 0);
        }
    }

    private ModelView? mood;
    private bool? madness;
    public bool HasMood => mood != null;
    /// <summary>Shows whether the unit is mad (true), in panic (false) or neither.</summary>
    public void ShowMood(bool? mad)
    {
        if (madness == mad) return;
        madness = mad;
        mood?.QueueFree();
        mood = mad is { } kind && models?.Mood(((Unit)Entity).Type.Name, kind) is { } data ? models.Show(data, 0) : null;
        if (mood == null) return;
        AddChild(mood);
        mood.Play("Stationary");
    }

    /// <summary>The unit now fights for somebody else and takes on their colour.</summary>
    public void ChangeColour()
    {
        if (Model == null || models!.For(((Unit)Entity).Type.Name, Entity.Owner) is not { } data) return;
        modelData = data;
        Replace(data);
    }

    private void Replace(ModelData data)
    {
        Model!.QueueFree();
        Model = models!.Show(data, Entity.Owner);
        body.AddChild(Model);
    }

    private void ClearEffects()
    {
        foreach (CpuParticles3D e in emitters) e.QueueFree();
        emitters.Clear();
    }

    private void AddEffects()
    {
        Effects effects = models!.Effects;
        if (Entity is Unit unit)
        {
            // Infantry bleeds instead in the original, which is not shown.
            if (Damage < 2 || !unit.Type.CanBeRepaired) return;
            Emit(effects.Flame(0.7f * unit.Type.Size), Vector3.Up * Top * 0.9f);
            Emit(effects.Smoke(0.7f * unit.Type.Size, 0.08f), Vector3.Up * Top);
            return;
        }
        foreach (var (name, node) in Model!.Points)
        {
            Vector3 at = body.ToLocal(node.GlobalPosition);
            if (Effects.Burns(name))
            {
                Emit(effects.Flame(2.2f), at + Vector3.Up * 0.7f);
                if (Damage == 2) Emit(effects.Smoke(1.9f, 0.08f), at + Vector3.Up * 1.4f);
            }
            // Turrets have such points too, for when they fire.
            else if (Effects.Smokes(name) && Entity is Building { Type.Weapon: null }) Emit(effects.Smoke(0.8f, 0.45f), at);
        }
    }

    private void Emit(CpuParticles3D emitter, Vector3 at)
    {
        emitter.Position = at;
        body.AddChild(emitter);
        emitters.Add(emitter);
    }

    /// <summary>Seconds of game time to show; the pace follows the game's speed and stops with it.</summary>
    private void Animate(float delta)
    {
        if (rise < 1f)
        {
            rise = Math.Min(1f, rise + delta / 2f);
            body.Scale = new Vector3(1f, rise, 1f);
        }
        if (Entity is Building { SellingLeft: > 0 } sold)
        {
            float left = sold.SellingLeft / (float)World.SellTicks;
            if (Leaving == null && Model != null && models!.For(sold.Type.Name, sold.Owner, "HC") is { } data && data.Model.Animations.ContainsKey("Construct"))
            {
                Leaving = models.Show(data, sold.Owner);
                body.AddChild(Leaving);
                Model.Visible = false;
                Rising?.QueueFree();
                Rising = null;
            }
            // Few models have an animation for this; the others are built backwards.
            if (Leaving == null) body.Scale = new Vector3(1f, Math.Max(0.05f, left), 1f);
            else if (Leaving.Has("Sell")) Leaving.Pose("Sell", 1f - left);
            else Leaving.Pose("Construct", left);
            return;
        }
        if (Entity is Building { PackingLeft: > 0 } leaving)
        {
            if (Packing == null && Model != null && models!.For(leaving.Type.Name, leaving.Owner, "HC") is { } folding && folding.Model.Animations.ContainsKey("Deconstruct"))
            {
                Packing = models.Show(folding, leaving.Owner);
                Packing.Play("Deconstruct", once: true);
                body.AddChild(Packing);
                Model.Visible = false;
                Rising?.QueueFree();
                Rising = null;
            }
            if (Packing != null) Packing.Advance(delta);
            else body.Scale = new Vector3(1f, Math.Max(0.05f, leaving.PackingLeft / (float)World.DeployTicks), 1f);
            return;
        }
        if (Rising != null)
        {
            Rising.Advance(delta);
            if (!Rising.Finished) return;
            Rising.QueueFree();
            Rising = null;
            Model!.Visible = true;
        }
        if (Model == null) return;
        if (Entity is Unit unit)
        {
            if (shooting && Model.Finished) shooting = false;
            bool dives = unit.BaseType.DigsInOn != null;
            string? posture = unit.DigLeft > 0 ? (unit.IsDugIn, dives) switch { (false, false) => "Deploy Gun", (true, false) => "Undeploy Gun", (false, true) => "Dive", _ => "Emerge" }
                : unit.IsDugIn ? dives ? "Dive Hold" : "Deploy Gun Hold" : null;
            if (unit.DigLeft > 0) shooting = false;
            Model.SecondGun = unit.IsDugIn;
            Model.ShowLarva(unit.Larva != null);
            string wanted = unit.IsRiding ? "Move" : posture ?? (unit.NextCell != null ? "Move" : unit.Activity switch
            {
                Activity.Harvesting => "Harv Eat Hold",
                Activity.Unloading => "Harv Unload Hold",
                Activity.Deploying when unit.BaseType.Mount != null && !unit.IsRiding => "Deploy Gun Hold", // the thumper
                Activity.Projecting when unit.NextCell == null => "Deploy Gun Hold",
                Activity.Deploying when unit.Type.Bomb != null => "Deploy Gun", // that is what the priming is filed under
                Activity.Repairing when Model.Has("Fire 0") => "Fire 0",
                _ => "Stationary",
            });
            if (posture == null && wanted != "Stationary") shooting = false;
            if (!shooting) Model.Play(wanted, once: unit.DigLeft > 0);
        }
        Model.Advance(delta);
    }

    private bool shooting;
    private int previousBearing, bearing;
    private bool HasTurret => (Entity is Unit u ? u.Type.Weapon : ((Building)Entity).Type.Weapon) is { TurnRate: > 0 };

    private void TurnTurret(float alpha)
    {
        if (!HasTurret) return;
        float at = previousBearing + Bearings.Between(previousBearing, bearing) * alpha;
        Model?.Turn(at * Mathf.Tau / Bearings.Circle - body.Rotation.Y);
    }

    private int muzzle, secondMuzzle;

    /// <summary>Where the next shot leaves; several barrels take turns.</summary>
    public Vector3 Muzzle(bool second)
    {
        if ((second || Entity is Unit { IsDugIn: true }) && Model is { SecondMuzzles: { Count: > 0 } pods }) return pods[secondMuzzle++ % pods.Count].GlobalPosition;
        if (Model is { Muzzles: { Count: > 0 } ends }) return ends[muzzle++ % ends.Count].GlobalPosition;
        return Position + Vector3.Up * Top * 0.55f;
    }

    /// <summary>Where a shot from there meets it, about at its surface.</summary>
    public Vector3 Surface(Vector3 from)
    {
        Vector3 way = from - Position;
        way.Y = 0;
        float size = Entity is Unit u ? 0.4f * u.Type.Size : 0;
        return Middle + (way.LengthSquared() > size * size ? way.Normalized() * size : Vector3.Zero) + Vector3.Up * Top * 0.15f;
    }

    public Vector3 Middle => Position + Vector3.Up * Top * 0.5f;

    /// <summary>Call when the unit fires.</summary>
    public void Fired()
    {
        // Often longer than the time between shots, so let it play through instead of starting over each time.
        string animation = Entity is Unit { IsDugIn: true } ? "Fire 1" : "Fire 0";
        if (shooting || Model?.Has(animation) != true) return;
        shooting = true;
        Model.Play(animation, once: true, restart: true);
    }

    /// <summary>Starts the death animation, if there is one, and says how long it takes.</summary>
    public double Die()
    {
        ShowParachute(false);
        ShowStealth(0, dying: true);
        if (Model == null) return 0;
        ring.Visible = false;
        string animation = Entity is Unit { Crushed: true } && Model.Has("Run Over 1") ? "Run Over 1" : Entity is Unit { Type.Bomb: null } && Model.Has("Shot 1") ? "Shot 1" : "Explode";
        if (Entity is Building building)
        {
            if (models!.For(building.Type.Name, building.Owner, "H3") is not { } ruin) return 0;
            ClearEffects();
            foreach (ModelView? other in new[] { Rising, Packing, Leaving }) other?.QueueFree();
            Rising = Packing = Leaving = null;
            body.Scale = Vector3.One;
            Replace(ruin);
            AddEffects();
        }
        if (!Model.Has(animation)) return 0;
        Model.Play(animation, once: true);
        return Model.Length / ModelView.FrameRate;
    }

    /// <summary>Call after every simulation tick.</summary>
    public void Ticked()
    {
        previous = current;
        (previousBearing, bearing) = (bearing, Entity is Unit u ? u.Bearing : ((Building)Entity).Bearing);
        current = PositionOf(Entity, heights);
        if (Carrier != null) current = Carrier.current + Vector3.Down * Carrier.Hang;
        if (Entity is Unit { IsLow: true }) current.Y += Hang - FlightHeight;
        // Aircraft climb and sink gently instead of following every cliff.
        if (Entity is Unit { Type.MoveClass.Flies: true }) current.Y = previous.Y + Math.Clamp(current.Y - previous.Y, -0.15f, 0.15f);
    }

    /// <param name="alpha">How far the display is between the last two ticks, 0 to 1.</param>
    /// <param name="lookAt">What the unit is aiming at, if anything.</param>
    public void Draw(float alpha, float delta, Vector3? lookAt)
    {
        Position = previous.Lerp(current, alpha);
        Animate(delta);
        ShowDamage();
        ShowStealth(delta);
        ShowParachute(Entity is Unit { Activity: Activity.Falling });
        if (shieldGlow > 0)
        {
            shieldGlow = Math.Max(0, shieldGlow - delta);
            Model?.ShowShield((float)(shieldGlow / ShieldSeconds));
        }
        foreach (CpuParticles3D e in emitters) e.SpeedScale = Pace;
        if (Entity is not Unit unit)
        {
            TurnTurret(alpha);
            return;
        }
        Vector3 direction = current - previous;
        direction.Y = 0;
        if (direction.LengthSquared() < 1e-6f && !HasTurret && lookAt is { } target) direction = target - Position;
        direction.Y = 0;
        if (direction.LengthSquared() > 1e-6f)
        {
            float yaw = Mathf.Atan2(-direction.X, -direction.Z);
            body.Rotation = new Vector3(0, Mathf.LerpAngle(body.Rotation.Y, yaw, 1f - Mathf.Exp(-12f * delta)), 0);
        }
        TurnTurret(alpha);
        if (cargo != null)
        {
            float full = unit.Cargo / (float)unit.Type.SpiceCapacity;
            cargo.Visible = full > 0;
            cargo.Scale = new Vector3(1, Math.Max(0.05f, full), 1);
        }
    }
}
