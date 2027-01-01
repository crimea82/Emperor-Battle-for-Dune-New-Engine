using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Emperor.Assets;

namespace Emperor.Assets.Tests;

/// <summary>Uses made-up discs only: original game data must not be in the repository.</summary>
public sealed class DiscTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("emperor-discs").FullName;
    public void Dispose() => Directory.Delete(folder, true);

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream)) write(writer);
        return stream.ToArray();
    }

    private static byte[] Noise(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    /// <summary>An archive's index and data, uncompressed.</summary>
    private static (byte[] Index, byte[] Data) Archive(params (string Name, byte[] Plain)[] files)
    {
        int at = 0;
        byte[] index = Bytes(w =>
        {
            foreach (var (name, plain) in files)
            {
                w.Write(name.Length + 1); w.Write(0); w.Write(0); w.Write(plain.Length); w.Write(plain.Length); w.Write(at);
                w.Write(Encoding.ASCII.GetBytes(name + "\0"));
                at += plain.Length;
            }
        });
        return (index, files.SelectMany(f => f.Plain).ToArray());
    }

    /// <summary>One folder. Every block but the first refers back to the one before, as cabinets do.</summary>
    private static byte[] Cab(bool packed, params (string Name, byte[] Plain)[] files)
    {
        byte[] all = files.SelectMany(f => f.Plain).ToArray();
        byte[] list = Bytes(w =>
        {
            int offset = 0;
            foreach (var (name, plain) in files)
            {
                w.Write(plain.Length); w.Write(offset); w.Write((ushort)0); w.Write(0); w.Write((ushort)0);
                w.Write(Encoding.ASCII.GetBytes(name.Replace('/', '\\') + "\0"));
                offset += plain.Length;
            }
        });
        List<byte[]> plainBlocks = all.Chunk(32768).ToList();
        byte[] blocks = Bytes(w =>
        {
            for (int i = 0; i < plainBlocks.Count; i++)
            {
                byte[] block = !packed ? plainBlocks[i] : [(byte)'C', (byte)'K', .. i > 0 && plainBlocks[i].SequenceEqual(plainBlocks[i - 1]) ? Repeat(plainBlocks[i].Length) : Deflate(plainBlocks[i])];
                w.Write(0); w.Write((ushort)block.Length); w.Write((ushort)plainBlocks[i].Length); w.Write(block);
            }
        });
        return Bytes(w =>
        {
            w.Write("MSCF"u8); w.Write(0); w.Write(44 + list.Length + blocks.Length); w.Write(0); w.Write(44); w.Write(0);
            w.Write((byte)3); w.Write((byte)1); w.Write((ushort)1); w.Write((ushort)files.Length); w.Write((ushort)0); w.Write(0);
            w.Write(44 + list.Length); w.Write((ushort)plainBlocks.Count); w.Write((ushort)(packed ? 1 : 0));
            w.Write(list); w.Write(blocks);
        });
    }

    private static byte[] Deflate(byte[] plain)
    {
        var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal)) deflate.Write(plain);
        return packed.ToArray();
    }

    /// <summary>Deflate with the fixed codes that only says "the same as 32768 bytes ago", in steps of 256.</summary>
    private static byte[] Repeat(int length)
    {
        Assert.Equal(0, length % 256);
        var bits = new List<bool> { true, true, false };
        void Code(int value, int count) { for (int i = count - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }
        for (int i = 0; i < length / 256; i++)
        {
            Code(0b11000100, 8); // length code 284: 227 and five more bits
            for (int b = 0; b < 5; b++) bits.Add((29 >> b & 1) != 0);
            Code(29, 5); // distance 24577 and thirteen more bits
            for (int b = 0; b < 13; b++) bits.Add((8191 >> b & 1) != 0);
        }
        Code(0, 7);
        return bits.Chunk(8).Select(c => (byte)c.Select((on, i) => on ? 1 << i : 0).Sum()).ToArray();
    }

    private static byte[] Bag(params string[] names) => Bytes(w =>
    {
        w.Write("GABA"u8); w.Write(4); w.Write(names.Length); w.Write(64);
        foreach (string name in names)
        {
            w.Write(Encoding.ASCII.GetBytes(name.PadRight(32, '\0')));
            w.Write(16 + names.Length * 64); w.Write(0); w.Write(22050); w.Write(4); w.Write(0);
            w.Write(new byte[12]);
        }
    });

    /// <summary>An image as discs have it: short names in the first list, long ones in the second.</summary>
    private static byte[] Iso(int sector, int skip, bool longNames, params (string Path, byte[] Content)[] files)
    {
        var sectors = new List<byte[]>();
        for (int i = 0; i < 19; i++) sectors.Add(new byte[2048]);
        int Add(byte[] content)
        {
            int first = sectors.Count;
            foreach (byte[] part in content.Chunk(2048)) sectors.Add([.. part, .. new byte[2048 - part.Length]]);
            return first;
        }
        byte[] Record(byte[] name, int first, int length, bool isFolder) => Bytes(w =>
        {
            int size = 33 + name.Length + (name.Length + 1) % 2;
            w.Write((byte)size); w.Write((byte)0); w.Write(first); w.Write(BinaryPrimitives.ReverseEndianness(first)); w.Write(length); w.Write(BinaryPrimitives.ReverseEndianness(length));
            w.Write(new byte[7]); w.Write((byte)(isFolder ? 2 : 0)); w.Write(new byte[6]); w.Write((byte)name.Length); w.Write(name);
            if (33 + name.Length < size) w.Write((byte)0);
        });
        var places = files.ToDictionary(f => f.Path, f => (First: Add(f.Content), f.Content.Length));
        (int First, int Length) Folder(string path, Func<string, bool, byte[]> name)
        {
            var records = new List<byte[]> { Record([0], 0, 0, true), Record([1], 0, 0, true) };
            foreach (var part in files.Where(f => f.Path.StartsWith(path)).GroupBy(f => f.Path[path.Length..].Split('/')[0]))
            {
                string inner = path + part.Key;
                bool isFile = places.ContainsKey(inner);
                var (first, length) = isFile ? places[inner] : Folder(inner + "/", name);
                records.Add(Record(name(part.Key, isFile), first, length, !isFile));
            }
            byte[] list = records.SelectMany(r => r).ToArray();
            Assert.True(list.Length <= 2048);
            return (Add([.. list, .. new byte[2048 - list.Length]]), 2048);
        }
        void Describe(int at, byte type, string escape, Func<string, bool, byte[]> name)
        {
            var (first, length) = Folder("", name);
            sectors[at][0] = type;
            "CD001"u8.CopyTo(sectors[at].AsSpan(1));
            Encoding.ASCII.GetBytes(escape).CopyTo(sectors[at], 88);
            Record([0], first, length, true).CopyTo(sectors[at], 156);
        }
        Describe(16, 1, "", (n, file) => Encoding.ASCII.GetBytes((Path.GetFileNameWithoutExtension(n) is { Length: > 8 } s ? s[..8] + Path.GetExtension(n) : n).ToUpperInvariant() + (file ? ";1" : "")));
        if (longNames) Describe(17, 2, "%/E", (n, file) => Encoding.BigEndianUnicode.GetBytes(n + (file ? ";1" : "")));
        int end = longNames ? 18 : 17;
        sectors[end][0] = 255;
        "CD001"u8.CopyTo(sectors[end].AsSpan(1));
        return sectors.SelectMany(s => new byte[skip].Concat(s).Concat(new byte[sector - skip - 2048])).ToArray();
    }

    private static readonly byte[] Model = Noise(5000, 1), Map = Noise(70000, 2);

    private static (string, byte[])[] FirstDisc(string unsafeName = "Units\\tank.xbf")
    {
        var (modelIndex, modelData) = Archive((unsafeName, Model));
        var (mapIndex, mapData) = Archive(("#M1 Somewhere\\test.xbf", Map));
        var inside = new List<(string, byte[])> { ("/data/3DDATA0001.RFH", modelIndex), ("/data/MAPS0001.RFH", mapIndex) };
        foreach (string name in new[] { "MODEL0001", "CAMPAIGN0001", "MISSIONS0001", "STRINGS0001", "UI0001" })
        {
            var (index, data) = Archive((name == "MODEL0001" ? "Rules.txt" : "some.txt", Encoding.ASCII.GetBytes(name)));
            inside.Add(($"/data/{name}.RFH", index));
            inside.Add(($"/data/{name}.RFD", data));
        }
        inside.Add(("/data/Sfx/ORDOSSFX.TXT", "sfx"u8.ToArray()));
        inside.Add(("/data/Sounds/sounds.txt", "sounds"u8.ToArray()));
        inside.Add(("GAME.EXE", "not wanted"u8.ToArray()));
        return
        [
            ("INSTALL/Game1.cab", Cab(true, inside.ToArray())), ("INSTALL/DATA/3DDATA0001.RFD", modelData), ("INSTALL/DATA/MAPS0001.RFD", mapData),
            ("INSTALL/DATA/SFX/AUDIO.BAG", Bag("bang")), ("INSTALL/DATA/DIALOG/DIALOG.BAG", Bag("hello")), ("INSTALL/DATA/MUSIC/music.bag", Bag("AT01")),
        ];
    }

    private static (string, byte[])[] HouseDisc(string piece) => [("DIALOG.BAG", Bag("G000")), ("MUSIC.BAG", Bag("Something", piece))];

    private string Put(string name, byte[] content)
    {
        string path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CabinetsAreUnpacked(bool packed)
    {
        byte[] block = Noise(32768, 3), rest = Noise(1000, 4);
        var cabinet = new Cabinet(Cab(packed, ("\\data\\a.txt", "first"u8.ToArray()), ("b", [.. block[5..], .. block, .. block, .. rest])));
        Assert.Equal(["data/a.txt", "b"], cabinet.Files);
        Assert.Equal("first"u8.ToArray(), cabinet.Read("DATA/A.TXT"));
        Assert.Equal([.. block[5..], .. block, .. block, .. rest], cabinet.Read("b")!);
        Assert.Null(cabinet.Read("c"));
    }

    [Fact]
    public void BlocksThatReferToTheOneBeforeAreUnpacked()
    {
        byte[] block = Noise(32768, 3);
        Assert.Equal([.. block, .. block, .. block], new Cabinet(Cab(true, ("b", [.. block, .. block, .. block]))).Read("b")!);
    }

    [Fact]
    public void DamagedCabinetsAreRefused()
    {
        byte[] good = Cab(true, ("a", Noise(40000, 5)));
        Assert.Throws<InvalidDataException>(() => new Cabinet("MSCF"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => new Cabinet(good[..50]));
        Assert.Throws<InvalidDataException>(() => new Cabinet(good[..30000]).Read("a"));
    }

    [Theory]
    [InlineData(2048, 0)]
    [InlineData(2352, 16)]
    [InlineData(2352, 24)]
    [InlineData(2448, 16)]
    public void FilesAreReadFromImages(int sector, int skip)
    {
        byte[] content = Noise(5000, 6);
        var image = new DiscImage(Put("a.iso", Iso(sector, skip, true, ("INSTALL/DATA/LONGERNAME01.RFD", content), ("readme.txt", "hello"u8.ToArray()))));
        using Stream file = image.Open("install/data/longername01.rfd")!;
        Assert.Equal(5000, file.Length);
        var all = new byte[5000];
        file.ReadExactly(all);
        Assert.Equal(content, all);
        file.Position = 2040;
        file.ReadExactly(all, 0, 20);
        Assert.Equal(content[2040..2060], all[..20]);
        Assert.Equal(0, file.Seek(0, SeekOrigin.End) - 5000 + file.Read(all));
        Assert.Null(image.Open("nothing"));
    }

    [Fact]
    public void ShortNamesDoWithoutASecondList() =>
        Assert.Equal(["INSTALL/GAME1.CAB"], new DiscImage(Put("a.iso", Iso(2048, 0, false, ("INSTALL/Game1.cab", [1])))).Files);

    [Fact]
    public void DiscsAreKnownByWhatIsOnThem()
    {
        string first = Put("images/whatever.iso", Iso(2048, 0, true, FirstDisc()));
        Put("images/x.bin", Iso(2352, 16, true, HouseDisc("OR_Map1")));
        Put("images/holiday.iso", Iso(2048, 0, true, ("beach.jpg", [1, 2, 3])));
        Put("images/broken.img", new byte[100]);
        foreach (var (path, content) in HouseDisc("hk_map1")) Put("drive/" + path.ToLowerInvariant(), content);
        Assert.Null(GameDisc.Find(Path.Combine(folder, "images/holiday.iso")));
        Assert.Null(GameDisc.Find(Path.Combine(folder, "nothing.iso")));
        IReadOnlyList<GameDisc> found = GameDisc.FindAll([first, Path.Combine(folder, "drive")]);
        Assert.Equal([1, 3, 4], found.Select(d => d.Number));
    }

    [Fact]
    public void DiscsAreImported()
    {
        string target = Path.Combine(folder, "gamedata/extracted");
        GameDisc first = GameDisc.Find(Put("1.iso", Iso(2048, 0, true, FirstDisc())))!, second = GameDisc.Find(Put("2.iso", Iso(2048, 0, true, HouseDisc("AT_Map1"))))!;
        Assert.Throws<InvalidDataException>(() => DiscImport.Run([second], target));
        var told = new List<double>();
        DiscImport.Run([first], target, told.Add);
        Assert.Equal(1, told[^1]);
        Assert.Equal(told.Order(), told);
        Assert.Equal(Model, File.ReadAllBytes(Path.Combine(target, "3DDATA0001/Units/tank.xbf")));
        Assert.Equal(Map, File.ReadAllBytes(Path.Combine(target, "MAPS0001/#M1 Somewhere/test.xbf")));
        Assert.Equal("MODEL0001", File.ReadAllText(Path.Combine(target, "MODEL0001/Rules.txt")));
        foreach (string file in new[] { "Sfx/ORDOSSFX.TXT", "sounds.txt", "AUDIO.BAG", "DIALOG.BAG", "MUSIC1.BAG" }) Assert.True(File.Exists(Path.Combine(target, "SOUND", file)), file);
        Assert.Equal([true, false], new[] { 1, 2 }.Select(n => DiscImport.Has(target, n)));
        Assert.Empty(Directory.GetFiles(target, "GAME.EXE", SearchOption.AllDirectories));

        // The other discs can follow later.
        DiscImport.Run([first, second], target);
        Assert.True(DiscImport.Has(target, 2));
        Assert.Equal(["extracted"], Directory.GetFileSystemEntries(Path.Combine(folder, "gamedata")).Select(Path.GetFileName));
    }

    [Fact]
    public void AnImportThatFailsOrIsStoppedLeavesNothing()
    {
        string target = Path.Combine(folder, "gamedata/extracted");
        GameDisc bad = GameDisc.Find(Put("1.iso", Iso(2048, 0, true, FirstDisc("..\\..\\..\\escaped.txt"))))!;
        Assert.Contains("unsafe", Assert.Throws<InvalidDataException>(() => DiscImport.Run([bad], target)).Message);
        GameDisc good = GameDisc.Find(Put("2.iso", Iso(2048, 0, true, FirstDisc())))!;
        using var stop = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => DiscImport.Run([good], target, _ => stop.Cancel(), stop.Token));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(folder, "gamedata")));
        Assert.Empty(Directory.GetFiles(folder, "escaped.txt", SearchOption.AllDirectories));
    }

    [Fact]
    public void OtherFilesInThePlaceAreLeftAlone()
    {
        string kept = Put("extracted/mine.txt", [1]);
        GameDisc first = GameDisc.Find(Put("1.iso", Iso(2048, 0, true, FirstDisc())))!;
        Assert.Throws<IOException>(() => DiscImport.Run([first], Path.Combine(folder, "extracted")));
        Assert.True(File.Exists(kept));
    }
}
