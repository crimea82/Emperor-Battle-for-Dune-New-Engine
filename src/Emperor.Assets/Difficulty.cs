namespace Emperor.Assets;

/// <summary>The original's levels, by the names in its rules.</summary>
public enum Difficulty { Easy, Normal, Hard }

public static class Difficulties
{
    /// <summary>What the computer plays at when a person has chosen this: its game is easy when theirs is hard, say the comments in the rules.</summary>
    public static Difficulty ForComputer(this Difficulty chosen) => Difficulty.Hard - (int)chosen;
}
