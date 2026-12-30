namespace Emperor.Sim;

/// <summary>An engineer took over a building. It still is the same one, but <paramref name="From"/> has lost it.</summary>
public sealed record Captured(Building Building, int From, Unit? Engineer) : SimEvent;

/// <summary>Engineers walk up to an enemy building and take it over. That costs them their place among the units.</summary>
public sealed partial class World
{
    private readonly List<(Unit Engineer, Building Building)> captures = new(); // this tick's

    private static bool CanCapture(Unit unit, Entity target) => unit.Type.Captures && target is Building { Type.CanBeCaptured: true };

    private void Seize(Unit unit, Building building)
    {
        if (AreAllies(building.Owner, unit.Owner) || building.SellingLeft > 0 || !Knows(unit.Owner, building))
        {
            Halt(unit);
            return;
        }
        bool Reaches(Cell c) => WayIn(c, building) != null;
        if (!Reaches(unit.PathStart))
        {
            if (unit.RetryIn > 0) unit.RetryIn--;
            else Chase(unit, building, CellSize / 2, Reaches);
            return;
        }
        unit.Path.Clear();
        unit.PathIndex = 0;
        unit.RetryIn = 0;
        if (unit.NextCell == null) captures.Add((unit, building));
    }

    /// <summary>After the damage of the tick: neither the dead take anything nor can ruins be taken. The first one gets it.</summary>
    private void TakeOver()
    {
        foreach (var (unit, building) in captures)
        {
            if (!units.Contains(unit) || !buildings.Contains(building) || AreAllies(building.Owner, unit.Owner)) continue;
            ClearProduction(building); // the money goes back to whoever paid
            int from = building.Owner;
            building.Owner = unit.Owner;
            building.Repairing = building.OwesUnit = false;
            building.Rally = null;
            building.AttackTarget = building.PackingLeft = building.Charge = 0;
            building.PackGoal = null;
            building.SeenBy.Add(from); // he knows where it stands
            Vacate(unit, unit.Cell);
            units.Remove(unit);
            CountPower();
            OpenMarket(building);
            events.Add(new Captured(building, from, unit));
        }
        captures.Clear();
    }
}
