using System.Globalization;
using System.Text;

namespace Emperor.Assets;

/// <summary>What the game plays on one occasion.</summary>
public sealed class SoundEvent(string name, IReadOnlyDictionary<string, List<string>> values)
{
    public string Name => name;
    /// <summary>One of these is played. The archives list them without the "$" that marks translated ones.</summary>
    public IReadOnlyList<string> Sounds { get; } = values.TryGetValue("Sounds", out var s) ? s.SelectMany(Words).Select(w => w.TrimStart('$')).ToList() : [];
    /// <summary>For music and spoken lines: the sound itself.</summary>
    public string? Data => values.TryGetValue("Data", out var d) ? d[^1] : null;
    public string? Text(string key) => values.TryGetValue(key, out var v) ? v[^1] : null;
    public IReadOnlyList<int> Numbers(string key) => Text(key) is { } text
        ? Words(text).Select(w => int.TryParse(w, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : (int?)null).OfType<int>().ToList() : [];
    public int Number(string key, int otherwise) => Numbers(key) is { Count: > 0 } n ? n[0] : otherwise;
    public bool Is(string key, string word) => Text(key) is { } text && Words(text).Contains(word, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> Words(string text)
    {
        string[] parts = text.Split('"');
        for (int i = 0; i < parts.Length; i++)
            if (i % 2 == 1) yield return parts[i];
            else foreach (string word in parts[i].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)) yield return word;
    }
}

/// <summary>Reads Sfx.txt, Music.txt and the like with everything they include.</summary>
public static class SoundScript
{
    /// <param name="open">Gives the text of a file, or null if there is none.</param>
    public static Dictionary<string, SoundEvent> Parse(string file, Func<string, string?> open)
    {
        var events = new Dictionary<string, SoundEvent>(StringComparer.OrdinalIgnoreCase);
        var global = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        Read(file, open, events, global, 0);
        return events;
    }

    /// <summary>File names are looked up whatever their case.</summary>
    public static Dictionary<string, SoundEvent> Load(string folder, string file) => Parse(file, name =>
        Directory.EnumerateFiles(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase)) is { } path ? File.ReadAllText(path, Encoding.Latin1) : null);

    private static void Read(string file, Func<string, string?> open, Dictionary<string, SoundEvent> events, Dictionary<string, List<string>> global, int depth)
    {
        if (depth > 8) throw new InvalidDataException($"{file} includes itself.");
        if (open(file) is not { } text) return;
        Dictionary<string, List<string>> local = new(StringComparer.OrdinalIgnoreCase), own = new(StringComparer.OrdinalIgnoreCase);
        var started = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // keys of the current section
        string? name = null;
        void Finish()
        {
            if (name != null)
            {
                var all = new Dictionary<string, List<string>>(global, StringComparer.OrdinalIgnoreCase);
                foreach (var (key, value) in local.Concat(own)) all[key] = value;
                var made = new SoundEvent(name, all);
                // Some come twice, once without content.
                if (!events.TryGetValue(name, out var old) || made.Sounds.Count > 0 || old.Sounds.Count == 0) events[name] = made;
            }
            name = null;
        }
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Split(';')[0].Trim();
            if (line.StartsWith("#include", StringComparison.OrdinalIgnoreCase))
            {
                Finish();
                own = new(StringComparer.OrdinalIgnoreCase);
                if (line.Split('"') is { Length: >= 2 } parts) Read(parts[1], open, events, global, depth + 1);
            }
            else if (line.StartsWith('['))
            {
                Finish();
                string section = line[1..].Split(']')[0].Trim();
                if (section.Equals("GlobalDefaults", StringComparison.OrdinalIgnoreCase)) own = global;
                else if (section.Equals("LocalDefaults", StringComparison.OrdinalIgnoreCase) || section.Equals("SectionDefaults", StringComparison.OrdinalIgnoreCase)) own = local;
                else (name, own) = (section, new(StringComparer.OrdinalIgnoreCase));
                started.Clear();
            }
            else if (line.IndexOf('=') is > 0 and var equals)
            {
                string key = line[..equals].Trim(), value = line[(equals + 1)..].Trim();
                // Only sounds add up over several lines.
                if (started.Add(key) || !key.Equals("Sounds", StringComparison.OrdinalIgnoreCase)) own[key] = [value];
                else own[key].Add(value);
            }
        }
        Finish();
    }
}
