using System.Numerics;
using System.Runtime.CompilerServices;
using TermCity.Core.Simulation;
using TermCity.Core.Util;

namespace TermCity.Core.Rendering;

public readonly record struct CavePart(Vector3 Center, Vector3 Size, int Color);
public readonly record struct CaveTriangle(Vector3 A, Vector3 B, Vector3 C);

public sealed class CoreCaveMesh
{
    private readonly Dictionary<(int X, int Z), int[]> _columns;
    public IReadOnlyList<CaveTriangle> Triangles { get; }
    public Vector3 Min { get; }
    public Vector3 Max { get; }
    internal CoreCaveMesh(CaveTriangle[] triangles)
    {
        Triangles = Array.AsReadOnly(triangles);
        Min = triangles.Aggregate(new Vector3(float.PositiveInfinity),
            (min, face) => Vector3.Min(min, Vector3.Min(face.A, Vector3.Min(face.B, face.C))));
        Max = triangles.Aggregate(new Vector3(float.NegativeInfinity),
            (max, face) => Vector3.Max(max, Vector3.Max(face.A, Vector3.Max(face.B, face.C))));
        var columns = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < triangles.Length; i++)
        {
            var face = triangles[i];
            var min = Vector3.Min(face.A, Vector3.Min(face.B, face.C));
            var max = Vector3.Max(face.A, Vector3.Max(face.B, face.C));
            for (int z = (int)MathF.Floor(min.Z); z <= (int)MathF.Floor(max.Z); z++)
                for (int x = (int)MathF.Floor(min.X); x <= (int)MathF.Floor(max.X); x++)
                {
                    if (!columns.TryGetValue((x, z), out var indices)) columns.Add((x, z), indices = []);
                    indices.Add(i);
                }
        }
        _columns = columns.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    internal IEnumerable<CaveTriangle> Near(Vector2 point, double radius)
    {
        var visited = new HashSet<int>();
        for (int z = (int)Math.Floor(point.Y - radius); z <= (int)Math.Floor(point.Y + radius); z++)
            for (int x = (int)Math.Floor(point.X - radius); x <= (int)Math.Floor(point.X + radius); x++)
                if (_columns.TryGetValue((x, z), out var indices))
                    foreach (int i in indices)
                        if (visited.Add(i)) yield return Triangles[i];
    }
}

/// <summary>Shared cave terrain with an open passage, uneven overhangs and outward-splayed rock shoulders.</summary>
public static class CaveArtwork
{
    public const float MouthHeight = 3;
    public const int LatestGeometryVersion = 2;
    private static readonly ConditionalWeakTable<SettlementCave, CoreCaveMesh> Meshes = new();
    private sealed record GroundCoverData(IReadOnlyList<CaveTriangle> Triangles, IReadOnlyDictionary<Vector3, float> Opacity);
    private static readonly ConditionalWeakTable<SettlementCave, GroundCoverData> GroundCovers = new();
    private static readonly CaveTriangle[] FacetedShell = CreateFacetedShell();
    private static readonly CaveTriangle[] HillsideShell = CreateHillsideShell();

    public static CoreCaveMesh Mesh(SettlementCave cave) => Meshes.GetValue(cave, BuildMesh);
    public static IReadOnlyList<CaveTriangle> GroundCover(SettlementCave cave) =>
        GroundCovers.GetValue(cave, CreateGroundCover).Triangles;
    public static float GroundCoverOpacity(SettlementCave cave, Vector3 vertex) =>
        GroundCovers.GetValue(cave, CreateGroundCover).Opacity.TryGetValue(vertex, out float opacity)
            ? opacity : throw new ArgumentException("The vertex must belong to this cave's ground cover.", nameof(vertex));

    private static CoreCaveMesh BuildMesh(SettlementCave cave)
    {
        if (cave.GeometryVersion == 0)
        {
            var legacy = new List<CaveTriangle>();
            foreach (var part in Parts(cave))
            {
                var min = part.Center - part.Size / 2;
                var max = part.Center + part.Size / 2;
                Vector3[] corners =
                [
                    new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z),
                    new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
                    new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z),
                    new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z),
                ];
                foreach (var (a, b, c, d) in new (int, int, int, int)[]
                    { (0, 3, 2, 1), (4, 5, 6, 7), (0, 4, 7, 3), (1, 2, 6, 5), (3, 7, 6, 2), (0, 1, 5, 4) })
                {
                    legacy.Add(new(corners[a], corners[b], corners[c]));
                    legacy.Add(new(corners[a], corners[c], corners[d]));
                }
            }
            return new(legacy.ToArray());
        }
        var source = cave.GeometryVersion switch
        {
            1 => FacetedShell,
            2 => HillsideShell,
            _ => throw new InvalidOperationException($"Unsupported cave geometry version {cave.GeometryVersion}."),
        };
        Vector3 World(Vector3 point)
        {
            var horizontal = cave.World(new(point.X, point.Z));
            return new(horizontal.X, cave.GroundHeight + point.Y, horizontal.Y);
        }
        return new(source.Select(face => new CaveTriangle(World(face.A), World(face.B), World(face.C))).ToArray());
    }

    private static CaveTriangle[] CreateHillsideShell()
    {
        const float front = -.9f, buriedBase = -.04f;
        const int rings = 28, passageColumns = 42, passageRows = 16;
        float[] rockLayers = [0, .08f, .21f, .39f, .61f, .8f, .93f, 1];
        Vector2[] outline =
        [
            new(-10.5f, front), new(-12.4f, -1.7f), new(-15.8f, -2.4f), new(-18.2f, -1.6f),
            new(-20.2f, 1.4f), new(-20.8f, 5.2f),
            new(-18.9f, 8), new(-21, 11.4f), new(-18.2f, 15.2f), new(-17.6f, 18.3f),
            new(-12.2f, 20), new(-9, 22), new(-3.7f, 21.1f), new(1.2f, 23.1f),
            new(5.6f, 21.6f), new(10.9f, 22.3f), new(14.6f, 19.1f), new(17.2f, 17.5f),
            new(16.4f, 13.8f), new(19.8f, 10.8f), new(18.6f, 7.2f), new(20.3f, 4.7f),
            new(20.8f, 3), new(19.8f, -.9f), new(16.8f, -2.3f), new(12.7f, -1.4f), new(10.5f, front),
        ];
        var boundary = new List<Vector2>();
        for (int i = 0; i < outline.Length - 1; i++)
            for (int step = 0; step < 4; step++)
            {
                var a = i == 0 ? outline[0] : outline[i - 1];
                var d = i + 2 < outline.Length ? outline[i + 2] : outline[^1];
                boundary.Add(CaveCurve(a, outline[i], outline[i + 1], d, step / 4f));
            }
        int portalStart = boundary.Count;
        for (int i = 0; i < passageColumns; i++)
        {
            float across = 10.5f - i * .5f;
            boundary.Add(new(across, PortalDepth(across)));
        }
        var center = new Vector2(-2, 7.8f);
        var result = new List<CaveTriangle>();
        (float X, float Z, float Width, float Depth, float Drop, bool AtMouth)[] stalactites =
        [
            (-7.5f, .25f, .9f, .85f, .75f, true),
            (-4.5f, .35f, 1.25f, 1, 1.45f, true),
            (-1.5f, .25f, 1.05f, .9f, 1.55f, true),
            (3.5f, .3f, .75f, .85f, .8f, true),
            (5.5f, .25f, 1.15f, .85f, 1.1f, true),
            (2, 1.2f, 1.25f, 1, 1.65f, false),
            (8, 2, .95f, .85f, .95f, false),
        ];
        static float Roof(float x, float z) => 3.25f + 2.6f * MathF.Sqrt(Math.Max(0, 1 - x * x / (10.5f * 10.5f))) +
            .12f * MathF.Sin(x * .7f) * MathF.Sin(z * .4f) +
            .65f * MathF.Exp(-MathF.Pow((x + 4.2f) / 3.1f, 2)) *
                MathF.Sqrt(Math.Max(0, 1 - x * x / (10.5f * 10.5f)));
        static float EntranceCeiling(float x, float z) => Roof(x, z) -
            .8f * MathF.Sqrt(Math.Max(0, 1 - x * x / (10.5f * 10.5f))) *
            (1 - Smooth((z - front) / 1.8f));
        static float Smooth(float value)
        {
            value = Math.Clamp(value, 0, 1);
            return value * value * (3 - 2 * value);
        }
        static float Fracture(float x, float y)
        {
            float px = x / 2.2f, py = y / 1.3f;
            int cx = (int)MathF.Floor(px), cy = (int)MathF.Floor(py);
            float tx = px - cx, ty = py - cy;
            static float Value(int x, int y) => CellHash.Pick(x + 83, y - 41, 1001) / 500f - 1;
            float a = Value(cx, cy), b = Value(cx + 1, cy);
            float c = Value(cx, cy + 1), d = Value(cx + 1, cy + 1);
            return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
        }
        static float PortalDepth(float x) => front -
            Smooth((10.5f - Math.Abs(x)) / 1.6f) * (.8f + .55f * (Fracture(x * .7f, 0) + 1));
        static float Mass(Vector2 p)
        {
            static float Lobe(Vector2 p, Vector2 center, Vector2 size) =>
                MathF.Exp(-Vector2.Divide(p - center, size).LengthSquared());
            float ridge = 9 * Lobe(p, new(-4, 7), new(13, 10)) +
                5 * Lobe(p, new(8, 12), new(10, 9)) + 3.5f * Lobe(p, new(-9, 15), new(8, 7)) -
                1.4f * Lobe(p, new(4, 13), new(4.5f, 5));
            float bluff = 8.8f * MathF.Exp(-MathF.Pow(p.X / 17, 4) - MathF.Pow((p.Y - 2) / 10, 2));
            ridge = Math.Max(ridge, bluff);
            if (Math.Abs(p.X) <= 10.5f && p.Y <= 7)
                ridge = Math.Max(ridge, Roof(p.X, p.Y) + 1.6f);
            return Math.Max(0, ridge);
        }
        float CeilingHeight(float across, float depth)
        {
            float drop = 0;
            foreach (var spike in stalactites)
            {
                float along = spike.AtMouth ? depth - PortalDepth(across) : depth;
                float distance = MathF.Sqrt(MathF.Pow((across - spike.X) / spike.Width, 2) +
                    MathF.Pow((along - spike.Z) / spike.Depth, 2));
                drop = Math.Max(drop, spike.Drop * Math.Max(0, 1 - distance));
            }
            return Math.Max(2.95f, EntranceCeiling(across, depth) - drop);
        }
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Cross(b - a, c - a).LengthSquared() > 1e-12f) result.Add(new(a, b, c));
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Face(a, b, c); Face(a, c, d);
        }
        Vector3 Top(int ring, int edge)
        {
            var toe = boundary[edge];
            float radial = ring / (float)rings;
            var p = Vector2.Lerp(center, toe, radial);
            float shoulderSpread = toe.Y < 3 && Math.Abs(toe.X) > 10.5f ? 7 : 4;
            var corner = Vector2.Distance(toe, outline[0]) <= Vector2.Distance(toe, outline[^1])
                ? outline[0] : outline[^1];
            var projected = new Vector2(
                Math.Clamp(toe.X + 2 * (p.X - toe.X), Math.Min(toe.X, corner.X), Math.Max(toe.X, corner.X)),
                Math.Clamp(toe.Y + 2 * (p.Y - toe.Y), Math.Min(toe.Y, corner.Y), Math.Max(toe.Y, corner.Y)));
            var terrainToe = edge < portalStart
                ? Vector2.Lerp(toe, projected, Smooth((radial - .5f) / .3f)) : toe;
            float terrainDistance = Vector2.Distance(terrainToe, corner);
            float cliff = edge >= portalStart || edge == 0 ? 1 : Smooth(1 - terrainDistance / shoulderSpread);
            float edgeHeight = Mass(terrainToe) * cliff;
            float height = edgeHeight + (Mass(p) - edgeHeight) * Smooth((1 - radial) / .28f);
            float variation = 1 + .1f * MathF.Exp(-MathF.Pow((p.X + 6) / 7, 2)) -
                .07f * MathF.Exp(-MathF.Pow((p.X - 7) / 6, 2));
            float rearCap = 8.5f * variation * (1 - Smooth((p.Y - 7) / 16));
            float difference = height - rearCap;
            float softened = .5f * (height + rearCap - MathF.Sqrt(difference * difference + .64f));
            height = Math.Max(0, height + (softened - height) * Smooth((p.Y - 5) / 3));
            float support = (Roof(Math.Clamp(p.X, -10.5f, 10.5f), p.Y) + 1.6f) *
                Smooth(1 - (Math.Abs(p.X) - 10.5f) / 2) *
                Smooth(p.Y - front + 1) * (1 - Smooth((p.Y - 7) / 7));
            height = Math.Max(height, support);
            return new(p.X, height, p.Y);
        }
        var crown = Top(0, 0);
        for (int edge = 0; edge < boundary.Count; edge++)
        {
            int next = (edge + 1) % boundary.Count;
            Face(crown, Top(1, edge), Top(1, next));
            for (int ring = 1; ring < rings; ring++)
                Quad(Top(ring, edge), Top(ring + 1, edge), Top(ring + 1, next), Top(ring, next));
            var a = Top(rings, edge); var b = Top(rings, next);
            bool portal = edge >= portalStart;
            float lowA = portal ? CeilingHeight(a.X, a.Z) : buriedBase;
            float lowB = portal ? CeilingHeight(b.X, b.Z) : buriedBase;
            if (portal)
            {
                for (int layer = 0; layer < rockLayers.Length - 1; layer++)
                {
                    float lower = rockLayers[layer], upper = rockLayers[layer + 1];
                    Quad(Rock(a, lowA, lower), Rock(b, lowB, lower),
                        Rock(b, lowB, upper), Rock(a, lowA, upper));
                }
                Quad(new(a.X, buriedBase, a.Z), new(b.X, buriedBase, b.Z),
                    new(b.X, 0, b.Z), new(a.X, 0, a.Z));
            }
            else
            {
                float shoulderA = ShoulderBottom(a), shoulderB = ShoulderBottom(b);
                Quad(new(a.X, buriedBase, a.Z), new(b.X, buriedBase, b.Z),
                    new(b.X, 0, b.Z), new(a.X, 0, a.Z));
                for (int layer = 0; layer < rockLayers.Length - 1; layer++)
                {
                    float lower = rockLayers[layer], upper = rockLayers[layer + 1];
                    Quad(LowerShoulder(a, shoulderA, lower), LowerShoulder(b, shoulderB, lower),
                        LowerShoulder(b, shoulderB, upper), LowerShoulder(a, shoulderA, upper));
                    Quad(Shoulder(a, shoulderA, lower), Shoulder(b, shoulderB, lower),
                        Shoulder(b, shoulderB, upper), Shoulder(a, shoulderA, upper));
                }
            }
            Face(new(center.X, buriedBase, center.Y), new(b.X, buriedBase, b.Z), new(a.X, buriedBase, a.Z));
        }
        float ShoulderBottom(Vector3 top)
        {
            float left = Vector2.Distance(new(top.X, top.Z), outline[0]);
            float right = Vector2.Distance(new(top.X, top.Z), outline[^1]);
            bool nearLeft = left <= right;
            float distance = nearLeft ? left : right;
            float edge = CeilingHeight(nearLeft ? -10.5f : 10.5f, front);
            if (distance < .0001f) return edge;
            return Math.Min(top.Y, Math.Max(0, buriedBase + (edge - buriedBase) * Smooth(1 - distance / 6)));
        }
        float CornerWeight(Vector3 top)
        {
            float distance = Math.Min(Vector2.Distance(new(top.X, top.Z), outline[0]),
                Vector2.Distance(new(top.X, top.Z), outline[^1]));
            return Smooth(1 - distance / 2.5f);
        }
        static float JambOffset(float t) =>
            t is <= 0 or >= 1 ? 0 : .55f * MathF.Sin(t * MathF.PI);
        static float ShoulderRecession(float t) =>
            t is <= 0 or >= 1 ? 0 : .4f * MathF.Sin(t * MathF.PI);
        Vector3 LowerShoulder(Vector3 top, float upper, float t) =>
            new(top.X + MathF.Sign(top.X) * CornerWeight(top) * JambOffset(t), upper * t, top.Z);
        Vector3 Shoulder(Vector3 top, float bottom, float t)
        {
            if (t == 0) return new(top.X, bottom, top.Z);
            if (t == 1) return top;
            float height = bottom + (top.Y - bottom) * t;
            return new(top.X, height, top.Z + CornerWeight(top) * ShoulderRecession(t));
        }
        Vector3 Rock(Vector3 top, float bottom, float t)
        {
            if (t == 0) return new(top.X, bottom, top.Z);
            if (t == 1) return top;
            float envelope = MathF.Sin(t * MathF.PI) *
                Smooth((10.5f - Math.Abs(top.X)) / 1.8f);
            float height = bottom + (top.Y - bottom) * t;
            float left = 1.1f * MathF.Exp(-MathF.Pow((top.X + 8) / 2.4f, 2) -
                MathF.Pow((t - .43f) / .4f, 2));
            float right = 1.3f * MathF.Exp(-MathF.Pow((top.X - 8.2f) / 2.1f, 2) -
                MathF.Pow((t - .55f) / .38f, 2));
            float middleLeft = .38f * MathF.Exp(-MathF.Pow((top.X + 3.8f) / 2.8f, 2) -
                MathF.Pow((t - .7f) / .36f, 2));
            float middleRight = .3f * MathF.Exp(-MathF.Pow((top.X - 3.1f) / 2.6f, 2) -
                MathF.Pow((t - .3f) / .38f, 2));
            float shoulder = Math.Max(left, right);
            height += (.08f + .12f * shoulder) * envelope * Fracture(top.X * .55f, height * .5f);
            float projection = Math.Max(.12f, .3f + left + right + middleLeft + middleRight +
                .18f * Fracture(top.X * .4f, height * .4f));
            float across = top.X + (.05f + .1f * shoulder) * envelope * Fracture(top.X * .5f, height * .5f);
            return new(across, height, top.Z - projection * envelope +
                Smooth(Math.Abs(top.X) - 9.5f) * ShoulderRecession(t));
        }
        Vector3 Ceiling(int x, int z)
        {
            float across = -10.5f + x * .5f;
            float entry = PortalDepth(across);
            float depth = entry + (7 - entry) * z / passageRows;
            return new(across, CeilingHeight(across, depth), depth);
        }
        for (int z = 0; z < passageRows; z++)
        {
            for (int x = 0; x < passageColumns; x++)
                Quad(Ceiling(x, z), Ceiling(x + 1, z), Ceiling(x + 1, z + 1), Ceiling(x, z + 1));
            var left = Ceiling(0, z); var nextLeft = Ceiling(0, z + 1);
            var right = Ceiling(passageColumns, z); var nextRight = Ceiling(passageColumns, z + 1);
            Vector3 Wall(Vector3 ceiling, float t) =>
                new(ceiling.X + MathF.Sign(ceiling.X) * JambOffset(t), ceiling.Y * t, ceiling.Z);
            for (int layer = 0; layer < rockLayers.Length - 1; layer++)
            {
                float lower = rockLayers[layer], upper = rockLayers[layer + 1];
                Quad(Wall(left, lower), Wall(left, upper), Wall(nextLeft, upper), Wall(nextLeft, lower));
                Quad(Wall(right, lower), Wall(nextRight, lower), Wall(nextRight, upper), Wall(right, upper));
            }
        }
        for (int x = 0; x < passageColumns; x++)
        {
            var a = Ceiling(x, passageRows); var b = Ceiling(x + 1, passageRows);
            Vector3 BackWall(Vector3 ceiling, float t) =>
                new(ceiling.X + ceiling.X / 10.5f * JambOffset(t), ceiling.Y * t, 7);
            for (int layer = 0; layer < rockLayers.Length - 1; layer++)
            {
                float lower = rockLayers[layer], upper = rockLayers[layer + 1];
                Quad(BackWall(a, lower), BackWall(a, upper), BackWall(b, upper), BackWall(b, lower));
            }
        }
        for (int x = 0; x < passageColumns; x++)
        {
            float left = -10.5f + x * .5f, right = left + .5f;
            Quad(new(left, 0, PortalDepth(left)), new(left, 0, 7),
                new(right, 0, 7), new(right, 0, PortalDepth(right)));
        }
        return result.ToArray();
    }

    private static GroundCoverData CreateGroundCover(SettlementCave cave)
    {
        _ = Mesh(cave);
        Vector3 World(float x, float z)
        {
            var point = cave.World(new(x, z));
            return new(point.X, cave.GroundHeight + FootpathArtwork.SurfaceLift, point.Y);
        }
        Vector2[] outline =
        [
            new(-10.65f, 7.2f), new(10.65f, 7.2f), new(10.85f, 1.5f), new(10.7f, -.8f),
            new(10, -2.8f), new(7.2f, -4.8f), new(3, -5.7f), new(-1.5f, -5.8f),
            new(-6.3f, -4.7f), new(-9.8f, -3), new(-10.85f, -.9f), new(-10.8f, 2.4f),
        ];
        var points = new List<Vector3>();
        for (int i = 0; i < outline.Length; i++)
            for (int step = 0; step < 4; step++)
            {
                var p = CaveCurve(outline[(i + outline.Length - 1) % outline.Length], outline[i],
                    outline[(i + 1) % outline.Length], outline[(i + 2) % outline.Length], step / 4f);
                points.Add(World(p.X, Math.Clamp(p.Y, cave.GeometryVersion >= 2 ? -5.8f : -3.8f, 7.6f)));
            }
        var middle = World(0, 1);
        var opacity = new Dictionary<Vector3, float> { [middle] = 1 };
        var outer = points.Select(p =>
        {
            var local = new Vector2(p.X - middle.X, p.Z - middle.Z) * 1.06f;
            var world = new Vector3(middle.X + local.X, p.Y, middle.Z + local.Y);
            var offset = new Vector2(world.X - cave.Mouth.X - .5f, world.Z - cave.Mouth.Y - .5f);
            var inward = -cave.Forward;
            float depth = Vector2.Dot(offset, inward);
            float clamped = Math.Clamp(depth, cave.GeometryVersion >= 2 ? -5.95f : -3.95f, 7.95f);
            world += new Vector3(inward.X, 0, inward.Y) * (clamped - depth);
            return world;
        }).ToArray();
        var triangles = new List<CaveTriangle>();
        for (int i = 0; i < points.Count; i++)
        {
            int next = (i + 1) % points.Count;
            opacity[points[i]] = 1;
            opacity[outer[i]] = 0;
            triangles.Add(new(middle, points[i], points[next]));
            triangles.Add(new(points[i], outer[i], outer[next]));
            triangles.Add(new(points[i], outer[next], points[next]));
        }
        return new(Array.AsReadOnly(triangles.ToArray()),
            new System.Collections.ObjectModel.ReadOnlyDictionary<Vector3, float>(opacity));
    }

    private static Vector2 CaveCurve(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t) =>
        .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t +
            (-a + 3 * b - 3 * c + d) * t * t * t);

    private static CaveTriangle[] CreateFacetedShell()
    {
        Vector3[] front =
        [
            new(-14, 0, .7f), new(-13.6f, 2.4f, -.4f), new(-11.8f, 5.8f, -.6f),
            new(-9, 6.7f, .8f), new(-5.1f, 7.9f, .2f), new(-.8f, 5.7f, .9f),
            new(4.1f, 5.6f, .3f), new(8.2f, 4.6f, -.3f), new(11.8f, 3.8f, .4f),
            new(13.8f, 1.3f, -.4f), new(13.5f, 0, 1.3f),
        ];
        Vector3[] ridge =
        [
            new(-13.7f, 0, 3.9f), new(-13.5f, 3.4f, 3), new(-12, 6.1f, 4.3f),
            new(-9.1f, 8.6f, 3.2f), new(-4.9f, 10, 4.7f), new(-1, 7.4f, 3.5f),
            new(3.5f, 6.3f, 4.5f), new(7.5f, 5.6f, 2.8f), new(11.6f, 4.2f, 4.8f),
            new(13.5f, 2.4f, 3.3f), new(13.8f, 0, 4.1f),
        ];
        Vector3[] rear =
        [
            new(-12.2f, 0, 7.6f), new(-13, 2.8f, 7.4f), new(-11.4f, 5.8f, 7.8f),
            new(-7.2f, 7.9f, 7.2f), new(-2.8f, 8.5f, 7.7f), new(1.6f, 6.7f, 7.9f),
            new(5, 5.8f, 7.5f), new(8.3f, 4.6f, 7.9f), new(11.1f, 3.4f, 7.8f),
            new(12.4f, 1.7f, 7.4f), new(12.8f, 0, 7.8f),
        ];
        Vector2[] inner =
        [
            new(-10.5f, 0), new(-10.5f, 2), new(-10.5f, 3.25f), new(-8.3f, 4.05f),
            new(-4.5f, 4.75f), new(-.6f, 4.5f), new(3.1f, 4.9f), new(6.7f, 4.05f),
            new(10.5f, 3.25f), new(10.5f, 1.8f), new(10.5f, 0),
        ];
        var result = new List<CaveTriangle>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool alternate = false)
        {
            if (alternate)
            {
                result.Add(new(a, b, d));
                result.Add(new(b, c, d));
            }
            else
            {
                result.Add(new(a, b, c));
                result.Add(new(a, c, d));
            }
        }
        var mouth = inner.Select(p => new Vector3(p.X, p.Y, -.9f)).ToArray();
        var inside = inner.Select(p => new Vector3(p.X, p.Y, 7)).ToArray();
        for (int i = 0; i < front.Length - 1; i++)
        {
            bool alternate = i % 2 == 0;
            Quad(front[i], front[i + 1], mouth[i + 1], mouth[i], alternate);
            Quad(front[i], ridge[i], ridge[i + 1], front[i + 1], !alternate);
            Quad(ridge[i], rear[i], rear[i + 1], ridge[i + 1], alternate);
            Quad(mouth[i], mouth[i + 1], inside[i + 1], inside[i], !alternate);
        }
        // The side soles and rear floor close the stone, never the walkable mouth.
        foreach (int i in new[] { 0, front.Length - 1 })
        {
            var middle = new Vector3(inner[i].X, 0, 3.6f);
            if (i == 0)
            {
                Quad(front[i], mouth[i], middle, ridge[i]);
                Quad(ridge[i], middle, inside[i], rear[i]);
            }
            else
            {
                Quad(front[i], ridge[i], middle, mouth[i]);
                Quad(ridge[i], rear[i], inside[i], middle);
            }
        }
        Quad(inside[0], inside[^1], rear[^1], rear[0]);
        for (int i = 1; i < front.Length - 1; i++)
        {
            result.Add(new(rear[0], rear[i + 1], rear[i]));
            result.Add(new(inside[0], inside[i], inside[i + 1]));
        }
        // Collinear wall samples close the passage sides but must not become zero-area cap faces.
        var faces = result.Where(face => Vector3.Cross(face.B - face.A, face.C - face.A).LengthSquared() > 1e-12f).ToArray();
        return RefineOutcrop(faces, mouth.Concat(inside).Concat(rear).ToHashSet());
    }

    private static CaveTriangle[] RefineOutcrop(CaveTriangle[] faces, HashSet<Vector3> passage)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            var vertices = new List<Vector3>();
            var fixedVertices = new List<bool>();
            var lookup = new Dictionary<Vector3, int>();
            int Vertex(Vector3 point)
            {
                if (lookup.TryGetValue(point, out int index)) return index;
                index = vertices.Count;
                lookup.Add(point, index);
                vertices.Add(point);
                fixedVertices.Add(point.Y == 0 || passage.Contains(point));
                return index;
            }
            var triangles = faces.Select(face => (A: Vertex(face.A), B: Vertex(face.B), C: Vertex(face.C))).ToArray();
            var neighbors = vertices.Select(_ => new HashSet<int>()).ToArray();
            var edges = new Dictionary<(int A, int B), List<int>>();
            void Edge(int a, int b, int opposite)
            {
                neighbors[a].Add(b);
                neighbors[b].Add(a);
                var key = a < b ? (a, b) : (b, a);
                if (!edges.TryGetValue(key, out var oppositeVertices)) edges.Add(key, oppositeVertices = []);
                oppositeVertices.Add(opposite);
            }
            foreach (var (a, b, c) in triangles)
            {
                Edge(a, b, c); Edge(b, c, a); Edge(c, a, b);
            }
            var refined = new List<Vector3>();
            var nextPassage = new HashSet<Vector3>();
            for (int i = 0; i < vertices.Count; i++)
            {
                var point = vertices[i];
                if (fixedVertices[i]) nextPassage.Add(point);
                else
                {
                    float beta = neighbors[i].Count == 3 ? 3f / 16 : 3f / (8 * neighbors[i].Count);
                    point = vertices[i] * (1 - beta * neighbors[i].Count) +
                        neighbors[i].Aggregate(Vector3.Zero, (sum, index) => sum + vertices[index]) * beta;
                }
                refined.Add(point);
            }
            var midpoints = new Dictionary<(int A, int B), int>();
            foreach (var (edge, opposite) in edges)
            {
                bool pinned = fixedVertices[edge.A] && fixedVertices[edge.B];
                var midpoint = (vertices[edge.A] + vertices[edge.B]) / 2;
                var point = pinned || opposite.Count != 2 ? midpoint :
                    (vertices[edge.A] + vertices[edge.B]) * (3f / 8) +
                    (vertices[opposite[0]] + vertices[opposite[1]]) * (1f / 8);
                midpoints.Add(edge, refined.Count);
                refined.Add(point);
                if (pinned) nextPassage.Add(point);
            }
            int Middle(int a, int b) => midpoints[a < b ? (a, b) : (b, a)];
            var result = new List<CaveTriangle>(faces.Length * 4);
            void Face(int a, int b, int c) => result.Add(new(refined[a], refined[b], refined[c]));
            foreach (var (a, b, c) in triangles)
            {
                int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                Face(a, ab, ca); Face(ab, b, bc); Face(ca, bc, c); Face(ab, bc, ca);
            }
            faces = result.ToArray();
            passage = nextPassage;
        }
        return faces;
    }

    public static float? SegmentHit(SettlementCave cave, Vector3 start, Vector3 end)
    {
        var direction = end - start;
        float? nearest = null;
        foreach (var face in Mesh(cave).Triangles)
        {
            var edge = face.B - face.A;
            var other = face.C - face.A;
            var cross = Vector3.Cross(direction, other);
            float determinant = Vector3.Dot(edge, cross);
            if (Math.Abs(determinant) < 1e-8f) continue;
            var offset = start - face.A;
            float u = Vector3.Dot(offset, cross) / determinant;
            if (u < -1e-6f || u > 1.000001f) continue;
            var q = Vector3.Cross(offset, edge);
            float v = Vector3.Dot(direction, q) / determinant;
            if (v < -1e-6f || u + v > 1.000001f) continue;
            float t = Vector3.Dot(other, q) / determinant;
            if (t >= 0 && t <= 1 && (nearest is null || t < nearest)) nearest = t;
        }
        return nearest;
    }

    public static IEnumerable<CavePart> Parts(SettlementCave cave)
    {
        foreach (var part in new CavePart[]
        {
            new(new(-12, 1.5f, 3), new(3, 3, 8), 0x545b59),
            new(new(12, 1.5f, 3), new(3, 3, 8), 0x626963),
            new(new(0, 3.6f, 3), new(27, 1.2f, 8), 0x6b706b),
            new(new(0, 1.5f, 7.5f), new(27, 3, 1), 0x494e4a),
            new(new(-12.5f, 2.2f, 2.5f), new(4, 4.4f, 7), 0x5b625e),
            new(new(12, 2.6f, 3.5f), new(3, 5.2f, 7), 0x626b61),
            new(new(-1, 5.1f, 3.25f), new(24, 1.8f, 7.5f), 0x62685f),
            new(new(1, 6.7f, 3.5f), new(18, 1.4f, 6), 0x72786b),
            new(new(-1.5f, 7.7f, 4), new(11, .6f, 4), 0x5f685c),
            new(new(-8, 4.5f, -.3f), new(5, .6f, 1.4f), 0x787c72),
            new(new(-2, 4.8f, .15f), new(6, 1.2f, 1.3f), 0x555f58),
            new(new(5, 4.6f, -.15f), new(5, .8f, 1.7f), 0x6b756a),
            new(new(10, 4.4f, .2f), new(3, .4f, 1.2f), 0x7b8072),
            new(new(-6, 6.08f, 3.4f), new(9, .16f, 6), 0x5d783e),
            new(new(4, 7.48f, 3.6f), new(9, .16f, 5.4f), 0x698545),
            new(new(-1.5f, 8.08f, 4), new(11, .16f, 4), 0x647d40),
            new(new(-4.5f, 8.18f, 4.5f), new(4, .04f, 2), 0x6d8747),
        })
        {
            var center = cave.World(new(part.Center.X, part.Center.Z));
            bool turn = cave.Forward.X != 0;
            yield return new(new(center.X, cave.GroundHeight + part.Center.Y, center.Y),
                turn ? new(part.Size.Z, part.Size.Y, part.Size.X) : part.Size, part.Color);
        }
    }

    public static bool Blocks(SettlementCave cave, Vector2 point, double radius, float height = 2.5f)
    {
        if (cave.GeometryVersion != 0) return MeshBlocks(cave, point, radius, height);
        foreach (var part in Parts(cave))
        {
            if (part.Center.Y - part.Size.Y / 2 >= cave.GroundHeight + height ||
                part.Center.Y + part.Size.Y / 2 <= cave.GroundHeight) continue;
            double dx = Math.Max(0, Math.Abs(point.X - part.Center.X) - part.Size.X / 2);
            double dz = Math.Max(0, Math.Abs(point.Y - part.Center.Z) - part.Size.Z / 2);
            if (dx * dx + dz * dz < radius * radius - 1e-8) return true;
        }
        return false;
    }

    private static bool MeshBlocks(SettlementCave cave, Vector2 point, double radius, float height)
    {
        float bottom = cave.GroundHeight + .0001f, top = cave.GroundHeight + height;
        var mesh = Mesh(cave);
        if (point.X + radius < mesh.Min.X || point.X - radius > mesh.Max.X ||
            point.Y + radius < mesh.Min.Z || point.Y - radius > mesh.Max.Z ||
            top < mesh.Min.Y || bottom > mesh.Max.Y) return false;
        foreach (var face in mesh.Near(point, radius))
        {
            var min = Vector3.Min(face.A, Vector3.Min(face.B, face.C));
            var max = Vector3.Max(face.A, Vector3.Max(face.B, face.C));
            if (min.Y > top || max.Y < bottom || point.X + radius < min.X || point.X - radius > max.X ||
                point.Y + radius < min.Z || point.Y - radius > max.Z) continue;
            var polygon = Clip([face.A, face.B, face.C], bottom, above: true);
            polygon = Clip(polygon, top, above: false);
            if (polygon.Count < 3) continue;
            var projected = polygon.Select(p => new Vector2(p.X, p.Z)).ToArray();
            bool inside = false;
            for (int i = 0, j = projected.Length - 1; i < projected.Length; j = i++)
            {
                var a = projected[j]; var b = projected[i]; var edge = b - a;
                float t = edge.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(point - a, edge) / edge.LengthSquared(), 0, 1) : 0;
                if (Vector2.DistanceSquared(point, a + edge * t) < radius * radius - 1e-8) return true;
                if ((a.Y > point.Y) != (b.Y > point.Y) &&
                    point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            if (inside) return true;
        }
        // Surface proximity alone misses an actor wholly embedded in the solid.
        // A slightly oblique upward ray avoids grazing the portal plane or shared vertical edges.
        var probe = new Vector3(point.X, bottom + Math.Min(height / 2, .5f), point.Y);
        float rise = Math.Max(1, mesh.Max.Y - probe.Y + 1);
        var far = probe + new Vector3(.0137f, 1, .0293f) * rise;
        var hits = new List<float>();
        foreach (var face in mesh.Near(point, rise * .03f))
        {
            var normal = Vector3.Cross(face.B - face.A, face.C - face.A);
            if (normal.LengthSquared() < 1e-12f) continue;
            float denominator = Vector3.Dot(normal, far - probe);
            if (Math.Abs(denominator) < 1e-7f) continue;
            float t = Vector3.Dot(normal, face.A - probe) / denominator;
            if (t <= 0 || t > 1) continue;
            var at = probe + (far - probe) * t;
            var ab = face.B - face.A; var ac = face.C - face.A; var ap = at - face.A;
            float aa = Vector3.Dot(ab, ab), bb = Vector3.Dot(ab, ac), cc = Vector3.Dot(ac, ac);
            float d = Vector3.Dot(ap, ab), e = Vector3.Dot(ap, ac), divisor = aa * cc - bb * bb;
            float u = (cc * d - bb * e) / divisor, v = (aa * e - bb * d) / divisor;
            if (u >= 0 && v >= 0 && u + v <= 1 && !hits.Any(old => Math.Abs(old - t) < 1e-6f)) hits.Add(t);
        }
        return hits.Count % 2 != 0;
    }

    private static List<Vector3> Clip(List<Vector3> polygon, float height, bool above)
    {
        var result = new List<Vector3>();
        if (polygon.Count == 0) return result;
        var previous = polygon[^1];
        foreach (var current in polygon)
        {
            bool a = above ? previous.Y >= height : previous.Y <= height;
            bool b = above ? current.Y >= height : current.Y <= height;
            if (a != b) result.Add(Vector3.Lerp(previous, current, (height - previous.Y) / (current.Y - previous.Y)));
            if (b) result.Add(current);
            previous = current;
        }
        return result;
    }
}
