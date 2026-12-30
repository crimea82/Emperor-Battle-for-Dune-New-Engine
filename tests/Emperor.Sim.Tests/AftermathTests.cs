using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class AftermathTests
{
    private static readonly Weapon Poison = new("Poison", 2, 0, 1, BlastRadius: 3 * World.CellSize / 2, FriendlyPercent: 0, Ignites: false, ArmourPercent: new Dictionary<string, int> { ["Heavy"] = 0 });
    private static readonly Weapon Flame = Poison with { Name = "Flame", Damage = 10, FriendlyPercent = 100, Ignites = true, ArmourPercent = null };
    private static readonly Weapon Catapult = new("Catapult", 1, 10 * World.CellSize, 1000, Speed: 512, Ignites: false, Pool: new("Pool", 100, Poison, Flame, 5));
    private static readonly UnitType Thing = new("Thing", MoveClass.Vehicle, 200, MaxHealth: 10000);

    private static World Field(string row = "########################")
    {
        var world = new World(TestMaps.Parse(200, Enumerable.Repeat(row, 7).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        return world;
    }

    [Fact]
    public void APoolPoisonsWhoeverStandsInIt()
    {
        World world = Field();
        world.AddUnit(world.Players[0], Thing with { Weapon = Catapult }, new(2, 3));
        Unit foe = world.AddUnit(world.Players[1], Thing, new(10, 3)), heavy = world.AddUnit(world.Players[1], Thing with { Armour = "Heavy" }, new(11, 3)), friend = world.AddUnit(world.Players[0], Thing, new(10, 4));
        world.Run(40);
        Assert.False(Assert.Single(world.Pools).IsBurning);
        int before = foe.Health, unhurt = heavy.Health;
        world.Run(20);
        Assert.Equal(before - 40, foe.Health);
        Assert.Equal((unhurt, friend.Type.MaxHealth), (heavy.Health, friend.Health));
        world.Run(100);
        Assert.Empty(world.Pools);
    }

    [Fact]
    public void AShotSetsItOnFire()
    {
        World world = Field();
        world.AddUnit(world.Players[0], Thing with { Weapon = Catapult }, new(2, 3));
        Unit foe = world.AddUnit(world.Players[1], Thing, new(10, 3));
        world.Run(40);
        world.AddUnit(world.Players[0], Thing with { Weapon = TestMaps.Cannon with { Range = 9 * World.CellSize, ReloadTicks = 1000 } }, new(5, 5));
        world.Run(10);
        Assert.True(Assert.Single(world.Pools).IsBurning);
        int before = foe.Health;
        world.Run(5);
        Assert.Equal(before - 50, foe.Health);
        world.Run(20);
        Assert.Empty(world.Pools); // five times as fast
    }

    [Fact]
    public void DamageSlowsDown()
    {
        World world = Field();
        Unit car = world.AddUnit(world.Players[0], Thing with { HurtSlowdown = 75, HurtSlowdownTicks = 100 }, new(1, 1)), other = world.AddUnit(world.Players[0], Thing, new(1, 5));
        world.AddUnit(world.Players[1], Thing with { Weapon = TestMaps.Cannon with { Range = 9 * World.CellSize, ReloadTicks = 1000 } }, new(4, 2));
        world.Run(20);
        world.Step(new[] { new MoveCommand(0, car.Id, new(12, 1)), new MoveCommand(0, other.Id, new(12, 5)) });
        world.Run(25);
        Assert.True(world.IsSlowed(car));
        Assert.InRange((car.Position.X - 1536) * 4, (other.Position.X - 1536) * 9 / 10, (other.Position.X - 1536) * 11 / 10);
        world.Run(100);
        Assert.False(world.IsSlowed(car));
    }

    [Fact]
    public void SomeVehiclesSpoilSpice()
    {
        World world = Field("************************");
        Unit saw = world.AddUnit(world.Players[0], Thing with { SpoilsSpice = 150 }, new(1, 3));
        world.Step(new[] { new MoveCommand(0, saw.Id, new(5, 3)) });
        world.Run(60);
        Assert.Equal(new[] { 200, 50, 50, 50, 50, 200 }, Enumerable.Range(1, 6).Select(x => world.Map.SpiceAt(new(x, 3))));
    }

    [Fact]
    public void AWaveGoesThroughEverybody()
    {
        World world = Field();
        Weapon wave = new("Wave", 100, 10 * World.CellSize, 1000, Speed: 600, FriendlyPercent: 50, Pierces: true);
        Unit gun = world.AddUnit(world.Players[0], Thing with { Weapon = wave }, new(2, 3));
        Unit friend = world.AddUnit(world.Players[0], Thing, new(4, 3)), first = world.AddUnit(world.Players[1], Thing, new(6, 3)), second = world.AddUnit(world.Players[1], Thing, new(9, 3));
        Unit beside = world.AddUnit(world.Players[1], Thing, new(8, 5)), beyond = world.AddUnit(world.Players[1], Thing, new(14, 3));
        world.Run(60);
        Assert.Equal(new[] { 0, 50, 100, 100, 0, 0 }, new[] { gun, friend, first, second, beside, beyond }.Select(u => u.Type.MaxHealth - u.Health));
    }

    [Fact]
    public void AReactorTakesEverybodyAlong()
    {
        World world = Field();
        UnitType reactor = Thing with { Meltdown = new("Reactor", 20000, 0, 1, BlastRadius: 3 * World.CellSize) };
        Unit bomb = world.AddUnit(world.Players[0], reactor, new(5, 3)), foe = world.AddUnit(world.Players[1], Thing, new(7, 3)), far = world.AddUnit(world.Players[1], Thing, new(12, 3));
        world.Step(new[] { new DeployCommand(0, bomb.Id) });
        world.Run(World.MeltdownTicks / 2);
        Assert.InRange(bomb.MeltdownLeft, 1, World.MeltdownTicks);
        world.Step(new[] { new StopCommand(0, bomb.Id) });
        world.Run(World.MeltdownTicks);
        Assert.Contains(bomb, world.Units);
        world.Step(new[] { new DeployCommand(0, bomb.Id) });
        world.Run(World.MeltdownTicks + 5);
        Assert.Equal(far, Assert.Single(world.Units));
        Assert.Equal(0, foe.Health);
    }
}
