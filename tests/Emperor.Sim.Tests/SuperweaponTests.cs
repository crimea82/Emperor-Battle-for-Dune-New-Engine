using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class SuperweaponTests
{
    private const int Tile = World.CellSize;
    private static readonly Weapon Bomb = new("Bomb", 5000, 0, 1, true, true, Speed: 0, BlastRadius: 3 * Tile, Fades: false);
    private static readonly PoolType Fallout = new("Fallout", 50, new Weapon("Poison", 15, 0, 1, true, false, BlastRadius: 5 * Tile));
    private static BuildingType Palace(StrikeKind kind) => new("Palace", 2, 2, MaxHealth: 20000,
        Special: new Superweapon("Special", kind, 20, kind == StrikeKind.Missile ? Bomb with { Pool = Fallout } : Bomb with { BlastRadius = 4 * Tile }, 60, 1280));

    private static (World, Building) Field(StrikeKind kind)
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 60), 30).ToArray()));
        world.AddPlayer(1000);
        world.AddPlayer(1000);
        return (world, world.AddBuilding(world.Players[0], Palace(kind), new(1, 1)));
    }

    [Fact]
    public void ItHasToChargeEachTime()
    {
        var (world, palace) = Field(StrikeKind.Panic);
        world.Step(new[] { new StrikeCommand(0, palace.Id, new(30, 15)) });
        Assert.Empty(world.Strikes);
        world.Run(20);
        Assert.True(World.IsCharged(palace));
        world.Step(new[] { new StrikeCommand(0, palace.Id, new(30, 15)) });
        Assert.Single(world.Strikes);
        Assert.False(World.IsCharged(palace));
        world.Step(new[] { new StrikeCommand(0, palace.Id, new(30, 15)) });
        Assert.Single(world.Strikes);
    }

    [Fact]
    public void WithoutPowerItChargesSlowly()
    {
        var (world, _) = Field(StrikeKind.Panic);
        Building hungry = world.AddBuilding(world.Players[0], Palace(StrikeKind.Panic) with { PowerUsed = 10 }, new(6, 1));
        world.Run(22);
        Assert.InRange(hungry.Charge, 5, 15);
    }

    [Fact]
    public void TheMissileComesDownNearTheTargetAndLeavesFallout()
    {
        var (world, palace) = Field(StrikeKind.Missile);
        world.Run(20);
        world.Step(new[] { new StrikeCommand(0, palace.Id, new(40, 15)) });
        Strike strike = world.Strikes.Single();
        var aim = strike.Aim;
        Assert.InRange(aim.X, 37 * Tile, 44 * Tile);
        Assert.InRange(aim.Y, 12 * Tile, 19 * Tile);
        var under = new Cell(aim.X / Tile, aim.Y / Tile);
        Unit victim = world.AddUnit(world.Players[1], TestMaps.Tank, under), ours = world.AddUnit(world.Players[0], TestMaps.Tank, new(under.X + 1, under.Y));
        world.Run(strike.Ticks - 3);
        Assert.Contains(victim, world.Units);
        world.Run(4);
        Assert.DoesNotContain(victim, world.Units);
        Assert.DoesNotContain(ours, world.Units);
        Assert.Single(world.Pools);
        Unit late = world.AddUnit(world.Players[1], TestMaps.Tank, under);
        world.Run(20);
        Assert.True(late.Health < 300);
    }

    [Fact]
    public void PanicMakesEnemiesRunAndDeafToOrders()
    {
        var (world, palace) = Field(StrikeKind.Panic);
        Unit enemy = world.AddUnit(world.Players[1], TestMaps.Tank, new(31, 15)), ours = world.AddUnit(world.Players[0], TestMaps.Tank, new(29, 12));
        world.Run(20);
        world.Step(new[] { new StrikeCommand(0, palace.Id, new(30, 15)) });
        for (int i = 0; i < 100 && !world.IsPanicked(enemy); i++) world.Step();
        Assert.False(world.IsPanicked(ours));
        world.Step(new[] { new MoveCommand(1, enemy.Id, new(30, 15)) });
        world.Run(80);
        int away = Math.Max(Math.Abs(enemy.Cell.X - 30), Math.Abs(enemy.Cell.Y - 15));
        Assert.True(away >= 7, $"{away}");
        world.Run(150);
        Assert.False(world.IsPanicked(enemy));
        world.Step(new[] { new MoveCommand(1, enemy.Id, new(50, 25)) });
        world.Run(300);
        Assert.Equal(new Cell(50, 25), enemy.Cell);
    }

    [Fact]
    public void MadnessTurnsThemOnEachOther()
    {
        var (world, palace) = Field(StrikeKind.Madness);
        Unit one = world.AddUnit(world.Players[1], TestMaps.Tank, new(30, 15)), two = world.AddUnit(world.Players[1], TestMaps.Tank, new(32, 15));
        world.Run(20);
        world.Step(new[] { new StrikeCommand(0, palace.Id, new(31, 15)) });
        world.Run(110);
        Assert.True(one.Health < 300 && two.Health < 300);
        world.Run(120);
        int health = one.Health;
        Assert.Equal((Activity.Idle, Activity.Idle), (one.Activity, two.Activity));
        world.Run(60);
        Assert.Equal(health, one.Health);
    }

    [Fact]
    public void WhoIsDugInGetsOutFirst()
    {
        var (world, palace) = Field(StrikeKind.Panic);
        UnitType gun = TestMaps.Tank with { DugIn = TestMaps.Tank };
        Unit enemy = world.AddUnit(world.Players[1], gun, new(31, 15));
        world.Step(new[] { new DeployCommand(1, enemy.Id) });
        world.Run(70);
        Assert.True(enemy.IsDugIn);
        world.Step(new[] { new StrikeCommand(0, palace.Id, new(30, 15)) });
        world.Run(110);
        Assert.False(enemy.IsDugIn);
        Assert.NotEqual(new Cell(31, 15), enemy.Cell);
    }

    [Theory]
    [InlineData(StrikeKind.Missile, true)]
    [InlineData(StrikeKind.Panic, true)]
    [InlineData(StrikeKind.Panic, false)]
    public void TheComputerWaitsForAGoodTarget(StrikeKind kind, bool worthwhile)
    {
        var (world, _) = Field(kind);
        if (kind == StrikeKind.Missile) world.AddBuilding(world.Players[1], new BuildingType("Dear", 3, 3, Cost: 2500), new(40, 15));
        else for (int i = 0; i < (worthwhile ? 4 : 1); i++) world.AddUnit(world.Players[1], TestMaps.Tank, new(40 + i, 15));
        var ai = new ComputerPlayer(0);
        bool struck = false;
        for (int i = 0; i < 100; i++)
        {
            world.Step(ai.Think(world));
            struck |= world.Strikes.Count > 0;
        }
        Assert.Equal(worthwhile, struck);
    }
}
