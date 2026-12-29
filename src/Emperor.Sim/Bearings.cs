namespace Emperor.Sim;

/// <summary>
/// Directions on the map in whole numbers, so that every machine gets the same: 65536 make a full circle,
/// 0 is up the map (towards smaller Y) and a quarter further is left.
/// </summary>
public static class Bearings
{
    public const int Circle = 1 << 16;
    private static readonly int[] Steps = { 8192, 4836, 2555, 1297, 651, 326, 163, 81, 41, 20, 10, 5, 3, 1 }; // arc tangents of 1, 1/2, 1/4...

    public static int Of(long dx, long dy)
    {
        // Rotates the vector onto the axis by ever smaller known angles (CORDIC).
        long x = -dy * 1024, y = -dx * 1024;
        int angle = 0;
        if (x < 0) (x, y, angle) = (-x, -y, Circle / 2);
        for (int i = 0; i < Steps.Length; i++)
            (x, y, angle) = y > 0 ? (x + (y >> i), y - (x >> i), angle + Steps[i]) : y < 0 ? (x - (y >> i), y + (x >> i), angle - Steps[i]) : (x, y, angle);
        return angle & (Circle - 1);
    }

    /// <summary>The short way round, positive or negative.</summary>
    public static int Between(int from, int to) => unchecked((short)(to - from));

    public static int Turn(int from, int to, int most) => (from + Math.Clamp(Between(from, to), -most, most)) & (Circle - 1);
}
