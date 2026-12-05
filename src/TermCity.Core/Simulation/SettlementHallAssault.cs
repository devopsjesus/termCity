using System.Numerics;
using TermCity.Core.Util;

namespace TermCity.Core.Simulation;

public sealed partial class SettlementState
{
    public const double HallMaxHealth = 1_050;
    public double HallHealth { get; internal set; } = HallMaxHealth;
    public bool HallDestroyed => HallHealth <= 0;
    internal Pos? SpottedHall;
    internal readonly HashSet<Pos> RaidSurvey = [];
    private sealed record SearchOrder(Queue<Vector2> Steps, int? Section, Pos Goal, int Navigation, int Topology);
    private readonly Dictionary<int, SearchOrder> _hallOrders = [];
    private readonly Dictionary<int, double> _hallSearchRetry = [];
    private readonly Dictionary<double, Dictionary<Pos, (Pos Next, int Distance)>> _entryFields = [];
    private readonly HashSet<int> _entering = [];
    private readonly Dictionary<int, Queue<Pos>> _entryDetours = [];
    private readonly Dictionary<int, int> _entryWallTargets = [];
    private (int Navigation, int Topology) _entryVersion = (-1, -1);

    private void ClearHallSearch()
    {
        SpottedHall = null;
        RaidSurvey.Clear();
        _hallOrders.Clear();
        _hallSearchRetry.Clear();
        _entryFields.Clear();
        _entering.Clear();
        _entryDetours.Clear();
        _entryWallTargets.Clear();
    }

    internal Vector2? HallAttackTarget(SiegeEnemy enemy)
    {
        if (SpottedHall is not { } target || AttachedMap is not { } map) return null;
        var area = map.BuildingFootprintAt(target.X, target.Y);
        var feet = new Vector2((float)enemy.X, (float)enemy.Y);
        var contact = Vector2.Clamp(feet, new(area.X, area.Y), new(area.Right + 1, area.Bottom + 1));
        double reach = enemy.Kind == SiegeEnemyKind.Orc ? OrcCombatAnimation.WallReach : enemy.CollisionRadius + .35;
        return Vector2.Distance(feet, contact) <= reach ? contact : null;
    }

    private bool AdvanceHallRaider(CityGame game, SiegeEnemy enemy, out int? section)
    {
        section = null;
        if (InteriorRaid is not { Withdrawing: false } raid) return false;
        var cell = new Pos((int)enemy.X, (int)enemy.Y);
        var feet = new Vector2((float)enemy.X, (float)enemy.Y);
        if (!EstablishedAt(cell) || _entering.Contains(enemy.Id))
        {
            if (AdvanceBreachEntry(game, enemy, cell, feet, out section)) return true;
            if (section is not null) return false;
        }
        if (SpottedHall is null && EstablishedAt(cell))
        {
            foreach (var p in new CellRect(cell.X - 7, cell.Y - 7, 15, 15).Cells())
            {
                if (!game.Map.InBounds(p) || game.Map.BuildingAt(p.X, p.Y)?.Name != "Motte and Bailey" ||
                    !Sees(p)) continue;
                var hall = game.Map.BuildingFootprintAt(p.X, p.Y);
                SpottedHall = new(hall.X, hall.Y);
                _hallOrders.Clear();
                _hallSearchRetry.Clear();
                game.Report(new CityEvent(game.Week, EventKind.Raid, "Raiders have spotted the hall!", [game.Map.Index(p.X, p.Y)], Bad: true));
                break;
            }
        }

        if (SpottedHall is { } target && HallAttackTarget(enemy) is { } contact)
        {
            if (Sees(new((int)contact.X, (int)contact.Y), contact))
            {
                double damage;
                if (enemy.Kind == SiegeEnemyKind.Orc)
                {
                    if (!MakeOrcAttackSpace(game, enemy, contact, OrcCombatAnimation.WallStandOff)) return true;
                    damage = OrcCombatAnimation.Advance(enemy, StepSeconds);
                }
                else
                {
                    enemy.AttackCooldown = Math.Max(0, enemy.AttackCooldown - StepSeconds);
                    damage = enemy.AttackCooldown <= 1e-8 ? enemy.Definition.AttackDamage(enemy.Tier) : 0;
                    if (damage > 0) enemy.AttackCooldown = enemy.Definition.AttackIntervalSeconds;
                }
                if (damage > 0)
                {
                    HallHealth = Math.Max(0, HallHealth - damage);
                    if (HallDestroyed)
                    {
                        game.Paused = true;
                        game.Report(new CityEvent(game.Week, EventKind.Raid, "The founding hall has fallen. The settlement is lost.",
                            [game.Map.Index(target.X, target.Y)], Bad: true));
                        game.NotifyStateChanged();
                    }
                }
                return true;
            }
        }

        if (EstablishedAt(cell)) RaidSurvey.Add(cell);
        if (AdvanceHallYield(game, enemy))
        {
            if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
            return true;
        }
        if (!_hallOrders.TryGetValue(enemy.Id, out var order) ||
            order.Navigation != game.Map.NavigationVersion || order.Topology != TopologyRevision ||
            order.Steps.Count == 0 && (order.Section is not { } targetSection ||
                AttackableWall(enemy, checkCrowd: false, sectionId: targetSection) is null) ||
            enemy.BlockedSeconds >= .6)
        {
            double retry = _hallSearchRetry.GetValueOrDefault(enemy.Id) - StepSeconds;
            if (retry > 0 && (order is null || enemy.BlockedSeconds >= .6))
            {
                _hallSearchRetry[enemy.Id] = retry;
                if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
                return true;
            }
            order = PlanHallSearch(game, enemy, cell, raid, avoidCrowd: enemy.BlockedSeconds >= .6);
            _hallSearchRetry[enemy.Id] = 1;
            if (order is null)
            {
                _hallOrders.Remove(enemy.Id);
                if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
                return EstablishedAt(cell);
            }
            _hallOrders[enemy.Id] = order;
            enemy.BlockedSeconds = 0;
        }
        if (order.Section is { } attack && AttackableWall(enemy, sectionId: attack) is not null)
        {
            section = attack;
            return false;
        }
        if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
        if (!order.Steps.TryPeek(out var goal)) return true;
        var delta = goal - feet;
        float distance = delta.Length();
        if (distance < .001f)
        {
            order.Steps.Dequeue();
            return true;
        }
        double travel = Math.Min(distance, SiegeApproachSpeed(game, enemy, rallying: false) * StepSeconds);
        MoveCrowdMember(game, enemy, enemy.X + delta.X / distance * travel, enemy.Y + delta.Y / distance * travel);
        if (Vector2.DistanceSquared(feet, new((float)enemy.X, (float)enemy.Y)) < .000001f)
            enemy.BlockedSeconds = Math.Min(.6, enemy.BlockedSeconds + StepSeconds);
        else enemy.BlockedSeconds = 0;
        return true;

        bool Sees(Pos p, Vector2? endpoint = null)
        {
            var end = endpoint ?? new Vector2(p.X + .5f, p.Y + .5f);
            int samples = Math.Max(1, (int)Math.Ceiling(Vector2.Distance(feet, end) * 4));
            for (int i = 1; i < samples; i++)
            {
                var at = Vector2.Lerp(feet, end, i / (float)samples);
                var building = game.Map.BuildingAt((int)at.X, (int)at.Y);
                if (GroundBlocked(at, .03, allowGates: false) || building is not null && building.Name != "Motte and Bailey")
                    return false;
            }
            return true;
        }
    }

    private bool AdvanceHallYield(CityGame game, SiegeEnemy enemy)
    {
        if (!_hallOrders.TryGetValue(enemy.Id, out var order) || !order.Steps.TryPeek(out var goal)) return false;
        int remaining = order.Steps.Count;
        if (!YieldRaidStep(game, enemy, goal, SiegeApproachSpeed(game, enemy, false) * StepSeconds,
            remaining, withdrawing: false)) return false;
        return true;
    }

    internal int? CommittedBreachWall(SiegeEnemy enemy)
    {
        if (enemy.Kind != SiegeEnemyKind.Orc || !enemy.OrcAttacking ||
            enemy.OrcAttackSeconds < enemy.PreviousOrcAttackSeconds ||
            !_entryWallTargets.TryGetValue(enemy.Id, out int section)) return null;
        var wall = AttackableWall(enemy, checkCrowd: false, sectionId: section);
        return wall is not null && !(wall.IsGate && wall.GateOpen == true) ? section : null;
    }

    private bool AdvanceBreachEntry(CityGame game, SiegeEnemy enemy, Pos cell, Vector2 feet, out int? section)
    {
        // A brief opening in the queue must not cancel an in-progress combo.
        section = CommittedBreachWall(enemy);
        if (section is not null) return false;
        var version = (game.Map.NavigationVersion, TopologyRevision);
        if (_entryVersion != version)
        {
            _entryVersion = version;
            _entryFields.Clear();
            _raidSteps.Clear();
            _entryDetours.Clear();
        }
        double radius = enemy.CollisionRadius;
        if (!_entryFields.TryGetValue(radius, out var field))
        {
            field = [];
            _entryFields.Add(radius, field);
            var queue = new Queue<Pos>();
            foreach (var wall in WallList.Where(w => w.Health <= 0 && !w.IsGateWing && OuterBarrier(w)))
            {
                var outward = new Vector2(-wall.Tangent.Y, wall.Tangent.X) * Rendering.WallDamageLayout.ExteriorSide(wall);
                var landing = wall.Center - outward * 4;
                foreach (var spot in new CellRect((int)landing.X - 1, (int)landing.Y - 1, 3, 3).Cells())
                    if (EstablishedAt(spot) && Clear(spot) && field.TryAdd(spot, (spot, 0))) queue.Enqueue(spot);
            }
            while (queue.TryDequeue(out var here))
            {
                var distance = field[here].Distance;
                if (distance >= 40) continue;
                foreach (var next in Neighbors(here))
                {
                    if (field.ContainsKey(next) || !Clear(next) || !RaidEdgeClear(game, here, next, radius)) continue;
                    field.Add(next, (here, distance + 1));
                    queue.Enqueue(next);
                }
            }
        }
        double speed = SiegeApproachSpeed(game, enemy, rallying: false) * StepSeconds;
        if (TryEntryDetour(game, enemy, cell, feet, speed, field))
        {
            if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
            return true;
        }
        if (!field.TryGetValue(cell, out var link) ||
            EstablishedAt(cell) && enemy.BlockedSeconds >= .6 && DistanceToWall(cell) >= 1.5f)
        {
            _entering.Remove(enemy.Id);
            _raidSteps.Remove(enemy.Id);
            _raidYields.Remove(enemy.Id);
            _entryDetours.Remove(enemy.Id);
            return false;
        }
        var goal = new Vector2(link.Next.X + .5f, link.Next.Y + .5f);
        if (_raidSteps.TryGetValue(enemy.Id, out var step) && !step.Withdrawing &&
            Vector2.DistanceSquared(feet, step.Goal) > .000001f && enemy.BlockedSeconds < .4)
            goal = step.Goal;
        else if (Math.Abs(feet.X - goal.X) > .0001f && Math.Abs(feet.Y - goal.Y) > .0001f)
            goal = new(cell.X + .5f, cell.Y + .5f);
        var delta = goal - feet;
        float distanceToGoal = delta.Length();
        if (distanceToGoal < .001f)
        {
            _raidSteps.Remove(enemy.Id);
            _entering.Remove(enemy.Id);
            return false;
        }

        _entering.Add(enemy.Id);
        _hallOrders.Remove(enemy.Id);
        double travel = Math.Min(distanceToGoal, speed);
        double x = enemy.X + delta.X / distanceToGoal * travel;
        double y = enemy.Y + delta.Y / distanceToGoal * travel;
        bool entryClear = StepClear(x, y);
        var cellCenter = new Vector2(cell.X + .5f, cell.Y + .5f);
        if (!entryClear && Vector2.DistanceSquared(feet, cellCenter) < .000001f)
        {
            foreach (var alternative in Neighbors(cell))
            {
                if (alternative == link.Next || !field.TryGetValue(alternative, out var lane) ||
                    lane.Distance >= link.Distance || !RaidEdgeClear(game, cell, alternative, radius)) continue;
                double sx = enemy.X + (alternative.X - cell.X) * Math.Min(speed, 1);
                double sy = enemy.Y + (alternative.Y - cell.Y) * Math.Min(speed, 1);
                if (!StepClear(sx, sy)) continue;
                x = sx;
                y = sy;
                goal = new(alternative.X + .5f, alternative.Y + .5f);
                entryClear = true;
                break;
            }
        }
        if (!entryClear && YieldRaidStep(game, enemy, goal, speed, link.Distance, withdrawing: false))
        {
            _entryWallTargets.Remove(enemy.Id);
            _raidSteps.Remove(enemy.Id);
            if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
            return true;
        }
        if (!entryClear && !EstablishedAt(cell) &&
            (_entryWallTargets.TryGetValue(enemy.Id, out int assigned) || enemy.BlockedSeconds >= .6) &&
            AttackableWall(enemy, sectionId: assigned == 0 ? null : assigned) is { } wallTarget && OuterBarrier(wallTarget))
        {
            // Widen a jammed opening rather than feeding the queue indefinitely.
            _raidSteps.Remove(enemy.Id);
            _entryWallTargets[enemy.Id] = wallTarget.SectionId;
            section = wallTarget.SectionId;
            return false;
        }
        _entryWallTargets.Remove(enemy.Id);
        if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
        if (entryClear && _raidYields.ContainsKey(enemy.Id) &&
            YieldRaidStep(game, enemy, goal, speed, link.Distance, withdrawing: false))
        {
            _raidSteps.Remove(enemy.Id);
            return true;
        }
        _raidSteps[enemy.Id] = (goal, false);
        MoveCrowdMember(game, enemy, x, y);
        enemy.BlockedSeconds = Vector2.DistanceSquared(feet, new((float)enemy.X, (float)enemy.Y)) < .000001f
            ? Math.Min(.6, enemy.BlockedSeconds + StepSeconds) : 0;
        return true;

        bool Clear(Pos p) => RaidCellClear(game, p, radius);
        bool StepClear(double px, double py) => CrowdStepIsFree(enemy, px, py) &&
            CrowdGroundStepClear(game, enemy, px, py, retreating: false);
    }

    internal bool TryEntryDetour(CityGame game, SiegeEnemy enemy, Pos cell, Vector2 feet, double speed,
        Dictionary<Pos, (Pos Next, int Distance)> field)
    {
        if (_entryDetours.TryGetValue(enemy.Id, out var detour))
        {
            while (detour.TryPeek(out var arrived) && Vector2.DistanceSquared(feet, Center(arrived)) < .000001f)
                detour.Dequeue();
            if (detour.TryPeek(out var waypoint) && MoveTo(waypoint)) return true;
            _entryDetours.Remove(enemy.Id);
        }
        // A body can fit between waypoints even when its own cell center is blocked.
        bool onField = field.TryGetValue(cell, out var origin);
        if (onField && (enemy.BlockedSeconds < .4 || origin.Distance < 2)) return false;
        var parents = new Dictionary<Pos, Pos?>();
        var search = new Queue<(Pos Cell, int Steps)>();
        foreach (var start in new CellRect(cell.X - 1, cell.Y - 1, 3, 3).Cells())
        {
            if (!field.ContainsKey(start) || !CrowdClear(feet, Center(start)) || !ClearApproach(Center(start))) continue;
            parents.Add(start, null);
            search.Enqueue((start, 0));
        }
        while (search.TryDequeue(out var node))
        {
            if (!onField || field[node.Cell].Distance <= origin.Distance - 2)
            {
                var path = new Stack<Pos>();
                for (Pos? p = node.Cell; p is { } point; p = parents[point]) path.Push(point);
                detour = new(path);
                while (detour.TryPeek(out var arrived) && Vector2.DistanceSquared(feet, Center(arrived)) < .000001f)
                    detour.Dequeue();
                if (!detour.TryPeek(out var next) || !MoveTo(next)) return false;
                _entryDetours[enemy.Id] = detour;
                return true;
            }
            if (node.Steps == 7) continue;
            foreach (var next in Neighbors(node.Cell))
            {
                if (parents.ContainsKey(next) || !field.ContainsKey(next) ||
                    !CrowdClear(Center(node.Cell), Center(next)) ||
                    !RaidEdgeClear(game, node.Cell, next, enemy.CollisionRadius)) continue;
                parents.Add(next, node.Cell);
                search.Enqueue((next, node.Steps + 1));
            }
        }
        return false;

        static Vector2 Center(Pos p) => new(p.X + .5f, p.Y + .5f);
        bool CrowdClear(Vector2 from, Vector2 to)
        {
            foreach (var other in EnemyList)
            {
                if (other == enemy || other.Health <= 0 || other.Elevation >= .3f) continue;
                var body = new Vector2((float)other.X, (float)other.Y);
                double separation = enemy.CollisionRadius + other.CollisionRadius + .00001;
                if (World.WallNetwork.PointSegmentDistance(body, from, to) < separation) return false;
            }
            return true;
        }
        bool ClearApproach(Vector2 to)
        {
            int samples = Math.Max(1, (int)Math.Ceiling(Vector2.Distance(feet, to) * 4));
            for (int i = 1; i <= samples; i++)
            {
                var at = Vector2.Lerp(feet, to, i / (float)samples);
                if (!EnemyGroundClear(game, at.X, at.Y, enemy.CollisionRadius)) return false;
            }
            return true;
        }
        bool MoveTo(Pos p)
        {
            var delta = Center(p) - feet;
            float distance = delta.Length();
            var step = feet + delta * (float)(Math.Min(speed, distance) / distance);
            if (!CrowdStepIsFree(enemy, step.X, step.Y) ||
                !CrowdGroundStepClear(game, enemy, step.X, step.Y, retreating: false)) return false;
            _entering.Add(enemy.Id);
            _hallOrders.Remove(enemy.Id);
            _raidSteps.Remove(enemy.Id);
            _raidYields.Remove(enemy.Id);
            _entryWallTargets.Remove(enemy.Id);
            if (enemy.Kind == SiegeEnemyKind.Orc) OrcCombatAnimation.Stop(enemy);
            MoveCrowdMember(game, enemy, step.X, step.Y);
            enemy.BlockedSeconds = 0;
            return true;
        }
    }

    private SearchOrder? PlanHallSearch(CityGame game, SiegeEnemy enemy, Pos start, BreachRaid raid, bool avoidCrowd)
    {
        var center = new Pos(Bounds.X + Bounds.Width / 2, Bounds.Y + Bounds.Height / 2);
        if (SpottedHall is { } hall) center = hall;
        bool inside = EstablishedAt(start);
        var queue = new Queue<Pos>();
        var parents = new Dictionary<Pos, (Pos Parent, int Distance)>();
        var connectors = new Dictionary<Pos, Vector2>();
        var feet = new Vector2((float)enemy.X, (float)enemy.Y);
        if (avoidCrowd)
        {
            var seeds = new CellRect(start.X - 1, start.Y - 1, 3, 3).Cells()
                .Where(seed => (!inside || EstablishedAt(seed)) && RaidCellClear(game, seed, enemy.CollisionRadius))
                .OrderBy(p => Vector2.DistanceSquared(feet, Center(p))).ToArray();
            foreach (var seed in seeds)
            {
                if (RaidApproachClear(game, enemy, feet, Center(seed))) AddSeed(seed);
            }
            if (queue.Count == 0)
            {
                // A body-clear turn may require a short sidestep before reaching the grid.
                for (int i = 0; i < 16; i++)
                {
                    float angle = i * MathF.Tau / 16;
                    var via = feet + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * .45f;
                    if (!RaidApproachClear(game, enemy, feet, via)) continue;
                    foreach (var seed in seeds)
                    {
                        if (parents.ContainsKey(seed) || !RaidApproachClear(game, enemy, via, Center(seed))) continue;
                        AddSeed(seed);
                        connectors.Add(seed, via);
                    }
                }
            }
        }
        if (queue.Count == 0)
        {
            parents.Add(start, (start, 0));
            queue.Enqueue(start);
        }
        Pos? frontier = null;
        double frontierScore = double.PositiveInfinity;
        Pos? hallPost = null;
        double hallPostScore = double.PositiveInfinity;
        (Pos Cell, int Id, double Score)? wallGoal = null;
        while (queue.TryDequeue(out var here))
        {
            int distance = parents[here].Distance;
            if (distance > 128 || distance > hallPostScore) break;
            var point = new Vector2(here.X + .5f, here.Y + .5f);
            if (EstablishedAt(here))
            {
                if (SpottedHall is { } known)
                {
                    var area = game.Map.BuildingFootprintAt(known.X, known.Y);
                    var nearest = Vector2.Clamp(point, new(area.X, area.Y), new(area.Right + 1, area.Bottom + 1));
                    double reach = enemy.Kind == SiegeEnemyKind.Orc ? OrcCombatAnimation.WallReach : enemy.CollisionRadius + .35;
                    if (Vector2.Distance(point, nearest) <= reach)
                    {
                        double score = distance + 24 * _hallOrders.Count(pair => pair.Key != enemy.Id && pair.Value.Goal == here) +
                            (EnemyList.Any(other => other != enemy && other.Health > 0 &&
                                Vector2.DistanceSquared(point, new((float)other.X, (float)other.Y)) < 1) ? 24 : 0);
                        if (score < hallPostScore) { hallPost = here; hallPostScore = score; }
                    }
                }
                else if (!RaidSurvey.Contains(here))
                {
                    double score = Distance(here, center) + distance * .25 +
                        _hallOrders.Count(pair => pair.Key != enemy.Id && pair.Value.Goal == here) * 4;
                    if (score < frontierScore) { frontier = here; frontierScore = score; }
                    // Unknown branches are explored by walking them, not by planning through them.
                    continue;
                }
            }
            foreach (var wall in WallsNear(point, 2).Where(wall => wall.Health > 0 && !wall.IsGateWing))
            {
                if (!EstablishedAt(here) || OuterBarrier(wall)) continue;
                var contact = WallAttackPoint(wall, point.X, point.Y);
                double reach = enemy.Kind == SiegeEnemyKind.Orc ? OrcCombatAnimation.WallReach : enemy.CollisionRadius + .35;
                if (Vector2.Distance(point, contact) > reach) continue;
                double score = Distance(wall.Cell, center) + distance * .25 + wall.Health / 100;
                if (wallGoal is null || score < wallGoal.Value.Score)
                    wallGoal = (here, wall.SectionId, score);
            }
            foreach (var next in Neighbors(here))
            {
                if (parents.ContainsKey(next) || inside && !EstablishedAt(next) ||
                    !RaidCellClear(game, next, enemy.CollisionRadius) ||
                    !RaidEdgeClear(game, here, next, enemy.CollisionRadius)) continue;
                if (avoidCrowd && distance < 8 && EnemyList.Any(other => other != enemy && other.Health > 0 &&
                    other.Elevation < .3f && Math.Pow(other.X - next.X - .5, 2) + Math.Pow(other.Y - next.Y - .5, 2) <
                    Math.Pow(enemy.CollisionRadius + other.CollisionRadius, 2))) continue;
                if (!EstablishedAt(next) && Distance(next, raid.Exit) > Bounds.Width + Bounds.Height + 32) continue;
                parents.Add(next, (here, distance + 1));
                queue.Enqueue(next);
            }
        }
        if (hallPost is { } post) return To(post, null);
        if (wallGoal is { } barrier && (frontier is null || barrier.Score + 2 < frontierScore))
            return To(barrier.Cell, barrier.Id);
        if (frontier is { } found) return To(found, null);
        return avoidCrowd ? PlanHallSearch(game, enemy, start, raid, avoidCrowd: false) : null;

        SearchOrder To(Pos goal, int? wall)
        {
            var path = new Stack<Vector2>();
            var p = goal;
            for (; p != parents[p].Parent; p = parents[p].Parent) path.Push(Center(p));
            if (Vector2.DistanceSquared(feet, Center(p)) > .000001f) path.Push(Center(p));
            if (connectors.TryGetValue(p, out var via)) path.Push(via);
            return new(new(path), wall, goal, game.Map.NavigationVersion, TopologyRevision);
        }
        void AddSeed(Pos seed)
        {
            parents.Add(seed, (seed, 0));
            queue.Enqueue(seed);
        }
        static Vector2 Center(Pos p) => new(p.X + .5f, p.Y + .5f);
        static int Distance(Pos a, Pos b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
    }

    private bool RaidApproachClear(CityGame game, SiegeEnemy enemy, Vector2 from, Vector2 to)
    {
        foreach (var other in EnemyList)
        {
            if (other == enemy || other.Health <= 0 || other.Elevation >= .3f) continue;
            var body = new Vector2((float)other.X, (float)other.Y);
            // Use the movement tolerance, not a larger exclusion radius at the starting point.
            if (World.WallNetwork.PointSegmentDistance(body, from, to) + .000005 <
                enemy.CollisionRadius + other.CollisionRadius) return false;
        }
        int samples = Math.Max(1, (int)Math.Ceiling(Vector2.Distance(from, to) * 4));
        for (int i = 1; i <= samples; i++)
        {
            var sample = Vector2.Lerp(from, to, i / (float)samples);
            if (!EnemyGroundClear(game, sample.X, sample.Y, enemy.CollisionRadius)) return false;
        }
        return true;
    }
}
