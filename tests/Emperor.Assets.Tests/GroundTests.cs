using System.Numerics;
using Emperor.Assets;

namespace Emperor.Assets.Tests;

public class GroundTests
{
    [Fact]
    public void ReadsLights()
    {
        var light = MapLight.Parse("0 2 0\r\n1 2 3\n4 5 6\n7 8 9 \n10 11 12.5");
        Assert.Equal(new MapLight(Vector3.UnitY, new(1, 2, 3), new(4, 5, 6), new(7, 8, 9), new(10, 11, 12.5f)), light);
        Assert.Equal(new Vector3(4, 5, 6), MapLight.Parse("0 1 0 1 2 3 4 5 6 7 8 9").GroundSun); // incomplete second pair
        foreach (string bad in new[] { "", "0 1 0 1 2 3", "0 1 0 1 2 3 4 5 x", "0 0 0 1 2 3 4 5 6" })
            Assert.Throws<InvalidDataException>(() => MapLight.Parse(bad));
    }

    [Fact]
    public void DecodesDxt3()
    {
        // Alpha counts up from 0 to 15; red and blue, with the pixels of each row picking red, blue and the two mixtures.
        byte[] block = { 0x10, 0x32, 0x54, 0x76, 0x98, 0xBA, 0xDC, 0xFE, 0x00, 0xF8, 0x1F, 0x00, 0xE4, 0xE4, 0xE4, 0xE4 };
        var picture = new byte[8 * 8 * 4];
        MapGround.DecodeDxt3(block, 4, picture, 8, 4, 4);
        byte[] Pixel(int x, int y) => picture[((y * 8 + x) * 4)..((y * 8 + x) * 4 + 4)];
        Assert.Equal(new byte[] { 255, 0, 0, 0 }, Pixel(4, 4));
        Assert.Equal(new byte[] { 0, 0, 255, 17 }, Pixel(5, 4));
        Assert.Equal(new byte[] { 170, 0, 85, 34 }, Pixel(6, 4));
        Assert.Equal(new byte[] { 85, 0, 170, 255 }, Pixel(7, 7));
        Assert.Equal(new byte[4], Pixel(3, 4));
    }

    [Fact]
    public void TintPartsAreStoredOneAfterTheOther()
    {
        var file = new byte[8 + MapGround.Size * MapGround.Size];
        BitConverter.GetBytes(MapGround.Size).CopyTo(file, 0);
        BitConverter.GetBytes(MapGround.Size).CopyTo(file, 4);
        file[8 + 9 * 256 * 256] = 0x0F; // first pixel of the tenth part: second column, second row
        byte[] tint = MapGround.ReadTint(file);
        Assert.Equal((256 * MapGround.Size + 256) * 4 + 3, Array.IndexOf(tint, (byte)255));
        Assert.Throws<InvalidDataException>(() => MapGround.ReadTint(file[..^1]));
    }
}
