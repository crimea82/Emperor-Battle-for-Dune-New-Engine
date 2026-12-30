namespace Emperor.Assets;

/// <summary>
/// The original's sounds.txt: which recordings belong to which text. Long texts have several lines, one for each part of what is said.
/// </summary>
public sealed class VoiceTable
{
    private readonly Dictionary<string, Dictionary<string, List<string>>> sections = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A heading, then "key, tab, recording" on each line until [END], as in the texts.</summary>
    public static VoiceTable Parse(string text)
    {
        var table = new VoiceTable();
        Dictionary<string, List<string>>? current = null;
        foreach (string line in text.Split('\n'))
        {
            string[] words = line.Split(';')[0].Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            if (words[0] == "[END]") current = null;
            else if (current == null)
            {
                if (!table.sections.TryGetValue(words[0], out current)) table.sections[words[0]] = current = new(StringComparer.OrdinalIgnoreCase);
            }
            else if (words.Length > 1)
            {
                if (!current.TryGetValue(words[0], out var parts)) current[words[0]] = parts = new();
                parts.Add(NameOf(words[1]));
            }
        }
        return table;
    }

    /// <summary>The table adds a letter for the language, which the archives leave out: KK-M680E is KK-M680.</summary>
    private static string NameOf(string recording) => recording.Length > 1 && char.IsAsciiLetter(recording[^1]) && char.IsAsciiDigit(recording[^2]) ? recording[..^1] : recording;

    /// <summary>In the order in which they are said. Some texts are listed under another heading than their own.</summary>
    public IReadOnlyList<string> Of(string section, string key)
    {
        if (sections.TryGetValue(section, out var own) && own.TryGetValue(key, out var parts)) return parts;
        return sections.Values.Select(s => s.GetValueOrDefault(key)).FirstOrDefault(p => p != null) ?? [];
    }
}
