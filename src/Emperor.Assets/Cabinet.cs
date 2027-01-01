using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Emperor.Assets;

/// <summary>
/// Unpacks a Microsoft cabinet whose folders are stored or compressed with MSZIP, like the one on the original's first disc.
/// Written from Microsoft's description of the format.
/// </summary>
public sealed class Cabinet
{
    private const int Window = 32768;
    private readonly byte[] data;
    private readonly int dataReserve;
    private readonly List<(int Start, int Blocks, int Method)> folders = new();
    private readonly Dictionary<int, byte[]> unpacked = new();
    private readonly Dictionary<string, (int Folder, int Offset, int Size)> files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Paths such as "data/Sfx/Sfx.txt".</summary>
    public IReadOnlyCollection<string> Files => files.Keys;

    public Cabinet(byte[] data)
    {
        this.data = data;
        if (data.Length < 36 || Encoding.ASCII.GetString(data, 0, 4) != "MSCF") throw new InvalidDataException("Not a cabinet.");
        int at = (int)Number(16), folderCount = Short(26), fileCount = Short(28), flags = Short(30), next = 36, folderReserve = 0;
        if ((flags & 3) != 0) throw new InvalidDataException("The cabinet is one of several.");
        if ((flags & 4) != 0)
        {
            next += 4 + Short(36);
            folderReserve = Byte(38);
            dataReserve = Byte(39);
        }
        for (int i = 0; i < folderCount; i++, next += 8 + folderReserve) folders.Add(((int)Number(next), Short(next + 4), Short(next + 6) & 15));
        for (int i = 0; i < fileCount; i++)
        {
            int size = (int)Number(at), offset = (int)Number(at + 4), folder = Short(at + 8), name = at + 16, end = name;
            while (Byte(end) != 0) end++;
            if (folder >= folders.Count || size < 0 || offset < 0) throw Damaged();
            files.TryAdd(Encoding.Latin1.GetString(data, name, end - name).Replace('\\', '/').TrimStart('/'), (folder, offset, size));
            at = end + 1;
        }
    }

    private static InvalidDataException Damaged(Exception? inner = null) => new("The cabinet is damaged.", inner);
    private byte Byte(int at) => at >= 0 && at < data.Length ? data[at] : throw Damaged();
    private int Short(int at) => at >= 0 && at <= data.Length - 2 ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at)) : throw Damaged();
    private uint Number(int at) => at >= 0 && at <= data.Length - 4 ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at)) : throw Damaged();

    /// <summary>Null if there is no such file. Upper and lower case do not matter.</summary>
    public byte[]? Read(string path)
    {
        if (!files.TryGetValue(path, out var file)) return null;
        if (!unpacked.TryGetValue(file.Folder, out byte[]? folder)) unpacked[file.Folder] = folder = Unpack(folders[file.Folder]);
        if ((long)file.Offset + file.Size > folder.Length) throw Damaged();
        return folder.AsSpan(file.Offset, file.Size).ToArray();
    }

    private byte[] Unpack((int Start, int Blocks, int Method) folder)
    {
        if (folder.Method > 1) throw new InvalidDataException("The cabinet is compressed in a way that is not known here.");
        var all = new MemoryStream();
        int at = folder.Start;
        for (int i = 0; i < folder.Blocks; i++)
        {
            int packed = Short(at + 4), size = Short(at + 6);
            at += 8 + dataReserve;
            if (at < 0 || at + packed > data.Length || size > Window) throw Damaged();
            if (folder.Method == 0) all.Write(data, at, packed);
            else all.Write(Inflate(data.AsSpan(at, packed), all.GetBuffer().AsSpan(0, (int)all.Length), size));
            at += packed;
        }
        return all.ToArray();
    }

    /// <summary>
    /// A block goes on from the 32 KB before it. .NET cannot be given those, so they go in front as a part that is stored
    /// without compression, and are left out of the result.
    /// </summary>
    private static byte[] Inflate(ReadOnlySpan<byte> block, ReadOnlySpan<byte> before, int size)
    {
        if (block.Length < 2 || block[0] != 'C' || block[1] != 'K') throw Damaged();
        before = before[Math.Max(0, before.Length - Window)..];
        var whole = new MemoryStream();
        if (before.Length > 0)
        {
            whole.WriteByte(0);
            whole.Write([(byte)before.Length, (byte)(before.Length >> 8), (byte)~before.Length, (byte)(~before.Length >> 8)]);
            whole.Write(before);
        }
        whole.Write(block[2..]);
        whole.Position = 0;
        var result = new byte[before.Length + size];
        try
        {
            using var inflate = new DeflateStream(whole, CompressionMode.Decompress);
            inflate.ReadExactly(result);
        }
        catch (EndOfStreamException e) { throw Damaged(e); }
        return result[before.Length..];
    }
}
