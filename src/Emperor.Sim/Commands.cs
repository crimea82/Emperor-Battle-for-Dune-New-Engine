namespace Emperor.Sim;

/// <summary>Player input. The only way to change a running world, so a game is its setup plus its command log.</summary>
public abstract record Command(int Player);

public abstract record UnitCommand(int Player, int Unit) : Command(Player);
public sealed record MoveCommand(int Player, int Unit, Cell Goal) : UnitCommand(Player, Unit);
public sealed record AttackCommand(int Player, int Unit, int Target) : UnitCommand(Player, Unit);
public sealed record HarvestCommand(int Player, int Unit) : UnitCommand(Player, Unit);
public sealed record StopCommand(int Player, int Unit) : UnitCommand(Player, Unit);
/// <summary>Turns a construction vehicle into a construction yard where it stands, if there is room. A saboteur blows himself up on the spot, an aircraft with a bomb itself.</summary>
public sealed record DeployCommand(int Player, int Unit) : UnitCommand(Player, Unit);
/// <summary>Sends a repair vehicle to one of the player's own units, wherever that goes.</summary>
public sealed record MendCommand(int Player, int Unit, int Target) : UnitCommand(Player, Unit);
/// <summary>Sends a carryall to pick up a unit on the ground, no matter whose.</summary>
public sealed record CarryCommand(int Player, int Unit, int Target) : UnitCommand(Player, Unit);
/// <summary>Has a carryall take what it holds to the goal and put it down there.</summary>
public sealed record SetDownCommand(int Player, int Unit, Cell Goal) : UnitCommand(Player, Unit);

/// <summary>Like <see cref="PlaceCommand"/>, for a stretch of wall from one tile to another.</summary>
public sealed record PlaceWallCommand(int Player, int Building, Cell From, Cell To) : BuildingCommand(Player, Building);

/// <summary>To a starport.</summary>
public abstract record TradeCommand(int Player, int Building) : BuildingCommand(Player, Building);
/// <summary>Puts one of the starport's goods into the basket and pays for it.</summary>
public sealed record BuyCommand(int Player, int Building, int Item) : TradeCommand(Player, Building);
/// <summary>The other way round, at the same price.</summary>
public sealed record PutBackCommand(int Player, int Building, int Item) : TradeCommand(Player, Building);
/// <summary>Orders what is in the basket.</summary>
public sealed record SendFrigateCommand(int Player, int Building) : TradeCommand(Player, Building);

/// <summary>For soldiers on foot: get into a vehicle with free seats. <see cref="DeployCommand"/> lets everybody out.</summary>
public sealed record BoardCommand(int Player, int Unit, int Target) : UnitCommand(Player, Unit);

public abstract record BuildingCommand(int Player, int Building) : Command(Player);
/// <param name="Item">Index into the building type's <see cref="BuildingType.Produces"/> or <see cref="BuildingType.Builds"/> list.</param>
public sealed record TrainCommand(int Player, int Building, int Item) : BuildingCommand(Player, Building);
/// <summary>Puts the finished building of a construction yard on the map.</summary>
public sealed record PlaceCommand(int Player, int Building, Cell Origin) : BuildingCommand(Player, Building);
/// <summary>Turns a construction yard back into a vehicle, which then drives to the goal. What was in production is refunded.</summary>
public sealed record PackCommand(int Player, int Building, Cell Goal) : BuildingCommand(Player, Building);
/// <summary>Starts upgrading a building, or gives up and gets back what was paid. Production goes on meanwhile.</summary>
public sealed record UpgradeCommand(int Player, int Building, bool On) : BuildingCommand(Player, Building);
/// <summary>Starts or stops repairing a damaged building, which costs credits bit by bit.</summary>
public sealed record RepairCommand(int Player, int Building, bool On) : BuildingCommand(Player, Building);
/// <summary>Takes a building down for part of its price. Cannot be undone.</summary>
public sealed record SellCommand(int Player, int Building) : BuildingCommand(Player, Building);
/// <summary>Removes the last queued item of this kind and refunds what was paid for it.</summary>
public sealed record CancelTrainCommand(int Player, int Building, int Item) : BuildingCommand(Player, Building);
/// <summary>Where new units go; null to leave them at the exit.</summary>
public sealed record RallyCommand(int Player, int Building, Cell? Goal) : BuildingCommand(Player, Building);
