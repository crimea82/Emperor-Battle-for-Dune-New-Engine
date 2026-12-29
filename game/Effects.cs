using Godot;

namespace Emperor.Game;

/// <summary>Flames and smoke, made from the original's pictures. How they move and how big they are is ours.</summary>
public sealed class Effects(ModelLibrary library)
{
    private const int FireFrames = 12;
    private Mesh? fire, smoke;

    /// <summary>Whether a helper point of an original model marks a place that burns.</summary>
    public static bool Burns(string point) => StartsWith(point, "#fire", "#flame");
    public static bool Smokes(string point) => StartsWith(point, "#smok", "#chim");
    private static bool StartsWith(string point, params string[] names) => names.Any(n => point.StartsWith(n, StringComparison.OrdinalIgnoreCase));

    public CpuParticles3D Flame(float size) => new()
    {
        Mesh = fire ??= Quad(FireSheet(), FireFrames, BaseMaterial3D.BlendModeEnum.Add),
        Amount = 4,
        Lifetime = 0.8,
        Preprocess = 0.8,
        Direction = Vector3.Up,
        Spread = 8,
        InitialVelocityMin = 0.2f * size,
        InitialVelocityMax = 0.5f * size,
        Gravity = Vector3.Zero,
        ScaleAmountMin = 0.8f * size,
        ScaleAmountMax = 1.3f * size,
        AnimSpeedMin = 1,
        AnimSpeedMax = 1,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    /// <summary>One burst of a flamethrower.</summary>
    public CpuParticles3D Jet(Vector3 way)
    {
        CpuParticles3D jet = Flame(1.1f);
        jet.Amount = 16;
        jet.Lifetime = 0.45;
        jet.Preprocess = 0;
        jet.OneShot = true;
        jet.Explosiveness = 0.2f;
        jet.Direction = way.Normalized();
        jet.Spread = 5;
        jet.InitialVelocityMin = jet.InitialVelocityMax = way.Length() / 0.4f;
        jet.Finished += jet.QueueFree;
        return jet;
    }

    /// <param name="shade">0 = black, 1 = white.</param>
    public CpuParticles3D Smoke(float size, float shade)
    {
        var fade = new Gradient { Offsets = [0f, 0.2f, 1f], Colors = [new Color(shade, shade, shade, 0f), new Color(shade, shade, shade, 0.45f), new Color(shade, shade, shade, 0f)] };
        var growth = new Curve();
        growth.AddPoint(new Vector2(0, 0.35f));
        growth.AddPoint(new Vector2(1, 1));
        return new CpuParticles3D
        {
            Mesh = smoke ??= Quad(SmokePuff(), 1, BaseMaterial3D.BlendModeEnum.Mix),
            Amount = 7,
            Lifetime = 2.8,
            Preprocess = 2.8,
            Direction = new Vector3(0.25f, 1, 0.1f), // a little wind
            Spread = 6,
            InitialVelocityMin = 0.6f * size,
            InitialVelocityMax = 0.9f * size,
            Gravity = Vector3.Zero,
            ScaleAmountMin = 1.1f * size,
            ScaleAmountMax = 1.7f * size,
            ScaleAmountCurve = growth,
            ColorRamp = fade,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private static QuadMesh Quad(Texture2D? picture, int frames, BaseMaterial3D.BlendModeEnum blend) => new()
    {
        Size = Vector2.One,
        Material = new StandardMaterial3D
        {
            AlbedoTexture = picture,
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = blend,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
            ParticlesAnimHFrames = frames,
            ParticlesAnimVFrames = 1,
            ParticlesAnimLoop = false,
        },
    };

    /// <summary>The original keeps the frames in separate files; particles want them side by side.</summary>
    private Texture2D? FireSheet()
    {
        Image? sheet = null;
        for (int i = 0; i < FireFrames; i++)
        {
            if (library.Picture($"!%01fire{i}.tga") is not { } frame) return null;
            sheet ??= Image.CreateEmpty(frame.GetWidth() * FireFrames, frame.GetHeight(), false, Image.Format.Rgba8);
            sheet.BlitRect(frame, new Rect2I(Vector2I.Zero, frame.GetSize()), new Vector2I(i * frame.GetWidth(), 0));
        }
        return ImageTexture.CreateFromImage(sheet);
    }

    /// <summary>The picture is light on black, for adding; dark smoke needs the brightness as opacity instead.</summary>
    private Texture2D? SmokePuff()
    {
        if (library.Picture("!Psmoke0.tga") is not { } puff) return null;
        for (int y = 0; y < puff.GetHeight(); y++)
            for (int x = 0; x < puff.GetWidth(); x++)
                puff.SetPixel(x, y, new Color(1, 1, 1, puff.GetPixel(x, y).Luminance));
        return ImageTexture.CreateFromImage(puff);
    }
}
