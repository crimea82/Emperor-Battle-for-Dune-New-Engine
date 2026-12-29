using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class MendingTests
{
    private static readonly UnitType Fixer = new("Fixer", MoveClass.Vehicle, 200, Repairs: true);

    private static (World World, Player Me, Player Enemy) Setup()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('#', 40), 12).ToArray()));
        return (world, world.AddPlayer(1000), world.AddPlayer(1000));
    }

    private static Unit Hurt(World world, Player owner, Cell at, UnitType? type = null)
    {
        Unit unit = world.AddUnit(owner, type ?? TestMaps.Tank, at);
        unit.Health = 60;
        return unit;
    }

    [Fact]
    public void RepairsWhatIsNearOnItsOwn()
    {
        var (world, me, enemy) = Setup();
        var tank = Hurt(world, me, new(12, 5));
        var far = Hurt(world, me, new(35, 5));
        var infantry = Hurt(world, me, new(6, 5), TestMaps.Infantry with { CanBeRepaired = false });
        var foreign = Hurt(world, enemy, new(4, 9), TestMaps.Harvester);
        var fixer = world.AddUnit(me, Fixer, new(4, 5));
        world.Run(150);
        Assert.Equal(tank.Id, fixer.Patient);
        Assert.InRange(tank.Health, 61, 299);
        world.Run(300);
        Assert.Equal((300, 60, 60, 60), (tank.Health, far.Health, infantry.Health, foreign.Health));
        Assert.Equal((Activity.Idle, 1000L), (fixer.Activity, me.Credits));
    }

    [Fact]
    public void TakesTwelveHealthEveryTenTicks()
    {
        var (world, me, _) = Setup();
        var tank = Hurt(world, me, new(5, 5));
        var fixer = world.AddUnit(me, Fixer, new(4, 5));
        world.Step(new[] { new MendCommand(0, fixer.Id, tank.Id) });
        int before = tank.Health;
        world.Run(100);
        Assert.Equal(before + 120, tank.Health);
    }

    [Fact]
    public void AnOrderReachesFarAndFollows()
    {
        var (world, me, _) = Setup();
        var tank = Hurt(world, me, new(20, 5));
        var fixer = world.AddUnit(me, Fixer, new(2, 5));
        world.Step(new Command[] { new MendCommand(0, fixer.Id, tank.Id), new MoveCommand(0, tank.Id, new(38, 5)) });
        world.Run(600);
        Assert.Equal(300, tank.Health);
        Assert.InRange(fixer.Cell.X, 34, 39);
    }

    [Fact]
    public void OtherOrdersAndImpossibleOnesAreRespected()
    {
        var (world, me, enemy) = Setup();
        var tank = Hurt(world, me, new(20, 5));
        var foreign = Hurt(world, enemy, new(4, 9), TestMaps.Harvester);
        var fixer = world.AddUnit(me, Fixer, new(2, 5));
        world.Step(new Command[] { new MendCommand(0, fixer.Id, foreign.Id) });
        Assert.Equal(0, fixer.Patient);
        world.Step(new Command[] { new MendCommand(0, tank.Id, fixer.Id) }); // tanks cannot
        Assert.Equal(Activity.Idle, tank.Activity);
        world.Step(new Command[] { new MendCommand(0, fixer.Id, tank.Id) });
        world.Run(10);
        world.Step(new Command[] { new MoveCommand(0, fixer.Id, new(2, 11)) });
        world.Run(300);
        Assert.Equal((new Cell(2, 11), 60), (fixer.Cell, tank.Health));
    }

    [Fact]
    public void GivesUpWhereItCannotGo()
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat("######XXXXX######", 5).ToArray()));
        var me = world.AddPlayer();
        var tank = Hurt(world, me, new(13, 2));
        var fixer = world.AddUnit(me, Fixer, new(2, 2));
        world.Step(new[] { new MendCommand(0, fixer.Id, tank.Id) });
        world.Run(20);
        Assert.Equal((Activity.Idle, 60), (fixer.Activity, tank.Health));
    }

    [Fact]
    public void TheComputerSendsItToTheWoundedOutsideTheFighting()
    {
        var (world, me, enemy) = Setup();
        var tank = Hurt(world, me, new(25, 5));
        var fixer = world.AddUnit(me, Fixer, new(2, 5));
        var gun = world.AddBuilding(enemy, new BuildingType("Gun", 1, 1, Weapon: TestMaps.Flak), new(30, 5));
        var ai = new ComputerPlayer(0, new ComputerSettings(FirstAttackTick: 100000));
        for (int i = 0; i < 100; i++) world.Step(ai.Think(world));
        Assert.Equal(0, fixer.Patient);
        gun.Health = 0;
        var other = Hurt(world, me, new(16, 8));
        for (int i = 0; i < 100; i++) world.Step(ai.Think(world));
        Assert.Equal(other.Id, fixer.Patient);
        Assert.Equal(60, tank.Health);
    }
}
