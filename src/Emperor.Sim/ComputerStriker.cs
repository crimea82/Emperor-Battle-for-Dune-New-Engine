namespace Emperor.Sim;

public sealed partial class ComputerPlayer
{
    private const int SafeDistance = 8;        // tiles between a missile's target and anything of our own
    private const int StrikeWorth = 2000;      // credits that a missile should at least be able to hit
    private const int StrikeCrowd = 3;         // fighting units for a strike that only confuses them

    /// <summary>Uses a palace's weapon where the most is within its reach, and waits if that is not much.</summary>
    private void Strike(World world, List<Entity> enemies, List<Command> orders)
    {
        foreach (Building palace in world.Buildings.Where(b => b.Owner == player && World.IsCharged(b)))
        {
            Superweapon special = palace.Type.Special!;
            int radius = special.Weapon.BlastRadius / World.CellSize;
            bool missile = special.Kind == StrikeKind.Missile;
            var victims = enemies.Where(e => missile || e is Unit { Type: { Weapon: not null, MoveClass.Flies: false } }).ToList();
            Cell? best = null;
            long most = 0;
            foreach (Entity e in victims)
            {
                Cell at = Middle(e);
                if (missile && (world.Units.Any(u => u.Owner == player && DistanceSquared(at, u) < SafeDistance * SafeDistance) || world.Buildings.Any(b => b.Owner == player && DistanceSquared(at, b) < SafeDistance * SafeDistance))) continue;
                long worth = victims.Where(v => DistanceSquared(at, v) <= radius * radius).Sum(v => !missile ? 1L : v is Building b ? b.Type.Cost : ((Unit)v).Type.Cost);
                if (worth > most) (best, most) = (at, worth);
            }
            if (best is { } target && most >= (missile ? StrikeWorth : StrikeCrowd)) orders.Add(new StrikeCommand(player, palace.Id, target));
        }
    }

    private static Cell Middle(Entity e) => e is Building b ? new Cell(b.Origin.X + b.Type.Width / 2, b.Origin.Y + b.Type.Height / 2) : ((Unit)e).Cell;
}
