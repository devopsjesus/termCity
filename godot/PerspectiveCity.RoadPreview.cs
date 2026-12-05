using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Roads;
using TermCity.Core.Session;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private const long MaximumRoadPreviewLayoutBytes = 8L * 1024 * 1024;
    private sealed record CachedRoadPreviewLayout(GameMap Map, int Navigation, int Terrain,
        CellRect Context, KeyValuePair<int, RoadType>[] Planned, RoadMeshLayout Layout, long Bytes);
    private CachedRoadPreviewLayout? _cachedRoadPreviewLayout;
    internal readonly record struct RoadPreviewTimings(double Extraction, double Layout, double Preparation,
        double Upload, int Built, int Reused);
    private double _roadPreviewExtractionMilliseconds, _roadPreviewLayoutMilliseconds;
    private double _roadPreviewPreparationMilliseconds, _roadPreviewUploadMilliseconds;
    private int _roadPreviewLayoutsBuilt, _roadPreviewLayoutsReused;
    private long RoadPreviewManagedBytes => _cachedRoadPreviewLayout?.Bytes ?? 0;
    internal RoadPreviewTimings RoadPreviewProfile => new(_roadPreviewExtractionMilliseconds,
        _roadPreviewLayoutMilliseconds, _roadPreviewPreparationMilliseconds, _roadPreviewUploadMilliseconds,
        _roadPreviewLayoutsBuilt, _roadPreviewLayoutsReused);

    private RoadMeshLayout PrepareRoadPreviewLayout(GameMap map,
        IReadOnlyDictionary<int, RoadType> planned, CellRect context)
    {
        if (_cachedRoadPreviewLayout is { } cached && ReferenceEquals(cached.Map, map) &&
            cached.Navigation == map.NavigationVersion && cached.Terrain == map.TerrainVersion &&
            cached.Context == context && cached.Planned.Length == planned.Count &&
            cached.Planned.All(pair => planned.TryGetValue(pair.Key, out var type) && ReferenceEquals(type, pair.Value)))
        {
            _roadPreviewLayoutsReused++;
            return cached.Layout;
        }
        _cachedRoadPreviewLayout = null;
        // Junction pairing and smoothing need the complete network, even for a small preview.
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var paths = RoadCurves.Extract(map, (_, _) => false, planned).Where(path =>
            RoadCurves.Intersects(path, context)).ToArray();
        _roadPreviewExtractionMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        started = System.Diagnostics.Stopwatch.GetTimestamp();
        var layout = new RoadMeshLayout(map, paths);
        _roadPreviewLayoutMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _roadPreviewLayoutsBuilt++;
        long bytes = 256L + planned.Count * 32L + layout.Segments.Count * 512L +
            paths.Sum(path => 128L + path.Count * 16L + path.SourceCells.Count * 8L);
        if (bytes <= MaximumRoadPreviewLayoutBytes && !CacheMemoryPressure &&
            CpuCacheBytes + bytes <= CpuRetentionTargetBytes)
            _cachedRoadPreviewLayout = new(map, map.NavigationVersion, map.TerrainVersion,
                context, planned.ToArray(), layout, bytes);
        return layout;
    }

    internal void PrintRoadPreviewProfile(RoadPreviewTimings before)
    {
        var after = RoadPreviewProfile;
        GD.Print($"TERMCITY_ROAD_PREVIEW_PROFILE extraction={after.Extraction - before.Extraction:0.0}ms " +
            $"layout={after.Layout - before.Layout:0.0}ms preparation={after.Preparation - before.Preparation:0.0}ms " +
            $"upload={after.Upload - before.Upload:0.0}ms layouts={after.Built - before.Built} " +
            $"layout-reuse={after.Reused - before.Reused} retained-bytes={RoadPreviewManagedBytes}");
    }

    private void ValidateRoadPreviewLayoutCache(GameSession session)
    {
        var map = session.Game.Map;
        var context = new CellRect(16, 16, 32, 32);
        var planned = Enumerable.Range(20, 4).ToDictionary(x => map.Index(x, 32), _ => map.Content.Roads.Default);
        var retained = PrepareRoadPreviewLayout(map, planned, context);
        int reused = _roadPreviewLayoutsReused;
        var repeated = PrepareRoadPreviewLayout(map, planned.Reverse().ToDictionary(), context);
        if (_cachedRoadPreviewLayout is not null &&
            (!ReferenceEquals(retained, repeated) || _roadPreviewLayoutsReused != reused + 1))
            throw new InvalidOperationException("Identical road preview overrides did not reuse their exact layout.");
        CompareFresh(retained);
        planned.Add(map.Index(24, 32), map.Content.Roads.Default);
        var extended = PrepareRoadPreviewLayout(map, planned, context);
        if (ReferenceEquals(retained, extended))
            throw new InvalidOperationException("Changed road preview overrides reused a stale layout.");
        CompareFresh(extended);
        planned.Remove(map.Index(24, 32));
        CompareFresh(PrepareRoadPreviewLayout(map, planned, context));

        void CompareFresh(RoadMeshLayout actual)
        {
            var fresh = new RoadMeshLayout(map, RoadCurves.Extract(map, (_, _) => false, planned)
                .Where(path => RoadCurves.Intersects(path, context)).ToArray());
            if (actual.Segments.Count != fresh.Segments.Count)
                throw new InvalidOperationException("Memoized road preview changed segment ownership.");
            for (int index = 0; index < actual.Segments.Count; index++)
            {
                var a = actual.Segments[index];
                var b = fresh.Segments[index];
                if (a.A != b.A || a.B != b.B || a.HeightA != b.HeightA || a.HeightB != b.HeightB ||
                    a.Type != b.Type || a.Bridge != b.Bridge || a.LeftA != b.LeftA || a.LeftB != b.LeftB ||
                    a.RightA != b.RightA || a.RightB != b.RightB ||
                    !a.Road.SequenceEqual(b.Road) || !a.Corridor.SequenceEqual(b.Corridor) ||
                    a.Path.Closed != b.Path.Closed || a.Path.Connected != b.Path.Connected ||
                    !a.Path.SourceCells.SequenceEqual(b.Path.SourceCells) ||
                    !a.Path.Xs.SequenceEqual(b.Path.Xs) || !a.Path.Ys.SequenceEqual(b.Path.Ys))
                    throw new InvalidOperationException("Memoized road preview differs from complete fresh extraction.");
            }
            var baseline = _roadLayout ?? new RoadMeshLayout(map, RoadCurves.Extract(map, (_, _) => false));
            var expected = new RoadSurfaceMeshes(fresh).Prepare(session, 1, 2, baseline);
            var packet = new RoadSurfaceMeshes(actual).Prepare(session, 1, 2, baseline);
            if (!SameMesh(packet.Roads, expected.Roads) ||
                packet.RoadBorderTriangles != expected.RoadBorderTriangles ||
                !packet.PreviewTriangles.SequenceEqual(expected.PreviewTriangles) ||
                packet.PreviewFootprint.Count != expected.PreviewFootprint.Count ||
                packet.PreviewFootprint.Where((polygon, index) =>
                    !polygon.SequenceEqual(expected.PreviewFootprint[index])).Any())
                throw new InvalidOperationException("Memoized road preview changed its actual rendered triangles or footprint.");
        }

        static bool SameMesh(RoadSurfaceMeshes.MeshData? first, RoadSurfaceMeshes.MeshData? second) =>
            first is null ? second is null : second is not null && first.Points.SequenceEqual(second.Points) &&
            first.Colors.SequenceEqual(second.Colors) && (first.Uvs ?? []).SequenceEqual(second.Uvs ?? []) &&
            (first.Normals ?? []).SequenceEqual(second.Normals ?? []) &&
            (first.Indices ?? []).SequenceEqual(second.Indices ?? []);
    }
}
