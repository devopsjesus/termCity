using System.Numerics;
using System.Diagnostics;
using TermCity.Core.Rendering;
using TermCity.Core.World;
using Xunit.Abstractions;

namespace TermCity.Tests;

public sealed class HeroCollisionTests(ITestOutputHelper output)
{
    private static readonly HeroCollisionBounds Bounds = new(new(-20, -10, -20), new(20, 40, 20));
    private const float Radius = WorldScale.HumanRadius;
    private const float Height = WorldScale.HumanHeight;

    [Fact]
    public void StandingClearanceRejectsInsideSolidAndLowCeilingButAcceptsContact()
    {
        var world = World(Box(new(0, -.5f, 0), new(10, 1, 10)),
            Box(new(3, 1, 0), new(1, 2, 1)), Box(new(-3, 1.1f, 0), new(2, .1f, 2)));
        Assert.True(world.Contains(Vector3.Zero, Radius, Height));
        Assert.False(world.Contains(new(3, 0, 0), Radius, Height));
        Assert.False(world.Contains(new(-3, 0, 0), Radius, Height));
    }

    [Fact]
    public void EmbeddedVolumeSeparatesFromAnOrientedWallWithoutChangingThePacket()
    {
        var wall = new HeroCollisionBox(new(0, 1, 0), new(.2f, 2, 6),
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4));
        var world = World(Box(new(0, -.5f, 0), new(10, 1, 10)), wall);
        Assert.False(world.Contains(Vector3.Zero, Radius, Height));
        Assert.True(world.TryResolvePenetration(Vector3.Zero, Radius, Height, out var clear));
        Assert.True(world.Contains(clear, Radius, Height));
        Assert.InRange(clear.Length(), .3f, .5f);
        Assert.Equal(0, clear.Y);
        Assert.False(world.Contains(Vector3.Zero, Radius, Height));
    }

    [Fact]
    public void EmbeddedFeetSeparateFromTriangleGroundRatherThanRemainingFrozen()
    {
        var world = new HeroCollisionWorld(Bounds, [
            new(new(-4, 0, -4), new(4, 0, -4), new(4, 0, 4)),
            new(new(-4, 0, -4), new(4, 0, 4), new(-4, 0, 4))]);
        var feet = new Vector3(0, -.01f, 0);
        Assert.False(world.Contains(feet, Radius, Height));
        Assert.True(world.TryResolvePenetration(feet, Radius, Height, out var clear));
        Assert.True(world.Contains(clear, Radius, Height));
        Assert.InRange(clear.Y, 0, .001f);
        Assert.True(world.Move(clear, new(1, -.01f, 0), Radius, Height).Grounded);
    }

    [Fact]
    public void HighSpeedSweepCannotTunnelThroughThinWallAndSlidesAlongIt()
    {
        var world = World(Box(new(0, -.5f, 0), new(30, 1, 30)),
            Box(new(2, 2, 0), new(.02f, 4, 20)));
        var moved = world.Move(Vector3.Zero, new(15, 0, 4), Radius, Height);
        Assert.InRange(moved.Feet.X, 1.70f, 1.711f);
        Assert.InRange(moved.Feet.Z, 3.99f, 4.001f);
        Assert.True(moved.Grounded);
        Assert.True(world.Contains(moved.Feet, Radius, Height));
    }

    [Fact]
    public void DiagonalOrientedWallUsesItsEmittedTransformNotWorldAabb()
    {
        var wall = new HeroCollisionBox(new(3, 2, 0), new(.1f, 4, 8),
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4));
        var world = World(wall);
        Assert.True(world.Contains(new(0, 0, -2), Radius, Height));
        var moved = world.Move(Vector3.Zero, new(8, 0, 0), Radius, Height);
        Assert.True(moved.Feet.Z > 1);
        Assert.True(world.Contains(moved.Feet, Radius, Height));
    }

    [Fact]
    public void LandingOnWallTopAndBridgeUndersideAreSweptVertically()
    {
        var world = World(Box(new(0, 2, 0), new(8, .2f, 8)));
        var landing = world.Move(new(0, 12, 0), new(0, -25, 0), Radius, Height);
        Assert.InRange(landing.Feet.Y, 2.099f, 2.101f);
        Assert.True(landing.Grounded, $"Landing: {landing}");
        var jump = world.Move(Vector3.Zero, new(0, 10, 0), Radius, Height);
        Assert.InRange(jump.Feet.Y, 1.9f - Height - .001f, 1.9f - Height + .001f);
        Assert.True(jump.HitCeiling);
        Assert.False(jump.Grounded);
    }

    [Fact]
    public void TiltedBridgeDeckRetainsActualSupportPlaneAndHeadClearance()
    {
        var deck = new HeroCollisionBox(new(0, 2, 0), new(8, .2f, 4),
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, .2f));
        var world = World(deck);
        Assert.True(world.TryGround(new(0, 8, 0), 8, out var surface, out var normal));
        Assert.InRange(surface.Y, 2.101f, 2.103f);
        Assert.InRange(normal.Y, .979f, .981f);
        var landing = world.Move(new(0, 8, 0), new(0, -8, 0), Radius, Height);
        Assert.True(landing.Grounded);
        Assert.True(world.Contains(landing.Feet, Radius, Height));
        Assert.True(world.TryGround(landing.Feet, 1, out var beneath, out _));
        Assert.True(landing.Feet.Y > beneath.Y);
        var jump = world.Move(Vector3.Zero, new(0, 8, 0), Radius, Height);
        Assert.True(jump.HitCeiling);
        Assert.True(world.Contains(jump.Feet, Radius, Height));
    }

    [Fact]
    public void ActualRoofSlopeSupportsLandingAndDoesNotInventFlatFootprint()
    {
        HeroCollisionTriangle[] roof = [
            new(new(-4, 2, -4), new(4, 2, -4), new(4, 4, 4)),
            new(new(-4, 2, -4), new(4, 4, 4), new(-4, 4, 4))];
        var world = new HeroCollisionWorld(Bounds, roof);
        Assert.True(world.TryGround(new(0, 8, 2), 8, out var point, out var normal));
        Assert.Equal(3.5f, point.Y, 4);
        Assert.InRange(normal.Y, .96f, .98f);
        var landing = world.Move(new(0, 8, 2), new(0, -8, 0), Radius, Height);
        Assert.True(landing.Grounded, $"Landing: {landing}");
        Assert.True(world.TryGround(landing.Feet, 1, out var underFeet, out _));
        Assert.True(landing.Feet.Y > underFeet.Y);
        Assert.False(world.TryGround(new(8, 8, 2), 8, out _, out _));
        Assert.True(world.Contains(landing.Feet, Radius, Height));
    }

    [Fact]
    public void SteepRoofSlidesAndDoesNotReportWalkableSupport()
    {
        var world = new HeroCollisionWorld(Bounds, [
            new(new(-4, 0, -4), new(4, 0, -4), new(4, 16, 4)),
            new(new(-4, 0, -4), new(4, 16, 4), new(-4, 16, 4))]);
        var landing = world.Move(new(0, 20, 0), new(0, -18, 0), Radius, Height);
        Assert.False(landing.Grounded);
        Assert.True(landing.Feet.Z < -1);
    }

    [Fact]
    public void GapAndRemovedSupportDoNotKeepHeroGrounded()
    {
        var world = World(Box(new(-3, -.5f, 0), new(4, 1, 8)),
            Box(new(3, -.5f, 0), new(4, 1, 8)));
        var moved = world.Move(new(-2, 0, 0), new(2, 0, 0), Radius, Height);
        Assert.False(moved.Grounded);
        Assert.False(world.TryGround(moved.Feet, 2, out _, out _));
        var edited = World();
        Assert.False(edited.Move(new(-2, 0, 0), Vector3.Zero, Radius, Height).Grounded);
    }

    [Fact]
    public void PreparedBoundsStopMovementAndUnreadyPacketsFailClosed()
    {
        var world = World();
        var moved = world.Move(Vector3.Zero, new(100, 0, 100), Radius, Height);
        Assert.InRange(moved.Feet.X, 19.71f, 19.721f);
        Assert.InRange(moved.Feet.Z, 19.71f, 19.721f);
        var unavailable = new HeroCollisionWorld(Bounds, ready: false);
        Assert.False(unavailable.Contains(Vector3.Zero, Radius, Height));
        Assert.Equal(Vector3.Zero, unavailable.Move(Vector3.Zero, Vector3.One, Radius, Height).Feet);
        Assert.True(unavailable.Obstructed(Vector3.Zero, Vector3.One));
    }

    [Fact]
    public void SmallRoadLipCanBeSteppedButOnlyWithSweptHeadClearance()
    {
        var floor = Box(new(0, -.5f, 0), new(20, 1, 20));
        var lip = Box(new(2, .06f, 0), new(2, .12f, 4));
        var world = World(floor, lip);
        var moved = world.Move(Vector3.Zero, new(1.5f, -.01f, 0), Radius, Height);
        Assert.InRange(moved.Feet.X, 1.49f, 1.51f);
        Assert.InRange(moved.Feet.Y, .119f, .121f);
        Assert.True(moved.Grounded);
        var low = World(floor, lip, Box(new(0, Height + .08f, 0), new(8, .04f, 8)));
        var blocked = low.Move(Vector3.Zero, new(1.5f, -.01f, 0), Radius, Height);
        Assert.InRange(blocked.Feet.X, .71f, .721f);
        Assert.True(low.Contains(blocked.Feet, Radius, Height));
    }

    [Fact]
    public void ImmutablePacketRetainsOffscreenGeometryAndOriginalVersion()
    {
        var boxes = new[] { Box(new(8, 2, 0), new(.03f, 4, 8)) };
        var triangles = new[] { new HeroCollisionTriangle(new(-4, 0, -4), new(4, 0, 4), new(4, 0, -4)) };
        var world = new HeroCollisionWorld(Bounds, triangles, boxes, version: 123);
        boxes[0] = Box(new(18, 2, 0), new(.03f, 4, 8));
        triangles[0] = default;
        Assert.Equal(123, world.Version);
        Assert.True(world.Obstructed(new(0, 1, 0), new(15, 1, 0)));
        Assert.True(world.TryGround(new(2, 2, 0), 3, out var ground, out _));
        Assert.Equal(0, ground.Y, 4);
        Assert.InRange(world.Move(Vector3.Zero, new(15, 0, 0), Radius, Height).Feet.X, 7.70f, 7.71f);
    }

    [Fact]
    public void ParallelQueriesSharePacketWithoutSharingDeduplicationState()
    {
        var world = World(Box(new(0, -.5f, 0), new(30, 1, 30)),
            Box(new(2, 2, 0), new(.02f, 4, 20)));
        var starts = Enumerable.Range(0, 8).Select(i => new Vector3(0, 0, i - 4)).ToArray();
        var displacement = new Vector3(8, -.01f, 1);
        var expected = starts.Select(p => world.Move(p, displacement, Radius, Height)).ToArray();
        Parallel.For(0, 512, new ParallelOptions { MaxDegreeOfParallelism = 8 }, iteration =>
        {
            int index = iteration % starts.Length;
            var feet = starts[index];
            Assert.True(world.Contains(feet, Radius, Height));
            Assert.Equal(expected[index], world.Move(feet, displacement, Radius, Height));
            Assert.True(world.Obstructed(feet + Vector3.UnitY, feet + new Vector3(8, 1, 0)));
            Assert.False(world.Obstructed(feet + Vector3.UnitY, feet + new Vector3(0, 1, 1)));
            Assert.True(world.TryGround(feet + Vector3.UnitY, 2, out var support, out var normal));
            Assert.Equal(feet, support);
            Assert.Equal(Vector3.UnitY, normal);
        });
    }

    [Fact]
    public void DenseOriginalHouseGeometryQueryProbe()
    {
        var boxes = new List<HeroCollisionBox>();
        for (int z = 4; z < 80; z += 8)
            for (int x = 4; x < 80; x += 8)
            {
                var appearance = HouseAppearance.At(x, z, 2);
                foreach (var block in appearance.BlocksOnPlot(4, 4, 2))
                    foreach (var part in appearance.Parts(block))
                        boxes.Add(Box(new Vector3(x, 0, z) + part.Center, part.Size));
            }
        var world = new HeroCollisionWorld(new(new(0, -10, 0), new(80, 100, 80)),
            [new(new(0, 0, 0), new(80, 0, 80), new(80, 0, 0)),
             new(new(0, 0, 0), new(0, 0, 80), new(80, 0, 80))], boxes);
        var feet = new Vector3(40, 0, 40);
        var displacement = new Vector3(.041f, -.0027f, 0);
        for (int i = 0; i < 30; i++) world.Move(feet, displacement, Radius, Height);
        const int iterations = 300;
        var timer = Stopwatch.StartNew();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++)
        {
            Assert.True(world.Contains(feet, Radius, Height));
            Assert.True(world.Move(feet, displacement, Radius, Height).Grounded);
            Assert.False(world.Obstructed(feet + Vector3.UnitY, feet + Vector3.UnitY + Vector3.UnitZ));
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        output.WriteLine($"Dense original-house probe: boxes={boxes.Count}, triangles={world.TriangleCount}, " +
            $"iterations={iterations}, queries-ms={timer.Elapsed.TotalMilliseconds / iterations:F4}, bytes={allocated / iterations}");
        output.WriteLine(world.ProfileQueries(feet, Radius, Height).ToString());
        var facade = new Vector3(40, 0, 44);
        while (world.Contains(facade + Vector3.UnitX * .05f, Radius, Height) && facade.X < 44)
            facade.X += .05f;
        output.WriteLine($"Facade at {facade}: {world.ProfileQueries(facade, Radius, Height)}");
    }

    [Fact]
    public void SharedStaticGeometryMatchesRebuiltMovementSupportAndImpacts()
    {
        HeroCollisionBox[] fixedBoxes =
        [
            Box(new(0, -.5f, 0), new(30, 1, 30)),
            new(new(2, 1, 0), new(.15f, 2, 8), Quaternion.CreateFromAxisAngle(Vector3.UnitY, .3f)),
        ];
        HeroCollisionBox[] changedBoxes =
        [
            Box(new(-2, .06f, 0), new(2, .12f, 2)),
            Box(new(0, 2.5f, 3), new(3, .15f, 2)),
        ];
        HeroCollisionTriangle[] roof =
        [
            new(new(-3, 3, 4), new(3, 3, 4), new(0, 4, 5)),
        ];
        var basis = new HeroCollisionWorld(Bounds, boxes: fixedBoxes);
        var shared = new HeroCollisionWorld(Bounds, roof, changedBoxes, staticGeometry: basis);
        var rebuilt = new HeroCollisionWorld(Bounds, roof, fixedBoxes.Concat(changedBoxes));
        for (int z = -6; z <= 6; z++)
            for (int x = -6; x <= 6; x++)
            {
                var feet = new Vector3(x * .75f, 0, z * .75f);
                Assert.Equal(rebuilt.Contains(feet, Radius, Height), shared.Contains(feet, Radius, Height));
                Assert.Equal(rebuilt.Move(feet, new(.7f, -.01f, .3f), Radius, Height),
                    shared.Move(feet, new(.7f, -.01f, .3f), Radius, Height));
                Assert.Equal(rebuilt.Obstructed(feet + Vector3.UnitY, feet + new Vector3(4, 1, 2)),
                    shared.Obstructed(feet + Vector3.UnitY, feet + new Vector3(4, 1, 2)));
                Assert.Equal(rebuilt.TryGround(feet + new Vector3(0, 5, 0), 6, out var a, out var an),
                    shared.TryGround(feet + new Vector3(0, 5, 0), 6, out var b, out var bn));
                Assert.Equal(a, b); Assert.Equal(an, bn);
                Assert.Equal(rebuilt.TryResolvePenetration(feet, Radius, Height, out var ar),
                    shared.TryResolvePenetration(feet, Radius, Height, out var br));
                Assert.Equal(ar, br);
                Assert.Equal(rebuilt.SweepProjectile(feet + Vector3.UnitY, feet + new Vector3(6, 1, 1), .02f, out float af),
                    shared.SweepProjectile(feet + Vector3.UnitY, feet + new Vector3(6, 1, 1), .02f, out float bf));
                Assert.Equal(af, bf);
            }
    }

    [Fact]
    public void SharedPacketUpdatesDoNotChangePreviouslyPublishedCollision()
    {
        var basis = World(Box(new(0, -.5f, 0), new(30, 1, 30)));
        var empty = new HeroCollisionWorld(Bounds, staticGeometry: basis);
        var added = new HeroCollisionWorld(Bounds, boxes: [Box(new(0, 1, 0), new(1, 2, 1))], staticGeometry: basis);
        Parallel.For(0, 128, i =>
        {
            Assert.True(empty.Contains(Vector3.Zero, Radius, Height));
            Assert.False(added.Contains(Vector3.Zero, Radius, Height));
            Assert.True(basis.Contains(Vector3.Zero, Radius, Height));
        });
        Assert.Throws<ArgumentException>(() => new HeroCollisionWorld(new(new(-2, -2, -2), new(2, 2, 2)),
            staticGeometry: basis));
    }

    [Fact]
    public void IndependentlyIndexedBuildingsComposeWithoutChangingMovementOrPublishedPackets()
    {
        var floor = Box(new(0, -.5f, 0), new(30, 1, 30));
        var wall = new HeroCollisionBox(new(2, 1, 0), new(.15f, 2, 8),
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, .3f));
        var roof = new HeroCollisionTriangle(new(-3, 3, 4), new(3, 3, 4), new(0, 4, 5));
        var ground = World(floor);
        var building = World(wall);
        var covering = new HeroCollisionWorld(Bounds, [roof]);
        var original = HeroCollisionWorld.Combine([ground, building, covering]);
        var removed = HeroCollisionWorld.Combine([ground, covering]);
        var rebuilt = new HeroCollisionWorld(Bounds, [roof], [floor, wall]);
        for (int z = -6; z <= 6; z++)
            for (int x = -6; x <= 6; x++)
            {
                var feet = new Vector3(x * .75f, 0, z * .75f);
                Assert.Equal(rebuilt.Contains(feet, Radius, Height), original.Contains(feet, Radius, Height));
                Assert.Equal(rebuilt.Move(feet, new(.7f, -.01f, .3f), Radius, Height),
                    original.Move(feet, new(.7f, -.01f, .3f), Radius, Height));
                Assert.Equal(rebuilt.TryGround(feet + new Vector3(0, 5, 0), 6, out var a, out var an),
                    original.TryGround(feet + new Vector3(0, 5, 0), 6, out var b, out var bn));
                Assert.Equal(a, b); Assert.Equal(an, bn);
                Assert.Equal(rebuilt.TryResolvePenetration(feet, Radius, Height, out var ar),
                    original.TryResolvePenetration(feet, Radius, Height, out var br));
                Assert.Equal(ar, br);
                Assert.Equal(rebuilt.SweepProjectile(feet + Vector3.UnitY, feet + new Vector3(6, 1, 1), .02f, out float af),
                    original.SweepProjectile(feet + Vector3.UnitY, feet + new Vector3(6, 1, 1), .02f, out float bf));
                Assert.Equal(af, bf);
            }
        Parallel.For(0, 128, _ =>
        {
            Assert.False(original.Contains(new(2, 0, 0), Radius, Height));
            Assert.True(removed.Contains(new(2, 0, 0), Radius, Height));
        });
        Assert.False(HeroCollisionWorld.Combine([ground, new(Bounds, ready: false)]).Ready);
        Assert.Throws<ArgumentException>(() => HeroCollisionWorld.Combine([]));
        Assert.Throws<ArgumentException>(() => HeroCollisionWorld.Combine(
            [ground, new(new(new(-2, -2, -2), new(2, 2, 2)))]));
    }

    [Fact]
    public void RetainedGroundTrianglesPreserveBoxFirstQueriesAndOldWallBridgePackets()
    {
        HeroCollisionTriangle[] groundTriangles = [
            new(new(-8, -.4f, -8), new(8, -.4f, -8), new(8, .4f, 8)),
            new(new(-8, -.4f, -8), new(8, .4f, 8), new(-8, .4f, 8))];
        HeroCollisionTriangle[] featureTriangles = [
            new(new(-2, 3, 4), new(2, 3, 4), new(0, 4, 5))];
        var floor = Box(new(0, -.5f, 0), new(16, 1, 16));
        var wall = new HeroCollisionBox(new(2, 1, 0), new(.15f, 2, 8),
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, .3f));
        var bridge = new HeroCollisionBox(new(-3, 2, 0), new(2, .2f, 6),
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, .2f));
        var ground = new HeroCollisionWorld(Bounds, groundTriangles);
        var features = new HeroCollisionWorld(Bounds, featureTriangles);
        var original = HeroCollisionWorld.Combine([World(floor, wall, bridge), ground, features]);
        var removed = HeroCollisionWorld.Combine([World(floor), ground, features]);
        var rebuilt = new HeroCollisionWorld(Bounds, groundTriangles.Concat(featureTriangles), [floor, wall, bridge]);
        for (int z = -4; z <= 4; z++)
            for (int x = -4; x <= 4; x++)
            {
                var feet = new Vector3(x, 0, z);
                Assert.Equal(rebuilt.Contains(feet, Radius, Height), original.Contains(feet, Radius, Height));
                Assert.Equal(rebuilt.Move(feet, new(.7f, -.01f, .3f), Radius, Height),
                    original.Move(feet, new(.7f, -.01f, .3f), Radius, Height));
                Assert.Equal(rebuilt.TryGround(feet + new Vector3(0, 5, 0), 6, out var a, out var an),
                    original.TryGround(feet + new Vector3(0, 5, 0), 6, out var b, out var bn));
                Assert.Equal(a, b); Assert.Equal(an, bn);
                Assert.Equal(rebuilt.TryResolvePenetration(feet, Radius, Height, out var ar),
                    original.TryResolvePenetration(feet, Radius, Height, out var br));
                Assert.Equal(ar, br);
                Assert.Equal(rebuilt.Obstructed(feet + Vector3.UnitY, feet + new Vector3(4, 1, 2)),
                    original.Obstructed(feet + Vector3.UnitY, feet + new Vector3(4, 1, 2)));
                Assert.Equal(rebuilt.SweepProjectile(feet + Vector3.UnitY, feet + new Vector3(6, 1, 1), .02f, out var af),
                    original.SweepProjectile(feet + Vector3.UnitY, feet + new Vector3(6, 1, 1), .02f, out var bf));
                Assert.Equal(af, bf);
            }
        Parallel.For(0, 64, iteration =>
        {
            Assert.False(original.Contains(new(2, .05f, 0), Radius, Height));
            Assert.True(removed.Contains(new(2, .05f, 0), Radius, Height));
            Assert.True(original.TryGround(new(-3, 5, 0), 6, out var before, out _));
            Assert.True(removed.TryGround(new(-3, 5, 0), 6, out var after, out _));
            Assert.True(before.Y > 2);
            Assert.InRange(after.Y, -.01f, .01f);
        });
    }

    [Fact]
    public void BoundedComponentsShareCompleteHouseAcrossWindowsWithoutExpandingQueryCoverage()
    {
        var left = new HeroCollisionBounds(new(-8, -5, -8), new(1, 15, 8));
        var right = new HeroCollisionBounds(new(-1, -5, -8), new(8, 15, 8));
        var houseBounds = new HeroCollisionBounds(new(-3, -.5f, -3), new(3, 5, 3));
        HeroCollisionBox[] houseBoxes = [
            Box(new(0, -.2f, 0), new(6, .4f, 6)),
            Box(new(2, 1, 0), new(.15f, 2, 5)),
            Box(new(0, 1, -2), new(1, 2, .15f))];
        HeroCollisionTriangle[] roof = [
            new(new(-3, 3, -3), new(3, 3, -3), new(3, 5, 3)),
            new(new(-3, 3, -3), new(3, 5, 3), new(-3, 5, 3))];
        var house = new HeroCollisionWorld(houseBounds, roof, houseBoxes);
        foreach (var window in new[] { left, right })
        {
            var floor = Box(new(0, -.7f, 0), new(20, 1, 20));
            var shared = HeroCollisionWorld.Combine(window, [new(window, boxes: [floor]), house]);
            var rebuilt = new HeroCollisionWorld(window, roof, new[] { floor }.Concat(houseBoxes));
            Assert.Equal(window, shared.Bounds);
            Assert.Equal(rebuilt.TriangleCount, shared.TriangleCount);
            for (int z = -4; z <= 4; z++)
                for (int x = (int)window.Min.X + 1; x < window.Max.X; x++)
                {
                    var feet = new Vector3(x, .05f, z);
                    Assert.Equal(rebuilt.Contains(feet, Radius, Height), shared.Contains(feet, Radius, Height));
                    Assert.Equal(rebuilt.Move(feet, new(.7f, -.01f, .3f), Radius, Height),
                        shared.Move(feet, new(.7f, -.01f, .3f), Radius, Height));
                    Assert.Equal(rebuilt.TryGround(feet + Vector3.UnitY * 6, 8, out var a, out var an),
                        shared.TryGround(feet + Vector3.UnitY * 6, 8, out var b, out var bn));
                    Assert.Equal(a, b); Assert.Equal(an, bn);
                    Assert.Equal(rebuilt.TryResolvePenetration(feet, Radius, Height, out var ar),
                        shared.TryResolvePenetration(feet, Radius, Height, out var br));
                    Assert.Equal(ar, br);
                    Assert.Equal(rebuilt.Obstructed(feet + Vector3.UnitY, feet + new Vector3(.5f, 1, 1)),
                        shared.Obstructed(feet + Vector3.UnitY, feet + new Vector3(.5f, 1, 1)));
                    Assert.Equal(rebuilt.SweepProjectile(feet + Vector3.UnitY, feet + new Vector3(.5f, 1, 1), .02f, out var af),
                        shared.SweepProjectile(feet + Vector3.UnitY, feet + new Vector3(.5f, 1, 1), .02f, out var bf));
                    Assert.Equal(af, bf);
                }
            var outside = new Vector3(window.Max.X + .5f, 0, 0);
            Assert.Equal(rebuilt.Contains(outside, Radius, Height), shared.Contains(outside, Radius, Height));
            Assert.Equal(rebuilt.TryGround(outside, 8, out var ao, out var aon),
                shared.TryGround(outside, 8, out var bo, out var bon));
            Assert.Equal(ao, bo); Assert.Equal(aon, bon);
            Assert.Equal(rebuilt.Obstructed(Vector3.UnitY, outside), shared.Obstructed(Vector3.UnitY, outside));
            Assert.Equal(rebuilt.SweepProjectile(Vector3.UnitY, outside, .02f, out var afo),
                shared.SweepProjectile(Vector3.UnitY, outside, .02f, out var bfo));
            Assert.Equal(afo, bfo);
        }
        var old = HeroCollisionWorld.Combine(left, [house]);
        var changed = new HeroCollisionWorld(houseBounds, roof, houseBoxes.Take(2));
        var current = HeroCollisionWorld.Combine(right, [changed]);
        Parallel.For(0, 64, iteration =>
        {
            Assert.False(old.Contains(new(0, .05f, -2), Radius, Height));
            Assert.True(current.Contains(new(0, .05f, -2), Radius, Height));
        });
        Assert.False(HeroCollisionWorld.Combine(right, [house, new(left, ready: false)]).Ready);
        Assert.Throws<ArgumentException>(() => HeroCollisionWorld.Combine(right, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeroCollisionWorld.Combine(new(Vector3.Zero, Vector3.Zero), [house]));
        Assert.Throws<ArgumentException>(() => HeroCollisionWorld.Combine([new(left), house]));
    }

    private static HeroCollisionWorld World(params HeroCollisionBox[] boxes) => new(Bounds, boxes: boxes);
    private static HeroCollisionBox Box(Vector3 center, Vector3 size) => new(center, size, Quaternion.Identity);
}
