using System.Numerics;
using System.Runtime.CompilerServices;
using Clipper2Lib;
using TermCity.Core.World;

namespace TermCity.Core.Rendering;

/// <summary>Immutable local support facets, independent of historical centerline grade generation.</summary>
public sealed class RoadSupportCell
{
    public IReadOnlyList<Vector3> Triangles { get; }
    public IReadOnlyList<IReadOnlyList<Vector2>> Remnants { get; }
    public int RoundedJoins { get; }
    internal long EstimatedBytes { get; }

    internal RoadSupportCell(Vector3[] triangles, IEnumerable<Vector2[]> remnants, int roundedJoins = 0)
    {
        RoundedJoins = roundedJoins;
        Triangles = Array.AsReadOnly(triangles);
        Remnants = Array.AsReadOnly(remnants.Select(polygon =>
            (IReadOnlyList<Vector2>)Array.AsReadOnly(polygon)).ToArray());
        EstimatedBytes = 176L + triangles.LongLength * 12L +
            Remnants.Sum(polygon => 32L + polygon.Count * 8L);
    }

    public bool TryHeightAt(Vector2 point, out float height)
        => TryHeightAt(point.X, point.Y, out height);

    internal bool TryHeightAt(double x, double z, out float height)
    {
        height = default;
        if (!double.IsFinite(x) || !double.IsFinite(z)) return false;
        for (int i = 0; i < Triangles.Count; i += 3)
        {
            var a = Triangles[i]; var b = Triangles[i + 1]; var c = Triangles[i + 2];
            double wa = Orient(Horizontal(b), Horizontal(c), x, z);
            double wb = Orient(Horizontal(c), Horizontal(a), x, z);
            double wc = Orient(Horizontal(a), Horizontal(b), x, z);
            double sum = wa + wb + wc;
            if (sum == 0 || (sum > 0 ? wa < 0 || wb < 0 || wc < 0 : wa > 0 || wb > 0 || wc > 0)) continue;
            height = (float)((a.Y * wa + b.Y * wb + c.Y * wc) / sum);
            return true;
        }
        return false;
    }

    internal void ClosestEdgeHeight(Vector2 point, ref double distanceSquared, ref float height)
    {
        for (int i = 0; i < Triangles.Count; i += 3)
            for (int edge = 0; edge < 3; edge++)
            {
                var a = Triangles[i + edge];
                var b = Triangles[i + (edge + 1) % 3];
                double distance = RoadMeshLayout.SupportPolygons.DistanceToSegmentSquared(
                    point, new(a.X, a.Z), new(b.X, b.Z), out double t);
                if (distance >= distanceSquared) continue;
                distanceSquared = distance;
                height = (float)(a.Y + (b.Y - a.Y) * t);
            }
    }

    private static Vector2 Horizontal(Vector3 point) => new(point.X, point.Z);
    private static double Orient(Vector2 a, Vector2 b, double x, double z) =>
        ((double)b.X - a.X) * (z - a.Y) - ((double)b.Y - a.Y) * (x - a.X);
}

public sealed partial class RoadMeshLayout
{
    private sealed class SupportCache
    {
        internal readonly Dictionary<int, RoadSupportCell> Cells = [];
        internal readonly Dictionary<int, RoadSupportCell> Raw = [];
        private readonly Dictionary<RoadSupportCell, int> _references = [];
        private long _bytes;
        internal long Bytes => Volatile.Read(ref _bytes);

        internal RoadSupportCell Store(Dictionary<int, RoadSupportCell> entries, int key, RoadSupportCell value)
        {
            entries.Add(key, value);
            int count = _references.GetValueOrDefault(value);
            _references[value] = count + 1;
            if (count == 0) Volatile.Write(ref _bytes, _bytes + value.EstimatedBytes);
            return value;
        }

        internal void Clear(Dictionary<int, RoadSupportCell> entries)
        {
            long bytes = _bytes;
            foreach (var value in entries.Values)
            {
                int count = _references[value];
                if (count > 1) _references[value] = count - 1;
                else
                {
                    _references.Remove(value);
                    bytes -= value.EstimatedBytes;
                }
            }
            entries.Clear();
            Volatile.Write(ref _bytes, bytes);
        }
    }
    private readonly ConditionalWeakTable<NaturalHillSurface, SupportCache> _supportCaches = new();

    public long SupportCacheBytes
    {
        get
        {
            long bytes = 0;
            foreach (var pair in _supportCaches)
                bytes += pair.Value.Bytes;
            return bytes;
        }
    }

    public RoadSupportCell SupportCell(int x, int z, NaturalHillSurface? naturalSurface = null)
    {
        if (!_map.InBounds(x, z)) throw new ArgumentOutOfRangeException(nameof(x));
        var natural = naturalSurface ?? TerrainSprite.CaptureNaturalSurface(_map);
        if (natural.Width != _map.Width || natural.Height != _map.Height)
            throw new ArgumentException("Road support and terrain dimensions must agree.", nameof(naturalSurface));
        var cache = _supportCaches.GetValue(natural, _ => new());
        lock (cache)
        {
            int cell = _map.Index(x, z);
            if (cache.Cells.TryGetValue(cell, out var retained)) return retained;
            if (cache.Cells.Count >= 4096) cache.Clear(cache.Cells);
            if (cache.Raw.Count >= 8192) cache.Clear(cache.Raw);
            RoadSupportCell Raw(int cx, int cz)
            {
                int index = _map.Index(cx, cz);
                if (!cache.Raw.TryGetValue(index, out var value))
                    value = cache.Store(cache.Raw, index, BuildSupportCell(cx, cz, natural));
                return value;
            }
            var raw = Raw(x, z);
            if (raw.Triangles.Count == 0) return cache.Store(cache.Cells, cell, raw);
            var nodes = raw.Triangles.ToList();
            foreach (var (dx, dz) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                if (_map.InBounds(x + dx, z + dz))
                    nodes.AddRange(Raw(x + dx, z + dz).Triangles.Where(point =>
                        point.X >= x && point.X <= x + 1 && point.Z >= z && point.Z <= z + 1));
            var points = nodes.DistinctBy(point => (point.X, point.Z)).ToArray();
            var conformed = new List<Vector3>();
            for (int face = 0; face < raw.Triangles.Count; face += 3)
            {
                var a = raw.Triangles[face]; var b = raw.Triangles[face + 1]; var c = raw.Triangles[face + 2];
                var boundary = new List<Vector3>();
                Edge(a, b); Edge(b, c); Edge(c, a);
                if (boundary.Count == 3) { conformed.AddRange(boundary); continue; }
                var center = (a + b + c) / 3;
                for (int i = 0; i < boundary.Count; i++)
                {
                    if (SupportPolygons.Cross(new(boundary[i].X - center.X, boundary[i].Z - center.Z),
                        new(boundary[(i + 1) % boundary.Count].X - center.X, boundary[(i + 1) % boundary.Count].Z - center.Z)) == 0)
                        continue;
                    conformed.Add(center); conformed.Add(boundary[i]); conformed.Add(boundary[(i + 1) % boundary.Count]);
                }
                void Edge(Vector3 start, Vector3 end)
                {
                    var delta = new Vector2(end.X - start.X, end.Z - start.Z);
                    double length = (double)delta.X * delta.X + (double)delta.Y * delta.Y;
                    // Repeated natural-facet clipping has the same four-ULP bound as support queries.
                    double rounding = 4 * (Math.Abs(delta.X) * Math.Max(Ulp(start.Z), Ulp(end.Z)) +
                        Math.Abs(delta.Y) * Math.Max(Ulp(start.X), Ulp(end.X)));
                    var cuts = points.Select(point => (Point: point,
                        T: (((double)point.X - start.X) * delta.X + ((double)point.Z - start.Z) * delta.Y) / length))
                        .Where(cut => cut.T >= 0 && cut.T < 1 &&
                            Math.Abs(SupportPolygons.Cross(delta,
                                new(cut.Point.X - start.X, cut.Point.Z - start.Z))) <= rounding)
                        .OrderBy(cut => cut.T);
                    foreach (var cut in cuts)
                        if (boundary.Count == 0 || boundary[^1] != cut.Point) boundary.Add(cut.Point);
                }
                static float Ulp(float value) => MathF.BitIncrement(value) - value;
            }
            return cache.Store(cache.Cells, cell,
                new(conformed.ToArray(), raw.Remnants.Select(polygon => polygon.ToArray()), raw.RoundedJoins));
        }
    }

    public float SupportHeightAt(Vector2 point, NaturalHillSurface? naturalSurface = null)
    {
        // Godot's clipped cut edges and the shared facets can differ by float rounding.
        // Only reconcile endpoints within the existing edge-splitting precision, and
        // interpolate the actual emitted facet rather than the analytic shoulder.
        float tolerance = Math.Max(.0001f, 4 * Math.Max(MathF.BitIncrement(point.X) - point.X,
            MathF.BitIncrement(point.Y) - point.Y));
        int minX = Math.Max(0, (int)MathF.Floor(point.X - tolerance));
        int maxX = Math.Min(_map.Width - 1, (int)MathF.Floor(point.X + tolerance));
        int minZ = Math.Max(0, (int)MathF.Floor(point.Y - tolerance));
        int maxZ = Math.Min(_map.Height - 1, (int)MathF.Floor(point.Y + tolerance));
        for (int cz = minZ; cz <= maxZ; cz++)
            for (int cx = minX; cx <= maxX; cx++)
                if (SupportCell(cx, cz, naturalSurface).TryHeightAt(point, out float exact)) return exact;
        if (InRoadInterior(point)) return HeightAt(point);
        double distanceSquared = (double)tolerance * tolerance;
        float height = 0;
        for (int cz = minZ; cz <= maxZ; cz++)
            for (int cx = minX; cx <= maxX; cx++)
                SupportCell(cx, cz, naturalSurface).ClosestEdgeHeight(point, ref distanceSquared, ref height);
        if (distanceSquared < (double)tolerance * tolerance) return height;
        if (Near(point).Any(segment => SupportPolygons.Contains(segment.Road, point))) return HeightAt(point);
        foreach (var segment in Near(point))
            for (int i = 0; i < segment.Road.Length; i++)
                if (SupportPolygons.DistanceToSegmentSquared(point, segment.Road[i],
                    segment.Road[(i + 1) % segment.Road.Length], out _) < (double)tolerance * tolerance)
                    return HeightAt(point);
        throw new InvalidOperationException($"Road support point {point} has no shared facet.");
    }

    private RoadSupportCell BuildSupportCell(int x, int z, NaturalHillSurface natural)
    {
        Vector2[] tile = [new(x, z), new(x + 1, z), new(x + 1, z + 1), new(x, z + 1)];
        var nearby = AtCell(x, z).Where(segment => OverlapsCell(segment.Corridor, x, z))
            .OrderByDescending(segment => segment.Type.Rank).ToArray();
        if (nearby.Length == 0) return new([], []);
        var unassigned = new List<Vector2[]> { tile };
        var corridors = new List<Vector2[]>();
        foreach (var segment in nearby)
        {
            foreach (var piece in unassigned)
                AddArea(corridors, SupportPolygons.Intersect(piece, segment.Corridor));
            unassigned = SupportPolygons.Difference(unassigned, segment.Corridor);
        }
        var unpaved = new List<Vector2[]> { tile };
        foreach (var segment in nearby)
            unpaved = SupportPolygons.Difference(unpaved, segment.Road);
        var shoulders = new List<Vector2[]>();
        foreach (var corridor in corridors)
            foreach (var piece in unpaved)
                AddArea(shoulders, SupportPolygons.Intersect(piece, corridor));
        var remnants = BuildSupportRemnants(x, z, natural, nearby, out int roundedJoins);
        foreach (var remnant in remnants)
            foreach (var triangle in SupportPolygons.Triangulate(remnant))
                shoulders.Add(triangle);
        var vertices = new List<Vector3>();
        foreach (var polygon in shoulders)
            foreach (var triangle in SupportPolygons.Triangulate(polygon))
            {
                if (!_map.TerrainAt(x, z).Buildable)
                {
                    Add(triangle[0]); Add(triangle[1]); Add(triangle[2]);
                    continue;
                }
                foreach (var face in natural.ConformTriangle(x, z, triangle[0], triangle[1], triangle[2]))
                {
                    Add(new(face.A.Position.X, face.A.Position.Z));
                    Add(new(face.B.Position.X, face.B.Position.Z));
                    Add(new(face.C.Position.X, face.C.Position.Z));
                }
            }
        return new(vertices.ToArray(), remnants, roundedJoins);

        void Add(Vector2 point)
        {
            float height = natural.BoundarySample(Math.Clamp(point.X, 0, natural.Width),
                Math.Clamp(point.Y, 0, natural.Height)).Height;
            vertices.Add(new(point.X, SupportedShoulderHeight(point, height, false), point.Y));
        }
        static void AddArea(List<Vector2[]> polygons, Vector2[] polygon)
        {
            if (SupportPolygons.Area(polygon) > 0) polygons.Add(polygon);
        }
    }

    private List<Vector2[]> BuildSupportRemnants(int x, int z, NaturalHillSurface natural, Segment[] nearby,
        out int roundedJoins)
    {
        roundedJoins = 0;
        float terrain = TerrainSprite.Elevation(_map, x, z);
        if (terrain <= 0 || natural.HasFoundationAt(x, z) || nearby.All(segment => segment.Bridge) ||
            nearby.All(segment => !segment.Bridge && segment.HeightA == terrain && segment.HeightB == terrain) &&
            TerrainSprite.WaterSurface(_map, x + .5, z + .5) == 0) return [];
        var origin = new Vector2(x, z);
        var pieces = new List<Vector2[]> { new[] { Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY } };
        foreach (var segment in nearby)
            pieces = SupportPolygons.Difference(pieces, segment.Corridor.Select(point => point - origin).ToArray());
        var remnants = new List<Vector2[]>();
        // Convex clip fragments must be rejoined before testing terrain width.
        float grid = Math.Max(.00001f, Math.Max(MathF.BitIncrement(x) - x, MathF.BitIncrement(z) - z));
        List<Vector2[]> loops;
        try { loops = SupportPolygons.ExteriorLoops(pieces, grid); }
        catch (InvalidOperationException error)
        {
            throw new InvalidOperationException($"Road support remnant at {x},{z}: {error.Message}", error);
        }
        foreach (var piece in loops)
        {
            if (SupportPolygons.Area(piece) < .000001) continue;
            if (IsThinRemnant(piece) && piece.All(point => TryHeightAt(point + origin, out _, false)))
            {
                remnants.Add(piece);
                continue;
            }
            for (int i = 0; i < piece.Length; i++)
            {
                var before = piece[(i + piece.Length - 1) % piece.Length];
                var corner = piece[i]; var after = piece[(i + 1) % piece.Length];
                if (Vector2.DistanceSquared(corner, before) < .000001f ||
                    Vector2.DistanceSquared(corner, after) < .000001f) continue;
                if (SupportPolygons.Cross(corner - before, after - corner) <= 1e-6) continue;
                bool incoming = OnBoundary(before, corner);
                if (incoming == OnBoundary(corner, after)) continue;
                var midpoint = (corner + (incoming ? before : after)) / 2;
                int nx = x, nz = z;
                if (Math.Abs(midpoint.X) < .0001f) nx--;
                else if (Math.Abs(midpoint.X - 1) < .0001f) nx++;
                else if (Math.Abs(midpoint.Y) < .0001f) nz--;
                else nz++;
                if (!_map.InBounds(nx, nz) || TerrainSprite.Elevation(_map, nx, nz) >= terrain) continue;
                var clearance = UnsupportedTerraceTip(incoming ? after : before, corner, incoming ? before : after);
                if (clearance.Length == 0) clearance = RoundedTerraceCorner(before, corner, after);
                if (!clearance.All(point => TryHeightAt(point + origin, out _, false))) continue;
                foreach (var triangle in SupportPolygons.Triangulate(piece))
                foreach (var clearanceTriangle in SupportPolygons.Triangulate(clearance))
                {
                    var rounded = SupportPolygons.Snap(SupportPolygons.Intersect(triangle, clearanceTriangle), grid);
                    if (SupportPolygons.Area(rounded) < .000001) continue;
                    var disjoint = new List<Vector2[]> { rounded };
                    foreach (var existing in remnants)
                        foreach (var cutter in SupportPolygons.Triangulate(existing))
                        {
                            var next = new List<Vector2[]>();
                            foreach (var polygon in disjoint)
                            {
                                var overlap = SupportPolygons.Snap(SupportPolygons.Intersect(polygon, cutter), grid);
                                if (SupportPolygons.Area(overlap) <= (double)grid * grid / 2)
                                    next.Add(polygon);
                                else
                                    next.AddRange(SupportPolygons.Difference([polygon], cutter)
                                        .Select(part => SupportPolygons.Snap(part, grid))
                                        .Where(part => SupportPolygons.Area(part) > 0));
                            }
                            disjoint = next;
                        }
                    remnants.AddRange(disjoint);
                    roundedJoins += disjoint.Count;
                }
            }
        }
        return remnants.Select(polygon => polygon.Select(point => point + origin).ToArray()).ToList();

        static bool OnBoundary(Vector2 a, Vector2 b) =>
            Math.Abs(a.X) < .0001f && Math.Abs(b.X) < .0001f ||
            Math.Abs(a.X - 1) < .0001f && Math.Abs(b.X - 1) < .0001f ||
            Math.Abs(a.Y) < .0001f && Math.Abs(b.Y) < .0001f ||
            Math.Abs(a.Y - 1) < .0001f && Math.Abs(b.Y - 1) < .0001f;
    }

    internal static class SupportPolygons
    {
        internal static double Cross(Vector2 a, Vector2 b) => (double)a.X * b.Y - (double)a.Y * b.X;
        internal static double DistanceToSegmentSquared(Vector2 point, Vector2 a, Vector2 b, out double t)
        {
            double dx = (double)b.X - a.X, dz = (double)b.Y - a.Y;
            double length = dx * dx + dz * dz;
            t = length == 0 ? 0 : Math.Clamp(((point.X - (double)a.X) * dx + (point.Y - (double)a.Y) * dz) / length, 0, 1);
            double ex = point.X - (a.X + dx * t), ez = point.Y - (a.Y + dz * t);
            return ex * ex + ez * ez;
        }
        internal static Vector2[] Snap(IEnumerable<Vector2> points, float grid) =>
            ConvexHull(points.Select(point => new Vector2(
                (float)Math.Round(point.X / grid) * grid, (float)Math.Round(point.Y / grid) * grid)));
        internal static double Area(IReadOnlyList<Vector2> polygon)
        {
            double area = 0;
            for (int i = 1; i + 1 < polygon.Count; i++) area += Cross(polygon[i] - polygon[0], polygon[i + 1] - polygon[0]);
            return area / 2;
        }
        internal static bool Contains(Vector2[] polygon, Vector2 point)
        {
            double sign = Math.Sign(Area(polygon));
            for (int i = 0; i < polygon.Length; i++)
            {
                var a = polygon[i]; var b = polygon[(i + 1) % polygon.Length];
                if ((((double)b.X - a.X) * ((double)point.Y - a.Y) -
                    ((double)b.Y - a.Y) * ((double)point.X - a.X)) * sign < 0) return false;
            }
            return sign != 0;
        }
        internal static Vector2[] Intersect(Vector2[] polygon, Vector2[] boundary)
        {
            if (Area(boundary) < 0) boundary = boundary.Reverse().ToArray();
            for (int edge = 0; edge < boundary.Length && polygon.Length >= 3; edge++)
                polygon = Clip(polygon, boundary[edge], boundary[(edge + 1) % boundary.Length], true);
            return polygon;
        }
        internal static List<Vector2[]> Difference(List<Vector2[]> polygons, Vector2[] boundary)
        {
            if (Area(boundary) < 0) boundary = boundary.Reverse().ToArray();
            var result = new List<Vector2[]>();
            foreach (var polygon in polygons)
            {
                var inside = polygon;
                for (int edge = 0; edge < boundary.Length && inside.Length >= 3; edge++)
                {
                    var outside = Clip(inside, boundary[edge], boundary[(edge + 1) % boundary.Length], false);
                    if (Area(outside) > 0) result.Add(outside);
                    inside = Clip(inside, boundary[edge], boundary[(edge + 1) % boundary.Length], true);
                }
            }
            return result;
        }
        internal static Vector2[] Clip(Vector2[] polygon, Vector2 a, Vector2 b, bool inside)
        {
            if (polygon.Length == 0) return [];
            var result = new List<Vector2>();
            var edge = b - a;
            double Distance(Vector2 point) => Cross(edge, point - a) * (inside ? 1 : -1);
            var previous = polygon[^1]; double before = Distance(previous);
            foreach (var current in polygon)
            {
                double after = Distance(current);
                if ((before >= 0) != (after >= 0))
                {
                    double t = before / (before - after);
                    result.Add(new((float)(previous.X + ((double)current.X - previous.X) * t),
                        (float)(previous.Y + ((double)current.Y - previous.Y) * t)));
                }
                if (after >= 0) result.Add(current);
                previous = current; before = after;
            }
            // Every caller clips a convex piece. Float projection must not introduce a reflex sliver.
            return ConvexHull(result);
        }
        private static Vector2[] ConvexHull(IEnumerable<Vector2> points)
        {
            var sorted = points.Distinct().OrderBy(point => point.X).ThenBy(point => point.Y).ToArray();
            if (sorted.Length < 3) return sorted;
            var hull = new List<Vector2>();
            foreach (var point in sorted)
            {
                while (hull.Count >= 2 && Cross(hull[^1] - hull[^2], point - hull[^2]) <= 0)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            int lower = hull.Count;
            for (int i = sorted.Length - 2; i >= 0; i--)
            {
                var point = sorted[i];
                while (hull.Count > lower && Cross(hull[^1] - hull[^2], point - hull[^2]) <= 0)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            hull.RemoveAt(hull.Count - 1);
            return hull.ToArray();
        }
        private static Vector2[] Clean(IEnumerable<Vector2> points)
        {
            var result = new List<Vector2>();
            foreach (var point in points)
                if (result.Count == 0 || result[^1] != point) result.Add(point);
            if (result.Count > 1 && result[0] == result[^1]) result.RemoveAt(result.Count - 1);
            return result.ToArray();
        }
        internal static IEnumerable<Vector2[]> Triangulate(Vector2[] polygon)
        {
            var clean = Clean(polygon);
            if (Area(clean) < 0) Array.Reverse(clean);
            var loops = SimpleLoops(clean).ToArray();
            if (loops.Length > 1)
            {
                if (loops.Any(loop => Area(loop) < 0))
                    throw new InvalidOperationException($"A road support hole needs partitioning: {string.Join(';', clean)}.");
                foreach (var loop in loops)
                    foreach (var triangle in Triangulate(loop)) yield return triangle;
                yield break;
            }
            var points = (loops.Length == 1 ? loops[0] : clean).ToList();
            if (Area(points) < 0) points.Reverse();
            while (points.Count > 3)
            {
                int ear = -1;
                for (int i = 0; i < points.Count; i++)
                {
                    var a = points[(i + points.Count - 1) % points.Count]; var b = points[i];
                    var c = points[(i + 1) % points.Count];
                    if (Cross(b - a, c - a) == 0) { ear = i; break; }
                    if (Cross(b - a, c - a) < 0) continue;
                    bool contains = points.Where((_, j) => j != i && j != (i + 1) % points.Count &&
                        j != (i + points.Count - 1) % points.Count).Any(p =>
                            Cross(b - a, p - a) >= 0 && Cross(c - b, p - b) >= 0 && Cross(a - c, p - c) >= 0);
                    if (!contains) { ear = i; yield return [a, b, c]; break; }
                }
                if (ear < 0) throw new InvalidOperationException(
                    $"A road support polygon could not be triangulated: {string.Join(';', points)}.");
                points.RemoveAt(ear);
            }
            if (points.Count == 3 && Area(points) > 0) yield return points.ToArray();
        }
        private static IEnumerable<Vector2[]> SimpleLoops(IReadOnlyList<Vector2> ring)
        {
            if (ring.Count == 0) yield break;
            var walk = new List<Vector2>();
            foreach (var point in ring.Append(ring[0]))
            {
                int repeated = walk.IndexOf(point);
                if (repeated < 0) { walk.Add(point); continue; }
                var loop = Clean(walk.Skip(repeated));
                if (Area(loop) != 0) yield return loop;
                walk.RemoveRange(repeated + 1, walk.Count - repeated - 1);
            }
        }
        internal static List<Vector2[]> ExteriorLoops(List<Vector2[]> pieces, float grid, int depth = 0)
        {
            // Snapping disjoint clip fragments can create overlaps, not just shared reverse edges.
            var polygons = new Paths64(pieces.Select(piece => Snap(piece, grid)).Where(piece => Area(piece) > 0)
                .Select(piece => new Path64(piece.Select(point => new Point64(
                    (long)Math.Round(point.X / grid), (long)Math.Round(point.Y / grid))))));
            var loops = Clipper.Union(polygons, FillRule.NonZero).SelectMany(path => SimpleLoops(
                path.Select(point => new Vector2(point.X * grid, point.Y * grid)).ToArray())).ToList();
            var hole = loops.FirstOrDefault(loop => Area(loop) < 0);
            if (hole is null) return loops;
            if (depth >= 8) throw new InvalidOperationException("A road support hole could not be partitioned.");
            float split = hole.Average(point => point.X);
            var left = pieces.Select(piece => Clip(piece, new(split, -1), new(split, 2), true)).Where(p => Area(p) > 0).ToList();
            var right = pieces.Select(piece => Clip(piece, new(split, -1), new(split, 2), false)).Where(p => Area(p) > 0).ToList();
            return ExteriorLoops(left, grid, depth + 1).Concat(ExteriorLoops(right, grid, depth + 1)).ToList();
        }
    }
}
