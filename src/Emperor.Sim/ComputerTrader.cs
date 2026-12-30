namespace Emperor.Sim;

public sealed partial class ComputerPlayer
{
    private const int TradeReserve = 1000;  // credits left over after a purchase
    private const int RichReserve = 3000;   // the same, for buying an army
    private const int GoodPrice = 100;      // percent; no tanks above this, as the factory makes them too

    /// <summary>
    /// Replaces lost carryalls and, when short of them, harvesters. With plenty of money it also buys tanks, but only at a good price.
    /// </summary>
    private void DoBusiness(World world, List<Entity> enemies, List<Command> orders, long setAside)
    {
        if (!settings.Trades || world.Buildings.FirstOrDefault(b => b.Owner == player && b.Type.Sells != null && b.SellingLeft == 0) is not { } starport) return;
        if (world.TradeOf(player) is not { Phase: FrigatePhase.None } trade) return;
        long credits = world.Players[player].Credits - setAside;
        var own = world.AllUnits.Where(u => u.Home == player).ToList();
        int harvesters = own.Count(u => u.Type.IsHarvester);
        int Ordered(Func<UnitType, bool> match) => trade.Basket.Count(i => match(trade.Goods[i.Item]));
        int Offer(Func<UnitType, bool> match, long reserve)
        {
            int best = -1;
            for (int i = 0; i < trade.Goods.Count; i++)
                if (match(trade.Goods[i]) && world.CanBuy(starport, i) && credits >= trade.PriceOf(i) + reserve &&
                    (best < 0 || trade.Goods[i].Cost > trade.Goods[best].Cost)) best = i;
            return best;
        }
        int item = -1;
        bool spice = world.Map.TotalSpice() > 0;
        if (spice && harvesters + Ordered(t => t.IsHarvester) < settings.Harvesters) item = Offer(t => t.IsHarvester, 0);
        if (item < 0 && spice && own.Count(u => u.Type.Carries == Carries.Harvesters) + Ordered(t => t.Carries == Carries.Harvesters) < harvesters) item = Offer(t => t.Carries == Carries.Harvesters, TradeReserve);
        if (item < 0)
            for (int i = 0; i < trade.Goods.Count; i++)
                if (trade.Goods[i] is { IsFighter: true, MoveClass.Flies: false } && trade.Percent[i] <= GoodPrice && world.CanBuy(starport, i) && credits >= trade.PriceOf(i) + RichReserve &&
                    (item < 0 || (trade.Percent[i], -trade.Goods[i].Cost).CompareTo((trade.Percent[item], -trade.Goods[item].Cost)) < 0)) item = i;
        // One a turn: the next turn sees what is left.
        if (item >= 0) orders.Add(new BuyCommand(player, starport.Id, item));
        else if (trade.Basket.Count > 0) orders.Add(new SendFrigateCommand(player, starport.Id));
    }
}
