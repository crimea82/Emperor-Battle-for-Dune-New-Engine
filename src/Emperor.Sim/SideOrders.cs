namespace Emperor.Sim;

/// <summary>How one player looks at another. It need not be mutual: whoever is hunted may not know it yet.</summary>
internal enum Relation : byte { ByTeam, Friend, Neutral, Enemy }

internal enum SideMode : byte { None, Hunt, Move, Attack, Guard, Leave, Enter, Wander, Raid }

/// <summary>What a script has told all units of a side to do, those included that join it later.</summary>
internal sealed class SideOrder
{
    public SideMode Mode { get; init; }
    public Cell? Goal { get; init; }
    /// <summary>Id of a unit or building; for hunting the number of a player, or -1 for any enemy.</summary>
    public int Target { get; init; }
    /// <summary>Does not stop for enemies on the way.</summary>
    public bool Ignores { get; set; }
    public bool IsDone { get; set; } = true;
    /// <summary>How often the units have been told.</summary>
    public int Rounds { get; set; }
}

/// <summary>Sides without a mind of their own that follow a mission's script.</summary>
public sealed partial class World
{
    private const int DirectInterval = 10; // ticks between orders to one side
    private const int DirectSearches = 8;  // paths per side and round; the others get theirs next time
    private const int MostRounds = 200;    // then whoever has not arrived never will
    private const int WanderRadius = 6;    // tiles; our own choice

    private const int MostSides = 64;
    private Relation[,]? relations; // [who looks, at whom]; null as long as only teams count
    private readonly SortedDictionary<int, SideOrder> orders = new();

    /// <summary>What a player thinks of another.</summary>
    private void Relate(int who, int whom, Relation relation)
    {
        if (Math.Max(who, whom) >= MostSides) throw new InvalidOperationException("Too many sides.");
        (relations ??= new Relation[MostSides, MostSides])[who, whom] = relation;
    }

    /// <summary>Whether a player sees what another one sees. Those who merely leave each other alone do not.</summary>
    private bool SharesSight(int owner, int player) => owner == player || (owner >= 0 && player >= 0 && (relations?[owner, player] ?? Relation.ByTeam) switch
    {
        Relation.ByTeam => players[owner].Team == players[player].Team,
        Relation.Friend => true,
        _ => false,
    });

    /// <summary>Whoever only follows the script leaves unarmed buildings alone until told to attack: the scripts count on it when enemies begin next to each other.</summary>
    private bool IsScripted(int player) => mission != null && player > 0 && !players[player].IsComputer;

    private void DirectSides()
    {
        foreach (var (player, order) in orders.ToList())
        {
            if ((Tick + player) % DirectInterval != 0 || order.Mode == SideMode.None) continue;
            // The person's units are told once and may then be told otherwise.
            if (player == 0 && order.Rounds > 0 && order.Mode != SideMode.Leave && order.Mode != SideMode.Enter)
            {
                order.IsDone = units.TrueForAll(u => u.Owner != 0 || u.Activity == Activity.Idle);
                continue;
            }
            order.Rounds++;
            Direct(player, order);
        }
    }

    private void Direct(int player, SideOrder order)
    {
        List<Unit> all = units.Where(u => u.Owner == player && !IsOutOfControl(u) && !IsAsleep(u) && !IsInside(u)).ToList();
        int searches = DirectSearches;
        bool busy = false;

        void Send(Unit u, Cell goal, int room)
        {
            busy = true;
            if (u.Activity == Activity.Moving && u.HasPath && u.Target is { } on && Apart(on, goal) <= room * room) return;
            if (searches-- <= 0) return;
            Cell? free = Placement.Around(goal, Math.Max(2, room)).Where(c => Map.Contains(c) && Map.CanPass(c, u.Type.MoveClass) && !IsOccupiedByOther(u, c) && !all.Exists(o => o != u && o.Target == c)).Cast<Cell?>().FirstOrDefault();
            if (free is not { } there || pathfinder.FindPath(u.PathStart, there, u.Type.MoveClass) is not { } path) return;
            u.AutoHarvest = false;
            Halt(u);
            SetCourse(u, Activity.Moving, there, path);
        }
        bool Fights(Unit u) // whoever meets an enemy on the way deals with him first
        {
            if (order.Ignores || u.Type.Weapon is not { } weapon) return false;
            if (u.Activity == Activity.Attacking) return true;
            if (NearestEnemyInRange(u, u.Position, weapon) is not { } enemy || u.NextCell != null && u.Type.MoveClass.Flies) return false;
            Halt(u);
            Engage(u, enemy, pursue: false);
            return true;
        }

        switch (order.Mode)
        {
            case SideMode.Hunt or SideMode.Raid:
                foreach (Unit u in all)
                {
                    if (order.Mode == SideMode.Raid && u.Type.Ammo > 0 && u.Ammo == 0)
                    {
                        busy = true;
                        Go(u, order.Goal ?? u.Cell);
                        continue;
                    }
                    if (u.Activity is not (Activity.Idle or Activity.Moving) || !u.Type.IsArmed) continue;
                    Entity? prey = null;
                    long best = long.MaxValue;
                    foreach (Entity e in units.Cast<Entity>().Concat(buildings))
                    {
                        if (order.Target >= 0 ? e.Owner != order.Target : AreAllies(e.Owner, player)) continue;
                        if (AreAllies(e.Owner, player) || e is Building { Type.IsWall: true } || !u.Type.CanAttack(e) || !Knows(player, e)) continue;
                        long distance = DistanceSquared(u.Position, e);
                        if (distance < best) (prey, best) = (e, distance);
                    }
                    if (prey == null) continue;
                    busy = true;
                    Halt(u);
                    u.AutoHarvest = false;
                    Engage(u, prey, pursue: true);
                }
                if (order.Mode == SideMode.Raid && all.Count == 0)
                {
                    orders[player] = new SideOrder();
                    return;
                }
                busy |= all.Exists(u => u.Activity == Activity.Attacking);
                break;
            case SideMode.Move when order.Goal is { } goal:
                int room = 3 + (int)Root(all.Count);
                foreach (Unit u in all)
                {
                    if (Apart(u.Cell, goal) <= room * room) continue;
                    if (Fights(u)) busy = true;
                    else if (order.Rounds < MostRounds) Send(u, goal, room);
                }
                break;
            case SideMode.Attack:
                if (FindEntity(order.Target) is not { } target) break;
                busy = true;
                foreach (Unit u in all)
                    if (u.AttackTarget != target.Id && u.Type.CanAttack(target) && !AreAllies(target.Owner, player) && Knows(player, target))
                    {
                        Halt(u);
                        Engage(u, target, pursue: true);
                    }
                break;
            case SideMode.Guard:
                if (FindEntity(order.Target) is not { } ward) break;
                foreach (Unit u in all)
                    if (u.Id != ward.Id && Apart(u.Cell, CellOf(ward)) > 25 && !Fights(u)) Send(u, CellOf(ward), 4);
                busy = false;
                break;
            case SideMode.Leave:
                foreach (Unit u in all)
                    if (EntranceNear(u.Cell) is { } gate) Go(u, gate);
                break;
            case SideMode.Enter:
                if (FindEntity(order.Target) is Building door)
                    foreach (Unit u in all) Go(u, CellOf(door), DistanceSquared(u.Position, door) <= 4L * CellSize * CellSize);
                break;
            case SideMode.Wander:
                foreach (Unit u in all)
                    if (u.Activity == Activity.Idle && Random(6) == 0)
                    {
                        Cell home = order.Goal ?? u.Cell;
                        var somewhere = new Cell(home.X + Random(2 * WanderRadius + 1) - WanderRadius, home.Y + Random(2 * WanderRadius + 1) - WanderRadius);
                        if (Map.Contains(somewhere) && Map.CanPass(somewhere, u.Type.MoveClass)) Send(u, somewhere, 0);
                    }
                busy = false;
                break;
        }
        order.IsDone = !busy;

        // To a place where it disappears.
        void Go(Unit u, Cell gate, bool? there = null)
        {
            busy = true;
            if (there ?? Apart(u.Cell, gate) <= 9) TakeAway(u);
            else Send(u, gate, 2);
        }
    }
}
