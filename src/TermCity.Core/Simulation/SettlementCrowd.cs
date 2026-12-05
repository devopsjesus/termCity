using TermCity.Core.Util;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed partial class SettlementState
{
    private const int CrowdSpawnDistance = 6;
    private readonly List<SiegeEnemy> _movementOrder = [];

    private bool EnemySpawnClear(CityGame game, double x, double y, double radius) =>
        EnemyGroundClear(game, x, y, radius) && DefenderList.All(unit => unit.Elevation >= 0.3f ||
            Math.Pow(unit.X - x, 2) + Math.Pow(unit.Y - y, 2) >= Math.Pow(radius + WorldScale.HumanRadius, 2));

    private bool EnemyGroundClear(CityGame game, double x, double y, double radius, bool approachingWall = false)
    {
        for (int cy = (int)Math.Floor(y - radius); cy <= (int)Math.Floor(y + radius); cy++)
            for (int cx = (int)Math.Floor(x - radius); cx <= (int)Math.Floor(x + radius); cx++)
            {
                double dx = Math.Max(Math.Max(cx - x, 0), x - cx - 1);
                double dy = Math.Max(Math.Max(cy - y, 0), y - cy - 1);
                if (dx * dx + dy * dy >= radius * radius - 1e-8) continue;
                if (!game.Map.InBounds(cx, cy) || !game.Map.TerrainAt(cx, cy).Buildable ||
                    game.Map.BuildingAt(cx, cy) is not null) return false;
                if (game.Config.CaveScouting && game.Map.FeatureAt(cx, cy) is not null &&
                    TerrainSprite.NaturalFeatureVisible(game, cx, cy)) return false;
            }
        // Routes end inside a wall; movement stops earlier at physical melee contact.
        if (approachingWall) return true;
        return !GroundBlocked(new((float)x, (float)y), radius, allowGates: false);
    }

    private (List<Pos> Spawns, Dictionary<Pos, Pos> Previous) BuildCrowdRoutes(CityGame game, double radius = 0)
    {
        var previous = new Dictionary<Pos, Pos>();
        var distance = new Dictionary<Pos, int>();
        var queue = new Queue<Pos>();
        foreach (var wall in WallList.Where(w => OuterBarrier(w) &&
            game.Map.TerrainAt(w.Cell.X, w.Cell.Y).Buildable))
        {
            distance[wall.Cell] = 0;
            queue.Enqueue(wall.Cell);
        }
        var spawns = new List<Pos>();
        while (queue.TryDequeue(out var cell))
        {
            int d = distance[cell];
            if (d >= CrowdSpawnDistance) spawns.Add(cell);
            if (d >= 12) continue;
            foreach (var next in Neighbors(cell))
            {
                if (distance.ContainsKey(next) || !game.Map.InBounds(next) || EstablishedAt(next) ||
                    !game.Map.TerrainAt(next.X, next.Y).Buildable || game.Map.BuildingAt(next.X, next.Y) is not null ||
                    (game.Config.CaveScouting ? !CrowdApproachEdgeClear(game, next, cell, radius) :
                        radius > 0 && !EnemyGroundClear(game, next.X + .5, next.Y + .5, radius,
                            approachingWall: true))) continue;
                previous[next] = cell;
                distance[next] = d + 1;
                queue.Enqueue(next);
            }
        }
        if (spawns.Count == 0) spawns.AddRange(previous.Keys);
        return (spawns, previous);
    }

    private bool CrowdApproachEdgeClear(CityGame game, Pos from, Pos to, double radius)
    {
        double clearance = radius > 0 ? radius : SiegeEnemies.Goblin.CollisionRadius(1);
        for (int sample = 0; sample <= 4; sample++)
        {
            double t = sample / 4d;
            if (!EnemyGroundClear(game, from.X + .5 + (to.X - from.X) * t,
                from.Y + .5 + (to.Y - from.Y) * t, clearance, approachingWall: true)) return false;
        }
        return true;
    }

    private static List<Pos> CrowdRoute(Pos spawn, Dictionary<Pos, Pos> previous)
    {
        var route = new List<Pos>();
        while (previous.TryGetValue(spawn, out var next))
        {
            route.Add(next);
            spawn = next;
        }
        return route;
    }

    private static List<Pos> ChooseCrowdSpawns(List<Pos> candidates, int count, int tier, int wave,
        SiegeEnemyKind kind = SiegeEnemyKind.Goblin, Dictionary<Pos, Pos>? approachRoutes = null)
    {
        var selected = new List<Pos>(count);
        double diameter = SiegeEnemies.Get(kind).CollisionRadius(tier) * 2;
        var routeDepths = kind == SiegeEnemyKind.Orc && approachRoutes is not null
            ? candidates.ToDictionary(cell => cell, cell => CrowdRoute(cell, approachRoutes).Count) : null;
        var depths = routeDepths?.Values.Distinct().Order().ToArray() ?? [];
        for (int n = 0; n < count && candidates.Count > 0; n++)
        {
            int offset = (int)(((long)wave * 37 + n * 97) % candidates.Count);
            bool found = false;
            int depth = depths.Length > 0 ? depths[(wave + n) % depths.Length] : -1;
            // Orcs occupy successive approach depths; only fall back when a depth has no free body-sized slot.
            for (int pass = 0; pass < (depth >= 0 ? 2 : 1) && !found; pass++)
            for (int probe = 0; probe < candidates.Count; probe++)
            {
                var cell = candidates[(offset + probe) % candidates.Count];
                if (pass == 0 && depth >= 0 && routeDepths![cell] != depth) continue;
                bool free = true;
                foreach (var placed in selected)
                    if (Math.Pow(cell.X - placed.X, 2) + Math.Pow(cell.Y - placed.Y, 2) < diameter * diameter)
                    {
                        free = false;
                        break;
                    }
                if (!free) continue;
                selected.Add(cell);
                found = true;
                break;
            }
            if (!found) break;
        }
        return selected;
    }

    private void PrepareCrowdMovement()
    {
        foreach (var goblin in EnemyList)
        {
            goblin.PreviousX = goblin.X;
            goblin.PreviousY = goblin.Y;
            goblin.PreviousWalkDistance = goblin.WalkDistance;
            goblin.MotionInitialized = true;
        }
        _movementOrder.Clear();
        _movementOrder.AddRange(EnemyList);
        _movementOrder.Sort((a, b) =>
        {
            int distance = RaidMovementOrder(a).CompareTo(RaidMovementOrder(b));
            return distance != 0 ? distance : a.Id.CompareTo(b.Id);
        });
    }

    private static double RemainingRoute(SiegeEnemy goblin)
    {
        var next = goblin.Route[goblin.RouteIndex];
        return goblin.Route.Count - goblin.RouteIndex - 1 +
            Math.Abs(goblin.X - next.X - 0.5) + Math.Abs(goblin.Y - next.Y - 0.5);
    }

    private bool CrowdStepIsFree(SiegeEnemy moving, double x, double y)
    {
        foreach (var other in EnemyList)
        {
            if (ReferenceEquals(moving, other) || other.Health <= 0) continue;
            if (AttachedMap is { } map && (moving.Elevation > .01f || other.Elevation > .01f))
            {
                float movingY = moving.WorldFeet(map).Y, otherY = other.WorldFeet(map).Y;
                if (movingY >= otherY + WorldScale.Feet((float)other.HeightFeet) ||
                    otherY >= movingY + WorldScale.Feet((float)moving.HeightFeet)) continue;
            }
            double radius = moving.CollisionRadius + other.CollisionRadius + 1e-6;
            double dx = moving.PreviousX - other.PreviousX, dy = moving.PreviousY - other.PreviousY;
            double vx = x - moving.PreviousX - (other.X - other.PreviousX);
            double vy = y - moving.PreviousY - (other.Y - other.PreviousY);
            double length = vx * vx + vy * vy;
            double time = length > 1e-12 ? Math.Clamp(-(dx * vx + dy * vy) / length, 0, 1) : 0;
            if (Math.Pow(dx + vx * time, 2) + Math.Pow(dy + vy * time, 2) + 1e-10 < radius * radius)
                return false;
        }
        return true;
    }

    private bool CrowdGroundStepClear(CityGame game, SiegeEnemy goblin, double px, double py, bool retreating)
    {
        if (!EnemyGroundClear(game, px, py, goblin.CollisionRadius, approachingWall: retreating)) return false;
        if (!retreating) return true;
        double radiusSquared = goblin.CollisionRadius * goblin.CollisionRadius;
        foreach (var wall in WallsNear(new((float)px, (float)py), (float)goblin.CollisionRadius + .4f))
        {
            if (wall.Health <= 0) continue;
            var before = WallAttackPoint(wall, goblin.X, goblin.Y);
            var after = WallAttackPoint(wall, px, py);
            double oldDistance = Math.Pow(goblin.X - before.X, 2) + Math.Pow(goblin.Y - before.Y, 2);
            double newDistance = Math.Pow(px - after.X, 2) + Math.Pow(py - after.Y, 2);
            // Existing close-contact saves may overlap a wall; allow only outward escape, never deeper entry.
            if (newDistance + 1e-8 < Math.Min(oldDistance, radiusSquared)) return false;
        }
        return true;
    }

    private void MoveCrowdMember(CityGame game, SiegeEnemy goblin, double x, double y, bool retreating = false)
    {
        double fraction = 1;
        if (!CrowdStepIsFree(goblin, x, y) || !CrowdGroundStepClear(game, goblin, x, y, retreating))
        {
            double low = 0, high = 1;
            for (int n = 0; n < 12; n++)
            {
                double middle = (low + high) / 2;
                double px = goblin.X + (x - goblin.X) * middle, py = goblin.Y + (y - goblin.Y) * middle;
                if (CrowdStepIsFree(goblin, px, py) && CrowdGroundStepClear(game, goblin, px, py, retreating)) low = middle;
                else high = middle;
            }
            fraction = low;
        }
        goblin.X += (x - goblin.X) * fraction;
        goblin.Y += (y - goblin.Y) * fraction;
        goblin.WalkDistance += Math.Sqrt(Math.Pow(goblin.X - goblin.PreviousX, 2) +
            Math.Pow(goblin.Y - goblin.PreviousY, 2));
    }

    private bool RerouteBlockedGoblin(CityGame game, SiegeEnemy goblin, int searchDepth = MaximumRouteLength - 1,
        HashSet<Pos>? reservedFrontage = null)
    {
        bool ClearSegment(double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, length = dx * dx + dy * dy;
            foreach (var other in EnemyList)
            {
                if (other == goblin || other.Health <= 0 || other.Elevation > .3f) continue;
                double t = length > 1e-12 ? Math.Clamp(((other.X - ax) * dx + (other.Y - ay) * dy) / length, 0, 1) : 0;
                double radius = goblin.CollisionRadius + other.CollisionRadius + 1e-6;
                if (Math.Pow(ax + dx * t - other.X, 2) + Math.Pow(ay + dy * t - other.Y, 2) + 1e-10 < radius * radius)
                    return false;
            }
            int samples = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(length) / .125));
            for (int sample = 0; sample <= samples; sample++)
            {
                double x = ax + dx * sample / samples, y = ay + dy * sample / samples;
                if (!EnemyGroundClear(game, x, y, goblin.CollisionRadius) ||
                    Math.Abs(TerrainSprite.Elevation(game.Map, (int)ax, (int)ay) -
                        TerrainSprite.Elevation(game.Map, (int)x, (int)y)) > .18f) return false;
                if (Cave is null || game.Config.CaveScouting) continue;
                for (int cy = (int)Math.Floor(y - goblin.CollisionRadius); cy <= (int)Math.Floor(y + goblin.CollisionRadius); cy++)
                    for (int cx = (int)Math.Floor(x - goblin.CollisionRadius); cx <= (int)Math.Floor(x + goblin.CollisionRadius); cx++)
                        if (game.Map.InBounds(cx, cy) && game.Map.FeatureAt(cx, cy) is not null &&
                            TerrainSprite.NaturalFeatureVisible(game, cx, cy)) return false;
            }
            return true;
        }
        bool Exterior(Pos p) => game.Map.InBounds(p) && !EstablishedAt(p) &&
            EnemyGroundClear(game, p.X + 0.5, p.Y + 0.5, goblin.CollisionRadius);
        var current = new Pos((int)goblin.X, (int)goblin.Y);
        var starts = Neighbors(current).Prepend(current)
            .Where(p => Exterior(p) && Math.Abs(goblin.X - p.X - 0.5) + Math.Abs(goblin.Y - p.Y - 0.5) <= 1.000001 &&
                (Math.Abs(goblin.X - p.X - 0.5) < 1e-6 || Math.Abs(goblin.Y - p.Y - 0.5) < 1e-6) &&
                ClearSegment(goblin.X, goblin.Y, p.X + 0.5, p.Y + 0.5))
            .OrderBy(p => Math.Abs(goblin.X - p.X - .5) + Math.Abs(goblin.Y - p.Y - .5));
        var previous = new Dictionary<Pos, Pos>();
        var distances = new Dictionary<Pos, int>();
        var queue = new Queue<Pos>();
        double reach = goblin.Kind == SiegeEnemyKind.Orc ? OrcCombatAnimation.WallReach : goblin.CollisionRadius + .35;
        var probe = new SiegeEnemy { Kind = goblin.Kind, Tier = goblin.Tier, AppearanceSeed = goblin.AppearanceSeed };
        foreach (var start in starts)
            if (distances.TryAdd(start, 1)) queue.Enqueue(start);
        while (queue.TryDequeue(out var cell))
        {
            int distance = distances[cell];
            foreach (var wall in WallsNear(new(cell.X + .5f, cell.Y + .5f), (float)reach + 1.5f)
                .OrderBy(w => w.Id))
            {
                if (wall.Health <= 0 || wall.IsGateWing || !OuterBarrier(wall) ||
                    reservedFrontage?.Contains(wall.Cell) == true ||
                    cell.X != wall.Cell.X && cell.Y != wall.Cell.Y ||
                    RallyMember(goblin) is null && goblin.Kind == SiegeEnemyKind.Orc && goblin.Id <= FirstAssaultLastOrcId &&
                        FirstAssaultSide is { } side && SideOf(wall.Cell) != side) continue;
                double ax = cell.X + .5, ay = cell.Y + .5;
                double dx = wall.Cell.X - cell.X, dy = wall.Cell.Y - cell.Y;
                double length = Math.Sqrt(dx * dx + dy * dy);
                double previousX = ax, previousY = ay;
                bool contact = false;
                for (double travel = 0; travel <= length; travel += .0625)
                {
                    probe.X = ax + dx / Math.Max(length, 1e-8) * travel;
                    probe.Y = ay + dy / Math.Max(length, 1e-8) * travel;
                    if (!ClearSegment(previousX, previousY, probe.X, probe.Y)) break;
                    previousX = probe.X;
                    previousY = probe.Y;
                    if (AttackableWall(probe, checkCrowd: false) is not { } target) continue;
                    if (reservedFrontage?.Contains(target.Cell) == true) break;
                    if (goblin.Kind == SiegeEnemyKind.Orc &&
                        System.Numerics.Vector2.Distance(new((float)probe.X, (float)probe.Y),
                            WallAttackPoint(target, probe.X, probe.Y)) < OrcCombatAnimation.WallStandOff) break;
                    contact = true;
                    break;
                }
                if (!contact) continue;
                var route = new List<Pos> { cell };
                var cursor = cell;
                while (previous.TryGetValue(cursor, out var from)) { route.Add(from); cursor = from; }
                route.Reverse();
                var terminal = cell;
                while (terminal != wall.Cell)
                {
                    terminal = terminal.Offset(Math.Sign(wall.Cell.X - terminal.X), Math.Sign(wall.Cell.Y - terminal.Y));
                    route.Add(terminal);
                }
                if (route.Count > (game.Config.CaveScouting ? MaximumCaveRouteLength : MaximumRouteLength)) continue;
                goblin.Route = route;
                goblin.RouteIndex = 0;
                return true;
            }
            foreach (var next in Neighbors(cell))
            {
                if (distance >= searchDepth || distances.ContainsKey(next) || !Exterior(next) ||
                    !ClearSegment(cell.X + 0.5, cell.Y + 0.5, next.X + 0.5, next.Y + 0.5)) continue;
                previous.Add(next, cell);
                distances.Add(next, distance + 1);
                queue.Enqueue(next);
            }
        }
        return false;
    }

    private HashSet<Pos> ReservedRaidFrontage(SiegeEnemy enemy)
    {
        var reserved = new HashSet<Pos>();
        double remaining = RemainingRoute(enemy);
        foreach (var other in EnemyList)
        {
            if (other == enemy || other.Health <= 0 || IsCaveScout(other.Id) || other.PursuingHero ||
                RemainingRoute(other) > 18 || WallAt(other.Route[^1]) is not { Health: > 0 } wall) continue;
            double ahead = RemainingRoute(other);
            if (ahead < remaining || ahead == remaining && other.Id < enemy.Id)
            {
                reserved.Add(wall.Cell);
                if (AttackableWall(other) is { } contact) reserved.Add(contact.Cell);
            }
        }
        return reserved;
    }

    internal void SeparateLoadedCrowd(CityGame game)
    {
        var placed = new List<SiegeEnemy>(EnemyList.Count);
        Dictionary<Pos, Pos>? routes = null;
        foreach (var goblin in EnemyList.OrderBy(unit => unit.Id))
        {
            bool Free(double x, double y) => placed.All(other =>
                Math.Pow(x - other.X, 2) + Math.Pow(y - other.Y, 2) + 1e-10 >=
                Math.Pow(goblin.CollisionRadius + other.CollisionRadius, 2));
            if (!Free(goblin.X, goblin.Y))
            {
                if (Cave is not null)
                    throw new InvalidDataException("This saved cave assault contains overlapping attackers; it cannot be relocated to another origin.");
                routes ??= BuildCrowdRoutes(game).Previous;
                Pos? location = routes.Keys.OrderBy(cell =>
                    Math.Pow(cell.X + 0.5 - goblin.X, 2) + Math.Pow(cell.Y + 0.5 - goblin.Y, 2))
                    .ThenBy(cell => cell.Y).ThenBy(cell => cell.X)
                    .Where(cell => Free(cell.X + 0.5, cell.Y + 0.5)).Select(cell => (Pos?)cell).FirstOrDefault();
                if (location is not { } target)
                    throw new InvalidDataException("This saved goblin swarm has insufficient reachable dry land to separate its attackers.");
                goblin.X = target.X + 0.5;
                goblin.Y = target.Y + 0.5;
                goblin.Route = CrowdRoute(target, routes);
                goblin.RouteIndex = 0;
                goblin.MotionInitialized = false;
            }
            placed.Add(goblin);
        }
    }
}
