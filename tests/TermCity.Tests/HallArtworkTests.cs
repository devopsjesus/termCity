using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HallArtworkTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(5, 0)]
    [InlineData(5, 1)]
    [InlineData(5, 2)]
    [InlineData(5, 3)]
    public void FounderCanEnterWalkInsideAndExitButNotCrossWalls(float scale, int rotation)
    {
        var hall = HallArtwork.Layout(1.68f, .78f, scale);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, rotation * MathF.PI / 2);
        var parts = HallArtwork.Parts(hall);
        var world = new HeroCollisionWorld(new(new(-20, -10, -20), new(20, 40, 20)),
            boxes: parts.Select(part => new HeroCollisionBox(Vector3.Transform(part.Center * scale, turn),
                part.Size * scale, turn)));
        Vector3 At(float x, float z) => Vector3.Transform(new Vector3(x * scale,
            HallArtwork.Floor * scale + .001f, z * scale), turn);
        var outside = At(hall.Width / 2 + .5f, 0);
        var inside = At(0, 0);
        Assert.True(world.Contains(outside, WorldScale.HumanRadius, WorldScale.HumanHeight));
        var entered = world.Move(outside, inside - outside - Vector3.UnitY * .001f,
            WorldScale.HumanRadius, WorldScale.HumanHeight);
        Assert.InRange(Vector3.Distance(entered.Feet, inside), 0, .003f);
        Assert.True(entered.Grounded);
        Assert.True(world.Contains(entered.Feet, WorldScale.HumanRadius, WorldScale.HumanHeight));
        var across = world.Move(entered.Feet, Vector3.Transform(new Vector3(0, 0, 10), turn),
            WorldScale.HumanRadius, WorldScale.HumanHeight);
        Assert.True(Vector3.Distance(across.Feet, entered.Feet) < hall.Depth * scale / 2);
        var left = world.Move(entered.Feet, outside - entered.Feet, WorldScale.HumanRadius, WorldScale.HumanHeight);
        Assert.InRange(Vector3.Distance(left.Feet, outside), 0, .003f);
        var blocked = world.Move(At(hall.Width / 2 + .5f, hall.Depth * .4f),
            Vector3.Transform(new Vector3(-scale, 0, 0), turn),
            WorldScale.HumanRadius, WorldScale.HumanHeight);
        Assert.True(Vector3.Dot(blocked.Feet - At(hall.Width / 2, 0),
            Vector3.Transform(Vector3.UnitX, turn)) >= WorldScale.HumanRadius - .001f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void EnclosureBarkHasMeasurableSurfaceDepthAlongEachLog(int rotation)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, rotation * MathF.PI / 2);
        var parts = PalisadeArtwork.Parts(1.68f, .78f, 42, .4f, sideGates: true);
        var world = new HeroCollisionWorld(new(new(-20, -10, -20), new(20, 40, 20)),
            boxes: parts.Select(part => new HeroCollisionBox(Vector3.Transform(part.Center * 5, turn),
                part.Size * 5, turn)));
        var depths = new List<float>();
        for (int sample = 0; sample < 16; sample++)
        {
            var start = Vector3.Transform(new Vector3(0, .7f + sample * .18f, 4), turn);
            var end = Vector3.Transform(new Vector3(0, .7f + sample * .18f, 0), turn);
            Assert.True(world.SweepProjectile(start, end, .002f, out float fraction));
            depths.Add((1 - fraction) * 4);
        }
        Assert.True(depths.Max() - depths.Min() > .04f);
        Assert.True(depths.Select(depth => MathF.Round(depth, 3)).Distinct().Count() >= 4);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void GatewayHasNoLogsOrCrossBracesInsideItsClearOpening(float scale)
    {
        float width = HallArtwork.GateWidth(scale);
        var parts = PalisadeArtwork.Parts(1.68f, .78f, 42, width, sideGates: true);
        Assert.DoesNotContain(parts, part => Math.Abs(part.Center.X) + part.Size.X / 2 > .7f &&
            Math.Abs(part.Center.Z) - part.Size.Z / 2 < width / 2 - .0001f);
        Assert.Contains(parts, part => part.Center.Z < -.3f);
    }
}
