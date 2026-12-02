using TermCity.Core.Rendering;
using TermCity.Core.Util;
using Xunit.Abstractions;

namespace TermCity.Tests;

public class TreeAppearanceTests(ITestOutputHelper output)
{
    [Fact]
    public void NaturalTreeMeshesRetainShapesGroundingAndDetailedClosedSurfaces()
    {
        foreach (var shape in Enum.GetValues<TreeShape>())
            foreach (bool foliage in new[] { false, true })
            {
                var detailed = NaturalMeshArtwork.Tree(shape, foliage);
                var overview = NaturalMeshArtwork.Tree(shape, foliage, overview: true);
                Assert.Same(detailed, NaturalMeshArtwork.Tree(shape, foliage));
                Assert.True(detailed.TriangleCount > overview.TriangleCount);
                Assert.True(detailed.TriangleCount >= (foliage ? 280 : 400));
                Assert.All(detailed.Vertices, vertex =>
                {
                    Assert.InRange(vertex.Position.Y, 0, 7.5f);
                    Assert.InRange(Math.Abs(vertex.Position.X), 0, 1.5f);
                    Assert.InRange(Math.Abs(vertex.Position.Z), 0, 1.5f);
                    Assert.InRange(vertex.Normal.Length(), .999f, 1.001f);
                });
                AssertClosedNaturalMesh(detailed, $"{shape} foliage={foliage}");
                AssertClosedNaturalMesh(overview, $"{shape} foliage={foliage} overview");
                output.WriteLine($"{shape} foliage={foliage}: triangles={detailed.TriangleCount}/{overview.TriangleCount}");
            }
    }

    [Fact]
    public void NaturalRocksHaveContinuousWeatheredSurfacesAndStableSharedVariants()
    {
        var silhouettes = new HashSet<string>();
        for (int variant = 0; variant < 6; variant++)
        {
            var mesh = NaturalMeshArtwork.Rock(variant);
            Assert.Same(mesh, NaturalMeshArtwork.Rock(variant));
            Assert.True(mesh.TriangleCount >= 360);
            Assert.True(mesh.TriangleCount > NaturalMeshArtwork.Rock(variant, overview: true).TriangleCount);
            Assert.Equal(0, mesh.Vertices.Min(vertex => vertex.Position.Y), 5);
            Assert.All(mesh.Vertices, vertex =>
            {
                Assert.InRange(vertex.Position.Y, 0, .68f);
                Assert.InRange(Math.Abs(vertex.Position.X), 0, .37f);
                Assert.InRange(Math.Abs(vertex.Position.Z), 0, .33f);
                Assert.InRange(vertex.Normal.Length(), .999f, 1.001f);
            });
            silhouettes.Add(string.Join(";", mesh.Vertices.Select(vertex => vertex.Position)));
            AssertClosedNaturalMesh(mesh);
        }
        Assert.Equal(6, silhouettes.Count);
    }

    private static void AssertClosedNaturalMesh(NaturalMeshArtwork mesh, string label = "rock")
    {
        var edges = new Dictionary<(System.Numerics.Vector3 A, System.Numerics.Vector3 B), int>();
        var vertices = mesh.Vertices;
        for (int i = 0; i < vertices.Count; i += 3)
        {
            var a = vertices[i].Position; var b = vertices[i + 1].Position; var c = vertices[i + 2].Position;
            var cross = System.Numerics.Vector3.Cross(c - a, b - a);
            Assert.True(cross.LengthSquared() > 1e-16f);
            Assert.True(System.Numerics.Vector3.Dot(cross,
                vertices[i].Normal + vertices[i + 1].Normal + vertices[i + 2].Normal) > 0,
                $"{label} triangle={i / 3} a={a} b={b} c={c} face={cross} " +
                $"normals={vertices[i].Normal};{vertices[i + 1].Normal};{vertices[i + 2].Normal}");
            var uv1 = vertices[i + 1].Uv - vertices[i].Uv;
            var uv2 = vertices[i + 2].Uv - vertices[i].Uv;
            Assert.True(Math.Abs(uv1.X * uv2.Y - uv1.Y * uv2.X) > 1e-10f);
            Edge(a, b); Edge(b, c); Edge(c, a);
        }
        Assert.All(edges, edge => Assert.Equal(edge.Value, edges.GetValueOrDefault((edge.Key.B, edge.Key.A))));

        void Edge(System.Numerics.Vector3 a, System.Numerics.Vector3 b) =>
            edges[(a, b)] = edges.GetValueOrDefault((a, b)) + 1;
    }

    [Fact]
    public void AdjacentCrownsDoNotRepeatCoplanarOverlappingTops()
    {
        int CountCollisions(bool quantized)
        {
            var trees = Enumerable.Range(0, 24).SelectMany(x => Enumerable.Range(0, 24).Select(y =>
            {
                int sx = x * 5 + 2, sy = y * 5 + 2;
                var look = TreeAppearance.AmbientAt(sx, sy);
                if (quantized) look = look with
                {
                    WidthScale = .9f + CellHash.Pick(sx + 71, sy - 23, 5) * .05f,
                    HeightScale = .9f + CellHash.Pick(sx - 37, sy + 89, 5) * .05f,
                };
                return (X: x, Z: y, Parts: look.Parts().Where(part => TreeAppearance.IsFoliageColor(part.Color)).ToArray());
            })).ToArray();
            int collisions = 0;
            for (int a = 0; a < trees.Length; a++)
                for (int b = a + 1; b < trees.Length; b++)
                {
                    if (Math.Abs(trees[a].X - trees[b].X) > 3 || Math.Abs(trees[a].Z - trees[b].Z) > 3) continue;
                    foreach (var first in trees[a].Parts)
                        foreach (var second in trees[b].Parts)
                            if (Math.Abs(first.Center.Y + first.Size.Y / 2 - second.Center.Y - second.Size.Y / 2) < 0.00001f &&
                                Math.Abs(trees[a].X + first.Center.X - trees[b].X - second.Center.X) <
                                    (first.Size.X + second.Size.X) / 2 - 0.0001f &&
                                Math.Abs(trees[a].Z + first.Center.Z - trees[b].Z - second.Center.Z) <
                                    (first.Size.Z + second.Size.Z) / 2 - 0.0001f)
                                collisions++;
                }
            return collisions;
        }
        Assert.True(CountCollisions(quantized: true) > 0);
        Assert.Equal(0, CountCollisions(quantized: false));
    }

    [Fact]
    public void WoodlandContainsEveryShapeAndBothPinesDeterministically()
    {
        var trees = Enumerable.Range(0, 24).SelectMany(x => Enumerable.Range(0, 24).Select(y =>
        {
            var appearance = TreeAppearance.At(x, y);
            Assert.Equal(appearance, TreeAppearance.At(x, y));
            Assert.Equal(appearance.Parts(), TreeAppearance.At(x, y).Parts());
            return appearance;
        })).ToArray();
        Assert.Equal(Enum.GetValues<TreeShape>().Where(shape => shape < TreeShape.Spruce).Order(),
            trees.Select(tree => tree.Shape).Distinct().Order());
        Assert.InRange(trees.Count(tree => tree.IsPine), trees.Length / 4, trees.Length / 2);
        Assert.Equal(3, trees.Where(tree => !tree.IsPine).Select(tree => tree.Palette).Distinct().Count());
        Assert.True(trees.Select(tree => (tree.WidthScale, tree.HeightScale)).Distinct().Count() >= 20);
    }

    [Fact]
    public void AmbientConifersAreBalancedDeterministicAndPreserveExistingDistribution()
    {
        var conifers = new Dictionary<TreeShape, int>();
        for (int x = -48; x < 48; x++)
            for (int y = -48; y < 48; y++)
            {
                var original = TreeAppearance.At(x, y);
                var ambient = TreeAppearance.AmbientAt(x, y);
                Assert.Equal(ambient, TreeAppearance.AmbientAt(x, y));
                Assert.Equal(ambient.Parts(), TreeAppearance.AmbientAt(x, y).Parts());
                Assert.Equal(original, ambient with { Shape = original.Shape });
                Assert.Equal(original.IsPine, ambient.IsPine);
                if (!original.IsPine)
                {
                    Assert.Equal(original, ambient);
                    continue;
                }
                Assert.Contains(ambient.Shape, new[] { TreeShape.Spruce, TreeShape.Fir, TreeShape.OpenPine });
                conifers[ambient.Shape] = conifers.GetValueOrDefault(ambient.Shape) + 1;
            }
        Assert.Equal(3, conifers.Count);
        int total = conifers.Values.Sum();
        Assert.All(conifers.Values, count => Assert.InRange(count, total * .28, total * .39));
    }

    [Fact]
    public void AmbientConifersHaveDistinctNarrowBroadAndOpenCrownsWithinMeshBudgets()
    {
        var spruce = NaturalMeshArtwork.Tree(TreeShape.Spruce, foliage: true);
        var fir = NaturalMeshArtwork.Tree(TreeShape.Fir, foliage: true);
        var pine = NaturalMeshArtwork.Tree(TreeShape.OpenPine, foliage: true);
        float Width(NaturalMeshArtwork mesh) => mesh.Vertices.Max(vertex => vertex.Position.X) -
            mesh.Vertices.Min(vertex => vertex.Position.X);
        float Bottom(NaturalMeshArtwork mesh) => mesh.Vertices.Min(vertex => vertex.Position.Y);
        Assert.True(Width(fir) > Width(spruce) * 1.4f);
        Assert.True(Bottom(pine) > Bottom(fir) + 1);
        foreach (var shape in new[] { TreeShape.Spruce, TreeShape.Fir, TreeShape.OpenPine })
        {
            int detailed = NaturalMeshArtwork.Tree(shape, false).TriangleCount +
                NaturalMeshArtwork.Tree(shape, true).TriangleCount;
            int overview = NaturalMeshArtwork.Tree(shape, false, true).TriangleCount +
                NaturalMeshArtwork.Tree(shape, true, true).TriangleCount;
            Assert.InRange(detailed, 1, 3500);
            Assert.True(overview < detailed / 2);
        }
    }

    [Theory]
    [InlineData(TreeShape.Pine, 4)]
    [InlineData(TreeShape.TallPine, 5)]
    public void PinesHaveOverlappingTaperedTiers(TreeShape shape, int tiers)
    {
        var foliage = new TreeAppearance(shape, 1, 1, 0).Parts().Where(part => TreeAppearance.IsFoliageColor(part.Color)).ToArray();
        var crown = Enumerable.Range(0, tiers).Select(tier =>
            foliage.Single(part => Math.Abs(part.Center.Y - (.48f + tier * .19f) * 5) < .00001f)).ToArray();
        Assert.Equal(tiers, crown.Length);
        for (int index = 1; index < crown.Length; index++)
        {
            Assert.True(crown[index].Size.X < crown[index - 1].Size.X);
            Assert.True(crown[index].Size.Z < crown[index - 1].Size.Z);
            Assert.True(crown[index].Center.Y > crown[index - 1].Center.Y);
            Assert.True(crown[index].Center.Y - crown[index].Size.Y / 2 <
                crown[index - 1].Center.Y + crown[index - 1].Size.Y / 2);
        }
    }

    [Fact]
    public void MatureTreesHavePhysicalCanopiesAndBroadFoliageTextureClusters()
    {
        foreach (var shape in Enum.GetValues<TreeShape>())
            for (int palette = 0; palette < 3; palette++)
            {
                var parts = new TreeAppearance(shape, 1.1f, 1.1f, palette).Parts();
                Assert.Equal(TreeAppearance.TrunkColor, parts[0].Color);
                foreach (var part in parts)
                {
                    Assert.True(part.Size.X >= 0.1f && part.Size.Y >= 0.1f && part.Size.Z >= 0.1f);
                    Assert.True(Math.Abs(part.Center.X) + part.Size.X / 2 <= 1.56f);
                    Assert.True(Math.Abs(part.Center.Z) + part.Size.Z / 2 <= 1.56f);
                    Assert.InRange(part.Center.Y - part.Size.Y / 2, 0, 7.5f);
                    Assert.InRange(part.Center.Y + part.Size.Y / 2, 0, 8f);
                }
                foreach (int color in parts.Where(part => TreeAppearance.IsFoliageColor(part.Color)).Select(part => part.Color).Distinct())
                {
                    Assert.True(TreeAppearance.IsFoliageColor(color));
                    var texture = TerrainSprite.FoliageTexture(color);
                    for (int row = 0; row < 16; row++)
                        for (int column = 0; column < 16; column++)
                        {
                            int pixel = (row * 16 + column) * 4;
                            int cluster = (row / 4 * 4 * 16 + column / 4 * 4) * 4;
                            Assert.Equal(texture[cluster..(cluster + 4)], texture[pixel..(pixel + 4)]);
                            Assert.Equal(255, texture[pixel + 3]);
                        }
                }
            }
    }
}
