using System.Text;
using Emperor.Assets;
using Godot;

namespace Emperor.Game;

/// <summary>One drawable part of a model, shared by everything that uses the model.</summary>
public sealed class ModelPart
{
    public required XbfNode Node { get; init; }
    public required int Parent { get; init; }
    /// <summary>Per shape of the vertex animation, or a single one. Built when first needed.</summary>
    public required ArrayMesh?[] Meshes { get; init; }
    public required bool Drawn { get; init; }
}

public sealed class ModelData
{
    public required XbfModel Model { get; init; }
    public required IReadOnlyList<ModelPart> Parts { get; init; }
    /// <summary>Of the resting model, in tiles.</summary>
    public required Aabb Bounds { get; init; }

    private float? largest;
    /// <summary>Longest side at any moment of the animation, in tiles. Flashes start out tiny and grow.</summary>
    public float LargestSize(ModelLibrary library) => largest ??= Enumerable.Range(0, Model.Animations.TryGetValue("Stationary", out var ranges) ? ranges[0].End + 1 : 1).Max(frame =>
    {
        Aabb? all = null;
        var placed = new Transform3D[Parts.Count];
        for (int i = 0; i < Parts.Count; i++)
        {
            ModelPart part = Parts[i];
            placed[i] = (part.Parent < 0 ? Transform3D.Identity : placed[part.Parent]) * ModelLibrary.ToGodot(part.Node.TransformAt(frame));
            if (!part.Drawn) continue;
            Aabb box = placed[i] * library.MeshOf(part, Model, 0, Math.Max(0, part.Node.ShapeAt(frame))).GetAabb();
            all = all?.Merge(box) ?? box;
        }
        return (all?.GetLongestAxisSize() ?? 0) / 32;
    });
}

/// <param name="Model">Null for flamethrowers.</param>
/// <param name="Trail">Leaves smoke behind.</param>
public sealed record ShotArt(ModelData? Model, bool Trail);

/// <summary>
/// Loads original models straight from the user's extracted game files. Model space is mirrored in X on the way,
/// because the original is left-handed and Godot is right-handed.
/// </summary>
public sealed class ModelLibrary
{
    private const float Scale = 1f / 32; // game units per tile

    private readonly RulesFile art, rules;
    private readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> effectFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModelData?> effectModels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> textureFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string, int, string), ModelData?> models = new();
    private readonly Dictionary<(string, int, bool), StandardMaterial3D> materials = new();

    public static bool Available(string data) =>
        File.Exists(Path.Combine(data, "MODEL0001", "ArtIni.txt")) &&
        new[] { "Units", "Buildings", "Textures" }.All(f => Directory.Exists(Path.Combine(data, "3DDATA0001", f)));

    /// <summary>Everything the art index names, for tests.</summary>
    public IEnumerable<string> Types => art.Sections.Where(s => art.Text(s, "Xaf") != null);

    public ModelLibrary(string data)
    {
        art = RulesFile.Parse(File.ReadAllText(Path.Combine(data, "MODEL0001", "ArtIni.txt"), Encoding.Latin1));
        rules = RulesFile.Parse(File.ReadAllText(Path.Combine(data, "MODEL0001", "Rules.txt"), Encoding.Latin1));
        // Some are in both folders; those in "bullets" are complete, their namesakes only stand for particles.
        foreach (string folder in new[] { "Explosion", "bullets" })
            if (Directory.Exists(Path.Combine(data, "3DDATA0001", folder)))
                foreach (string file in Directory.GetFiles(Path.Combine(data, "3DDATA0001", folder)).Order(StringComparer.Ordinal))
                    if (file.EndsWith(".xbf", StringComparison.OrdinalIgnoreCase)) effectFiles[Path.GetFileNameWithoutExtension(file)] = file;
        foreach (string folder in new[] { "Units", "Buildings" })
            foreach (string file in Directory.GetFiles(Path.Combine(data, "3DDATA0001", folder)))
                files[Path.GetFileName(file)] = file;
        foreach (string file in Directory.GetFiles(Path.Combine(data, "3DDATA0001", "Textures"))) textureFiles[Path.GetFileName(file)] = file;
    }

    /// <summary>The detailed model for a unit or building of the rules, or null if there is none.</summary>
    /// <param name="state">H0 is the detailed, undamaged model; H1 and H2 are damaged, H3 collapses; HC the one that builds itself up.</param>
    public ModelData? For(string type, int player, string state = "H0")
    {
        if (models.TryGetValue((type, player, state), out var known)) return known;
        ModelData? data = null;
        if (art.Has(type) && art.Text(type, "Xaf")?.Trim('"') is { } name && files.TryGetValue($"{name}_{state}.xbf", out string? file))
        {
            try
            {
                XbfModel model = XbfModel.Parse(File.ReadAllBytes(file));
                if (rules.Flag(type, "DustScout") == true && !model.Animations.ContainsKey("Dive")) // in the model, but without names
                {
                    model.Animations["Dive"] = [new(144, 162, 0, 0)];
                    model.Animations["Dive Hold"] = [new(162, 168, 0, 0)];
                    model.Animations["Emerge"] = [new(168, 192, 0, 0)];
                }
                data = Build(model, player);
            }
            catch (InvalidDataException e)
            {
                GD.PushWarning($"{file}: {e.Message}");
            }
        }
        return models[(type, player, state)] = data;
    }

    /// <summary>A plain texture of the original by name, or null if it is missing or broken.</summary>
    public Texture2D? Texture(string name)
    {
        if (Picture(name) is not { } image) return null;
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>The tab of the original's sidebar that something is on: "Buildings", "Units" or "Infantry".</summary>
    public string? SidebarType(string type) => art.Text(type, "SideBarType")?.Trim('"');

    /// <summary>The original's picture of a unit or building in the sidebar.</summary>
    /// <param name="grey">For what cannot be ordered now.</param>
    public Texture2D? Icon(string type, bool grey)
    {
        if (icons.TryGetValue((type, grey), out var known)) return known;
        string? path = art.Has(type) ? art.Text(type, grey ? "IconGrey" : "Icon")?.Trim('"') : null;
        Texture2D? icon = path == null ? null : Texture(path[(path.LastIndexOfAny(['\\', '/']) + 1)..]);
        return icons[(type, grey)] = icon ?? (grey ? Icon(type, false) : null);
    }
    private readonly Dictionary<(string, bool), Texture2D?> icons = new();

    /// <summary>The original's one to three chevrons for promoted units. They are made to glow on black; here the black is see-through.</summary>
    public Texture2D? Chevrons(int level)
    {
        level = Math.Clamp(level, 1, 3);
        if (chevrons.TryGetValue(level, out var known)) return known;
        Image? image = Picture($"!veteran{level - 1}.tga");
        for (int y = 0; y < image?.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
            {
                Color c = image.GetPixel(x, y);
                image.SetPixel(x, y, new Color(c.R, c.G, c.B, Math.Min(1, 2 * Math.Max(c.R, Math.Max(c.G, c.B)))));
            }
        return chevrons[level] = image == null ? null : ImageTexture.CreateFromImage(image);
    }
    private readonly Dictionary<int, Texture2D?> chevrons = new();

    /// <summary>For a player whose colour has changed.</summary>
    public void Forget(int player)
    {
        foreach (var key in models.Keys.Where(k => k.Item2 == player).ToList()) models.Remove(key);
        foreach (var key in materials.Keys.Where(k => k.Item2 == player).ToList()) materials.Remove(key);
    }

    /// <summary>A bullet, flash or explosion by its name in the art index. Null if it has nothing to draw.</summary>
    private ModelData? Effect(string? name)
    {
        if (name == null) return null;
        if (effectModels.TryGetValue(name, out var known)) return known;
        ModelData? data = null;
        string shape = Path.GetFileNameWithoutExtension((art.Text(name, "Xaf") ?? name).Trim('"'));
        if (effectFiles.TryGetValue(shape, out string? file))
        {
            try
            {
                data = Build(XbfModel.Parse(File.ReadAllBytes(file)), -1, everything: true);
                if (!data.Parts.Any(p => p.Drawn)) data = null;
            }
            catch (InvalidDataException e)
            {
                GD.PushWarning($"{file}: {e.Message}");
            }
        }
        return effectModels[name] = data;
    }

    // A weapon carries the name of its gun in the rules, from where the rest can be found.
    private string? BulletOf(string gun) => rules.Text(gun, "Bullet") ?? gun; // a saboteur's bomb has no gun
    public ShotArt Shot(string gun) => new(Effect(BulletOf(gun)), BulletOf(gun) is { } bullet && rules.Text(bullet, "MissileTrail") != null);
    public ModelData? MuzzleFlash(string gun) => Effect(rules.Text(gun, "TurretMuzzleFlash"));
    public ModelData? Hit(string gun) => BulletOf(gun) is { } bullet ? Effect(rules.Text(bullet, "ExplosionType")) : null;
    /// <param name="size">0 is the large one, then medium, small and extra large.</param>
    public ModelData? WormSign(int size) => Effect($"WormSign{size}");
    /// <summary>Picture of what an explosion leaves on the ground. Its model is no more than a flat patch with that on it.</summary>
    public Texture2D? Splat(string name)
    {
        if (splats.TryGetValue(name, out var known)) return known;
        string shape = Path.GetFileNameWithoutExtension((art.Text(name, "Xaf") ?? name).Trim('"'));
        Image? image = null;
        try
        {
            if (effectFiles.TryGetValue(shape, out string? file) && XbfModel.Parse(File.ReadAllBytes(file)).Textures.FirstOrDefault() is { } picture) image = Picture(picture);
        }
        catch (InvalidDataException e)
        {
            GD.PushWarning($"{shape}: {e.Message}");
        }
        return splats[name] = image == null ? null : ImageTexture.CreateFromImage(image);
    }
    private readonly Dictionary<string, Texture2D?> splats = new();
    /// <summary>What hovers over a unit that has lost its mind or its courage.</summary>
    public ModelData? Mood(string type, bool mad) => Effect(rules.Text(type, mad ? "ChaosEffect" : "HawkEffect"));
    /// <summary>What rises from the palace when it uses its weapon; a missile has none.</summary>
    public ModelData? Beam(string special) => rules.List(special, "Resource").ToList() is { Count: > 1 } effects ? Effect(effects[0]) : null;
    public ModelData? ExplosionOf(string type) => Effect(rules.Text(type, "ExplosionType"));

    private Effects? effects;
    public Effects Effects => effects ??= new Effects(this);

    public Image? Picture(string name)
    {
        if (!textureFiles.TryGetValue(name, out string? file)) return null;
        try
        {
            TgaImage picture = TgaImage.Parse(File.ReadAllBytes(file));
            return Image.CreateFromData(picture.Width, picture.Height, false, Image.Format.Rgba8, picture.Rgba);
        }
        catch (InvalidDataException e)
        {
            GD.PushWarning($"{file}: {e.Message}");
            return null;
        }
    }

    private static readonly string[] WormParts = ["?worm", "?jaw", "?sandymouth"];

    /// <param name="everything">Effects consist of what is hidden in other models.</param>
    private ModelData Build(XbfModel model, int player, bool everything = false)
    {
        var parts = new List<ModelPart>();
        Aabb? bounds = null;
        bool hasWorm = model.Nodes.Any(HasWorm);
        static bool HasWorm(XbfNode node) => node.Name.StartsWith(WormParts[0], StringComparison.OrdinalIgnoreCase) || node.Children.Any(HasWorm);
        void Add(XbfNode node, int parent, Transform3D above)
        {
            // "?" parts show only in special states such as headlights, SLCT is the shape for clicking. Worms count as such a state too, but are all there is to see.
            bool shield = !everything && (node.Name.Contains(ModelView.ShieldPart, StringComparison.OrdinalIgnoreCase) || node.Name.Contains(ModelView.LarvaPart, StringComparison.OrdinalIgnoreCase));
            bool worm = WormParts.Any(w => node.Name.StartsWith(w, StringComparison.OrdinalIgnoreCase));
            if (hasWorm && node.Name == "Box01") return; // left behind by the modellers
            if (!everything && !shield && !worm && (node.Name.StartsWith('?') || node.Name.StartsWith("SLCT", StringComparison.OrdinalIgnoreCase))) return;
            int index = parts.Count;
            // "#" marks helpers: anchors, bones and light positions.
            bool drawn = !node.Name.Contains('#') && node.Faces.Any(f => f.Texture >= 0);
            var part = new ModelPart { Node = node, Parent = parent, Drawn = drawn, Meshes = new ArrayMesh?[Math.Max(1, node.Shapes.Length)] };
            parts.Add(part);
            Transform3D here = above * ToGodot(node.TransformAt(0));
            if (drawn && !shield)
            {
                var box = here * MeshOf(part, model, player, 0).GetAabb();
                bounds = bounds?.Merge(box) ?? box;
            }
            foreach (XbfNode child in node.Children) Add(child, index, here);
        }
        foreach (XbfNode node in model.Nodes) Add(node, -1, Transform3D.Identity);
        Aabb b = bounds ?? new Aabb(Vector3.Zero, Vector3.One * 32);
        return new ModelData { Model = model, Parts = parts, Bounds = new Aabb(b.Position * Scale, b.Size * Scale) };
    }

    /// <summary>Called when a model reaches a frame that has a sound.</summary>
    public Action<Vector3, string>? Cued { get; set; }

    /// <summary>What a gun sounds like: its own name or that of a joint further on.</summary>
    public string? GunSound(string gun, Func<string, bool> exists)
    {
        string? joint = gun;
        for (int depth = 0; joint != null && depth < 8; depth++, joint = rules.Text(joint, "TurretNextJoint"))
            if (exists(joint)) return joint;
        return null;
    }

    public ArrayMesh MeshOf(ModelPart part, XbfModel model, int player, int shape)
    {
        if (part.Meshes[shape] is { } ready) return ready;
        XbfVertex[] vertices = part.Node.Shapes.Length > 0 ? part.Node.Shapes[shape] : part.Node.Vertices;
        var mesh = new ArrayMesh();
        foreach (var group in part.Node.Faces.Where(f => f.Texture >= 0).GroupBy(f => (f.Texture, f.OneSided)))
        {
            int count = group.Count() * 3, at = 0;
            Vector3[] points = new Vector3[count], normals = new Vector3[count];
            var uvs = new Vector2[count];
            foreach (XbfFace f in group)
                foreach (var (corner, uv) in new[] { (f.A, f.UvA), (f.B, f.UvB), (f.C, f.UvC) }) // clockwise in both conventions
                {
                    points[at] = Mirror(vertices[corner].Position);
                    normals[at] = Mirror(vertices[corner].Normal);
                    if (!points[at].IsFinite()) points[at] = Vector3.Zero; // a few original files contain junk
                    if (!normals[at].IsFinite() || normals[at].LengthSquared() < 0.01f) normals[at] = Vector3.Up;
                    normals[at] = normals[at].Normalized();
                    uvs[at++] = new Vector2(uv.X, uv.Y);
                }
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = points;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            string texture = group.Key.Texture < model.Textures.Count ? model.Textures[group.Key.Texture] : "";
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, MaterialOf(texture, player, group.Key.OneSided));
        }
        return part.Meshes[shape] = mesh;
    }

    private StandardMaterial3D MaterialOf(string name, int player, bool oneSided)
    {
        // The signs in front of a texture's name say how to draw it: = team colour, ! glow, @ see-through.
        string signs = string.Concat(name.TakeWhile(c => !char.IsAsciiLetterOrDigit(c) && c != '_'));
        bool hologram = name.StartsWith("eagle", StringComparison.OrdinalIgnoreCase); // the hawk strike's: light, but without the sign for it
        if (!signs.Contains('=')) player = -1;
        if (materials.TryGetValue((name, player, oneSided), out var known)) return known;
        var material = new StandardMaterial3D
        {
            CullMode = oneSided ? BaseMaterial3D.CullModeEnum.Back : BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.85f,
            MetallicSpecular = 0.2f,
        };
        materials[(name, player, oneSided)] = material;
        if (!textureFiles.TryGetValue(name, out string? file))
        {
            material.AlbedoColor = new Color(0.5f, 0.5f, 0.5f);
            return material;
        }
        TgaImage picture;
        bool cutOut;
        try
        {
            TgaImage original = TgaImage.Parse(File.ReadAllBytes(file));
            picture = original.WithoutMagenta();
            cutOut = picture != original;
        }
        catch (InvalidDataException e)
        {
            GD.PushWarning($"{file}: {e.Message}");
            return material;
        }
        if (player >= 0)
        {
            Color c = EntityView.PlayerColours[player % EntityView.PlayerColours.Length];
            picture = picture.WithTeamColour((byte)c.R8, (byte)c.G8, (byte)c.B8);
        }
        var image = Image.CreateFromData(picture.Width, picture.Height, false, Image.Format.Rgba8, picture.Rgba);
        image.GenerateMipmaps();
        if (hologram || signs.Contains('!'))
        {
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            if (hologram) image.Convert(Image.Format.Rgb8); // the beams' alpha is all zero
        }
        else if (cutOut || (picture.HasAlpha && signs.Contains('@')))
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
        material.AlbedoTexture = ImageTexture.CreateFromImage(image);
        return material;
    }

    private List<Material>? shimmer;

    /// <summary>The frames of the film that covers our own hidden units; the original's textures, if they are there.</summary>
    public IReadOnlyList<Material> Shimmer
    {
        get
        {
            if (shimmer != null) return shimmer;
            shimmer = new();
            for (int i = 0; textureFiles.ContainsKey($"hackedstealth{i}.tga"); i++) shimmer.Add(SeeThrough(MaterialOf($"hackedstealth{i}.tga", -1, false)));
            if (shimmer.Count == 0) shimmer.Add(SeeThrough(new StandardMaterial3D { AlbedoColor = new Color(0.6f, 0.8f, 0.8f, 0.4f) }));
            return shimmer;
            static StandardMaterial3D SeeThrough(StandardMaterial3D material)
            {
                material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                return material;
            }
        }
    }

    private readonly Dictionary<Material, IReadOnlyList<Material>> flipbooks = new();

    /// <summary>
    /// Glowing textures that are numbered from 0 are the frames of a film, of which models name only the first.
    /// Null if this is not one.
    /// </summary>
    public IReadOnlyList<Material>? Film(Material first)
    {
        if (flipbooks.TryGetValue(first, out var known)) return known.Count > 1 ? known : null;
        var frames = new List<Material> { first };
        var (name, player, oneSided) = materials.First(m => m.Value == first).Key;
        if (name.Contains('!') && name.EndsWith("0.tga", StringComparison.OrdinalIgnoreCase))
            for (int i = 1; textureFiles.ContainsKey($"{name[..^5]}{i}.tga"); i++)
                frames.Add(MaterialOf($"{name[..^5]}{i}.tga", player, oneSided));
        flipbooks[first] = frames;
        return frames.Count > 1 ? frames : null;
    }

    private static Vector3 Mirror(System.Numerics.Vector3 v) => new(-v.X, v.Y, v.Z);

    public static Transform3D ToGodot(System.Numerics.Matrix4x4 m)
    {
        var t = new Transform3D(
            new Basis(new Vector3(m.M11, -m.M12, -m.M13), new Vector3(-m.M21, m.M22, m.M23), new Vector3(-m.M31, m.M32, m.M33)),
            new Vector3(-m.M41, m.M42, m.M43));
        return t.IsFinite() ? t : Transform3D.Identity;
    }

    public ModelView Show(ModelData data, int player) => new(this, data, player) { Scale = Vector3.One * Scale };
}
