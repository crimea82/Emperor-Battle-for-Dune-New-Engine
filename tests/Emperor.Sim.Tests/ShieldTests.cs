using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class ShieldTests
{
    // One hit of 40 every 20 ticks against light armour.
    private static readonly Weapon Gun = new("Gun", 40, 5 * World.CellSize, 20, true, false, new Dictionary<string, int> { ["Light"] = 100 });
    private static readonly UnitType Gunner = new("Gunner", MoveClass.Vehicle, 100, MaxHealth: 1000, Weapon: Gun);

    private static (World World, Unit Prey) Duel(UnitType type)
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 20), 5).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        Unit gunner = world.AddUnit(world.Players[0], Gunner, new(2, 2));
        Unit prey = world.AddUnit(world.Players[1], type, new(5, 2));
        world.Step(new[] { new AttackCommand(0, gunner.Id, prey.Id) });
        return (world, prey);
    }

    private static UnitType Target(int shield, int shieldRepair = 0, int selfRepair = 0) =>
        new("Target", MoveClass.Vehicle, 100, MaxHealth: 100, Armour: "Light", MaxShield: shield, ShieldRepair: shieldRepair, SelfRepair: selfRepair);

    [Fact]
    public void ShieldTakesTheDamageFirst()
    {
        var (world, prey) = Duel(Target(60));
        Assert.Equal((20, 100), (prey.Shield, prey.Health));
        Assert.Equal(40, Assert.Single(world.Events.OfType<ShieldHit>()).Absorbed);
        world.Run(20); // the shield takes 20 of the second hit
        Assert.Equal((0, 80), (prey.Shield, prey.Health));
        world.Run(20);
        Assert.Equal((0, 40), (prey.Shield, prey.Health));
        Assert.DoesNotContain(world.Events, e => e is ShieldHit);
        world.Run(20);
        Assert.DoesNotContain(prey, world.Units);
    }

    [Fact]
    public void ShieldAndHealthComeBackUpToTheirLimits()
    {
        var (world, prey) = Duel(Target(20, shieldRepair: 1, selfRepair: 1));
        Assert.Equal((0, 80), (prey.Shield, prey.Health));
        world.Run(10);
        Assert.Equal((10, 90), (prey.Shield, prey.Health));
        world.Step(new Command[] { new MoveCommand(1, prey.Id, new(19, 2)), new StopCommand(0, world.Units[0].Id) }); // out of range before long
        world.Run(300);
        Assert.Equal((20, 100), (prey.Shield, prey.Health));
    }

    [Fact]
    public void OthersDoNotHeal()
    {
        var (world, prey) = Duel(Target(0));
        world.Run(10);
        Assert.Equal((0, 60), (prey.Shield, prey.Health));
    }

    [Fact]
    public void TheHashSeesShields()
    {
        var (a, _) = Duel(Target(200));
        var (b, _) = Duel(Target(300));
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }
}
