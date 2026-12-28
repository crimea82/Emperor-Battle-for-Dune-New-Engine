using System.Buffers.Binary;

namespace Emperor.Assets;

/// <summary>An uncompressed TGA picture as RGBA bytes, top row first. The game uses 8-bit palettes and 16, 24 and 32 bits.</summary>
public sealed record TgaImage(int Width, int Height, byte[] Rgba, bool HasAlpha)
{
    public static TgaImage Parse(byte[] file)
    {
        if (file.Length < 18) throw new InvalidDataException("Not a TGA picture.");
        int type = file[2], bits = file[16], paletteLength = U16(5), paletteBits = file[1] == 1 ? file[7] : 0;
        int width = U16(12), height = U16(14), bytes = bits / 8;
        bool topFirst = (file[17] & 0x20) != 0;
        int palette = 18 + file[0], pixels = palette + (file[1] == 1 ? paletteLength * ((paletteBits + 7) / 8) : 0);
        if (!(type == 2 && bits is 16 or 24 or 32) && !(type == 1 && bits == 8 && paletteBits is 24 or 32))
            throw new InvalidDataException($"Unsupported TGA picture (type {type}, {bits} bits).");
        if (width == 0 || height == 0 || pixels + (long)width * height * bytes > file.Length) throw new InvalidDataException("The TGA picture is cut off.");

        var rgba = new byte[width * height * 4];
        bool alpha = false;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int from = pixels + ((topFirst ? y : height - 1 - y) * width + x) * bytes, to = (y * width + x) * 4;
                int size = bytes;
                if (type == 1)
                {
                    if (file[from] >= paletteLength) throw new InvalidDataException("The TGA picture uses a missing colour.");
                    size = paletteBits / 8;
                    from = palette + file[from] * size;
                }
                if (size == 2)
                {
                    int v = U16(from);
                    (rgba[to], rgba[to + 1], rgba[to + 2], rgba[to + 3]) = (Five(v >> 10), Five(v >> 5), Five(v), 255);
                }
                else
                {
                    (rgba[to], rgba[to + 1], rgba[to + 2]) = (file[from + 2], file[from + 1], file[from]);
                    rgba[to + 3] = size == 4 ? file[from + 3] : (byte)255;
                    alpha |= rgba[to + 3] != 255;
                }
            }
        return new TgaImage(width, height, rgba, alpha);

        int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at));
        static byte Five(int v) => (byte)((v & 31) * 255 / 31);
    }

    /// <summary>Makes magenta, the game's colour for "nothing here", see-through.</summary>
    public TgaImage WithoutMagenta()
    {
        byte[]? result = null;
        for (int i = 0; i < Rgba.Length; i += 4)
        {
            if (Rgba[i] < 250 || Rgba[i + 1] > 5 || Rgba[i + 2] < 250) continue;
            result ??= (byte[])Rgba.Clone();
            result[i] = result[i + 1] = result[i + 2] = result[i + 3] = 0;
        }
        return result == null ? this : this with { Rgba = result, HasAlpha = true };
    }

    /// <summary>Pure blue marks the places that carry the player's colour; how bright it is becomes the shade.</summary>
    public TgaImage WithTeamColour(byte red, byte green, byte blue)
    {
        var result = (byte[])Rgba.Clone();
        for (int i = 0; i < result.Length; i += 4)
        {
            if (result[i] != 0 || result[i + 1] != 0 || result[i + 2] == 0) continue;
            int shade = result[i + 2];
            (result[i], result[i + 1], result[i + 2]) = ((byte)(red * shade / 255), (byte)(green * shade / 255), (byte)(blue * shade / 255));
        }
        return this with { Rgba = result };
    }
}
