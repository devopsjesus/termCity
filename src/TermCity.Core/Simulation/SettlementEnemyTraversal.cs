using System.Numerics;
using System.Diagnostics;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

internal readonly record struct EnemyTraversalStep(Vector3 Point, int? WallId = null, int Slot = 0, bool Down = false);

internal sealed class EnemyTraversalSearch(LadderLink[] links, Vector3 start, Vector3 target, bool descend, float radius)
{
    internal readonly LadderLink[] Links = links;
    internal readonly Vector3[] Points = links.SelectMany(l =>
        new[] { l.BottomLanding + l.At(0, radius) - l.Bottom, l.TopLanding }).ToArray();
    internal readonly Vector3 Start = start, Target = target;
    internal readonly bool Descend = descend;
    internal int[] Previous = Enumerable.Repeat(-2, links.Length * 2).ToArray();
    internal PriorityQueue<int, (float Distance, int Node)> Queue = new();
    private readonly Vector3[] _groundGoals = links.Where(l => l.LowerWallId is null)
        .Select(l => l.BottomLanding + l.At(0, radius) - l.Bottom).ToArray();
    internal int Seed, Current = -1, Edge = -1, Goal = -1;
    internal bool DirectChecked, Finished;

    internal EnemyTraversalSearch SnapshotCopy()
    {
        var copy = (EnemyTraversalSearch)MemberwiseClone();
        copy.Previous = (int[])Previous.Clone();
        copy.Queue = new(Queue.UnorderedItems);
        return copy;
    }

    internal void Enqueue(int node)
    {
        float distance = Descend ? _groundGoals.Select(goal => Vector3.DistanceSquared(Points[node], goal))
            .DefaultIfEmpty(float.PositiveInfinity).Min() : Vector3.DistanceSquared(Points[node], Target);
        Queue.Enqueue(node, (distance, node));
    }
}

public sealed partial class SettlementState
{
    public long EnemyTraversalSearchesStarted { get; private set; }
    public long EnemyTraversalPlanningPasses { get; private set; }
    public double EnemyTraversalPlanningMilliseconds { get; private set; }
    public double EnemyTraversalPlanningWorstMilliseconds { get; private set; }
    public long EnemyTraversalWalkProbes { get; private set; }
    public double EnemyTraversalWalkProbeWorstMilliseconds { get; private set; }
    public long EnemyTraversalConnectionCacheHits { get; private set; }
    internal const int EnemyTraversalProbesPerPass = 4;

    public string HeroEnemyTraversalDebug(CityGame game, int enemyId)
    {
        var enemy = EnemyList.FirstOrDefault(e => e.Id == enemyId);
        if (enemy is null)
            return $"enemy={enemyId} missing living={EnemyList.Count(e => e.Health > 0)}/{EnemyList.Count}";
        Vector3 feet = enemy.WorldFeet(game.Map);
        float radius = (float)enemy.CollisionRadius, height = WorldScale.Feet((float)enemy.HeightFeet);
        var hero = game.Hero;
        var collision = game.HeroCollision;
        var search = enemy.TraversalSearch;
        string state =
            $"enemy={enemy.Id} hp={enemy.Health:F2} living={EnemyList.Count(e => e.Health > 0)}/{EnemyList.Count} " +
            $"feet={feet} body={radius:F3}/{height:F3} pursuing={enemy.PursuingHero} intended={enemy.HeroTarget} " +
            $"attack={enemy.OrcAttacking}/{enemy.OrcAttackSeconds:F3} route={enemy.RouteIndex}/{enemy.Route.Count} " +
            $"next={(enemy.Route.Count > 0 ? enemy.Route[enemy.RouteIndex].ToString() : "-")} " +
            $"ladder={enemy.LadderWallId}/{enemy.LadderSlot}/{enemy.LadderProgress:F3} " +
            $"down={enemy.LadderDescending} mount={enemy.LadderMounting} " +
            $"plan={enemy.TraversalPlan?.Count ?? -1}:{enemy.TraversalPlan?.FirstOrDefault()} " +
            $"search={search?.Seed}/{search?.Points.Length}:{search?.Current}/{search?.Edge} queue={search?.Queue.Count} " +
            $"goal={enemy.TraversalTarget} retry={enemy.TraversalRetry:F3} " +
            $"geometry={enemy.TraversalTopology}/{_topologyRevision},{enemy.TraversalMapVersion}/{game.MapVersion}," +
            $"{enemy.TraversalCollisionVersion}/{collision?.Version},same={ReferenceEquals(enemy.TraversalCollisionWorld, collision)} " +
            $"hero={hero?.Position} grounded={hero?.Grounded} attached={hero?.IsClimbing} " +
            $"ready={collision?.Ready} contains={collision?.Contains(feet, radius, height)}";
        if (hero is null || collision is null) return state;
        var link = HeroLadders(game).OrderBy(l => Vector3.DistanceSquared(l.TopLanding, hero.Position)).FirstOrDefault();
        if (link.WallId == 0) return state + " links=none";
        Vector3 bottomLanding = EnemyBottomLanding(link, radius);
        var bottomMove = Math.Abs(feet.Y - bottomLanding.Y) < .18f
            ? collision.Move(feet, bottomLanding - feet, radius, height).Feet : feet;
        var topMove = collision.Move(link.TopLanding, hero.Position - link.TopLanding, radius, height).Feet;
        return state +
            $" nearest={link.WallId}/{link.Slot} width={link.Width:F3} bottom={bottomLanding} top={link.TopLanding} " +
            $"axis={link.At(0, radius)}/{link.At(1, radius)} " +
            $"compatible={link.SupportsBody(radius, height)} lane={LadderLaneClear(game, link, link.At(0, radius), radius, height, enemy.Id)} " +
            $"supports=feet:{EnemyPointSupported(game, feet, radius)},hero:{EnemyPointSupported(game, hero.Position, radius)}," +
            $"bottom:{EnemyPointSupported(game, bottomLanding, radius)},top:{EnemyPointSupported(game, link.TopLanding, radius)} " +
            $"contains=bottom:{collision.Contains(bottomLanding, radius, height)},top:{collision.Contains(link.TopLanding, radius, height)} " +
            $"bottomMove={bottomMove} remaining={Vector3.Distance(bottomMove, bottomLanding):F3} " +
            $"topMove={topMove} remaining={Vector3.Distance(topMove, hero.Position):F3} " +
            $"planning={EnemyTraversalSearchesStarted}/{EnemyTraversalPlanningPasses} worst={EnemyTraversalPlanningWorstMilliseconds:F3}ms";
    }

    internal bool EnemyElevationSupported(CityGame game, SiegeEnemy enemy)
    {
        if (enemy.IsClimbing)
        {
            var link = HeroLadders(game).FirstOrDefault(l => l.WallId == enemy.LadderWallId && l.Slot == enemy.LadderSlot);
            if (link.WallId == 0 || !link.SupportsBody((float)enemy.CollisionRadius,
                WorldScale.Feet((float)enemy.HeightFeet)) || !LadderSupported(game, link)) return false;
            float radius = (float)enemy.CollisionRadius;
            Vector3 axis = link.At(enemy.LadderProgress, radius), feet = enemy.WorldFeet(game.Map);
            if (Vector3.Distance(axis, feet) < .08f) return true;
            if (enemy.LadderProgress is not (0 or 1)) return false;
            Vector3 landing = enemy.LadderProgress == 0 ? EnemyBottomLanding(link, radius) : link.TopLanding;
            Vector3 delta = landing - axis;
            float t = delta.LengthSquared() < 1e-8f ? 0 :
                Math.Clamp(Vector3.Dot(feet - axis, delta) / delta.LengthSquared(), 0, 1);
            return Vector3.Distance(feet, axis + delta * t) < .08f;
        }
        return EnemyPointSupported(game, enemy.WorldFeet(game.Map), (float)enemy.CollisionRadius);
    }

    private bool EnemyPointSupported(CityGame game, Vector3 feet, float radius)
    {
        float ground = Ground(game, new(feet.X, feet.Z));
        if (Math.Abs(feet.Y - ground) < .08f)
            return EnemyGroundClear(game, feet.X, feet.Z, radius, approachingWall: true) &&
                !GroundBlocked(new(feet.X, feet.Z), radius);
        for (int i = 0; i < 9; i++)
        {
            Vector2 point = new(feet.X, feet.Z);
            if (i > 0) point += new Vector2(MathF.Cos(i * MathF.Tau / 8),
                MathF.Sin(i * MathF.Tau / 8)) * (radius * .95f);
            if (!WallsNear(point, radius + WallDamageLayout.WalkwayWidth).Any(w =>
                SupportsWallWalk(w) && WallDamageLayout.ContainsWalkway(w, point.X, point.Y) &&
                Math.Abs(WallDamageLayout.GroundHeight(w, game.Map) +
                    WallDamageLayout.WalkHeight(w) - feet.Y) < .12f)) return false;
        }
        return true;
    }

    internal bool EnemyWalkLink(CityGame game, SiegeEnemy enemy, Vector3 a, Vector3 b)
    {
        if (Math.Abs(a.Y - b.Y) > .18f || game.HeroCollision is not { } collision) return false;
        float radius = (float)enemy.CollisionRadius, height = WorldScale.Feet((float)enemy.HeightFeet);
        var moved = collision.Move(a, b - a, radius, height);
        if (Vector3.Distance(moved.Feet, b) > .04f) return false;
        return EnemyWalkSupportClear(game, a, b, radius);
    }

    private bool EnemyWalkSupportClear(CityGame game, Vector3 a, Vector3 b, float radius)
    {
        if (Math.Abs(a.Y - b.Y) > .18f) return false;
        if (!EnemyPointSupported(game, a, radius) || !EnemyPointSupported(game, b, radius) ||
            !EnemyPointSupported(game, (a + b) * .5f, radius)) return false;
        int samples = Math.Max(1, (int)Math.Ceiling(Vector3.Distance(a, b) / .2f));
        for (int i = 1; i < samples; i++)
            if (!EnemyPointSupported(game, Vector3.Lerp(a, b, i / (float)samples), radius)) return false;
        return true;
    }

    private bool TryEnemyHeroApproach(CityGame game, SiegeEnemy enemy, HeroState hero, out Vector3 approach)
    {
        approach = hero.Position;
        if (game.HeroCollision is not { } collision) return false;
        float radius = (float)enemy.CollisionRadius, height = WorldScale.Feet((float)enemy.HeightFeet);
        bool Clear(Vector3 point) => Vector2.Distance(new(point.X, point.Z), new(hero.X, hero.Z)) <= MeleeDistance(enemy) &&
            EnemyPointSupported(game, point, radius) && collision.Contains(point, radius, height) &&
            !collision.Obstructed(point + Vector3.UnitY * (height * .6f),
                hero.Position + Vector3.UnitY * HeroCombatGeometry.BladeHeight);
        if (enemy.TraversalApproach is { } retained && enemy.TraversalApproachTopology == _topologyRevision &&
            Vector3.DistanceSquared(enemy.TraversalApproachHero, hero.Position) < .04f && Clear(retained))
        { approach = retained; return true; }
        var landings = HeroLadders(game).Where(l => l.SupportsBody(radius, height))
            .SelectMany(l => new[] { l.TopLanding, EnemyBottomLanding(l, radius) })
            .Where(p => Math.Abs(p.Y - hero.Y) < .18f)
            .OrderBy(p => Vector3.DistanceSquared(p, hero.Position));
        Vector3 anchor = landings.FirstOrDefault(enemy.WorldFeet(game.Map));
        Vector2 direction = new(anchor.X - hero.X, anchor.Z - hero.Z);
        direction = direction.LengthSquared() > 1e-8f ? Vector2.Normalize(direction) : Vector2.UnitX;
        float standOff = enemy.Kind == SiegeEnemyKind.Orc ? EnemyContactGeometry.OrcHeroStandOff :
            (float)Math.Max(enemy.CollisionRadius + HeroState.Radius, MeleeDistance(enemy) - .1);
        ReadOnlySpan<float> angles = [0, MathF.PI / 4, -MathF.PI / 4, MathF.PI / 2, -MathF.PI / 2,
            MathF.PI * .75f, -MathF.PI * .75f, MathF.PI];
        foreach (float angle in angles)
        {
            float c = MathF.Cos(angle), s = MathF.Sin(angle);
            Vector2 offset = new(direction.X * c - direction.Y * s, direction.X * s + direction.Y * c);
            Vector3 point = new(hero.X + offset.X * standOff, hero.Y + .001f, hero.Z + offset.Y * standOff);
            if (!Clear(point)) continue;
            approach = point;
            enemy.TraversalApproach = point;
            enemy.TraversalApproachHero = hero.Position;
            enemy.TraversalApproachTopology = _topologyRevision;
            return true;
        }
        enemy.TraversalApproach = null;
        return false;
    }

    private List<EnemyTraversalStep>? EnemyLadderPlan(CityGame game, SiegeEnemy enemy, Vector3 target, bool descend,
        out bool pending)
    {
        long began = Stopwatch.GetTimestamp();
        int probes = 0, operations = 0;
        pending = false;
        EnemyTraversalPlanningPasses++;
        try
        {
            if (!descend && !EnemyPointSupported(game, target, (float)enemy.CollisionRadius))
            {
                enemy.TraversalSearch = null;
                return null;
            }
            if (enemy.TraversalSearch is null)
            {
                float radius = (float)enemy.CollisionRadius, height = WorldScale.Feet((float)enemy.HeightFeet);
                var links = HeroLadders(game).Where(l => l.SupportsBody(radius, height)).ToArray();
                if (links.Length == 0) return null;
                enemy.TraversalSearch = new(links, enemy.WorldFeet(game.Map), target, descend, radius);
                EnemyTraversalSearchesStarted++;
            }
            var search = enemy.TraversalSearch;
            bool Walk(Vector3 a, Vector3 b)
            {
                if (Math.Abs(a.Y - b.Y) > .18f) return false;
                if (!EnemyWalkSupportClear(game, a, b, (float)enemy.CollisionRadius)) return false;
                probes++;
                long started = Stopwatch.GetTimestamp();
                bool result = game.HeroCollision is { } collision &&
                    Vector3.Distance(collision.Move(a, b - a, (float)enemy.CollisionRadius,
                        WorldScale.Feet((float)enemy.HeightFeet)).Feet, b) <= .04f;
                EnemyTraversalWalkProbes++;
                EnemyTraversalWalkProbeWorstMilliseconds = Math.Max(EnemyTraversalWalkProbeWorstMilliseconds,
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                return result;
            }
            if (!search.DirectChecked)
            {
                search.DirectChecked = true;
                if (!descend && Walk(search.Start, target))
                {
                    enemy.TraversalSearch = null;
                    return [new(target)];
                }
            }
            while (!search.Finished && probes < EnemyTraversalProbesPerPass && operations++ < 256 &&
                Stopwatch.GetElapsedTime(began).TotalMilliseconds < 2)
            {
                if (search.Seed < search.Points.Length)
                {
                    int seed = search.Seed++;
                    if (Walk(search.Start, search.Points[seed]))
                    { search.Previous[seed] = -1; search.Enqueue(seed); }
                    continue;
                }
                if (search.Current < 0)
                {
                    if (!search.Queue.TryDequeue(out search.Current, out _)) { search.Finished = true; break; }
                    search.Edge = -1;
                }
                int current = search.Current;
                if (search.Edge < 0)
                {
                    search.Edge = 0;
                    if (descend ? search.Links[current / 2].LowerWallId is null && current % 2 == 0 :
                        Walk(search.Points[current], target))
                    { search.Goal = current; search.Finished = true; break; }
                    int other = current ^ 1;
                    if (search.Previous[other] == -2)
                    { search.Previous[other] = current; search.Enqueue(other); }
                    continue;
                }
                if (search.Edge >= search.Points.Length) { search.Current = -1; continue; }
                int edge = search.Edge++;
                if (search.Previous[edge] != -2 ||
                    Math.Abs(search.Points[current].Y - search.Points[edge].Y) > .18f) continue;
                var key = (From: search.Points[current], To: search.Points[edge]);
                if (enemy.TraversalConnections.TryGetValue(key, out bool connected))
                    EnemyTraversalConnectionCacheHits++;
                else
                {
                    connected = Walk(key.From, key.To);
                    if (enemy.TraversalConnections.Count >= 4096) enemy.TraversalConnections = new();
                    enemy.TraversalConnections[key] = connected;
                }
                if (connected) { search.Previous[edge] = current; search.Enqueue(edge); }
            }
            if (!search.Finished) { pending = true; return null; }
            enemy.TraversalSearch = null;
            if (search.Goal < 0) return null;
            var nodes = new List<int>();
            for (int node = search.Goal; node >= 0; node = search.Previous[node]) nodes.Add(node);
            nodes.Reverse();
            var plan = new List<EnemyTraversalStep>();
            for (int i = 0; i < nodes.Count; i++)
            {
                int node = nodes[i];
                if (i > 0 && (nodes[i - 1] ^ 1) == node)
                {
                    var link = search.Links[node / 2];
                    plan.Add(new(link.At(node % 2 == 0 ? 1 : 0, (float)enemy.CollisionRadius),
                        link.WallId, link.Slot, node % 2 == 0));
                }
                plan.Add(new(search.Points[node]));
            }
            return plan;
        }
        finally
        {
            double elapsed = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            EnemyTraversalPlanningMilliseconds += elapsed;
            EnemyTraversalPlanningWorstMilliseconds = Math.Max(EnemyTraversalPlanningWorstMilliseconds, elapsed);
        }
    }

    private bool AdvanceEnemyTraversal(CityGame game, SiegeEnemy enemy, HeroState? hero)
    {
        if (game.HeroCollision is not { } collision)
            return enemy.IsClimbing || enemy.Elevation > .01f;
        Vector3 feet = enemy.WorldFeet(game.Map);
        float radius = (float)enemy.CollisionRadius, height = WorldScale.Feet((float)enemy.HeightFeet);
        float travel = (float)(StepSeconds * enemy.Definition.MovementSpeed(enemy.Tier));
        var links = HeroLadders(game);
        if (enemy.IsClimbing)
        {
            OrcCombatAnimation.Stop(enemy);
            var link = links.FirstOrDefault(l => l.WallId == enemy.LadderWallId && l.Slot == enemy.LadderSlot);
            if (link.WallId == 0 || !LadderSupported(game, link) || !link.SupportsBody(radius, height))
            {
                enemy.LadderWallId = null;
                enemy.TraversalPlan = null;
            }
            else
            {
                if (enemy.LadderMounting)
                {
                    Vector3 axis = link.At(enemy.LadderDescending ? 1 : 0, radius);
                    Vector3 delta = axis - feet;
                    Vector3 mount = feet + (delta.Length() <= travel ? delta : Vector3.Normalize(delta) * travel);
                    if (!LadderLaneClear(game, link, mount, radius, height, enemy.Id) ||
                        Vector3.Distance(collision.Move(feet, mount - feet, radius, height).Feet, mount) > .04f)
                        return true;
                    SetEnemyFeet(game, enemy, mount);
                    if (Vector3.Distance(mount, axis) < .02f) enemy.LadderMounting = false;
                    return true;
                }
                bool enteringAxis = enemy.LadderProgress is > 0 and < 1 ||
                    enemy.LadderDescending && enemy.LadderProgress == 1 ||
                    !enemy.LadderDescending && enemy.LadderProgress == 0;
                Vector3 alignment = link.At(enemy.LadderProgress, radius) - feet;
                alignment.Y = 0;
                if (enteringAxis && alignment.LengthSquared() > .000004f)
                {
                    if (alignment.Length() > travel) alignment = Vector3.Normalize(alignment) * travel;
                    Vector3 aligned = feet + alignment;
                    if (LadderLaneClear(game, link, aligned, radius, height, enemy.Id) &&
                        Vector3.Distance(collision.Move(feet, alignment, radius, height).Feet, aligned) < .002f)
                        SetEnemyFeet(game, enemy, aligned);
                    return true;
                }
                float next = Math.Clamp(enemy.LadderProgress + (enemy.LadderDescending ? -1 : 1) *
                    (float)(SettlementDefender.ClimbSpeed * StepSeconds) /
                    Math.Max(.01f, Vector3.Distance(link.Bottom, link.Top)), 0, 1);
                Vector3 destination = link.At(next, radius);
                bool dismounting = enemy.LadderProgress == next && next is 0 or 1;
                if (dismounting) destination = feet;
                if (!LadderLaneClear(game, link, destination, radius, height, enemy.Id) ||
                    Vector3.Distance(collision.Move(feet, destination - feet, radius, height).Feet, destination) > .04f)
                    return true;
                SetEnemyFeet(game, enemy, destination);
                enemy.LadderProgress = next;
                if (next is > 0 and < 1) return true;
                var landing = next == 0 ? EnemyBottomLanding(link, radius) : link.TopLanding;
                if (!LadderLaneClear(game, link, landing, radius, height, enemy.Id) ||
                    Vector3.Distance(collision.Move(destination, landing - destination, radius, height).Feet, landing) > .04f)
                    return true;
                // Walk the dismount; a landing is not a teleport destination.
                Vector3 step = landing - destination;
                if (step.Length() > travel) step = Vector3.Normalize(step) * travel;
                SetEnemyFeet(game, enemy, destination + step);
                if (Vector3.Distance(destination + step, landing) > .02f) return true;
                enemy.LadderWallId = null;
                enemy.TraversalPlan = null;
                return true;
            }
        }
        if (enemy.Elevation > .01f && !EnemyPointSupported(game, feet, radius))
        {
            OrcCombatAnimation.Stop(enemy);
            enemy.TraversalPlan = null;
            enemy.FallVelocity -= (float)(9.8 * StepSeconds);
            var moved = collision.Move(feet, Vector3.UnitY * enemy.FallVelocity * (float)StepSeconds, radius, height);
            SetEnemyFeet(game, enemy, moved.Feet);
            if (moved.Grounded) enemy.FallVelocity = 0;
            return true;
        }
        if (hero is not null && Math.Abs(hero.Y - feet.Y) < .25f && !hero.IsClimbing)
        {
            float distance = Vector2.Distance(new(feet.X, feet.Z), new(hero.X, hero.Z));
            if (distance <= MeleeDistance(enemy))
            {
                if (enemy.Kind == SiegeEnemyKind.Orc)
                    AdvanceHeroOrcContact(game, enemy, hero, feet + Vector3.UnitY * (height * .6f));
                else
                {
                    enemy.AttackCooldown = Math.Max(0, enemy.AttackCooldown - StepSeconds);
                    if (enemy.AttackCooldown <= 1e-8 &&
                        !collision.Obstructed(feet + Vector3.UnitY * (height * .6f),
                            hero.Position + Vector3.UnitY * HeroCombatGeometry.BladeHeight))
                    {
                        game.HurtHero(enemy.Definition.AttackDamage(enemy.Tier), feet + Vector3.UnitY * (height * .6f));
                        enemy.AttackCooldown = enemy.Definition.AttackIntervalSeconds;
                    }
                }
                return true;
            }
            if (TryEnemyHeroApproach(game, enemy, hero, out var closeApproach) &&
                EnemyWalkLink(game, enemy, feet, closeApproach))
            {
                OrcCombatAnimation.Stop(enemy);
                var delta = closeApproach - feet;
                float amount = Math.Min(travel, delta.Length());
                if (amount < .001f) return true;
                var next = feet + Vector3.Normalize(delta) * amount;
                if (EnemyTraversalBodyClear(game, enemy, next)) SetEnemyFeet(game, enemy, next);
                return true;
            }
        }
        if (hero is null && enemy.Elevation < .01f) return false;
        OrcCombatAnimation.Stop(enemy);
        bool descend = hero is null || hero.Y < feet.Y - .3f;
        Vector3 target = hero?.Position ?? feet with { Y = Ground(game, new(feet.X, feet.Z)) };
        if (hero is { IsClimbing: false } && TryEnemyHeroApproach(game, enemy, hero, out var meleeApproach))
            target = meleeApproach;
        if (hero is { IsClimbing: true })
        {
            var occupied = links.FirstOrDefault(l => l.WallId == hero.LadderWallId && l.Slot == hero.LadderSlot);
            if (occupied.WallId != 0)
            {
                var bottomLanding = EnemyBottomLanding(occupied, radius);
                target = Math.Abs(feet.Y - bottomLanding.Y) <= Math.Abs(feet.Y - occupied.TopLanding.Y)
                    ? bottomLanding : occupied.TopLanding;
                descend = target.Y < feet.Y - .3f;
                if (Vector3.Distance(feet, target) < .03f) return true;
            }
        }
        enemy.TraversalRetry = Math.Max(0, enemy.TraversalRetry - StepSeconds);
        var linkHash = new HashCode();
        foreach (var link in links) linkHash.Add(link);
        int ladderSignature = linkHash.ToHashCode();
        bool ladderChanged = enemy.TraversalTopology != _topologyRevision ||
            enemy.TraversalLadderSignature != ladderSignature;
        bool packetChanged = enemy.TraversalMapVersion != game.MapVersion || enemy.TraversalCollisionVersion != collision.Version ||
            !ReferenceEquals(enemy.TraversalCollisionWorld, collision);
        if (ladderChanged || Vector3.DistanceSquared(target, enemy.TraversalTarget) > 1)
        {
            enemy.TraversalSearch = null;
            enemy.TraversalPlan = null;
        }
        if (ladderChanged || packetChanged) enemy.TraversalConnections = new();
        // A publication may replace an equivalent packet while a bounded search is in flight.
        // Keep its frontier and validate movement against the current packet, not its revision number.
        enemy.TraversalTopology = _topologyRevision;
        enemy.TraversalLadderSignature = ladderSignature;
        enemy.TraversalMapVersion = game.MapVersion;
        enemy.TraversalCollisionVersion = collision.Version;
        enemy.TraversalCollisionWorld = collision;
        if (enemy.TraversalPlan is null)
        {
            if (enemy.TraversalRetry > 0 && enemy.TraversalSearch is null)
                return enemy.Elevation > .01f || !enemy.Definition.IsTroll;
            enemy.TraversalPlan = EnemyLadderPlan(game, enemy, target, descend, out bool pending);
            enemy.TraversalTarget = target;
            if (pending) return true;
            enemy.TraversalRetry = .6;
        }
        if (enemy.TraversalPlan is not { Count: > 0 } plan)
            return enemy.Elevation > .01f;
        var waypoint = plan[0];
        Vector3 deltaPoint = waypoint.Point - feet;
        if (waypoint.WallId is { } mountingWall && deltaPoint.Length() > .025f)
        {
            var link = links.FirstOrDefault(l => l.WallId == mountingWall && l.Slot == waypoint.Slot);
            if (link.WallId == 0 || !LadderLaneClear(game, link, feet, radius, height, enemy.Id)) return true;
            enemy.LadderWallId = mountingWall;
            enemy.LadderSlot = waypoint.Slot;
            enemy.LadderDescending = waypoint.Down;
            enemy.LadderProgress = waypoint.Down ? 1 : 0;
            enemy.LadderMounting = true;
            plan.RemoveAt(0);
            return true;
        }
        if (deltaPoint.Length() > .025f)
        {
            Vector3 destination = feet + Vector3.Normalize(deltaPoint) * Math.Min(travel, deltaPoint.Length());
            if (EnemyTraversalBodyClear(game, enemy, destination))
            {
                if (Vector3.Distance(collision.Move(feet, destination - feet, radius, height).Feet, destination) < .04f)
                    SetEnemyFeet(game, enemy, destination);
                else
                {
                    enemy.TraversalPlan = null;
                    enemy.TraversalSearch = null;
                    enemy.TraversalConnections = new();
                    enemy.TraversalRetry = .6;
                }
            }
            return true;
        }
        if (waypoint.WallId is { } wallId)
        {
            var link = links.FirstOrDefault(l => l.WallId == wallId && l.Slot == waypoint.Slot);
            if (link.WallId == 0 || !LadderLaneClear(game, link, feet, radius, height, enemy.Id)) return true;
            enemy.LadderWallId = wallId;
            enemy.LadderSlot = waypoint.Slot;
            enemy.LadderDescending = waypoint.Down;
            enemy.LadderProgress = waypoint.Down ? 1 : 0;
        }
        plan.RemoveAt(0);
        if (plan.Count == 0) enemy.TraversalPlan = null;
        return true;
    }

    private bool EnemyTraversalBodyClear(CityGame game, SiegeEnemy enemy, Vector3 feet)
    {
        float height = WorldScale.Feet((float)enemy.HeightFeet), radius = (float)enemy.CollisionRadius;
        if (game.Hero is { Incapacitated: false } hero && feet.Y < hero.Y + HeroState.Height &&
            feet.Y + height > hero.Y && Vector2.Distance(new(feet.X, feet.Z), new(hero.X, hero.Z)) <
                radius + HeroState.Radius) return false;
        if (DefenderList.Any(unit => unit.Health > 0 &&
            Ground(game, new((float)unit.X, (float)unit.Y)) + unit.Elevation < feet.Y + height &&
            Ground(game, new((float)unit.X, (float)unit.Y)) + unit.Elevation + WorldScale.HumanHeight > feet.Y &&
            Vector2.Distance(new(feet.X, feet.Z), new((float)unit.X, (float)unit.Y)) <
                radius + WorldScale.HumanRadius)) return false;
        return EnemyList.All(other => other.Id == enemy.Id || other.Health <= 0 ||
            other.WorldFeet(game.Map).Y + WorldScale.Feet((float)other.HeightFeet) <= feet.Y ||
            other.WorldFeet(game.Map).Y >= feet.Y + height ||
            Vector2.Distance(new(feet.X, feet.Z), new((float)other.X, (float)other.Y)) >= radius + other.CollisionRadius);
    }

    private static void SetEnemyFeet(CityGame game, SiegeEnemy enemy, Vector3 feet)
    {
        enemy.WalkDistance += Vector2.Distance(new((float)enemy.X, (float)enemy.Y), new(feet.X, feet.Z));
        enemy.X = feet.X; enemy.Y = feet.Z;
        enemy.Elevation = Math.Max(0, feet.Y - Ground(game, new(feet.X, feet.Z)));
    }

    private static Vector3 EnemyBottomLanding(LadderLink link, float radius) =>
        link.BottomLanding + link.At(0, radius) - link.Bottom;
}
