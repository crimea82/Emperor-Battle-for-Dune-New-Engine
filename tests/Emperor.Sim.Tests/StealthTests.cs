using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class StealthTests
{
    private const int Tile = World.CellSize;
    private static readonly Weapon Rifle = new("Rifle", 10, 8 * Tile, 76);
    private static readonly UnitType Sneak = new("Sneak", MoveClass.Infantry, 128, MaxHealth: 500, HidesWhenStill: true);
    private static readonly UnitType Sniper = Sneak with { Name = "Sniper", Weapon = Rifle };
    private static readonly UnitType Guard = new("Guard", MoveClass.Vehicle, 128, MaxHealth: 5000, Weapon: new("Gun", 10, 6 * Tile, 20));
    private static readonly UnitType Scout = new("Scout", MoveClass.Infantry, 128, DetectionRange: 5 * Tile, Spared: true);
    private static readonly BuildingType Hut = new("Hut", 2, 2, MaxHealth: 500);

    /// <summary>Both have a building far away, as nobody could hide without.</summary>
    private static World Field()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 60), 15).ToArray()));
        for (int i = 0; i < 2; i++) world.AddBuilding(world.AddPlayer(), Hut, new(57, 1 + 10 * i));
        return world;
    }

    private static Unit Add(World world, int player, UnitType type, int x, int y = 7) => world.AddUnit(world.Players[player], type, new(x, y));

    [Fact]
    public void HidesAfterStandingStillAndShowsWhenItMoves()
    {
        World world = Field();
        Unit sneak = Add(world, 0, Sneak, 5);
        world.Run(World.StealthDelay - 1);
        Assert.False(sneak.IsHidden);
        world.Step();
        Assert.True(sneak.IsHidden);
        Assert.Same(sneak, Assert.Single(world.Events.OfType<StealthChanged>()).Unit);
        Assert.True(world.CanSee(0, sneak));
        Assert.False(world.CanSee(1, sneak));
        world.Step(new[] { new MoveCommand(0, sneak.Id, new(8, 7)) });
        Assert.False(sneak.IsHidden);
        while (sneak.Activity != Activity.Idle) { Assert.True(world.CanSee(1, sneak)); world.Step(); }
        world.Run(World.StealthDelay + 1);
        Assert.True(sneak.IsHidden);
    }

    [Fact]
    public void NobodyAimsAtWhatHeCannotSee()
    {
        World world = Field();
        Unit sneak = Add(world, 0, Sneak, 5);
        world.Run(40);
        Unit guard = Add(world, 1, Guard, 9);
        world.Run(100);
        world.Step(new[] { new AttackCommand(1, guard.Id, sneak.Id) });
        world.Run(100);
        Assert.Equal((500, Activity.Idle), (sneak.Health, guard.Activity));
        world.Step(new[] { new MoveCommand(1, guard.Id, new(6, 7)) }); // the next tile gives it away
        world.Run(200);
        Assert.True(sneak.Health < 500);
    }

    [Fact]
    public void ScoutsAndTurretsFindIt()
    {
        World world = Field();
        Unit sneak = Add(world, 0, Sneak, 15);
        world.Run(40);
        Add(world, 1, Guard, 19);
        Unit scout = Add(world, 1, Scout, 21);
        world.Run(40);
        Assert.Equal(500, sneak.Health);
        world.Step(new[] { new MoveCommand(1, scout.Id, new(20, 7)) });
        world.Run(60);
        Assert.True(sneak.Health < 500);

        world = Field();
        sneak = Add(world, 0, Sneak, 15);
        world.Run(40);
        world.AddBuilding(world.Players[1], new BuildingType("Blind", 1, 1, Weapon: Guard.Weapon), new(18, 7));
        world.Run(60);
        Assert.Equal(500, sneak.Health);
        world.AddBuilding(world.Players[1], new BuildingType("Tower", 1, 1, Weapon: Guard.Weapon, DetectionRange: 3 * Tile), new(18, 8));
        Assert.False(world.CanSee(1, sneak)); // a little more than three tiles, across
        world.AddBuilding(world.Players[1], new BuildingType("Tower", 1, 1, Weapon: Guard.Weapon, DetectionRange: 3 * Tile), new(15, 10));
        world.Run(60);
        Assert.True(sneak.Health < 500);
    }

    [Fact]
    public void AShotGivesItAwayForAMoment()
    {
        World world = Field();
        Unit sniper = Add(world, 0, Sniper, 5);
        world.Run(40);
        Unit prey = Add(world, 1, Sneak with { HidesWhenStill = false }, 12);
        while (prey.Health == 500 && world.Tick < 200) world.Step();
        Assert.True(world.CanSee(1, sniper));
        int seen = 0;
        while (!sniper.IsHidden) { world.Step(); seen++; }
        Assert.Equal(World.StealthDelayFiring, seen + 1);
        world.Run(80);
        Assert.Equal(480, prey.Health); // and it goes on shooting
    }

    [Fact]
    public void BlastsStillHurtIt()
    {
        World world = Field();
        Unit sneak = Add(world, 0, Sneak, 5);
        world.Run(40);
        Unit bomb = Add(world, 1, new("Bomb", MoveClass.Vehicle, 0, Bomb: new("Bomb", 100, 0, 1, BlastRadius: 4 * Tile)), 8);
        world.Step(new[] { new DeployCommand(1, bomb.Id) });
        world.Run(World.PrimeTicks + 1);
        Assert.Equal(400, sneak.Health);
        Assert.True(sneak.IsHidden);
    }

    [Fact]
    public void WithoutABaseNobodyHides()
    {
        World world = Field();
        Unit sneak = Add(world, 0, Sneak, 5);
        world.Run(40);
        world.Step(new[] { new SellCommand(0, world.Buildings.First(b => b.Owner == 0).Id) });
        world.Run(World.SellTicks + 1);
        Assert.False(sneak.IsHidden);
    }

    [Fact]
    public void APlayerWithNothingButScoutsIsBeaten()
    {
        World world = new(TestMaps.Parse(Enumerable.Repeat(new string('#', 20), 5).ToArray()));
        world.AddPlayer();
        Add(world, 0, Scout, 5, 2);
        Assert.True(world.IsBeaten(0));
        Add(world, 0, Sneak, 7, 2);
        Assert.False(world.IsBeaten(0));
    }

    [Fact]
    public void PromotionsCanTeachIt()
    {
        UnitType student = Guard with { Promotions = [new(5), new(10, Hides: true), new(20)] };
        Assert.Equal((false, true, true), (student.AtLevel(1).HidesWhenStill, student.AtLevel(2).HidesWhenStill, student.AtLevel(3).HidesWhenStill));
    }

    [Fact]
    public void ACarryallCannotPickUpAHiddenEnemy()
    {
        World world = Field();
        Unit sneak = Add(world, 0, Sneak, 5);
        world.Run(40);
        Unit lift = Add(world, 1, new("Lift", MoveClass.Air, 300, Carries: Carries.Anything), 9);
        world.Step(new[] { new CarryCommand(1, lift.Id, sneak.Id) });
        Assert.Equal(Activity.Idle, lift.Activity);
    }

    [Fact]
    public void TheComputerDoesNotCheat()
    {
        World world = Field();
        Unit sneak = Add(world, 0, Sniper, 50, 11);
        Unit guard = Add(world, 1, Guard, 45, 11);
        var computer = new ComputerPlayer(1);
        Assert.Contains(computer.Think(world), c => c is AttackCommand a && a.Target == sneak.Id);
        world = Field();
        sneak = Add(world, 0, Sniper, 50, 11);
        world.Run(50);
        Add(world, 1, Guard, 45, 11);
        Assert.DoesNotContain(new ComputerPlayer(1).Think(world), c => c is AttackCommand a && a.Target == sneak.Id);
    }
}
