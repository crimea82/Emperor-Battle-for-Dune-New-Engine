using Xunit;

namespace Emperor.Sim.Tests;

public class MissionTests
{
    private static readonly BuildingType Post = new("Post", 2, 2, MaxHealth: 500);
    private static readonly MissionThing Tank = new("Tank", TestMaps.Tank with { BuildTicks = 50 }), House = new("Post", Building: Post);

    private static ScriptValue N(long n) => new ScriptValue.Number(n);
    private static ScriptValue V(int n) => new ScriptValue.Variable(n);
    private static ScriptValue Call(string name, params ScriptValue[] a) => new ScriptValue.Call(name, a);
    private static ScriptStep Do(string name, params ScriptValue[] a) => new ScriptStep.Do(Call(name, a));
    private static ScriptStep Set(int n, ScriptValue v) => new ScriptStep.Set(n, v);
    private static ScriptValue Is(ScriptValue a, string op, ScriptValue b) => new ScriptValue.Operation(op, a, b);
    private static ScriptStep If(ScriptValue c, params ScriptStep[] then) => new ScriptStep.If(c, then, []);
    private static ScriptStep At(int tick, params ScriptStep[] then) => If(Is(Call("ModelTick"), "==", N(tick)), then);
    private static readonly ScriptValue Me = Call("GetPlayerSide"), Foe = Call("GetEnemySide");
    private static ScriptValue TankOf => new ScriptValue.Thing(1);
    private static ScriptValue PostOf => new ScriptValue.Thing(2);
    private static ScriptValue Point(int n) => Call("GetScriptPoint", N(n));

    private static World Start(IReadOnlyList<ScriptStep> script, bool battle = false, IReadOnlyList<Reserves>? reserves = null, IReadOnlyList<MissionObject>? objects = null)
    {
        var world = new World(TestMaps.Parse(Enumerable.Repeat(new string('.', 40), 30).ToArray()));
        world.AddPlayer();
        world.AddPlayer();
        world.StartMission(new MissionSetup(script, new Dictionary<int, MissionThing> { [1] = Tank, [2] = House }, [new(5, 5), new(30, 20), new(5, 25)], [new(3, 3), new(35, 25)], [new(0, 15), new(39, 15)], battle, reserves ?? [], objects ?? []), 5);
        return world;
    }

    [Fact]
    public void AScriptBringsUnitsAndRemembersThem()
    {
        World world = Start([
            At(0, Set(0, Call("CreateSide")), Set(1, Call("NewObject", V(0), TankOf, Point(1))), Do("NewObject", Foe, PostOf, Point(2)), Do("SetSideColor", V(0), N(3))),
            If(Is(Call("ObjectValid", V(1)), "&&", Is(Call("ModelTick"), ">=", N(3))), Set(2, Is(V(2), "+", N(1)))),
            If(Is(V(2), "==", N(4)), Do("Message", N(77)), Do("MissionOutcome", N(1)), Do("EndGameWin")),
        ]);
        world.Step();
        Assert.Equal(4, world.Players.Count);
        Assert.Equal((3, new Cell(5, 5)), (world.Units.Single().Owner, world.Units.Single().Cell));
        Assert.Equal(1, world.Buildings.Single().Owner);
        Assert.Equal(3, world.Players[3].Colour);
        world.Run(5);
        Assert.Equal(MissionResult.Open, world.MissionResult);
        Assert.False(world.ReachedGoal);
        world.Step();
        Assert.Equal(77, world.Events.OfType<MissionMessage>().Single().Text);
        Assert.Equal((MissionResult.Won, true), (world.MissionResult, world.ReachedGoal));
    }

    [Fact]
    public void NoScriptTakesTheFogAway()
    {
        World world = Start([At(2, Do("RemoveMapShroud"), Do("CameraLookAtPoint", Point(2)))]);
        world.SetSight(world.Players[0], Sight.Fog);
        world.Run(5);
        Assert.True(world.IsVisible(0, new Cell(30, 20))); // where the camera is sent
        Assert.False(world.IsExplored(0, new Cell(5, 5)));
        world.Run(300);
        Assert.False(world.IsVisible(0, new Cell(30, 20)));
        Assert.True(world.IsExplored(0, new Cell(30, 20)));
    }

    [Fact]
    public void WithoutAGoalOfItsOwnThereIsNothingToMiss() => Assert.True(Start([]).ReachedGoal);

    [Fact]
    public void SidesFightOnlyWhomTheyAreToldTo()
    {
        ScriptStep[] both = [Set(0, Call("CreateSide")), Do("NewObject", Me, TankOf, Point(1)), Do("NewObjectOffsetOrientation", V(0), TankOf, Point(1), N(2), N(0), N(0))];
        World peace = Start([At(0, [.. both, Do("SideNeutralTo", V(0), Me), Do("SideNeutralTo", Me, V(0))])]);
        World war = Start([At(0, [.. both, Do("SideEnemyTo", V(0), Me), Do("SideEnemyTo", Me, V(0))])]);
        peace.Run(100);
        war.Run(100);
        Assert.All(peace.Units, u => Assert.Equal(u.Type.MaxHealth, u.Health));
        Assert.Contains(war.Units, u => u.Health < u.Type.MaxHealth);
        Assert.True(peace.AreAllies(0, 3));
        Assert.False(war.AreAllies(0, 3));
    }

    [Fact]
    public void AScriptLearnsWhoFellAndWhoAttacked()
    {
        World world = Start([
            At(0, Set(0, Call("NewObject", Foe, TankOf, Point(1))), Do("NewObjectOffsetOrientation", Me, TankOf, Point(1), N(2), N(0), N(0)), Do("NewObjectOffsetOrientation", Me, TankOf, Point(1), N(0), N(2), N(0))),
            If(Call("EventSideAttacksSide", Me, Foe), Set(1, N(1))),
            If(Is(Call("EventObjectDestroyed", V(0)), "&&", V(1)), Do("Message", N(9))),
        ]);
        var told = new List<int>();
        for (int i = 0; i < 1500; i++)
        {
            world.Step();
            told.AddRange(world.Events.OfType<MissionMessage>().Select(m => m.Text));
        }
        Assert.Equal([9], told);
    }

    [Fact]
    public void SidesGoWhereTheyAreSent()
    {
        World world = Start([At(0, Set(0, Call("CreateSide")), Do("NewObject", V(0), TankOf, Point(1)), Do("SideAIMove", V(0), Point(3))), If(Call("SideNearToPoint", V(0), Point(3)), Do("EndGameLose"))]);
        world.Run(1500);
        Assert.Equal(MissionResult.Lost, world.MissionResult);
        Unit tank = world.Units.Single();
        Assert.True(Math.Abs(tank.Cell.Y - 25) < 8);
    }

    [Fact]
    public void SidesSeeWithTheirOwnEyesAndLeaveHousesAlone()
    {
        World world = Start([
            At(0, Set(0, Call("CreateSide")), Do("SideEnemyTo", V(0), Foe), Do("NewObject", V(0), TankOf, Point(1)), Do("NewObjectOffsetOrientation", Foe, PostOf, Point(1), N(2), N(0), N(0)), Do("NewObject", Me, TankOf, Point(2))),
            Set(1, Call("SideVisibleToSide", Foe, V(0))),
            Set(2, Call("SideVisibleToSide", Me, V(0))),
            At(200, Do("TimerMessage", Is(V(1), "-", V(2))), Do("SideAIAggressiveTowards", V(0), Foe)),
        ]);
        world.Run(200);
        Assert.Equal(Post.MaxHealth, world.Buildings.Single().Health);
        world.Step();
        Assert.Equal(1, world.Events.OfType<MissionClock>().Single().Seconds);
        world.Run(200);
        Assert.True(world.Buildings.Count == 0 || world.Buildings[0].Health < Post.MaxHealth);
    }

    [Fact]
    public void WhatScriptsOrderTakesItsTime()
    {
        World world = Start([At(0, Do("BuildObject", Foe, TankOf)), If(Call("EventObjectConstructed", Foe, V(3)), Set(4, Is(V(4), "+", N(1)))), If(V(4), Do("TimerMessage", V(4)))]);
        world.Run(2);
        Assert.Empty(world.Units);
        world.Run(55);
        Assert.Single(world.Units);
        Assert.Equal(1, world.Events.OfType<MissionClock>().Single().Seconds);
    }

    [Fact]
    public void ABattleIsWonByDestroyingTheEnemyOnly()
    {
        World world = Start([At(0, Do("CreateSide"), Do("NewObject", N(4), PostOf, Point(3)), Do("NewObject", Me, TankOf, Point(1)))], battle: true);
        world.Run(2);
        Assert.Equal(MissionResult.Won, world.MissionResult); // the third side is still there
    }

    [Fact]
    public void ReservesComeAsOftenAsThereAreNeighbours()
    {
        World world = Start([At(0, Do("NewObject", Me, PostOf, Point(1)), Do("NewObject", Foe, PostOf, Point(2)))], battle: true, reserves: [new Reserves(0, [TestMaps.Tank], 100, 2)]);
        world.Run(150);
        Assert.Single(world.Units);
        world.Run(500);
        Assert.Equal(2, world.Units.Count);
    }

    [Fact]
    public void CratesAreForWhoeverComesFirst()
    {
        World world = Start([At(0, Do("NewObject", Me, TankOf, Point(1)))], objects: [new MissionObject(2, new Cell(9, 5), null, new Crate(0, new Cell(9, 5), 700, null)), new MissionObject(2, new Cell(9, 8), null, new Crate(0, new Cell(9, 8), 0, TestMaps.Tank))]);
        world.Step();
        long credits = world.Players[0].Credits;
        world.Step([new MoveCommand(0, world.Units[0].Id, new Cell(9, 5))]);
        world.Run(300);
        Assert.Equal(credits + 700, world.Players[0].Credits);
        Assert.Single(world.Crates);
        world.Step([new MoveCommand(0, world.Units[0].Id, new Cell(9, 8))]);
        world.Run(300);
        Assert.Empty(world.Crates);
        Assert.Equal(2, world.Units.Count(u => u.Owner == 0));
    }

    [Fact]
    public void TheSameMissionAlwaysGoesTheSameWay()
    {
        ScriptStep[] script = [At(0, Do("NewObject", Me, TankOf, Point(1)), Do("NewObject", Foe, TankOf, Point(2)), Do("SideAIAggressive", Foe)), If(Is(Call("Random", N(40)), "==", N(0)), Do("NewObject", Foe, TankOf, Point(3)))];
        World a = Start(script), b = Start(script);
        a.Run(400);
        b.Run(400);
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.NotEqual(a.StateHash(), Start(script).StateHash());
    }
}
