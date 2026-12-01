using System.Numerics;
using System.Diagnostics;

namespace TermCity.Core.World;

public readonly record struct HeroCollisionBounds(Vector3 Min, Vector3 Max);
public readonly record struct HeroCollisionTriangle(Vector3 A, Vector3 B, Vector3 C);
public readonly record struct HeroCollisionBox(Vector3 Center, Vector3 Size, Quaternion Rotation);
public readonly record struct HeroMoveResult(Vector3 Feet, bool Grounded, bool HitCeiling, Vector3 Normal);
public readonly record struct HeroCollisionQueryProfile(int Triangles, int VolumeCandidates, int SweepCandidates,
    int BoxCandidates, int Samples, double ContainsMilliseconds, double MoveMilliseconds,
    double ObstructedMilliseconds, long AllocatedBytesPerSample);

/// <summary>
/// Immutable, worker-safe world-space collision packet. Contains means a standing volume is clear
/// and inside the prepared bounds. A missing packet is never traversable.
/// </summary>
public sealed class HeroCollisionWorld
{
    private const float Skin = .0002f;
    private const float CellSize = 1;
    private const int Sides = 16;
    public const float MinimumSupportNormalY = .65f;
    private static readonly Vector3[] Ring = Enumerable.Range(0, Sides).Select(i =>
    {
        float angle = (i + .5f) * MathF.Tau / Sides;
        return new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) / MathF.Cos(MathF.PI / Sides);
    }).ToArray();
    private readonly HeroCollisionTriangle[] _triangles;
    private readonly HeroCollisionBox[] _boxes;
    private readonly BoxAxis[][] _boxAxes;
    private readonly int _boxFaceCount;
    private readonly HeroCollisionWorld? _staticGeometry, _additionalGeometry;
    private readonly int _staticTriangleCount, _staticBoxCount, _additionalTriangleCount, _additionalBoxCount;
    private readonly record struct BoxAxis(Vector3 Normal, Vector3 BoxExtent, float Radial, float Vertical);
    private readonly SpatialIndex _cells;
    private readonly SpatialIndex _boxCells;
    public HeroCollisionBounds Bounds { get; }
    public long Version { get; }
    public bool Ready { get; }
    public int TriangleCount => _staticTriangleCount + _additionalTriangleCount + _triangles.Length;
    private int BoxCount => _staticBoxCount + _additionalBoxCount + _boxes.Length;
    private HeroCollisionTriangle TriangleAt(int index) => index < _staticTriangleCount
        ? _staticGeometry!.TriangleAt(index) : index < _staticTriangleCount + _additionalTriangleCount
            ? _additionalGeometry!.TriangleAt(index - _staticTriangleCount)
            : _triangles[index - _staticTriangleCount - _additionalTriangleCount];
    private HeroCollisionBox BoxAt(int index) => index < _staticBoxCount
        ? _staticGeometry!.BoxAt(index) : index < _staticBoxCount + _additionalBoxCount
            ? _additionalGeometry!.BoxAt(index - _staticBoxCount)
            : _boxes[index - _staticBoxCount - _additionalBoxCount];
    private BoxAxis[] BoxAxesAt(int index) => index < _staticBoxCount
        ? _staticGeometry!.BoxAxesAt(index) : index < _staticBoxCount + _additionalBoxCount
            ? _additionalGeometry!.BoxAxesAt(index - _staticBoxCount)
            : _boxAxes[index - _staticBoxCount - _additionalBoxCount];
    private bool IsBoxFace(int index) => index < _staticTriangleCount
        ? _staticGeometry!.IsBoxFace(index) : index < _staticTriangleCount + _additionalTriangleCount
            ? _additionalGeometry!.IsBoxFace(index - _staticTriangleCount)
            : index - _staticTriangleCount - _additionalTriangleCount < _boxFaceCount;

    public static HeroCollisionWorld Combine(IReadOnlyList<HeroCollisionWorld> packets)
    {
        ArgumentNullException.ThrowIfNull(packets);
        if (packets.Count == 0) throw new ArgumentException("Collision composition needs at least one packet.", nameof(packets));
        return Build(0, packets.Count);

        HeroCollisionWorld Build(int first, int count) => count == 1 ? packets[first] :
            new(Build(first, count / 2), Build(first + count / 2, count - count / 2));
    }

    /// <summary>
    /// Assembles complete geometry components under the caller's prepared query window, sharing their
    /// indexes without clipping or re-indexing. Component bounds describe local geometry, not coverage;
    /// the caller must supply all required geometry throughout the prepared window.
    /// </summary>
    public static HeroCollisionWorld Combine(HeroCollisionBounds bounds, IReadOnlyList<HeroCollisionWorld> packets)
    {
        ValidateBounds(bounds);
        ArgumentNullException.ThrowIfNull(packets);
        if (packets.Count == 0) throw new ArgumentException("Collision composition needs at least one packet.", nameof(packets));
        return Build(0, packets.Count);

        HeroCollisionWorld Build(int first, int count) => count == 1
            ? new(bounds, packets[first])
            : new(bounds, Build(first, count / 2), Build(first + count / 2, count - count / 2));
    }

    private HeroCollisionWorld(HeroCollisionBounds bounds, HeroCollisionWorld source)
    {
        Bounds = bounds;
        Ready = source.Ready;
        _staticGeometry = source;
        _staticTriangleCount = source.TriangleCount;
        _staticBoxCount = source.BoxCount;
        _triangles = [];
        _boxes = [];
        _boxAxes = [];
        _cells = source._cells;
        _boxCells = source._boxCells;
    }

    private HeroCollisionWorld(HeroCollisionWorld first, HeroCollisionWorld second)
        : this(first.Bounds, first, second)
    {
        if (first.Bounds != second.Bounds)
            throw new ArgumentException("Composed collision packets must cover the same prepared bounds.", nameof(second));
    }

    private HeroCollisionWorld(HeroCollisionBounds bounds, HeroCollisionWorld first, HeroCollisionWorld second)
    {
        Bounds = bounds;
        Ready = first.Ready && second.Ready;
        _staticGeometry = first;
        _additionalGeometry = second;
        _staticTriangleCount = first.TriangleCount;
        _additionalTriangleCount = second.TriangleCount;
        _staticBoxCount = first.BoxCount;
        _additionalBoxCount = second.BoxCount;
        _triangles = [];
        _boxes = [];
        _boxAxes = [];
        _cells = new(first._cells, second._cells, _staticTriangleCount);
        _boxCells = new(first._boxCells, second._boxCells, _staticBoxCount);
    }

    /// <summary>Opt-in diagnostic over this exact packet; normal queries maintain no mutable counters.</summary>
    public HeroCollisionQueryProfile ProfileQueries(Vector3 feet, float radius, float height, int samples = 300)
    {
        ValidateVolume(feet, radius, height);
        if (samples < 1) throw new ArgumentOutOfRangeException(nameof(samples));
        var displacement = new Vector3(.041f, -.0027f, 0);
        var center = feet + Vector3.UnitY * (height / 2);
        var padding = new Vector3(radius * 1.02f, height / 2, radius * 1.02f);
        int volume = 0, sweep = 0, boxes = 0;
        foreach (int _ in Query(_cells, center - padding, center + padding)) volume++;
        foreach (int _ in Query(_cells, Vector3.Min(center, center + displacement) - padding,
                     Vector3.Max(center, center + displacement) + padding)) sweep++;
        foreach (int _ in Query(_boxCells, center - padding, center + padding)) boxes++;
        var eye = feet + Vector3.UnitY * (height * .8f);
        for (int i = 0; i < 30; i++)
        {
            Contains(feet, radius, height);
            Move(feet, displacement, radius, height);
            Obstructed(eye, eye + Vector3.UnitZ);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        for (int i = 0; i < samples; i++) Contains(feet, radius, height);
        double contains = Stopwatch.GetElapsedTime(started).TotalMilliseconds / samples;
        started = Stopwatch.GetTimestamp();
        for (int i = 0; i < samples; i++) Move(feet, displacement, radius, height);
        double move = Stopwatch.GetElapsedTime(started).TotalMilliseconds / samples;
        started = Stopwatch.GetTimestamp();
        for (int i = 0; i < samples; i++) Obstructed(eye, eye + Vector3.UnitZ);
        double obstructed = Stopwatch.GetElapsedTime(started).TotalMilliseconds / samples;
        return new(TriangleCount, volume, sweep, boxes, samples, contains, move, obstructed,
            (GC.GetAllocatedBytesForCurrentThread() - allocated) / samples);
    }

    public HeroCollisionWorld(HeroCollisionBounds bounds, IEnumerable<HeroCollisionTriangle>? triangles = null,
        IEnumerable<HeroCollisionBox>? boxes = null, long version = 0, bool ready = true,
        HeroCollisionWorld? staticGeometry = null)
    {
        ValidateBounds(bounds);
        Bounds = bounds;
        if (staticGeometry is not null && staticGeometry.Bounds != bounds)
            throw new ArgumentException("Shared collision geometry must cover the same prepared bounds.", nameof(staticGeometry));
        _staticGeometry = staticGeometry;
        _staticTriangleCount = staticGeometry?.TriangleCount ?? 0;
        _staticBoxCount = staticGeometry?.BoxCount ?? 0;
        Version = version;
        Ready = ready && (staticGeometry?.Ready ?? true);
        _boxes = boxes?.ToArray() ?? [];
        _boxAxes = new BoxAxis[_boxes.Length][];
        var rotations = new Dictionary<Quaternion, BoxAxis[]>();
        var faces = new List<HeroCollisionTriangle>();
        for (int boxIndex = 0; boxIndex < _boxes.Length; boxIndex++)
        {
            var box = _boxes[boxIndex];
            if (!Finite(box.Center) || !Finite(box.Size) ||
                box.Size.X <= 0 || box.Size.Y <= 0 || box.Size.Z <= 0 ||
                !float.IsFinite(box.Rotation.LengthSquared()) || MathF.Abs(box.Rotation.LengthSquared() - 1) > .001f)
                throw new ArgumentException("Collision boxes require finite dimensions and a unit rotation.", nameof(boxes));
            if (!rotations.TryGetValue(box.Rotation, out var axes))
                rotations.Add(box.Rotation, axes = PrepareBoxAxes(box.Rotation));
            _boxAxes[boxIndex] = axes;
            Vector3 Corner(int i) => box.Center + Vector3.Transform(
                new Vector3((i & 1) == 0 ? -.5f : .5f, (i & 2) == 0 ? -.5f : .5f,
                    (i & 4) == 0 ? -.5f : .5f) * box.Size, box.Rotation);
            foreach (var (a, b, c, d) in new[] { (0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1),
                         (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3) })
            {
                faces.Add(new(Corner(a), Corner(b), Corner(c)));
                faces.Add(new(Corner(a), Corner(c), Corner(d)));
            }
        }
        _boxFaceCount = faces.Count(t => Vector3.Cross(t.B - t.A, t.C - t.A).LengthSquared() > 1e-12f);
        if (triangles is not null) faces.AddRange(triangles);
        if (faces.Any(t => !Finite(t.A) || !Finite(t.B) || !Finite(t.C)))
            throw new ArgumentException("Collision triangles must be finite.", nameof(triangles));
        _triangles = faces.Where(t => Vector3.Cross(t.B - t.A, t.C - t.A).LengthSquared() > 1e-12f).ToArray();
        _cells = Index(_triangles.Select(t => (Vector3.Min(t.A, Vector3.Min(t.B, t.C)),
            Vector3.Max(t.A, Vector3.Max(t.B, t.C)))));
        _boxCells = Index(_boxes.Select(b =>
        {
            var x = Vector3.Abs(Vector3.Transform(Vector3.UnitX, b.Rotation)) * b.Size.X;
            var y = Vector3.Abs(Vector3.Transform(Vector3.UnitY, b.Rotation)) * b.Size.Y;
            var z = Vector3.Abs(Vector3.Transform(Vector3.UnitZ, b.Rotation)) * b.Size.Z;
            return (b.Center - (x + y + z) / 2, b.Center + (x + y + z) / 2);
        }));
        if (staticGeometry is not null)
        {
            _cells = new(staticGeometry._cells, _cells, _staticTriangleCount);
            _boxCells = new(staticGeometry._boxCells, _boxCells, _staticBoxCount);
        }
    }

    public bool Contains(Vector3 feet, float radius, float height)
    {
        ValidateVolume(feet, radius, height);
        if (!Ready || !Inside(feet, radius, height)) return false;
        var center = feet + Vector3.UnitY * (height / 2);
        var padding = new Vector3(radius * 1.02f, height / 2, radius * 1.02f);
        foreach (int i in Query(_boxCells, center - padding, center + padding))
            if (SweepBox(i, center, Vector3.Zero, radius, height, out _, out _)) return false;
        foreach (int i in Query(_cells, center - padding, center + padding))
            if (!IsBoxFace(i) &&
                SweepTriangle(TriangleAt(i), center, Vector3.Zero, radius, height, out _, out _))
                return false;
        return true;
    }

    public bool SweepProjectile(Vector3 start, Vector3 end, float radius, out float fraction)
    {
        var feet = start - Vector3.UnitY * radius;
        ValidateVolume(feet, radius, radius * 2);
        if (!Finite(end)) throw new ArgumentOutOfRangeException(nameof(end));
        if (!Contains(feet, radius, radius * 2)) { fraction = 0; return true; }
        return Sweep(feet, end - start, radius, radius * 2, out fraction, out _);
    }

    public bool TryResolvePenetration(Vector3 feet, float radius, float height, out Vector3 resolved)
    {
        ValidateVolume(feet, radius, height);
        resolved = feet;
        if (!Ready || !Inside(feet, radius, height)) return false;
        var candidate = feet;
        float limit = height + radius * 2;
        for (int attempt = 0; attempt < 16; attempt++)
        {
            if (Contains(candidate, radius, height))
            {
                resolved = candidate;
                return true;
            }
            var center = candidate + Vector3.UnitY * (height / 2);
            var padding = new Vector3(radius * 1.02f, height / 2, radius * 1.02f);
            var escape = Vector3.Zero;
            foreach (int i in Query(_boxCells, center - padding, center + padding))
                if (SweepBox(i, center, Vector3.Zero, radius, height, out _, out var offset) &&
                    offset.LengthSquared() > escape.LengthSquared()) escape = offset;
            foreach (int i in Query(_cells, center - padding, center + padding))
                if (!IsBoxFace(i) &&
                    SweepTriangle(TriangleAt(i), center, Vector3.Zero, radius, height, out _, out var offset) &&
                    offset.LengthSquared() > escape.LengthSquared()) escape = offset;
            candidate += escape;
            if (escape == Vector3.Zero || Vector3.DistanceSquared(candidate, feet) > limit * limit ||
                !Inside(candidate, radius, height)) return false;
        }
        return false;
    }

    public HeroMoveResult Move(Vector3 feet, Vector3 displacement, float radius, float height)
    {
        ValidateVolume(feet, radius, height);
        if (!Finite(displacement)) throw new ArgumentOutOfRangeException(nameof(displacement));
        if (!Contains(feet, radius, height)) return new(feet, false, false, Vector3.Zero);
        var moved = Slide(feet, displacement, radius, height);
        var horizontal = displacement with { Y = 0 };
        const float step = .75f * WorldScale.UnitsPerFoot;
        if (displacement.Y > 0 || horizontal.LengthSquared() < 1e-10f ||
            Math.Abs(moved.Normal.Y) > .1f ||
            !Sweep(feet, -Vector3.UnitY * .003f, radius, height, out _, out var ground) ||
            ground.Y < MinimumSupportNormalY ||
            Sweep(feet, Vector3.UnitY * step, radius, height, out _, out _))
            return moved;
        var raised = feet + Vector3.UnitY * step;
        if (Sweep(raised, horizontal, radius, height, out _, out _)) return moved;
        raised += horizontal;
        var drop = -Vector3.UnitY * (step + Math.Max(0, -displacement.Y));
        if (!Sweep(raised, drop, radius, height, out float landing, out var support) ||
            support.Y < MinimumSupportNormalY) return moved;
        var stepped = raised + drop * Math.Max(0, landing - Skin / drop.Length());
        if (Vector3.Dot(stepped - feet, horizontal) <= Vector3.Dot(moved.Feet - feet, horizontal) + Skin ||
            !Contains(stepped, radius, height)) return moved;
        return new(stepped, true, false, support);
    }

    private HeroMoveResult Slide(Vector3 feet, Vector3 displacement, float radius, float height)
    {
        bool ceiling = false;
        var normal = Vector3.Zero;
        var remaining = displacement;
        for (int iteration = 0; iteration < 8 && remaining.LengthSquared() > 1e-12f; iteration++)
        {
            if (!Sweep(feet, remaining, radius, height, out float time, out var hit))
            {
                feet += remaining;
                break;
            }
            float advance = Math.Max(0, time - Skin / Math.Max(Skin, remaining.Length()));
            feet += remaining * advance;
            remaining *= 1 - advance;
            float into = Vector3.Dot(remaining, hit);
            if (into < 0) remaining -= hit * into;
            ceiling |= hit.Y < -MinimumSupportNormalY;
            normal = hit;
        }
        bool grounded = Sweep(feet, -Vector3.UnitY * .003f, radius, height, out _, out var support) &&
            support.Y >= MinimumSupportNormalY;
        if (grounded && normal == Vector3.Zero) normal = support;
        return new(feet, grounded, ceiling, normal);
    }

    public bool TryGround(Vector3 feet, float maxDrop, out Vector3 point, out Vector3 normal)
    {
        if (!Finite(feet) || !float.IsFinite(maxDrop) || maxDrop < 0)
            throw new ArgumentOutOfRangeException(nameof(maxDrop));
        point = default;
        normal = default;
        if (!Ready || !Inside(feet, 0, 0)) return false;
        float nearest = maxDrop + Skin;
        var bottom = feet - Vector3.UnitY * maxDrop;
        foreach (int i in Query(_cells, bottom, feet))
        {
            var triangle = TriangleAt(i);
            if (!RayTriangle(feet + Vector3.UnitY * Skin, -Vector3.UnitY, triangle, out float distance) ||
                distance > nearest + Skin) continue;
            var n = Vector3.Normalize(Vector3.Cross(triangle.B - triangle.A, triangle.C - triangle.A));
            if (n.Y < 0) n = -n;
            if (n.Y <= .0001f) continue;
            nearest = distance - Skin;
            point = feet - Vector3.UnitY * nearest;
            normal = n;
        }
        return normal != Vector3.Zero;
    }

    public bool Obstructed(Vector3 start, Vector3 end)
    {
        if (!Finite(start) || !Finite(end)) throw new ArgumentOutOfRangeException(nameof(start));
        if (!Ready || !Inside(start, 0, 0) || !Inside(end, 0, 0)) return true;
        foreach (int i in Query(_boxCells, start, end))
        {
            var box = BoxAt(i);
            var local = Vector3.Abs(Vector3.Transform(start - box.Center, Quaternion.Conjugate(box.Rotation)));
            if (local.X < box.Size.X / 2 && local.Y < box.Size.Y / 2 && local.Z < box.Size.Z / 2) return true;
        }
        foreach (int i in Query(_cells, start, end))
            if (RayTriangle(start, end - start, TriangleAt(i), out float time) && time < 1 - 1e-5f && time > 1e-5f)
                return true;
        return false;
    }

    private bool Sweep(Vector3 feet, Vector3 delta, float radius, float height, out float time, out Vector3 normal)
    {
        float earliest = 1;
        var collisionNormal = Vector3.Zero;
        float half = height / 2;
        var center = feet + Vector3.UnitY * half;
        var padding = new Vector3(radius * 1.02f, half, radius * 1.02f);
        var min = Vector3.Min(center, center + delta) - padding;
        var max = Vector3.Max(center, center + delta) + padding;
        foreach (int i in Query(_boxCells, min, max))
            if (SweepBox(i, center, delta, radius, height, out float t, out var n) &&
                t <= earliest && Vector3.Dot(delta, n) < -1e-7f)
            {
                earliest = t;
                collisionNormal = n;
            }
        foreach (int i in Query(_cells, min, max))
            if (!IsBoxFace(i) && SweepTriangle(TriangleAt(i), center, delta, radius, height, out float t, out var n) &&
                t <= earliest && Vector3.Dot(delta, n) < -1e-7f)
            {
                earliest = t;
                collisionNormal = n;
            }
        void Boundary(float distance, float velocity, Vector3 inward)
        {
            if (velocity >= 0) return;
            float t = distance / -velocity;
            if (t >= 0 && t <= earliest) { earliest = t; collisionNormal = inward; }
        }
        Boundary(feet.X - radius - Bounds.Min.X, delta.X, Vector3.UnitX);
        Boundary(Bounds.Max.X - feet.X - radius, -delta.X, -Vector3.UnitX);
        Boundary(feet.Z - radius - Bounds.Min.Z, delta.Z, Vector3.UnitZ);
        Boundary(Bounds.Max.Z - feet.Z - radius, -delta.Z, -Vector3.UnitZ);
        Boundary(feet.Y - Bounds.Min.Y, delta.Y, Vector3.UnitY);
        Boundary(Bounds.Max.Y - feet.Y - height, -delta.Y, -Vector3.UnitY);
        time = earliest;
        normal = collisionNormal;
        return normal != Vector3.Zero;
    }

    private static BoxAxis[] PrepareBoxAxes(Quaternion rotation)
    {
        var x = Vector3.Transform(Vector3.UnitX, rotation);
        var y = Vector3.Transform(Vector3.UnitY, rotation);
        var z = Vector3.Transform(Vector3.UnitZ, rotation);
        var axes = new List<BoxAxis>();
        void Axis(Vector3 axis)
        {
            if (axis.LengthSquared() < 1e-12f) return;
            axis = Vector3.Normalize(axis);
            if (axes.Any(a => a.Normal == axis || a.Normal == -axis)) return;
            float radial = 0;
            foreach (var vertex in Ring) radial = Math.Max(radial, Vector3.Dot(vertex, axis));
            axes.Add(new(axis, new(Math.Abs(Vector3.Dot(axis, x)), Math.Abs(Vector3.Dot(axis, y)),
                Math.Abs(Vector3.Dot(axis, z))), radial, Math.Abs(axis.Y)));
        }
        Axis(Vector3.UnitY); Axis(x); Axis(y); Axis(z);
        Axis(Vector3.Cross(Vector3.UnitY, x));
        Axis(Vector3.Cross(Vector3.UnitY, y));
        Axis(Vector3.Cross(Vector3.UnitY, z));
        for (int i = 0; i < Sides; i++)
        {
            var edge = Ring[(i + 1) % Sides] - Ring[i];
            Axis(Vector3.Cross(edge, Vector3.UnitY));
            Axis(Vector3.Cross(edge, x)); Axis(Vector3.Cross(edge, y)); Axis(Vector3.Cross(edge, z));
        }
        return axes.ToArray();
    }

    private bool SweepBox(int index, Vector3 center, Vector3 delta, float radius, float height,
        out float time, out Vector3 normal)
    {
        var box = BoxAt(index);
        float enter = float.NegativeInfinity, exit = float.PositiveInfinity;
        normal = default;
        time = 0;
        var relative = box.Center - center;
        var half = box.Size / 2;
        float separation = float.PositiveInfinity;
        foreach (var axis in BoxAxesAt(index))
        {
            float extent = axis.Radial * radius + axis.Vertical * height / 2 + Vector3.Dot(axis.BoxExtent, half);
            float projection = Vector3.Dot(relative, axis.Normal);
            float low = projection - extent, high = projection + extent;
            float velocity = Vector3.Dot(delta, axis.Normal);
            if (Math.Abs(velocity) < 1e-8f)
            {
                if (low >= -1e-6f || high <= 1e-6f) return false;
                if (delta == Vector3.Zero && Math.Min(-low, high) < separation)
                {
                    separation = Math.Min(-low, high);
                    normal = axis.Normal * (-low < high ? low - Skin : high + Skin);
                }
                continue;
            }
            float first = low / velocity, last = high / velocity;
            if (first > last) (first, last) = (last, first);
            if (first > enter)
            {
                enter = first;
                normal = velocity > 0 ? -axis.Normal : axis.Normal;
            }
            exit = Math.Min(exit, last);
            if (enter > exit) return false;
        }
        time = Math.Max(0, enter);
        if (delta == Vector3.Zero) return true;
        return enter >= -1e-5f && exit >= 0 && enter <= 1;
    }

    // A circumscribed sixteen-sided upright prism is a conservative human cylinder.
    // Continuous SAT includes triangle edges, so thin walls and roof seams cannot tunnel.
    private static bool SweepTriangle(HeroCollisionTriangle triangle, Vector3 center, Vector3 delta,
        float radius, float height, out float time, out Vector3 normal)
    {
        float enter = float.NegativeInfinity, exit = float.PositiveInfinity;
        var entering = Vector3.Zero;
        var escape = Vector3.Zero;
        float separation = float.PositiveInfinity;
        bool separated = false;
        void Axis(Vector3 axis)
        {
            if (separated || axis.LengthSquared() < 1e-12f) return;
            axis = Vector3.Normalize(axis);
            float radial = 0;
            foreach (var vertex in Ring) radial = Math.Max(radial, Vector3.Dot(vertex, axis) * radius);
            float extent = radial + Math.Abs(axis.Y) * height / 2;
            float a = Vector3.Dot(triangle.A - center, axis);
            float b = Vector3.Dot(triangle.B - center, axis);
            float c = Vector3.Dot(triangle.C - center, axis);
            float low = Math.Min(a, Math.Min(b, c)) - extent;
            float high = Math.Max(a, Math.Max(b, c)) + extent;
            float velocity = Vector3.Dot(delta, axis);
            if (Math.Abs(velocity) < 1e-8f)
            {
                if (low >= -1e-6f || high <= 1e-6f) separated = true;
                else if (delta == Vector3.Zero && Math.Min(-low, high) < separation)
                {
                    separation = Math.Min(-low, high);
                    escape = axis * (-low < high ? low - Skin : high + Skin);
                }
                return;
            }
            float first = low / velocity, last = high / velocity;
            if (first > last) (first, last) = (last, first);
            if (first > enter)
            {
                enter = first;
                entering = velocity > 0 ? -axis : axis;
            }
            exit = Math.Min(exit, last);
            if (enter > exit) separated = true;
        }
        Axis(Vector3.UnitY);
        if (separated) { time = 0; normal = default; return false; }
        var firstEdge = triangle.B - triangle.A;
        var secondEdge = triangle.C - triangle.B;
        var thirdEdge = triangle.A - triangle.C;
        Axis(Vector3.Cross(firstEdge, triangle.C - triangle.A));
        Axis(Vector3.Cross(firstEdge, Vector3.UnitY));
        Axis(Vector3.Cross(secondEdge, Vector3.UnitY));
        Axis(Vector3.Cross(thirdEdge, Vector3.UnitY));
        for (int i = 0; i < Sides && !separated; i++)
        {
            var edge = Ring[(i + 1) % Sides] - Ring[i];
            Axis(Vector3.Cross(edge, Vector3.UnitY));
            Axis(Vector3.Cross(edge, firstEdge));
            Axis(Vector3.Cross(edge, secondEdge));
            Axis(Vector3.Cross(edge, thirdEdge));
        }
        time = Math.Max(0, enter);
        normal = delta == Vector3.Zero ? escape : entering;
        if (delta == Vector3.Zero) return !separated;
        return !separated && enter >= -1e-5f && exit >= 0 && enter <= 1;
    }

    private static bool RayTriangle(Vector3 origin, Vector3 direction, HeroCollisionTriangle triangle, out float time)
    {
        time = 0;
        var edge1 = triangle.B - triangle.A;
        var edge2 = triangle.C - triangle.A;
        var h = Vector3.Cross(direction, edge2);
        float determinant = Vector3.Dot(edge1, h);
        if (Math.Abs(determinant) < 1e-8f) return false;
        float inverse = 1 / determinant;
        var s = origin - triangle.A;
        float u = Vector3.Dot(s, h) * inverse;
        if (u < -1e-6f || u > 1 + 1e-6f) return false;
        var q = Vector3.Cross(s, edge1);
        float v = Vector3.Dot(direction, q) * inverse;
        if (v < -1e-6f || u + v > 1 + 1e-6f) return false;
        time = Vector3.Dot(edge2, q) * inverse;
        return time >= 0;
    }

    private bool Inside(Vector3 feet, float radius, float height) =>
        feet.X - radius >= Bounds.Min.X && feet.X + radius <= Bounds.Max.X &&
        feet.Z - radius >= Bounds.Min.Z && feet.Z + radius <= Bounds.Max.Z &&
        feet.Y >= Bounds.Min.Y && feet.Y + height <= Bounds.Max.Y;

    private sealed class SpatialIndex
    {
        private readonly record struct Entry(Vector3 Min, Vector3 Max, int X, int Z);
        private readonly Entry[] _entries;
        private readonly Dictionary<(int X, int Z), int[]> _cells;
        private readonly int _minX, _minZ, _maxX, _maxZ;
        private readonly (SpatialIndex Index, int Offset)[] _parts;

        internal SpatialIndex(IEnumerable<(Vector3 Min, Vector3 Max)> bounds)
        {
            _parts = [(this, 0)];
            _entries = bounds.Select(b => new Entry(b.Min, b.Max, Cell(b.Min.X), Cell(b.Min.Z))).ToArray();
            var cells = new Dictionary<(int X, int Z), List<int>>();
            _minX = _minZ = int.MaxValue;
            _maxX = _maxZ = int.MinValue;
            for (int index = 0; index < _entries.Length; index++)
            {
                var entry = _entries[index];
                int right = Cell(entry.Max.X), bottom = Cell(entry.Max.Z);
                _minX = Math.Min(_minX, entry.X); _minZ = Math.Min(_minZ, entry.Z);
                _maxX = Math.Max(_maxX, right); _maxZ = Math.Max(_maxZ, bottom);
                for (int z = entry.Z; z <= bottom; z++)
                    for (int x = entry.X; x <= right; x++)
                    {
                        if (!cells.TryGetValue((x, z), out var list)) cells.Add((x, z), list = []);
                        list.Add(index);
                    }
            }
            _cells = cells.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        }

        internal SpatialIndex(SpatialIndex prefix, SpatialIndex local, int offset)
        {
            _entries = [];
            _cells = [];
            _parts = prefix._parts.Concat(local._parts.Select(part => (part.Index, part.Offset + offset))).ToArray();
            _minX = Math.Min(prefix._minX, local._minX); _minZ = Math.Min(prefix._minZ, local._minZ);
            _maxX = Math.Max(prefix._maxX, local._maxX); _maxZ = Math.Max(prefix._maxZ, local._maxZ);
        }

        internal struct Query
        {
            private readonly SpatialIndex _index;
            private readonly Vector3 _min, _max;
            private readonly int _minX, _minZ, _maxX, _maxZ;
            private int _nextX, _nextZ, _x, _z, _offset;
            private int[] _bucket;
            private int _part, _currentPart;
            public int Current { get; private set; }

            internal Query(SpatialIndex index, Vector3 a, Vector3 b)
            {
                _index = index;
                _min = Vector3.Min(a, b) - new Vector3(Skin);
                _max = Vector3.Max(a, b) + new Vector3(Skin);
                _minX = Math.Max(index._minX, Cell(_min.X));
                _minZ = Math.Max(index._minZ, Cell(_min.Z));
                _maxX = Math.Min(index._maxX, Cell(_max.X));
                _maxZ = Math.Min(index._maxZ, Cell(_max.Z));
                _nextX = _minX; _nextZ = _minZ;
                _x = _z = _offset = Current = 0;
                _bucket = [];
                _part = index._parts.Length;
                _currentPart = 0;
            }

            public readonly Query GetEnumerator() => this;

            public bool MoveNext()
            {
                while (true)
                {
                    while (_offset < _bucket.Length)
                    {
                        int candidate = _bucket[_offset++];
                        var part = _index._parts[_currentPart];
                        var entry = part.Index._entries[candidate];
                        // Emit once at the first overlapping grid cell; no per-query visited set.
                        if (_x != Math.Max(entry.X, _minX) || _z != Math.Max(entry.Z, _minZ) ||
                            entry.Max.X < _min.X || entry.Min.X > _max.X ||
                            entry.Max.Y < _min.Y || entry.Min.Y > _max.Y ||
                            entry.Max.Z < _min.Z || entry.Min.Z > _max.Z) continue;
                        Current = candidate + part.Offset;
                        return true;
                    }
                    if (_part < _index._parts.Length)
                    {
                        _currentPart = _part++;
                        _bucket = _index._parts[_currentPart].Index._cells.GetValueOrDefault((_x, _z)) ?? [];
                        _offset = 0;
                        continue;
                    }
                    if (_nextZ > _maxZ || _minX > _maxX) return false;
                    _x = _nextX; _z = _nextZ;
                    _part = 0;
                    _bucket = [];
                    _offset = 0;
                    if (++_nextX > _maxX) { _nextX = _minX; _nextZ++; }
                }
            }
        }
    }

    private static SpatialIndex Index(IEnumerable<(Vector3 Min, Vector3 Max)> bounds) => new(bounds);
    private static SpatialIndex.Query Query(SpatialIndex index, Vector3 a, Vector3 b) => new(index, a, b);

    private static int Cell(float coordinate) => (int)MathF.Floor(coordinate / CellSize);
    private static void ValidateBounds(HeroCollisionBounds bounds)
    {
        if (!Finite(bounds.Min) || !Finite(bounds.Max) ||
            bounds.Min.X >= bounds.Max.X || bounds.Min.Y >= bounds.Max.Y || bounds.Min.Z >= bounds.Max.Z)
            throw new ArgumentOutOfRangeException(nameof(bounds));
    }

    private static bool Finite(Vector3 point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);
    private static void ValidateVolume(Vector3 feet, float radius, float height)
    {
        if (!Finite(feet) || !float.IsFinite(radius) || !float.IsFinite(height) || radius <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius));
    }
}
