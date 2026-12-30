namespace Emperor.Sim;

/// <summary>What a unit gains at one level. A value of zero leaves things as they were; a later level replaces what an earlier one gave.</summary>
/// <param name="Score">Points it needs, see <see cref="Unit.Experience"/>.</param>
/// <param name="ExtraDamage">Percent more damage than an untried unit deals.</param>
/// <param name="ExtraArmour">Percent less damage than an untried unit takes.</param>
/// <param name="ExtraRange">Percent more range than an untried unit has.</param>
/// <param name="Hides">From now on it cannot be seen while it stands still.</param>
public sealed record Promotion(int Score, int MaxHealth = 0, int Speed = 0, int SelfRepair = 0, int ExtraDamage = 0, int ExtraArmour = 0, int ExtraRange = 0, bool Hides = false);

/// <summary>Promotions: whoever destroys enemies collects their score and rises in level.</summary>
public sealed partial class World
{
    private readonly List<(int Attacker, int Score)> kills = new(); // this tick's

    /// <summary>The score goes to whoever dealt the last blow; shooting your own side earns nothing.</summary>
    private void Credit(int attacker, Entity target)
    {
        if (AllUnits.FirstOrDefault(u => u.Id == attacker) is not { } unit || AreAllies(unit.Owner, target.Owner)) return;
        kills.Add((attacker, target is Unit u ? u.Type.Score + Inside(u).Sum(i => i.Type.Score) : ((Building)target).Type.Score));
    }

    /// <summary>After the dead are gone, so that nobody is promoted in the grave.</summary>
    private void Promote()
    {
        foreach (var (attacker, score) in kills)
        {
            if (AllUnits.FirstOrDefault(u => u.Id == attacker) is not { } unit) continue;
            unit.Experience += score;
            int level = unit.Level;
            while (unit.BaseType.Promotions is { } levels && level < levels.Count && unit.Experience >= levels[level].Score) level++;
            if (level == unit.Level) continue;
            int before = unit.Type.MaxHealth;
            unit.Level = level;
            unit.Type = TypeOf(unit, level);
            unit.Health += Math.Max(0, unit.Type.MaxHealth - before);
            events.Add(new Promoted(unit));
        }
        kills.Clear();
    }
}
