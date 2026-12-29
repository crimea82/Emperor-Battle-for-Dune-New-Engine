using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class ProjectileTests
{
    private static readonly Weapon Slow = new("Slow", Damage: 40, Range: 10 * World.CellSize, ReloadTicks: 1000, Speed: 512);
    private static readonly UnitType Runner = new("Runner", MoveClass.Vehicle, 400, MaxHealth: 100);

    private static (World World, Unit Gun, Player Enemy) Setup(Weapon weapon)
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 40), 15).ToArray()));
        Player me = world.AddPlayer(), enemy = world.AddPlayer();
        return (world, world.AddUnit(me, new("Gun", MoveClass.Vehicle, 100, Weapon: weapon), new(2, 7)), enemy);
    }

    private static List<Impact> Watch(World world, int ticks)
    {
        var impacts = new List<Impact>();
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            impacts.AddRange(world.Events.OfType<Impact>());
        }
        return impacts;
    }

    [Fact]
    public void DamageArrivesWithTheShot()
    {
        var (world, gun, enemy) = Setup(Slow);
        var target = world.AddUnit(enemy, Runner, new(10, 7)); // 8 tiles, half a tile per tick
        world.Step(new[] { new AttackCommand(0, gun.Id, target.Id) });
        Assert.Contains(new ShotFired(gun.Id, target.Id), world.Events);
        world.Run(14);
        Assert.Equal((100, 1), (target.Health, world.Projectiles.Count));
        world.Step();
        Assert.Equal((60, 0), (target.Health, world.Projectiles.Count));
        Assert.Equal(target.Id, Assert.Single(world.Events.OfType<Impact>()).Victim);
    }

    [Theory]
    [InlineData(false, 100)]
    [InlineData(true, 60)]
    public void OnlyHomingShotsFollowATargetThatDrivesOn(bool homing, int health)
    {
        var (world, gun, enemy) = Setup(Slow with { Homing = homing });
        var target = world.AddUnit(enemy, Runner, new(10, 7));
        world.Step(new Command[] { new AttackCommand(0, gun.Id, target.Id), new MoveCommand(1, target.Id, new(10, 14)) });
        gun.Pursue = false;
        var impact = Assert.Single(Watch(world, 60));
        Assert.Equal(health, target.Health);
        Assert.Equal(homing ? target.Id : 0, impact.Victim);
    }

    [Fact]
    public void AMissCanHitWhoeverStandsThere()
    {
        var (world, gun, enemy) = Setup(Slow);
        var target = world.AddUnit(enemy, Runner, new(10, 7));
        world.Step(new Command[] { new AttackCommand(0, gun.Id, target.Id), new MoveCommand(1, target.Id, new(10, 14)) });
        gun.Pursue = false;
        world.Run(5);
        var other = world.AddBuilding(enemy, new BuildingType("Hut", 1, 1), new(10, 7));
        Watch(world, 30);
        Assert.Equal((960, 100), (other.Health, target.Health));
    }

    [Fact]
    public void ShotsOutliveTheShooterAndReachBuildings()
    {
        var (world, gun, enemy) = Setup(Slow);
        var target = world.AddBuilding(enemy, new BuildingType("Big", 4, 4), new(9, 5));
        world.Step(new[] { new AttackCommand(0, gun.Id, target.Id) });
        gun.Health = 0;
        world.Run(30);
        Assert.DoesNotContain(gun, world.Units);
        Assert.Equal(960, target.Health);
    }

    [Fact]
    public void ShotsInTheAirArePartOfTheState()
    {
        ulong Hash(int x)
        {
            var (world, gun, enemy) = Setup(Slow);
            var target = world.AddUnit(enemy, Runner, new(10, 7));
            world.Step(new[] { new AttackCommand(0, gun.Id, target.Id) });
            world.Projectiles[0].Position = (x, 5000);
            return world.StateHash();
        }
        Assert.Equal(Hash(3000), Hash(3000));
        Assert.NotEqual(Hash(3000), Hash(3001));
    }
}
