using TermCity.Core.Util;

namespace TermCity.Core.Simulation;

public sealed partial class SettlementState
{
    private const int RallySearchRadius = 54;
    internal const double MaximumRallyWaitSeconds = 35;
    public bool CaveRaidRallying => !RallyCharged && AssaultRoster.Count > 0 && AssaultRoster[0].Rally.HasValue;

    private Dictionary<Pos, Pos> RallyPaths(CityGame game, Pos start, double radius, Pos target)
    {
        var links = new Dictionary<Pos, Pos> { [start] = start };
        var queue = new Queue<Pos>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var cell) && !links.ContainsKey(target))
            foreach (var next in Neighbors(cell))
                if (Math.Abs(next.X - start.X) + Math.Abs(next.Y - start.Y) <= RallySearchRadius &&
                    !links.ContainsKey(next) && CaveEdgeClear(game, cell, next, radius))
                {
                    links.Add(next, cell);
                    queue.Enqueue(next);
                }
        return links;
    }

    private static List<Pos>? RallyRoute(Dictionary<Pos, Pos> links, Pos target)
    {
        if (!links.ContainsKey(target)) return null;
        var route = new List<Pos> { target };
        while (links[target] != target)
        {
            target = links[target];
            route.Add(target);
        }
        route.Reverse();
        return route;
    }

    // Only legacy saves can have an assault roster with rally destinations.
    private QueuedAssailant? RallyMember(SiegeEnemy enemy) => RallyMember(enemy.Id);

    internal QueuedAssailant? RallyMember(int enemyId)
    {
        if (AssaultRoster.Count == 0) return null;
        int i = enemyId - AssaultRoster[0].Id;
        return i >= 0 && i < AssaultReleased && AssaultRoster[i].Rally.HasValue ? AssaultRoster[i] : null;
    }

    private static bool AtRally(SiegeEnemy enemy, Pos spot) =>
        Math.Abs(enemy.X - spot.X - .5) + Math.Abs(enemy.Y - spot.Y - .5) < 1e-8;

    private void AdvanceCaveRally(CityGame game)
    {
        if (!CaveRaidRallying) return;
        var members = EnemyList.Where(enemy => enemy.Health > 0 && RallyMember(enemy) is not null).ToArray();
        RallySeconds = Math.Min(MaximumRallyWaitSeconds, RallySeconds + StepSeconds);
        if (RallySeconds < MaximumRallyWaitSeconds && members.Any(enemy =>
            !enemy.PursuingHero && !IsDefenderEngaged(enemy) && !AtRally(enemy, RallyMember(enemy)!.Rally!.Value))) return;
        RallyCharged = true;
        foreach (var enemy in members)
            RerouteCaveRaider(game, enemy);
        game.Report(new CityEvent(game.Week, EventKind.Raid, $"Siege wave {WaveNumber} is charging the bailey.",
            Cave is { } cave ? [game.Map.Index(cave.Mouth.X, cave.Mouth.Y)] : [], Bad: true));
    }

    private static double SiegeApproachSpeed(CityGame game, SiegeEnemy enemy, bool rallying)
    {
        double speed = enemy.Definition.MovementSpeed(enemy.Tier);
        return game.Config.CaveScouting ? speed * (rallying ? 1.6 : 2.5) : speed;
    }
}
