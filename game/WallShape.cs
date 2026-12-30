namespace Emperor.Game;

/// <summary>Which of the original's pieces fits between the neighbours, and how far to turn it.</summary>
public static class WallShape
{
    // Neighbours, in the order in which a quarter turn takes them to each other.
    public const int West = 1, South = 2, East = 4, North = 8;

    private static readonly (string Piece, int Joins)[] pieces =
        [("", 0), ("_End", West), ("_Middle", West | East), ("_Corner", West | South), ("_TJoin", West | South | East), ("_Cross", West | South | East | North)];

    /// <returns>The end of the model's name, and the number of quarter turns.</returns>
    public static (string Piece, int Turns) Of(int neighbours)
    {
        foreach (var (piece, joins) in pieces)
            for (int turns = 0; turns < 4; turns++)
                if ((((joins << turns) | (joins >> (4 - turns))) & 15) == neighbours) return (piece, turns);
        throw new ArgumentOutOfRangeException(nameof(neighbours));
    }
}
