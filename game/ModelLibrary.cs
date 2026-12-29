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
}

/// <summary>
/// Loads original models straight from the user's extracted game files. Model space is mirrored in X on the way,
/// because the original is left-handed and Godot is right-handed.
/// </summary>
public sealed class ModelLibrary
{
    private const float Scale = 1f / 32; // game units per tile

    private readonly RulesFile art;
    private readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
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
                data = Build(XbfModel.Parse(File.ReadAllBytes(file)), player);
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

    private ModelData Build(XbfModel model, int player)
    {
        var parts = new List<ModelPart>();
        Aabb? bounds = null;
        void Add(XbfNode node, int parent, Transform3D above)
        {
            // "?" parts show only in special states such as headlights or being leeched, SLCT is the shape for clicking.
            if (node.Name.StartsWith('?') || node.Name.StartsWith("SLCT", StringComparison.OrdinalIgnoreCase)) return;
            int index = parts.Count;
            // "#" marks helpers: anchors, bones and light positions.
            bool drawn = !node.Name.Contains('#') && node.Faces.Any(f => f.Texture >= 0);
            var part = new ModelPart { Node = node, Parent = parent, Drawn = drawn, Meshes = new ArrayMesh?[Math.Max(1, node.Shapes.Length)] };
            parts.Add(part);
            Transform3D here = above * ToGodot(node.TransformAt(0));
            if (drawn)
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
        material.AlbedoTexture = ImageTexture.CreateFromImage(image);
        if (signs.Contains('!'))
        {
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }
        else if (cutOut || (picture.HasAlpha && signs.Contains('@')))
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
        return material;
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
