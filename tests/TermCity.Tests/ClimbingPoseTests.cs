using System.Numerics;
using TermCity.Core.Rendering;

namespace TermCity.Tests;

public class ClimbingPoseTests
{
    [Fact]
    public void AlternatingHandsHoldRealRungsAndRemainContinuousAcrossCycles()
    {
        ClimbingGrips? previous = null;
        for (int i = 0; i <= 800; i++)
        {
            float y = i / 1000f;
            var pose = ClimbingPose.Hands(new(0, y, .36f), Vector3.Zero, Vector3.UnitZ, .22f, .36f, 1);
            float leftRungs = pose.Left.Y / WallDamageLayout.LadderRungSpacing;
            float rightRungs = pose.Right.Y / WallDamageLayout.LadderRungSpacing;
            Assert.True(Math.Abs(leftRungs - MathF.Round(leftRungs)) < .001f ||
                Math.Abs(rightRungs - MathF.Round(rightRungs)) < .001f);
            if (previous is { } before)
            {
                Assert.True(Vector3.Distance(before.Left, pose.Left) < .004f);
                Assert.True(Vector3.Distance(before.Right, pose.Right) < .004f);
            }
            previous = pose;
        }
    }

    [Fact]
    public void SolvedArmsKeepBothBoneLengthsAndGripCenters()
    {
        var shoulder = new Vector3(.22f, 1.02f, .36f);
        for (int i = 0; i <= 100; i++)
        {
            var wrist = new Vector3(.22f, .8f + i / 250f, 0);
            var elbow = ClimbingPose.Elbow(shoulder, wrist, .31f, .31f, Vector3.UnitX);
            Assert.Equal(.31f, Vector3.Distance(shoulder, elbow), 4);
            Assert.Equal(.31f, Vector3.Distance(elbow, wrist), 4);
        }
    }

    [Fact]
    public void GoblinClimbingArmsReachTheirMidLadderRungsAtFixedLength()
    {
        const float size = .75f;
        var feet = new Vector3(0, 1, 0);
        var ladderTop = new Vector3(0, 2, 0);
        var grips = ClimbingPose.Hands(feet, Vector3.Zero, Vector3.UnitZ,
            .16f * size, WallDamageLayout.LadderClimberOffset, .9f * size);
        var body = feet + new Vector3(0, 0, -.12f);

        foreach (int side in new[] { -1, 1 })
        {
            var grip = side < 0 ? grips.Left : grips.Right;
            grip.Y = Math.Min(grip.Y, ladderTop.Y - WallDamageLayout.LadderRungSpacing);
            var wrist = Vector3.Lerp(new(side * .35f, .42f, -.08f), (grip - body) / size, 1);
            var shoulder = new Vector3(side * .35f, .9f, 0);
            var elbow = ClimbingPose.Elbow(shoulder, wrist, .3f, .3f, new(side, 0, .2f));

            Assert.Equal(.3f, Vector3.Distance(shoulder, elbow), 4);
            Assert.Equal(.3f, Vector3.Distance(elbow, wrist), 4);
        }
    }
}
