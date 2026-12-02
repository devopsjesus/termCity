using TermCity.Core.Rendering;

namespace TermCity.Tests;

public class OverviewTreeTests
{
    [Fact]
    public void OverviewTreesKeepAuthoredShapePaletteAndHeightWithFewerParts()
    {
        foreach (var shape in Enum.GetValues<TreeShape>())
        {
            var appearance = new TreeAppearance(shape, 1, 1, 0);
            var detailed = appearance.Parts();
            var overview = appearance.Parts(overview: true);
            Assert.True(overview.Count < detailed.Count);
            Assert.Equal(detailed[0], overview[0]);
            Assert.Equal(detailed.Max(part => part.Center.Y + part.Size.Y / 2),
                overview.Max(part => part.Center.Y + part.Size.Y / 2), 5);
            Assert.All(overview, part =>
            {
                Assert.True(part.Size.X > 0 && part.Size.Y > 0 && part.Size.Z > 0);
                Assert.True(float.IsFinite(part.Center.X) && float.IsFinite(part.Center.Y) && float.IsFinite(part.Center.Z));
                Assert.True(part.Color == TreeAppearance.TrunkColor || TreeAppearance.IsFoliageColor(part.Color));
            });
            Assert.Equal(detailed, appearance.Parts());
        }
    }

    [Theory]
    [InlineData(TreeShape.Spruce)]
    [InlineData(TreeShape.Fir)]
    [InlineData(TreeShape.OpenPine)]
    public void AmbientConiferLodRetainsCrownHeightAndSpread(TreeShape shape)
    {
        var detailed = NaturalMeshArtwork.Tree(shape, foliage: true).Vertices;
        var overview = NaturalMeshArtwork.Tree(shape, foliage: true, overview: true).Vertices;
        Assert.Equal(detailed.Max(vertex => vertex.Position.Y), overview.Max(vertex => vertex.Position.Y), 5);
        Assert.Equal(detailed.Min(vertex => vertex.Position.Y), overview.Min(vertex => vertex.Position.Y), 5);
        float detailedWidth = detailed.Max(vertex => vertex.Position.X) - detailed.Min(vertex => vertex.Position.X);
        float overviewWidth = overview.Max(vertex => vertex.Position.X) - overview.Min(vertex => vertex.Position.X);
        Assert.InRange(overviewWidth / detailedWidth, .85f, 1.15f);
    }
}
