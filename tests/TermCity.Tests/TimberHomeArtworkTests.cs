using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.World;
using TermCity.GodotApp;

namespace TermCity.Tests;

public class TimberHomeArtworkTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(2, 2)]
    public void PlantersKeepTheEntranceClearAndLeaveTheUpperWindowReadable(int width, int depth)
    {
        var type = new GameContent().Buildings.Get("Timber Home");
        for (int seed = 0; seed < 24; seed++)
        {
            var anchor = new Pos(seed, seed + 3);
            var appearance = HouseAppearance.At(type, anchor.X, anchor.Y);
            foreach (var (block, index) in appearance.BlocksOnPlot(width, depth, type.Level).Select((b, i) => (b, i)))
            {
                var attachments = TimberHomeArtwork.Attachments(block, index == 0, TimberHomeArtwork.VariantAt(anchor)).ToArray();
                Assert.Equal(index == 0 ? 1 : 0, attachments.Count(a => a.Detail == TimberHomeDetail.Chimney));
                var panel = block.WallPanel(0);
                float windowHeight = Math.Min(.16f, panel.Height - .025f);
                float windowBottom = panel.Bottom + (panel.Height - windowHeight) * .55f;
                foreach (var planter in attachments.Where(a => a.Detail == TimberHomeDetail.Planter))
                {
                    var parts = TimberHomeArtwork.Parts(planter.Detail, planter.Variant);
                    Assert.True(planter.Position.Y + parts.Max(p => p.Center.Y + p.Size.Y / 2) <
                        windowBottom + windowHeight / 2);
                    if (index == 0 && planter.Rotation == 0)
                        Assert.True(Math.Abs(planter.Position.X) - .095f > BuildingDetailLayout.DoorWidth / 2);
                    if (planter.Rotation != 0)
                        Assert.InRange(Math.Abs(planter.Position.Z) + .095f, 0, block.Depth / 2);
                    else
                        Assert.InRange(Math.Abs(planter.Position.X) + .095f, 0, block.Width / 2);
                }
            }
        }
    }

    [Fact]
    public void VariantsReuseDistinctOriginalKitsWithRealChimneyOpenings()
    {
        var variants = Enumerable.Range(0, 64).Select(i => TimberHomeArtwork.VariantAt(new(i, i / 8))).ToHashSet();
        Assert.Equal(new[] { 0, 1, 2 }, variants.Order());
        var signatures = new HashSet<string>();
        foreach (int variant in variants)
        {
            var planter = TimberHomeArtwork.Parts(TimberHomeDetail.Planter, variant);
            Assert.Same(planter, TimberHomeArtwork.Parts(TimberHomeDetail.Planter, variant));
            Assert.Contains(planter, p => p.Color == HouseAppearance.GardenLeafColor);
            signatures.Add(string.Join(";", planter));
            var chimney = TimberHomeArtwork.Parts(TimberHomeDetail.Chimney, variant);
            var flue = Assert.Single(chimney, p => p.Color == ResidenceArtwork.WindowColor);
            Assert.True(flue.Center.Y + flue.Size.Y / 2 < chimney.Max(p => p.Center.Y + p.Size.Y / 2));
            Assert.DoesNotContain(chimney, p => p.Color == HouseAppearance.StoneColor &&
                Math.Abs(p.Center.X) < .001f && Math.Abs(p.Center.Z) < .001f &&
                p.Center.Y > flue.Center.Y + .01f);
            Assert.All(planter.Concat(chimney), p => Assert.True(
                p.Size.X > 0 && p.Size.Y > 0 && p.Size.Z > 0 && float.IsFinite(p.Center.LengthSquared())));
        }
        Assert.Equal(3, signatures.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => TimberHomeArtwork.Parts(TimberHomeDetail.Planter, 3));
    }

    [Fact]
    public void ChimneysIntersectTheirSupportingRoofRatherThanFloatAboveIt()
    {
        var appearance = HouseAppearance.At(new GameContent().Buildings.Get("Timber Home"), 20, 20);
        foreach (var block in appearance.BlocksOnPlot(1, 2, 1))
            for (int variant = 0; variant < 3; variant++)
            {
                var chimney = Assert.Single(TimberHomeArtwork.Attachments(block, true, variant),
                    a => a.Detail == TimberHomeDetail.Chimney);
                Assert.Contains(Enumerable.Range(0, block.RoofSteps).Select(block.RoofCourse), course =>
                    chimney.Position.Y < course.Center.Y + course.Size.Y / 2 &&
                    chimney.Position.Y + .065f > course.Center.Y + course.Size.Y / 2 &&
                    Math.Abs(chimney.Position.X - course.Center.X) < course.Size.X / 2 &&
                    Math.Abs(chimney.Position.Z - course.Center.Z) < course.Size.Z / 2);
            }
    }

    [Fact]
    public void ExplicitDetailComparisonsAreValidatedAndDiagnosticOnly()
    {
        Assert.Equal(TimberDetailMode.Mesh, GodotOptions.Parse([]).TimberDetails);
        Assert.Equal(TimberDetailMode.Mesh, GodotOptions.Parse(
            ["--building-mesh-smoke-test", "--timber-detail-mode", "Mesh"]).TimberDetails);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--timber-detail-mode", "Mesh"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(
            ["--building-mesh-smoke-test", "--timber-detail-mode", "invalid"]));
    }
}
