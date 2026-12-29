using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Emperor.Assets;

public readonly record struct XbfVertex(Vector3 Position, Vector3 Normal);

/// <param name="Texture">Index into the model's textures; negative for helper shapes that are not drawn.</param>
public readonly record struct XbfFace(int A, int B, int C, int Texture, int Flags, Vector2 UvA, Vector2 UvB, Vector2 UvC)
{
    public bool OneSided => (Flags & 0x1000) != 0;
}

/// <summary>A named range of frames. Part tells ranges for the whole model (0) from those for a turret and the like.</summary>
/// <summary>A sound that belongs to one frame.</summary>
/// <param name="Chance">Percent.</param>
public readonly record struct XbfCue(int Frame, string Sound, int Chance);
public readonly record struct XbfAnimation(int Start, int End, int Repeat, int Part);

public sealed class XbfNode
{
    public required string Name { get; init; }
    /// <summary>Relative to the parent, for row vectors as in Direct3D.</summary>
    public required Matrix4x4 Transform { get; init; }
    public List<XbfNode> Children { get; } = [];
    public XbfVertex[] Vertices { get; internal set; } = [];
    public XbfFace[] Faces { get; internal set; } = [];

    /// <summary>Replaces Transform: the matrix for frame f is KeyMatrices[KeyIndex[f]].</summary>
    public Matrix4x4[] KeyMatrices { get; internal set; } = [];
    public short[] KeyIndex { get; internal set; } = [];

    /// <summary>Vertex animation: the vertices for frame f are Shapes[ShapeIndex[f]].</summary>
    public int[] ShapeIndex { get; internal set; } = [];
    public XbfVertex[][] Shapes { get; internal set; } = [];

    public IEnumerable<XbfNode> All => Children.SelectMany(c => c.All).Prepend(this);

    public Matrix4x4 TransformAt(int frame) =>
        KeyMatrices.Length == 0 ? Transform : KeyMatrices[KeyIndex[Math.Clamp(frame, 0, KeyIndex.Length - 1)]];

    /// <summary>Index into Shapes for a frame, or -1 when the vertices do not move.</summary>
    public int ShapeAt(int frame) => Shapes.Length == 0 ? -1 : ShapeIndex[Math.Clamp(frame, 0, ShapeIndex.Length - 1)];
}

/// <summary>
/// A 3D model (.xbf). Left-handed coordinates, Y up, facing -Z, 32 units per tile.
/// Format knowledge from Lunaji/xanlib and IceReaper/ebfd-re (both MIT).
/// </summary>
public sealed class XbfModel
{
    private const int MaxDepth = 64;

    /// <summary>As listed in xanlib's extract_anim_info.py.</summary>
    private static readonly string[] AnimationNames =
    [
        "Stationary", "Idle 0", "Idle 1", "Move Start", "Move Stop", "Move", "Turn Left", "Turn Right", "Fire 0", "Fire 1", "Fire 2",
        "Fire 3", "Fire 4", "Explode", "Blow Up 1", "Blow Up 2", "Shot 1", "Shot 2", "Burnt 1", "Run Over 1", "Gassed 1",
        "Deploy Gun", "Deploy Gun Hold", "Undeploy Gun", "Deployed Idle 0", "Deployed Fire", "Harv Unload Start", "Harv Unload Hold",
        "Harv Unload End", "Harv Eat Start", "Harv Eat Hold", "Harv Eat End", "Construct", "Deconstruct", "Refinery Pad 1", "Refinery Pad 2", "Sell",
    ];

    public IReadOnlyList<string> Textures { get; private set; } = [];
    public List<XbfNode> Nodes { get; } = [];
    public Dictionary<string, XbfAnimation[]> Animations { get; } = [];
    public IReadOnlyList<XbfCue> Cues { get; private set; } = [];
    public IEnumerable<XbfNode> AllNodes => Nodes.SelectMany(n => n.All);

    public static XbfModel Parse(byte[] file)
    {
        try
        {
            return Read(file);
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("The model ends too early.", e);
        }
    }

    private static XbfModel Read(byte[] file)
    {
        using var reader = new BinaryReader(new MemoryStream(file));
        if (reader.ReadInt32() != 1) throw new InvalidDataException("Not a model, or an unknown version.");
        var model = new XbfModel();
        byte[] effects = Bytes(reader, reader.ReadInt32());
        model.Textures = ReadTextureNames(Bytes(reader, reader.ReadInt32()));
        // Nodes follow until an int32 of -1 at the very end.
        while (reader.BaseStream.Position < file.Length - 4) model.Nodes.Add(ReadNode(reader, 0));
        if (reader.ReadInt32() != -1) throw new InvalidDataException("The model has no end mark.");
        model.ReadAnimations(effects);
        model.Cues = ReadCues(effects);
        return model;
    }

    private static byte[] Bytes(BinaryReader reader, int count)
    {
        Check(count, reader, 1);
        return reader.ReadBytes(count);
    }

    /// <summary>Refuses counts that the rest of the file cannot hold, before anything is allocated for them.</summary>
    private static int Check(int count, BinaryReader reader, int size)
    {
        if (count < 0 || (long)count * size > reader.BaseStream.Length - reader.BaseStream.Position)
            throw new InvalidDataException("A count in the model is larger than the file.");
        return count;
    }

    private static List<string> ReadTextureNames(byte[] data)
    {
        // Separated by two bytes: 0 0 or 0 2.
        var names = new List<string>();
        for (int start = 0; start < data.Length;)
        {
            int end = Array.IndexOf(data, (byte)0, start);
            if (end < 0) end = data.Length;
            if (end > start) names.Add(Encoding.Latin1.GetString(data, start, end - start));
            start = end + (end + 1 < data.Length && data[end + 1] is 0 or 2 ? 2 : 1);
        }
        return names;
    }

    private static XbfNode ReadNode(BinaryReader reader, int depth)
    {
        if (depth > MaxDepth) throw new InvalidDataException("The model's parts are nested too deeply.");
        int vertexCount = reader.ReadInt32(), flags = reader.ReadInt32(), faceCount = reader.ReadInt32(), childCount = reader.ReadInt32();
        var m = new float[16];
        for (int i = 0; i < 16; i++) m[i] = (float)reader.ReadDouble();
        var node = new XbfNode
        {
            Transform = new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]),
            Name = Encoding.Latin1.GetString(Bytes(reader, reader.ReadInt32())),
        };
        for (Check(childCount, reader, 148); childCount > 0; childCount--) node.Children.Add(ReadNode(reader, depth + 1));

        node.Vertices = new XbfVertex[Check(vertexCount, reader, 24)];
        for (int i = 0; i < vertexCount; i++) node.Vertices[i] = new XbfVertex(ReadVector(reader), ReadVector(reader));
        node.Faces = new XbfFace[Check(faceCount, reader, 44)];
        for (int i = 0; i < faceCount; i++)
        {
            int a = reader.ReadInt32(), b = reader.ReadInt32(), c = reader.ReadInt32();
            if ((uint)a >= vertexCount || (uint)b >= vertexCount || (uint)c >= vertexCount) throw new InvalidDataException($"A face of {node.Name} uses a missing vertex.");
            node.Faces[i] = new XbfFace(a, b, c, reader.ReadInt32(), reader.ReadInt32(), ReadUv(reader), ReadUv(reader), ReadUv(reader));
        }
        if ((flags & 1) != 0) Bytes(reader, vertexCount * 3); // vertex colours
        if ((flags & 2) != 0) Bytes(reader, faceCount * 4);   // smoothing groups
        if ((flags & 4) != 0) ReadShapes(reader, node);
        if ((flags & 8) != 0) ReadKeys(reader, node);
        return node;
    }

    private static void ReadShapes(BinaryReader reader, XbfNode node)
    {
        int frameCount = reader.ReadInt32(), count = reader.ReadInt32();
        var frames = new int[Check(reader.ReadInt32(), reader, 4)];
        for (int i = 0; i < frames.Length; i++) frames[i] = reader.ReadInt32();
        if (count >= 0) return;

        uint format = reader.ReadUInt32();
        int total = Check(reader.ReadInt32(), reader, 8);
        if (total != -count || frames.Length == 0 || total != frames.Length * node.Vertices.Length)
            throw new InvalidDataException($"The vertex animation of {node.Name} does not match its shape.");
        float scale = 1f / (1 << (int)(format & 31));
        node.Shapes = new XbfVertex[frames.Length][];
        for (int f = 0; f < frames.Length; f++)
        {
            var shape = node.Shapes[f] = new XbfVertex[node.Vertices.Length];
            for (int i = 0; i < shape.Length; i++)
            {
                var position = new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) * scale;
                int packed = reader.ReadUInt16();
                var normal = new Vector3(Signed5(packed), Signed5(packed >> 5), Signed5(packed >> 10));
                shape[i] = new XbfVertex(position, normal == Vector3.Zero ? Vector3.UnitY : Vector3.Normalize(normal));
            }
        }
        if (frameCount <= 0) throw new InvalidDataException("A vertex animation without frames.");
        bool table = (format & 0x80000000) != 0;
        node.ShapeIndex = new int[table ? Check(frameCount, reader, 4) : Math.Min(frameCount, 100_000)];
        for (int f = 0, shape = 0; f < node.ShapeIndex.Length; f++)
        {
            if (table)
            {
                // Position of the shape's data plus one, or 0 for a frame between two shapes; that one keeps the last shape.
                int entry = reader.ReadInt32();
                if (entry != 0) shape = (entry - 1) / (4 * Math.Max(1, node.Vertices.Length));
                if (entry < 0 || shape >= node.Shapes.Length) throw new InvalidDataException($"The vertex animation of {node.Name} uses a missing shape.");
            }
            else
                while (shape + 1 < frames.Length && frames[shape + 1] <= f) shape++; // without a table the shapes come with frame numbers
            node.ShapeIndex[f] = shape;
        }

        static int Signed5(int v) => (v & 16) != 0 ? -(v & 15) : v & 15;
    }

    private static void ReadKeys(BinaryReader reader, XbfNode node)
    {
        int last = reader.ReadInt32(), kind = reader.ReadInt32();
        if (last < 0) throw new InvalidDataException("Negative frame count.");
        if (kind >= 0)
        {
            // Rare: separate rotation, scale and translation keys. Skipped, so such a part keeps its resting place.
            for (; kind > 0; kind--)
            {
                reader.ReadInt16();
                int parts = reader.ReadInt16() >> 12;
                Bytes(reader, ((parts & 1) != 0 ? 16 : 0) + ((parts & 2) != 0 ? 12 : 0) + ((parts & 4) != 0 ? 12 : 0));
            }
            return;
        }
        if (kind < -3) throw new InvalidDataException("Unknown kind of animation.");
        var index = new short[Check(last + 1, reader, kind == -3 ? 2 : 48)];
        int count = index.Length;
        if (kind == -3) count = reader.ReadInt32();
        for (int i = 0; i < index.Length; i++) index[i] = kind == -3 ? reader.ReadInt16() : (short)i;
        node.KeyMatrices = new Matrix4x4[Check(count, reader, 48)];
        for (int i = 0; i < count; i++)
        {
            Vector4 a = Row(reader, kind, 0), b = Row(reader, kind, 0), c = Row(reader, kind, 0), d = Row(reader, kind, 1);
            node.KeyMatrices[i] = new Matrix4x4(a.X, a.Y, a.Z, a.W, b.X, b.Y, b.Z, b.W, c.X, c.Y, c.Z, c.W, d.X, d.Y, d.Z, d.W);
        }
        if (index.Any(i => i < 0 || i >= count)) throw new InvalidDataException($"The animation of {node.Name} uses a missing key.");
        node.KeyIndex = index;

        static Vector4 Row(BinaryReader reader, int kind, float w)
        {
            Vector3 v = ReadVector(reader);
            return new Vector4(v, kind == -1 ? reader.ReadSingle() : w);
        }
    }

    /// <summary>
    /// The script of the animations: its size, 1, the number of frames, the length of its file name, how many actions each frame has,
    /// the file name and then the actions. An action is its kind, a chance and flags for what follows it. We only want the sounds, kind 9.
    /// What comes before is not understood, so we try every place and take the one where everything ends as announced.
    /// </summary>
    private static List<XbfCue> ReadCues(byte[] data)
    {
        const int Sound = 9;
        int Number(int at) => at >= 0 && at + 4 <= data.Length ? BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)) : -1;
        for (int start = 16; start + 16 <= data.Length; start++)
        {
            int size = Number(start), frames = Number(start + 8), nameLength = Number(start + 12), end = start + 4 + size;
            if (Number(start + 4) != 1 || size < 12 || size > data.Length - start - 4 || frames is < 1 or > 20_000 || nameLength is < 1 or > 1000) continue;
            int at = start + 16 + 4 * frames + nameLength;
            if (at > end || data[at - 1] != 0) continue;
            var cues = new List<XbfCue>();
            bool good = true;
            for (int frame = 0; good && frame < frames; frame++)
                for (int n = Number(start + 16 + 4 * frame); good && n != 0; n--)
                {
                    int kind = Number(at), chance = Number(at + 4), flags = Number(at + 8);
                    at += 12;
                    if (n < 0 || kind is < 0 or > 30 || (flags & ~0x1FE) != 0 || at > end) { good = false; break; }
                    string? first = null;
                    foreach (int text in new[] { 2, 4, 0x10 })
                    {
                        if ((flags & text) == 0) continue;
                        int stop = Array.IndexOf(data, (byte)0, at);
                        if (stop < 0 || stop >= end) { good = false; break; }
                        first ??= Encoding.Latin1.GetString(data, at, stop - at);
                        at = stop + 1;
                    }
                    if ((flags & 8) != 0) at += 8;
                    if ((flags & 0x20) != 0) at += 4;
                    if ((flags & 0x40) != 0) at += 8;
                    if ((flags & 0x180) != 0) at += 108; // a light
                    if (kind == Sound && first != null) cues.Add(new XbfCue(frame, first, chance));
                }
            if (good && at == end) return cues;
        }
        return [];
    }

    /// <summary>The table's surroundings are not understood, so its entries are found by name.</summary>
    private void ReadAnimations(ReadOnlySpan<byte> data)
    {
        foreach (string name in AnimationNames)
        {
            ReadOnlySpan<byte> wanted = Encoding.ASCII.GetBytes(name + "\0");
            for (int from = 0; data[from..].IndexOf(wanted) is >= 0 and var found; from += found + 1)
            {
                int start = from + found;
                if (start > 0 && (char.IsAsciiLetterOrDigit((char)data[start - 1]) || data[start - 1] == ' ')) continue;
                var ranges = new List<XbfAnimation>();
                bool complete = false;
                // Name (32 bytes) and a number, then entries of 24 bytes up to one marked as the last.
                for (int at = start + 36; !complete && at + 24 <= data.Length; at += 24)
                {
                    int first = BinaryPrimitives.ReadInt32LittleEndian(data[(at + 16)..]), last = BinaryPrimitives.ReadInt32LittleEndian(data[(at + 20)..]);
                    if (first < 0 || last < first || last > 100_000) break;
                    ranges.Add(new XbfAnimation(first, last, BinaryPrimitives.ReadInt32LittleEndian(data[(at + 4)..]), BinaryPrimitives.ReadInt32LittleEndian(data[(at + 8)..])));
                    complete = data[at + 12] != 0;
                }
                if (complete) Animations[name] = ranges.ToArray();
            }
        }
    }

    private static Vector3 ReadVector(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    private static Vector2 ReadUv(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle());
}
