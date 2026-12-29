using System.Text;
using Emperor.Assets;

namespace Emperor.Assets.Tests;

public class SoundTests
{
    private static byte[] Archive(params (string Name, int Flags, int Block, byte[] Data)[] sounds)
    {
        var file = new MemoryStream();
        var w = new BinaryWriter(file);
        w.Write(Encoding.ASCII.GetBytes("GABA"));
        w.Write(4); w.Write(sounds.Length); w.Write(64);
        int at = 16 + 64 * sounds.Length;
        foreach (var s in sounds)
        {
            var name = new byte[32];
            Encoding.ASCII.GetBytes(s.Name).CopyTo(name, 0);
            w.Write(name); w.Write(at); w.Write(s.Data.Length); w.Write(22050); w.Write(s.Flags); w.Write(s.Block);
            w.Write(new byte[12]);
            at += s.Data.Length;
        }
        foreach (var s in sounds) w.Write(s.Data);
        return file.ToArray();
    }

    [Fact]
    public void ReadsPlainSamples()
    {
        using var bag = new SoundArchive(new MemoryStream(Archive(("Click", 6, 0, [1, 0, 0xFF, 0xFF]), ("Old", 2, 0, [128, 255]), ("Wide", 7, 0, [1, 0, 2, 0]))));
        Assert.Equal(new short[] { 1, -1 }, bag.Decode(bag.Entries["click"]).Samples);
        Assert.Equal(new short[] { 0, 127 << 8 }, bag.Decode(bag.Entries["Old"]).Samples);
        Assert.Equal(2, bag.Decode(bag.Entries["Wide"]).Channels);
    }

    [Fact]
    public void ReadsCompressedBlocks()
    {
        // Two blocks of six bytes: a first sample, the step's index, then four codes, low half first.
        byte[] data = [100, 0, 0, 0, 0x74, 0x0F, 0x18, 0xFC, 0, 0, 0x00, 0x00];
        using var bag = new SoundArchive(new MemoryStream(Archive(("Boom", 0xC, 6, data))));
        // step 7 for code 4 adds 7; 9 for code 7 adds 1+2+4+9; 19 for code 15 takes away 2+4+9+19; 41 for code 0 adds 5.
        Assert.Equal(new short[] { 100, 107, 123, 89, 94, -1000, -1000, -1000, -1000, -1000 }, bag.Decode(bag.Entries["Boom"]).Samples);
    }

    [Fact]
    public void RefusesDamagedArchives()
    {
        byte[] good = Archive(("Click", 6, 0, [1, 0]));
        Assert.Throws<InvalidDataException>(() => new SoundArchive(new MemoryStream(good[..40])));
        Assert.Throws<InvalidDataException>(() => new SoundArchive(new MemoryStream(good[..^1])));
        Assert.Throws<InvalidDataException>(() => new SoundArchive(new MemoryStream(new byte[100])));
    }

    [Fact]
    public void ReadsScriptsWithDefaultsAndIncludes()
    {
        var files = new Dictionary<string, string>
        {
            ["main"] = "[GlobalDefaults]\r\nVolume = 80\r\nLimit = 5\r\n#include \"sub\"\r\n[Last]\r\nSounds = z",
            ["sub"] = "[Early]\nSounds = a\n[LocalDefaults]\nVolume = 30 ; quiet\n[Shot] ; fires\nSounds = b $c\n;Sounds = no\nSounds = \"d e\"\nFShift = -2 5\nControl=random loop\n[Early]\n",
        };
        var events = SoundScript.Parse("main", files.GetValueOrDefault);
        Assert.Equal(new[] { "b", "c", "d e" }, events["shot"].Sounds);
        Assert.Equal((30, 5, 80, 80), (events["Shot"].Number("Volume", 0), events["Shot"].Number("Limit", 0), events["Early"].Number("Volume", 0), events["Last"].Number("Volume", 0)));
        Assert.Equal(new[] { -2, 5 }, events["Shot"].Numbers("FShift"));
        Assert.True(events["Shot"].Is("Control", "loop") && !events["Shot"].Is("Control", "all"));
        Assert.Equal("a", Assert.Single(events["Early"].Sounds)); // the empty repetition does not count
    }
}
