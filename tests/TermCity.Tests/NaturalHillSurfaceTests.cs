using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.Roads;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using TermCity.GodotApp;

namespace TermCity.Tests;

public class NaturalHillSurfaceTests
{
    [Fact]
    public void HillSamplerMatchesEveryEmittedTriangleIncludingInterpolatedNormals()
    {
        var surface = TerrainSprite.CaptureNaturalSurface(Hills());
        foreach (var cell in new[] { new Pos(7, 12), new Pos(8, 12), new Pos(10, 12), new Pos(17, 18) })
        {
            double area = 0;
            for (int i = 0; i < NaturalHillSurface.TrianglesPerCell; i++)
            {
                var face = surface.Triangle(cell.X, cell.Y, i);
                var cross = Vector3.Cross(face.B.Position - face.A.Position, face.C.Position - face.A.Position);
                Assert.True(cross.Y < 0, "Godot outward-facing top triangles must be clockwise.");
                var outward = -Vector3.Normalize(cross);
                foreach (var vertex in new[] { face.A, face.B, face.C })
                {
                    Assert.InRange(vertex.Normal.Length(), .99999f, 1.00001f);
                    Assert.True(Vector3.Dot(outward, vertex.Normal) > .7f);
                }
                area += -cross.Y / 2;
                foreach (var (u, v) in new[] { (.2f, .3f), (.6f, .1f), (.05f, .8f) })
                {
                    var point = face.A.Position * (1 - u - v) + face.B.Position * u + face.C.Position * v;
                    var expectedNormal = Vector3.Normalize(face.A.Normal * (1 - u - v) +
                        face.B.Normal * u + face.C.Normal * v);
                    var sample = surface.Sample(point.X, point.Z);
                    Assert.Equal(point.Y, sample.Height, 5);
                    Assert.InRange(Vector3.Distance(expectedNormal, sample.Normal), 0, .00001f);
                }
            }
            Assert.Equal(1, area, 6);
        }
    }

    [Fact]
    public void HillsHaveContinuousSlopesAndCoarseReliefInsteadOfVerticalTerraceSteps()
    {
        var map = Hills();
        var surface = TerrainSprite.CaptureNaturalSurface(map);
        var heights = Enumerable.Range(0, 49).Select(i => surface.Sample(6 + i / 4f, 18.25f).Height).ToArray();
        Assert.True(heights.Zip(heights.Skip(1)).All(pair => Math.Abs(pair.First - pair.Second) < .15f));
        Assert.Contains(heights, height => height > 0 && height < TerrainSprite.HillBaseFor(map));
        Assert.Contains(heights, height => height > TerrainSprite.HillBaseFor(map) &&
            height < TerrainSprite.HillBaseFor(map) + TerrainSprite.HillStepFor(map));
        var top = Enumerable.Range(0, 17).Select(i => surface.Sample(15 + i / 2f, 18).Height).ToArray();
        Assert.True(top.Max() - top.Min() > .001f);
        Assert.All(heights, height => Assert.InRange(height, 0, TerrainSprite.MaximumHillFor(map)));
        Assert.Equal(TerrainSprite.MaximumHillFor(map), TerrainSprite.Elevation(map, 18, 18), 5);
    }

    [Fact]
    public void NeighboringChunksPublishIdenticalSeamVerticesAndNormals()
    {
        var surface = TerrainSprite.CaptureNaturalSurface(Hills());
        var left = surface.Chunk(0, 1);
        var right = surface.Chunk(1, 1);
        Assert.Same(left, surface.Chunk(0, 1));
        var a = Vertices(left, 15, 18).Where(vertex => vertex.Position.X == 16).Distinct().OrderBy(vertex => vertex.Position.Z);
        var b = Vertices(right, 16, 18).Where(vertex => vertex.Position.X == 16).Distinct().OrderBy(vertex => vertex.Position.Z);
        Assert.Equal(a.ToArray(), b.ToArray());
        for (int i = 0; i < 9; i++)
        {
            float z = 18 + i / 8f;
            Assert.InRange(Math.Abs(surface.Sample(16 - .00001f, z).Height -
                surface.Sample(16 + .00001f, z).Height), 0, .00002f);
        }
    }

    [Fact]
    public void SurfaceCaptureReusesGeometryForRoadAndZoneChangesButNotBuildingCeilings()
    {
        var map = Hills();
        var original = TerrainSprite.CaptureNaturalSurface(map);
        Assert.Same(original, TerrainSprite.CaptureNaturalSurface(map));
        map.SetRoad(4, 4, true);
        map.SetZone(5, 5, ZoneType.Residential);
        Assert.Same(original, TerrainSprite.CaptureNaturalSurface(map));
        float originalHeight = original.Sample(7.75f, 18.5f).Height;
        Assert.True(originalHeight > 0);
        map.SetBuilding(7, 18, map.Content.Buildings.Get("Town Well"));
        var built = TerrainSprite.CaptureNaturalSurface(map);
        Assert.NotSame(original, built);
        Assert.Equal(0, built.Sample(7.75f, 18.5f).Height);
        Assert.Equal(originalHeight, original.Sample(7.75f, 18.5f).Height);
        Assert.Same(built, TerrainSprite.CaptureNaturalSurface(map));
    }

    [Fact]
    public void TerrainEditsCannotMutatePublishedHeightOrLandPackets()
    {
        var map = Hills();
        var oldField = TerrainSprite.CaptureElevations(map);
        var oldSurface = TerrainSprite.CaptureNaturalSurface(map);
        var oldSample = oldSurface.Sample(10.25f, 18.25f);
        map.SetTerrain(10, 18, map.Content.Terrains.Get("Water"));
        var updated = TerrainSprite.CaptureNaturalSurface(map);
        Assert.NotSame(oldSurface, updated);
        Assert.True(oldField.IsLand(10, 18));
        Assert.True(oldSurface.TrySample(10.25f, 18.25f, out var retained));
        Assert.Equal(oldSample, retained);
        Assert.False(updated.TrySample(10.25f, 18.25f, out _));
        Assert.False(TerrainSprite.CaptureElevations(map).IsLand(10, 18));
    }

    [Fact]
    public void LogicalWaterAndWholeCellShorelinesNeverBecomeRaisedHillSurfaces()
    {
        var map = Hills();
        for (int z = 0; z < map.Height; z++)
            for (int x = 26; x < map.Width; x++)
                map.SetTerrain(x, z, map.Content.Terrains.Get("Water"));
        float waterLevel = TerrainSprite.WaterCornerLevel(map, 26, 18);
        int terrainVersion = map.TerrainVersion;
        var surface = TerrainSprite.CaptureNaturalSurface(map);
        Assert.False(surface.TrySample(26, 18.5f, out _));
        Assert.Throws<ArgumentException>(() => surface.Triangle(26, 18, 0));
        Assert.True(surface.TrySample(25.999f, 18.5f, out var land));
        Assert.True(land.Height > 0);
        Assert.Equal(waterLevel, TerrainSprite.WaterCornerLevel(map, 26, 18));
        Assert.Equal(terrainVersion, map.TerrainVersion);
        Assert.Equal(-.04f, TerrainSprite.Elevation(map, 26, 18));
        var shore = Assert.Single(ShorelineLayout.BlockyCell(map, 26, 18));
        Assert.True(shore.Water);
        Assert.Contains(new Vector2(26, 18), shore.Polygon);
        Assert.Contains(new Vector2(27, 19), shore.Polygon);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void EveryCaveVersionKeepsItsWholeReservationAndClosedBoundaryAtItsExactDatum(int version)
    {
        var map = new GameMap(160, 160, new GameContent());
        foreach (var facing in Enum.GetValues<BaileyGateSide>())
        {
            var cave = new SettlementCave(new(80, 80), facing, .65f) { GeometryVersion = version };
            NaturalTerrainDatum[] datums = [new(cave.Reservation, cave.GroundHeight)];
            var surface = new NaturalHillSurface(TerrainSprite.CaptureElevations(map), datums);
            datums[0] = new(cave.Reservation, 5);
            var area = cave.Reservation;
            for (int z = area.Y * 2; z <= (area.Bottom + 1) * 2; z++)
                for (int x = area.X * 2; x <= (area.Right + 1) * 2; x++)
                    Assert.Equal(cave.GroundHeight, surface.BoundarySample(x / 2f, z / 2f).Height);
            for (int lane = 0; lane < 6; lane++)
            {
                var point = cave.World(new(-7 + lane * 3, 1));
                Assert.Equal(cave.GroundHeight, surface.Sample(point.X, point.Y).Height);
            }
        }
    }

    [Fact]
    public void FoundationsStayLevelWithoutRaisingSavedBuildingFloorsOrChangingFootprints()
    {
        var map = Hills();
        var plot = new CellRect(7, 15, 3, 5);
        float floor = plot.Cells().Max(p => TerrainSprite.Elevation(map, p.X, p.Y));
        var surface = new NaturalHillSurface(TerrainSprite.CaptureElevations(map), foundations: [plot]);
        var range = surface.HeightRange(plot);
        Assert.InRange(range.Max, 0, floor);
        Assert.True(range.Min < floor);
        for (int z = plot.Y; z <= plot.Bottom; z++)
            for (int x = plot.X; x <= plot.Right; x++)
                foreach (var vertex in Vertices(surface.Chunk(x / 16, z / 16), x, z))
                    Assert.True(vertex.Position.Y <= floor);
    }

    [Fact]
    public void FlatAndPartialEdgeChunksRetainExactFlatGroundAndRejectOffMapSampling()
    {
        var map = new GameMap(35, 29, new GameContent());
        var surface = TerrainSprite.CaptureNaturalSurface(map);
        var corner = surface.Chunk(2, 1);
        Assert.True(corner.IsFlat);
        Assert.Equal(0, corner.FlatHeight);
        Assert.Equal(new CellRect(32, 16, 3, 13), corner.Bounds);
        Assert.Equal(new NaturalTerrainSample(0, Vector3.UnitY), surface.BoundarySample(35, 29));
        foreach (var point in new[] { new Vector2(-.01f, 0), new(35, 2), new(2, 29), new(float.NaN, 0) })
            Assert.False(surface.TrySample(point.X, point.Y, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => surface.Sample(35, 2));
    }

    [Fact]
    public void PartialEdgeChunkNormalsMatchHeightDifferencesAcrossFoundationAndCaveDatums()
    {
        var map = new GameMap(35, 29, new GameContent());
        for (int z = 18; z < map.Height; z++)
            for (int x = 25; x < map.Width; x++)
                map.SetTerrain(x, z, map.Content.Terrains.Get("Hill"));
        var surface = new NaturalHillSurface(TerrainSprite.CaptureElevations(map),
            [new(new(33, 27, 2, 2), .35f)], [new(31, 25, 2, 2)]);
        var chunk = surface.Chunk(2, 1);
        foreach (var vertex in chunk.Bounds.Cells().SelectMany(cell => Vertices(chunk, cell.X, cell.Y)).Distinct())
        {
            float x = vertex.Position.X, z = vertex.Position.Z;
            float left = Math.Max(0, x - .5f), right = Math.Min(map.Width, x + .5f);
            float back = Math.Max(0, z - .5f), front = Math.Min(map.Height, z + .5f);
            float dx = (surface.BoundarySample(right, z).Height - surface.BoundarySample(left, z).Height) /
                (right - left);
            float dz = (surface.BoundarySample(x, front).Height - surface.BoundarySample(x, back).Height) /
                (front - back);
            Assert.InRange(Vector3.Distance(Vector3.Normalize(new(-dx, 1, -dz)), vertex.Normal), 0, .00001f);
        }
    }

    [Fact]
    public void SupportCacheAccountingDeduplicatesRetainedCellsAndReleasesBothCacheGenerations()
    {
        var map = new GameMap(128, 80, new GameContent());
        var surface = TerrainSprite.CaptureNaturalSurface(map);
        var roads = new RoadMeshLayout(map, []);
        var first = roads.SupportCell(0, 0, surface);
        long oneCell = roads.SupportCacheBytes;
        Assert.True(oneCell > 0);
        Assert.Same(first, roads.SupportCell(0, 0, surface));
        Assert.Equal(oneCell, roads.SupportCacheBytes);
        for (int index = 1; index < 8192; index++)
            roads.SupportCell(index % map.Width, index / map.Width, surface);
        Assert.Equal(oneCell * 8192, roads.SupportCacheBytes);

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long observed = 0;
        for (int read = 0; read < 64; read++) observed = roads.SupportCacheBytes;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.Equal(oneCell * 8192, observed);
        Assert.True(allocated < 16384, $"Cache byte reads allocated {allocated} bytes.");

        roads.SupportCell(0, 64, surface);
        Assert.Equal(oneCell, roads.SupportCacheBytes);
        var changed = surface.WithFoundation(new(0, 0, 1, 1));
        roads.SupportCell(0, 0, changed);
        Assert.Equal(oneCell * 2, roads.SupportCacheBytes);
        GC.KeepAlive(surface);
    }

    [Fact]
    public void ClippedLandPiecesFollowCanonicalTrianglesWithoutHolesOrOppositeWinding()
    {
        var surface = TerrainSprite.CaptureNaturalSurface(Hills());
        var a = new Vector2(8.13f, 18.07f);
        var b = new Vector2(8.94f, 18.24f);
        var c = new Vector2(8.36f, 18.93f);
        var faces = surface.ConformTriangle(8, 18, a, b, c);
        double area = 0;
        foreach (var face in faces)
        {
            var cross = Vector3.Cross(face.B.Position - face.A.Position, face.C.Position - face.A.Position);
            Assert.True(cross.Y < 0);
            area -= cross.Y / 2;
            var centroid = (face.A.Position + face.B.Position + face.C.Position) / 3;
            Assert.Equal(centroid.Y, surface.Sample(centroid.X, centroid.Z).Height, 5);
        }
        double expected = ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2;
        Assert.Equal(expected, area, 5);
    }

    [Fact]
    public void CutAndBankEdgesSplitAtEveryCrossedSurfacePlane()
    {
        var surface = TerrainSprite.CaptureNaturalSurface(Hills());
        var a = new Vector2(8.04f, 18.12f);
        var b = new Vector2(8.96f, 18.81f);
        var cuts = NaturalHillSurface.EdgeSplits(a, b);
        Assert.True(cuts.Count > 2);
        for (int i = 1; i < cuts.Count; i++)
        {
            var start = Vector2.Lerp(a, b, cuts[i - 1]);
            var end = Vector2.Lerp(a, b, cuts[i]);
            var middle = (start + end) / 2;
            Assert.Equal((surface.Sample(start.X, start.Y).Height + surface.Sample(end.X, end.Y).Height) / 2,
                surface.Sample(middle.X, middle.Y).Height, 5);
        }
    }

    [Fact]
    public void LocalDependencyStampsTrackFoundationChangesWithoutInvalidatingDistantChunks()
    {
        var map = Hills();
        var surface = TerrainSprite.CaptureNaturalSurface(map);
        var nearby = new CellRect(0, 16, 16, 16);
        var distant = new CellRect(32, 0, 16, 16);
        ulong nearStamp = surface.DependencyStamp(nearby), farStamp = surface.DependencyStamp(distant);
        map.SetBuilding(7, 18, map.Content.Buildings.Get("Town Well"));
        var changed = TerrainSprite.CaptureNaturalSurface(map);
        Assert.NotEqual(nearStamp, changed.DependencyStamp(nearby));
        Assert.Equal(farStamp, changed.DependencyStamp(distant));
    }

    [Fact]
    public void OrdinaryActorFeetUseNaturalGroundButCommittedPosesRetainTheirDatums()
    {
        var map = Hills();
        const float x = 8.25f, z = 18.25f;
        float logical = TerrainSprite.Elevation(map, 8, 18);
        float natural = TerrainSprite.CaptureNaturalSurface(map).Sample(x, z).Height;
        Assert.NotEqual(logical, natural);
        Assert.Equal(natural, TerrainSprite.GroundElevation(map, x, z));
        Assert.Equal(natural, TerrainSprite.ActorGroundElevation(map, x, z, 0));
        Assert.Equal(logical, TerrainSprite.ActorGroundElevation(map, x, z, .7f));
        Assert.Equal(logical, TerrainSprite.ActorGroundElevation(map, x, z, 0, committedPose: true));
    }

    [Fact]
    public void ProposedFoundationMatchesCommittedTerrainWithoutMutatingThePublishedSurface()
    {
        var map = Hills();
        var original = TerrainSprite.CaptureNaturalSurface(map);
        var plot = new CellRect(7, 18, 1, 1);
        var proposed = original.WithFoundation(plot);
        Assert.Same(proposed, proposed.WithFoundation(plot));
        map.SetBuilding(plot.X, plot.Y, map.Content.Buildings.Get("Town Well"));
        var committed = TerrainSprite.CaptureNaturalSurface(map);
        for (int z = 32; z <= 42; z++)
            for (int x = 10; x <= 20; x++)
                Assert.Equal(proposed.Sample(x / 2f, z / 2f), committed.Sample(x / 2f, z / 2f));
        Assert.True(original.Sample(7.75f, 18.5f).Height > 0);
        Assert.Equal(0, proposed.Sample(7.75f, 18.5f).Height);
    }

    [Fact]
    public void BatchedFoundationCeilingsMatchCommittedPlotsRegardlessOfInputOrderOrDuplicates()
    {
        var map = Hills();
        var original = TerrainSprite.CaptureNaturalSurface(map);
        CellRect[] plots = [new(7, 18, 1, 1), new(8, 19, 1, 1)];
        var proposed = original.WithFoundations([plots[1], plots[0], plots[1]]);
        Assert.Same(proposed, proposed.WithFoundations(plots));
        foreach (var plot in plots) map.SetBuilding(plot.X, plot.Y, map.Content.Buildings.Get("Town Well"));
        var committed = TerrainSprite.CaptureNaturalSurface(map);
        for (int z = 32; z <= 44; z++)
            for (int x = 10; x <= 22; x++)
                Assert.Equal(proposed.Sample(x / 2f, z / 2f), committed.Sample(x / 2f, z / 2f));
        Assert.True(original.Sample(7.75f, 18.5f).Height > 0);
    }

    [Fact]
    public void ProposedFoundationOccupancyIncludesEntirePlotsButNotTheirTerrainBlendCollars()
    {
        var original = TerrainSprite.CaptureNaturalSurface(Hills());
        CellRect[] plots = [new(7, 15, 3, 5), new(12, 21, 2, 2)];
        var proposed = original.WithFoundations(plots);
        foreach (var plot in plots)
            foreach (var cell in plot.Cells())
            {
                Assert.True(proposed.HasFoundationAt(cell.X, cell.Y));
                Assert.False(original.HasFoundationAt(cell.X, cell.Y));
            }
        foreach (var cell in new[] { new Pos(6, 15), new(10, 18), new(9, 20), new(14, 22) })
            Assert.False(proposed.HasFoundationAt(cell.X, cell.Y));
        Assert.Throws<ArgumentOutOfRangeException>(() => proposed.HasFoundationAt(-1, 15));
    }

    [Fact]
    public void NaturalShoulderNumericRegressionSamplesTheEmittedFacetsNotTheNonlinearConstructionFunction()
    {
        var map = Hills();
        var natural = TerrainSprite.CaptureNaturalSurface(map);
        var path = VerticalRoad(map.Content.Roads.Default, 7.5);
        var roads = new RoadMeshLayout(map, [path]);
        var point = new Vector2(8.06f, 18);
        float inner = roads.SupportedShoulderHeight(new(8, 18), natural.Sample(8, 18).Height);
        float outer = roads.SupportedShoulderHeight(new(8.12f, 18), natural.Sample(8.12f, 18).Height);
        float expected = inner + (outer - inner) * ((point.X - 8) / .12f);
        float analytic = roads.SupportedShoulderHeight(point, natural.Sample(point.X, point.Y).Height);
        Assert.Equal(expected, roads.GroundHeightAt(point, natural.Sample(point.X, point.Y).Height), 5);
        Assert.True(Math.Abs(analytic - expected) > .005f);
        var support = roads.SupportCell(8, 18, natural);
        Assert.Same(support, roads.SupportCell(8, 18, natural));
        var emitted = Enumerable.Range(0, support.Triangles.Count / 3).Select(face =>
            new ZoneSurfaceLayout.SurfaceTriangle(support.Triangles[face * 3],
                support.Triangles[face * 3 + 1], support.Triangles[face * 3 + 2])).ToArray();
        Assert.NotEmpty(emitted);
        foreach (var face in emitted)
        {
            // A float-rounded centroid can leave a representable but very narrow facet.
            double x = ((double)face.A.X + face.B.X + face.C.X) / 3;
            double z = ((double)face.A.Z + face.B.Z + face.C.Z) / 3;
            Assert.True(support.TryHeightAt(x, z, out float height));
            Assert.Equal((float)(((double)face.A.Y + face.B.Y + face.C.Y) / 3), height, 5);
        }
    }

    [Theory]
    [InlineData(16, 133)]
    [InlineData(20, 132)]
    public void RoundedNaturalShoulderIntersectionsDoNotLeaveHeightDiscontinuousTJunctions(int x, int z)
    {
        var game = CityGame.New(new GameConfig { Seed = 42, MapWidth = 320, MapHeight = 320 });
        game.Map.SetPreviewElevationProfile(TerrainElevationProfile.Triple);
        double[] xs = [17.503162, 17.652275, 17.80139, 17.950502, 18.099617, 18.24873,
            18.397842, 18.546955, 18.696068, 18.845182, 18.994295];
        double[] zs = [127.13913, 128.11768, 129.09624, 130.0748, 131.05334, 132.0319,
            133.01047, 133.98901, 134.96758, 135.94614, 136.92468];
        var path = new RoadPath(game.Map.Content.Roads.Get("King's Road"), true, false,
            xs.Select(value => value * RoadCurves.CellWidth).ToArray(),
            zs.Select(value => value * RoadCurves.CellHeight).ToArray());
        var roads = new RoadMeshLayout(game.Map, [path]);
        var triangles = roads.SupportCell(x, z).Triangles;
        Assert.NotEmpty(triangles);
        foreach (var point in triangles.Distinct())
            for (int face = 0; face < triangles.Count; face += 3)
                for (int edge = 0; edge < 3; edge++)
                {
                    var a = triangles[face + edge];
                    var b = triangles[face + (edge + 1) % 3];
                    var delta = new Vector2(b.X - a.X, b.Z - a.Z);
                    double length = (double)delta.X * delta.X + (double)delta.Y * delta.Y;
                    if (length == 0) continue;
                    double t = (((double)point.X - a.X) * delta.X + ((double)point.Z - a.Z) * delta.Y) / length;
                    if (t <= .001 || t >= .999) continue;
                    double cross = delta.X * ((double)point.Z - a.Z) - delta.Y * ((double)point.X - a.X);
                    if (cross * cross > length * 1e-10) continue;
                    float height = (float)(a.Y + (b.Y - a.Y) * t);
                    Assert.True(Math.Abs(point.Y - height) < .001f,
                        $"Shoulder node {point} leaves a T-junction on {a}-{b}, edge height {height}.");
                }
    }

    [Theory]
    [InlineData(42, 12.999636f, 35.94291f)]
    [InlineData(1, 22.5f, 76.36001f)]
    public void NaturalCombatRoadBoundaryCounterexamplesHavePhysicalGround(int seed, float x, float z)
    {
        var game = CityGame.New(new GameConfig { Seed = seed });
        SettlementDebugSetup.Apply(game, siege: true, gateSide: BaileyGateSide.Bottom);
        Assert.True(game.DebugRemoveGoblins().Success);
        Assert.True(game.Map.TerrainAt((int)x, (int)z).Buildable);
        Assert.True(float.IsFinite(TerrainSprite.GroundElevation(game.Map, x, z)));
    }

    [Fact]
    public void SnappedRoadBoundaryEdgesUseTheSameCoordinatesAsTheirVertices()
    {
        Vector2[] fragment = [new(.000004f, .000004f), new(.000006f, .000004f),
            Vector2.UnitX, Vector2.One, Vector2.UnitY];
        var loops = RoadMeshLayout.SupportPolygons.ExteriorLoops([fragment], .00001f);
        Assert.Single(loops);
        Assert.Equal(1, RoadMeshLayout.SupportPolygons.Area(loops[0]), 5);
    }

    [Fact]
    public void SnappedDegenerateFragmentsCannotCancelAnExteriorEdge()
    {
        Vector2[][] pieces =
        [
            [new(.347229f, .064331055f), new(1, .032910213f), new(1, 1), new(.39224058f, 1)],
            [new(0, .08104477f), new(.347229f, .064331055f), new(.39224058f, 1), new(0, 1)],
            [new(0, .08102455f), new(.347229f, .064331055f), new(0, .08104477f)],
        ];
        var loops = RoadMeshLayout.SupportPolygons.ExteriorLoops(pieces.ToList(), 1f / 16384);
        Assert.Single(loops);
        Assert.InRange(RoadMeshLayout.SupportPolygons.Area(loops[0]), .94, .96);
    }

    [Fact]
    public void LargeRandomSeedOneRoadSupportBoundaryCloses()
    {
        var game = CityGame.New(new GameConfig { Seed = 1, MapWidth = 640, MapHeight = 640 });
        var roads = new RoadMeshLayout(game.Map, RoadCurves.Extract(game.Map, (_, _) => false));
        Assert.NotEmpty(roads.SupportCell(532, 557).Triangles);
    }

    [Fact]
    public void OverlappingSnappedFragmentsFormOneBoundaryWithoutDoubleFilledSlivers()
    {
        const float grid = 1f / 32768;
        Vector2[][] pieces =
        [
            [new(0, 1), new(1, 0), new(1, 1)],
            [new(1, 0), new(2, 0), new(1, 1)],
            [new(0, 1), new(2, 0), new(2, 1)],
        ];
        var loops = RoadMeshLayout.SupportPolygons.ExteriorLoops(
            pieces.Select(piece => piece.Select(point => point * grid).ToArray()).ToList(), grid);
        var boundary = Assert.Single(loops);
        Assert.Equal(1.5, RoadMeshLayout.SupportPolygons.Area(boundary) / (grid * grid), 8);
        Assert.Equal(1.5, RoadMeshLayout.SupportPolygons.Triangulate(boundary)
            .Sum(RoadMeshLayout.SupportPolygons.Area) / (grid * grid), 8);
    }

    [Fact]
    public void SnappedUnionPartitionsHolesWithoutFillingThem()
    {
        Vector2[][] pieces =
        [
            [new(0, 0), new(1, 0), new(1, .25f), new(0, .25f)],
            [new(0, .75f), new(1, .75f), new(1, 1), new(0, 1)],
            [new(0, .25f), new(.25f, .25f), new(.25f, .75f), new(0, .75f)],
            [new(.75f, .25f), new(1, .25f), new(1, .75f), new(.75f, .75f)],
        ];
        var loops = RoadMeshLayout.SupportPolygons.ExteriorLoops(pieces.ToList(), 1f / 32768);
        Assert.All(loops, loop => Assert.True(RoadMeshLayout.SupportPolygons.Area(loop) > 0));
        var triangles = loops.SelectMany(RoadMeshLayout.SupportPolygons.Triangulate).ToArray();
        Assert.Equal(.75, triangles.Sum(RoadMeshLayout.SupportPolygons.Area), 8);
        Assert.All(triangles, triangle =>
        {
            var center = (triangle[0] + triangle[1] + triangle[2]) / 3;
            Assert.False(center.X > .25f && center.X < .75f && center.Y > .25f && center.Y < .75f);
        });
    }

    [Fact]
    public void OrdinarySfPreviewRoadSupportBoundaryCloses()
    {
        var options = GodotOptions.Parse(["--size", "SF", "--seed", "42"]);
        var game = CityGame.New(options.Config);
        var roads = new RoadMeshLayout(game.Map, RoadCurves.Extract(game.Map, (_, _) => false));
        Assert.NotEmpty(roads.SupportCell(276, 324).Triangles);
        foreach (var cell in new CellRect(272, 320, 16, 16).Cells())
            foreach (var vertex in roads.SupportCell(cell.X, cell.Y).Triangles)
                Assert.True(float.IsFinite(vertex.X) && float.IsFinite(vertex.Y) && float.IsFinite(vertex.Z));
    }

    [Fact]
    public void PopulatedSfCutEndpointUsesPavedOrSharedSupport()
    {
        var options = GodotOptions.Parse(["--size", "SF", "--seed", "42", "--perspective-performance-test"]);
        var game = CityGame.New(options.Config);
        var natural = TerrainSprite.CaptureNaturalSurface(game.Map);
        var roads = new RoadMeshLayout(game.Map, RoadCurves.Extract(game.Map, (_, _) => false));
        var point = new Vector2(350.7843f, 229);
        Assert.False(roads.InRoadInterior(point));
        Assert.NotNull(roads.RoadAt(point));
        Assert.Equal(roads.HeightAt(point), roads.SupportHeightAt(point, natural));
    }

    [Fact]
    public void LargeRandomCutEndpointsSampleAdjacentOrRoundoffMatchedFacets()
    {
        var game = CityGame.New(new GameConfig { Seed = 42, MapWidth = 640, MapHeight = 640 });
        var map = game.Map;
        var natural = TerrainSprite.CaptureNaturalSurface(map);
        var roads = new RoadMeshLayout(map, RoadCurves.Extract(map, (_, _) => false));
        Vector2[] points = [new(256.01703f, 400), new(285, 240), new(252, 399.78424f),
            new(227, 226.25256f)];
        foreach (var point in points)
        {
            double distance = .0001 * .0001;
            float expected = float.NaN;
            int x = (int)point.X, z = (int)point.Y;
            var cells = Enumerable.Range(-1, 2).SelectMany(dz => Enumerable.Range(-1, 2)
                .Select(dx => roads.SupportCell(x + dx, z + dz, natural))).ToArray();
            var exact = cells.Select(cell => (Found: cell.TryHeightAt(point, out float value), Value: value))
                .Where(sample => sample.Found).Select(sample => sample.Value).ToArray();
            if (exact.Length > 0)
                Assert.Contains(roads.SupportHeightAt(point, natural), exact);
            else
            {
                foreach (var cell in cells) cell.ClosestEdgeHeight(point, ref distance, ref expected);
                Assert.True(float.IsFinite(expected), $"No nearby shared facet for {point}.");
                Assert.Equal(expected, roads.SupportHeightAt(point, natural), 6);
            }
        }
        var remnantCell = roads.SupportCell(286, 240, natural);
        Assert.InRange(remnantCell.Remnants.Count, 1, 100);
        Assert.InRange(remnantCell.Remnants.Sum(RoadMeshLayout.SupportPolygons.Area), .0001, .001);
        Assert.NotEmpty(roads.SupportCell(537, 561, natural).Triangles);
        Assert.Throws<InvalidOperationException>(() => roads.SupportHeightAt(new(10, 10), natural));
    }

    [Fact]
    public void RoundedCutEndpointInterpolatesTheEmittedSlopedFacetEdge()
    {
        var cell = new RoadSupportCell([new(10, 1, 10), new(11, 3, 10), new(10, 2, 11)], []);
        double distance = .0001 * .0001;
        float height = float.NaN;
        cell.ClosestEdgeHeight(new(10.25f, 9.99998f), ref distance, ref height);
        Assert.Equal(1.5f, height, 5);
        Assert.InRange(distance, 0, .0001 * .0001);
    }

    [Fact]
    public void CutClassificationDoesNotExpandTheActualRoadCorridor()
    {
        var map = Hills();
        var roads = new RoadMeshLayout(map, [VerticalRoad(map.Content.Roads.Default, 7.5)]);
        var outside = new Vector2(8.1201f, 18.25f);
        Assert.True(roads.InGroundCorridor(outside));
        Assert.False(roads.InCellCorridor(outside, 8, 18, includeBridges: false));
        Assert.True(roads.InCellCorridor(new(8.1199f, 18.25f), 8, 18, includeBridges: false));
    }

    [Fact]
    public void PointTouchingRoadRemnantContoursTriangulateWithoutFillingOrDroppingEitherLobe()
    {
        Vector2[] contour = [new(0, 0), new(1, 0), new(1, 1), new(0, 1),
            new(0, 0), new(-1, 0), new(-1, -1), new(0, -1)];
        var triangles = RoadMeshLayout.SupportPolygons.Triangulate(contour).ToArray();
        Assert.Equal(4, triangles.Length);
        Assert.Equal(2, triangles.Sum(triangle => RoadMeshLayout.SupportPolygons.Area(triangle)), 8);
        Assert.All(triangles, triangle =>
        {
            var center = (triangle[0] + triangle[1] + triangle[2]) / 3;
            Assert.True(center.X * center.Y > 0);
        });
    }

    [Fact]
    public void ThinSupportFacetsSampleTheirExactUnroundedCentroid()
    {
        Vector3[] vertices = [new(8, .02f, 18), new(8.12f, .07f, 18.12f),
            new(8.120001f, .07001f, 18.120003f)];
        var support = new RoadSupportCell(vertices, []);
        double x = ((double)vertices[0].X + vertices[1].X + vertices[2].X) / 3;
        double z = ((double)vertices[0].Z + vertices[1].Z + vertices[2].Z) / 3;
        Assert.True(support.TryHeightAt(x, z, out float height));
        Assert.Equal((float)(((double)vertices[0].Y + vertices[1].Y + vertices[2].Y) / 3), height, 6);
    }

    [Theory]
    [InlineData(0, 8.86873436f)]
    [InlineData(1, 20.0004673f)]
    public void CapturedCombatClipSliversRetainAConvexTriangulatableBoundary(int example, float cut)
    {
        Vector2[][] polygons =
        [
            [new(8.869061f, 1.185941f), new(8.868721f, 1.185503f),
                new(8.868514f, 1.1852368f), new(8.860883f, 1.1754249f)],
            [new(20.002453f, 74.49689f), new(20.002373f, 74.49693f),
                new(20.000002f, 74.49832f), new(20.00037f, 74.49811f)],
        ];
        var polygon = polygons[example];
        if (RoadMeshLayout.SupportPolygons.Area(polygon) < 0) Array.Reverse(polygon);
        var clipped = RoadMeshLayout.SupportPolygons.Clip(polygon, new(cut, -100), new(cut, 200), true);
        Assert.True(RoadMeshLayout.SupportPolygons.Area(clipped) > 0);
        for (int i = 0; i < clipped.Length; i++)
            Assert.True(RoadMeshLayout.SupportPolygons.Cross(clipped[(i + 1) % clipped.Length] - clipped[i],
                clipped[(i + 2) % clipped.Length] - clipped[(i + 1) % clipped.Length]) >= 0);
        var triangles = RoadMeshLayout.SupportPolygons.Triangulate(clipped).ToArray();
        Assert.NotEmpty(triangles);
        double area = triangles.Sum(triangle => RoadMeshLayout.SupportPolygons.Area(triangle));
        Assert.InRange(area / RoadMeshLayout.SupportPolygons.Area(clipped), .999999, 1.000001);
    }

    [Fact]
    public void ThinNaturalRemnantsUseTheSameSupportFacetsOutsideTheOrdinaryCorridor()
    {
        var map = Hills();
        var natural = TerrainSprite.CaptureNaturalSurface(map);
        var roads = new RoadMeshLayout(map, [VerticalRoad(map.Content.Roads.Get(DefaultRoads.CobbledName), 7.68)]);
        var point = new Vector2(8.9f, 18.25f);
        Assert.False(roads.InGroundCorridor(point));
        Assert.True(natural.Sample(point.X, point.Y).Height > .3f);
        var support = roads.SupportCell(8, 18, natural);
        Assert.NotEmpty(support.Remnants);
        Assert.True(support.TryHeightAt(point, out float height));
        Assert.Equal(height, roads.GroundHeightAt(point, natural.Sample(point.X, point.Y).Height));
        Assert.Equal(0, height, 5);
        var proposed = natural.WithFoundation(new(8, 18, 1, 1));
        var occupied = roads.SupportCell(8, 18, proposed);
        Assert.Empty(occupied.Remnants);
        Assert.False(occupied.TryHeightAt(point, out _));
        Assert.True(support.TryHeightAt(point, out float retained));
        Assert.Equal(height, retained);
    }

    [Fact]
    public void AdjacentSupportPacketsShareBoundaryHeightsAndTheirPublishedTrianglesStayImmutable()
    {
        var map = Hills();
        var natural = TerrainSprite.CaptureNaturalSurface(map);
        var roads = new RoadMeshLayout(map, [VerticalRoad(map.Content.Roads.Default, 7.5)]);
        var previous = roads.SupportCell(8, 17, natural);
        var current = roads.SupportCell(8, 18, natural);
        var retained = previous.Triangles.ToArray();
        for (int i = 0; i <= 12; i++)
        {
            var point = new Vector2(8 + i / 100f, 18);
            Assert.True(previous.TryHeightAt(point, out float a));
            Assert.True(current.TryHeightAt(point, out float b));
            Assert.Equal(a, b, 5);
        }
        _ = roads.SupportCell(8, 18, natural.WithFoundation(new(8, 18, 1, 1)));
        Assert.Equal(retained, previous.Triangles.ToArray());
    }

    [Fact]
    public void DryBeachNumericRegressionIsPartOfTheImmutableCanonicalSurface()
    {
        var map = new GameMap(64, 64, new GameContent());
        for (int z = 0; z < map.Height; z++)
            for (int x = 0; x < map.Width; x++)
                if (x >= 32)
                {
                    map.SetTerrain(x, z, map.Content.Terrains.Get("Water"));
                    map.SetSeaWater(x, z, true);
                }
                else if (z >= 30) map.SetTerrain(x, z, map.Content.Terrains.Get("Hill"));
        var natural = TerrainSprite.CaptureNaturalSurface(map);
        var point = new Vector2(31.875f, 29.125f);
        var a = natural.BoundarySample(31.5f, 29);
        var b = natural.BoundarySample(32, 29);
        var c = natural.BoundarySample(32, 29.5f);
        Assert.Equal(-.16f, b.Height, 5);
        Assert.True(c.Height > 0);
        float expected = a.Height * .25f + b.Height * .5f + c.Height * .25f;
        Assert.Equal(expected, natural.Sample(point.X, point.Y).Height, 5);
        Assert.Equal(expected, TerrainSprite.GroundElevation(map, point.X, point.Y), 5);
        foreach (var face in natural.ConformTriangle(31, 29, new(31.5f, 29), new(32, 29), new(32, 29.5f)))
        {
            var center = (face.A.Position + face.B.Position + face.C.Position) / 3;
            Assert.Equal(center.Y, natural.Sample(center.X, center.Z).Height, 5);
        }
        float original = natural.Sample(point.X, point.Y).Height;
        for (int z = 0; z < map.Height; z++)
            for (int x = 32; x < map.Width; x++) map.SetSeaWater(x, z, false);
        Assert.Equal(original, natural.Sample(point.X, point.Y).Height);
        Assert.NotEqual(original, TerrainSprite.CaptureNaturalSurface(map).Sample(point.X, point.Y).Height);
    }

    private static RoadPath VerticalRoad(RoadType type, double x) =>
        new(type, true, false, [x * RoadCurves.CellWidth, x * RoadCurves.CellWidth],
            [10.5 * RoadCurves.CellHeight, 25.5 * RoadCurves.CellHeight]);

    private static GameMap Hills()
    {
        var map = new GameMap(48, 40, new GameContent());
        var hill = map.Content.Terrains.Get("Hill");
        for (int z = 6; z < 32; z++)
            for (int x = 8; x < 36; x++) map.SetTerrain(x, z, hill);
        return map;
    }

    private static IEnumerable<NaturalTerrainVertex> Vertices(NaturalTerrainChunk chunk, int x, int z)
    {
        for (int i = 0; i < NaturalHillSurface.TrianglesPerCell; i++)
        {
            var triangle = chunk.Triangle(x, z, i);
            yield return triangle.A;
            yield return triangle.B;
            yield return triangle.C;
        }
    }
}
