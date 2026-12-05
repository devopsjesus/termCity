using System.Collections.Concurrent;
using System.Numerics;
using TermCity.Core.Util;

namespace TermCity.Core.Rendering;

public readonly record struct NaturalTerrainDatum(CellRect Area, float Height);
public readonly record struct NaturalTerrainVertex(Vector3 Position, Vector3 Normal);
public readonly record struct NaturalTerrainTriangle(NaturalTerrainVertex A, NaturalTerrainVertex B, NaturalTerrainVertex C);
public readonly record struct NaturalTerrainSample(float Height, Vector3 Normal);

/// <summary>
/// Immutable ordinary-land geometry. Roads, water, cave shells and foundations are separate
/// surfaces; their boundaries must be clipped against these same triangles.
/// </summary>
public sealed class NaturalHillSurface
{
    public const int GeometryRevision = 2;
    public const int FoundationInfluenceCells = 3;
    public const int DivisionsPerCell = 2;
    public const int TrianglesPerCell = 2 * DivisionsPerCell * DivisionsPerCell;
    private const float DatumBlendWidth = 2;
    private readonly TerrainElevationField _elevations;
    private readonly NaturalTerrainDatum[] _caveDatums;
    private readonly NaturalTerrainDatum[] _foundationCeilings;
    private readonly Dictionary<(int X, int Z), NaturalTerrainDatum[]> _localCaves;
    private readonly Dictionary<(int X, int Z), NaturalTerrainDatum[]> _localFoundations;
    private readonly ConcurrentDictionary<(int X, int Z), NaturalTerrainChunk> _chunks = new();
    private readonly ConcurrentDictionary<CellRect, ulong> _stamps = new();
    public int Width => _elevations.Width;
    public int Height => _elevations.Height;

    public NaturalHillSurface(TerrainElevationField elevations,
        IEnumerable<NaturalTerrainDatum>? caveDatums = null, IEnumerable<CellRect>? foundations = null)
    {
        ArgumentNullException.ThrowIfNull(elevations);
        _elevations = elevations;
        _caveDatums = caveDatums?.ToArray() ?? [];
        foreach (var datum in _caveDatums)
        {
            ValidateArea(datum.Area);
            if (!float.IsFinite(datum.Height))
                throw new ArgumentOutOfRangeException(nameof(caveDatums), "Cave datums must be finite.");
        }
        _foundationCeilings = foundations?.Select(area =>
        {
            ValidateArea(area);
            return new NaturalTerrainDatum(area, area.Cells().Max(p => elevations[p.X, p.Y]));
        }).ToArray() ?? [];
        _localCaves = Index(_caveDatums);
        _localFoundations = Index(_foundationCeilings);
    }

    internal bool Matches(TerrainElevationField elevations, NaturalTerrainDatum[] caves, CellRect[] foundations) =>
        ReferenceEquals(_elevations, elevations) && _caveDatums.SequenceEqual(caves) &&
        _foundationCeilings.Select(datum => datum.Area).SequenceEqual(foundations);

    public bool IsLand(int x, int z) => _elevations.IsLand(x, z);

    public bool HasFoundationAt(int x, int z)
    {
        _ = _elevations[x, z];
        return _localFoundations.TryGetValue((x / TerrainSprite.ChunkCells, z / TerrainSprite.ChunkCells), out var datums) &&
            datums.Any(datum => datum.Area.Contains(x, z));
    }

    public NaturalHillSurface WithFoundation(CellRect area)
        => WithFoundations([area]);

    public NaturalHillSurface WithFoundations(IEnumerable<CellRect> areas)
    {
        ArgumentNullException.ThrowIfNull(areas);
        var combined = _foundationCeilings.Select(datum => datum.Area).Concat(areas).Distinct()
            .OrderBy(area => area.Y).ThenBy(area => area.X).ThenBy(area => area.Width).ThenBy(area => area.Height).ToArray();
        foreach (var area in combined) ValidateArea(area);
        return _foundationCeilings.Select(datum => datum.Area).SequenceEqual(combined) ? this :
            new(_elevations, _caveDatums, combined);
    }

    public ulong DependencyStamp(CellRect area)
    {
        ValidateArea(area);
        return _stamps.GetOrAdd(area, bounds =>
        {
            ulong hash = 14695981039346656037;
            void Mix(int value) => hash = unchecked((hash ^ (uint)value) * 1099511628211);
            Mix(GeometryRevision);
            Mix(bounds.X); Mix(bounds.Y); Mix(bounds.Width); Mix(bounds.Height);
            for (int z = Math.Max(0, bounds.Y - 2); z <= Math.Min(Height - 1, bounds.Bottom + 2); z++)
                for (int x = Math.Max(0, bounds.X - 2); x <= Math.Min(Width - 1, bounds.Right + 2); x++)
                {
                    Mix(BitConverter.SingleToInt32Bits(_elevations[x, z]));
                    Mix(_elevations.IsLand(x, z) ? 1 : 0);
                }
            for (int z = Math.Max(0, (bounds.Y - 1) * DivisionsPerCell);
                z <= Math.Min(Height * DivisionsPerCell, (bounds.Bottom + 2) * DivisionsPerCell); z++)
                for (int x = Math.Max(0, (bounds.X - 1) * DivisionsPerCell);
                    x <= Math.Min(Width * DivisionsPerCell, (bounds.Right + 2) * DivisionsPerCell); x++)
                    Mix(BitConverter.SingleToInt32Bits(_elevations.BeachVertexHeight(x, z)));
            for (int kind = 0; kind < 2; kind++)
            {
                var datums = kind == 0 ? _foundationCeilings : _caveDatums;
                Mix(kind);
                foreach (var datum in datums)
                {
                    if (datum.Area.X > bounds.Right + 3 || datum.Area.Right < bounds.X - 3 ||
                        datum.Area.Y > bounds.Bottom + 3 || datum.Area.Bottom < bounds.Y - 3) continue;
                    Mix(datum.Area.X); Mix(datum.Area.Y); Mix(datum.Area.Width); Mix(datum.Area.Height);
                    Mix(BitConverter.SingleToInt32Bits(datum.Height));
                }
            }
            return hash;
        });
    }

    public NaturalTerrainChunk Chunk(int x, int z)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(x, (Width - 1) / TerrainSprite.ChunkCells);
        ArgumentOutOfRangeException.ThrowIfNegative(z);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(z, (Height - 1) / TerrainSprite.ChunkCells);
        return _chunks.GetOrAdd((x, z), key => new NaturalTerrainChunk(this, key.X, key.Z));
    }

    public NaturalTerrainTriangle Triangle(int x, int z, int index)
    {
        if (!IsLand(x, z)) throw new ArgumentException("Natural hill triangles require a dry land cell.");
        return Chunk(x / TerrainSprite.ChunkCells, z / TerrainSprite.ChunkCells).Triangle(x, z, index);
    }

    public IReadOnlyList<NaturalTerrainTriangle> ConformTriangle(int x, int z, Vector2 a, Vector2 b, Vector2 c)
    {
        var result = new List<NaturalTerrainTriangle>();
        for (int face = 0; face < TrianglesPerCell; face++)
        {
            var triangle = Triangle(x, z, face);
            Vector2[] boundary = [Horizontal(triangle.A), Horizontal(triangle.B), Horizontal(triangle.C)];
            var polygon = new List<Vector2> { a, b, c };
            for (int edge = 0; edge < 3 && polygon.Count >= 3; edge++)
            {
                var start = boundary[edge]; var delta = boundary[(edge + 1) % 3] - start;
                double Distance(Vector2 p) => (double)delta.X * (p.Y - start.Y) - (double)delta.Y * (p.X - start.X);
                var input = polygon;
                polygon = [];
                var previous = input[^1];
                double before = Distance(previous);
                foreach (var current in input)
                {
                    double after = Distance(current);
                    if ((before >= 0) != (after >= 0))
                    {
                        double t = before / (before - after);
                        polygon.Add(new((float)(previous.X + ((double)current.X - previous.X) * t),
                            (float)(previous.Y + ((double)current.Y - previous.Y) * t)));
                    }
                    if (after >= 0) polygon.Add(current);
                    previous = current;
                    before = after;
                }
            }
            for (int i = 1; i < polygon.Count - 1; i++)
            {
                var first = polygon[0]; var second = polygon[i]; var third = polygon[i + 1];
                double cross = ((double)second.X - first.X) * ((double)third.Y - first.Y) -
                    ((double)second.Y - first.Y) * ((double)third.X - first.X);
                if (cross == 0) continue;
                result.Add(cross > 0 ? new(Project(first), Project(second), Project(third)) :
                    new(Project(first), Project(third), Project(second)));
            }
        }
        return result;

        static Vector2 Horizontal(NaturalTerrainVertex vertex) => new(vertex.Position.X, vertex.Position.Z);
        NaturalTerrainVertex Project(Vector2 point)
        {
            var sample = BoundarySample(Math.Clamp(point.X, 0, Width), Math.Clamp(point.Y, 0, Height));
            return new(new(point.X, sample.Height, point.Y), sample.Normal);
        }
    }

    public static IReadOnlyList<float> EdgeSplits(Vector2 a, Vector2 b)
    {
        var cuts = new SortedSet<float> { 0, 1 };
        Split(a.X, b.X);
        Split(a.Y, b.Y);
        Split(a.X - a.Y, b.X - b.Y);
        return cuts.ToArray();

        void Split(float start, float end)
        {
            if (start == end) return;
            int first = (int)MathF.Ceiling(Math.Min(start, end) * DivisionsPerCell);
            int last = (int)MathF.Floor(Math.Max(start, end) * DivisionsPerCell);
            for (int i = first; i <= last; i++)
            {
                float t = (i / (float)DivisionsPerCell - start) / (end - start);
                if (t > .00001f && t < .99999f) cuts.Add(t);
            }
        }
    }

    /// <summary>Samples the emitted triangle, not the underlying curved construction function.</summary>
    public bool TrySample(float x, float z, out NaturalTerrainSample sample)
    {
        sample = default;
        if (!float.IsFinite(x) || !float.IsFinite(z) || x < 0 || z < 0 || x >= Width || z >= Height ||
            !IsLand((int)MathF.Floor(x), (int)MathF.Floor(z))) return false;
        sample = BoundarySample(x, z);
        return true;
    }

    public NaturalTerrainSample Sample(float x, float z) => TrySample(x, z, out var sample) ? sample :
        throw new ArgumentOutOfRangeException(nameof(x), "Natural ground sampling requires an in-map dry land point.");

    /// <summary>
    /// Includes the closed map edge and land/water boundary vertices for bank and cut-wall tops.
    /// This does not make a water cell into land or provide a water surface.
    /// </summary>
    public NaturalTerrainSample BoundarySample(float x, float z)
    {
        if (!float.IsFinite(x) || !float.IsFinite(z) || x < 0 || z < 0 || x > Width || z > Height)
            throw new ArgumentOutOfRangeException(nameof(x), "Terrain boundary samples must lie within the closed map extent.");
        int cx = Math.Min((int)MathF.Floor(x), Width - 1);
        int cz = Math.Min((int)MathF.Floor(z), Height - 1);
        return Chunk(cx / TerrainSprite.ChunkCells, cz / TerrainSprite.ChunkCells).Sample(x, z);
    }

    public (float Min, float Max) HeightRange(CellRect area)
    {
        ValidateArea(area);
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        for (int z = area.Y * DivisionsPerCell; z <= (area.Bottom + 1) * DivisionsPerCell; z++)
            for (int x = area.X * DivisionsPerCell; x <= (area.Right + 1) * DivisionsPerCell; x++)
            {
                float height = BoundarySample(x / (float)DivisionsPerCell, z / (float)DivisionsPerCell).Height;
                min = Math.Min(min, height);
                max = Math.Max(max, height);
            }
        return (min, max);
    }

    internal bool HasRaisedTerrain(CellRect area)
    {
        // Include the normal's half-cell halo and the interpolation kernel's support.
        for (int z = Math.Max(0, area.Y - 2); z <= Math.Min(Height - 1, area.Bottom + 3); z++)
            for (int x = Math.Max(0, area.X - 2); x <= Math.Min(Width - 1, area.Right + 3); x++)
                if (_elevations.IsLand(x, z) && _elevations[x, z] > 0) return true;
        return false;
    }

    internal float VertexHeight(float x, float z, bool raisedTerrain)
    {
        float height = 0, weight = 0;
        if (raisedTerrain)
        {
            int left = (int)MathF.Floor(x - .5f), back = (int)MathF.Floor(z - .5f);
            Span<float> horizontal = stackalloc float[4];
            for (int dx = -1; dx <= 2; dx++) horizontal[dx + 1] = Kernel(x - (left + dx + .5f));
            for (int dz = -1; dz <= 2; dz++)
            {
                float vertical = Kernel(z - (back + dz + .5f));
                for (int dx = -1; dx <= 2; dx++)
                {
                    float amount = horizontal[dx + 1] * vertical;
                    if (amount == 0) continue;
                    int cx = Math.Clamp(left + dx, 0, Width - 1), cz = Math.Clamp(back + dz, 0, Height - 1);
                    if (!_elevations.IsLand(cx, cz)) continue;
                    height += Math.Max(0, _elevations[cx, cz]) * amount;
                    weight += amount;
                }
            }
            if (weight > 0) height /= weight;
            height *= 1 - .045f * Relief(x / 2, z / 2);
        }

        var key = ((int)x / TerrainSprite.ChunkCells, (int)z / TerrainSprite.ChunkCells);
        if (_localFoundations.TryGetValue(key, out var ceilings))
            foreach (var ceiling in ceilings)
            {
                float blend = Blend(ceiling.Area, x, z);
                height = blend == 1 ? Math.Min(height, ceiling.Height) :
                    height + (Math.Min(height, ceiling.Height) - height) * blend;
            }
        if (height == 0) height = _elevations.BeachVertexHeight((int)(x * DivisionsPerCell), (int)(z * DivisionsPerCell));
        if (_localCaves.TryGetValue(key, out var caves))
            foreach (var datum in caves)
            {
                float blend = Blend(datum.Area, x, z);
                if (blend == 1) return datum.Height;
                height += (datum.Height - height) * blend;
            }
        return height;
    }

    private static float Kernel(float distance)
    {
        distance = Math.Abs(distance);
        return distance <= .5f ? .75f - distance * distance :
            distance < 1.5f ? .5f * (1.5f - distance) * (1.5f - distance) : 0;
    }

    private static float Relief(float x, float z)
    {
        int left = (int)MathF.Floor(x), back = (int)MathF.Floor(z);
        float tx = Smooth(x - left), tz = Smooth(z - back);
        static float Value(int x, int z) => CellHash.Pick(x + 197, z + 419, 1024) / 1023f;
        float a = Value(left, back), b = Value(left + 1, back);
        float c = Value(left, back + 1), d = Value(left + 1, back + 1);
        return (a + (b - a) * tx) * (1 - tz) + (c + (d - c) * tx) * tz;
    }

    private static float Smooth(float value) => value * value * (3 - 2 * value);

    private static float Blend(CellRect area, float x, float z)
    {
        float dx = Math.Max(0, Math.Max(area.X - x, x - area.Right - 1));
        float dz = Math.Max(0, Math.Max(area.Y - z, z - area.Bottom - 1));
        return 1 - Smooth(Math.Clamp(Math.Max(dx, dz) / DatumBlendWidth, 0, 1));
    }

    private Dictionary<(int X, int Z), NaturalTerrainDatum[]> Index(NaturalTerrainDatum[] datums)
    {
        var chunks = new Dictionary<(int X, int Z), List<NaturalTerrainDatum>>();
        foreach (var datum in datums)
            for (int z = Math.Max(0, (int)MathF.Floor((datum.Area.Y - DatumBlendWidth) / TerrainSprite.ChunkCells));
                z <= Math.Min(Height / TerrainSprite.ChunkCells, (int)(datum.Area.Bottom + 1 + DatumBlendWidth) / TerrainSprite.ChunkCells); z++)
                for (int x = Math.Max(0, (int)MathF.Floor((datum.Area.X - DatumBlendWidth) / TerrainSprite.ChunkCells));
                    x <= Math.Min(Width / TerrainSprite.ChunkCells, (int)(datum.Area.Right + 1 + DatumBlendWidth) / TerrainSprite.ChunkCells); x++)
                {
                    if (!chunks.TryGetValue((x, z), out var list)) chunks.Add((x, z), list = []);
                    list.Add(datum);
                }
        return chunks.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    private void ValidateArea(CellRect area)
    {
        if (area.Width <= 0 || area.Height <= 0 || area.X < 0 || area.Y < 0 ||
            (long)area.X + area.Width > Width || (long)area.Y + area.Height > Height)
            throw new ArgumentOutOfRangeException(nameof(area), "Terrain datums and foundations must occupy in-map cells.");
    }
}

/// <summary>A cached half-cell lattice, with no mutable map references or public vertex arrays.</summary>
public sealed class NaturalTerrainChunk
{
    private readonly NaturalTerrainSample[] _samples;
    private readonly NaturalHillSurface _surface;
    private readonly int _columns;
    public CellRect Bounds { get; }
    public bool IsFlat { get; }
    public float FlatHeight => IsFlat ? _samples[0].Height :
        throw new InvalidOperationException("This terrain chunk is not flat.");

    internal NaturalTerrainChunk(NaturalHillSurface surface, int x, int z)
    {
        _surface = surface;
        int left = x * TerrainSprite.ChunkCells, back = z * TerrainSprite.ChunkCells;
        Bounds = new(left, back, Math.Min(TerrainSprite.ChunkCells, surface.Width - left),
            Math.Min(TerrainSprite.ChunkCells, surface.Height - back));
        _columns = Bounds.Width * NaturalHillSurface.DivisionsPerCell + 1;
        int rows = Bounds.Height * NaturalHillSurface.DivisionsPerCell + 1;
        _samples = new NaturalTerrainSample[_columns * rows];
        const float step = 1f / NaturalHillSurface.DivisionsPerCell;
        int stride = _columns + 2;
        var heights = new float[stride * (rows + 2)];
        bool raisedTerrain = surface.HasRaisedTerrain(Bounds);
        for (int row = -1; row <= rows; row++)
            for (int column = -1; column <= _columns; column++)
                heights[(row + 1) * stride + column + 1] = surface.VertexHeight(
                    Math.Clamp(left + column * step, 0, surface.Width),
                    Math.Clamp(back + row * step, 0, surface.Height), raisedTerrain);
        IsFlat = true;
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < _columns; column++)
            {
                float xAt = left + column * step, zAt = back + row * step;
                int index = (row + 1) * stride + column + 1;
                float dx = (heights[index + 1] - heights[index - 1]) /
                    (Math.Min(surface.Width, xAt + step) - Math.Max(0, xAt - step));
                float dz = (heights[index + stride] - heights[index - stride]) /
                    (Math.Min(surface.Height, zAt + step) - Math.Max(0, zAt - step));
                var sample = new NaturalTerrainSample(heights[index], Vector3.Normalize(new(-dx, 1, -dz)));
                _samples[row * _columns + column] = sample;
                if (sample.Height != _samples[0].Height || sample.Normal != Vector3.UnitY) IsFlat = false;
            }
    }

    public NaturalTerrainTriangle Triangle(int x, int z, int index)
    {
        if (!Bounds.Contains(x, z) || !_surface.IsLand(x, z))
            throw new ArgumentOutOfRangeException(nameof(x), "The triangle must occupy a dry cell in this chunk.");
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, NaturalHillSurface.TrianglesPerCell);
        int quad = index / 2, division = NaturalHillSurface.DivisionsPerCell;
        int column = (x - Bounds.X) * division + quad % division;
        int row = (z - Bounds.Y) * division + quad / division;
        var a = At(column, row); var b = At(column + 1, row);
        var c = At(column + 1, row + 1); var d = At(column, row + 1);
        // Godot front faces are clockwise: geometric cross products point inward.
        return index % 2 == 0 ? new(a, b, c) : new(a, c, d);
    }

    public bool IsFlatCell(int x, int z)
    {
        if (!Bounds.Contains(x, z)) throw new ArgumentOutOfRangeException(nameof(x));
        int division = NaturalHillSurface.DivisionsPerCell;
        int left = (x - Bounds.X) * division, back = (z - Bounds.Y) * division;
        float height = At(left, back).Position.Y;
        for (int row = back; row <= back + division; row++)
            for (int column = left; column <= left + division; column++)
            {
                var vertex = At(column, row);
                if (vertex.Position.Y != height || vertex.Normal != Vector3.UnitY) return false;
            }
        return true;
    }

    internal NaturalTerrainSample Sample(float x, float z)
    {
        int division = NaturalHillSurface.DivisionsPerCell;
        float gx = (x - Bounds.X) * division, gz = (z - Bounds.Y) * division;
        int column = Math.Min((int)MathF.Floor(gx), _columns - 2);
        int row = Math.Min((int)MathF.Floor(gz), Bounds.Height * division - 1);
        float tx = gx - column, tz = gz - row;
        var a = At(column, row); var b = At(column + 1, row);
        var c = At(column + 1, row + 1); var d = At(column, row + 1);
        var second = tx >= tz ? b : c;
        var third = tx >= tz ? c : d;
        float u = tx >= tz ? tx - tz : tx, v = tx >= tz ? tz : tz - tx;
        float height = a.Position.Y + (second.Position.Y - a.Position.Y) * u + (third.Position.Y - a.Position.Y) * v;
        var normal = a.Normal + (second.Normal - a.Normal) * u + (third.Normal - a.Normal) * v;
        return new(height, Vector3.Normalize(normal));
    }

    private NaturalTerrainVertex At(int column, int row)
    {
        var sample = _samples[row * _columns + column];
        return new(new(Bounds.X + column / (float)NaturalHillSurface.DivisionsPerCell, sample.Height,
            Bounds.Y + row / (float)NaturalHillSurface.DivisionsPerCell), sample.Normal);
    }
}
