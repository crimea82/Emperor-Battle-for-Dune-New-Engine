using System.Buffers.Binary;
using System.Text;

namespace Emperor.Assets;

/// <summary>
/// Reads files from the image of a CD with an ISO 9660 file system. Besides plain images with 2048 bytes for each sector it knows
/// the raw ones, which also hold each sector's header and error correction (.bin, .img, .mdf).
/// </summary>
public sealed class DiscImage
{
    private const int Plain = 2048, FirstDescriptor = 16;
    /// <summary>Bytes from one sector to the next, and where in it the data begin.</summary>
    private static readonly (int Sector, int Skip)[] Layouts = [(Plain, 0), (2352, 16), (2352, 24), (2448, 16), (2448, 24), (2336, 8)];

    private readonly string file;
    private readonly (int Sector, int Skip) layout;
    private readonly Encoding names = Encoding.Latin1;
    private readonly Dictionary<string, (long Sector, long Length)> files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Paths such as "INSTALL/Game1.cab".</summary>
    public IReadOnlyCollection<string> Files => files.Keys;

    public DiscImage(string file)
    {
        this.file = file;
        using FileStream raw = File.OpenRead(file);
        layout = Layouts.FirstOrDefault(l => IsDescriptor(raw, l));
        if (layout.Sector == 0) throw new InvalidDataException("Not the image of a disc.");
        // Long names are in a second list of the same files (Joliet); the first one cuts them to eight letters.
        byte[] descriptor = Sectors(raw, FirstDescriptor, Plain);
        for (int i = 1; i < 32; i++)
        {
            byte[] next = Sectors(raw, FirstDescriptor + i, Plain);
            if (next[0] == 255 || Encoding.ASCII.GetString(next, 1, 5) != "CD001") break;
            if (next[0] != 2 || next[88] != '%' || next[89] != '/' || next[90] is not ((byte)'@' or (byte)'C' or (byte)'E')) continue;
            descriptor = next;
            names = Encoding.BigEndianUnicode;
            break;
        }
        ReadFolder(raw, descriptor.AsSpan(156, 34).ToArray(), "", 0);
    }

    private static bool IsDescriptor(Stream raw, (int Sector, int Skip) l)
    {
        long at = (long)FirstDescriptor * l.Sector + l.Skip;
        if (at + 6 > raw.Length) return false;
        var start = new byte[6];
        raw.Position = at;
        raw.ReadExactly(start);
        return start[0] == 1 && Encoding.ASCII.GetString(start, 1, 5) == "CD001";
    }

    private byte[] Sectors(Stream raw, long first, int length)
    {
        using var part = new SectorStream(raw, layout, first, length, false);
        var bytes = new byte[length];
        try { part.ReadExactly(bytes); }
        catch (EndOfStreamException e) { throw new InvalidDataException("The image of the disc ends too early.", e); }
        return bytes;
    }

    private void ReadFolder(Stream raw, byte[] record, string path, int depth)
    {
        uint first = BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(2)), length = BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(10));
        if (depth > 16 || length > 16 << 20 || (long)first * layout.Sector > raw.Length) throw new InvalidDataException("The disc's list of files is damaged.");
        byte[] list = Sectors(raw, first, (int)length);
        for (int at = 0; at < list.Length;)
        {
            int size = list[at];
            if (size == 0) // the rest of the sector is empty
            {
                at = (at / Plain + 1) * Plain;
                continue;
            }
            if (size < 34 || at + size > list.Length || 33 + list[at + 32] > size) throw new InvalidDataException("The disc's list of files is damaged.");
            byte[] entry = list.AsSpan(at, size).ToArray();
            at += size;
            if (entry[32] == 1 && entry[33] <= 1) continue; // the folder itself and the one above
            string name = path + names.GetString(entry, 33, entry[32]).Split(';')[0].TrimEnd('.');
            if ((entry[25] & 2) != 0) ReadFolder(raw, entry, name + "/", depth + 1);
            else files.TryAdd(name, (BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(10))));
        }
    }

    /// <summary>Null if there is no such file. Upper and lower case do not matter.</summary>
    public Stream? Open(string path) =>
        files.TryGetValue(path, out var place) ? new SectorStream(File.OpenRead(file), layout, place.Sector, place.Length, true) : null;

    /// <summary>One file of the image, without what lies between the sectors.</summary>
    private sealed class SectorStream(Stream raw, (int Sector, int Skip) layout, long first, long length, bool owner) : Stream
    {
        private long position;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => position; set => position = value < 0 ? throw new IOException("Before the beginning.") : value; }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int total = 0;
            while (buffer.Length > 0 && position < length)
            {
                int inside = (int)(position % Plain);
                long rest = length - position;
                int wanted = (int)Math.Min(buffer.Length, layout.Sector == Plain ? rest : Math.Min(rest, Plain - inside));
                raw.Position = (first + position / Plain) * layout.Sector + layout.Skip + inside;
                int read = raw.Read(buffer[..wanted]);
                if (read == 0) break;
                position += read;
                total += read;
                buffer = buffer[read..];
            }
            return total;
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? position : length);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing && owner) raw.Dispose();
            base.Dispose(disposing);
        }
    }
}
