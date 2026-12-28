using System.Globalization;

namespace Emperor.Assets;

/// <summary>
/// Reads Rules.txt: sections of "key = value" lines with // comments. Keys can repeat, and sections can be reopened.
/// Everything after a section's first VeterancyLevel describes promotions and is left out.
/// </summary>
public sealed class RulesFile
{
    private readonly Dictionary<string, List<(string Key, string Value)>> sections = new(StringComparer.OrdinalIgnoreCase);

    public static RulesFile Parse(string text)
    {
        var rules = new RulesFile();
        List<(string, string)>? section = null;
        bool promotions = false;
        foreach (string raw in text.Split('\n'))
        {
            int comment = raw.IndexOf("//", StringComparison.Ordinal);
            string line = (comment < 0 ? raw : raw[..comment]).Trim();
            if (line.Length == 0) continue;
            if (line[0] == '[')
            {
                int end = line.IndexOf(']');
                string name = (end < 0 ? line[1..] : line[1..end]).Trim();
                if (!rules.sections.TryGetValue(name, out section)) rules.sections[name] = section = [];
                promotions = false;
                continue;
            }
            int equals = line.IndexOf('=');
            string key = (equals < 0 ? line : line[..equals]).Trim(), value = equals < 0 ? "" : line[(equals + 1)..].Trim();
            if (key.Equals("VeterancyLevel", StringComparison.OrdinalIgnoreCase)) promotions = true;
            if (!promotions) section?.Add((key, value));
        }
        return rules;
    }

    public bool Has(string section) => sections.ContainsKey(section);
    public IReadOnlyCollection<string> Sections => sections.Keys;
    public IReadOnlyList<(string Key, string Value)> Section(string name) =>
        sections.TryGetValue(name, out var lines) ? lines : throw new InvalidDataException($"Rules.txt has no [{name}].");

    public List<string> All(string section, string key) =>
        Section(section).Where(l => l.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(l => l.Value).ToList();

    /// <summary>The last value given for a key.</summary>
    public string? Text(string section, string key) => All(section, key).LastOrDefault();
    public string[] List(string section, string key) =>
        Text(section, key)?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
    public bool? Flag(string section, string key) => Text(section, key) is { } t ? t.Equals("true", StringComparison.OrdinalIgnoreCase) || t == "1" : null;

    /// <summary>Decimal rather than floating point, so that converted values are the same on every machine.</summary>
    public decimal Number(string section, string key, decimal fallback = 0) =>
        Text(section, key) is { } t && decimal.TryParse(t.Split(' ', '\t', ',')[0], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal n) ? n : fallback;
}
