namespace Emperor.Sim;

/// <summary>Walls, which go up a stretch at a time, and what the outpost is good for.</summary>
public sealed partial class World
{
    public const int LongestWall = 16; // tiles in one stretch; our own choice

    /// <summary>The map of the surroundings works while there is an outpost, and power for it.</summary>
    public bool HasRadar(int player) => !players[player].LowPower && buildings.Exists(b => b.Owner == player && b.Type.IsRadar && b.SellingLeft == 0);

    /// <summary>A straight line from one tile towards another, whichever way is longer.</summary>
    public static IReadOnlyList<Cell> Stretch(Cell from, Cell to)
    {
        int dx = to.X - from.X, dy = to.Y - from.Y;
        bool across = Math.Abs(dx) >= Math.Abs(dy);
        int length = Math.Min(Math.Abs(across ? dx : dy), LongestWall - 1), step = Math.Sign(across ? dx : dy);
        return Enumerable.Range(0, length + 1).Select(i => across ? new Cell(from.X + i * step, from.Y) : new Cell(from.X, from.Y + i * step)).ToList();
    }

    /// <summary>The first piece is the one that was ordered, each further one costs as much again. What is in the way is left out.</summary>
    private void BuildWall(Building yard, BuildingType type, Cell from, Cell to)
    {
        Player player = players[yard.Owner];
        bool paid = false;
        foreach (Cell c in Stretch(from, to))
        {
            if (!CanPlace(type, c) || !IsNearBase(yard.Owner, type, c)) continue;
            if (paid)
            {
                if (player.Credits < type.Cost) break;
                player.Credits -= type.Cost;
            }
            else
            {
                yard.Items.RemoveAt(0);
                yard.Progress = yard.Paid = 0;
                paid = true;
            }
            AddBuilding(player, type, c);
        }
    }
}
