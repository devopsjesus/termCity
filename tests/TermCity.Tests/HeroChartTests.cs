using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;

namespace TermCity.Tests;

public class HeroChartTests
{
    [Theory]
    [InlineData(0, 0, -1)]
    [InlineData(90, -1, 0)]
    [InlineData(180, 0, 1)]
    [InlineData(270, 1, 0)]
    [InlineData(45, -1, -1)]
    [InlineData(135, -1, 1)]
    [InlineData(225, 1, 1)]
    [InlineData(315, 1, -1)]
    public void HeadingUsesCameraForwardAtCardinalAndDiagonalBearings(float degrees, float x, float z)
    {
        var center = new Vector2(59.25f, 27.875f);
        var chart = new HeroChartProjection(center, degrees * MathF.PI / 180);
        var forward = Vector2.Normalize(new(x, z));
        var right = new Vector2(-forward.Y, forward.X);
        Near(new(.5f, .5f), chart.Fraction(center));
        Near(new(.5f, 0), chart.Fraction(center + forward * HeroChartProjection.Radius));
        Near(new(1, .5f), chart.Fraction(center + right * HeroChartProjection.Radius));
        foreach (var fraction in new[] { Vector2.Zero, Vector2.One, new(.17f, .83f) })
            Near(fraction, chart.Fraction(chart.MapPoint(fraction)));
        var translated = new HeroChartProjection(center + new Vector2(.125f, -.7f), degrees * MathF.PI / 180);
        Near(chart.Fraction(center + forward), translated.Fraction(translated.Center + forward));
    }

    [Fact]
    public void HeadingWrapAndRectangularMapCoordinatesDoNotChangeWorldScale()
    {
        var before = new HeroChartProjection(new(310, 90), -.01f);
        var after = new HeroChartProjection(new(310, 90), MathF.Tau - .01f);
        Near(before.Fraction(new(320, 80)), after.Fraction(new(320, 80)));
        Assert.Equal(Vector2.Distance(before.Fraction(new(320, 90)), new(.5f)),
            Vector2.Distance(before.Fraction(new(310, 80)), new(.5f)), 5);
    }

    [Theory]
    [InlineData(SiegeEnemyKind.Goblin)]
    [InlineData(SiegeEnemyKind.Orc)]
    [InlineData(SiegeEnemyKind.TreeTroll)]
    [InlineData(SiegeEnemyKind.StoneTroll)]
    [InlineData(SiegeEnemyKind.MudTroll)]
    public void ContactsUseInclusiveHorizontalRangeThroughCoverAndRejectDeadOffMapAndDistantEnemies(SiegeEnemyKind kind)
    {
        var game = HeroPlayground.Create();
        var hero = game.Hero!;
        hero.SetPosition(new(50, 0, 50));
        var siege = game.Settlement!;
        siege.PresentationFraction = 1;
        var enemy = siege.Enemies[0];
        enemy.Kind = kind;
        enemy.MotionInitialized = false;
        enemy.X = 77; enemy.Y = 50;
        game.Map.SetBuilding(77, 50, game.Map.Content.Buildings.Get("Cottage"));
        var chart = new HeroChartProjection(new(50, 50), 0);
        Assert.True(chart.TryContact(game.Map, hero, siege, enemy, out var boundary));
        Assert.Equal(new Vector2(77, 50), boundary.Position);
        Assert.Equal(kind, boundary.Kind);
        enemy.Elevation = 50;
        Assert.True(chart.TryContact(game.Map, hero, siege, enemy, out var elevated));
        Assert.Equal(1, elevated.Height);
        enemy.X = 77.001;
        Assert.False(chart.TryContact(game.Map, hero, siege, enemy, out _));
        enemy.X = enemy.Y = 70;
        Assert.False(chart.TryContact(game.Map, hero, siege, enemy, out _));
        enemy.X = enemy.Y = 50;
        double health = enemy.Health;
        enemy.Health = 0;
        Assert.False(chart.TryContact(game.Map, hero, siege, enemy, out _));
        enemy.Health = health;
        hero.SetPosition(new(1, 0, 1));
        chart = new(new(1, 1), 0);
        enemy.X = -1; enemy.Y = 1;
        Assert.False(chart.TryContact(game.Map, hero, siege, enemy, out _));
        enemy.X = double.NaN;
        Assert.False(chart.TryContact(game.Map, hero, siege, enemy, out _));
    }

    [Theory]
    [InlineData(1.35f, 0)]
    [InlineData(-1.35f, 0)]
    [InlineData(1.351f, 1)]
    [InlineData(-1.351f, -1)]
    public void HeightComparesAbsoluteFeetNotSpeciesHeads(float difference, int expected)
    {
        var game = HeroPlayground.Create();
        var hero = game.Hero!;
        hero.SetPosition(new(50, 3, 50));
        var siege = game.Settlement!;
        siege.PresentationFraction = 1;
        var enemy = siege.Enemies[0];
        enemy.X = enemy.PreviousX = 52; enemy.Y = enemy.PreviousY = 50;
        enemy.Elevation = hero.Y + difference;
        var chart = new HeroChartProjection(new(50, 50), 0);
        Assert.True(chart.TryContact(game.Map, hero, siege, enemy, out var contact));
        Assert.Equal(expected, contact.Height);
        game.Map.SetTerrain(52, 50, game.Map.Content.Terrains.Get("Hill"));
        float ground = TerrainSprite.Elevation(game.Map, 52, 50);
        enemy.Elevation = hero.Y + difference - ground;
        Assert.True(chart.TryContact(game.Map, hero, siege, enemy, out contact));
        Assert.Equal(expected, contact.Height);
    }

    [Fact]
    public void MarkersSharePresentationContinuityAcrossPublicationsAndPause()
    {
        var game = HeroPlayground.Create();
        var hero = game.Hero!;
        var enemy = game.Settlement!.Enemies[0];
        enemy.X = hero.X + 2; enemy.Y = hero.Z;
        enemy.PreviousX = enemy.X - .35; enemy.PreviousY = enemy.Y;
        enemy.MotionInitialized = true;
        var chart = new HeroChartProjection(new(hero.X, hero.Z), 0);
        var presentation = new SiegePresentation();
        presentation.Advance(game, .03, true);
        var shown = presentation.Current!;
        Assert.True(chart.TryContact(game.Map, hero, shown, shown.Enemies[0], out var before));
        enemy.PreviousX = enemy.X;
        enemy.X += .35;
        game.Settlement.Revision++;
        presentation.Advance(game, 0, true);
        Assert.True(chart.TryContact(game.Map, hero, shown, shown.Enemies[0], out var after));
        Near(before.Position, after.Position);
        presentation.Advance(game, .5, false);
        Assert.True(chart.TryContact(game.Map, hero, shown, shown.Enemies[0], out var paused));
        Near(after.Position, paused.Position);
        presentation.Advance(game, .03, true);
        Assert.True(chart.TryContact(game.Map, hero, shown, shown.Enemies[0], out var moved));
        Assert.True(moved.Position.X > after.Position.X);
    }

    [Fact]
    public void LocalBackgroundCachesMovementAndAllRotationsThenRebuildsAtCoverageOrMapChanges()
    {
        var game = TestCity.Flat();
        var background = new HeroChartBackground();
        var center = new Vector2(60.25f, 50.5f);
        Assert.True(background.Update(game.Map, center));
        var pixels = background.Pixels;
        for (int angle = 0; angle < 16; angle++)
        {
            var chart = new HeroChartProjection(center, angle * MathF.Tau / 16);
            foreach (var corner in new[] { Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY })
            {
                var uv = background.TexturePoint(chart.MapPoint(corner));
                Assert.InRange(uv.X, 0, 1);
                Assert.InRange(uv.Y, 0, 1);
            }
            Assert.False(background.Update(game.Map, center + new Vector2(.25f)));
        }
        Assert.Same(pixels, background.Pixels);
        Assert.True(background.Update(game.Map, center + new Vector2(20, 0)));
        center += new Vector2(20, 0);
        var before = Pixel(background, 80, 50);
        game.Map.SetRoad(80, 50, true);
        Assert.True(background.Update(game.Map, center));
        Assert.NotEqual(before, Pixel(background, 80, 50));
        game.Map.SetTerrain(81, 50, game.Map.Content.Terrains.Get("Water"));
        Assert.True(background.Update(game.Map, center));
        Assert.NotEqual(Pixel(background, 80, 50), Pixel(background, 81, 50));
        var other = TestCity.Flat();
        Assert.True(background.Update(other.Map, center));
        Assert.False(background.Update(other.Map, center));
    }

    [Fact]
    public void BackgroundShowsSavedPlotOnceAndLeavesOffMapBlack()
    {
        var game = TestCity.Flat();
        var background = new HeroChartBackground();
        var home = game.Map.Content.Buildings.Get("Cottage");
        game.Map.SetBuildingFootprint(home, new(50, 50, 5, 4));
        background.Update(game.Map, new(52, 52));
        Assert.NotEqual(Pixel(background, 50, 50), Pixel(background, 52, 52));
        Assert.Equal(Pixel(background, 51, 51), Pixel(background, 53, 52));
        game.Map.SetBuilding(50, 50, null);
        Assert.True(background.Update(game.Map, new(52, 52)));
        Assert.Equal(Pixel(background, 50, 50), Pixel(background, 52, 52));
        background.Update(game.Map, new(.5f, .5f));
        Assert.Equal(default, Pixel(background, -1, -1));
        Assert.NotEqual(default, Pixel(background, 0, 0));
    }

    private static Rgb Pixel(HeroChartBackground background, int x, int z)
    {
        int index = ((z - background.Bounds.Y) * 2 * background.Size + (x - background.Bounds.X) * 2) * 3;
        return new(background.Pixels[index], background.Pixels[index + 1], background.Pixels[index + 2]);
    }

    private static void Near(Vector2 expected, Vector2 actual) =>
        Assert.InRange(Vector2.Distance(expected, actual), 0, .00001f);
}
