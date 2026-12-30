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

/// <summary>Fights for one of the great houses: its building can be put up by the great house's yard.</summary>
/// <param name="InRules">What the rules call it.</param>
public sealed record MinorHouse(string Name, string InRules)
{
    /// <summary>How many each player can have, as in the original.</summary>
    public const int Most = 2;
    public static IReadOnlyList<MinorHouse> All { get; } = [new("Fremen", "Fremen"), new("Sardaukar", "Imperial"), new("Ix", "Ix"), new("Tleilaxu", "Tleilaxu"), new("Guild", "Guild")];
    public static MinorHouse? Find(string text) => All.FirstOrDefault(h => h.Name.Equals(text, StringComparison.OrdinalIgnoreCase) || h.InRules.Equals(text, StringComparison.OrdinalIgnoreCase));

    /// <summary>Different ones, by chance.</summary>
    public static IReadOnlyList<MinorHouse> Draw(int count) => All.OrderBy(_ => Random.Shared.Next()).Take(count).ToList();
}
