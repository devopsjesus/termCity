using TermCity.Core.Rendering;
using TermCity.Core.Terrain;
using TermCity.Core.World;

namespace TermCity.Tests;

public class NaturalWaterGenerationTests
{
    [Fact]
    public void GeneratedChannelsStayOpenAndReceivingBasinsStayLevel()
    {
        int checkedChannels = 0;
        var content = new GameContent();
        for (int seed = 1; seed <= 30; seed++)
        {
            var map = new GameMap(160, 96, content);
            var plan = WaterGenerator.Build(map, content.Terrains.Get("Water"), seed);
            var flow = TerrainSprite.Flow(map);
            var basins = plan.Bodies.Where(body => body.Fed || body.Kind == WaterKind.InlandLake)
                .Select(body => body.Id).ToHashSet();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (basins.Contains(plan.IdAt(x, y)))
                        Assert.Equal(-0.16f, flow.At(x, y).Level);
            foreach (var river in plan.Rivers)
            {
                checkedChannels++;
                for (int y = 0; y < map.Height; y++)
                    for (int x = 0; x < map.Width; x++)
                    {
                        if (plan.IdAt(x, y) != river.Id) continue;
                        var current = flow.At(x, y);
                        var next = (X: x + current.Direction.X, Y: y + current.Direction.Y);
                        Assert.True(current.Distance > 0);
                        Assert.Contains(plan.IdAt(next.X, next.Y), new[] { river.Id, river.TargetBodyId });
                        Assert.Equal(current.Distance - 1, flow.At(next.X, next.Y).Distance);
                        Assert.InRange(current.Level - flow.At(next.X, next.Y).Level, 0, 0.00101f);
                        double middleX = (x + next.X + 1) * 0.5;
                        double middleY = (y + next.Y + 1) * 0.5;
                        for (int offset = -1; offset <= 1; offset++)
                            Assert.True(TerrainSprite.WaterSurface(map, middleX + offset * 0.1 * current.Direction.Y,
                                middleY + offset * 0.1 * current.Direction.X) >= ShorelineLayout.WaterThreshold,
                                $"Seed {seed}: the rendered river pinches between ({x}, {y}) and {next}.");
                    }
            }
        }
        Assert.True(checkedChannels >= 20);
    }

    [Fact]
    public void MostInlandInletsApproachAcrossTheShortAxisOfTheirLake()
    {
        int preferred = 0, total = 0;
        for (int seed = 1; seed <= 50; seed++)
        {
            var map = new GameMap(160, 96, new GameContent());
            var plan = WaterGenerator.Build(map, map.Content.Terrains.Get("Water"), seed);
            foreach (var river in plan.Rivers.Where(r => r.Sources == 1))
            {
                var body = plan.Bodies.Single(b => b.Id == river.TargetBodyId);
                if (body.Kind != WaterKind.InlandLake) continue;
                bool northSouth = Enumerable.Range(0, map.Width).Any(x =>
                    plan.IdAt(x, 0) == river.Id || plan.IdAt(x, map.Height - 1) == river.Id);
                preferred += northSouth ? 1 : 0;
                total++;
            }
        }
        Assert.True(total >= 20);
        Assert.True(preferred >= total * 0.65, $"Only {preferred}/{total} lake inlets favored lateral spreading.");
    }

    [Fact]
    public void BroadHillBanksFormSteepCanyonsWithoutRaisingRiverWater()
    {
        var map = new GameMap(40, 40, new GameContent());
        for (int y = 4; y < 36; y++)
            for (int x = 4; x < 36; x++) map.SetTerrain(x, y, map.Content.Terrains.Get("Hill"));
        for (int y = 0; y < 40; y++)
            for (int x = 18; x <= 21; x++)
            {
                map.SetTerrain(x, y, map.Content.Terrains.Get("Water"));
                map.SetRiverWater(x, y, true);
            }
        Assert.True(TerrainSprite.Elevation(map, 17, 20) >= 1);
        Assert.True(TerrainSprite.Elevation(map, 22, 20) >= 1);
        var flow = TerrainSprite.Flow(map);
        Assert.True(flow.At(19, 20).Level < 0.1f);
        Assert.InRange(flow.At(19, 20).Level - flow.At(19, 21).Level, 0, 0.0011f);
    }

    [Fact]
    public void RandomMapsIncludeCanyonVarietyRatherThanCanyonsEverywhere()
    {
        int canyons = 0;
        for (int seed = 1; seed <= 30; seed++)
        {
            var map = MapGenerator.Generate(160, 96, seed, new GameContent());
            bool steep = false;
            for (int y = 8; y < map.Height - 8 && !steep; y++)
                for (int x = 8; x < map.Width - 8 && !steep; x++)
                    if (map.IsRiver(x, y))
                        steep = new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }.Any(d =>
                            map.TerrainAt(x + d.Item1, y + d.Item2).Buildable &&
                            TerrainSprite.Elevation(map, x + d.Item1, y + d.Item2) >= 1);
            if (steep) canyons++;
        }
        Assert.InRange(canyons, 3, 25);
    }
}
