using TermCity.Core.Persistence;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using TermCity.GodotApp;

namespace TermCity.Tests;

public class CityScenarioTests
{
    [Theory]
    [InlineData("la", CityScenario.LosAngeles, "Los Angeles")]
    [InlineData("SD", CityScenario.SanDiego, "San Diego")]
    [InlineData(" Chi ", CityScenario.Chicago, "Chicago")]
    [InlineData("STL", CityScenario.StLouis, "St. Louis")]
    public void CityPresetsUseLargeDimensionsAndPersistTheirPopulatedLayout(
        string preset, CityScenario scenario, string name)
    {
        Assert.True(MapSize.TryParse(preset, out var size, out _));
        Assert.Equal(640, size.Width);
        Assert.Equal(384, size.Height);
        Assert.Equal(scenario, size.Scenario);
        var config = GodotOptions.Parse(["--size", preset, "--seed", "42"]).Config;
        Assert.Equal(scenario, config.Scenario);
        var game = CityGame.New(config);
        Assert.Equal(name, game.CityName);
        Assert.Equal(640, game.Map.Width);
        Assert.Equal(384, game.Map.Height);
        Assert.Equal(1, game.Config.ScenarioLayoutVersion);
        Assert.All(game.Map.Content.Buildings, type => Assert.Equal(WorldScale.ArchitectureScale, type.ModelScale));
        Assert.True(game.Stats.Population > 1_000);
        Assert.All(game.Map.ServiceCells, index =>
        {
            var type = game.Map.Content.Buildings[game.Map.BuildingLayer[index]];
            var area = game.Map.BuildingFootprintAt(index % game.Map.Width, index / game.Map.Width);
            Assert.Equal(type.Width, area.Width);
            Assert.Equal(type.Height, area.Height);
        });
        foreach (var zone in Zones.Placeable)
        {
            Assert.True(game.Stats.For(zone).Filled * WorldScale.ArchitectureScale * WorldScale.ArchitectureScale > 100);
            Assert.True(game.Stats.For(zone).Served > game.Stats.For(zone).Zoned * 0.8,
                $"{name} {zone} should have road access.");
        }
        for (int i = 0; i < game.Map.BuildingLayer.Length; i++)
        {
            if (game.Map.BuildingLayer[i] == 0) continue;
            Assert.False(game.Map.RoadLayer[i]);
            Assert.True(game.Map.Content.Terrains[game.Map.TerrainLayer[i]].Buildable);
            if (!game.Map.Content.Buildings[game.Map.BuildingLayer[i]].IsService) Assert.NotEqual(ZoneType.None, game.Map.ZoneLayer[i]);
        }
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(scenario, loaded.Config.Scenario);
        Assert.Equal(game.Config, loaded.Config);
        Assert.Equal(name, loaded.CityName);
        Assert.Equal(game.Stats, loaded.Stats);
        Assert.Equal(game.Map.TerrainLayer, loaded.Map.TerrainLayer);
        Assert.Equal(game.Map.ZoneLayer, loaded.Map.ZoneLayer);
        Assert.Equal(game.Map.BuildingLayer, loaded.Map.BuildingLayer);
        var differentSeed = CityGame.New(config with { Seed = 7 });
        Assert.Equal(game.Map.TerrainLayer, differentSeed.Map.TerrainLayer);
        Assert.Equal(game.Map.RoadLayer, differentSeed.Map.RoadLayer);
        Assert.Equal(game.Map.ZoneLayer, differentSeed.Map.ZoneLayer);
        Assert.Equal(game.Map.BuildingLayer, differentSeed.Map.BuildingLayer);
        var session = new GameSession(game, showGuide: true);
        Assert.False(session.GuideVisible);
        Assert.Null(session.Prompt);
        session.NewGame(loaded.Config);
        Assert.Equal(scenario, session.Game.Config.Scenario);
        Assert.Equal(game.Map.ZoneLayer, session.Game.Map.ZoneLayer);
        Assert.Equal(game.Map.HouseholdLayer, session.Game.Map.HouseholdLayer);
        Assert.False(session.GuideVisible);
        Assert.Null(session.Prompt);
        Assert.Equal(CityScenario.Random,
            GodotOptions.Parse(["--size", preset, "--size", "large"]).Config.Scenario);
    }

    [Theory]
    [InlineData("LA", 10, 80, "Water")]
    [InlineData("LA", 68, 10, "Hill")]
    [InlineData("SD", 10, 50, "Water")]
    [InlineData("SD", 39, 69, "Water")]
    [InlineData("SD", 34, 72, "Meadow")] // Coronado
    [InlineData("SD", 75, 32, "Hill")]
    [InlineData("CHI", 90, 50, "Water")]
    [InlineData("CHI", 50, 40, "Meadow")]
    [InlineData("STL", 70, 50, "Water")] // Mississippi
    [InlineData("STL", 50, 20, "Water")] // Missouri
    [InlineData("STL", 20, 47, "Hill")]
    public void GeographyMatchesTheCitysDefiningLandmarks(string preset, int x, int y, string terrain)
    {
        var game = City(preset);
        var p = At(game.Map, x, y);
        Assert.Equal(terrain, game.Map.TerrainAt(p.X, p.Y).Name);
    }

    [Theory]
    [InlineData("LA", 58, 54, ZoneType.Commercial)] // Downtown
    [InlineData("LA", 31, 53, ZoneType.Commercial)] // Santa Monica
    [InlineData("LA", 68, 69, ZoneType.Industrial)] // Vernon
    [InlineData("LA", 73, 92, ZoneType.Industrial)] // Long Beach
    [InlineData("LA", 44, 53, ZoneType.Residential)] // Westside
    [InlineData("SD", 52, 64, ZoneType.Commercial)] // Downtown
    [InlineData("SD", 55, 83, ZoneType.Industrial)] // National City
    [InlineData("SD", 61, 44, ZoneType.Residential)] // Inland neighborhoods
    [InlineData("CHI", 65, 55, ZoneType.Commercial)] // Loop
    [InlineData("CHI", 45, 79, ZoneType.Industrial)] // South Side
    [InlineData("CHI", 54, 32, ZoneType.Residential)] // North Side
    [InlineData("STL", 61, 54, ZoneType.Commercial)] // Downtown
    [InlineData("STL", 75, 38, ZoneType.Industrial)] // Metro East riverfront
    [InlineData("STL", 46, 62, ZoneType.Residential)] // South City
    public void RepresentativeDistrictsHaveOccupiedRoadServedLots(string preset, int x, int y, ZoneType zone)
    {
        var game = City(preset);
        var center = At(game.Map, x, y);
        int reach = 3 * WorldScale.ArchitectureScale;
        Assert.Contains(new CellRect(center.X - reach, center.Y - reach, 2 * reach + 1, 2 * reach + 1).Cells(),
            p => game.Map.ZoneAt(p.X, p.Y) == zone && game.Map.BuildingAt(p.X, p.Y) is not null &&
                game.Network.IsServed(game.Map, p.X, p.Y));
    }

    [Fact]
    public void ScenarioMetadataIsRequiredAndObsoleteFlagsAreRejected()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(SaveGameStore.Serialize(TestCity.Flat()))!;
        json["Config"]!.AsObject().Remove("Scenario");
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
        json["Config"]!["Scenario"] = "SanFrancisco";
        json["Config"]!["SanFrancisco"] = true;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
    }

    [Fact]
    public void SanFranciscoLegacySaveLoadsAndRestartsAtCurrentScale() =>
        AssertLegacySaveLoadsAndRestartsAtCurrentScale(CityScenario.SanFrancisco);

    [Theory]
    [Trait("TestTier", "Extended")]
    [InlineData(CityScenario.LosAngeles)]
    [InlineData(CityScenario.SanDiego)]
    [InlineData(CityScenario.Chicago)]
    [InlineData(CityScenario.StLouis)]
    public void OtherNamedCityLegacySavesLoadAndRestartAtCurrentScale(CityScenario scenario) =>
        AssertLegacySaveLoadsAndRestartsAtCurrentScale(scenario);

    private static void AssertLegacySaveLoadsAndRestartsAtCurrentScale(CityScenario scenario)
    {
        var config = new GameConfig
        {
            Scenario = scenario, Seed = 42, StartingYear = 1226,
            MapWidth = 640, MapHeight = 384,
        };
        var content = GameContent.ForScenario(scenario);
        var map = CityScenarioMap.Generate(config, content);
        CityScenarioMap.Populate(map, config);
        var legacy = new CityGame(config, map, GameRandom.ForStage(config.Seed, "simulation"));
        var json = System.Text.Json.Nodes.JsonNode.Parse(SaveGameStore.Serialize(legacy))!;
        json["Config"]!.AsObject().Remove("ScenarioLayoutVersion");
        var loaded = SaveGameStore.Deserialize(json.ToJsonString(), new GameContent());
        Assert.Equal(0, loaded.Config.ScenarioLayoutVersion);
        Assert.Equal(1, loaded.Map.Content.Buildings.Get("Cottage").ModelScale);
        Assert.Equal(2, loaded.Map.Content.Roads.Get("King's Road").WidthCells);
        Assert.Equal(legacy.Stats, loaded.Stats);
        Assert.Equal(map.BuildingLayer, loaded.Map.BuildingLayer);
        Assert.Equal(map.BuildingFootprints.OrderBy(p => p.Key), loaded.Map.BuildingFootprints.OrderBy(p => p.Key));
        var restarted = CityGame.New(loaded.Config, loaded.Map.Content);
        Assert.Equal(1, restarted.Config.ScenarioLayoutVersion);
        Assert.Equal(5, restarted.Map.Content.Buildings.Get("Cottage").ModelScale);
        Assert.Equal(10, restarted.Config.RoadServiceReach);
        Assert.Equal(1, loaded.Map.Content.Buildings.Get("Cottage").ModelScale);
        Assert.Equal(restarted.Config.RoadServiceReach, CityGame.New(restarted.Config).Config.RoadServiceReach);
        json["Config"]!["ScenarioLayoutVersion"] = 2;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
    }

    private static CityGame City(string preset) => CityGame.New(
        GodotOptions.Parse(["--size", preset, "--seed", "42"]).Config);

    private static Pos At(GameMap map, int x, int y) =>
        new(x * (map.Width - 1) / 100, y * (map.Height - 1) / 100);
}

public class ScenarioSeedingTests
{
    [Theory]
    [InlineData(CityScenario.SanFrancisco)]
    [InlineData(CityScenario.LosAngeles)]
    [InlineData(CityScenario.SanDiego)]
    [InlineData(CityScenario.Chicago)]
    [InlineData(CityScenario.StLouis)]
    public void ScenarioCitiesStartPoweredWateredAndServed(CityScenario scenario)
    {
        var game = CityGame.New(new GameConfig { Scenario = scenario, MapWidth = 640, MapHeight = 384 });
        Assert.True(game.Services.Power.Ratio >= 0.99, $"power {game.Services.Power.Ratio}");
        Assert.True(game.Services.Water.Ratio >= 0.99, $"water {game.Services.Water.Ratio}");
        foreach (var kind in TermCity.Core.Buildings.ServiceKinds.Area)
        {
            Assert.True(game.Indicators.CoverageOf(kind) > 15, $"{kind} cover {game.Indicators.CoverageOf(kind)}");
        }

        Assert.True(game.Money >= 8 * game.Finance.Expenses);
        TestCity.Advance(game, 20);
        Assert.True(game.Money > 0);
    }
}
