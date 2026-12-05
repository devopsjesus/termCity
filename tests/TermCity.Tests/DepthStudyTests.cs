using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.World;
using TermCity.GodotApp;

namespace TermCity.Tests;

public class DepthStudyTests
{
    [Fact]
    public void ComparisonIsOptInAndIsolated()
    {
        Assert.False(GodotOptions.Parse([]).DepthComparison);
        if (!CityGame.DebugToolsAvailable) return;
        var options = GodotOptions.Parse(["--depth-comparison", "--capture", "/tmp/study.png"]);
        Assert.True(options.DepthComparison);
        Assert.False(options.SmokeTest);
        Assert.False(options.DepthComparisonSmokeTest);
        Assert.True(GodotOptions.Parse(["--depth-comparison-smoke-test"]).DepthComparisonSmokeTest);
        Assert.True(GodotOptions.Parse(["--perspective-performance-test", "--depth-performance-comparison"]).DepthPerformanceComparison);
        Assert.True(GodotOptions.Parse(["--perspective-performance-test", "--depth-performance-baseline"]).DepthPerformanceBaseline);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--depth-performance-comparison"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--depth-performance-baseline"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse([
            "--perspective-performance-test", "--depth-performance-baseline", "--depth-performance-comparison"]));
        foreach (string conflict in new[] { "--load", "--smoke-test", "--debug-settlement", "--dump-map" })
            Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--depth-comparison", conflict]));
    }

    [Fact]
    public void NormalRenderingUsesCombinedLightingAndRelief()
    {
        Assert.Equal(DepthTreatment.Combined, DepthStudyArtwork.DefaultTreatment);
        Assert.True(DepthStudyArtwork.UsesLighting(DepthStudyArtwork.DefaultTreatment));
        Assert.True(DepthStudyArtwork.UsesRelief(DepthStudyArtwork.DefaultTreatment));
        Assert.False(GodotOptions.Parse([]).DepthPerformanceBaseline);
    }

    [Fact]
    public void OriginalWoodTowersDoNotReceiveStoneButtresses()
    {
        var wall = new WallComponent
        {
            Id = 1, Cell = new(10, 10), IsTower = true, Health = 100, MaxHealth = 100,
        };
        Assert.Null(wall.BuiltMaterial);
        Assert.Equal(WallMaterial.Wood, wall.Material);
        Assert.Equal(WallDamageLayout.Fragments(wall).Count, DepthStudyArtwork.WallFragments(wall, true).Count());
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, false, true)]
    [InlineData(3, true, true)]
    public void TreatmentsSeparateLightingFromRelief(int treatment, bool lighting, bool relief)
    {
        Assert.Equal(lighting, DepthStudyArtwork.UsesLighting((DepthTreatment)treatment));
        Assert.Equal(relief, DepthStudyArtwork.UsesRelief((DepthTreatment)treatment));
    }

    [Fact]
    public void ReliefIsDeterministicAndKeepsRealOpeningsAndBlockRoofs()
    {
        var appearance = HouseAppearance.At(24, 24, 1);
        var block = appearance.BlocksOnPlot(1, 1, 1)[0];
        var parts = DepthStudyArtwork.HouseParts(appearance, block, true);
        Assert.Equal(parts, DepthStudyArtwork.HouseParts(appearance, block, true));
        Assert.All(parts, part => Assert.True(part.Size.X > 0 && part.Size.Y > 0 && part.Size.Z > 0));
        Assert.Contains(parts, part => part.Roof);
        Assert.Contains(parts, part => part.Color == 0x514637);
        var panes = parts.Where(part => part.Color is 0x35494b or 0x514637).ToArray();
        Assert.NotEmpty(panes);
        foreach (var pane in panes)
            Assert.DoesNotContain(parts, part => part.Color == appearance.PlasterColor &&
                Overlap(pane, part));
    }

    [Fact]
    public void WallReliefPreservesGateOpeningAndBaselineFragments()
    {
        var wall = WallDamageLayout.Preview(new(0, 0), new(6, 0), WallMaterial.Stone);
        Assert.Equal(WallDamageLayout.Fragments(wall), DepthStudyArtwork.WallFragments(wall, false));
        Assert.True(DepthStudyArtwork.WallFragments(wall, true).Count() > WallDamageLayout.Fragments(wall).Count);
        var gate = WallDamageLayout.Preview(new(0, 0), new(3, 0), WallMaterial.Stone, true);
        Assert.Equal(WallDamageLayout.Fragments(gate), DepthStudyArtwork.WallFragments(gate, true));
        wall.Health /= 2;
        Assert.Equal(WallDamageLayout.Fragments(wall).Count, DepthStudyArtwork.WallFragments(wall, true).Count());
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    public void LargerReliefModelsKeepUsableOpeningsAndExactRoofCourseBounds(int level, int plotSize)
    {
        for (int seed = 0; seed < 6; seed++)
        {
            var appearance = HouseAppearance.At(seed, seed + 7, level);
            foreach (var block in appearance.BlocksOnPlot(plotSize, plotSize, level))
            {
                var parts = DepthStudyArtwork.HouseParts(appearance, block, true);
                Assert.All(parts, part => Assert.True(part.Size.X > 0 && part.Size.Y > 0 && part.Size.Z > 0));
                foreach (var pane in parts.Where(part => part.Color is 0x35494b or 0x514637))
                    Assert.DoesNotContain(parts, part => part.Color == appearance.PlasterColor && Overlap(pane, part));
                for (int step = 0; step < block.RoofSteps; step++)
                {
                    var course = block.RoofCourse(step);
                    var roof = parts.Where(part => part.Roof && Math.Abs(part.Center.Y - course.Center.Y) < .00001f).ToArray();
                    Assert.NotEmpty(roof);
                    float width = roof.Max(part => part.Center.X + part.Size.X / 2) -
                        roof.Min(part => part.Center.X - part.Size.X / 2);
                    float depth = roof.Max(part => part.Center.Z + part.Size.Z / 2) -
                        roof.Min(part => part.Center.Z - part.Size.Z / 2);
                    Assert.Equal(course.Size.X * DepthStudyArtwork.RoofReliefScale, width, precision: 4);
                    Assert.Equal(course.Size.Z * DepthStudyArtwork.RoofReliefScale, depth, precision: 4);
                }
            }
        }
    }

    [Theory]
    [InlineData(HouseStyle.ThatchCottage, false)]
    [InlineData(HouseStyle.TimberGable, true)]
    [InlineData(HouseStyle.StoneCroft, false)]
    [InlineData(HouseStyle.Shanty, true)]
    public void ModularRoofExactlyPartitionsCollisionCoursesWithoutPixelPerBoxGeometry(HouseStyle style, bool crosswise)
    {
        var appearance = HouseAppearance.At(4, 8, 2) with { Style = style };
        var block = new HouseBlock(0, 0, 2.8f, 1.8f, .96f, .32f, 2, crosswise);
        var parts = DepthStudyArtwork.HouseParts(appearance, block, true);
        var roof = parts.Where(part => part.Roof).ToArray();
        Assert.True(roof.Length < appearance.Parts(block).Count(part => part.Roof) / 4);
        for (int step = 0; step < block.RoofSteps; step++)
        {
            var course = block.RoofCourse(step);
            var size = course.Size * new Vector3(DepthStudyArtwork.RoofReliefScale, 1,
                DepthStudyArtwork.RoofReliefScale);
            var slabs = roof.Where(part => Math.Abs(part.Center.Y - course.Center.Y) < course.Size.Y / 2).ToArray();
            Assert.NotEmpty(slabs);
            Assert.Equal(size.X * size.Y * size.Z,
                slabs.Sum(part => part.Size.X * part.Size.Y * part.Size.Z), 5);
            foreach (var slab in slabs)
            {
                var extent = Vector3.Abs(slab.Center - course.Center) + slab.Size / 2;
                Assert.True(extent.X <= size.X / 2 + .00001f);
                Assert.True(extent.Y <= size.Y / 2 + .00001f);
                Assert.True(extent.Z <= size.Z / 2 + .00001f);
            }
            for (int a = 0; a < slabs.Length; a++)
                for (int b = a + 1; b < slabs.Length; b++)
                    Assert.False(Overlap(slabs[a], slabs[b]));
        }
    }

    [Fact]
    public void KitHasRecessedGlazingProjectingShuttersAndSeparateConstructionModules()
    {
        var appearance = HouseAppearance.At(4, 8, 2) with { Style = HouseStyle.TimberGable };
        var block = new HouseBlock(0, 0, 1.4f, 1.2f, .96f, .32f, 2, false);
        var modules = ResidenceArtwork.Modules(appearance, block, true);
        Assert.Equal(DepthStudyArtwork.HouseParts(appearance, block, true), modules.Select(module => module.Part));
        var walls = modules.Where(module => module.Kind == ResidenceModuleKind.Wall).Select(module => module.Part);
        foreach (var opening in modules.Where(module => module.Part.Color is
            ResidenceArtwork.WindowColor or ResidenceArtwork.DoorColor && module.Part.Size.Y > .1f))
            Assert.DoesNotContain(walls, wall => Overlap(opening.Part, wall));
        Assert.Contains(modules, module => module.Kind == ResidenceModuleKind.Finish &&
            module.Part.Color == ResidenceArtwork.DoorColor &&
            module.Part.Center.Z > block.Depth / 2);
        Assert.Contains(modules, module => module.Kind == ResidenceModuleKind.Frame &&
            module.Part.Center.Y + module.Part.Size.Y / 2 == block.Height);
        Assert.DoesNotContain(modules.Where(module => module.Kind == ResidenceModuleKind.Frame),
            module => module.Part.Size.X > block.Width / 2 && module.Part.Size.Z > block.Depth / 2);
        Assert.All(modules, module => Assert.Equal(module.Kind == ResidenceModuleKind.Roof, module.Part.Roof));
    }

    [Fact]
    public void StoneAndBoardedKitsUseTheirOwnInfillAndServiceFacadesStayOnTheExistingKit()
    {
        var appearance = HouseAppearance.At(4, 8, 2);
        var block = new HouseBlock(0, 0, 1.4f, 1.2f, .96f, .32f, 2, false);
        foreach (var style in new[] { HouseStyle.StoneCroft, HouseStyle.Shanty })
        {
            var look = appearance with { Style = style,
                WallColor = style == HouseStyle.StoneCroft ? HouseAppearance.StoneColor : HouseAppearance.TimberColor };
            var modules = ResidenceArtwork.Modules(look, block, true);
            Assert.All(modules.Where(module => module.Kind == ResidenceModuleKind.Wall),
                module => Assert.Contains(module.Part.Color, new[] { look.WallColor, HouseAppearance.SillColor }));
            var facade = DepthStudyArtwork.HouseParts(look, block, true, includeRoof: false);
            Assert.DoesNotContain(facade, part => part.Roof);
            Assert.Single(facade, part => part.Color == ResidenceArtwork.DoorColor);
            Assert.Contains(facade, part => part.Color == HouseAppearance.FrameColor);
        }
    }

    [Fact]
    public void RenderedInfillAndRoofCoveringResolveToSharedCoarseMaterials()
    {
        for (int seed = 0; seed < 32; seed++)
        {
            var look = HouseAppearance.At(seed, seed + 7, 1);
            var block = look.BlocksOnPlot(1, 1, 1)[0];
            var parts = DepthStudyArtwork.HouseParts(look, block, true);
            foreach (int color in new[] {
                look.Style == HouseStyle.StoneCroft ? HouseAppearance.StoneColor : look.PlasterColor,
                look.RoofBlockColor })
            {
                Assert.Contains(parts, part => part.Color == color);
                Assert.True(HouseAppearance.IsTexturedColor(color));
                var texture = HouseAppearance.MaterialTexture(color);
                Assert.True(Enumerable.Range(0, texture.Length / 4)
                    .Select(index => (texture[index * 4], texture[index * 4 + 1], texture[index * 4 + 2]))
                    .Distinct().Count() >= 3);
            }
        }
    }

    [Fact]
    public void EveryResidenceKitFitsLegacyWingsAndKeepsItsEntrancesClear()
    {
        foreach (var type in new GameContent().Buildings.Where(type => type.Zone == ZoneType.Residential))
            foreach (var plot in new[] { (1, 1), (2, 2), (2, 4) })
            {
                var look = HouseAppearance.At(type, 4, 8);
                var blocks = look.BlocksOnPlot(plot.Item1, plot.Item2, type.Level);
                for (int index = 0; index < blocks.Count; index++)
                {
                    var modules = ResidenceArtwork.Modules(look, blocks[index], index == 0);
                    Assert.All(modules, module =>
                    {
                        Assert.True(module.Part.Size.X > 0 && module.Part.Size.Y > 0 && module.Part.Size.Z > 0);
                        Assert.True(float.IsFinite(module.Part.Center.X + module.Part.Center.Y + module.Part.Center.Z));
                    });
                    var walls = modules.Where(module => module.Kind == ResidenceModuleKind.Wall).Select(module => module.Part);
                    foreach (var pane in modules.Where(module =>
                        module.Part.Color is ResidenceArtwork.WindowColor or ResidenceArtwork.DoorColor))
                        Assert.DoesNotContain(walls, wall => Overlap(pane.Part, wall));
                    Assert.Equal(index == 0 ? 1 : 0, modules.Count(module =>
                        module.Part.Color == ResidenceArtwork.DoorColor &&
                        module.Part.Size.X >= BuildingDetailLayout.DoorWidth - .00001f &&
                        module.Part.Size.Y > .2f));
                }
            }
    }

    private static bool Overlap(HouseModelPart a, HouseModelPart b)
    {
        var overlap = (a.Size + b.Size) / 2 - Vector3.Abs(a.Center - b.Center);
        return overlap.X > .00001f && overlap.Y > .00001f && overlap.Z > .00001f;
    }
}
