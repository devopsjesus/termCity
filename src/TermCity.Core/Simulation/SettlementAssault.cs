using System.Numerics;
using TermCity.Core.Util;

namespace TermCity.Core.Simulation;

public sealed record QueuedAssailant(int Id, SiegeEnemyKind Kind, int Tier, int AppearanceSeed, int Lane,
    double ReleaseSeconds, int CaveId = 0, Pos? Rally = null);

public sealed partial class SettlementState
{
    internal readonly List<QueuedAssailant> AssaultRoster = [];
    public IReadOnlyList<QueuedAssailant> QueuedAssailants => AssaultRoster.Skip(AssaultReleased).ToArray();
    public int QueuedEnemyCount => AssaultRoster.Count - AssaultReleased;
    public bool AssaultUnfinished => QueuedEnemyCount > 0 || EnemyList.Any(enemy => enemy.Health > 0 && !IsCaveScout(enemy.Id));
    public bool CaveExitBlocked { get; internal set; }
    internal int AssaultReleased;
    internal double AssaultSeconds;
    internal double RallySeconds;
    internal bool RallyCharged;
    internal double CaveWarningSeconds;
    internal double CaveRetrySeconds;

    internal void ClearAssault()
    {
        InteriorRaid = null;
        ClearHallSearch();
        ClearInteriorRoutes();
        AssaultRoster.Clear();
        AssaultReleased = 0;
        AssaultSeconds = 0;
        RallySeconds = 0;
        RallyCharged = false;
        CaveExitBlocked = false;
        CaveWarningSeconds = 0;
        CaveRetrySeconds = 0;
    }

    private void WarnCaveBlocked(CityGame game, SettlementCave? origin = null, string? reason = null)
    {
        CaveExitBlocked = true;
        CaveRetrySeconds = .5;
        if (CaveWarningSeconds > 0) return;
        CaveWarningSeconds = 20;
        game.Report(new CityEvent(game.Week, EventKind.Raid,
            reason ?? "The cave mouth or its dry approach is blocked. The assault is waiting there; scouts report no other exit.",
            (origin ?? Cave) is { } cave ? [game.Map.Index(cave.Mouth.X, cave.Mouth.Y)] : [], Bad: true));
    }

    private List<QueuedAssailant> PlanCaveAssault(CityGame game, SettlementCave cave)
    {
        int tier = 1 + (game.HighestPopulation >= 250 ? 1 : 0) + (game.HighestPopulation >= 500 ? 1 : 0) +
            (game.HighestPopulation >= 1_000 ? 1 : 0) + (game.HighestPopulation >= 2_500 ? 1 : 0);
        int wave = WaveNumber + 1;
        int count = Math.Min(MaximumEnemySwarm - EnemyList.Count(enemy => IsCaveScout(enemy.Id)),
            20 + wave * 4 + (tier - 1) * 8);
        int orcs = game.MeetsSiegeGate(game.Config.CaveScouting ? 100 : 250)
            ? Math.Min(8, 3 + WaveNumber / 4) : 0;
        bool trolls = game.HighestPopulation >= 1_000 &&
            (TrollsIntroduced || PlannedTrollWave > 0 && wave >= PlannedTrollWave);
        var kinds = new List<SiegeEnemyKind>();
        kinds.AddRange(Enumerable.Repeat(SiegeEnemyKind.Orc, orcs));
        kinds.AddRange(Enumerable.Repeat(game.Config.CaveScouting ? SiegeEnemyKind.ArmoredGoblin : SiegeEnemyKind.Goblin,
            count - orcs - (trolls ? 3 : 0)));
        if (trolls) kinds.AddRange([SiegeEnemyKind.StoneTroll, SiegeEnemyKind.MudTroll, SiegeEnemyKind.TreeTroll]);
        var roster = new List<QueuedAssailant>(count);
        int groups = (count + 5) / 6;
        for (int i = 0; i < count; i++)
        {
            var kind = kinds[i];
            int seed = SiegeEnemies.Get(kind).IsTroll ? (int)(((long)wave * 193 + (int)kind * 97) % 1_000_000) : 0;
            roster.Add(new(NextEnemyId + i, kind, tier, seed, i % 6, i / 6 * 16d / (groups - 1), cave.Id));
        }
        return roster;
    }

    private bool CaveAssaultRoutesReady(CityGame game, SettlementCave cave, List<QueuedAssailant> roster, out bool pending)
    {
        pending = false;
        if (game.Config.CaveScouting)
            RetainCaveNavigation(roster.Select(member => SiegeEnemies.Get(member.Kind).CollisionRadius(member.Tier) *
                (SiegeEnemies.Get(member.Kind).IsTroll ? 1 + member.AppearanceSeed % 301 / 800d : 1))
                .Concat(EnemyList.Select(enemy => enemy.CollisionRadius)));
        foreach (var member in roster.DistinctBy(member => (member.Kind, member.AppearanceSeed, member.Lane)))
        {
            double radius = SiegeEnemies.Get(member.Kind).CollisionRadius(member.Tier) *
                (SiegeEnemies.Get(member.Kind).IsTroll ? 1 + member.AppearanceSeed % 301 / 800d : 1);
            if (CaveRoute(game, cave.Lane(member.Lane), radius) is not null) continue;
            pending = game.Config.CaveScouting && CaveRoutePending(game, radius);
            return false;
        }
        return true;
    }

    private bool CaveFirstGroupClear(CityGame game, SettlementCave cave, List<QueuedAssailant> roster)
    {
        foreach (var member in roster.Take(6))
        {
            double radius = SiegeEnemies.Get(member.Kind).CollisionRadius(member.Tier) *
                (SiegeEnemies.Get(member.Kind).IsTroll ? 1 + member.AppearanceSeed % 301 / 800d : 1);
            var cell = cave.Lane(member.Lane);
            if (!EnemySpawnClear(game, cell.X + .5, cell.Y + .5, radius) ||
                EnemyList.Any(enemy => enemy.Health > 0 &&
                    Math.Pow(enemy.X - cell.X - .5, 2) + Math.Pow(enemy.Y - cell.Y - .5, 2) <
                    Math.Pow(enemy.CollisionRadius + radius, 2))) return false;
        }
        return true;
    }

    private bool QueueCaveAssault(CityGame game)
    {
        if (Cave is not { } cave || AssaultUnfinished) return false;
        if (CaveExitBlocked && CaveRetrySeconds > 1e-8) return false;
        var roster = PlanCaveAssault(game, cave);
        if (!CaveAssaultRoutesReady(game, cave, roster, out bool pending))
        {
            if (!pending) WarnCaveBlocked(game);
            return false;
        }
        int tier = roster[0].Tier, wave = WaveNumber + 1, count = roster.Count;
        int orcs = roster.Count(member => member.Kind == SiegeEnemyKind.Orc);
        bool trolls = roster.Any(member => SiegeEnemies.Get(member.Kind).IsTroll);
        ClearAssault();
        AssaultRoster.AddRange(roster);
        NextEnemyId += count;
        WaveNumber = wave;
        if (orcs > 0)
        {
            if (!OrcsIntroduced)
            {
                var route = CaveRoute(game, cave.Lane(0), SiegeEnemies.Orc.CollisionRadius(tier))!;
                FirstAssaultSide = PlannedOrcSide ?? SideOf(route[^1]);
                FirstAssaultLastOrcId = roster.Where(member => member.Kind == SiegeEnemyKind.Orc).Max(member => member.Id);
            }
            OrcsIntroduced = true;
            PlannedOrcSide = null;
        }
        if (trolls) TrollsIntroduced = true;
        ClearRepairCrew();
        NextWaveSeconds = NextWaveIntervalSeconds;
        Revision++;
        game.Report(new CityEvent(game.Week, EventKind.Raid,
            game.Config.CaveScouting
                ? $"Siege wave {wave}: {count} attackers are rushing the walls as they emerge from the cave."
                : $"Siege wave {wave}: {count} attackers are emerging from the known cave in groups over 16 seconds.",
            [game.Map.Index(cave.Mouth.X, cave.Mouth.Y)], Bad: true));
        game.BeginSiegeWave();
        ReleaseCaveGroup(game);
        return true;
    }

    private void AdvanceCaveAssault(CityGame game)
    {
        CaveWarningSeconds = Math.Max(0, CaveWarningSeconds - StepSeconds);
        CaveRetrySeconds = Math.Max(0, CaveRetrySeconds - StepSeconds);
        if (QueuedEnemyCount > 0)
        {
            AssaultSeconds = Math.Min(16, AssaultSeconds + StepSeconds);
            ReleaseCaveGroup(game);
        }
        else AdvanceCaveRally(game);
    }

    private void ReleaseCaveGroup(CityGame game)
    {
        if (Cave is not { } || QueuedEnemyCount <= 0) return;
        if (CaveExitBlocked && CaveRetrySeconds > 1e-8) return;
        double due = AssaultRoster[AssaultReleased].ReleaseSeconds;
        if (due > AssaultSeconds + 1e-8) return;
        var group = AssaultRoster.Skip(AssaultReleased).TakeWhile(member => member.ReleaseSeconds == due).ToArray();
        var prepared = new List<SiegeEnemy>(group.Length);
        foreach (var member in group)
        {
            var cave = member.CaveId > 0
                ? game.Map.Caves.Single(site => site.Id == member.CaveId) : Cave!;
            var cell = cave.Lane(member.Lane);
            double health = SiegeEnemies.Get(member.Kind).MaxHealth(member.Tier, WaveNumber);
            var enemy = new SiegeEnemy
            {
                Id = member.Id, Kind = member.Kind, Tier = member.Tier, AppearanceSeed = member.AppearanceSeed,
                X = cell.X + .5, Y = cell.Y + .5, PreviousX = cell.X + .5, PreviousY = cell.Y + .5,
                Health = health, MaxHealth = health, MotionInitialized = true,
            };
            var route = member.Rally is { } rally
                ? RallyRoute(RallyPaths(game, cell, enemy.CollisionRadius, rally), rally)
                : CaveRoute(game, cell, enemy.CollisionRadius);
            if (route is null || !EnemySpawnClear(game, enemy.X, enemy.Y, enemy.CollisionRadius) ||
                EnemyList.Concat(prepared).Any(other => other.Health > 0 &&
                    Vector2.Distance(new((float)other.X, (float)other.Y), new((float)enemy.X, (float)enemy.Y)) <
                        other.CollisionRadius + enemy.CollisionRadius))
            {
                WarnCaveBlocked(game);
                return;
            }
            enemy.Route = route;
            prepared.Add(enemy);
        }
        EnemyList.AddRange(prepared);
        for (int i = 0; i < prepared.Count; i++)
            if (group[i].CaveId > 0) EnemyCaveOrigins[prepared[i].Id] = group[i].CaveId;
        AssaultReleased += prepared.Count;
        CaveExitBlocked = false;
    }
}
