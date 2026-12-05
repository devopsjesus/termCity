using System.Text.Json.Nodes;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using Xunit.Abstractions;
using TermCity.GodotApp;
using TermCity.Core.Session;

namespace TermCity.Tests;

public class SettlementCaveTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(BaileyGateSide.Top, 1)]
    [InlineData(BaileyGateSide.Right, 1)]
    [InlineData(BaileyGateSide.Bottom, 1)]
    [InlineData(BaileyGateSide.Left, 1)]
    [InlineData(BaileyGateSide.Top, 2)]
    [InlineData(BaileyGateSide.Right, 2)]
    [InlineData(BaileyGateSide.Bottom, 2)]
    [InlineData(BaileyGateSide.Left, 2)]
    public void NaturalOutcropPublishesRenderableCapsAndSixBodyClearLanes(BaileyGateSide facing, int geometryVersion)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = geometryVersion };
        var mesh = CaveArtwork.Mesh(cave);
        var packet = new HeroCollisionWorld(new(new(0, -1, 0), new(80, 20, 80)),
            triangles: mesh.Triangles.Select(face => new HeroCollisionTriangle(face.A, face.B, face.C)));
        Assert.Equal(mesh.Triangles.Count, packet.TriangleCount);
        float radius = (float)(SiegeEnemies.StoneTroll.CollisionRadius(5) * 1.375);
        const float height = 11 * .225f;
        System.Numerics.Vector3 At(float side, float depth)
        {
            var point = cave.World(new(side, depth));
            return new(point.X, .1f, point.Y);
        }
        foreach (float lane in new[] { -7f, -4f, -1f, 2f, 5f, 8f })
        {
            var start = At(lane, -.9f - radius - .05f);
            var end = At(lane, 5);
            Assert.True(packet.Contains(start, radius, height));
            foreach (float depth in new[] { -.9f, 2f, 5f })
                Assert.False(CaveArtwork.Blocks(cave, cave.World(new(lane, depth)), radius, height),
                    $"The refined mouth must remain body-clear: facing={facing}, lane={lane}, depth={depth}.");
            var current = start;
            for (int step = 0; step < 90; step++)
                current = packet.Move(current, (end - start) / 90, radius, height).Feet;
            Assert.InRange(System.Numerics.Vector3.Distance(current, end), 0, .05f);
        }
        Assert.NotNull(CaveArtwork.SegmentHit(cave, At(12, -3), At(12, 5)));
        Assert.True(CaveArtwork.Blocks(cave, cave.World(new(12, 3)), .2, height));
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void CraggyEntranceAllowsFounderToWalkBothDirections(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        var packet = new HeroCollisionWorld(new(new(0, -1, 0), new(80, 20, 80)),
            triangles: CaveArtwork.Mesh(cave).Triangles.Select(face => new HeroCollisionTriangle(face.A, face.B, face.C)));
        System.Numerics.Vector3 At(float depth)
        {
            var point = cave.World(new(0, depth));
            return new(point.X, .1f, point.Y);
        }
        var start = At(-4);
        var end = At(5);
        var current = start;
        foreach (var target in new[] { end, start })
        {
            var delta = (target - current) / 90;
            for (int step = 0; step < 90; step++)
                current = packet.Move(current, delta, HeroState.Radius, HeroState.Height).Feet;
            Assert.InRange(System.Numerics.Vector2.Distance(new(current.X, current.Z),
                new(target.X, target.Z)), 0, .05f);
        }
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void NaturalCaveEntranceRetainsPhysicalRockRelief(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        var forward = cave.Forward;
        var across = new System.Numerics.Vector2(-forward.Y, forward.X);
        var center = new System.Numerics.Vector2(cave.Mouth.X + .5f, cave.Mouth.Y + .5f);
        var facets = CaveArtwork.Mesh(cave).Triangles.Select(face =>
            (A: Local(face.A), B: Local(face.B), C: Local(face.C)))
            .Where(face => Math.Min(face.A.Y, Math.Min(face.B.Y, face.C.Y)) > 3 &&
                Math.Max(face.A.Y, Math.Max(face.B.Y, face.C.Y)) < 7 &&
                Math.Max(face.A.Z, Math.Max(face.B.Z, face.C.Z)) < .1f)
            .Select(face => (face.A, face.B, face.C,
                Normal: System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(face.B - face.A, face.C - face.A))))
            .Where(face => face.Normal.Z < -.25f && face.Normal.Y > -.75f).ToArray();
        Assert.True(facets.Length > 40);
        var depths = facets.SelectMany(face => new[] { face.A.Z, face.B.Z, face.C.Z }).ToArray();
        Assert.True(depths.Max() - depths.Min() > .45f);
        Assert.True(facets.Max(face => face.Normal.X) - facets.Min(face => face.Normal.X) > .3f);

        System.Numerics.Vector3 Local(System.Numerics.Vector3 point)
        {
            var offset = new System.Numerics.Vector2(point.X, point.Z) - center;
            return new(System.Numerics.Vector2.Dot(offset, across), point.Y,
                -System.Numerics.Vector2.Dot(offset, forward));
        }
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void NaturalCaveMouthCeilingSlopesDownTowardTheEntrance(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        foreach (float across in new[] { -6f, 0f, 6f })
        {
            float front = Height(across, -.85f);
            float behind = Height(across, 1);
            Assert.True(behind - front > .5f,
                $"The mouth ceiling must fall toward the entrance: front={front}, behind={behind}.");
        }
        Assert.True(Height(-5, -.85f) > 4.7f, "The left side of the entrance must not have a sharp downward notch.");
        Assert.True(Height(2.5f, -.85f) > 4.9f, "The right side of the entrance must not have a sharp downward notch.");
        Assert.True(Height(-4, -.85f) > Height(4, -.85f) + .25f,
            "The vault must have a visibly asymmetric profile.");

        float Height(float across, float depth)
        {
            var point = cave.World(new(across, depth));
            var hit = CaveArtwork.SegmentHit(cave, new(point.X, .1f, point.Y), new(point.X, 30, point.Y));
            Assert.NotNull(hit);
            return .1f + 29.9f * hit.Value;
        }
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void StalactitesFormPhysicalCeilingReliefAboveTheClearPassage(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        float Height(float across)
        {
            var point = cave.World(new(across, 1.2f));
            var hit = CaveArtwork.SegmentHit(cave, new(point.X, .1f, point.Y), new(point.X, 10, point.Y));
            Assert.NotNull(hit);
            return .1f + 9.9f * hit.Value;
        }
        float tip = Height(2);
        Assert.InRange(tip, 2.95f, 4.8f);
        Assert.True(Height(3.5f) - tip > .5f, "The hanging rock must form a real downward point.");
        Assert.False(CaveArtwork.Blocks(cave, cave.World(new(2, 1.2f)),
            SiegeEnemies.StoneTroll.CollisionRadius(5) * 1.375, 11 * .225f));
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void EntranceRockHasQuietCenterAndProjectingShoulders(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        float Depth(float across, float height)
        {
            var a = cave.World(new(across, -5.8f));
            var b = cave.World(new(across, 4));
            var hit = CaveArtwork.SegmentHit(cave, new(a.X, height, a.Y), new(b.X, height, b.Y));
            Assert.NotNull(hit);
            return -5.8f + 9.8f * hit.Value;
        }
        float center = Depth(0, 6);
        Assert.True(Depth(-8, 6) < center - .25f, "The left rock shoulder must project ahead of the center.");
        Assert.True(Depth(8, 6) < center - .25f, "The right rock shoulder must project ahead of the center.");
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void EntranceShouldersFlangeForwardAndOutwardBeyondTheClearMouth(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        foreach (float side in new[] { -14f, 14f })
        {
            var point = cave.World(new(side, -1.4f));
            Assert.NotNull(CaveArtwork.SegmentHit(cave, new(point.X, .1f, point.Y), new(point.X, 30, point.Y)));
        }
        var start = cave.World(new(12, -4.3f));
        var packet = new HeroCollisionWorld(new(new(0, -1, 0), new(80, 20, 80)),
            triangles: CaveArtwork.Mesh(cave).Triangles.Select(face => new HeroCollisionTriangle(face.A, face.B, face.C)));
        float radius = (float)(SiegeEnemies.StoneTroll.CollisionRadius(5) * 1.375);
        Assert.True(packet.Contains(new(start.X, .1f, start.Y), radius, 11 * .225f));
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void EntranceRockMeetsBothSideWallsWithoutAnOpenCorner(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        var center = new System.Numerics.Vector2(cave.Mouth.X + .5f, cave.Mouth.Y + .5f);
        var across = new System.Numerics.Vector2(-cave.Forward.Y, cave.Forward.X);
        var faces = CaveArtwork.Mesh(cave).Triangles
            .Select(face => new[] { face.A, face.B, face.C }).ToArray();
        foreach (int side in new[] { -1, 1 })
        {
            float Across(System.Numerics.Vector3 point)
            {
                var offset = new System.Numerics.Vector2(point.X, point.Z) - center;
                return System.Numerics.Vector2.Dot(offset, across) * side;
            }
            float Depth(System.Numerics.Vector3 point)
            {
                var offset = new System.Numerics.Vector2(point.X, point.Z) - center;
                return -System.Numerics.Vector2.Dot(offset, cave.Forward);
            }
            var upperCorners = faces.SelectMany(vertices => vertices).Distinct()
                .Where(point =>
                    Math.Abs(Across(point) - 10.5f) < .0001f &&
                    Depth(point) is >= -.9001f and <= -.4999f && point.Y > 3.26f && point.Y < 7)
                .Where(point =>
                {
                    var incident = faces.Where(vertices => vertices.Contains(point)).ToArray();
                    return incident.Any(vertices => vertices.Any(vertex => Across(vertex) < Across(point) - .05f)) &&
                        incident.Any(vertices => vertices.Any(vertex => Across(vertex) > Across(point) + .05f));
                }).ToArray();
            Assert.True(upperCorners.Select(point => point.Y).Distinct().Count() >= 3,
                $"The shoulder must share the rock-face corner vertices: side={side}.");
            Assert.True(upperCorners.Max(Depth) - upperCorners.Min(Depth) > .15f,
                $"The shared rock-face corner must follow a curved recess: side={side}.");
            var lowerCorners = faces.SelectMany(vertices => vertices).Distinct()
                .Where(point => Across(point) is >= 10.499f and <= 11.06f &&
                    Math.Abs(Depth(point) + .9f) < .0001f && point.Y is > .1f and < 3.2f)
                .Where(point =>
                {
                    var incident = faces.Where(vertices => vertices.Contains(point)).ToArray();
                    return incident.Any(vertices => vertices.Any(vertex => Depth(vertex) > -.85f)) &&
                        incident.Any(vertices => vertices.Any(vertex => Across(vertex) > Across(point) + .05f));
                }).ToArray();
            Assert.True(lowerCorners.Select(point => point.Y).Distinct().Count() >= 3,
                $"The shaped jamb must share its vertices with the exterior and passage: side={side}.");
            Assert.True(lowerCorners.Max(Across) - lowerCorners.Min(Across) > .2f,
                $"The shared jamb must not form a straight vertical seam: side={side}.");
        }
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void EntranceShoulderJoinsAvoidSharpFolds(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        var across = new System.Numerics.Vector2(-cave.Forward.Y, cave.Forward.X);
        var center = new System.Numerics.Vector2(cave.Mouth.X + .5f, cave.Mouth.Y + .5f);
        var edges = new Dictionary<(System.Numerics.Vector3, System.Numerics.Vector3), List<System.Numerics.Vector3>>();
        static int Compare(System.Numerics.Vector3 a, System.Numerics.Vector3 b)
        {
            int x = a.X.CompareTo(b.X);
            if (x != 0) return x;
            int y = a.Y.CompareTo(b.Y);
            return y != 0 ? y : a.Z.CompareTo(b.Z);
        }
        foreach (var face in CaveArtwork.Mesh(cave).Triangles)
        {
            var normal = System.Numerics.Vector3.Normalize(
                System.Numerics.Vector3.Cross(face.B - face.A, face.C - face.A));
            foreach (var (a, b) in new[] { (face.A, face.B), (face.B, face.C), (face.C, face.A) })
            {
                var key = Compare(a, b) < 0 ? (a, b) : (b, a);
                if (!edges.TryGetValue(key, out var normals)) edges.Add(key, normals = []);
                normals.Add(normal);
            }
        }
        foreach (int side in new[] { -1, 1 })
        {
            var joins = edges.Where(pair =>
            {
                var (a, b) = pair.Key;
                var midpoint = (a + b) / 2;
                var offset = new System.Numerics.Vector2(midpoint.X, midpoint.Z) - center;
                float x = System.Numerics.Vector2.Dot(offset, across) * side;
                float z = -System.Numerics.Vector2.Dot(offset, cave.Forward);
                return pair.Value.Count == 2 && x is > 11.2f and < 15f && z is > -2.6f and < -.9f &&
                    midpoint.Y is > 1f and < 6f &&
                    ((pair.Value[0].Y > .2f && Math.Abs(pair.Value[1].Y) < .15f) ||
                     (pair.Value[1].Y > .2f && Math.Abs(pair.Value[0].Y) < .15f));
            }).ToArray();
            Assert.NotEmpty(joins);
            foreach (var join in joins)
                Assert.True(System.Numerics.Vector3.Dot(join.Value[0], join.Value[1]) > -.5f,
                    $"The shoulder must not sharply fold back into the hillside: facing={facing}, side={side}.");
        }
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void CurvedPassageJambsMeetTheRearWallWithoutOpenEdges(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        var across = new System.Numerics.Vector2(-cave.Forward.Y, cave.Forward.X);
        var center = new System.Numerics.Vector2(cave.Mouth.X + .5f, cave.Mouth.Y + .5f);
        System.Numerics.Vector3 Local(System.Numerics.Vector3 point)
        {
            var offset = new System.Numerics.Vector2(point.X, point.Z) - center;
            return new(System.Numerics.Vector2.Dot(offset, across), point.Y,
                -System.Numerics.Vector2.Dot(offset, cave.Forward));
        }
        var edges = new Dictionary<(System.Numerics.Vector3, System.Numerics.Vector3), int>();
        foreach (var face in CaveArtwork.Mesh(cave).Triangles)
        {
            foreach (var (a, b) in new[] { (Local(face.A), Local(face.B)), (Local(face.B), Local(face.C)),
                (Local(face.C), Local(face.A)) })
            {
                if (Math.Abs(a.Z - 7) > .0001f || Math.Abs(b.Z - 7) > .0001f ||
                    Math.Abs(a.X) < 10.49f || Math.Abs(b.X) < 10.49f ||
                    a.Y <= 0 || b.Y <= 0 || a.Y >= 3.2f || b.Y >= 3.2f) continue;
                var key = a.Y < b.Y ? (a, b) : (b, a);
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }
        }
        Assert.True(edges.Count >= 8, "Both rear jambs must have subdivided shared edges.");
        Assert.All(edges, edge => Assert.Equal(2, edge.Value));
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void RearHillsideEasesIntoTheGround(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        float Height(float depth)
        {
            var point = cave.World(new(0, depth));
            var hit = CaveArtwork.SegmentHit(cave, new(point.X, 30, point.Y), new(point.X, 0, point.Y));
            Assert.NotNull(hit);
            return 30 * (1 - hit.Value);
        }
        float high = Height(10), middle = Height(14), low = Height(18), toe = Height(20);
        Assert.True(high > middle && middle > low && low > toe);
        Assert.InRange(low, 1.4f, 2.8f);
        Assert.True((low - toe) / 2 < (middle - low) / 4,
            "The back slope must ease rather than finish at a sharp edge.");
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 28)]
    public void NaturalCaveBackHasOneOuterSurfaceAndOneInnerWall(int version, int outsideDepth)
    {
        var cave = new SettlementCave(new(40, 40), BaileyGateSide.Top, 0) { GeometryVersion = version };
        System.Numerics.Vector3 At(float x, float depth)
        {
            var point = cave.World(new(x, depth));
            return new(point.X, 1.2f, point.Y);
        }
        foreach (float x in new[] { -6f, 0f, 6f })
        {
            var start = At(x, outsideDepth);
            var end = At(x, 6.6f);
            for (int surface = 0; surface < 2; surface++)
            {
                var hit = CaveArtwork.SegmentHit(cave, start, end);
                Assert.NotNull(hit);
                var direction = System.Numerics.Vector3.Normalize(end - start);
                start = System.Numerics.Vector3.Lerp(start, end, hit.Value) + direction * .002f;
            }
            Assert.Null(CaveArtwork.SegmentHit(cave, start, end));
        }
    }

    [Fact]
    public void HillsideAndDirtStayInsideTheirVersionedReservationWithoutChangingLegacyBounds()
    {
        var old = new SettlementCave(new(40, 40), BaileyGateSide.Top, 0);
        Assert.Equal(old.Reservation, (old with { GeometryVersion = 1 }).Reservation);
        var cave = old with { GeometryVersion = CaveArtwork.LatestGeometryVersion };
        Assert.True(cave.Reservation.Area > old.Reservation.Area);
        foreach (var face in CaveArtwork.Mesh(cave).Triangles.Concat(CaveArtwork.GroundCover(cave)))
            foreach (var point in new[] { face.A, face.B, face.C })
                Assert.True(cave.Reservation.Contains((int)MathF.Floor(point.X), (int)MathF.Floor(point.Z)));
        foreach (var face in CaveArtwork.GroundCover(cave))
        {
            Assert.Equal(FootpathArtwork.SurfaceLift, face.A.Y);
            Assert.Equal(FootpathArtwork.SurfaceLift, face.B.Y);
            Assert.Equal(FootpathArtwork.SurfaceLift, face.C.Y);
            Assert.True(System.Numerics.Vector3.Cross(face.B - face.A, face.C - face.A).Y > 0);
        }
        var opacity = CaveArtwork.GroundCover(cave).SelectMany(face => new[] { face.A, face.B, face.C })
            .Select(point => CaveArtwork.GroundCoverOpacity(cave, point)).ToArray();
        Assert.Contains(0f, opacity);
        Assert.Contains(1f, opacity);
        Assert.True(CaveArtwork.Blocks(cave, cave.World(new(0, 20)), .3, 1));
        Assert.Throws<InvalidOperationException>(() => CaveArtwork.Mesh(old with { GeometryVersion = 3 }));
        Assert.Throws<InvalidOperationException>(() => (old with { GeometryVersion = 3 }).Reservation);
        Assert.Throws<InvalidOperationException>(() => CaveArtwork.Mesh(old with { GeometryVersion = -1 }));
        Assert.Throws<InvalidOperationException>(() => (old with { GeometryVersion = -1 }).Reservation);
    }

    [Theory]
    [InlineData(BaileyGateSide.Top)]
    [InlineData(BaileyGateSide.Right)]
    [InlineData(BaileyGateSide.Bottom)]
    [InlineData(BaileyGateSide.Left)]
    public void IrregularHillsideLeavesReservationCornersAsOrdinaryGround(BaileyGateSide facing)
    {
        var cave = new SettlementCave(new(40, 40), facing, 0) { GeometryVersion = 2 };
        var mesh = CaveArtwork.Mesh(cave);
        Assert.True(mesh.Min.Y < cave.GroundHeight);
        Assert.DoesNotContain(mesh.Triangles, face => face.A.Y == 0 && face.B.Y == 0 && face.C.Y == 0 &&
            System.Numerics.Vector3.Cross(face.B - face.A, face.C - face.A).Y < 0);
        foreach (var corner in new System.Numerics.Vector2[]
            { new(-21, 0), new(21, 0), new(-21, 23), new(21, 23) })
        {
            var point = cave.World(corner);
            Assert.Null(CaveArtwork.SegmentHit(cave, new(point.X, 30, point.Y), new(point.X, -.1f, point.Y)));
            Assert.False(CaveArtwork.Blocks(cave, point, .1, 1));
        }
    }

    private static CityGame Founded(int seed = 42)
    {
        var game = TestCity.Flat(seed, new GameConfig
        {
            MapWidth = 192, MapHeight = 160, StartingMoney = 100_000, PersistentEnemyCave = true,
        }, CityRules.Full);
        foreach (int i in game.Map.RoadCells.ToArray()) game.Map.SetRoad(i % game.Map.Width, i / game.Map.Width, false);
        game.Touch();
        var result = game.FoundSettlement(new(35, 40, 64, 64));
        Assert.True(result.Success, result.Message);
        return game;
    }

    [Fact]
    public void FoundingRevealsReachablePhysicalMouthBeforePopulationAndRejectsBuildings()
    {
        var game = Founded();
        var state = game.Settlement!;
        var cave = Assert.IsType<SettlementCave>(state.Cave);
        Assert.Equal(0, game.HighestPopulation);
        Assert.Equal(0, state.WaveNumber);
        Assert.Contains(game.Events, item => item.Message.Contains("discovered a cave"));
        Assert.False(CaveArtwork.Blocks(cave, cave.World(new(0, 1)), 1.48, 2.475f));
        Assert.True(CaveArtwork.Blocks(cave, cave.World(new(12, 1)), .465));
        Assert.False(state.CanWalk(cave.World(new(12, -3)), cave.World(new(12, 5))));
        Assert.True(state.CanWalk(cave.World(new(0, -3)), cave.World(new(0, 5))));
        System.Numerics.Vector3 Shot(float side, float depth)
        {
            var point = cave.World(new(side, depth));
            return new(point.X, cave.GroundHeight + 1, point.Y);
        }
        Assert.False(state.CaveBlocksShot(Shot(0, -3), Shot(0, 3)));
        Assert.True(state.CaveBlocksShot(Shot(12, -3), Shot(12, 3)));
        Assert.True(state.CaveBlocksShot(Shot(0, 0), Shot(0, 9)));
        for (int lane = 0; lane < 6; lane++)
        {
            var route = state.CaveRoute(game, cave.Lane(lane), 1.48);
            Assert.NotNull(route);
            Assert.InRange(route.Count, 1, 64);
        }
        var well = game.Map.Content.Buildings.Get("Town Well");
        Assert.Contains("cave", game.BuildingPlacementError(well, cave.Mouth.X, cave.Mouth.Y)!);
    }

    [Fact]
    public void GroupsKeepExactCountsAndPersistDeterministicallyAcrossSnapshotsAndBlockedExit()
    {
        var game = Founded();
        game.HighestPopulation = game.HighestMilestone = 100;
        var state = game.Settlement!;
        Assert.True(state.SpawnWave(game));
        Assert.Equal(6, state.Enemies.Count);
        Assert.Equal(18, state.QueuedEnemyCount);
        Assert.Equal(24, state.AssaultRoster.Count);
        Assert.Equal(16, state.AssaultRoster[^1].ReleaseSeconds);
        var cave = state.Cave!;
        var lane = cave.Lane(0);
        TestCity.Stamp(game, "Cottage", lane);
        state.Advance(game, 6);
        Assert.True(state.CaveExitBlocked);
        Assert.Equal(18, state.QueuedEnemyCount);
        var save = SaveGameStore.Serialize(game);
        var loaded = SaveGameStore.Deserialize(save);
        Assert.Equal(save, SaveGameStore.Serialize(loaded));
        state.NextWaveSeconds = loaded.Settlement!.NextWaveSeconds = 0;
        state.EnemyList.Clear();
        loaded.Settlement.EnemyList.Clear();
        state.Advance(game, .1);
        loaded.Settlement.Advance(loaded, .1);
        Assert.Equal(1, state.WaveNumber);
        Assert.Equal(SaveGameStore.Serialize(game), SaveGameStore.Serialize(loaded));
        var fork = state.ForkForPresentation(game);
        Assert.Equal(state.QueuedEnemyCount, fork.QueuedEnemyCount);
        Assert.NotSame(state.AssaultRoster, fork.AssaultRoster);
    }

    [Fact]
    public void InvalidQueuesFailAndForcedDebugCountRemainsInstant()
    {
        var game = Founded();
        game.HighestPopulation = game.HighestMilestone = 100;
        Assert.True(game.Settlement!.SpawnWave(game));
        var json = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        json["Settlement"]!["AssaultReleased"] = 121;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
        json = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        json["Settlement"]!["AssaultRoster"]![0] = null;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
        json = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        json["Settlement"]!["AssaultRoster"]![0]!["AppearanceSeed"] = 17;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
        json = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        json["Settlement"]!["Goblins"]![0] = null;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
        json = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        json["Settlement"]!["Cave"]!["GroundHeight"] = 10;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
        Assert.True(game.DebugStartSiegeWave(24).Success);
        Assert.Equal(24, game.Settlement.Enemies.Count);
        Assert.Equal(0, game.Settlement.QueuedEnemyCount);
        Assert.Empty(game.Settlement.AssaultRoster);
    }

    [Fact]
    public void MissingConfigFieldPreservesLegacyDefaultsAndFailedFoundingIsAtomic()
    {
        Assert.False(new GameConfig().PersistentEnemyCave);
        Assert.True(new GameConfig().WithSettlementDefaults().PersistentEnemyCave);
        Assert.False((new GameConfig { Scenario = CityScenario.SanFrancisco }).WithSettlementDefaults().PersistentEnemyCave);
        var game = TestCity.Flat(config: new GameConfig { MapWidth = 80, MapHeight = 80, PersistentEnemyCave = true });
        string before = SaveGameStore.Serialize(game);
        Assert.False(game.FoundSettlement(new(8, 8, 64, 64)).Success);
        Assert.Equal(before, SaveGameStore.Serialize(game));
    }

    [Theory]
    [InlineData(42)]
    [InlineData(1)]
    [InlineData(7)]
    public void FreshNormalFoundingKeepsHeroAndTwoFullSizeHomeProofsAtomic(int seed)
    {
        var game = CityGame.New((new GameConfig { Seed = seed }).WithSettlementDefaults());
        var features = game.Map.FeatureLayer.ToArray();
        ulong random = game.Rng.State;
        int money = game.Money;
        CellRect? site = null;
        for (int y = 8; y + 72 < game.Map.Height && site is null; y += 16)
            for (int x = 8; x + 72 < game.Map.Width; x += 16)
            {
                var area = new CellRect(x, y, 64, 64);
                if (game.SettlementPlacementError(area) is not null) continue;
                site = area;
                break;
            }
        Assert.NotNull(site);
        Assert.Equal(random, game.Rng.State);
        Assert.Equal(money, game.Money);
        Assert.Equal(features, game.Map.FeatureLayer);
        Assert.Null(game.Settlement);
        Assert.True(game.SettlementFoundingHomePlots(site.Value, BaileyGateSide.Right).Count >= 2);
        var result = game.FoundSettlement(site.Value);
        Assert.True(result.Success, result.Message);
        Assert.NotNull(game.Hero);
        Assert.NotNull(game.Settlement!.Cave);
        Assert.All(game.Map.Caves, cave => Assert.Equal(CaveArtwork.LatestGeometryVersion, cave.GeometryVersion));
        Assert.Equal(0, game.HighestPopulation);
    }

    [Theory]
    [InlineData("--load")]
    [InlineData("--debug-siege")]
    [InlineData("--standard-housing-smoke-test")]
    [InlineData("--quaternius-bow-trial")]
    [InlineData("--perspective-performance-test")]
    public void CaveDiagnosticIsIsolated(string incompatible)
    {
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--cave-smoke-test", incompatible]));
        var options = GodotOptions.Parse(["--cave-smoke-test"]);
        Assert.True(options.CaveSmokeTest && options.SmokeTest && options.Config.PersistentEnemyCave);
        Assert.False(GodotOptions.Parse(["--load"]).Config.PersistentEnemyCave);
    }

    [Theory]
    [InlineData(GameSpeed.Slow)]
    [InlineData(GameSpeed.Medium)]
    [InlineData(GameSpeed.Fast)]
    public void ReleaseUsesSimulationTimeAndPausedUpdatesDoNotRelease(GameSpeed speed)
    {
        var game = Founded();
        game.HighestPopulation = game.HighestMilestone = 100;
        Assert.True(game.Settlement!.SpawnWave(game));
        var state = game.Settlement;
        game.Paused = true;
        game.Update(10);
        Assert.Equal(18, state.QueuedEnemyCount);
        game.Paused = false;
        game.Speed = speed;
        double scale = game.Config.MediumSecondsPerWeek / game.Config.SecondsPerWeek(speed);
        double time = 0;
        while (state.QueuedEnemyCount > 0 && time * scale < 20)
        {
            game.Update(.05);
            time += .05;
            Assert.InRange(state.QueuedEnemyCount + state.Enemies.Count, 0, 120);
        }
        Assert.Equal(0, state.QueuedEnemyCount);
        Assert.InRange(time * scale, 16, 16.3);
    }

    [Fact]
    public void InitialBlockedCavePersistsAndRetriesWithoutAlternateSpawns()
    {
        var game = Founded();
        var state = game.Settlement!;
        var lane = state.Cave!.Lane(0);
        var block = TestCity.Stamp(game, "Cottage", lane);
        game.HighestPopulation = game.HighestMilestone = 100;
        Assert.False(state.SpawnWave(game));
        Assert.Equal(0, state.WaveNumber);
        Assert.Empty(state.Enemies);
        string save = SaveGameStore.Serialize(game);
        var restored = SaveGameStore.Deserialize(save);
        Assert.Equal(save, SaveGameStore.Serialize(restored));
        state.Advance(game, 19);
        Assert.Single(game.Events, item => item.Message.Contains("scouts report no other exit"));
        foreach (var p in block.Cells()) game.Map.ClearCell(p.X, p.Y);
        state.Advance(game, 1);
        Assert.Equal(1, state.WaveNumber);
        Assert.Equal(24, state.Enemies.Count + state.QueuedEnemyCount);
    }

    [Fact]
    public void PausedUndoRestoresMidQueueAndWorkerCopiesRemainIndependent()
    {
        var game = Founded();
        game.HighestPopulation = game.HighestMilestone = 250;
        var state = game.Settlement!;
        state.Advance(game, .1);
        Assert.True(state.OrcsIntroduced);
        Assert.NotNull(state.ActiveFirstAssaultSide);
        state.Advance(game, 6);
        var copy = game.CreateSimulationSnapshot();
        string before = SaveGameStore.Serialize(game);
        Assert.Equal(before, SaveGameStore.Serialize(copy));
        state.Advance(game, .5);
        copy.Settlement!.Advance(copy, .5);
        Assert.Equal(SaveGameStore.Serialize(game), SaveGameStore.Serialize(copy));
        game.Paused = true;
        var session = new GameSession(game, debugSiegeMode: true);
        var pending = state.QueuedEnemyCount;
        var roster = state.AssaultRoster.ToArray();
        Assert.True(session.DebugClearGoblins().Success);
        Assert.Equal(0, session.Game.Settlement!.QueuedEnemyCount);
        session.RequestUndo();
        session.SelectPrompt(0);
        Assert.Equal(pending, session.Game.Settlement!.QueuedEnemyCount);
        Assert.Equal(roster, session.Game.Settlement.AssaultRoster);
    }

    [Theory]
    [InlineData(42)]
    [InlineData(1)]
    [InlineData(7)]
    public void MatchedNaturalTerrainCombatRecordsDamageBreachAndRecovery(int seed)
    {
        var baseline = CityGame.New(new GameConfig { Seed = seed });
        SettlementDebugSetup.Apply(baseline, siege: true, gateSide: BaileyGateSide.Bottom);
        Assert.True(baseline.DebugRemoveGoblins().Success);
        string original = SaveGameStore.Serialize(baseline);
        foreach (var (population, wave) in new[] { (100, 1), (250, 3), (500, 5), (1_000, 7), (2_500, 24) })
        {
            var pair = new List<CityGame>();
            foreach (bool caveEnabled in new[] { false, true })
            {
                var json = JsonNode.Parse(original)!;
                json["Config"]!["PersistentEnemyCave"] = caveEnabled;
                var game = SaveGameStore.Deserialize(json.ToJsonString());
                var state = game.Settlement!;
                if (caveEnabled)
                {
                    var plan = SettlementState.PlanCave(game, state.Bounds, state.GateSide);
                    Assert.True(plan.HasValue, $"Seed {seed}: no physically valid cave fits the existing natural settlement.");
                    foreach (var cell in plan.Value.Clearing) game.Map.SetFeature(cell.X, cell.Y, null);
                    state.Cave = plan.Value.Cave;
                }
                game.HighestPopulation = game.HighestMilestone = population;
                state.WaveNumber = wave - 1;
                state.PlannedTrollWave = population >= 1_000 ? wave : 0;
                Assert.True(state.SpawnWave(game), $"seed={seed} pop={population} wave={wave} cave={caveEnabled} " +
                    string.Join("; ", game.Events.TakeLast(2).Select(item => item.Message)));
                pair.Add(game);
            }
            int expected = Math.Min(120, 20 + 4 * wave + 8 * (pair[0].Settlement!.Enemies[0].Tier - 1));
            Assert.Equal(expected, pair[0].Settlement!.Enemies.Count);
            Assert.Equal(expected, pair[1].Settlement!.Enemies.Count + pair[1].Settlement!.QueuedEnemyCount);
            Assert.Equal(pair[0].Settlement!.Enemies.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count()),
                pair[1].Settlement!.AssaultRoster.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count()));
            foreach (var game in pair)
            {
                var state = game.Settlement!;
                double elapsed = 0, damage = 0, peakDeficit = 0;
                double? firstContact = null;
                int defenders = state.Defenders.Count;
                double? releaseCompleted = state.Cave is null ? 0 : null;
                while (state.AssaultUnfinished && elapsed < 180)
                {
                    var health = state.Walls.Select(w => w.Health).ToArray();
                    state.NextWaveSeconds = 120; // Isolate this matched assault from the following wave.
                    state.Advance(game, .1);
                    elapsed += .1;
                    if (state.QueuedEnemyCount == 0) releaseCompleted ??= elapsed;
                    damage += state.Walls.Select((wall, index) => Math.Max(0, health[index] - wall.Health)).Sum();
                    peakDeficit = Math.Max(peakDeficit, state.Walls.Sum(w => w.MaxHealth - w.Health));
                    if (state.Enemies.Any(e => state.AttackableWall(e, checkCrowd: false) is not null))
                        firstContact ??= elapsed;
                    Assert.InRange(state.Enemies.Count + state.QueuedEnemyCount, 0, 120);
                }
                int breaches = game.Events.Count(item => item.Message.Contains("breached"));
                double deficit = state.Walls.Sum(w => w.MaxHealth - w.Health);
                state.NextWaveSeconds = 120;
                state.Advance(game, 20);
                output.WriteLine($"seed={seed} pop={population} wave={wave} count={expected} mode={(state.Cave is null ? "legacy" : "cave")} " +
                    $"duration={elapsed:F1}s unfinished={state.AssaultUnfinished} firstContact={firstContact:F1} release={releaseCompleted:F1}s " +
                    $"damage={damage:F1} peakDeficit={peakDeficit:F1} breaches={breaches} defenderLoss={Math.Max(0, defenders - state.Defenders.Count)} " +
                    $"endDeficit={deficit:F1} recovery20={state.Walls.Sum(w => w.MaxHealth - w.Health):F1}");
                Assert.NotNull(releaseCompleted);
                if (state.Cave is not null) Assert.InRange(releaseCompleted.Value, 10, 20);
                Assert.False(state.CaveExitBlocked, "An unchanged natural approach must not strand queued attackers. " +
                    $"released={state.AssaultReleased}/{state.AssaultRoster.Count} active=" +
                    string.Join("; ", state.Enemies.Select(e => $"{e.Id}:{e.Kind}@{e.X:F2},{e.Y:F2} radius={e.CollisionRadius:F3} route={e.RouteIndex}/{e.Route.Count} blocked={e.BlockedSeconds:F1}")) +
                    " next=" + string.Join("; ", state.AssaultRoster.Skip(state.AssaultReleased).Take(6).Select(e =>
                        $"{e.Id}:{e.Kind} lane={e.Lane} route={state.CaveRoute(game, state.Cave!.Lane(e.Lane), SiegeEnemies.Get(e.Kind).CollisionRadius(e.Tier))?.Count}")));
            }
        }
    }
}
