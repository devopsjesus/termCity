using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed partial class SettlementState
{
    public const float ScoutStructureSight = 40;
    private readonly Dictionary<Pos, IReadOnlyList<TreePart>> _scoutTreeShapes = [];
    private static readonly IReadOnlyList<RockPart>[] ScoutRockShapes =
        Enumerable.Range(0, 6).Select(RockArtwork.Parts).ToArray();
    private readonly record struct ScoutSightTarget(Vector3 Position, int Wall = -1, int Building = -1);

    private static float CaveFront(SettlementCave cave)
    {
        var mesh = CaveArtwork.Mesh(cave);
        return cave.Facing switch
        {
            BaileyGateSide.Right => mesh.Max.X - cave.Mouth.X - .5f,
            BaileyGateSide.Left => cave.Mouth.X + .5f - mesh.Min.X,
            BaileyGateSide.Bottom => mesh.Max.Z - cave.Mouth.Y - .5f,
            _ => cave.Mouth.Y + .5f - mesh.Min.Z,
        };
    }

    private static bool ScoutOutsideCave(SettlementCave cave, Vector2 point) =>
        Vector2.Dot(point - new Vector2(cave.Mouth.X + .5f, cave.Mouth.Y + .5f), cave.Forward) >=
            CaveFront(cave) + SiegeEnemies.Goblin.CollisionRadius(1);

    private static bool ScoutOutsideHollow(SettlementCave cave, Vector2 point)
    {
        var delta = point - new Vector2(cave.Mouth.X + .5f, cave.Mouth.Y + .5f);
        float depth = -Vector2.Dot(delta, cave.Forward);
        float side = Vector2.Dot(delta, new(-cave.Forward.Y, cave.Forward.X));
        return depth <= -.9f || depth >= 8 || Math.Abs(side) >= 10.5f;
    }

    private static Pos ScoutCaveExit(SettlementCave cave)
    {
        var point = cave.World(new(-1, -(int)Math.Ceiling(CaveFront(cave) + SiegeEnemies.Goblin.CollisionRadius(1) + .5)));
        return new((int)MathF.Floor(point.X), (int)MathF.Floor(point.Y));
    }

    private (int Navigation, int Terrain, int Topology, int Walls) _scoutSightBoundVersion = (-1, -1, -1, -1);
    private readonly Dictionary<int, double?> _scoutSightBounds = [];

    private double? ScoutDryReportBound(CityGame game, SettlementCave cave, double launchSeconds)
    {
        if (!CaveNavigationCurrent) return null;
        int health = 17;
        foreach (var wall in WallList) health = unchecked(health * 31 + HashCode.Combine(wall.Id, wall.Health, wall.GateOpen));
        var version = (game.Map.NavigationVersion, game.Map.TerrainVersion, TopologyRevision, health);
        if (_scoutSightBoundVersion != version)
        {
            _scoutSightBounds.Clear();
            _scoutSightBoundVersion = version;
        }
        if (_scoutSightBounds.TryGetValue(cave.Id, out double? cached)) return cached;
        var home = cave.Lane(2);
        var exit = ScoutCaveExit(cave);
        var current = home;
        int exitSteps = 0;
        while (current != exit)
        {
            var next = current.X != exit.X ? current.Offset(Math.Sign(exit.X - current.X), 0) :
                current.Offset(0, Math.Sign(exit.Y - current.Y));
            if (!CaveEdgeClear(game, current, next, SiegeEnemies.Goblin.CollisionRadius(1))) return null;
            current = next;
            exitSteps++;
        }
        double speed = SiegeEnemies.Goblin.MovementSpeed(1) * ScoutSpeedMultiplier;
        if (ScoutSeesSettlement(game, new(exit.X + .5f, exit.Y + .5f)))
            return _scoutSightBounds[cave.Id] = launchSeconds + 2 * exitSteps / speed;
        var field = CaveFields.FirstOrDefault(field => field.Radius == SiegeEnemies.Goblin.CollisionRadius(1));
        if (field is null || !field.At.ContainsKey(home)) return null;
        current = home;
        for (int steps = 0; steps <= MaximumCaveRouteLength; steps++)
        {
            var point = new Vector2(current.X + .5f, current.Y + .5f);
            if (ScoutOutsideHollow(cave, point) && ScoutSeesSettlement(game, point))
                return _scoutSightBounds[cave.Id] = launchSeconds + (2 * exitSteps + 2 * steps) / speed;
            var link = field.At[current];
            if (link.Wall.HasValue) return _scoutSightBounds[cave.Id] = null;
            current = link.Next;
        }
        throw new InvalidOperationException("The inspected scout sight route contains a cycle.");
    }

    private IReadOnlyList<WallFragment> ScoutWallParts(WallComponent wall)
    {
        if (!_attackFragments.TryGetValue(wall.Id, out var cached) ||
            cached.Band != WallDamageLayout.DamageBand(wall) || cached.Material != wall.Material)
        {
            cached = (WallDamageLayout.DamageBand(wall), wall.Material, WallDamageLayout.Fragments(wall));
            _attackFragments[wall.Id] = cached;
        }
        return cached.Parts;
    }

    private IEnumerable<ScoutSightTarget> ScoutStructureTargets(CityGame game, Vector2 point)
    {
        var eye = new Vector3(point.X, Ground(game, point) + 1.1f, point.Y);
        foreach (var wall in WallList)
        {
            if (wall.Health <= 0 || wall.IsGateWing ||
                Vector2.DistanceSquared(point, WallFootprintPoint(wall, point)) > ScoutStructureSight * ScoutStructureSight) continue;
            var parts = ScoutWallParts(wall);
            if (parts.Count == 0) continue;
            var normal = new Vector2(-wall.Tangent.Y, wall.Tangent.X);
            var delta = point - wall.Center;
            float ground = WallDamageLayout.GroundHeight(wall, game.Map);
            var local = new Vector3(Vector2.Dot(delta, wall.Tangent), eye.Y - ground, Vector2.Dot(delta, normal));
            var nearest = parts.MinBy(part => Vector3.DistanceSquared(local,
                Vector3.Clamp(local, part.Center - part.Size / 2, part.Center + part.Size / 2)));
            var highest = parts.MaxBy(part => part.Center.Y + part.Size.Y / 2);
            foreach (var at in new[]
            {
                Vector3.Clamp(local, nearest.Center - nearest.Size / 2, nearest.Center + nearest.Size / 2),
                Vector3.Clamp(local with { Y = highest.Center.Y + highest.Size.Y / 2 },
                    highest.Center - highest.Size / 2, highest.Center + highest.Size / 2),
            }.Distinct())
            {
                var horizontal = wall.Center + wall.Tangent * at.X + normal * at.Z;
                if (Vector2.DistanceSquared(point, horizontal) <= ScoutStructureSight * ScoutStructureSight)
                    yield return new(new(horizontal.X, ground + at.Y, horizontal.Y), Wall: wall.Id);
            }
        }
        foreach (var (owner, area) in game.Map.BuildingFootprints)
        {
            var nearest = Vector2.Clamp(point, new(area.X, area.Y), new(area.Right + 1, area.Bottom + 1));
            if (Vector2.DistanceSquared(point, nearest) > ScoutStructureSight * ScoutStructureSight ||
                game.Map.BuildingAt(area.X, area.Y) is not { } type || game.ConstructionAt(new(area.X, area.Y)) is not null) continue;
            foreach (var entrance in BuildingEntranceLayout.ForBuilding(game.Map, area, type))
            {
                if (entrance.Kind == BuildingAccessKind.PublicSpace) continue;
                var across = new Vector3(-entrance.Direction.Y, 0, entrance.Direction.X);
                foreach (int side in new[] { -1, 1 })
                {
                    var target = entrance.Threshold + across * (side * entrance.Width / 2) +
                        Vector3.UnitY * (WorldScale.HumanHeight * .55f);
                    if (Vector2.DistanceSquared(point, new(target.X, target.Z)) <= ScoutStructureSight * ScoutStructureSight)
                        yield return new(target, Building: owner);
                }
            }
        }
    }

    internal bool ScoutSeesSettlement(CityGame game, Vector2 point) => ScoutSeesSettlement(game, point, out _, describe: false);

    private bool ScoutSeesSettlement(CityGame game, Vector2 point, out string description, bool describe = true)
    {
        var eye = new Vector3(point.X, Ground(game, point) + 1.1f, point.Y);
        var rejections = describe ? new List<string>() : null;
        int candidates = 0;
        foreach (var target in ScoutStructureTargets(game, point))
        {
            candidates++;
            string? blocked = ScoutSightOccluder(game, eye, target.Position, target.Wall, target.Building);
            if (blocked is null)
            {
                description = describe ? $"visible:wall={target.Wall}:building={target.Building}:surface={target.Position}" : "";
                return true;
            }
            if (rejections is { Count: < 4 }) rejections.Add($"wall={target.Wall}:building={target.Building}:{blocked}");
        }
        description = !describe ? "" : candidates == 0 ? "no-structure-surface-in-40" :
            $"blocked-candidates={candidates}:[{string.Join(";", rejections!)}]";
        return false;
    }

    internal string? ScoutSightOccluder(CityGame game, Vector3 start, Vector3 end, int targetWall = -1, int targetBuilding = -1)
    {
        bool Hit(Vector3 a, Vector3 b, Vector3 center, Vector3 size) =>
            RayBox(a, b, center - size / 2, center + size / 2) is { } time && time < 1 - .00001f;
        foreach (var cave in Caves)
            if (CaveArtwork.SegmentHit(cave, start, end) is { } hit && hit < 1 - .00001f) return $"cave={cave.Id}";
        foreach (var wall in WallList)
        {
            if (wall.Id == targetWall || wall.Health <= 0 || wall.IsGateWing) continue;
            var normal = new Vector2(-wall.Tangent.Y, wall.Tangent.X);
            float ground = WallDamageLayout.GroundHeight(wall, game.Map);
            Vector3 Local(Vector3 at)
            {
                var delta = new Vector2(at.X, at.Z) - wall.Center;
                return new(Vector2.Dot(delta, wall.Tangent), at.Y - ground, Vector2.Dot(delta, normal));
            }
            var a = Local(start); var b = Local(end);
            if (ScoutWallParts(wall).Any(part => Hit(a, b, part.Center, part.Size))) return $"wall={wall.Id}";
        }
        foreach (var (owner, area) in game.Map.BuildingFootprints)
        {
            if (owner == targetBuilding || game.Map.BuildingAt(area.X, area.Y) is not { } type) continue;
            float ground = BuildingEntranceLayout.Center(game.Map, area, type).Y;
            var look = HouseAppearance.At(type, area.X, area.Y);
            float height = type.Zone == ZoneType.Residential ? (look.Height + look.RoofRise) * type.ModelScale :
                Math.Max(1.6f, .9f + type.Level * .2f) * type.ModelScale;
            if (Hit(start, end, new(area.X + area.Width / 2f, ground + height / 2, area.Y + area.Height / 2f),
                new(area.Width, height, area.Height))) return $"building={owner}:{type.Name}";
        }
        int steps = Math.Max(1, (int)Math.Ceiling(Vector3.Distance(start, end) * 8));
        var features = new HashSet<Pos>();
        for (int step = 0; step < steps; step++)
        {
            var at = Vector3.Lerp(start, end, step / (float)steps);
            int cx = (int)MathF.Floor(at.X), cy = (int)MathF.Floor(at.Z);
            if (!game.Map.InBounds(cx, cy)) return "off-map";
            if (at.Y < Ground(game, new(at.X, at.Z)) - .02f) return $"terrain={cx},{cy}";
            for (int y = cy - 2; y <= cy + 2; y++)
                for (int x = cx - 2; x <= cx + 2; x++)
                {
                    var cell = new Pos(x, y);
                    if (!features.Add(cell) || !game.Map.InBounds(cell) || game.Map.FeatureAt(x, y) is not { } feature ||
                        !TerrainSprite.NaturalFeatureVisible(game, x, y)) continue;
                    var origin = new Vector3(x + .5f, Ground(game, new(x + .5f, y + .5f)), y + .5f);
                    if (feature.Name == "Tree")
                    {
                        if (!_scoutTreeShapes.TryGetValue(cell, out var parts))
                            _scoutTreeShapes[cell] = parts = TreeAppearance.AmbientAt((int)((x + .5f) * 5), (int)((y + .5f) * 5)).Parts();
                        if (parts.Any(part => Hit(start, end, origin + part.Center, part.Size))) return $"tree={x},{y}";
                    }
                    else
                    {
                        float scale = .8f + CellHash.Pick(x, y, 4) * .1f;
                        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -CellHash.Pick(x, y, 4) * MathF.PI / 2);
                        var a = Vector3.Transform(start - origin, rotation) / scale;
                        var b = Vector3.Transform(end - origin, rotation) / scale;
                        if (ScoutRockShapes[CellHash.Pick(x, y, 6)].Any(part => Hit(a, b, part.Center, part.Size)))
                            return $"rock={x},{y}";
                    }
                }
        }
        return null;
    }
}
