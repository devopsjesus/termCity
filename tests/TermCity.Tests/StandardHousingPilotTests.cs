using System.Numerics;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Session;
using TermCity.Core.Util;
using TermCity.Core.World;
using TermCity.GodotApp;

namespace TermCity.Tests;

public class StandardHousingPilotTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void FreshNormalDefaultsCanBeOptedOutIndependently(bool noHero, bool legacyHousing)
    {
        var arguments = new List<string>();
        if (noHero) arguments.Add("--no-hero");
        if (legacyHousing) arguments.Add("--legacy-housing");
        var config = GodotOptions.Parse(arguments.ToArray()).Config;
        var game = TestCity.Flat(config: config with { MapWidth = 128, MapHeight = 128 });
        foreach (int cell in game.Map.RoadCells.ToArray())
            game.Map.SetRoad(cell % game.Map.Width, cell / game.Map.Width, false);
        game.Touch();
        Assert.True(game.FoundSettlement(new(16, 16, 64, 64)).Success);
        Assert.Equal(!noHero, game.Hero is not null);
        var home = game.Map.Content.Buildings.Get("Stone Home");
        Assert.Equal(legacyHousing ? 5 : 10, home.FootprintAt(40, 40).Width);
        Assert.Equal(8, home.Capacity);
    }

    [Fact]
    public void StoredAndDiagnosticRulesAreNotRetrofittedByInteractiveDefaults()
    {
        foreach (var arguments in new[]
        {
            new[] { "--load" }, new[] { "--size", "CHI" }, new[] { "--size", "TOP" },
            new[] { "--perspective-performance-test" }, new[] { "--dump-map" },
        })
        {
            var config = GodotOptions.Parse(arguments).Config;
            Assert.False(config.StandardHousingPilot);
            Assert.False(config.HeroPrototype);
        }
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--legacy-housing", "--standard-housing-pilot"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--no-hero", "--hero-prototype"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--no-hero", "--load"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--legacy-housing", "--perspective-performance-test"]));
        Assert.False(GodotOptions.Parse(["--legacy-housing", "--hero-prototype"]).Config.StandardHousingPilot);
        Assert.False(GodotOptions.Parse(["--no-hero", "--standard-housing-pilot"]).Config.HeroPrototype);
        Assert.Contains("larger --size", Assert.Throws<ArgumentException>(() =>
            GodotOptions.Parse(["--size", "80x64"])).Message);
        Assert.False(GodotOptions.Parse(["--legacy-housing", "--size", "80x64"]).Config.StandardHousingPilot);
    }

    [Fact]
    public async Task NewCityUsesStandardFeaturesWhileRestartRetainsExistingRules()
    {
        await using var session = new GameSession(TestCity.Flat(), showGuide: false);
        session.RequestNewCity(restart: true);
        if (session.Prompt?.IsSaveDialog == true) session.SelectPrompt(1);
        Assert.False(session.Game.Config.HeroPrototype);
        Assert.False(session.Game.Config.StandardHousingPilot);
        session.RequestNewCity(restart: false);
        if (session.Prompt?.IsSaveDialog == true) session.SelectPrompt(1);
        Assert.True(session.Game.Config.HeroPrototype);
        Assert.True(session.Game.Config.StandardHousingPilot);
    }

    [Fact]
    public async Task UndersizedNewCityReportsWhyInsteadOfCreatingAnUnusableSettlement()
    {
        var game = TestCity.Flat(config: new GameConfig { MapWidth = 80, MapHeight = 64 });
        await using var session = new GameSession(game, showGuide: false);
        session.RequestNewCity(restart: false);
        if (session.Prompt?.IsSaveDialog == true) session.SelectPrompt(1);
        Assert.Same(game, session.Game);
        Assert.Contains("68 cells", session.Message);
    }

    [Fact]
    public void StandardHousingKeepsItsFullSizeLayoutAcrossWorkerSnapshots()
    {
        Assert.True(GodotOptions.Parse([]).Config.StandardHousingPilot);
        var options = GodotOptions.Parse(["--standard-housing-pilot", "--hero-prototype"]);
        Assert.True(options.Config.StandardHousingPilot);
        Assert.False(options.HeroPlayground);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--standard-housing-pilot", "--size", "CHI"]));
        Assert.Throws<ArgumentException>(() => CityGame.New(options.Config with { Scenario = CityScenario.Top }));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--standard-housing-pilot", "--hero-playground"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--standard-housing-pilot", "--load"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--standard-housing-pilot", "--perspective-performance-test"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--standard-housing-smoke-test", "--interface-smoke-test"]));
        var game = TestCity.Flat(config: options.Config with { MapWidth = 128, MapHeight = 128 });
        var stock = new GameContent().Buildings.Get("Stone Home");
        var home = game.Map.Content.Buildings.Get("Stone Home");
        Assert.Equal(stock.Capacity, home.Capacity);
        Assert.Equal(stock.PowerUse, home.PowerUse);
        Assert.Equal(stock.ValueMultiplier, home.ValueMultiplier);
        var area = TestCity.Stamp(game, "Stone Home", new(40, 40), new Household(2, 2, 0));
        Assert.Equal(100, area.Area);
        foreach (int rotation in new[] { 0, 1, 2, 3 })
        {
            var entrance = Assert.Single(BuildingEntranceLayout.ForBuilding(game.Map, area, home, rotation));
            var offset = BuildingEntranceLayout.Rotate(new Vector2(-2, 3) * StandardHouseLayout.Scale, rotation);
            Assert.Equal(area.X + area.Width / 2f + offset.X, entrance.Threshold.X, 4);
            Assert.Equal(area.Y + area.Height / 2f + offset.Y, entrance.Threshold.Z, 4);
        }
        var stockContent = new GameContent();
        var restored = SaveGameStore.DeserializeSnapshot(SaveGameStore.Serialize(game), stockContent);
        Assert.True(restored.Config.StandardHousingPilot);
        Assert.True(restored.Map.Content.Buildings.Get("Stone Home").StandardHousePilot);
        Assert.Equal(area, restored.Map.BuildingFootprintAt(area.X, area.Y));
        Assert.Equal(game.Stats.Population, restored.Stats.Population);
        Assert.False(stockContent.Buildings.Get("Stone Home").StandardHousePilot);
        var normal = GameContent.ForScenario(CityScenario.Random, restored.Map.Content);
        Assert.False(normal.Buildings.Get("Stone Home").StandardHousePilot);
        Assert.Equal(stock.Width, normal.Buildings.Get("Stone Home").Width);
    }

    [Fact]
    public void NormalGrowthReservesCompleteHomesAndConnectedExpansionCanReceiveThem()
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 160, MapHeight = 128, StandardHousingPilot = true,
        }, rules: CityRules.Full);
        foreach (int cell in game.Map.RoadCells.ToArray())
            game.Map.SetRoad(cell % game.Map.Width, cell / game.Map.Width, false);
        game.Touch();
        Assert.Contains("64x64", game.SettlementPlacementError(new(16, 16, 40, 40)));
        Assert.True(game.FoundSettlement(new(16, 16, 64, 64)).Success);
        foreach (var (a, b) in new (Vector2, Vector2)[]
        {
            (new(79.5f, 32.5f), new(111.5f, 32.5f)),
            (new(111.5f, 32.5f), new(111.5f, 64.5f)),
            (new(111.5f, 64.5f), new(79.5f, 64.5f)),
        })
            Assert.True(game.BuildWallRun(a, b).Success);
        bool expanded = false, stone = false;
        for (int attempt = 0; attempt < 80 && (!expanded || !stone); attempt++)
        {
            int? index = game.DevelopSettlementBuilding(ZoneType.Residential);
            if (index is null) break;
            var anchor = game.Map.PosOf(index.Value);
            var area = game.Map.BuildingFootprintAt(anchor.X, anchor.Y);
            if (game.Map.BuildingAt(anchor.X, anchor.Y)!.StandardHousePilot)
            {
                stone = true;
                Assert.Equal(100, area.Area);
                Assert.NotNull(game.ConstructionAt(anchor));
                Assert.True(game.Map.HouseholdAt(anchor.X, anchor.Y).IsEmpty);
                Assert.All(area.Cells(), p => Assert.True(game.Settlement!.AcceptsArrivals(game, p)));
            }
            expanded |= area.X > game.Settlement!.Bounds.Right;
        }
        Assert.True(stone, "Ordinary site scoring must commission full-size Stone Homes.");
        Assert.True(expanded, "Ordinary site scoring must use the connected first extension.");
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardHouseLayout.ConstructionPhase(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardHouseLayout.ConstructionPhase(10));
    }
}
