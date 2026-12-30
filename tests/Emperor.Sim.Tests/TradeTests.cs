using Emperor.Game;
using Emperor.Sim;

namespace Emperor.Sim.Tests;

public class TradeTests
{
    private static readonly UnitType Car = new("Car", MoveClass.Vehicle, 200, Cost: 100), Dear = new("Dear", MoveClass.Vehicle, 200, Cost: 900, TechLevel: 6);
    private static readonly UnitType Lifter = new("Lifter", MoveClass.Air, 300, Cost: 200, Carries: Carries.Harvesters);
    private static readonly BuildingType Port = new("Port", 3, 2, Exit: new(1, 2), Sells: new[] { Car, Dear, Lifter }, CanBeCaptured: true);
    private static readonly MarketRules Fixed = new(MaxOrder: 3, FrigateTicks: 200, PatienceTicks: 100);

    private static (World, Building) Field(MarketRules rules, int techLevel = World.MaxTechLevel)
    {
        var world = new World(TestMaps.Parse(0, Enumerable.Repeat(new string('#', 20), 12).ToArray())) { Market = rules };
        world.AddPlayer(1000, techLevel: techLevel);
        world.AddPlayer(1000);
        return (world, world.AddBuilding(world.Players[0], Port, new(8, 3)));
    }

    [Fact]
    public void AFrigateBringsWhatWasOrdered()
    {
        var (world, port) = Field(Fixed);
        world.Step(new Command[] { new RallyCommand(0, port.Id, new(3, 9)), new BuyCommand(0, port.Id, 0), new BuyCommand(0, port.Id, 0), new BuyCommand(0, port.Id, 2), new BuyCommand(0, port.Id, 0) });
        Trade trade = world.TradeOf(0)!;
        Assert.Equal((3, 600L, 1), (trade.Basket.Count, world.Players[0].Credits, trade.Stock[0])); // the fourth does not fit
        world.Step(new[] { new SendFrigateCommand(0, port.Id) });
        world.Run(150);
        world.Step(new[] { new BuyCommand(0, port.Id, 0) }); // too late
        Assert.Empty(world.Units);
        world.Run(100);
        Assert.Equal(new[] { "Car", "Car", "Lifter" }, world.Units.Select(u => u.Type.Name).Order());
        world.Run(150);
        Assert.Equal((FrigatePhase.None, 0, 600L), (trade.Phase, trade.Basket.Count, world.Players[0].Credits));
        Assert.Contains(world.Units, u => u.Cell == new Cell(3, 9));
    }

    [Fact]
    public void WhatIsPutBackIsRefunded()
    {
        var (world, port) = Field(Fixed);
        world.Step(new Command[] { new BuyCommand(0, port.Id, 0), new BuyCommand(0, port.Id, 1), new BuyCommand(0, port.Id, 1), new PutBackCommand(0, port.Id, 1), new PutBackCommand(0, port.Id, 1) });
        Trade trade = world.TradeOf(0)!;
        Assert.Equal((900L, 3, 0), (world.Players[0].Credits, trade.Stock[1], Assert.Single(trade.Basket).Item)); // no money for two
    }

    [Fact]
    public void TheTechLevelCounts()
    {
        var (world, port) = Field(Fixed, techLevel: 5);
        Assert.False(world.CanBuy(port, 1));
        Assert.True(world.CanBuy(port, 0));
    }

    [Fact]
    public void WithoutAStarportTheMoneyComesBack()
    {
        var (world, port) = Field(Fixed);
        world.Step(new Command[] { new BuyCommand(0, port.Id, 0), new SendFrigateCommand(0, port.Id), new SellCommand(0, port.Id) });
        world.Run(250);
        long refund = world.Players[0].Credits;
        Assert.Equal(FrigatePhase.Ordered, world.TradeOf(0)!.Phase);
        world.Run(80);
        Assert.Equal((refund + 100, FrigatePhase.None), (world.Players[0].Credits, world.TradeOf(0)!.Phase));
        Assert.Empty(world.Units);
    }

    [Fact]
    public void AnotherStarportWillDo()
    {
        var (world, port) = Field(Fixed);
        world.AddBuilding(world.Players[0], Port, new(2, 3));
        world.Step(new Command[] { new BuyCommand(0, port.Id, 0), new SendFrigateCommand(0, port.Id), new SellCommand(0, port.Id) });
        world.Run(260);
        Assert.InRange(Assert.Single(world.Units).Cell.X, 1, 5);
    }

    [Fact]
    public void PricesAndStocksChange()
    {
        var (world, port) = Field(new MarketRules(100, 40, 50, 90, FrigateTicks: 200));
        Trade trade = world.TradeOf(0)!;
        var seen = new HashSet<int>();
        for (int i = 0; i < 20; i++)
        {
            world.Run(100);
            seen.UnionWith(trade.Percent);
        }
        Assert.All(seen, p => Assert.InRange(p, 60, 140));
        Assert.True(seen.Count > 10);
        Assert.All(trade.Stock, s => Assert.InRange(s, 5, 9));
        int before = trade.PriceOf(0);
        Assert.Equal(Car.Cost * trade.Percent[0] / 100, before);
        Assert.NotNull(port);
    }

    [Fact]
    public void WhoeverCapturesOneCanTradeToo()
    {
        var (world, port) = Field(Fixed);
        Unit engineer = world.AddUnit(world.Players[1], new("Engineer", MoveClass.Infantry, 200, Captures: true), new(9, 8));
        world.Step(new[] { new AttackCommand(1, engineer.Id, port.Id) });
        world.Run(60);
        world.Step(new[] { new BuyCommand(1, port.Id, 0) });
        Assert.Single(world.TradeOf(1)!.Basket);
    }

    [Fact]
    public void TheComputerReplacesLostCarryalls()
    {
        var world = new World(TestMaps.Parse(100, Enumerable.Repeat(new string('#', 19) + "*", 12).ToArray())) { Market = Fixed };
        world.AddPlayer(3000);
        world.AddPlayer();
        world.AddBuilding(world.Players[0], Port, new(8, 3));
        world.AddUnit(world.Players[0], TestMaps.Harvester, new(2, 2));
        world.AddUnit(world.Players[0], TestMaps.Harvester, new(4, 2));
        world.AddUnit(world.Players[0], Lifter, new(4, 4));
        var ai = new ComputerPlayer(0);
        for (int i = 0; i < 400; i++) world.Step(ai.Think(world));
        Assert.Equal(2, world.Units.Count(u => u.Type.Carries == Carries.Harvesters));
    }
}
