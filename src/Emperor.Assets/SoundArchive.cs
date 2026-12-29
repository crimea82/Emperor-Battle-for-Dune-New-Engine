using System.Buffers.Binary;
using System.Text;

namespace Emperor.Assets;

/// <param name="Rate">Samples per second.</param>
public sealed record SoundEntry(string Name, uint Offset, uint Length, int Rate, int Flags, int BlockSize)
{
    public int Channels => (Flags & 1) != 0 ? 2 : 1;
    public bool IsMp3 => (Flags & 0x20) != 0;
    public bool IsAdpcm => (Flags & 8) != 0;
}

/// <summary>Decoded sound; the samples of stereo channels alternate.</summary>
public sealed record SoundSamples(short[] Samples, int Rate, int Channels);

/// <summary>
/// Reads the game's BAG archives: a table of 64 byte entries, then the sounds. Flags found so far: 1 stereo, 2 plain samples,
/// 4 sixteen bits, 8 IMA ADPCM in blocks, 32 MP3; 16 makes no difference that we know of. Layout after LibEmperor.
/// </summary>
public sealed class SoundArchive : IDisposable
{
    private const int EntrySize = 64;
    private readonly Stream stream;
    private readonly Dictionary<string, SoundEntry> entries = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, SoundEntry> Entries => entries;

    public SoundArchive(Stream stream)
    {
        this.stream = stream;
        try
        {
            byte[] head = Read(0, 16);
            if (Encoding.ASCII.GetString(head, 0, 4) != "GABA" || Number(head, 4) != 4) throw new InvalidDataException("Not a sound archive, or an unknown version.");
            uint count = Number(head, 8);
            if (Number(head, 12) != EntrySize || 16 + (long)count * EntrySize > stream.Length) throw new InvalidDataException("The sound archive's table is damaged.");
            byte[] table = Read(16, (int)count * EntrySize);
            for (int at = 0; at < table.Length; at += EntrySize)
            {
                string name = Encoding.Latin1.GetString(table, at, 32).Split('\0')[0];
                var entry = new SoundEntry(name, Number(table, at + 32), Number(table, at + 36), (int)Number(table, at + 40), (int)Number(table, at + 44), (int)Number(table, at + 48));
                if ((long)entry.Offset + entry.Length > stream.Length || entry.Rate is < 4000 or > 96000) throw new InvalidDataException($"The entry for {name} is damaged.");
                entries.TryAdd(name, entry);
            }
        }
        catch (EndOfStreamException e)
        {
            throw new InvalidDataException("The sound archive ends too early.", e);
        }
    }

    private static uint Number(byte[] data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));

    private byte[] Read(long offset, int count)
    {
        var data = new byte[count];
        stream.Position = offset;
        stream.ReadExactly(data);
        return data;
    }

    public byte[] Raw(SoundEntry entry) => Read(entry.Offset, (int)entry.Length);

    public SoundSamples Decode(SoundEntry entry)
    {
        byte[] data = Raw(entry);
        if (entry.IsMp3) throw new InvalidDataException($"{entry.Name} is an MP3.");
        if (entry.IsAdpcm)
        {
            if (entry.Channels != 1) throw new InvalidDataException($"{entry.Name}: compressed stereo is not known to occur.");
            return new(DecodeAdpcm(data, entry.BlockSize), entry.Rate, 1);
        }
        short[] samples;
        if ((entry.Flags & 4) != 0)
        {
            samples = new short[data.Length / 2];
            for (int i = 0; i < samples.Length; i++) samples[i] = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(i * 2));
        }
        else samples = data.Select(b => (short)((b - 128) << 8)).ToArray();
        return new(samples, entry.Rate, entry.Channels);
    }

    private static readonly int[] IndexSteps = { -1, -1, -1, -1, 2, 4, 6, 8 };
    private static readonly int[] StepSizes =
    {
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230,
        253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327,
        3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
    };

    /// <summary>As in WAV files: every block starts with a whole sample and the step, then four bits per sample.</summary>
    public static short[] DecodeAdpcm(byte[] data, int blockSize)
    {
        if (blockSize < 5) throw new InvalidDataException("Bad block size.");
        var samples = new List<short>(data.Length * 2);
        for (int block = 0; block + 4 <= data.Length; block += blockSize)
        {
            int value = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(block)), index = Math.Min((int)data[block + 2], StepSizes.Length - 1);
            samples.Add((short)value);
            int end = Math.Min(data.Length, block + blockSize);
            for (int i = (block + 4) * 2; i < end * 2; i++)
            {
                int code = (i & 1) == 0 ? data[i / 2] & 15 : data[i / 2] >> 4, step = StepSizes[index];
                int change = step >> 3;
                if ((code & 1) != 0) change += step >> 2;
                if ((code & 2) != 0) change += step >> 1;
                if ((code & 4) != 0) change += step;
                value = Math.Clamp(value + ((code & 8) != 0 ? -change : change), short.MinValue, short.MaxValue);
                index = Math.Clamp(index + IndexSteps[code & 7], 0, StepSizes.Length - 1);
                samples.Add((short)value);
            }
        }
        return samples.ToArray();
    }

    public void Dispose() => stream.Dispose();
}
