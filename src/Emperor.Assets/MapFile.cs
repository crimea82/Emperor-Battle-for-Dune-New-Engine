using System.Buffers.Binary;
using System.Text;

namespace Emperor.Assets;

public sealed record MapBuilding(string Name, int X, int Y, int Owner);

/// <summary>
/// The gameplay part of a map's test.xbf: tagged records in front of the terrain mesh.
/// Format knowledge from CorrinoEngine's MapXbf.cs (GPL-3.0).
/// </summary>
public sealed class MapFile
{
    private const uint TagPrefix = 0xA0000000;

    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>Terrain type per tile, row by row, numbered as in Rules.txt [TerrainTypes].</summary>
    public byte[] Tiles { get; private set; } = [];
    public byte[] Spice { get; private set; } = [];
    /// <summary>Ground height per tile corner, (Width + 1) * (Height + 1), in game units of 1/32 tile.</summary>
    public float[] Heights { get; private set; } = [];

    /// <summary>The middle of each tile, for <see cref="Emperor.Sim.GridMap"/>. Empty if the map has no heights.</summary>
    public int[] TileHeights()
    {
        if (Heights.Length == 0) return [];
        var middle = new int[Width * Height];
        for (int i = 0; i < middle.Length; i++)
        {
            int c = i / Width * (Width + 1) + i % Width;
            middle[i] = (int)MathF.Round((Heights[c] + Heights[c + 1] + Heights[c + Width + 1] + Heights[c + Width + 2]) / 4 * Emperor.Sim.World.CellSize / 32);
        }
        return middle;
    }
    /// <summary>Named points such as "Resource/Spice", in tiles.</summary>
    public Dictionary<string, List<(int X, int Y)>> Markers { get; } = [];
    public IReadOnlyList<(int X, int Y)> StartPositions =>
        Markers.Where(m => m.Key.StartsWith("Base/")).SelectMany(m => m.Value).ToList();
    public List<(int X, int Y)> SpiceMounds { get; } = [];
    public List<MapBuilding> Buildings { get; } = [];
    /// <summary>Records that are not understood yet, by id.</summary>
    public Dictionary<int, byte[]> Unknown { get; } = [];
    /// <summary>Where the terrain mesh starts in the file.</summary>
    public int MeshOffset { get; private set; }

    public static MapFile Parse(byte[] file)
    {
        if (file.Length < 16 || Int(file, 0) != 1) throw new InvalidDataException("Not a map file, or an unknown version.");
        try
        {
            return ParseRecords(file);
        }
        catch (ArgumentOutOfRangeException e)
        {
            throw new InvalidDataException("A map record ends too early.", e);
        }
    }

    private static MapFile ParseRecords(byte[] file)
    {
        int end = Int(file, 4);
        if (end < 8 || end > file.Length - 8) throw new InvalidDataException("The map's records run past the end of the file.");

        var map = new MapFile { MeshOffset = end + 8 };
        for (int at = 8; at < end;)
        {
            if (at + 8 > end) throw new InvalidDataException("Truncated map record.");
            uint tag = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
            int length = Int(file, at + 4);
            if ((tag & 0xFFFFFF00) != TagPrefix || length < 0 || length > end - at - 8)
                throw new InvalidDataException($"Bad map record at offset {at}.");
            map.Record((int)(tag & 0xFF), file.AsSpan(at + 8, length));
            at += 8 + length;
        }
        int size = map.Width * map.Height;
        if (size <= 0 || map.Tiles.Length != size || (map.Spice.Length != size && map.Spice.Length != 0))
            throw new InvalidDataException("The map's tiles do not match its size.");
        if (map.Heights.Length != 0 && map.Heights.Length != (map.Width + 1) * (map.Height + 1))
            throw new InvalidDataException("The map's heights do not match its size.");
        return map;
    }

    private void Record(int id, ReadOnlySpan<byte> data)
    {
        switch (id)
        {
            case 0x01 when data.Length % 4 == 0:
                Heights = new float[data.Length / 4];
                for (int i = 0; i < Heights.Length; i++) Heights[i] = BinaryPrimitives.ReadSingleLittleEndian(data[(i * 4)..]);
                break;
            case 0x05: ReadMarkers(data); break;
            case 0x02 when data.Length == 8:
                (Width, Height) = (Int(data, 0), Int(data, 4));
                if (Width is <= 0 or > 4096 || Height is <= 0 or > 4096) throw new InvalidDataException("Unreasonable map size.");
                break;
            case 0x03: Tiles = data.ToArray(); break;
            case 0x04: Spice = data.ToArray(); break;
            case 0x07: ReadBuildings(data); break;
            case 0x09 when data.Length % 8 == 0:
                for (int i = 0; i < data.Length; i += 8) SpiceMounds.Add((Int(data, i), Int(data, i + 4)));
                break;
            default: Unknown[id] = data.ToArray(); break;
        }
    }

    /// <summary>Groups of lists of points. Names are 20 bytes with junk after the terminator. Some maps have more data behind it.</summary>
    private void ReadMarkers(ReadOnlySpan<byte> data)
    {
        const int nameSize = 20, pointSize = 20;
        int at = 4;
        for (int groups = Int(data, 0); groups > 0; groups--)
        {
            string group = Name(data, at);
            int lists = Int(data, at + nameSize);
            at += nameSize + 4;
            for (; lists > 0; lists--)
            {
                var points = Markers[$"{group}/{Name(data, at)}"] = [];
                int count = Int(data, at + nameSize);
                at += nameSize + 4;
                for (; count > 0; count--, at += pointSize)
                    points.Add((Tile(data, at + 4), Tile(data, at + 12)));
            }
        }

        static int Tile(ReadOnlySpan<byte> data, int at) => (int)Math.Floor(BinaryPrimitives.ReadDoubleLittleEndian(data[at..]) / 32);
        static string Name(ReadOnlySpan<byte> data, int at)
        {
            ReadOnlySpan<byte> name = data.Slice(at, nameSize);
            int end = name.IndexOf((byte)0);
            return Encoding.Latin1.GetString(end < 0 ? name : name[..end]);
        }
    }

    private void ReadBuildings(ReadOnlySpan<byte> data)
    {
        int count = Int(data, 0), at = 4;
        for (int i = 0; i < count; i++)
        {
            int length = data[at..].IndexOf((byte)0);
            if (length < 0 || at + length + 13 > data.Length) throw new InvalidDataException("Truncated map building.");
            string name = Encoding.Latin1.GetString(data.Slice(at, length));
            at += length + 1;
            Buildings.Add(new MapBuilding(name, Short(data, at), Short(data, at + 4), Short(data, at + 2)));
            at += 12;
        }
    }

    private static int Int(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data[at..]);
    private static short Short(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt16LittleEndian(data[at..]);
}
