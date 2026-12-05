using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private sealed record PathSurfaceSource(CellRect View, float MaximumHill, TerrainElevationField Elevations,
        IReadOnlyDictionary<int, Vector3[]> Ground, NaturalHillSurface Natural, RoadMeshLayout? Roads,
        IReadOnlySet<Pos>? Owners = null);
    private TerrainElevationField? _pathElevations;
    internal double FootpathWorkerMilliseconds { get; private set; }

    private PathSurfaceSource? CapturePathSource(GameMap map, CellRect? requestedView = null)
    {
        if (_footpathLayout is null || _footpathLayout.Surfaces.All(surface => surface.Polygons.Count == 0))
            return null;
        var ground = new Dictionary<int, Vector3[]>();
        var view = requestedView ?? _cameraVisibleView;
        foreach (var surface in _footpathLayout.Surfaces)
            foreach (var polygon in surface.Polygons)
            {
                float left = polygon.Min(point => point.X), right = polygon.Max(point => point.X);
                float back = polygon.Min(point => point.Y), front = polygon.Max(point => point.Y);
                if (right < view.X || left > view.Right + 1 || front < view.Y || back > view.Bottom + 1) continue;
                for (int y = Math.Max(0, (int)MathF.Floor(back) - 1); y <= Math.Min(map.Height - 1, (int)MathF.Floor(front) + 1); y++)
                    for (int x = Math.Max(0, (int)MathF.Floor(left) - 1); x <= Math.Min(map.Width - 1, (int)MathF.Floor(right) + 1); x++)
                    {
                        int cell = map.Index(x, y);
                        if (_groundFaces.TryGetValue(cell, out var faces)) ground.TryAdd(cell, faces);
                        else if (_preparedGround.TryGetValue((x / TerrainSprite.ChunkCells, y / TerrainSprite.ChunkCells), out var prepared) &&
                            prepared.Faces.TryGetValue(cell, out var pending)) ground.TryAdd(cell, pending);
                        else ground.TryAdd(cell, NaturalGroundFaces(map, x, y, land: false));
                    }
            }
        return new(view, TerrainSprite.MaximumHillFor(map),
            _pathElevations ??= TerrainSprite.CaptureElevations(map), ground,
            TerrainSprite.CaptureNaturalSurface(map), _roadLayout?.ForkForMap(map));
    }

    private bool PathGroundPending(GameSession session, CellRect? requestedView = null)
    {
        if (_footpathLayout is null || requestedView is null && _cameraGroundWork is null) return false;
        var map = session.Game.Map;
        var view = requestedView ?? _cameraVisibleView;
        foreach (var polygon in _footpathLayout.Surfaces.SelectMany(surface => surface.Polygons))
        {
            float left = polygon.Min(point => point.X), right = polygon.Max(point => point.X);
            float top = polygon.Min(point => point.Y), bottom = polygon.Max(point => point.Y);
            if (right < view.X || left > view.Right + 1 || bottom < view.Y || top > view.Bottom + 1) continue;
            const int span = TerrainSprite.ChunkCells;
            for (int y = Math.Max(0, (int)MathF.Floor(top) - 1) / span;
                y <= Math.Min(map.Height - 1, (int)MathF.Floor(bottom) + 1) / span; y++)
                for (int x = Math.Max(0, (int)MathF.Floor(left) - 1) / span;
                    x <= Math.Min(map.Width - 1, (int)MathF.Floor(right) + 1) / span; x++)
                    if (requestedView is not null
                        ? !_roadChunks.ContainsKey((x, y)) && !_preparedGround.ContainsKey((x, y))
                        : WaitingForGround((x, y), session)) return true;
        }
        return false;
    }

    private static IReadOnlyList<FootpathReliefTriangle> BuildPathSource(PathMeshWork work)
    {
        var source = new List<FootpathReliefTriangle>();
        var capture = work.Source;
        var capturedCells = new Dictionary<int, System.Numerics.Vector3[]>();
        foreach (var surface in work.Layout.Surfaces)
        {
            int color = FootpathArtwork.ColorForWear(surface.Wear);
            Vector2 Convert(System.Numerics.Vector2 point) => new(point.X, point.Y);
            foreach (var polygon in surface.Polygons)
            {
                var input = polygon.Select(Convert).ToArray();
                float left = input.Min(point => point.X), right = input.Max(point => point.X);
                float back = input.Min(point => point.Y), front = input.Max(point => point.Y);
                if (right < capture.View.X || left > capture.View.Right + 1 ||
                    front < capture.View.Y || back > capture.View.Bottom + 1) continue;
                if (capture.Owners is { } owners && !TouchesPathOwners(left, back, right, front, owners)) continue;
                var pieces = new List<Vector2[]> { input };
                var roads = new HashSet<RoadMeshLayout.Segment>();
                if (work.Roads is { } layout)
                    for (int y = (int)MathF.Floor(back); y <= (int)MathF.Floor(front); y++)
                        for (int x = (int)MathF.Floor(left); x <= (int)MathF.Floor(right); x++)
                            foreach (var segment in layout.AtCell(x, y))
                                if (!segment.Bridge) roads.Add(segment);
                foreach (var road in roads)
                {
                    if (road.Road.Max(point => point.X) < left || road.Road.Min(point => point.X) > right ||
                        road.Road.Max(point => point.Y) < back || road.Road.Min(point => point.Y) > front) continue;
                    var boundary = road.Road.Select(Convert).ToArray();
                    var remaining = new List<Vector2[]>();
                    foreach (var piece in pieces)
                    {
                        var clipped = Geometry2D.ClipPolygons(piece, boundary);
                        remaining.AddRange(clipped);
                    }
                    pieces = remaining;
                    if (pieces.Count == 0) break;
                }
                foreach (var piece in pieces)
                {
                    var triangles = Geometry2D.TriangulatePolygon(piece);
                    for (int triangle = 0; triangle < triangles.Length; triangle += 3)
                    {
                        var a = piece[triangles[triangle]];
                        var b = piece[triangles[triangle + 1]];
                        var c = piece[triangles[triangle + 2]];
                        System.Numerics.Vector2[] patch = [new(a.X, a.Y), new(b.X, b.Y), new(c.X, c.Y)];
                        for (int z = Math.Max(0, (int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
                            z <= Math.Min(capture.Natural.Height - 1, (int)MathF.Floor(Math.Max(a.Y, Math.Max(b.Y, c.Y)))); z++)
                            for (int x = Math.Max(0, (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
                                x <= Math.Min(capture.Natural.Width - 1, (int)MathF.Floor(Math.Max(a.X, Math.Max(b.X, c.X)))); x++)
                            {
                                int cell = z * capture.Natural.Width + x;
                                if (!capture.Natural.IsLand(x, z) && !capture.Ground.ContainsKey(cell)) continue;
                                if (!capturedCells.TryGetValue(cell, out var terrain))
                                {
                                    if (capture.Ground.TryGetValue(cell, out var prepared))
                                        terrain = prepared.Select(p => new System.Numerics.Vector3(p.X, p.Y, p.Z)).ToArray();
                                    else
                                    {
                                        terrain = new System.Numerics.Vector3[NaturalHillSurface.TrianglesPerCell * 3];
                                        for (int face = 0; face < NaturalHillSurface.TrianglesPerCell; face++)
                                        {
                                            var tile = capture.Natural.Triangle(x, z, face);
                                            terrain[face * 3] = Ground(tile.A.Position);
                                            terrain[face * 3 + 1] = Ground(tile.B.Position);
                                            terrain[face * 3 + 2] = Ground(tile.C.Position);
                                        }
                                    }
                                    capturedCells.Add(cell, terrain);
                                }
                                foreach (var face in ZoneSurfaceLayout.Conform(new[] { patch }, terrain))
                                {
                                    var first = face.A - System.Numerics.Vector3.UnitY * ZoneSurfaceLayout.SurfaceLift;
                                    var second = face.B - System.Numerics.Vector3.UnitY * ZoneSurfaceLayout.SurfaceLift;
                                    var third = face.C - System.Numerics.Vector3.UnitY * ZoneSurfaceLayout.SurfaceLift;
                                    float rise = Math.Max(first.Y, Math.Max(second.Y, third.Y)) -
                                        Math.Min(first.Y, Math.Min(second.Y, third.Y));
                                    if (rise <= TravelRoutes.MaximumFootpathStep)
                                        source.Add(new(first, second, third, color));
                                }
                            }
                        System.Numerics.Vector3 Ground(System.Numerics.Vector3 point) =>
                            new(point.X, CapturedGroundHeight(capture, point.X, point.Z), point.Z);
                    }
                }
            }
        }
        return source;
    }

    private static float CapturedGroundHeight(PathSurfaceSource source, float x, float z)
    {
        int cx = Math.Clamp((int)MathF.Floor(x), 0, source.Elevations.Width - 1);
        int cy = Math.Clamp((int)MathF.Floor(z), 0, source.Elevations.Height - 1);
        if (source.Ground.TryGetValue(cy * source.Elevations.Width + cx, out var faces))
        {
            var origin = new Vector3(x, source.MaximumHill + 2, z);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < faces.Length; i += 3)
                nearest = Math.Min(nearest, RayTriangleDistance(origin, Vector3.Down, faces[i], faces[i + 1], faces[i + 2]));
            if (!float.IsPositiveInfinity(nearest)) return origin.Y - nearest;
        }
        float height = source.Natural.BoundarySample(x, z).Height;
        return source.Roads?.GroundHeightAt(new(x, z), height) ?? height;
    }
}
