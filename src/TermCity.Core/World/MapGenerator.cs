using TermCity.Core.Terrain;
using TermCity.Core.Features;
using TermCity.Core.Util;

namespace TermCity.Core.World;

/// <summary>Builds a fresh map: terrain generators, then existing roads, then natural features.</summary>
public static class MapGenerator
{
    public static GameMap Generate(int width, int height, int seed, GameContent content,
        bool generateRoads = true, bool seedCaves = false, bool quarryOutcrops = false)
    {
        var map = new GameMap(width, height, content);
        var context = new GenerationContext(map, seed);

        foreach (var terrain in content.Terrains.Where(t => t.Generator is not null).OrderBy(t => t.Generator!.Order).ThenBy(t => t.Id))
        {
            terrain.Generator!.Generate(context, terrain);
        }

        HillGenerator.AddRiverCanyon(context);
        if (generateRoads) HighwayGenerator.Generate(context);

        foreach (var feature in content.Features.Where(f => f.Generator is not null).OrderBy(f => f.Generator!.Order).ThenBy(f => f.Id))
        {
            if (quarryOutcrops && feature.Name == DefaultFeatures.RockName) continue;
            feature.Generator!.Generate(context, feature);
        }

        if (quarryOutcrops) AddQuarryOutcrops(context);
        if (seedCaves)
        {
            map.SetElevationProfile(TerrainElevationProfile.Triple);
            map.SeedCaves(seed);
        }
        return map;
    }

    private static void AddQuarryOutcrops(GenerationContext context)
    {
        var map = context.Map;
        if (map.Content.Features.Find(DefaultFeatures.RockName) is not { } rock) return;
        var rng = context.CreateRandom("quarry-outcrops");
        const int spacing = 18;
        for (int y = 0; y < map.Height; y += spacing)
            for (int x = 0; x < map.Width; x += spacing)
            {
                var candidates = new CellRect(x, y, Math.Min(spacing, map.Width - x), Math.Min(spacing, map.Height - y))
                    .Cells().Where(OpenHill).ToArray();
                if (candidates.Length == 0) continue;
                var center = candidates[rng.Next(candidates.Length)];
                foreach (var p in new CellRect(center.X - 1, center.Y - 1, 3, 3).Cells()
                    .Where(OpenHill).OrderBy(p => Math.Abs(p.X - center.X) + Math.Abs(p.Y - center.Y)).Take(4))
                    map.SetFeature(p.X, p.Y, rock);
            }

        bool OpenHill(Pos p) => map.InBounds(p) && map.TerrainAt(p.X, p.Y).Name == DefaultTerrains.HillName &&
            map.FeatureAt(p.X, p.Y) is null && !map.HasRoad(p.X, p.Y);
    }
}
