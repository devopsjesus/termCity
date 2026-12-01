using System.Numerics;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Session;
using TermCity.Core.Util;
using TermCity.Core.World;
using TermCity.GodotApp;
using Xunit.Abstractions;

namespace TermCity.Tests;

public class StandardHousingPilotTests(ITestOutputHelper output)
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
        var game = TestCity.Flat(config: config with { MapWidth = 192, MapHeight = 192 });
        foreach (int cell in game.Map.RoadCells.ToArray())
            game.Map.SetRoad(cell % game.Map.Width, cell / game.Map.Width, false);
        game.Touch();
        var site = (from size in new[] { 64, 48, 40 }
                    from y in Enumerable.Range(2, game.Map.Height - size - 3).Where(value => value % 8 == 2)
                    from x in Enumerable.Range(2, game.Map.Width - size - 3).Where(value => value % 8 == 2)
                    select new CellRect(x, y, size, size))
            .FirstOrDefault(area => game.Map.CaveFoundingPlacementError(area) is null &&
                game.SettlementPlacementError(area) is null);
        Assert.True(site.Area > 0, "Fresh normal settings must leave an eligible enclosure away from generated caves.");
        var founded = game.FoundSettlement(site);
        Assert.True(founded.Success, founded.Message);
        Assert.Equal(!noHero, game.Hero is not null);
        var home = game.Map.Content.Buildings.Get("Stone Home");
        Assert.Equal(legacyHousing ? 5 : 10, home.FootprintAt(40, 40).Width);
        Assert.Equal(8, home.Capacity);
        Assert.DoesNotContain(game.Map.BuildingFootprints.Values,
            area => game.Map.BuildingAt(area.X, area.Y)!.Name is "Town Well" or "Woodlot");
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
        Assert.True(GodotOptions.Parse(["--size", "80x64"]).Config.StandardHousingPilot);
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
    public async Task CompactMapNewCityUsesFitBasedHousingInsteadOfTheOldMapSideRestriction()
    {
        var game = TestCity.Flat(config: new GameConfig { MapWidth = 80, MapHeight = 64 });
        await using var session = new GameSession(game, showGuide: false);
        session.RequestNewCity(restart: false);
        if (session.Prompt?.IsSaveDialog == true) session.SelectPrompt(1);
        Assert.NotSame(game, session.Game);
        Assert.True(session.Game.Config.StandardHousingPilot);
        Assert.True(session.Game.Config.HeroPrototype);
        Assert.Equal(80, session.Game.Map.Width);
        Assert.Equal(64, session.Game.Map.Height);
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
        Assert.Null(game.SettlementPlacementError(new(16, 16, 40, 40)));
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
            Assert.True(game.Map.BuildingAt(anchor.X, anchor.Y)!.StandardHousePilot,
                "Automatic normal settlement housing must use approved pack artwork at every density.");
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

    [Theory]
    [InlineData(40, BaileyGateSide.Right)]
    [InlineData(40, BaileyGateSide.Bottom)]
    [InlineData(40, BaileyGateSide.Left)]
    [InlineData(40, BaileyGateSide.Top)]
    [InlineData(48, BaileyGateSide.Right)]
    [InlineData(48, BaileyGateSide.Bottom)]
    [InlineData(48, BaileyGateSide.Left)]
    [InlineData(48, BaileyGateSide.Top)]
    public void CompactFoundingProvesTwoFullHomesWithoutBuildingOrReservingThem(int size, BaileyGateSide side)
    {
        var game = CompactFoundingGame();
        var bounds = new CellRect(16, 16, size, size);
        string before = SaveGameStore.Serialize(game);
        Assert.Null(game.SettlementPlacementError(bounds, side));
        var plots = game.SettlementFoundingHomePlots(bounds, side);
        Assert.Equal(2, plots.Count);
        Assert.All(plots, area => Assert.Equal(new CellRect(area.X, area.Y, 10, 10), area));
        Assert.DoesNotContain(plots[0].Cells(), plots[1].Contains);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        Assert.Equal(plots, game.SettlementFoundingHomePlots(bounds, side));
        var result = game.FoundSettlement(bounds, side);
        Assert.True(result.Success, result.Message);
        Assert.Equal(3, game.Map.BuildingFootprints.Count);
        Assert.Empty(game.ResidentialConstruction);
        Assert.Equal(0, game.Stats.Population);
        var home = game.Map.Content.Buildings.Get("Stone Home");
        Assert.Equal(8, home.Capacity);
        var hall = game.Map.BuildingFootprints.Values.Single(area => game.Map.BuildingAt(area.X, area.Y)!.Name == "Motte and Bailey");
        var steps = HallEntranceLayout.ForBuilding(game.Map, hall, game.Map.BuildingAt(hall.X, hall.Y)!);
        foreach (var area in plots)
        {
            Assert.All(area.Cells(), cell =>
            {
                Assert.Null(game.Map.BuildingAt(cell.X, cell.Y));
                Assert.Equal(ZoneType.None, game.Map.ZoneAt(cell.X, cell.Y));
                Assert.False(steps.Clearance.Contains(cell));
                Assert.False(game.Settlement!.FortificationReserved(cell));
            });
            Assert.Null(game.SettlementAccessError(area));
        }
        var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(bounds, restored.Settlement!.Bounds);
        Assert.Equal(8, restored.Map.Content.Buildings.Get("Stone Home").Capacity);
        Assert.Equal(3, restored.Map.BuildingFootprints.Count);
    }

    [Fact]
    public void LongNarrowEnclosureCanFitWithoutAReplacementFortyCellMinimum()
    {
        var game = CompactFoundingGame();
        var bounds = new CellRect(16, 16, 24, 80);
        Assert.Null(game.SettlementPlacementError(bounds));
        Assert.Equal(2, game.SettlementFoundingHomePlots(bounds).Count);
        var result = game.FoundSettlement(bounds);
        Assert.True(result.Success, result.Message);
        Assert.Empty(game.ResidentialConstruction);
    }

    [Fact]
    public void InsufficientJointHomeSpaceRejectsFoundingAtomicallyAndDirectTerrainChangesInvalidateFit()
    {
        var game = CompactFoundingGame();
        var cramped = new CellRect(16, 16, 24, 24);
        string before = SaveGameStore.Serialize(game);
        Assert.Contains("two complete 10x10", game.SettlementPlacementError(cramped)!);
        Assert.False(game.FoundSettlement(cramped).Success);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        var bounds = new CellRect(16, 16, 40, 40);
        Assert.Null(game.SettlementPlacementError(bounds));
        var plots = game.SettlementFoundingHomePlots(bounds);
        var cell = plots[0].Cells().First();
        game.Map.SetTerrain(cell.X, cell.Y, game.Map.Content.Terrains.Get("Water"));
        var changed = game.SettlementFoundingHomePlots(bounds);
        Assert.DoesNotContain(changed, area => area.Contains(cell));
    }

    [Fact]
    public void RegionalRoadsArePreservedAndCrossingRoadsStillRejectTheEnclosure()
    {
        var game = CompactFoundingGame();
        var bounds = new CellRect(16, 16, 40, 40);
        for (int y = 0; y < game.Map.Height; y++) game.Map.SetRoad(60, y, true);
        Assert.Null(game.SettlementPlacementError(bounds));
        Assert.True(game.FoundSettlement(bounds).Success);
        for (int y = 0; y < game.Map.Height; y++) Assert.True(game.Map.HasRoad(60, y));
        game = CompactFoundingGame();
        game.Map.SetRoad(30, 30, true);
        string before = SaveGameStore.Serialize(game);
        var failed = game.FoundSettlement(bounds);
        Assert.False(failed.Success);
        Assert.Contains("Roads cross", failed.Message);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        Assert.True(game.Map.HasRoad(30, 30));
    }

    [Fact]
    public void HousingPressureSeparatesResidentsCompletedSpareRoomAndBlockedPendingCapacity()
    {
        var game = CompactFoundingGame();
        Assert.True(game.FoundSettlement(new(16, 16, 40, 40)).Success);
        game.GrowthState = new(true, 0, 0, 0, 0, 0, 0);
        TestCity.Stamp(game, "Stone Home", new(80, 40), new Household(2, 2, 0));
        var pending = TestCity.Stamp(game, "Stone Home", new(100, 40));
        game.BeginResidentialConstruction(pending);
        game.Hero = new HeroState { X = 101, Z = 41, RallyX = 101, RallyZ = 41, Grounded = true };
        for (int day = 0; day < 4; day++) game.AdvanceDay();
        string before = SaveGameStore.Serialize(game);
        var pressure = game.HousingPressure();
        Assert.Equal(4, pressure.Residents);
        Assert.Equal(1, pressure.CompletedHomes);
        Assert.Equal(8, pressure.CompletedCapacity);
        Assert.Equal(4, pressure.CompletedSpareCapacity);
        Assert.Equal(0, pressure.UsableSpareCapacity);
        Assert.Equal(1, pressure.PendingHomes);
        Assert.Equal(8, pressure.PendingCapacity);
        Assert.Equal(1, pressure.BlockedPendingHomes);
        Assert.True(Assert.Single(pressure.Pending).Blocked);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        Assert.Equal(pressure.Residents, game.CreateSimulationSnapshot().HousingPressure().Residents);
        var restored = SaveGameStore.Deserialize(before).HousingPressure();
        Assert.Equal(pressure.PendingCapacity, restored.PendingCapacity);
        Assert.Equal(pressure.BlockedPendingHomes, restored.BlockedPendingHomes);
        Assert.Equal(pressure.Pending, restored.Pending);
    }

    [Theory]
    [InlineData(40, 1)]
    [InlineData(40, 42)]
    [InlineData(48, 1)]
    [InlineData(48, 42)]
    [InlineData(64, 1)]
    [InlineData(64, 42)]
    public void CompactHousingPressureTraceKeepsRealResidentsSeparateFromConstruction(int size, int seed)
    {
        var game = CompactFoundingGame(seed);
        var founded = game.FoundSettlement(new(16, 16, size, size));
        Assert.True(founded.Success, founded.Message);
        int planned = 0, pendingWithSpareDays = 0;
        for (int day = 0; day < 84; day++)
        {
            game.AdvanceDay();
            var pressure = game.HousingPressure();
            if (day % 7 == 0) planned = pressure.PlannedFamiliesThisWeek;
            if (pressure.PendingHomes > 0 && pressure.UsableSpareCapacity >= 3) pendingWithSpareDays++;
            Assert.Equal(game.Stats.Population, pressure.Residents);
            Assert.InRange(pressure.Residents, 0, pressure.CompletedCapacity);
            Assert.All(game.ResidentialConstruction.Keys, anchor => Assert.True(game.Map.HouseholdAt(anchor.X, anchor.Y).IsEmpty));
            if (day % 7 == 6)
                output.WriteLine($"size={size} seed={seed} day={day + 1} residents={pressure.Residents} " +
                    $"completed={pressure.CompletedHomes} spare={pressure.CompletedSpareCapacity} usable={pressure.UsableSpareCapacity} " +
                    $"pending={pressure.PendingHomes}/{pressure.PendingCapacity} blocked={pressure.BlockedPendingHomes} " +
                    $"plannedFamilies={planned} expectedFamilies={pressure.ExpectedFamiliesPerWeek:0.##} " +
                    $"movedInResidents={game.LastReport?.MovedIn ?? 0} familyAdmissionsThisWeek={game.LastReport?.NewHouseholds ?? 0} " +
                    $"pendingWithSpareDays={pendingWithSpareDays} " +
                    $"pendingStages={string.Join(",", pressure.Pending.Select(site => $"{site.Anchor}:{site.Progress:0.##}/{site.RemainingSeconds:0.##}s"))}");
        }
    }

    private static CityGame CompactFoundingGame(int seed = 42)
    {
        var game = TestCity.Flat(seed: seed, config: new GameConfig
        {
            MapWidth = 160, MapHeight = 128, StartingMoney = 1_000_000,
            StandardHousingPilot = true, HeroPrototype = true,
            FireIgnitionPerBuildingWeek = 0, RaidChancePerWeek = 0, FloodChancePerWeek = 0, OutbreakChancePerWeek = 0,
        }, rules: CityRules.Full);
        foreach (int cell in game.Map.RoadCells.ToArray())
            game.Map.SetRoad(cell % game.Map.Width, cell / game.Map.Width, false);
        game.Touch();
        return game;
    }
}
