using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.World;
using NVector3 = System.Numerics.Vector3;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private sealed record HeroGroundChunkContext(GameMap Map, int Terrain, object Roads,
        bool RoadsEnabled, bool Playground, bool LitGround, bool LitInfrastructure, bool EdgeRelief);
    private sealed class HeroGroundChunk(HeroCollisionTriangle[] triangles, Dictionary<int, Vector3[]> faces,
        HeroCollisionBounds extent, int[] buildings, int revision, ulong naturalStamp)
    {
        internal readonly HeroCollisionTriangle[] Triangles = triangles;
        internal readonly Dictionary<int, Vector3[]> Faces = faces;
        internal readonly HeroCollisionBounds Extent = extent;
        internal readonly int[] Buildings = buildings;
        internal int BuildingRevision = revision;
        internal readonly ulong NaturalStamp = naturalStamp;
        internal readonly Dictionary<HeroCollisionBounds, (HeroCollisionWorld World, long Used)> Windows = [];
        internal long Used;
    }

    private HeroGroundChunkContext? _heroGroundChunkContext;
    private readonly Dictionary<(int X, int Z), HeroGroundChunk> _heroGroundChunks = [];
    private long _heroGroundChunkClock;
    private (GameMap Map, TermCity.Core.Util.CellRect View, ulong Stamp)? _naturalGroundCollisionDependency;

    private bool NaturalGroundCollisionChanged(GameMap map, TermCity.Core.Util.CellRect view)
    {
        var dependency = (map, view, TerrainSprite.CaptureNaturalSurface(map).DependencyStamp(view));
        bool changed = _naturalGroundCollisionDependency != dependency;
        _naturalGroundCollisionDependency = dependency;
        return changed;
    }
    internal int HeroGroundChunkBuilds { get; private set; }
    internal int HeroGroundChunkIndexBuilds { get; private set; }
    internal IEnumerable<((int X, int Z) Chunk, HeroCollisionBounds Clip, HeroCollisionWorld World)> HeroGroundChunkPackets =>
        _heroGroundChunks.SelectMany(chunk => chunk.Value.Windows.Select(window =>
            (chunk.Key, window.Key, window.Value.World)));

    internal HeroCollisionWorld HeroGroundCollisionReference(GameSession session)
    {
        var key = _heroGroundCollisionKey ?? throw new InvalidOperationException("Ground has not been captured.");
        var surfaces = new RoadSurfaceMeshes(_heroGroundRoadLayout ??
            throw new InvalidOperationException("Ground has no road layout."),
            key.LitGround, key.LitInfrastructure, key.EdgeRelief);
        var triangles = new List<HeroCollisionTriangle>();
        const int span = TermCity.Core.Rendering.TerrainSprite.ChunkCells;
        for (int z = key.View.Y / span; z <= key.View.Bottom / span; z++)
            for (int x = key.View.X / span; x <= key.View.Right / span; x++)
            {
                var prepared = surfaces.Prepare(session, x, z);
                Append(prepared.Ground, omitWater: true);
                if (prepared.Roads is { } roads) Append(roads);
                if (prepared.Banks is { } banks) Append(banks);
            }
        return new(key.Bounds, triangles);

        void Append(RoadSurfaceMeshes.MeshData mesh, bool omitWater = false)
        {
            int count = mesh.Indices?.Length ?? mesh.Points.Length;
            for (int i = 0; i < count; i += 3)
            {
                int a = mesh.Indices?[i] ?? i, b = mesh.Indices?[i + 1] ?? i + 1, c = mesh.Indices?[i + 2] ?? i + 2;
                if (omitWater && mesh.Colors[a].A == 0 && mesh.Colors[b].A == 0 && mesh.Colors[c].A == 0) continue;
                var min = mesh.Points[a].Min(mesh.Points[b]).Min(mesh.Points[c]);
                var max = mesh.Points[a].Max(mesh.Points[b]).Max(mesh.Points[c]);
                if (max.X < key.Bounds.Min.X || min.X > key.Bounds.Max.X ||
                    max.Z < key.Bounds.Min.Z || min.Z > key.Bounds.Max.Z) continue;
                triangles.Add(new(Core(mesh.Points[a]), Core(mesh.Points[b]), Core(mesh.Points[c])));
            }
        }
    }

    private HeroGroundChunk GroundCollisionChunk(GameSession session, RoadSurfaceMeshes surfaces, int x, int z)
    {
        var map = session.Game.Map;
        const int terrainSpan = TerrainSprite.ChunkCells;
        var area = new TermCity.Core.Util.CellRect(x * terrainSpan, z * terrainSpan,
            Math.Min(terrainSpan, map.Width - x * terrainSpan), Math.Min(terrainSpan, map.Height - z * terrainSpan));
        ulong naturalStamp = TerrainSprite.CaptureNaturalSurface(map).DependencyStamp(area);
        bool found = _heroGroundChunks.TryGetValue((x, z), out var chunk);
        found &= chunk?.NaturalStamp == naturalStamp;
        int[]? buildings = null;
        if (!found || chunk!.BuildingRevision != _heroGroundBuildingRevision)
        {
            const int span = TermCity.Core.Rendering.TerrainSprite.ChunkCells;
            var cells = new List<int>();
            // Remnant/terrace edge emission samples this chunk's cells and immediate neighboring cells.
            for (int row = Math.Max(0, z * span - 2); row < Math.Min(map.Height, (z + 1) * span + 2); row++)
                for (int column = Math.Max(0, x * span - 2); column < Math.Min(map.Width, (x + 1) * span + 2); column++)
                    if (_heroGroundBuildingCells.Contains(map.Index(column, row))) cells.Add(map.Index(column, row));
            buildings = cells.ToArray();
            if (found && chunk!.Buildings.SequenceEqual(buildings))
                chunk.BuildingRevision = _heroGroundBuildingRevision;
            else found = false;
        }
        if (!found)
        {
            var prepared = surfaces.Prepare(session, x, z);
            var triangles = new List<HeroCollisionTriangle>();
            var min = new NVector3(float.PositiveInfinity);
            var max = new NVector3(float.NegativeInfinity);
            Append(prepared.Ground, omitWater: true);
            if (prepared.Roads is { } roads) Append(roads);
            if (prepared.Banks is { } banks) Append(banks);
            chunk = new(triangles.ToArray(), prepared.Faces, new(min, max), buildings!, _heroGroundBuildingRevision, naturalStamp);
            _heroGroundChunks[(x, z)] = chunk;
            HeroGroundChunkBuilds++;

            void Append(RoadSurfaceMeshes.MeshData mesh, bool omitWater = false)
            {
                int count = mesh.Indices?.Length ?? mesh.Points.Length;
                for (int i = 0; i < count; i += 3)
                {
                    int a = mesh.Indices?[i] ?? i, b = mesh.Indices?[i + 1] ?? i + 1, c = mesh.Indices?[i + 2] ?? i + 2;
                    if (omitWater && mesh.Colors[a].A == 0 && mesh.Colors[b].A == 0 && mesh.Colors[c].A == 0) continue;
                    var triangle = new HeroCollisionTriangle(Core(mesh.Points[a]), Core(mesh.Points[b]), Core(mesh.Points[c]));
                    triangles.Add(triangle);
                    min = NVector3.Min(min, NVector3.Min(triangle.A, NVector3.Min(triangle.B, triangle.C)));
                    max = NVector3.Max(max, NVector3.Max(triangle.A, NVector3.Max(triangle.B, triangle.C)));
                }
            }
        }
        chunk!.Used = ++_heroGroundChunkClock;
        return chunk;
    }

    private HeroCollisionWorld GroundCollisionWindow(HeroGroundChunk chunk, HeroCollisionBounds bounds)
    {
        // Canonicalize only the clipping key. The composed world's prepared bounds remain authoritative.
        var clip = new HeroCollisionBounds(NVector3.Max(chunk.Extent.Min, bounds.Min),
            NVector3.Min(chunk.Extent.Max, bounds.Max));
        if (chunk.Windows.TryGetValue(clip, out var retained))
        {
            chunk.Windows[clip] = (retained.World, ++_heroGroundChunkClock);
            return retained.World;
        }
        var world = new HeroCollisionWorld(bounds, chunk.Triangles.Where(triangle => Overlaps(triangle, bounds)));
        chunk.Windows.Add(clip, (world, ++_heroGroundChunkClock));
        HeroGroundChunkIndexBuilds++;
        if (chunk.Windows.Count > 4)
            chunk.Windows.Remove(chunk.Windows.MinBy(window => window.Value.Used).Key);
        return world;
    }

    private static bool Overlaps(HeroCollisionTriangle triangle, HeroCollisionBounds bounds)
    {
        var min = NVector3.Min(triangle.A, NVector3.Min(triangle.B, triangle.C));
        var max = NVector3.Max(triangle.A, NVector3.Max(triangle.B, triangle.C));
        return max.X >= bounds.Min.X && min.X <= bounds.Max.X &&
            max.Z >= bounds.Min.Z && min.Z <= bounds.Max.Z;
    }

    private void TrimHeroGroundChunks()
    {
        const int retainedChunks = 128;
        if (_heroGroundChunks.Count <= retainedChunks) return;
        foreach (var key in _heroGroundChunks.OrderBy(chunk => chunk.Value.Used)
            .Take(_heroGroundChunks.Count - retainedChunks).Select(chunk => chunk.Key).ToArray())
            _heroGroundChunks.Remove(key);
    }
}
