using Godot;

namespace Emperor.Game;

/// <summary>Ground height for drawing and picking, in tiles. Flat when a map has none. The simulation does not use it.</summary>
public sealed class HeightField
{
    private readonly int width, height; // in tiles; there is one more corner than tiles each way
    private readonly float[]? corners;

    public HeightField(int width, int height, float[]? gameHeights = null)
    {
        (this.width, this.height) = (width, height);
        if (gameHeights is { Length: > 0 }) corners = gameHeights.Select(h => h / 32f).ToArray();
    }

    public bool IsFlat => corners == null;

    public float Corner(int x, int y) =>
        corners == null ? 0 : corners[Math.Clamp(y, 0, height) * (width + 1) + Math.Clamp(x, 0, width)];

    public float At(float x, float z)
    {
        if (corners == null) return 0;
        x = Math.Clamp(x, 0, width);
        z = Math.Clamp(z, 0, height);
        int cx = Math.Min((int)x, width - 1), cy = Math.Min((int)z, height - 1);
        float tx = x - cx, ty = z - cy;
        return Mathf.Lerp(Mathf.Lerp(Corner(cx, cy), Corner(cx + 1, cy), tx), Mathf.Lerp(Corner(cx, cy + 1), Corner(cx + 1, cy + 1), tx), ty);
    }

    public Vector3 OnGround(float x, float z) => new(x, At(x, z), z);

    /// <summary>Where a ray first meets the ground, or null if it does not within reach.</summary>
    public Vector3? Hit(Vector3 origin, Vector3 direction, float reach = 400f)
    {
        const float step = 0.25f;
        if (direction.Y >= -0.001f) return null;
        // Nothing is higher than this, so the empty air above can be skipped.
        float near = Math.Max(0, (origin.Y - 6f) / -direction.Y);
        for (float far = near + step; far < reach; near = far, far += step)
        {
            Vector3 p = origin + direction * far;
            if (p.Y > At(p.X, p.Z)) continue;
            for (int i = 0; i < 8; i++)
            {
                float middle = (near + far) / 2;
                p = origin + direction * middle;
                if (p.Y > At(p.X, p.Z)) near = middle; else far = middle;
            }
            return origin + direction * far;
        }
        return null;
    }
}
