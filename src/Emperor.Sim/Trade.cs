namespace Emperor.Sim;

/// <summary>What starports deal in. All zero: prices and stocks stay as they are.</summary>
/// <param name="PriceInterval">Ticks between changes of the prices.</param>
/// <param name="PricePercent">How far they stray from the normal ones, either way.</param>
/// <param name="StockInterval">Ticks after which one more of each kind may come in.</param>
/// <param name="StockChance">Percent chance for that.</param>
/// <param name="FrigateTicks">From the order until the frigate lands.</param>
/// <param name="PatienceTicks">How long it looks for a starport if there is none any more.</param>
public sealed record MarketRules(int PriceInterval = 0, int PricePercent = 0, int StockInterval = 0, int StockChance = 0, int MaxOrder = 6, int FrigateTicks = 2500, int PatienceTicks = 1000);

public enum FrigatePhase : byte { None, Ordered, Unloading, Leaving }

/// <summary>A player's dealings with the merchants: one order at a time, whichever starport it came from.</summary>
public sealed class Trade
{
    public required IReadOnlyList<UnitType> Goods { get; init; }
    /// <summary>Per kind of goods: percent of the normal price, and how many there are.</summary>
    public IReadOnlyList<int> Percent => Percents;
    public IReadOnlyList<int> Stock => Stocks;
    internal int[] Percents { get; init; } = [];
    internal int[] Stocks { get; init; } = [];
    /// <summary>What has been picked or ordered, already paid for.</summary>
    public IReadOnlyList<(int Item, int Paid)> Basket => Items;
    internal List<(int Item, int Paid)> Items { get; } = new();
    public FrigatePhase Phase { get; internal set; }
    /// <summary>Ticks until the next phase, or the next unit.</summary>
    public int TicksLeft { get; internal set; }
    /// <summary>Id of the starport where the frigate stands.</summary>
    public int Starport { get; internal set; }

    public int PriceOf(int item) => (int)((long)Goods[item].Cost * Percents[item] / 100);
}

/// <summary>A frigate has landed, or has given up because there was nowhere to land.</summary>
public sealed record FrigateCame(int Player, bool Landed) : SimEvent;

public sealed partial class World
{
    public const int FrigateLandingTicks = 75; // the last of those until it is there, and as many to leave; for drawing
    private const int UnloadInterval = 15;     // between two units; our own choice, like the two below
    private const int FirstStock = 3;
    private const int MaxStock = 9;

    public MarketRules Market { get; init; } = new();
    private readonly SortedDictionary<int, Trade> trades = new();

    /// <summary>Null for somebody who never had a starport.</summary>
    public Trade? TradeOf(int player) => trades.GetValueOrDefault(player);

    private static bool IsOpen(Building b, int player) => b.Owner == player && b.Type.Sells != null && b.SellingLeft == 0;

    /// <summary>Why this cannot be put into the basket now.</summary>
    public bool CanBuy(Building starport, int item) => IsOpen(starport, starport.Owner) && TradeOf(starport.Owner) is { Phase: FrigatePhase.None } trade &&
        item >= 0 && item < trade.Goods.Count && trade.Stocks[item] > 0 && trade.Items.Count < Market.MaxOrder && trade.Goods[item].TechLevel <= players[starport.Owner].TechLevel &&
        players[starport.Owner].Credits >= trade.PriceOf(item);

    private void Apply(TradeCommand command, Building starport)
    {
        if (starport.Type.Sells == null || TradeOf(command.Player) is not { Phase: FrigatePhase.None } trade) return;
        Player player = players[command.Player];
        switch (command)
        {
            case BuyCommand buy when CanBuy(starport, buy.Item):
                int price = trade.PriceOf(buy.Item);
                player.Credits -= price;
                trade.Stocks[buy.Item]--;
                trade.Items.Add((buy.Item, price));
                break;
            case PutBackCommand back when trade.Items.FindLastIndex(i => i.Item == back.Item) is >= 0 and var index:
                player.Credits += trade.Items[index].Paid;
                trade.Stocks[back.Item]++;
                trade.Items.RemoveAt(index);
                break;
            case SendFrigateCommand when trade.Items.Count > 0:
                trade.Phase = FrigatePhase.Ordered;
                trade.TicksLeft = Market.FrigateTicks;
                break;
        }
    }

    /// <summary>The first starport opens the market. What is known about it survives the starport.</summary>
    private void OpenMarket(Building building)
    {
        if (building.Type.Sells is not { } goods || trades.ContainsKey(building.Owner)) return;
        var trade = trades[building.Owner] = new Trade { Goods = goods, Percents = new int[goods.Count], Stocks = new int[goods.Count] };
        for (int i = 0; i < goods.Count; i++) (trade.Percents[i], trade.Stocks[i]) = (NewPrice(), FirstStock);
    }

    private int NewPrice() => Market.PricePercent == 0 ? 100 : 100 - Market.PricePercent + Random(2 * Market.PricePercent + 1);

    private void Deal()
    {
        foreach (var (player, trade) in trades)
        {
            if (Market.PriceInterval > 0 && Tick % Market.PriceInterval == 0)
                for (int i = 0; i < trade.Goods.Count; i++) trade.Percents[i] = NewPrice();
            if (Market.StockInterval > 0 && Tick % Market.StockInterval == 0)
                for (int i = 0; i < trade.Goods.Count; i++)
                    if (Random(100) < Market.StockChance) trade.Stocks[i] = Math.Min(MaxStock, trade.Stocks[i] + 1);
            if (trade.Phase == FrigatePhase.None)
            {
                // Nobody can change his mind without a starport, so he gets it all back.
                if (trade.Items.Count > 0 && !buildings.Exists(b => IsOpen(b, player))) Refund(player, trade);
                continue;
            }
            trade.TicksLeft--;
            Building? starport = buildings.Find(b => b.Id == trade.Starport && IsOpen(b, player)) ?? buildings.Find(b => IsOpen(b, player));
            switch (trade.Phase)
            {
                case FrigatePhase.Ordered when trade.TicksLeft <= 0 && starport != null:
                    trade.Phase = FrigatePhase.Unloading;
                    trade.TicksLeft = UnloadInterval;
                    trade.Starport = starport.Id;
                    events.Add(new FrigateCame(player, true));
                    break;
                case FrigatePhase.Unloading when starport == null || starport.Id != trade.Starport: // it was destroyed under the frigate, or taken
                    trade.Phase = FrigatePhase.Ordered;
                    trade.TicksLeft = FrigateLandingTicks;
                    break;
                case FrigatePhase.Ordered when trade.TicksLeft <= -Market.PatienceTicks:
                    Refund(player, trade);
                    trade.Phase = FrigatePhase.None;
                    events.Add(new FrigateCame(player, false));
                    break;
                case FrigatePhase.Unloading when trade.Items.Count == 0:
                    trade.Phase = FrigatePhase.Leaving;
                    trade.TicksLeft = FrigateLandingTicks;
                    break;
                case FrigatePhase.Unloading when trade.TicksLeft <= 0:
                    if (TryDeliver(starport!, trade.Goods[trade.Items[0].Item], alone: true)) trade.Items.RemoveAt(0);
                    trade.TicksLeft = UnloadInterval;
                    break;
                case FrigatePhase.Leaving when trade.TicksLeft <= 0:
                    trade.Phase = FrigatePhase.None;
                    trade.TicksLeft = trade.Starport = 0;
                    break;
            }
        }
    }

    private void Refund(int player, Trade trade)
    {
        players[player].Credits += trade.Items.Sum(i => (long)i.Paid);
        foreach (var (item, _) in trade.Items) trade.Stocks[item]++;
        trade.Items.Clear();
    }
}
