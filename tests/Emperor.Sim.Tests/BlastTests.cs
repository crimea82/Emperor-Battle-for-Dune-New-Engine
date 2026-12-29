using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class BlastTests
{
    private static readonly Weapon Bomb = new("Bomb", Damage: 40, Range: 10 * World.CellSize, ReloadTicks: 1000, Speed: 512,
        BlastRadius: 2 * World.CellSize, FriendlyPercent: 50);
    private static readonly UnitType Truck = new("Truck", MoveClass.Vehicle, 100, MaxHealth: 100);
    private static readonly UnitType Bird = new("Bird", MoveClass.Air, 100, MaxHealth: 100);

    private readonly World world = new(TestMaps.Parse(Enumerable.Repeat(new string('#', 40), 15).ToArray()));
    private readonly Player me, enemy;
    public BlastTests() => (me, enemy) = (world.AddPlayer(), world.AddPlayer());

    private Unit Fire(Weapon weapon, Cell from)
    {
        var gun = world.AddUnit(me, new("Gun", MoveClass.Vehicle, 100, Weapon: weapon), from);
        world.Step(new[] { new AttackCommand(0, gun.Id, world.Units[0].Id) });
        world.Run(40);
        return gun;
    }

    [Theory]
    [InlineData(512, false, 60, 80)]
    [InlineData(0, false, 60, 80)] // hits at once
    [InlineData(512, true, 80, 90)] // one of two tiles away: half
    public void ABlastReachesNeighbours(int speed, bool fades, int near, int friend)
    {
        var target = world.AddUnit(enemy, Truck, new(10, 7));
        var beside = world.AddUnit(enemy, Truck, new(11, 7));
        var mine = world.AddUnit(me, Truck, new(10, 8));
        var far = world.AddUnit(enemy, Truck, new(13, 7));
        var above = world.AddUnit(enemy, Bird, new(10, 6));
        var hut = world.AddBuilding(enemy, new BuildingType("Hut", 1, 1), new(9, 5));
        Fire(Bomb with { Speed = speed, Fades = fades }, new(2, 7));
        Assert.Equal((60, near, friend, 100, 100), (target.Health, beside.Health, mine.Health, far.Health, above.Health));
        Assert.True(hut.Health < hut.Type.MaxHealth);
    }

    [Fact]
    public void TheShooterIsSpared()
    {
        var target = world.AddUnit(enemy, Truck, new(10, 7));
        var gun = Fire(Bomb, new(9, 7));
        Assert.Equal((60, gun.Type.MaxHealth), (target.Health, gun.Health));
    }

    [Fact]
    public void BothWeaponsFireInTheirOwnRhythm()
    {
        var target = world.AddUnit(enemy, Truck with { MaxHealth = 10000 }, new(10, 7));
        var walker = world.AddUnit(me, new("Walker", MoveClass.Vehicle, 100, Weapon: new("A", 100, 10 * World.CellSize, 60), Second: new("B", 1, 10 * World.CellSize, 40)), new(5, 7));
        world.Step(new[] { new AttackCommand(0, walker.Id, target.Id) });
        world.Run(119); // A at 0 and 60, B at 0, 40 and 80
        Assert.Equal(10000 - 203, target.Health);
    }

    [Fact]
    public void TheSecondWeaponGuardsAgainstWhatTheFirstCannotHit()
    {
        var bird = world.AddUnit(enemy, Bird, new(10, 7));
        world.AddUnit(me, new("Walker", MoveClass.Vehicle, 100, Weapon: new("A", 100, 10 * World.CellSize, 60), Second: new("B", 1, 10 * World.CellSize, 1000, HitsAir: true)), new(5, 7));
        world.Run(30);
        Assert.Equal(99, bird.Health);
    }
}
