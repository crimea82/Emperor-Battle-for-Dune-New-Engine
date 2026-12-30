namespace Emperor.Sim;

/// <summary>The Deviator's gas: whoever it hits fights for the other side for a while.</summary>
public sealed partial class World
{
    private readonly List<(Unit Unit, int Owner, int Ticks)> gassed = new();

    public static bool CanDeviate(Weapon weapon, Entity target) => weapon.DeviateTicks > 0 && target is Unit { Type: { CanBeDeviated: true, MoveClass.Flies: false } };

    /// <summary>After the damage of a tick, so that it does not matter who fired first. Then lets those go whose time is up.</summary>
    private void Deviate()
    {
        foreach (var (unit, owner, ticks) in gassed)
        {
            if (!units.Contains(unit)) continue;
            unit.DeviatedUntil = owner == unit.Home ? 0 : Tick + ticks;
            if (unit.Owner != owner) ChangeSides(unit, owner);
        }
        gassed.Clear();
        foreach (Unit unit in AllUnits.Where(u => u.IsDeviated && Tick >= u.DeviatedUntil).ToList())
        {
            unit.DeviatedUntil = 0;
            ChangeSides(unit, unit.Home);
        }
    }

    private void ChangeSides(Unit unit, int owner)
    {
        Halt(unit);
        Expose(unit, StealthDelay);
        unit.Owner = owner;
        // Harvesters go back to work at home, but do not work for the enemy on their own.
        unit.AutoHarvest = unit.Type.IsHarvester && owner == unit.Home;
        events.Add(new ChangedSides(unit));
    }
}
