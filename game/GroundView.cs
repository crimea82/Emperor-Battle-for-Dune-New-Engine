using Emperor.Assets;
using Emperor.Sim;
using Godot;
using GridMap = Emperor.Sim.GridMap;

namespace Emperor.Game;

/// <summary>The original terrain mesh with the original textures, tint, shading and light, and spice painted on top.</summary>
public partial class GroundView : MeshInstance3D
{
    /// <summary>
    /// Calculates with the original's plain colour values. The mesh's own light is in the shade
    /// picture, so Godot's sun only adds the shadows of units and buildings.
    /// </summary>
    private const string Code = """
        shader_type spatial;
        render_mode ambient_light_disabled, specular_disabled, cull_back;
        uniform sampler2D ground : repeat_enable, filter_linear_mipmap_anisotropic;
        uniform sampler2D tint : repeat_disable, filter_linear_mipmap;
        uniform sampler2D shade : repeat_disable, filter_linear_mipmap;
        uniform sampler2D spice : repeat_disable, filter_linear;
        uniform sampler2D spice_texture : repeat_enable, filter_linear_mipmap;
        uniform sampler2D seen : repeat_disable, filter_linear, hint_default_white;
        uniform vec3 ambient;
        uniform vec3 sun;
        uniform vec2 map_size;
        varying vec2 at;

        void vertex() {
            at = VERTEX.xz;
        }

        void fragment() {
            vec4 t = texture(tint, at / 256.0);
            float lit = 1.0 - texture(shade, at / 256.0).r;
            vec3 colour = texture(ground, UV).rgb * mix(vec3(1.0), t.rgb, t.a);
            vec4 grain = texture(spice_texture, at / 4.0);
            float amount = texture(spice, at / map_size).r;
            float cover = smoothstep(0.25, 0.75, amount + (t.a - 0.4) * 0.3 + grain.a * 0.8);
            colour = mix(colour, grain.rgb * vec3(1.25, 1.1, 1.0), cover * 0.65);
            colour *= (ambient + sun * lit) * texture(seen, at / map_size).r;
            // The Compatibility renderer works in plain colour values like the original; the others are linear.
            if (!OUTPUT_IS_SRGB) colour = mix(colour / 12.92, pow((colour + 0.055) / 1.055, vec3(2.4)), step(0.04045, colour));
            ALBEDO = colour;
            ROUGHNESS = 1.0;
        }

        void light() {
            DIFFUSE_LIGHT += vec3(mix(0.35, 1.0, ATTENUATION));
        }
        """;

    private static Shader? shader;
    private readonly GridMap? map;
    private readonly byte[] spiceBytes = [];
    private readonly ImageTexture? spiceTexture;
    private readonly int fullTile = 1;

    public GroundView() { }

    /// <param name="texture">Finds an original texture by name.</param>
    public GroundView(GridMap map, MapGround ground, Func<string, Texture2D?> texture)
    {
        this.map = map;
        spiceBytes = new byte[map.CellCount];
        for (int i = 0; i < map.CellCount; i++) fullTile = Math.Max(fullTile, map.SpiceAt(map.CellAt(i)));
        spiceTexture = ImageTexture.CreateFromImage(SpiceImage());
        Mesh = Build(ground, texture);
        CastShadow = ShadowCastingSetting.Off; // hills already have their shadows in the shade picture
    }

    private byte[]? seenBytes;
    private ImageTexture? seenTexture;

    /// <summary>How bright a tile has become, 0 to 255; for tests.</summary>
    public int BrightnessAt(Cell c) => seenBytes?[map!.Index(c)] ?? 255;

    /// <summary>Darkens what the player has not seen, and dims what is out of sight. Changes bit by bit from call to call, except for the first.</summary>
    public void ShowSight(World world, int player)
    {
        bool changed = seenBytes == null;
        byte[] now = seenBytes ??= new byte[map!.CellCount];
        for (int i = 0; i < now.Length; i++)
        {
            Cell c = map!.CellAt(i);
            int wanted = world.IsVisible(player, c) ? 255 : world.IsExplored(player, c) ? Remembered : 0;
            int next = seenTexture == null ? wanted : now[i] + Math.Clamp(wanted - now[i], -FadeStep, FadeStep);
            changed |= next != now[i];
            now[i] = (byte)next;
        }
        if (!changed) return;
        var picture = Image.CreateFromData(map!.Width, map.Height, false, Image.Format.R8, now);
        if (seenTexture != null)
        {
            seenTexture.Update(picture);
            return;
        }
        seenTexture = ImageTexture.CreateFromImage(picture);
        for (int s = 0; s < Mesh.GetSurfaceCount(); s++) ((ShaderMaterial)Mesh.SurfaceGetMaterial(s)).SetShaderParameter("seen", seenTexture);
    }

    public const int Remembered = 115;
    private const int FadeStep = 32; // per tick

    private Image SpiceImage()
    {
        for (int i = 0; i < spiceBytes.Length; i++)
        {
            int amount = map!.SpiceAt(map.CellAt(i));
            spiceBytes[i] = amount == 0 ? (byte)0 : (byte)(110 + 145 * Math.Min(amount, fullTile) / fullTile);
        }
        return Image.CreateFromData(map!.Width, map.Height, false, Image.Format.R8, spiceBytes);
    }

    public void RefreshSpice() => spiceTexture?.Update(SpiceImage());

    private ArrayMesh Build(MapGround ground, Func<string, Texture2D?> texture)
    {
        shader ??= new Shader { Code = Code };
        ImageTexture Picture(byte[] data, Image.Format format)
        {
            var image = Image.CreateFromData(MapGround.Size, MapGround.Size, false, format, data);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }
        ImageTexture tint = Picture(ground.Tint, Image.Format.Rgba8), shade = Picture(ground.Shade, Image.Format.R8);
        Texture2D? spice = texture("spicetga_32.tga");

        var mesh = new ArrayMesh();
        foreach (var part in ground.Mesh.AllNodes.SelectMany(n => n.Faces.Select(f => (Node: n, Face: f))).Where(p => p.Face.Texture >= 0).GroupBy(p => p.Face.Texture))
        {
            int count = part.Count() * 3, i = 0;
            var points = new Vector3[count];
            var normals = new Vector3[count];
            var uvs = new Vector2[count];
            foreach (var (node, f) in part)
                foreach (var (corner, uv) in new[] { (f.A, f.UvA), (f.B, f.UvB), (f.C, f.UvC) })
                {
                    // Mirrored from left-handed to right-handed, which also puts the first row of tiles at the top.
                    var p = System.Numerics.Vector3.Transform(node.Vertices[corner].Position, node.Transform) / 32f;
                    points[i] = new Vector3(p.X, p.Y, -p.Z);
                    normals[i] = Vector3.Up;
                    uvs[i++] = new Vector2(uv.X, uv.Y);
                }
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = points;
            arrays[(int)Godot.Mesh.ArrayType.Normal] = normals;
            arrays[(int)Godot.Mesh.ArrayType.TexUV] = uvs;
            mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);

            var material = new ShaderMaterial { Shader = shader };
            string name = part.Key < ground.Mesh.Textures.Count ? ground.Mesh.Textures[part.Key] : "";
            if (texture(name) is { } picture) material.SetShaderParameter("ground", picture);
            material.SetShaderParameter("tint", tint);
            material.SetShaderParameter("shade", shade);
            material.SetShaderParameter("spice", spiceTexture!);
            if (spice != null) material.SetShaderParameter("spice_texture", spice);
            material.SetShaderParameter("ambient", ToGodot(ground.Light.GroundAmbient));
            material.SetShaderParameter("sun", ToGodot(ground.Light.GroundSun));
            material.SetShaderParameter("map_size", new Vector2(map!.Width, map.Height));
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        }
        return mesh;
    }

    private static Vector3 ToGodot(System.Numerics.Vector3 colour) => new Vector3(colour.X, colour.Y, colour.Z) / 255f;
}
