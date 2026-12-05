using System.Numerics;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed record BreachRaid(int WallId, Pos Exit, Pos? Target = null, double Elapsed = 0,
    double LootSeconds = 0, bool Withdrawing = false);

public sealed partial class SettlementState
{
    internal BreachRaid? InteriorRaid;
    private readonly Dictionary<(double Radius, Pos Target, bool Exit, bool Outside),
        Dictionary<Pos, (Pos Next, int Distance)>> _raidRoutes = [];
    private (int Navigation, int Topology) _raidRouteVersion;
    private readonly Dictionary<(int Wall, double Radius), Dictionary<Pos, (Pos Next, int Distance)>> _gapRoutes = [];
    private readonly Dictionary<int, int> _assignedGaps = [];
    private readonly Dictionary<int, Vector2> _raidYields = [];
    private readonly Dictionary<int, (int Distance, bool Withdrawing)> _lastRaidYield = [];
    private readonly Dictionary<int, (Vector2 Goal, bool Withdrawing)> _raidSteps = [];
    internal const double RaidTimeLimit = 55;
    internal const double HallRaidTimeLimit = 180;
    internal const double LootDuration = 4;

    internal WallComponent? ActiveBreach => InteriorRaid is { } raid
        ? WallList.FirstOrDefault(wall => wall.Id == raid.WallId) : null;

    private double RaidMovementOrder(SiegeEnemy enemy)
    {
        if (InteriorRaid is { Withdrawing: false } && _entryFields.TryGetValue(enemy.CollisionRadius, out var entryField))
        {
            var position = new Pos((int)enemy.X, (int)enemy.Y);
            if (EstablishedAt(position) && !_entering.Contains(enemy.Id))
                return _hallOrders.TryGetValue(enemy.Id, out var order) ? order.Steps.Count : 0;
            if (entryField.TryGetValue(position, out var approachStep))
                return 1_000 + approachStep.Distance;
        }
        if (InteriorRaid is not { } raid || !raid.Withdrawing && raid.Target is null)
            return RemainingRoute(enemy);
        var cell = new Pos((int)enemy.X, (int)enemy.Y);
        bool outside = raid.Withdrawing && !EstablishedAt(cell);
        if (!raid.Withdrawing && !EstablishedAt(cell) && _assignedGaps.TryGetValue(enemy.Id, out int gap) &&
            _gapRoutes.TryGetValue((gap, enemy.CollisionRadius), out var approach) && approach.TryGetValue(cell, out var entry))
            return entry.Distance + 1_000;
        return _raidRoutes.TryGetValue((enemy.CollisionRadius, raid.Withdrawing ? raid.Exit : raid.Target!.Value,
                raid.Withdrawing, outside), out var routes) && routes.TryGetValue(cell, out var link)
            ? link.Distance : double.PositiveInfinity;
    }

    internal void BeginInteriorRaid(CityGame game, WallComponent wall)
    {
        _raidRoutes.Clear();
        _gapRoutes.Clear();
        if (InteriorRaid is not null) return;
        var tangent = wall.Tangent;
        var outward = new Vector2(-tangent.Y, tangent.X) * Rendering.WallDamageLayout.ExteriorSide(wall);
        var exit = wall.Center + outward * 12;
        InteriorRaid = new(wall.Id, new(Math.Clamp((int)exit.X, 0, game.Map.Width - 1),
            Math.Clamp((int)exit.Y, 0, game.Map.Height - 1)));
        foreach (var guard in DefenderList.Where(unit => unit.Kind == DefenderKind.Soldier &&
            unit.Order == DefenderOrder.Automatic))
        {
            guard.Path.Clear();
            guard.PathIndex = 0;
            guard.PathTarget = null;
            guard.PathRetrySeconds = 0;
            guard.PatrolWallId = null;
        }
        game.Report(new CityEvent(game.Week, EventKind.Raid,
            "The wall has been breached. Guards are moving to hold the gap.",
            [game.Map.Index(wall.Cell.X, wall.Cell.Y)], Bad: true));
        game.NotifyStateChanged();
    }

    private void AdvanceInteriorRaid(CityGame game)
    {
        if (InteriorRaid is not { } raid) return;
        if (!AssaultUnfinished)
        {
            InteriorRaid = null;
            ClearInteriorRoutes();
            return;
        }
        if (raid.Withdrawing) return;
        double limit = game.Config.HallAssaults ? HallRaidTimeLimit : RaidTimeLimit;
        double elapsed = Math.Min(limit, raid.Elapsed + StepSeconds);
        if (elapsed >= limit)
        {
            InteriorRaid = raid with { Elapsed = elapsed, Withdrawing = true };
            AssaultReleased = AssaultRoster.Count;
            AssaultSeconds = AssaultRoster.Count == 0 ? 0 : 16;
            game.Report(new CityEvent(game.Week, EventKind.Raid, game.Config.HallAssaults
                ? "The raiders are abandoning the assault and falling back."
                : "The raiders are falling back without loot.", []));
        }
        else InteriorRaid = raid with { Elapsed = elapsed };
    }

    private void ClearInteriorRoutes()
    {
        _raidRoutes.Clear();
        _gapRoutes.Clear();
        _assignedGaps.Clear();
        _raidYields.Clear();
        _lastRaidYield.Clear();
        _raidSteps.Clear();
    }

    private Dictionary<Pos, (Pos Next, int Distance)> GapRoutes(CityGame game, WallComponent wall, double radius,
        Dictionary<Pos, (Pos Next, int Distance)> interior)
    {
        if (_gapRoutes.TryGetValue((wall.Id, radius), out var links)) return links;
        links = [];
        _gapRoutes.Add((wall.Id, radius), links);
        var queue = new Queue<Pos>();
        var center = wall.Cell;
        var crossing = new Queue<Pos>();
        var visited = new HashSet<Pos>();
        var neighborhood = new CellRect(center.X - 3, center.Y - 3, 7, 7);
        foreach (var p in neighborhood.Cells())
        {
            if (!EstablishedAt(p) || !interior.ContainsKey(p)) continue;
            visited.Add(p);
            links.Add(p, (interior[p].Next, 0));
            crossing.Enqueue(p);
        }
        while (crossing.TryDequeue(out var here))
        {
            foreach (var next in Neighbors(here))
            {
                if (!neighborhood.Contains(next) || EstablishedAt(next) || visited.Contains(next) ||
                    !interior.ContainsKey(next) || !RaidEdgeClear(game, here, next, radius)) continue;
                visited.Add(next);
                links.Add(next, (here, links[here].Distance + 1));
                crossing.Enqueue(next);
                queue.Enqueue(next);
            }
        }
        while (queue.TryDequeue(out var here))
        {
            int distance = links[here].Distance;
            if (distance >= 32) continue;
            foreach (var next in Neighbors(here))
            {
                if (EstablishedAt(next) || !interior.ContainsKey(next) || links.ContainsKey(next) ||
                    !RaidEdgeClear(game, here, next, radius)) continue;
                links.Add(next, (here, distance + 1));
                queue.Enqueue(next);
            }

        }
        return links;
    }

    private Pos ChooseBreachStep(CityGame game, SiegeEnemy enemy, Pos cell, Pos fallback,
        Dictionary<Pos, (Pos Next, int Distance)> interior, out bool finishWall)
    {
        finishWall = false;
        if (_assignedGaps.TryGetValue(enemy.Id, out int assigned) &&
            _gapRoutes.TryGetValue((assigned, enemy.CollisionRadius), out var retained) &&
            retained.TryGetValue(cell, out var retainedStep))
            return retainedStep.Next;

        double speed = SiegeApproachSpeed(game, enemy, rallying: false);
        double best = double.PositiveInfinity;
        int? chosen = null;
        var next = fallback;
        foreach (var wall in WallList)
        {
            if (wall.Health > 0 || !OuterBarrier(wall) || wall.IsGateWing || wall.SectionId != wall.Id) continue;
            if (!GapRoutes(game, wall, enemy.CollisionRadius, interior).TryGetValue(cell, out var link)) continue;
            int incoming = EnemyList.Count(other => other != enemy && other.Health > 0 &&
                _assignedGaps.GetValueOrDefault(other.Id) == wall.Id);
            bool defended = DefenderList.Any(guard => guard.Health > 0 && guard.Kind == DefenderKind.Soldier &&
                Vector2.DistanceSquared(new((float)guard.X, (float)guard.Y), wall.Center) <= 9);
            double cost = link.Distance / speed + incoming * .75 + (defended ? 3 : 0);
            if (cost >= best) continue;
            best = cost;
            chosen = wall.Id;
            next = link.Next;
        }
        var damaged = AttackableWall(enemy);
        finishWall = damaged is { Health: > 0 } && OuterBarrier(damaged) &&
            Math.Max(Rendering.WallDamageLayout.Width(damaged), damaged.SectionLength) - .01 >= enemy.CollisionRadius * 2 &&
            damaged.Health <= damaged.MaxHealth * .35 &&
            damaged.Health / EnemyWallDamagePerSecond(enemy, damaged) + 1 < best;
        if (finishWall || chosen is null) _assignedGaps.Remove(enemy.Id);
        else _assignedGaps[enemy.Id] = chosen.Value;
        return next;
    }

    private double EnemyWallDamagePerSecond(SiegeEnemy enemy, WallComponent wall) =>
        EnemyList.Where(other => other.Health > 0 && !IsCaveScout(other.Id) &&
            (other == enemy || AttackableWall(other)?.SectionId == wall.SectionId))
            .Sum(other => other.Definition.AttackDamage(other.Tier) / other.Definition.AttackIntervalSeconds);

    private bool YieldRaidStep(CityGame game, SiegeEnemy enemy, Vector2 desired, double movement,
        int remaining, bool withdrawing)
    {
        var from = new Vector2((float)enemy.X, (float)enemy.Y);
        if (_raidYields.TryGetValue(enemy.Id, out var goal))
        {
            if (Vector2.Distance(from, goal) < .02f) _raidYields.Remove(enemy.Id);
            else if (TryMove(goal)) return true;
            else _raidYields.Remove(enemy.Id);
        }
        if (enemy.BlockedSeconds < .4 ||
            _lastRaidYield.TryGetValue(enemy.Id, out var prior) &&
            prior.Withdrawing == withdrawing && remaining >= prior.Distance) return false;
        var direction = Vector2.Normalize(desired - from);
        if (!float.IsFinite(direction.X)) return false;
        var forward = from + direction * (float)Math.Min(movement, Vector2.Distance(from, desired));
        if (CrowdStepIsFree(enemy, forward.X, forward.Y) &&
            CrowdGroundStepClear(game, enemy, forward.X, forward.Y, retreating: false)) return false;
        var side = new Vector2(-direction.Y, direction.X);
        foreach (var offset in new[] { side, -side, -direction, side - direction, -side - direction })
        {
            goal = from + Vector2.Normalize(offset) * .8f;
            if (!EnemyGroundClear(game, goal.X, goal.Y, enemy.CollisionRadius) || !TryMove(goal)) continue;
            _raidYields[enemy.Id] = goal;
            // A sidestep is not route progress. Repeated yields from the same
            // distance can otherwise send a blocked raider around in a loop.
            _lastRaidYield[enemy.Id] = (remaining, withdrawing);
            enemy.BlockedSeconds = 0;
            return true;
        }
        return false;

        bool TryMove(Vector2 target)
        {
            var delta = target - from;
            float distance = delta.Length();
            var step = from + delta * (float)(Math.Min(movement, distance) / distance);
            if (!CrowdStepIsFree(enemy, step.X, step.Y) ||
                !CrowdGroundStepClear(game, enemy, step.X, step.Y, retreating: false)) return false;
            MoveCrowdMember(game, enemy, step.X, step.Y);
            return true;
        }
    }
    private GameMap? _raidClearanceMap;
    private (int Navigation, int Topology) _raidClearanceVersion;
    private readonly Dictionary<(Pos, double), bool> _raidCellClearance = [];
    private readonly Dictionary<(Pos, Pos, double), bool> _raidEdgeClearance = [];

    private void EnsureRaidClearance(CityGame game)
    {
        var version = (game.Map.NavigationVersion, TopologyRevision);
        if (ReferenceEquals(_raidClearanceMap, game.Map) && _raidClearanceVersion == version) return;
        _raidClearanceMap = game.Map;
        _raidClearanceVersion = version;
        _raidCellClearance.Clear();
        _raidEdgeClearance.Clear();
    }

    private bool RaidCellClear(CityGame game, Pos cell, double radius)
    {
        EnsureRaidClearance(game);
        var key = (cell, radius);
        if (_raidCellClearance.TryGetValue(key, out bool clear)) return clear;
        return _raidCellClearance[key] = EnemyGroundClear(game, cell.X + .5, cell.Y + .5, radius);
    }

    private bool RaidEdgeClear(CityGame game, Pos from, Pos to, double radius)
    {
        EnsureRaidClearance(game);
        if (from.Y > to.Y || from.Y == to.Y && from.X > to.X) (from, to) = (to, from);
        var key = (from, to, radius);
        if (_raidEdgeClearance.TryGetValue(key, out bool clear)) return clear;
        for (int sample = 1; sample <= 3; sample++)
        {
            double t = sample * .25;
            if (!EnemyGroundClear(game, from.X + .5 + (to.X - from.X) * t,
                from.Y + .5 + (to.Y - from.Y) * t, radius)) return _raidEdgeClearance[key] = false;
        }
        return _raidEdgeClearance[key] = true;
    }

    private bool AdvanceInteriorRaider(CityGame game, SiegeEnemy enemy, ref bool looting)
    {
        if (InteriorRaid is not { } raid) return false;
        var current = new Pos((int)enemy.X, (int)enemy.Y);
        var version = (game.Map.NavigationVersion, TopologyRevision);
        if (_raidRouteVersion != version)
        {
            ClearInteriorRoutes();
            _raidRouteVersion = version;
        }
        if (raid.Target is { } oldTarget && !IsLootTarget(game, oldTarget))
        {
            ClearInteriorRoutes();
            InteriorRaid = raid = raid with { Target = null, LootSeconds = 0 };
        }

        if (!raid.Withdrawing && raid.Target is null)
        {
            var targets = game.Map.BuildingFootprints.Keys.Select(game.Map.PosOf)
                .Where(p => EstablishedAt(p) && IsLootTarget(game, p))
                .OrderBy(p => game.Map.BuildingAt(p.X, p.Y)!.Name == "Motte and Bailey")
                .ThenBy(p => Math.Abs(p.X - current.X) + Math.Abs(p.Y - current.Y))
                .ThenBy(p => p.Y).ThenBy(p => p.X);
            foreach (var target in targets)
                if (RaidRoutes(game, target, enemy.CollisionRadius, exit: false).ContainsKey(current))
                {
                    InteriorRaid = raid = raid with { Target = target };
                    game.Report(new CityEvent(game.Week, EventKind.Raid,
                        $"Raiders are heading for the {game.Map.BuildingAt(target.X, target.Y)!.Name}.",
                        [game.Map.Index(target.X, target.Y)], Bad: true));
                    break;
                }
        }
        if (!raid.Withdrawing && raid.Target is null) return false;
        bool outside = raid.Withdrawing && !EstablishedAt(current);
        var routes = RaidRoutes(game, raid.Withdrawing ? raid.Exit : raid.Target!.Value,
            enemy.CollisionRadius, exit: raid.Withdrawing, outside: outside);
        if (!routes.TryGetValue(current, out var link))
            return EstablishedAt(current) && (!raid.Withdrawing || AttackableWall(enemy) is null);
        var next = link.Next;
        if (!raid.Withdrawing && !EstablishedAt(current))
        {
            next = ChooseBreachStep(game, enemy, current, next, routes, out bool finishWall);
            if (finishWall) return false;
        }
        else _assignedGaps.Remove(enemy.Id);

        if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
        var from = new Vector2((float)enemy.X, (float)enemy.Y);
        var center = new Vector2(current.X + .5f, current.Y + .5f);
        var goal = new Vector2(next.X + .5f, next.Y + .5f);
        // Finish a turn at the cell center instead of cutting through an obstacle.
        if (Math.Abs(from.X - goal.X) > .0001f && Math.Abs(from.Y - goal.Y) > .0001f) goal = center;
        // Crossing a cell boundary must not switch routes halfway through the step.
        if (_raidSteps.TryGetValue(enemy.Id, out var underway) && underway.Withdrawing == raid.Withdrawing &&
            Vector2.DistanceSquared(from, underway.Goal) > .000001f && enemy.BlockedSeconds < .4)
            goal = underway.Goal;
        var delta = goal - from;
        float distance = delta.Length();
        if (distance > .0001f)
        {
            double movement = SiegeApproachSpeed(game, enemy, rallying: false) * StepSeconds;
            if (YieldRaidStep(game, enemy, goal, movement, link.Distance, raid.Withdrawing))
            {
                _raidSteps.Remove(enemy.Id);
                return true;
            }
            double step = Math.Min(distance, movement);
            _raidSteps[enemy.Id] = (goal, raid.Withdrawing);
            MoveCrowdMember(game, enemy, enemy.X + delta.X / distance * step, enemy.Y + delta.Y / distance * step);
            if (Vector2.Distance(from, new((float)enemy.X, (float)enemy.Y)) < step * .1)
                enemy.BlockedSeconds = Math.Min(.6, enemy.BlockedSeconds + StepSeconds);
            else enemy.BlockedSeconds = 0;
            return true;
        }
        if (next != current) return true;
        if (raid.Withdrawing)
        {
            EnemyList.Remove(enemy);
            EnemyCaveOrigins.Remove(enemy.Id);
            _raidSteps.Remove(enemy.Id);
        }
        else if (!looting)
        {
            looting = true;
            double progress = Math.Min(LootDuration, raid.LootSeconds + StepSeconds);
            InteriorRaid = raid with { LootSeconds = progress, Withdrawing = progress >= LootDuration };
            if (progress >= LootDuration)
            {
                var store = game.Map.BuildingAt(raid.Target!.Value.X, raid.Target.Value.Y)!.Name;
                var lost = new Materials(store == "Quarry" ? 0 : Math.Min(40, game.Stockpile.Wood),
                    store == "Woodlot" ? 0 : Math.Min(30, game.Stockpile.Stone));
                game.Stockpile = game.Stockpile.Less(lost);
                AssaultReleased = AssaultRoster.Count;
                AssaultSeconds = AssaultRoster.Count == 0 ? 0 : 16;
                game.Report(new CityEvent(game.Week, EventKind.Raid,
                    $"Raiders took {lost} from the {store} and are retreating.",
                    [game.Map.Index(raid.Target.Value.X, raid.Target.Value.Y)], Bad: true));
                game.NotifyStateChanged();
            }
        }
        return true;
    }

    private static bool IsLootTarget(CityGame game, Pos p) =>
        game.Map.InBounds(p) && game.Map.IsBuildingAnchor(game.Map.Index(p.X, p.Y)) &&
        game.Map.BuildingAt(p.X, p.Y)?.Name is "Woodlot" or "Quarry" or "Motte and Bailey";

    private Dictionary<Pos, (Pos Next, int Distance)> RaidRoutes(CityGame game, Pos target, double radius,
        bool exit, bool outside = false)
    {
        if (_raidRoutes.TryGetValue((radius, target, exit, outside), out var cached)) return cached;
        var links = new Dictionary<Pos, (Pos Next, int Distance)>();
        _raidRoutes.Add((radius, target, exit, outside), links);
        var queue = new Queue<Pos>();
        var region = Bounds.Union(CellRect.Single(target)).Union(CellRect.Single(InteriorRaid!.Exit));
        var limits = new CellRect(region.X - 48, region.Y - 48, region.Width + 96, region.Height + 96);
        var area = exit ? new CellRect(target.X - 3, target.Y - 3, 7, 7) :
            game.Map.BuildingFootprintAt(target.X, target.Y);
        var border = outside ? new CellRect(Bounds.X - 10, Bounds.Y - 10, Bounds.Width + 20, Bounds.Height + 20) :
            exit ? area : new CellRect(area.X - 2, area.Y - 2, area.Width + 4, area.Height + 4);
        foreach (var p in border.Cells())
        {
            if (exit ? EstablishedAt(p) || DistanceToWall(p) < 6 : area.Contains(p) || !EstablishedAt(p)) continue;
            if (!RaidCellClear(game, p, radius)) continue;
            links.Add(p, (p, 0));
            queue.Enqueue(p);
        }
        if (exit && queue.Count == 0)
            foreach (var p in new CellRect(target.X - 12, target.Y - 12, 25, 25).Cells())
            {
                if (!game.Map.InBounds(p) || EstablishedAt(p) || DistanceToWall(p) < 6 ||
                    !RaidCellClear(game, p, radius)) continue;
                links.Add(p, (p, 0));
                queue.Enqueue(p);
            }
        while (queue.TryDequeue(out var here))
            foreach (var next in Neighbors(here))
            {
                if (!limits.Contains(next) || links.ContainsKey(next) || outside && EstablishedAt(next) ||
                    !RaidCellClear(game, next, radius) ||
                    !RaidEdgeClear(game, here, next, radius)) continue;
                links.Add(next, (here, links[here].Distance + 1));
                queue.Enqueue(next);
            }
        return links;

    }
}
