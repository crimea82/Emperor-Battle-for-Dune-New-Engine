using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class PromotionTests
{
    private static readonly Weapon Gun = new("Gun", 40, 4 * World.CellSize, 10);
    private static readonly UnitType Tank = new("Tank", MoveClass.Vehicle, 100, MaxHealth: 200, Weapon: Gun, Promotions: new Promotion[]
    {
        new(4, MaxHealth: 300, ExtraDamage: 50),
        new(8, SelfRepair: 1, Speed: 150),
        new(12, ExtraArmour: 50, ExtraDamage: 25, ExtraRange: 50),
    });

    private static UnitType Prey(int score, int health = 10) => new("Prey", MoveClass.Vehicle, 100, MaxHealth: health, Score: score);

    private static World Field()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 20), 8).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        return world;
    }

    /// <summary>One victim after the other in front of the gun.</summary>
    private static Unit After(World world, params int[] scores)
    {
        Unit tank = world.AddUnit(world.Players[0], Tank, new(2, 2));
        foreach (int score in scores)
        {
            Unit prey = world.AddUnit(world.Players[1], Prey(score), new(4, 2));
            for (int i = 0; i < 40 && world.Units.Contains(prey); i++) world.Step();
            Assert.DoesNotContain(prey, world.Units);
        }
        return tank;
    }

    [Fact]
    public void ScoresAddUpToLevels()
    {
        World world = Field();
        Unit tank = After(world, 3);
        Assert.Equal((3, 0), (tank.Experience, tank.Level));
        Assert.Same(Tank, tank.Type);
        Assert.DoesNotContain(world.Events, e => e is Promoted);
        Unit prey = world.AddUnit(world.Players[1], Prey(1), new(4, 2));
        while (world.Units.Contains(prey)) world.Step();
        Assert.Equal((4, 1), (tank.Experience, tank.Level));
        Assert.Same(tank, Assert.Single(world.Events.OfType<Promoted>()).Unit);
        Assert.Equal((300, 300, 60), (tank.Health, tank.Type.MaxHealth, tank.Type.Weapon!.Damage));
        Assert.Same(Tank, tank.BaseType);
    }

    [Fact]
    public void ABigKillCanSkipALevelAndNothingGetsWorse()
    {
        Unit tank = After(Field(), 100);
        Assert.Equal(3, tank.Level);
        // 25% more damage does not replace 50%.
        Assert.Equal((300, 150, 1, 50, 60, 6 * World.CellSize), (tank.Type.MaxHealth, tank.Type.Speed, tank.Type.SelfRepair, tank.Type.DamageTaken, tank.Type.Weapon!.Damage, tank.Type.Weapon.Range));
    }

    [Fact]
    public void ArmourHalvesTheDamage()
    {
        World world = Field();
        Unit tank = After(world, 12);
        Unit enemy = world.AddUnit(world.Players[1], new("Enemy", MoveClass.Vehicle, 100, MaxHealth: 10000, Weapon: Gun with { ReloadTicks = 1000 }), new(4, 2));
        int before = tank.Health;
        while (tank.Health == before) world.Step();
        Assert.Equal(before - 20, tank.Health);
    }

    [Fact]
    public void ShootingYourOwnEarnsNothing()
    {
        World world = Field();
        Unit tank = world.AddUnit(world.Players[0], Tank with { Weapon = Gun with { BlastRadius = 2 * World.CellSize } }, new(2, 2));
        Unit friend = world.AddUnit(world.Players[0], Prey(50), new(5, 3));
        Unit enemy = world.AddUnit(world.Players[1], Prey(1), new(5, 2));
        world.Run(20);
        Assert.DoesNotContain(friend, world.Units);
        Assert.DoesNotContain(enemy, world.Units);
        Assert.Equal(1, tank.Experience);
    }

    [Fact]
    public void BuildingsCountToo()
    {
        World world = Field();
        Unit tank = world.AddUnit(world.Players[0], Tank, new(2, 2));
        world.AddBuilding(world.Players[1], new BuildingType("Shed", 1, 1, MaxHealth: 30, Score: 4), new(5, 2));
        world.Run(20);
        Assert.Empty(world.Buildings);
        Assert.Equal(1, tank.Level);
    }

    [Fact]
    public void TheHashSeesExperience()
    {
        World a = Field(), b = Field();
        After(a, 1);
        After(b, 2);
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }
}
