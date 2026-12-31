using System.Buffers.Binary;
using Emperor.Assets;
using Godot;

namespace Emperor.Game;

/// <summary>Plays the original sounds: effects at their place on the map, replies, announcements and music.</summary>
public partial class Sounds : Node
{
    private House house = House.Atreides; // the player's
    private const int MostEffects = 32;
    private const float MusicVolume = 0.35f; // next to the volume in the script; our own choice, like all the timing below
    private const double RepeatAfter = 8, RepeatWarningAfter = 30;
    private const int MostWaiting = 2;
    private const double Stale = 5; // seconds after which an announcement is no longer news
    private const double MostSpeech = 60; // seconds of speech that may wait; the texts are gone by then

    private readonly SoundArchive effects, talk;
    private readonly List<SoundArchive> music = new(), voices = new(); // one for each house
    private readonly Dictionary<string, SoundEvent> events, announcements;
    private readonly Dictionary<string, AudioStreamWav> streams = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(Node Player, string Event)> playing = new();
    private readonly AudioStreamPlayer reply = new(), announcer = new(), band = new(), speaker = new();
    private readonly Queue<(string Name, double At)> waiting = new();
    private readonly Queue<AudioStream> speech = new();
    private double resumed; // when the speaker went on after a pause
    private readonly Dictionary<string, double> lastSaid = new();
    private readonly Dictionary<string, SoundEvent> pieces;
    private List<SoundEvent> tracks = new();
    private readonly Random random = new(); // only for the ears; the simulation has no part in it
    private double now;
    private int track;

    /// <summary>Middle of the view and how far away the camera is, in tiles.</summary>
    public Func<(Vector3 At, float Distance)> Listener { get; set; } = () => default;
    /// <summary>How often each event was played, for tests.</summary>
    public Dictionary<string, int> Played { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool EffectsOn { get; private set; } = true;
    public bool MusicOn { get; private set; } = true;
    public string? Track => band.Playing && tracks.Count > 0 ? tracks[track].Text("Title") : null;

    public static bool Available(string data) => File.Exists(Path.Combine(data, "SOUND", "AUDIO.BAG")) && File.Exists(Path.Combine(data, "SOUND", "DIALOG.BAG"));

    public Sounds(string data)
    {
        string folder = Path.Combine(data, "SOUND");
        effects = new SoundArchive(File.OpenRead(Path.Combine(folder, "AUDIO.BAG")));
        talk = new SoundArchive(File.OpenRead(Path.Combine(folder, "DIALOG.BAG")));
        foreach (string file in Directory.GetFiles(folder, "MUSIC*.BAG").Order(StringComparer.Ordinal)) music.Add(new SoundArchive(File.OpenRead(file)));
        foreach (string file in Directory.GetFiles(folder, "DIALOG?.BAG").Where(f => char.IsAsciiDigit(Path.GetFileNameWithoutExtension(f)[^1])).Order(StringComparer.Ordinal)) voices.Add(new SoundArchive(File.OpenRead(file)));
        Dictionary<string, SoundEvent> Script(string part, string file) =>
            Directory.Exists(Path.Combine(folder, part)) ? SoundScript.Load(Path.Combine(folder, part), file) : new(StringComparer.OrdinalIgnoreCase);
        events = Script("Sfx", "Sfx.txt");
        announcements = Script("Dialog", "UIDialog.txt");
        pieces = Script("Music", "Music.txt");
        PlayFor(house);
        // Many loud sounds together would otherwise crackle.
        if (AudioServer.GetBusEffectCount(0) == 0) AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { PreGainDb = -5, CeilingDb = -1 });
        AddChild(reply);
        AddChild(announcer);
        AddChild(band);
        AddChild(speaker);
    }

    /// <summary>Voices and music of this house.</summary>
    public void PlayFor(House player)
    {
        if (tracks.Count > 0 && player == house) return;
        house = player;
        band.Stop();
        track = 0;
        // Phases below zero are for menus and maps.
        tracks = pieces.Values.Where(t => t.Is("Group", house.Name) && t.Number("Phase", -1) >= 0 && t.Data != null && music.Exists(m => m.Entries.ContainsKey(t.Data)))
            .OrderBy(_ => random.Next()).ToList();
    }

    public House House => house;
    public string? TrackGroup => Track == null ? null : tracks[track].Text("Group");

    public Sounds() : this("") { }

    public override void _ExitTree()
    {
        effects.Dispose();
        talk.Dispose();
        foreach (SoundArchive m in music.Concat(voices)) m.Dispose();
    }

    public override void _Process(double delta)
    {
        now += delta;
        playing.RemoveAll(p =>
        {
            bool done = p.Player is AudioStreamPlayer3D s ? !s.Playing : p.Player is AudioStreamPlayer f && !f.Playing;
            if (done) p.Player.QueueFree();
            return done;
        });
        speaker.StreamPaused = Held;
        if (Held) resumed = now + 0.2; // it takes a moment until it counts as playing again
        // Only one of the two speaks at a time; the announcer is shorter and goes first.
        bool speaking = !Held && (speaker.Playing || now < resumed);
        if (!announcer.Playing && !speaking)
        {
            while (waiting.TryPeek(out var old) && now - old.At > Stale) waiting.Dequeue();
            if (waiting.TryDequeue(out var next)) Start(announcer, Stream(talk, announcements[next.Name].Data!), announcements[next.Name].Number("Volume", 100) / 100f);
            else if (!Held && speech.TryDequeue(out AudioStream? line)) Start(speaker, line, 1);
        }
        if (MusicOn && !band.Playing && tracks.Count > 0) NextTrack();
    }

    public void ToggleMusic()
    {
        MusicOn = !MusicOn;
        if (!MusicOn) band.Stop();
    }

    public void ToggleEffects()
    {
        EffectsOn = !EffectsOn;
        if (EffectsOn) return;
        foreach (var (player, _) in playing) player.QueueFree();
        playing.Clear();
        waiting.Clear();
        reply.Stop();
        announcer.Stop();
        Hush();
    }

    private void NextTrack()
    {
        track = (track + 1) % tracks.Count;
        SoundEvent chosen = tracks[track];
        SoundArchive disc = music.First(m => m.Entries.ContainsKey(chosen.Data!));
        Start(band, new AudioStreamMP3 { Data = disc.Raw(disc.Entries[chosen.Data!]) }, chosen.Number("Volume", 80) / 100f * MusicVolume);
    }

    /// <summary>
    /// The models ask for many names that the scripts do not have, such as "ATSmall1". We take those for the general ones without
    /// the house and the number.
    /// </summary>
    private SoundEvent? Find(string name)
    {
        if (events.TryGetValue(name, out var found)) return found;
        string plain = name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        if (events.TryGetValue(plain, out found)) return found;
        foreach (string house in new[] { "AT", "HK", "OR" })
            if (plain.StartsWith(house, StringComparison.OrdinalIgnoreCase) && events.TryGetValue(plain[2..], out found)) return found;
        return null;
    }

    public bool Has(string name) => Find(name) is { Sounds.Count: > 0 };

    /// <summary>An effect on the map. Heard only near the middle of the view, within the range in the script.</summary>
    public void PlayAt(string name, Vector3 at)
    {
        if (!EffectsOn || Find(name) is not { Sounds.Count: > 0 } sound) return;
        var (centre, distance) = Listener();
        float away = new Vector2(at.X - centre.X, at.Z - centre.Z).Length(), range = Math.Max(sound.Number("Range", 15), distance * 0.7f); // all that is in view
        if (away > range || playing.Count >= MostEffects || playing.Count(p => p.Event == sound.Name) >= sound.Number("Limit", 5)) return;
        if (Stream(effects, sound.Sounds[random.Next(sound.Sounds.Count)]) is not { } stream) return;
        // Volume is worked out here; the player only has to put it left or right.
        var player = new AudioStreamPlayer3D { AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled, AttenuationFilterCutoffHz = 20500, MaxDistance = 0, Stream = stream };
        float volume = sound.Number("Volume", 80) / 100f * (1 - 0.8f * away / range) * Math.Clamp(30f / Math.Max(1, distance), 0.4f, 1f);
        player.VolumeDb = Mathf.LinearToDb(volume);
        if (sound.Numbers("FShift") is [var low, var high, ..] && high >= low) player.PitchScale = 1 + (low + (float)random.NextDouble() * (high - low)) / 100f;
        AddChild(player);
        player.GlobalPosition = at;
        player.Play();
        playing.Add((player, sound.Name));
        Count(sound.Name);
    }

    /// <summary>The first of these events that exists is spoken, instead of whoever was speaking.</summary>
    private void Reply(params string[] names)
    {
        if (!EffectsOn || names.Select(Find).FirstOrDefault(s => s is { Sounds.Count: > 0 }) is not { } sound) return;
        Start(reply, Stream(effects, sound.Sounds[random.Next(sound.Sounds.Count)]), sound.Number("Volume", 80) / 100f);
        Count(sound.Name);
    }

    /// <param name="what">Selection, Move or Attack.</param>
    public void Reply(IReadOnlyList<string> types, string what)
    {
        if (types.Count == 0) return;
        if (types.Distinct().Count() > 1) Reply(house.Code + "Group" + what);
        else Reply(types[0] + what, house.Code + types[0] + what, house.Code + "Group" + what);
    }

    /// <summary>The announcer. Nothing is repeated soon, and when much happens at once the rest is dropped.</summary>
    public void Say(string name, bool warning = false)
    {
        if (!EffectsOn || !announcements.TryGetValue(name, out var line) || line.Data == null || !talk.Entries.ContainsKey(line.Data)) return;
        if (lastSaid.TryGetValue(name, out double last) && now - last < (warning ? RepeatWarningAfter : RepeatAfter)) return;
        if (waiting.Count >= MostWaiting) return;
        lastSaid[name] = now;
        waiting.Enqueue((name, now));
        Count(name);
    }

    /// <summary>While the game is paused, those who speak in a mission wait too.</summary>
    public bool Held { get; set; }
    public bool IsSpeaking => speaker.Playing || speech.Count > 0;

    /// <summary>Whether any of these recordings can be heard now.</summary>
    public bool CanSay(IReadOnlyList<string> recordings) => EffectsOn && recordings.Any(r => voices.Prepend(talk).Any(v => v.Entries.ContainsKey(r)));

    /// <summary>Says these recordings one after the other, after whatever is being said.</summary>
    /// <returns>Seconds until the last one ends, or 0 if there is nothing to hear.</returns>
    public double Speak(IReadOnlyList<string> recordings)
    {
        if (!EffectsOn) return 0;
        if (speech.Sum(s => s.GetLength()) > MostSpeech) speech.Clear();
        bool any = false;
        foreach (string name in recordings)
        {
            if (Recording(name) is not { } stream) continue;
            speech.Enqueue(stream);
            Count(name);
            any = true;
        }
        if (!any) return 0;
        return speech.Sum(s => s.GetLength()) + (speaker.Playing ? Math.Max(0, speaker.Stream.GetLength() - speaker.GetPlaybackPosition()) : 0);
    }

    public void Hush()
    {
        speech.Clear();
        speaker.Stop();
    }

    private AudioStream? Recording(string name)
    {
        if (voices.Prepend(talk).FirstOrDefault(v => v.Entries.ContainsKey(name)) is not { } archive) return null;
        SoundEntry entry = archive.Entries[name];
        return entry.IsMp3 ? new AudioStreamMP3 { Data = archive.Raw(entry) } : Decode(archive, entry);
    }

    public void Quiet()
    {
        Hush();
        waiting.Clear();
        lastSaid.Clear();
    }

    private void Count(string name) => Played[name] = Played.GetValueOrDefault(name) + 1;

    private static void Start(AudioStreamPlayer player, AudioStream? stream, float volume)
    {
        if (stream == null) return;
        player.Stream = stream;
        player.VolumeDb = Mathf.LinearToDb(volume);
        player.Play();
    }

    private AudioStreamWav? Stream(SoundArchive archive, string name)
    {
        if (streams.TryGetValue(name, out var known)) return known;
        if (!archive.Entries.TryGetValue(name, out var entry) || Decode(archive, entry) is not { } stream) return null;
        return streams[name] = stream;
    }

    private static AudioStreamWav? Decode(SoundArchive archive, SoundEntry entry)
    {
        try
        {
            SoundSamples sound = archive.Decode(entry);
            var bytes = new byte[sound.Samples.Length * 2];
            for (int i = 0; i < sound.Samples.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), sound.Samples[i]);
            return new AudioStreamWav { Data = bytes, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = sound.Rate, Stereo = sound.Channels == 2 };
        }
        catch (InvalidDataException e)
        {
            GD.PushWarning(e.Message);
            return null;
        }
    }
}
