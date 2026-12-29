namespace Emperor.Assets;

/// <summary>One of the three great houses.</summary>
/// <param name="Code">What the names of its types begin with.</param>
/// <param name="Escort">Units that come along with the first construction vehicle.</param>
public sealed record House(string Code, string Name, IReadOnlyList<string> Escort)
{
    public static House Atreides { get; } = new("AT", "Atreides", ["ATInfantry", "ATInfantry", "ATInfantry", "ATTrike", "ATTrike"]);
    public static House Harkonnen { get; } = new("HK", "Harkonnen", ["HKLightInf", "HKLightInf", "HKLightInf", "HKBuzzsaw", "HKBuzzsaw"]);
    public static House Ordos { get; } = new("OR", "Ordos", ["ORChemical", "ORChemical", "ORChemical", "ORDustScout", "ORDustScout"]);
    public static IReadOnlyList<House> All { get; } = [Atreides, Harkonnen, Ordos];

    /// <summary>By name or code, whatever the case.</summary>
    public static House? Find(string text) => All.FirstOrDefault(h => h.Name.Equals(text, StringComparison.OrdinalIgnoreCase) || h.Code.Equals(text, StringComparison.OrdinalIgnoreCase));
}
