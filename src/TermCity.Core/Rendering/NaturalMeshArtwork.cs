using System.Numerics;

namespace TermCity.Core.Rendering;

public readonly record struct NaturalMeshVertex(Vector3 Position, Vector3 Normal, Vector2 Uv);

/// <summary>Original world-space prop geometry; legacy part descriptors remain gameplay contracts.</summary>
public sealed class NaturalMeshArtwork
{
    public IReadOnlyList<NaturalMeshVertex> Vertices { get; }
    public int TriangleCount => Vertices.Count / 3;

    private NaturalMeshArtwork(List<NaturalMeshVertex> vertices) => Vertices = vertices.AsReadOnly();

    private static readonly int TreeShapeCount = Enum.GetValues<TreeShape>().Length;
    private static readonly Lazy<NaturalMeshArtwork[]> Trees = new(() =>
        Enumerable.Range(0, TreeShapeCount * 4).Select(index => BuildTree((TreeShape)(index % TreeShapeCount),
            foliage: index / TreeShapeCount % 2 == 1, overview: index / (TreeShapeCount * 2) == 1)).ToArray());
    private static readonly Lazy<NaturalMeshArtwork[]> Rocks = new(() =>
        Enumerable.Range(0, 12).Select(index => BuildRock(index % 6, index >= 6)).ToArray());

    public static NaturalMeshArtwork Tree(TreeShape shape, bool foliage, bool overview = false)
    {
        if (!Enum.IsDefined(shape)) throw new ArgumentOutOfRangeException(nameof(shape));
        return Trees.Value[(int)shape + (foliage ? TreeShapeCount : 0) + (overview ? TreeShapeCount * 2 : 0)];
    }

    public static NaturalMeshArtwork Rock(int variant, bool overview = false)
    {
        if (variant is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(variant));
        return Rocks.Value[variant + (overview ? 6 : 0)];
    }

    private static NaturalMeshArtwork BuildTree(TreeShape shape, bool foliage, bool overview)
    {
        var builder = new Builder();
        int sides = overview ? 8 : 16;
        bool clusteredConifer = shape is TreeShape.Spruce or TreeShape.Fir or TreeShape.OpenPine;
        int foliageSides = clusteredConifer ? overview ? 6 : 12 : sides;
        // Retain the established crown placements and bounds, not their cuboid surfaces.
        var crowns = new TreeAppearance(shape, 1, 1, 0).Parts(overview: true).Skip(1).ToArray();
        if (foliage)
        {
            for (int i = 0; i < crowns.Length; i++)
            {
                var crown = crowns[i];
                if (shape is TreeShape.Pine or TreeShape.TallPine or TreeShape.Spruce or TreeShape.Fir)
                    builder.Pine(crown.Center, crown.Size, foliageSides, i + (int)shape);
                else
                    builder.Shell(crown.Center, crown.Size, foliageSides, overview ? 4 : clusteredConifer ? 6 : 10,
                        i + (int)shape * 7, foliage: true);
            }
        }
        else
        {
            bool pine = new TreeAppearance(shape, 1, 1, 0).IsPine;
            float radius = shape == TreeShape.Spreading ? .225f : .165f;
            float top = pine ? crowns[^1].Center.Y + crowns[^1].Size.Y * .35f : crowns[^1].Center.Y;
            builder.Tube([new(0, 0, 0), new(.025f, .32f, -.02f), new(-.035f, 1.5f, .025f),
                new(.025f, top * .64f, -.02f), new(0, top, 0)],
                [radius * 1.55f, radius, radius * .86f, radius * .53f, .025f], sides);
            if (!overview)
                for (int root = 0; root < 5; root++)
                {
                    float angle = root * MathF.Tau / 5 + (int)shape * .37f;
                    var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                    builder.Tube([new(0, .35f, 0), direction * .27f + new Vector3(0, .12f, 0),
                        direction * .53f + new Vector3(0, .025f, 0)], [radius * .72f, .095f, .022f], 8);
                }
            for (int i = 0; i < crowns.Length; i++)
            {
                var crown = crowns[i];
                // The centered conifer leader is already threaded by the trunk.
                if (clusteredConifer && crown.Center.X == 0 && crown.Center.Z == 0) continue;
                float angle = i * 2.4f + (int)shape;
                var end = clusteredConifer ? crown.Center : crown.Center + new Vector3(MathF.Cos(angle) * crown.Size.X * .22f,
                    -.04f, MathF.Sin(angle) * crown.Size.Z * .22f);
                var start = new Vector3(0, clusteredConifer ? end.Y + (shape == TreeShape.Spruce ? .18f : -.32f) :
                    Math.Min(end.Y - .3f, 1.55f + i * .38f), 0);
                var elbow = Vector3.Lerp(start, end, .58f) - new Vector3(0, clusteredConifer ? .04f : .16f, 0);
                builder.Tube([start, elbow, end], [radius * .65f, .07f, .025f], overview ? 6 : 10);
                if (!overview && !clusteredConifer)
                {
                    var fork = end + new Vector3(-MathF.Sin(angle) * .23f, .26f, MathF.Cos(angle) * .23f);
                    builder.Tube([elbow, end, fork], [.065f, .035f, .012f], 8);
                }
            }
        }
        return new(builder.Vertices);
    }

    private static NaturalMeshArtwork BuildRock(int variant, bool overview)
    {
        var builder = new Builder();
        // One continuous shell per boulder; satellite stones retain the old cluster footprints.
        (Vector3 Center, Vector3 Size)[] stones = variant switch
        {
            0 => [(new(0, .225f, 0), new(.48f, .45f, .44f)),
                (new(.23f, .06f, .1f), new(.18f, .12f, .2f))],
            1 => [(new(0, .095f, 0), new(.72f, .19f, .48f))],
            2 => [(new(0, .335f, 0), new(.32f, .67f, .32f))],
            3 => [(new(-.2f, .11f, .12f), new(.3f, .22f, .3f)),
                (new(.2f, .24f, -.08f), new(.33f, .48f, .32f))],
            4 => [(new(-.25f, .05f, .2f), new(.2f, .1f, .22f)),
                (new(.08f, .09f, .05f), new(.24f, .18f, .25f)),
                (new(.27f, .06f, -.2f), new(.18f, .12f, .21f)),
                (new(-.18f, .075f, -.23f), new(.19f, .15f, .18f))],
            _ => [(new(0, .2f, 0), new(.72f, .4f, .32f))],
        };
        for (int i = 0; i < stones.Length; i++)
            builder.Shell(stones[i].Center, stones[i].Size, overview ? 8 : 20,
                overview ? 4 : 10, variant * 11 + i, foliage: false);
        return new(builder.Vertices);
    }

    private sealed class Builder
    {
        internal readonly List<NaturalMeshVertex> Vertices = [];

        internal void Shell(Vector3 center, Vector3 size, int sides, int rings, int seed, bool foliage)
        {
            var points = new Vector3[rings + 1, sides + 1];
            for (int row = 0; row <= rings; row++)
            {
                float latitude = MathF.PI * row / rings;
                for (int column = 0; column <= sides; column++)
                {
                    float angle = MathF.Tau * (column % sides) / sides;
                    float lobes = foliage
                        ? .85f + .1f * MathF.Cos(angle * 5 + seed + latitude * 3) +
                            .05f * MathF.Sin(angle * 3 - latitude * 5 + seed)
                        : .88f + .075f * MathF.Sin(angle * 3 + seed + latitude * 2) +
                            .045f * MathF.Cos(angle * 5 - latitude * 3 + seed);
                    float radial = row == 0 || row == rings ? 0 : MathF.Pow(MathF.Sin(latitude), foliage ? .82f : .64f) * lobes;
                    float y = MathF.Cos(latitude);
                    // Broad shoulders and a seated base, rather than a pointed floating pebble.
                    if (!foliage) y = Math.Clamp(y * 1.14f, -1, 1);
                    points[row, column] = center + size * .5f *
                        new Vector3(MathF.Cos(angle) * radial, y, MathF.Sin(angle) * radial);
                }
            }
            Grid(points, sides, rings);
        }

        internal void Pine(Vector3 center, Vector3 size, int sides, int seed)
        {
            float[] widths = [0, .72f, 1, .84f, .38f, 0];
            float[] heights = [-.5f, -.43f, -.28f, -.05f, .3f, .5f];
            var points = new Vector3[widths.Length, sides + 1];
            for (int row = 0; row < widths.Length; row++)
                for (int column = 0; column <= sides; column++)
                {
                    float angle = column % sides * MathF.Tau / sides;
                    float scallop = .92f + .08f * MathF.Cos(angle * 5 + seed);
                    points[row, column] = center + size * new Vector3(MathF.Cos(angle) * widths[row] * scallop * .5f,
                        heights[row], MathF.Sin(angle) * widths[row] * scallop * .5f);
                }
            Grid(points, sides, widths.Length - 1, reverse: false);
        }

        internal void Tube(Vector3[] centers, float[] radii, int sides)
        {
            var points = new Vector3[centers.Length + 2, sides + 1];
            var previousTangent = Vector3.Normalize(centers[1] - centers[0]);
            var reference = Math.Abs(previousTangent.Y) > .9f ? Vector3.UnitX : Vector3.UnitY;
            var across = Vector3.Normalize(Vector3.Cross(previousTangent, reference));
            for (int row = 0; row < centers.Length; row++)
            {
                var tangent = Vector3.Normalize(centers[Math.Min(row + 1, centers.Length - 1)] -
                    centers[Math.Max(row - 1, 0)]);
                // Transport the ring frame through bends without reference-axis threshold flips.
                var axis = Vector3.Cross(previousTangent, tangent);
                if (axis.LengthSquared() > 1e-12f)
                    across = Vector3.Transform(across, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis),
                        MathF.Atan2(axis.Length(), Vector3.Dot(previousTangent, tangent))));
                across = Vector3.Normalize(across - tangent * Vector3.Dot(across, tangent));
                var along = Vector3.Cross(tangent, across);
                for (int column = 0; column <= sides; column++)
                {
                    float angle = column % sides * MathF.Tau / sides;
                    float flute = 1 + .055f * MathF.Cos(angle * 5 + row * .4f);
                    points[row + 1, column] = centers[row] +
                        (across * MathF.Cos(angle) + along * MathF.Sin(angle)) * radii[row] * flute;
                    points[row + 1, column].Y = Math.Max(0, points[row + 1, column].Y);
                }
                previousTangent = tangent;
            }
            for (int column = 0; column <= sides; column++)
            {
                points[0, column] = centers[0];
                points[centers.Length + 1, column] = centers[^1];
            }
            var distances = new float[centers.Length + 2];
            for (int row = 1; row < centers.Length; row++)
                distances[row + 1] = distances[row] + Vector3.Distance(centers[row - 1], centers[row]);
            distances[^1] = distances[^2];
            Grid(points, sides, centers.Length + 1, distances: distances);
        }

        private void Grid(Vector3[,] points, int sides, int rings, bool reverse = true, float[]? distances = null)
        {
            var normals = new Vector3[rings + 1, sides + 1];
            for (int row = 0; row < rings; row++)
                for (int column = 0; column < sides; column++)
                {
                    Accumulate(row, column, row + 1, column, row, column + 1);
                    Accumulate(row, column + 1, row + 1, column, row + 1, column + 1);
                }
            for (int row = 0; row <= rings; row++)
            {
                normals[row, 0] += normals[row, sides];
                normals[row, sides] = normals[row, 0];
                bool pole = true;
                for (int column = 1; column < sides; column++)
                    pole &= Vector3.DistanceSquared(points[row, 0], points[row, column]) < 1e-12f;
                if (!pole) continue;
                var normal = Vector3.Zero;
                for (int column = 0; column < sides; column++) normal += normals[row, column];
                for (int column = 0; column <= sides; column++) normals[row, column] = normal;
            }
            for (int row = 0; row < rings; row++)
                for (int column = 0; column < sides; column++)
                {
                    Emit(row, column, row + 1, column, row, column + 1);
                    Emit(row, column + 1, row + 1, column, row + 1, column + 1);
                }

            void Accumulate(int r0, int c0, int r1, int c1, int r2, int c2)
            {
                var normal = Vector3.Cross(points[r1, c1] - points[r0, c0], points[r2, c2] - points[r0, c0]);
                if (reverse) normal = -normal;
                normals[r0, c0] += normal;
                normals[r1, c1] += normal;
                normals[r2, c2] += normal;
            }
            void Emit(int r0, int c0, int r1, int c1, int r2, int c2)
            {
                var a = points[r0, c0]; var b = points[r1, c1]; var c = points[r2, c2];
                if (Vector3.Cross(b - a, c - a).LengthSquared() < 1e-16f) return;
                bool cap = distances is not null &&
                    (r0 == 0 || r1 == 0 || r2 == 0 || r0 == rings || r1 == rings || r2 == rings);
                var across = cap ? Vector3.Normalize(b - a) : Vector3.Zero;
                var up = cap ? Vector3.Normalize(Vector3.Cross(Vector3.Normalize(Vector3.Cross(b - a, c - a)), across)) :
                    Vector3.Zero;
                // Godot front faces are clockwise; normals retain the outward CCW orientation.
                AddFace(r0, c0);
                if (reverse) { AddFace(r1, c1); AddFace(r2, c2); }
                else { AddFace(r2, c2); AddFace(r1, c1); }

                void AddFace(int row, int column)
                {
                    if (!cap) { Add(row, column); return; }
                    var offset = points[row, column] - a;
                    Vertices.Add(new(points[row, column], Vector3.Normalize(normals[row, column]),
                        new(Vector3.Dot(offset, across), Vector3.Dot(offset, up))));
                }
            }
            void Add(int row, int column) => Vertices.Add(new(points[row, column],
                Vector3.Normalize(normals[row, column]),
                new((float)column / sides, distances is null ? (float)row / rings : distances[row])));
        }
    }
}
