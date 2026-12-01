using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed record SettlementCave(Pos Mouth, BaileyGateSide Facing, float GroundHeight, int Id = 0)
{
    public int GeometryVersion { get; init; }
    public Vector2 Forward => Facing switch
    {
        BaileyGateSide.Right => Vector2.UnitX, BaileyGateSide.Left => -Vector2.UnitX,
        BaileyGateSide.Bottom => Vector2.UnitY, _ => -Vector2.UnitY,
    };
    public Vector2 World(Vector2 local) =>
        new Vector2(Mouth.X + .5f, Mouth.Y + .5f) + new Vector2(-Forward.Y, Forward.X) * local.X - Forward * local.Y;
    public Pos Lane(int lane)
    {
        var point = World(new(-7 + lane * 3, 1));
        return new((int)MathF.Floor(point.X), (int)MathF.Floor(point.Y));
    }
    public CellRect Reservation
    {
        get
        {
            var (minimum, maximum) = GeometryVersion switch
            {
                0 or 1 => (new Vector2(-14, -4), new Vector2(14, 8)),
                2 => (new Vector2(-22, -6), new Vector2(22, 24)),
                _ => throw new InvalidOperationException($"Unsupported cave geometry version {GeometryVersion}."),
            };
            var a = World(minimum); var b = World(maximum);
            return new((int)MathF.Floor(Math.Min(a.X, b.X)), (int)MathF.Floor(Math.Min(a.Y, b.Y)),
                (int)MathF.Abs(a.X - b.X) + 1, (int)MathF.Abs(a.Y - b.Y) + 1);
        }
    }
}

public sealed partial class SettlementState
{
    public SettlementCave? Cave { get; internal set; }
    public IEnumerable<SettlementCave> Caves => AttachedMap is { Caves.Count: > 0 } map
        ? map.Caves : Cave is { } cave ? [cave] : [];
    public bool CaveReserved(CellRect area) => Caves.Any(cave => area.Cells().Any(cave.Reservation.Contains));
    internal bool CaveGroundBlocked(Vector2 point, double radius)
    {
        foreach (var cave in Caves)
        {
        var area = cave.Reservation;
        if (point.X + radius >= area.X && point.X - radius <= area.Right + 1 &&
            point.Y + radius >= area.Y && point.Y - radius <= area.Bottom + 1 &&
            CaveArtwork.Blocks(cave, point, radius)) return true;
        }
        return false;
    }

    internal bool CaveBlocksShot(Vector3 a, Vector3 b)
    {
        foreach (var cave in Caves)
        {
        var area = cave.Reservation;
        if (Math.Max(a.X, b.X) < area.X || Math.Min(a.X, b.X) > area.Right + 1 ||
            Math.Max(a.Z, b.Z) < area.Y || Math.Min(a.Z, b.Z) > area.Bottom + 1) continue;
        if (CaveArtwork.SegmentHit(cave, a, b) is not null) return true;
        }
        return false;
    }

    internal static (SettlementCave Cave, Pos[] Clearing)? PlanCave(CityGame game, CellRect bounds, BaileyGateSide gateSide)
    {
        var proposed = new SettlementState(bounds, gateSide, terrain: game.Map);
        // A maximum-size stone troll must fit from the beginning, not only after its unlock.
        double radius = SiegeEnemies.StoneTroll.CollisionRadius(5) * 1.375;
        foreach (bool allowClearing in new[] { false, true })
        foreach (var side in new[] { BaileyGateSide.Right, BaileyGateSide.Bottom, BaileyGateSide.Left, BaileyGateSide.Top })
            for (int along = 12; along < (side is BaileyGateSide.Right or BaileyGateSide.Left ? bounds.Height : bounds.Width) - 10; along += 4)
                foreach (int distance in new[] { 18, 24, 30 })
                {
                    var mouth = side switch
                    {
                        BaileyGateSide.Right => new Pos(bounds.Right + distance, bounds.Y + along),
                        BaileyGateSide.Left => new Pos(bounds.X - distance, bounds.Y + along),
                        BaileyGateSide.Bottom => new Pos(bounds.X + along, bounds.Bottom + distance),
                        _ => new Pos(bounds.X + along, bounds.Y - distance),
                    };
                    if (!game.Map.InBounds(mouth)) continue;
                    var facing = side switch
                    {
                        BaileyGateSide.Right => BaileyGateSide.Left, BaileyGateSide.Left => BaileyGateSide.Right,
                        BaileyGateSide.Bottom => BaileyGateSide.Top, _ => BaileyGateSide.Bottom,
                    };
                    var cave = new SettlementCave(mouth, facing, TerrainSprite.Elevation(game.Map, mouth.X, mouth.Y));
                    bool Free(Pos p) => game.Map.InBounds(p) && !bounds.Contains(p) &&
                        game.Map.TerrainAt(p.X, p.Y).Buildable && game.Map.BuildingAt(p.X, p.Y) is null &&
                        game.Map.ZoneAt(p.X, p.Y) == ZoneType.None && !game.Map.HasRoad(p.X, p.Y) &&
                        !game.Network.RoadOverlapsCell(game.Map.Index(p.X, p.Y)) &&
                        !game.Map.Footbridges.Any(bridge => bridge.Cells().Contains(p)) &&
                        Math.Abs(TerrainSprite.Elevation(game.Map, p.X, p.Y) - cave.GroundHeight) < .01f;
                    if (!cave.Reservation.Cells().All(Free)) continue;
                    if (!allowClearing && cave.Reservation.Cells().Any(p => game.Map.FeatureAt(p.X, p.Y) is not null)) continue;
                    proposed.Cave = cave;
                    var clearing = cave.Reservation.Cells().ToHashSet();
                    bool valid = true;
                    for (int lane = 0; lane < 6; lane++)
                    {
                        var route = proposed.CaveRoute(game, cave.Lane(lane), radius, ignoreFeatures: allowClearing);
                        if (route is null) { valid = false; break; }
                        foreach (var cell in route.SkipLast(1))
                            for (int y = cell.Y - 2; y <= cell.Y + 2; y++)
                                for (int x = cell.X - 2; x <= cell.X + 2; x++)
                                    if (game.Map.InBounds(x, y) && !bounds.Contains(x, y)) clearing.Add(new(x, y));
                    }
                    if (!valid) continue;
                    return (cave, allowClearing ? clearing.Where(p => game.Map.FeatureAt(p.X, p.Y) is not null)
                        .OrderBy(p => p.Y).ThenBy(p => p.X).ToArray() : []);
                }
        return null;
    }

    internal List<Pos>? CaveRoute(CityGame game, Pos start, double radius, bool ignoreFeatures = false)
    {
        if (game.Config.CaveScouting) return PreparedCaveRoute(game, start, radius);
        bool Clear(Vector2 point) => EnemyGroundClear(game, point.X, point.Y, radius) &&
            (ignoreFeatures || FeatureClear(point));
        bool FeatureClear(Vector2 point)
        {
            for (int y = (int)MathF.Floor(point.Y - (float)radius); y <= (int)MathF.Floor(point.Y + (float)radius); y++)
                for (int x = (int)MathF.Floor(point.X - (float)radius); x <= (int)MathF.Floor(point.X + (float)radius); x++)
                    if (game.Map.InBounds(x, y) && game.Map.FeatureAt(x, y) is not null &&
                        TerrainSprite.NaturalFeatureVisible(game, x, y)) return false;
            return true;
        }
        Vector2 At(Pos cell) => new(cell.X + .5f, cell.Y + .5f);
        if (!Clear(At(start))) return null;
        var previous = new Dictionary<Pos, Pos>();
        var depths = new Dictionary<Pos, int> { [start] = 0 };
        var queue = new Queue<Pos>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var cell))
        {
            var point = At(cell);
            foreach (var wall in WallsNear(point, (float)radius + 1.5f))
            {
                if (wall.Health <= 0 || !OuterBarrier(wall) || wall.IsGateWing || wall.IsTower) continue;
                if (cell.X != wall.Cell.X && cell.Y != wall.Cell.Y) continue;
                var contact = WallAttackPoint(wall, point.X, point.Y);
                float distance = Vector2.Distance(point, contact);
                if (distance > radius + 1.35) continue;
                var stop = distance <= radius + .35 ? point :
                    contact + (point - contact) / distance * (float)(radius + .35 - .0001);
                int samples = Math.Max(1, (int)Math.Ceiling(Vector2.Distance(point, stop) / .0625f));
                bool clearContact = true;
                for (int sample = 1; sample <= samples; sample++)
                {
                    var at = Vector2.Lerp(point, stop, (float)sample / samples);
                    if (!Clear(at) || Math.Abs(TerrainSprite.Elevation(game.Map, cell.X, cell.Y) -
                        TerrainSprite.Elevation(game.Map, (int)at.X, (int)at.Y)) > .18f)
                    { clearContact = false; break; }
                }
                if (!clearContact) continue;
                var route = new List<Pos> { cell };
                var cursor = cell;
                while (previous.TryGetValue(cursor, out var from)) { route.Add(from); cursor = from; }
                route.Reverse();
                // Saved siege routes end at a wall; the final move stops at physical contact.
                var terminal = cell;
                while (terminal != wall.Cell)
                {
                    terminal = terminal.Offset(Math.Sign(wall.Cell.X - terminal.X), Math.Sign(wall.Cell.Y - terminal.Y));
                    route.Add(terminal);
                }
                return route.Count <= MaximumRouteLength ? route : null;
            }
            if (depths[cell] >= MaximumRouteLength - 2) continue;
            foreach (var next in Neighbors(cell))
            {
                if (depths.ContainsKey(next) || !game.Map.InBounds(next) || EstablishedAt(next) || !Clear(At(next))) continue;
                var a = At(cell); var b = At(next);
                bool clear = true;
                for (int sample = 1; sample <= 8; sample++)
                {
                    var at = Vector2.Lerp(a, b, sample / 8f);
                    if (!Clear(at)) { clear = false; break; }
                }
                if (!clear || Math.Abs(TerrainSprite.Elevation(game.Map, cell.X, cell.Y) -
                    TerrainSprite.Elevation(game.Map, next.X, next.Y)) > .18f) continue;
                previous.Add(next, cell);
                depths.Add(next, depths[cell] + 1);
                queue.Enqueue(next);
            }
        }
        return null;
    }
}
