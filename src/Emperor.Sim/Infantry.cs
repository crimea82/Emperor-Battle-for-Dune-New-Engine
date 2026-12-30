namespace Emperor.Sim;

/// <param name="PinChance">One hit in this many pins a soldier down; 0 for never.</param>
/// <param name="PinTicks">For how long.</param>
public sealed record InfantryRules(int PinChance = 0, int PinTicks = 0);

/// <summary>What is special about people on foot: heavy vehicles run them over, and fire pins them down.</summary>
public sealed partial class World
{
    public InfantryRules Infantry { get; init; } = new();
    private const int PinnedSlowdown = 2; // moves and shoots this many times slower; our own choice

    private readonly int[] soft; // owner + 1 of the crushable unit on a tile, 0 = none; follows from who occupies it

    public bool IsPinned(Unit unit) => unit.PinnedUntil > Tick;

    private bool CanRunOver(Unit unit, Cell c) => unit.Type.Crushes && soft[Map.Index(c)] is var owner && owner != 0 && !AreAllies(owner - 1, unit.Owner);

    /// <summary>As the vehicle moves on to the tile: an enemy on foot does not hold up a tank.</summary>
    private void RunOver(Unit unit, Cell next)
    {
        if (!CanRunOver(unit, next) || units.Find(u => u.Id == OccupantAt(next)) is not { } victim) return;
        victim.Crushed = true;
        hits.Add((victim.Id, Swallow, unit.Id));
    }

    private void Pin(Unit unit, int damage)
    {
        if (Infantry.PinChance > 0 && damage > 0 && unit.Type.CanBePinned && Random(Infantry.PinChance) == 0) unit.PinnedUntil = Tick + Infantry.PinTicks;
    }

    private bool LosesThisTick(Unit unit) => IsPinned(unit) && Tick % PinnedSlowdown != 0;
}
