using System.IO.Compression;
using System.Text;

namespace Emperor.Assets;

public sealed record RfhEntry(string Path, bool Compressed, int StoredSize, int Size, int Offset);

/// <summary>
/// A game archive: an index (.RFH) and its data (.RFD).
/// Format knowledge from IceReaper/ebfd-re (MIT); this is a separate implementation with size checks.
/// </summary>
public sealed class RfhArchive : IDisposable
{
    private readonly Stream data;

    public IReadOnlyList<RfhEntry> Entries { get; }

    public static RfhArchive Open(string indexPath, string dataPath) =>
        new(File.ReadAllBytes(indexPath), File.OpenRead(dataPath));

    public RfhArchive(byte[] index, Stream data)
    {
        this.data = data;
        var entries = new List<RfhEntry>();
        using var reader = new BinaryReader(new MemoryStream(index));
        while (reader.BaseStream.Position < index.Length)
        {
            int nameLength = reader.ReadInt32();
            reader.ReadInt32(); // timestamp
            int flags = reader.ReadInt32();
            int stored = reader.ReadInt32(), size = reader.ReadInt32(), offset = reader.ReadInt32();
            if (nameLength <= 0 || nameLength > 1024 || stored < 0 || size < 0 || offset < 0 || flags is not (0 or 2))
                throw new InvalidDataException($"Bad archive entry {entries.Count}.");
            byte[] name = reader.ReadBytes(nameLength);
            if (name.Length != nameLength) throw new InvalidDataException("Archive index ends inside a name.");
            string path = Encoding.Latin1.GetString(name).Split('\0')[0].Replace('\\', '/');
            entries.Add(new RfhEntry(path, flags == 2, stored, size, offset));
        }
        Entries = entries;
    }

    /// <summary>
    /// Plain entries are stored as they are. Compressed ones are an int32 size followed by a zlib stream, whose
    /// checksum is verified here. (ebfd-re skips 6 bytes in both cases, which misreads the plain ones.)
    /// </summary>
    public byte[] Read(RfhEntry entry)
    {
        data.Position = entry.Offset;
        var stored = new byte[entry.StoredSize];
        data.ReadExactly(stored);
        if (!entry.Compressed) return stored;

        if (stored.Length < 4 || BitConverter.ToInt32(stored) != entry.Size)
            throw new InvalidDataException($"{entry.Path}: the size in the data does not match the index.");
        using var inflate = new ZLibStream(new MemoryStream(stored, 4, stored.Length - 4), CompressionMode.Decompress);
        var bytes = new byte[entry.Size];
        inflate.ReadExactly(bytes);
        if (inflate.ReadByte() != -1) throw new InvalidDataException($"{entry.Path} is larger than its index entry says.");
        return bytes;
    }

    public void Dispose() => data.Dispose();
}
