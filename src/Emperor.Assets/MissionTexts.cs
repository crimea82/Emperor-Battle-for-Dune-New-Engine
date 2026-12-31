using System.Text;

namespace Emperor.Assets;

/// <summary>What is said before, during and after missions, by number. The original counts through all of its files, one after the other.</summary>
public sealed class MissionTexts
{
    public required IReadOnlyList<string> Messages { get; init; }
    public required IReadOnlyList<string> Hints { get; init; }
    public required IReadOnlyList<string> Briefings { get; init; }
    public required IReadOnlyList<string> Debriefings { get; init; }

    private const string Message = "MissionMessages", Hint = "MiniBriefing", Briefing = "Briefing", Debriefing = "Debriefing";
    private Dictionary<string, List<string>> keys = new();
    private VoiceTable? voices;

    /// <summary>The recordings of a text, one after the other. None if nobody says it.</summary>
    public IReadOnlyList<string> SpokenMessage(int number) => Spoken(Message, number);
    public IReadOnlyList<string> SpokenHint(int number) => Spoken(Hint, number);
    public IReadOnlyList<string> SpokenBriefing(int number) => Spoken(Briefing, number);
    public IReadOnlyList<string> SpokenDebriefing(int number) => Spoken(Debriefing, number);
    private IReadOnlyList<string> Spoken(string section, int number) =>
        voices != null && keys.GetValueOrDefault(section) is { } names && Of(names, number) is { } key ? voices.Of(section, key) : [];

    public static string? Of(IReadOnlyList<string> list, int number) => number >= 0 && number < list.Count && list[number].Length > 0 ? list[number] : null;

    /// <param name="folder">With the original's text files.</param>
    /// <param name="voices">The original's sounds.txt; without it nothing is spoken.</param>
    public static MissionTexts Load(string folder, string? voices = null)
    {
        var keys = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var lists = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(folder).Where(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            Add(lists, Read(File.ReadAllBytes(file)), keys);
        List<string> Named(string name) => lists.GetValueOrDefault(name) ?? [];
        return new MissionTexts
        {
            Messages = Named(Message), Hints = Named(Hint), Briefings = Named(Briefing), Debriefings = Named(Debriefing),
            keys = keys, voices = File.Exists(voices) ? VoiceTable.Parse(Read(File.ReadAllBytes(voices))) : null,
        };
    }

    /// <summary>The texts under one heading by their keys, such as the names of units and buildings under "ObjectTips".</summary>
    public static IReadOnlyDictionary<string, string> Section(string folder, string heading)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(folder).Where(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            var lists = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var keys = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            Add(lists, Read(File.ReadAllBytes(file)), keys);
            if (!lists.TryGetValue(heading, out var texts)) continue;
            foreach (var (key, text) in keys[heading].Zip(texts))
                if (text.Length > 0) found.TryAdd(key, text);
        }
        return found;
    }

    private static string Read(byte[] file) => file is [0xFF, 0xFE, ..] ? Encoding.Unicode.GetString(file, 2, file.Length - 2) : Encoding.Latin1.GetString(file);

    /// <summary>A heading, then "key, tab, text" on each line until [END].</summary>
    /// <param name="keys">Gets the keys, in the same places as the texts.</param>
    public static void Add(Dictionary<string, List<string>> lists, string text, Dictionary<string, List<string>>? keys = null)
    {
        List<string>? current = null, names = null;
        foreach (string line in text.Split('\n'))
        {
            string[] parts = line.TrimEnd('\r').Split('\t');
            string key = parts[0].Trim();
            if (key.Length == 0 || key.StartsWith(';')) continue;
            if (key == "[END]") current = null;
            else if (current != null)
            {
                current.Add(Clean(parts.Skip(1).FirstOrDefault(p => p.Trim().Length > 0) ?? ""));
                names?.Add(key);
            }
            else
            {
                if (!lists.TryGetValue(key, out current)) lists[key] = current = new();
                if (keys != null && !keys.TryGetValue(key, out names)) keys[key] = names = new();
            }
        }
    }

    /// <summary>"{Mentat : Attack!}" becomes "Attack!"; anybody else is named.</summary>
    public static string Clean(string text)
    {
        text = text.Trim().Replace("\"\"", "\"");
        if (text is ['"', _, .., '"']) text = text[1..^1];
        text = text.Trim().TrimStart('{').TrimEnd('}').Trim();
        int colon = text.IndexOf(" : ", StringComparison.Ordinal);
        if (colon is > 0 and < 30) text = text[..colon].Equals("Mentat", StringComparison.OrdinalIgnoreCase) ? text[(colon + 3)..] : text[..colon] + ": " + text[(colon + 3)..].TrimStart();
        return string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
