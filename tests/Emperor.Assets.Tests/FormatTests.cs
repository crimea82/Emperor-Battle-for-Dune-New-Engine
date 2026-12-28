using System.IO.Compression;
using System.Text;
using Emperor.Assets;

namespace Emperor.Assets.Tests;

/// <summary>Uses made-up files only: original game data must not be in the repository.</summary>
public class FormatTests
{
    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream)) write(writer);
        return stream.ToArray();
    }

    private static byte[] Zlib(byte[] plain)
    {
        var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal)) zlib.Write(plain);
        return Bytes(w => { w.Write(plain.Length); w.Write(packed.ToArray()); });
    }

    private static RfhArchive Archive(params (string Name, bool Compressed, byte[] Plain)[] files)
    {
        var data = new MemoryStream();
        byte[] index = Bytes(w =>
        {
            foreach (var (name, compressed, plain) in files)
            {
                byte[] stored = compressed ? Zlib(plain) : plain;
                w.Write(name.Length + 1); w.Write(0); w.Write(compressed ? 2 : 0);
                w.Write(stored.Length); w.Write(plain.Length); w.Write((int)data.Position);
                w.Write(Encoding.ASCII.GetBytes(name + "\0"));
                data.Write(stored);
            }
        });
        return new RfhArchive(index, data);
    }

    [Fact]
    public void ReadsPlainAndCompressedEntries()
    {
        byte[] big = Enumerable.Range(0, 100_000).Select(i => (byte)(i * i >> 3)).ToArray(), small = "first six bytes matter"u8.ToArray();
        using var archive = Archive((@"a\plain.txt", false, small), ("big.bin", true, big), ("last.txt", false, small));
        Assert.Equal(new[] { "a/plain.txt", "big.bin", "last.txt" }, archive.Entries.Select(e => e.Path));
        Assert.Equal(small, archive.Read(archive.Entries[0]));
        Assert.Equal(big, archive.Read(archive.Entries[1]));
        Assert.Equal(small, archive.Read(archive.Entries[2]));
    }

    [Fact]
    public void RejectsBrokenArchives()
    {
        Assert.Throws<InvalidDataException>(() => new RfhArchive(Bytes(w => { w.Write(-5); w.Write(new byte[20]); }), Stream.Null));
        Assert.Throws<InvalidDataException>(() => new RfhArchive(Bytes(w => { w.Write(50); w.Write(new byte[20]); w.Write((byte)65); }), Stream.Null));
    }

    private static byte[] Map(int width, int height, byte[] tiles)
    {
        byte[] records = Bytes(w =>
        {
            void Record(uint id, byte[] data) { w.Write(0xA0000000 | id); w.Write(data.Length); w.Write(data); }
            Record(2, Bytes(r => { r.Write(width); r.Write(height); }));
            Record(3, tiles);
            Record(4, new byte[tiles.Length]);
            Record(7, Bytes(r => { r.Write(1); r.Write("Windtrap\0"u8.ToArray()); r.Write((short)4); r.Write((short)1); r.Write((short)9); r.Write(new byte[6]); }));
            Record(9, Bytes(r => { r.Write(3); r.Write(2); }));
            Record(6, new byte[] { 42 });
            Record(1, new byte[(width + 1) * (height + 1) * 4]);
            Record(5, Bytes(r =>
            {
                void Name(string s) => r.Write(Encoding.ASCII.GetBytes(s.PadRight(8, '\0').PadRight(20, '?')));
                r.Write(1); Name("Base"); r.Write(2);
                Name("Primary"); r.Write(1); r.Write(-1); r.Write(70.5); r.Write(33.0);
                Name("Default"); r.Write(1); r.Write(-1); r.Write(1.0); r.Write(0.0);
                r.Write(new byte[7]); // unexplained data that some maps have
            }));
        });
        return Bytes(w => { w.Write(1); w.Write(8 + records.Length); w.Write(records); w.Write(new byte[16]); });
    }

    [Fact]
    public void ReadsMapRecords()
    {
        MapFile map = MapFile.Parse(Map(3, 2, new byte[] { 0, 1, 2, 3, 4, 5 }));
        Assert.Equal((3, 2), (map.Width, map.Height));
        Assert.Equal(new byte[] { 0, 1, 2, 3, 4, 5 }, map.Tiles);
        Assert.Equal(new MapBuilding("Windtrap", 4, 9, 1), Assert.Single(map.Buildings));
        Assert.Equal((3, 2), Assert.Single(map.SpiceMounds));
        Assert.Equal(new byte[] { 42 }, map.Unknown[6]);
        Assert.Equal(12, map.Heights.Length);
        Assert.Equal(new[] { (2, 1), (0, 0) }, map.StartPositions);
    }

    [Fact]
    public void RejectsBrokenMaps()
    {
        Assert.Throws<InvalidDataException>(() => MapFile.Parse(Map(3, 3, new byte[6])));
        Assert.Throws<InvalidDataException>(() => MapFile.Parse(new byte[100]));
        byte[] cut = Map(3, 2, new byte[6]);
        Assert.Throws<InvalidDataException>(() => MapFile.Parse(cut[..40]));
    }
}
