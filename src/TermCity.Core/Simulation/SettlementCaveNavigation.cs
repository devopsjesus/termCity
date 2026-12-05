using System.Numerics;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using TermCity.Core.Rendering;
using TermCity.Core.Util;

namespace TermCity.Core.Simulation;

internal sealed record CaveNavigationLink(Pos Cell, Pos Next, Pos? Wall = null);

internal sealed class CaveNavigationField
{
    public double Radius { get; set; }
    public int SeedCursor { get; set; }
    public int Expanded { get; set; }
    public ImmutableList<CaveNavigationLink> Links { get; set; } = [];
    internal ImmutableDictionary<Pos, CaveNavigationLink> At = ImmutableDictionary<Pos, CaveNavigationLink>.Empty;

    internal CaveNavigationField Copy()
    {
        var copy = new CaveNavigationField
        {
            Radius = Radius, SeedCursor = SeedCursor, Expanded = Expanded, Links = Links, At = At,
        };
        return copy;
    }

    internal void Add(CaveNavigationLink link)
    {
        if (At.ContainsKey(link.Cell)) return;
        At = At.Add(link.Cell, link);
        Links = Links.Add(link);
    }
}

public sealed partial class SettlementState
{
    private ConcurrentDictionary<(Pos Cell, double Radius), bool> _caveGround = new();
    private ConcurrentDictionary<(Pos From, Pos To, double Radius), bool> _caveEdges = new();
    internal readonly List<CaveNavigationField> CaveFields = [];
    private (int Navigation, int Terrain, int Topology) _caveNavigationVersion = (-1, -1, -1);
    public long CaveNavigationExpanded { get; internal set; }
    public int CaveNavigationWorkLastStep { get; private set; }
    public const int CaveNavigationNodesPerStep = 256;
    internal bool CaveNavigationCurrent => AttachedMap is { } map &&
        _caveNavigationVersion == (map.NavigationVersion, map.TerrainVersion, TopologyRevision);

    internal void RebindCaveNavigation(CityGame game)
    {
        _caveNavigationVersion = (game.Map.NavigationVersion, game.Map.TerrainVersion, TopologyRevision);
        _caveGround = new();
        _caveEdges = new();
    }

    private void RefreshCaveNavigation(CityGame game)
    {
        var version = (game.Map.NavigationVersion, game.Map.TerrainVersion, TopologyRevision);
        if (_caveNavigationVersion == version) return;
        _caveNavigationVersion = version;
        _caveGround = new();
        _caveEdges = new();
        CaveFields.Clear();
        foreach (var mission in ScoutMissions)
        {
            mission.ExplorationSearch = null;
            mission.ExplorationRoute.Clear();
            mission.ExplorationIndex = 0;
            mission.ExplorationExhausted = false;
            mission.YieldSearch = null;
        }
    }

    private bool CaveCellClear(CityGame game, Pos cell, double radius)
    {
        if (_caveGround.TryGetValue((cell, radius), out bool clear)) return clear;
        var point = new Vector2(cell.X + .5f, cell.Y + .5f);
        clear = game.Map.InBounds(cell) && !EstablishedAt(cell) &&
            EnemyGroundClear(game, point.X, point.Y, radius);
        _caveGround[(cell, radius)] = clear;
        return clear;
    }

    private bool CaveEdgeClear(CityGame game, Pos from, Pos to, double radius)
    {
        if (_caveEdges.TryGetValue((from, to, radius), out bool clear)) return clear;
        clear = CaveCellClear(game, from, radius) && CaveCellClear(game, to, radius) &&
            Math.Abs(TerrainSprite.Elevation(game.Map, from.X, from.Y) -
                TerrainSprite.Elevation(game.Map, to.X, to.Y)) <= .18f;
        for (int sample = 1; clear && sample < 8; sample++)
        {
            float t = sample / 8f;
            clear = EnemyGroundClear(game, from.X + .5 + (to.X - from.X) * t,
                from.Y + .5 + (to.Y - from.Y) * t, radius);
        }
        _caveEdges[(from, to, radius)] = _caveEdges[(to, from, radius)] = clear;
        return clear;
    }

    private CaveNavigationField CaveField(CityGame game, double radius)
    {
        RefreshCaveNavigation(game);
        var field = CaveFields.FirstOrDefault(field => field.Radius == radius);
        if (field is not null) return field;
        field = new() { Radius = radius };
        CaveFields.Add(field);
        return field;
    }

    private void AdvanceCaveNavigation(CityGame game)
    {
        CaveNavigationWorkLastStep = 0;
        RefreshCaveNavigation(game);
        if (CaveFields.Count == 0 && ScoutMissions.Count > 0)
            CaveField(game, SiegeEnemies.Goblin.CollisionRadius(1));
        if (ScoutMissions.Count > 0)
            CaveField(game, SiegeEnemies.Orc.CollisionRadius(2));
        if (CaveFields.Count == 0) return;
        foreach (var field in CaveFields)
        {
            int budget = Math.Max(1, CaveNavigationNodesPerStep / CaveFields.Count);
            while (field.SeedCursor < WallList.Count && budget > 0)
            {
                var wall = WallList[field.SeedCursor++];
                budget--;
                CaveNavigationWorkLastStep++;
                if (wall.Health <= 0 || !OuterBarrier(wall) || wall.IsGateWing || wall.IsTower) continue;
                int distance = (int)Math.Ceiling(field.Radius + .35);
                foreach (var direction in Neighbors(new(0, 0)))
                {
                    var cell = wall.Cell.Offset(direction.X * distance, direction.Y * distance);
                    if (!CaveCellClear(game, cell, field.Radius)) continue;
                    var point = new Vector2(cell.X + .5f, cell.Y + .5f);
                    var contact = WallAttackPoint(wall, point.X, point.Y);
                    if (Vector2.Distance(point, contact) > field.Radius + 1.35) continue;
                    if (Math.Abs(TerrainSprite.Elevation(game.Map, cell.X, cell.Y) -
                        TerrainSprite.Elevation(game.Map, wall.Cell.X, wall.Cell.Y)) > .18f) continue;
                    field.Add(new(cell, cell, wall.Cell));
                }
            }
            while (field.SeedCursor == WallList.Count && field.Expanded < field.Links.Count && budget > 0)
            {
                var cell = field.Links[field.Expanded++].Cell;
                budget--;
                CaveNavigationWorkLastStep++;
                CaveNavigationExpanded++;
                foreach (var next in Neighbors(cell))
                    if (!field.At.ContainsKey(next) && CaveEdgeClear(game, cell, next, field.Radius))
                        field.Add(new(next, cell));
            }

        }
    }

    private void RetainCaveNavigation(IEnumerable<double> radii)
    {
        var required = radii.Append(SiegeEnemies.Goblin.CollisionRadius(1)).ToHashSet();
        if (CaveFields.RemoveAll(field => !required.Contains(field.Radius)) == 0) return;
        _caveGround = new();
        _caveEdges = new();
    }

    internal List<Pos>? PreparedCaveRoute(CityGame game, Pos start, double radius)
    {
        var field = CaveField(game, radius);
        if (!field.At.ContainsKey(start)) return null;
        var route = new List<Pos>();
        var cell = start;
        while (field.At.TryGetValue(cell, out var link))
        {
            route.Add(cell);
            if (link.Wall is { } wall)
            {
                while (cell != wall)
                {
                    cell = cell.Offset(Math.Sign(wall.X - cell.X), Math.Sign(wall.Y - cell.Y));
                    route.Add(cell);
                }
                return route.Count <= MaximumCaveRouteLength ? route : null;
            }
            cell = link.Next;
            if (route.Count > MaximumCaveRouteLength) return null;
        }
        return null;
    }

    internal (string State, int? Steps, int? WallId) InspectCaveRoute(Pos start, double radius)
    {
        if (!CaveNavigationCurrent) return ("stale", null, null);
        var field = CaveFields.FirstOrDefault(field => field.Radius == radius);
        if (field is null) return ("not-started", null, null);
        if (!field.At.ContainsKey(start))
            return (field.SeedCursor < WallList.Count || field.Expanded < field.Links.Count
                ? "pending" : "isolated", null, null);
        int steps = 0;
        var cell = start;
        while (field.At.TryGetValue(cell, out var link))
        {
            if (link.Wall is { } wall) return ("reachable", steps, WallAt(wall)?.Id);
            cell = link.Next;
            if (++steps > MaximumCaveRouteLength)
                throw new InvalidOperationException("The inspected cave navigation field contains a cycle.");
        }
        throw new InvalidOperationException("The inspected cave navigation field contains a missing successor.");
    }

    private bool CaveGroundKnownDisconnected(Pos from, Pos to, double radius)
    {
        if (!CaveNavigationCurrent) return false;
        var field = CaveFields.FirstOrDefault(field => field.Radius == radius);
        if (field is null || field.SeedCursor < WallList.Count || field.Expanded < field.Links.Count) return false;
        // A completed multi-source flood proves separation only when exactly one endpoint belongs to it.
        return field.At.ContainsKey(from) != field.At.ContainsKey(to);
    }

    private bool CaveRoutePending(CityGame game, double radius)
    {
        var field = CaveField(game, radius);
        return field.SeedCursor < WallList.Count || field.Expanded < field.Links.Count;
    }

    private void RerouteCaveRaider(CityGame game, SiegeEnemy enemy)
    {
        var cell = new Pos((int)enemy.X, (int)enemy.Y);
        Pos? rally = CaveRaidRallying ? RallyMember(enemy)?.Rally : null;
        foreach (var start in Neighbors(cell).Prepend(cell))
        {
            double dx = start.X + .5 - enemy.X, dy = start.Y + .5 - enemy.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 1.000001 ||
                Math.Abs(dx) > 1e-6 && Math.Abs(dy) > 1e-6 ||
                !CaveCellClear(game, start, enemy.CollisionRadius)) continue;
            var route = rally is { } spot
                ? RallyRoute(RallyPaths(game, start, enemy.CollisionRadius, spot), spot)
                : PreparedCaveRoute(game, start, enemy.CollisionRadius);
            if (route is null || RallyMember(enemy) is null && enemy.Kind == SiegeEnemyKind.Orc && enemy.Id <= FirstAssaultLastOrcId &&
                FirstAssaultSide is { } side && SideOf(route[^1]) != side) continue;
            bool clear = true;
            for (int sample = 1; sample <= 8; sample++)
                if (!EnemyGroundClear(game, enemy.X + dx * sample / 8, enemy.Y + dy * sample / 8,
                    enemy.CollisionRadius)) { clear = false; break; }
            if (!clear) continue;
            // Stalled units need a different first move, not the same route reset.
            if (enemy.BlockedSeconds >= .6 - 1e-8)
            {
                var next = AtRally(enemy, start) && route.Count > 1 ? route[1] : start;
                if (next == enemy.Route[enemy.RouteIndex]) continue;
                double nx = next.X + .5 - enemy.X, ny = next.Y + .5 - enemy.Y;
                double length = Math.Sqrt(nx * nx + ny * ny);
                double step = Math.Min(length, SiegeApproachSpeed(game, enemy, rally.HasValue) * StepSeconds);
                if (length <= 1e-8 || !CrowdStepIsFree(enemy, enemy.X + nx * step / length, enemy.Y + ny * step / length))
                    continue;
            }
            enemy.Route = route;
            enemy.RouteIndex = 0;
            return;
        }
    }

    internal void RestoreCaveNavigation(CityGame game, IEnumerable<CaveNavigationField> fields)
    {
        _caveNavigationVersion = (game.Map.NavigationVersion, game.Map.TerrainVersion, TopologyRevision);
        foreach (var field in fields)
        {
            if (field is null || !double.IsFinite(field.Radius) || field.Radius is <= 0 or > 3 ||
                field.SeedCursor < 0 || field.SeedCursor > WallList.Count ||
                field.Links is null || field.Links.Count > game.Map.Width * game.Map.Height ||
                field.Expanded < 0 || field.Expanded > field.Links.Count ||
                CaveFields.Any(other => other.Radius == field.Radius))
                throw new InvalidDataException("Invalid cave navigation field.");
            var copy = new CaveNavigationField
            {
                Radius = field.Radius, SeedCursor = field.SeedCursor, Expanded = field.Expanded,
            };
            foreach (var link in field.Links)
            {
                if (link is null || !game.Map.InBounds(link.Cell) || !game.Map.InBounds(link.Next) ||
                    copy.At.ContainsKey(link.Cell) ||
                    (link.Wall is { } wall ? WallAt(wall) is null || link.Cell != link.Next :
                        !copy.At.ContainsKey(link.Next) ||
                        Math.Abs(link.Cell.X - link.Next.X) + Math.Abs(link.Cell.Y - link.Next.Y) != 1))
                    throw new InvalidDataException("Invalid cave navigation link.");
                copy.Add(link);
            }
            CaveFields.Add(copy);
        }
    }
}
