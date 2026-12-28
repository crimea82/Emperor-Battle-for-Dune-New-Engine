using System.Numerics;
using System.Text;
using Emperor.Assets;

namespace Emperor.Assets.Tests;

public class ModelTests
{
    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream)) write(writer);
        return stream.ToArray();
    }

    /// <summary>A parent without a shape, and a triangle with both kinds of animation.</summary>
    private static byte[] Model() => Bytes(w =>
    {
        void Header(int vertices, int flags, int faces, int children, float x, string name)
        {
            w.Write(vertices); w.Write(flags); w.Write(faces); w.Write(children);
            for (int i = 0; i < 16; i++) w.Write(i == 12 ? x : i % 5 == 0 ? 1.0 : 0.0);
            w.Write(name.Length); w.Write(Encoding.ASCII.GetBytes(name));
        }
        byte[] effects = Bytes(e =>
        {
            void Entry(string name, params (int Start, int End)[] ranges)
            {
                e.Write(Encoding.ASCII.GetBytes(name.PadRight(32, '\0'))); e.Write(1);
                for (int i = 0; i < ranges.Length; i++)
                {
                    e.Write(1); e.Write(0); e.Write(0); e.Write(i == ranges.Length - 1 ? 1 : 0); e.Write(ranges[i].Start); e.Write(ranges[i].End);
                }
            }
            e.Write(new byte[5]);
            Entry("Move", (2, 3));
            Entry("SinkMove", (9, 9)); // must not be taken for Move
            Entry("Stationary", (0, 0), (1, 2));
        });
        w.Write(1);
        w.Write(effects.Length); w.Write(effects);
        byte[] textures = "=body.tga\0\0!glow.tga\0\x02"u8.ToArray();
        w.Write(textures.Length); w.Write(textures);

        Header(0, 0, 0, 1, 5, "#parent");
        Header(3, 1 | 2 | 4 | 8, 1, 0, 7, "wing");
        for (int i = 0; i < 18; i++) w.Write((float)i);
        w.Write(0); w.Write(1); w.Write(2); w.Write(1); w.Write(0x1000);
        for (int i = 0; i < 6; i++) w.Write(i / 10f);
        w.Write(new byte[9]);  // colours
        w.Write(new byte[4]);  // smoothing groups
        w.Write(4); w.Write(-6); w.Write(2); w.Write(0); w.Write(2); // two shapes, numbered in a way that must not matter
        w.Write(0x80000001); w.Write(6);
        for (int i = 0; i < 6; i++) { w.Write((short)(i * 2)); w.Write((short)-4); w.Write((short)0); w.Write((ushort)(16 + 3)); }
        foreach (int entry in new[] { 1, 0, 13, 13 }) w.Write(entry); // shape 0, in between, shape 1 twice
        w.Write(3); w.Write(-3); w.Write(2); // four frames sharing two matrices
        foreach (short i in new short[] { 0, 0, 1, 1 }) w.Write(i);
        for (int i = 0; i < 2; i++) foreach (float f in new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 10 + i, 0, 0 }) w.Write(f);
        w.Write(-1);
    });

    [Fact]
    public void ReadsPartsAnimationsAndTextures()
    {
        XbfModel model = XbfModel.Parse(Model());
        Assert.Equal(new[] { "=body.tga", "!glow.tga" }, model.Textures);
        Assert.Equal(new[] { "#parent", "wing" }, model.AllNodes.Select(n => n.Name));
        XbfNode wing = model.Nodes[0].Children[0];
        Assert.Equal(new Vector3(6, 7, 8), wing.Vertices[1].Position);
        Assert.Equal((0, 1, 2, 1, true), (wing.Faces[0].A, wing.Faces[0].B, wing.Faces[0].C, wing.Faces[0].Texture, wing.Faces[0].OneSided));
        Assert.Equal(new[] { 10f, 10f, 11f, 11f, 11f }, Enumerable.Range(0, 5).Select(f => wing.TransformAt(f).M41));
        Assert.Equal(new[] { 0, 0, 1, 1 }, Enumerable.Range(0, 4).Select(wing.ShapeAt));
        Assert.Equal(new Vector3(3, -2, 0), wing.Shapes[1][0].Position);
        Assert.Equal(new Vector3(-1, 0, 0), wing.Shapes[1][0].Normal);
        Assert.Equal(5, model.Nodes[0].TransformAt(3).M41);
        Assert.Equal(new[] { new XbfAnimation(2, 3, 0, 0) }, model.Animations["Move"]);
        Assert.Equal(2, model.Animations["Stationary"].Length);
    }

    /// <summary>Cut or damaged files must be refused, never crash or hang.</summary>
    [Fact]
    public void DamagedModelsAreRejected()
    {
        byte[] good = Model();
        for (int length = 0; length < good.Length; length++)
            Assert.Throws<InvalidDataException>(() => XbfModel.Parse(good[..length]));
        var random = new Random(1);
        for (int i = 0; i < 2000; i++)
        {
            var bad = (byte[])good.Clone();
            for (int n = 0; n < 4; n++) bad[random.Next(bad.Length)] = (byte)random.Next(256);
            try { XbfModel.Parse(bad); }
            catch (InvalidDataException) { }
        }
    }

    private static byte[] Tga(int bits, bool topFirst, params byte[] pixels)
    {
        var file = new byte[18 + pixels.Length];
        (file[2], file[12], file[14], file[16], file[17]) = (2, 1, 2, (byte)bits, (byte)(topFirst ? 0x20 : 0));
        pixels.CopyTo(file, 18);
        return file;
    }

    [Fact]
    public void ReadsPictures()
    {
        byte[] redThenBlue = { 255, 0, 0, 255, 0, 0, 255, 255 };
        Assert.Equal(redThenBlue, TgaImage.Parse(Tga(24, false, 255, 0, 0, 0, 0, 255)).Rgba); // bottom row first, BGR
        Assert.Equal(redThenBlue, TgaImage.Parse(Tga(24, true, 0, 0, 255, 255, 0, 0)).Rgba);
        Assert.Equal(redThenBlue, TgaImage.Parse(Tga(16, true, 0x00, 0x7C, 0x1F, 0x00)).Rgba);
        Assert.True(TgaImage.Parse(Tga(32, true, 1, 2, 3, 255, 4, 5, 6, 0)).HasAlpha);
        Assert.Throws<InvalidDataException>(() => TgaImage.Parse(Tga(24, true, 0, 0, 255)));
    }

    [Fact]
    public void MagentaIsTransparent()
    {
        var picture = new TgaImage(2, 1, new byte[] { 255, 0, 255, 255, 200, 0, 200, 255 }, false).WithoutMagenta();
        Assert.True(picture.HasAlpha);
        Assert.Equal(new byte[] { 0, 0, 0, 0, 200, 0, 200, 255 }, picture.Rgba);
    }

    [Fact]
    public void PureBlueTakesTheTeamColour()
    {
        var picture = new TgaImage(3, 1, new byte[] { 0, 0, 255, 255, 0, 0, 51, 255, 10, 0, 255, 255 }, false).WithTeamColour(200, 100, 50);
        Assert.Equal(new byte[] { 200, 100, 50, 255, 40, 20, 10, 255, 10, 0, 255, 255 }, picture.Rgba);
    }
}
