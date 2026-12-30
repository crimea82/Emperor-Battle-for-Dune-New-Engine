namespace Emperor.Sim;

/// <summary>
/// Units with two roles: some set up a bigger gun and cannot move while it stands, and Dust Scouts dive.
/// What they are meanwhile is a type of its own, <see cref="UnitType.DugIn"/>.
/// </summary>
public sealed partial class World
{
    /// <summary>For setting up as well as for packing up; about the length of the original animations.</summary>
    public const int DigTicks = 60;

    private static UnitType TypeOf(Unit unit, int level) => (unit.IsDugIn ? unit.BaseType.DugIn! : unit.IsRiding ? unit.BaseType.Mount! : unit.BaseType).AtLevel(level);

    public bool CanDigIn(Unit unit) => unit.BaseType.DugIn != null && (unit.BaseType.DigsInOn is not { } ground || Map.TerrainAt(unit.PathStart) == ground);

    /// <summary>True while the unit is busy with it. Whoever is told to go somewhere packs up by himself first.</summary>
    private bool Dig(Unit unit)
    {
        if (unit.DigLeft > 0)
        {
            if (--unit.DigLeft > 0) return true;
            unit.IsDugIn = !unit.IsDugIn;
            unit.Type = TypeOf(unit, unit.Level);
            return true;
        }
        if (unit.BaseType.DugIn == null || unit.NextCell != null) return false;
        if (unit.Activity == Activity.Deploying)
        {
            Halt(unit);
            if (!unit.IsDugIn && !CanDigIn(unit)) return false;
        }
        else if (!unit.IsDugIn || !unit.HasPath) return false;
        unit.DigLeft = DigTicks;
        if (unit.IsDugIn) Expose(unit, StealthDelay);
        return true;
    }

    private static bool IsRooted(Unit unit) => unit.IsDugIn || unit.DigLeft > 0;
}
