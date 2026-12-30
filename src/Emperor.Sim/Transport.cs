namespace Emperor.Sim;

/// <summary>Personnel carriers: soldiers on foot get in one by one and out all together. Whoever is inside goes down with the vehicle.</summary>
public sealed partial class World
{
    private const int DoorReach = CellSize * 3 / 2; // the next tile, also across a corner
    private const int GetOutRadius = 3;             // tiles; whoever finds no room stays inside

    private readonly List<(Unit Man, Unit Vehicle)> boardings = new(); // this tick's

    /// <summary>Whether it makes sense to send him there.</summary>
    public static bool CanBoard(Unit man, Unit vehicle) => man.Type.OnFoot && vehicle.Owner == man.Owner && vehicle != man && vehicle.Riders.Count < vehicle.Type.Seats;

    private void Board(Unit man)
    {
        if (units.Find(u => u.Id == man.Vehicle) is not { } vehicle || !CanBoard(man, vehicle))
        {
            Halt(man);
            return;
        }
        bool Reaches(Cell c) => InRange(Centre(c), vehicle, DoorReach);
        if (!Reaches(man.PathStart) || vehicle.NextCell != null)
        {
            if (man.RetryIn > 0) man.RetryIn--;
            else Chase(man, vehicle, DoorReach, Reaches);
            return;
        }
        man.Path.Clear();
        man.PathIndex = 0;
        man.RetryIn = 0;
        if (man.NextCell == null) boardings.Add((man, vehicle));
    }

    /// <summary>After all have moved, as this changes who is on the map.</summary>
    private void GetInAndOut()
    {
        foreach (var (man, vehicle) in boardings)
        {
            if (!CanBoard(man, vehicle)) continue; // somebody else took the last seat
            Vacate(man, man.Cell);
            units.Remove(man);
            Halt(man);
            Expose(man, StealthDelay);
            vehicle.RiderList.Add(man);
        }
        boardings.Clear();
        for (int i = units.Count - 1; i >= 0; i--)
        {
            Unit vehicle = units[i];
            if (vehicle.Activity != Activity.Deploying || vehicle.Riders.Count == 0 || vehicle.NextCell != null) continue;
            foreach (Unit man in vehicle.Riders.ToList())
            {
                if (Placement.Around(vehicle.Cell, GetOutRadius).Where(c => CanLand(man, c)).Cast<Cell?>().FirstOrDefault() is not { } free) break;
                vehicle.RiderList.Remove(man);
                man.Cell = free;
                units.Add(man);
                Occupy(man, free);
                Halt(man);
            }
            Halt(vehicle);
        }
    }
}
