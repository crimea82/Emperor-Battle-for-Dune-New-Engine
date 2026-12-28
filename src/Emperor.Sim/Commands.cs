namespace Emperor.Sim;

/// <summary>Player input. The only way to change a running world, so a game is its setup plus its command log.</summary>
public abstract record Command(int Player, int Unit);
public sealed record MoveCommand(int Player, int Unit, Cell Goal) : Command(Player, Unit);
public sealed record AttackCommand(int Player, int Unit, int Target) : Command(Player, Unit);
public sealed record HarvestCommand(int Player, int Unit) : Command(Player, Unit);
public sealed record StopCommand(int Player, int Unit) : Command(Player, Unit);
