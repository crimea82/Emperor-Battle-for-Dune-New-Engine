using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace Emperor.Assets;

/// <summary>
/// The lights of a map (test.lit): text with the direction towards the sun, then ambient and sun colour (0-255) for
/// things on the ground, then the same for the ground itself, which some files leave out.
/// </summary>
public sealed record MapLight(Vector3 ToSun, Vector3 Ambient, Vector3 Sun, Vector3 GroundAmbient, Vector3 GroundSun)
{
    public static MapLight Parse(string text)
    {
        var n = new List<float>();
        foreach (string word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                throw new InvalidDataException($"The map's lights contain \"{word}\".");
            n.Add(value);
        }
        if (n.Count < 9) throw new InvalidDataException("The map's lights are incomplete.");
        Vector3 At(int i) => new(n[i], n[i + 1], n[i + 2]);
        if (At(0) == Vector3.Zero) throw new InvalidDataException("The map's sun has no direction.");
        int ground = n.Count >= 15 ? 9 : 3;
        return new MapLight(Vector3.Normalize(At(0)), At(3), At(6), At(ground), At(ground + 3));
    }
}

/// <summary>
/// The look of a map's ground. The terrain mesh in test.xbf has ordinary repeating textures; on top come two pictures
/// of 2048 x 2048 pixels, 8 per tile, starting at the map's first tile:
/// colour = texture * mix(white, Tint.rgb, Tint.a) * (ambient + sun * (1 - Shade)).
/// Found by comparing with test.CPF, the finished ground at one pixel per tile. Block order of the tint from CorrinoEngine (GPL-3.0).
/// </summary>
public sealed class MapGround
{
    public const int Size = 2048;
    public const int PixelsPerTile = 8;
    private const int Blocks = 8, BlockSize = Size / Blocks; // the tint is stored as 8 x 8 separate pictures

    /// <summary>X as in the map, Y up, rows of tiles towards -Z; 32 units per tile.</summary>
    public required XbfModel Mesh { get; init; }
    /// <summary>RGBA, first row first.</summary>
    public required byte[] Tint { get; init; }
    /// <summary>One byte per pixel, 0 = facing the sun.</summary>
    public required byte[] Shade { get; init; }
    public required MapLight Light { get; init; }

    /// <summary>Reads the ground of a map folder, or returns null when files are missing.</summary>
    public static MapGround? Load(string folder)
    {
        var files = Directory.GetFiles(folder).ToDictionary(f => Path.GetFileName(f).ToLowerInvariant());
        if (!files.TryGetValue("test.xbf", out string? mesh) || !files.TryGetValue("test.cpt", out string? tint) ||
            !files.TryGetValue("texture.dat", out string? shade) || !files.TryGetValue("test.lit", out string? light)) return null;
        byte[] shades = File.ReadAllBytes(shade);
        if (shades.Length != Size * Size) throw new InvalidDataException("The map's shade picture has the wrong size.");
        return new MapGround
        {
            Mesh = XbfModel.Parse(File.ReadAllBytes(mesh)),
            Tint = ReadTint(File.ReadAllBytes(tint)),
            Shade = shades,
            Light = MapLight.Parse(File.ReadAllText(light)),
        };
    }

    public static byte[] ReadTint(byte[] file)
    {
        if (file.Length != Size * Size + 8 || BinaryPrimitives.ReadInt32LittleEndian(file) != Size || BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4)) != Size)
            throw new InvalidDataException("The map's tint picture has the wrong size.");
        var rgba = new byte[Size * Size * 4];
        for (int i = 0; i < Blocks * Blocks; i++)
            DecodeDxt3(file.AsSpan(8 + i * BlockSize * BlockSize, BlockSize * BlockSize), BlockSize, rgba, Size, i % Blocks * BlockSize, i / Blocks * BlockSize);
        return rgba;
    }

    /// <summary>Decodes a square DXT3 picture into a part of a larger RGBA one.</summary>
    public static void DecodeDxt3(ReadOnlySpan<byte> data, int size, byte[] target, int targetWidth, int left, int top)
    {
        Span<int> colours = stackalloc int[12];
        for (int block = 0; block < size * size / 16; block++)
        {
            ReadOnlySpan<byte> b = data.Slice(block * 16, 16);
            ulong alpha = BinaryPrimitives.ReadUInt64LittleEndian(b);
            uint picks = BinaryPrimitives.ReadUInt32LittleEndian(b[12..]);
            for (int i = 0; i < 2; i++)
            {
                int v = BinaryPrimitives.ReadUInt16LittleEndian(b[(8 + 2 * i)..]);
                (colours[3 * i], colours[3 * i + 1], colours[3 * i + 2]) = ((v >> 11) * 255 / 31, (v >> 5 & 63) * 255 / 63, (v & 31) * 255 / 31);
            }
            for (int c = 0; c < 3; c++)
            {
                colours[6 + c] = (2 * colours[c] + colours[3 + c]) / 3;
                colours[9 + c] = (colours[c] + 2 * colours[3 + c]) / 3;
            }
            int x0 = left + block % (size / 4) * 4, y0 = top + block / (size / 4) * 4;
            for (int i = 0; i < 16; i++)
            {
                int to = ((y0 + i / 4) * targetWidth + x0 + i % 4) * 4, pick = (int)(picks >> (2 * i) & 3) * 3;
                (target[to], target[to + 1], target[to + 2]) = ((byte)colours[pick], (byte)colours[pick + 1], (byte)colours[pick + 2]);
                target[to + 3] = (byte)((int)(alpha >> (4 * i) & 15) * 17);
            }
        }
    }
}
