namespace Emperor.Sim;

/// <summary>Units that cannot be seen while they stand still. Nobody aims at what he does not see, but stray shots and blasts still hurt it.</summary>
public sealed partial class World
{
    public const int StealthDelay = 30;       // ticks from standing still until hidden; as in the original rules
    public const int StealthDelayFiring = 10; // the same after a shot
    private const int NoticeRange = CellSize * 3 / 2; // anybody on the ground sees what is on the next tile; our own choice

    /// <summary>After it has moved or fired. Whoever has no building left cannot hide, or the last units might never be found; our own choice.</summary>
    private void Hide(Unit unit)
    {
        if (unit.Type.AlwaysHides) unit.Exposed = Math.Max(0, unit.Exposed - 1);
        else if (unit.NextCell != null || !unit.Type.HidesWhenStill) unit.Exposed = StealthDelay;
        else if (unit.Exposed > 0) unit.Exposed--;
        SetHidden(unit, unit.Exposed == 0 && buildings.Exists(b => b.Owner == unit.Owner && !b.Type.IsWall));
    }

    private void Expose(Unit unit, int ticks)
    {
        unit.Exposed = Math.Max(unit.Exposed, ticks);
        SetHidden(unit, false);
    }

    private void SetHidden(Unit unit, bool hidden)
    {
        if (unit.IsHidden == hidden) return;
        unit.IsHidden = hidden;
        events.Add(new StealthChanged(unit));
    }

    /// <summary>Whether a player can see this. Scouts and turrets find hidden units from further away than others.</summary>
    public bool CanSee(int player, Entity e)
    {
        if (SharesSight(e.Owner, player)) return true;
        if (!IsInView(player, e)) return false;
        if (e is not Unit { IsHidden: true } hidden) return true;
        foreach (Unit u in units)
            if (SharesSight(u.Owner, player) && InRange(u.Position, hidden, Math.Max(u.Type.DetectionRange, u.Type.MoveClass.Flies ? 0 : NoticeRange))) return true;
        foreach (Building b in buildings)
            if (SharesSight(b.Owner, player) && b.Type.DetectionRange > 0 && InRange(Centre(b), hidden, b.Type.DetectionRange)) return true;
        return false;
    }
}
