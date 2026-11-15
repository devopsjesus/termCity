using TermCity.Core.Persistence;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Tests;

public class ResidentialPlotTests
{
    [Fact]
    public void GrowthReservesSitesWithoutMovingResidentsIntoUnfinishedHomes()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        game.Designate(new(10, 5, 30, 15), ZoneType.Residential);
        game.AdvanceWeek();
        Assert.NotEmpty(game.ResidentialConstruction);
        Assert.Equal(0, game.Stats.Population);
        Assert.Equal(0, game.Stats.VacantHomes);
        Assert.Equal(0, game.Stats.Residential.Filled);
        Assert.Equal(0, game.Stats.ResidentialIncome);
        Assert.Equal(0, game.Services.Power.Demand);
        Assert.Equal(0, game.Services.Water.Demand);
        var sites = game.ResidentialConstruction.Keys.ToArray();
        game.AdvanceDay();
        Assert.All(sites, anchor => Assert.NotNull(game.ConstructionAt(anchor)));
        Assert.All(game.ResidentialConstruction.Values, site =>
        {
            Assert.Equal(site.Area, game.Map.BuildingFootprintAt(site.Anchor.X, site.Anchor.Y));
            Assert.Contains("Under construction", TermCity.Core.Rendering.CellInspector.Status(game, site.Anchor)!.Text);
        });
        TestCity.Advance(game, 5);
        Assert.True(game.Stats.Population > 0);
    }

    [Fact]
    public void ConstructionPauseSpeedAndCompletionUseSlowNormalizedSimulationTime()
    {
        var game = TestCity.Flat();
        var area = TestCity.Stamp(game, "Cottage", new(10, 10));
        game.BeginResidentialConstruction(area);
        game.Paused = true;
        game.Update(.5);
        Assert.Equal(0, Assert.Single(game.ResidentialConstruction.Values).Seconds);
        game.Paused = false;
        game.Speed = GameSpeed.Slow;
        game.Update(.5);
        Assert.Equal(.5, Assert.Single(game.ResidentialConstruction.Values).Seconds, 8);
        game.Speed = GameSpeed.Fast;
        game.Update(.5);
        double expected = .5 + .5 * game.Config.SlowSecondsPerWeek / game.Config.FastSecondsPerWeek;
        Assert.Equal(expected, Assert.Single(game.ResidentialConstruction.Values).Seconds, 8);
        while (game.ResidentialConstruction.Count > 0) game.Update(.5);
        Assert.Equal(0, game.Stats.VacantHomes);
        Assert.True(game.Stats.Population > 0);
    }

    [Fact]
    public void ConstructionSnapshotsAndSavesRetainProgressWithoutSharingMutableState()
    {
        var game = TestCity.Flat();
        var area = TestCity.Stamp(game, "Cottage", new(10, 10));
        game.BeginResidentialConstruction(area);
        game.Speed = GameSpeed.Slow;
        for (int i = 0; i < 15; i++) game.Update(.5);
        var original = Assert.Single(game.ResidentialConstruction.Values);
        var snapshot = game.CreateSimulationSnapshot();
        snapshot.Update(.5);
        Assert.Equal(original, Assert.Single(game.ResidentialConstruction.Values));
        Assert.NotEqual(original.Seconds, Assert.Single(snapshot.ResidentialConstruction.Values).Seconds);
        var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(original, Assert.Single(restored.ResidentialConstruction.Values));
        restored.Update(.5);
        Assert.Equal(original.Seconds + .5, Assert.Single(restored.ResidentialConstruction.Values).Seconds, 8);
    }

    [Fact]
    public void ConstructionStagePublicationDoesNotInvalidateEconomyOrCopyTheMap()
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 160, MapHeight = 96, SlowSecondsPerWeek = 700,
        });
        var area = TestCity.Stamp(game, "Cottage", new(10, 10));
        game.BeginResidentialConstruction(area);
        game.Speed = GameSpeed.Slow;
        var source = game.CreateSimulationSnapshot();
        int map = source.MapVersion, analysis = source.AnalysisVersion;
        var services = source.Services;
        for (int i = 0; i < 7; i++) source.Update(.5);
        Assert.True(source.ConstructionRevision > game.ConstructionRevision);
        Assert.Equal(map, source.MapVersion);
        Assert.Equal(analysis, source.AnalysisVersion);
        bool notified = false;
        game.Changed += () => notified = true;
        game.PublishSimulationSnapshot(source, [], copyMap: false);
        Assert.True(notified);
        Assert.Equal(source.ConstructionAt(new(area.X, area.Y)), game.ConstructionAt(new(area.X, area.Y)));
        Assert.Same(services, game.Services);
    }

    [Fact]
    public void ConstructionDoesNotRaiseSolidGeometryThroughTheFounder()
    {
        var game = TestCity.Flat();
        var area = TestCity.Stamp(game, "Cottage", new(10, 10));
        game.BeginResidentialConstruction(area);
        game.Speed = GameSpeed.Slow;
        game.Hero = new HeroState { X = 11, Z = 11, Y = 0 };
        // AdvanceDay avoids depending on a renderer collision packet in this lifecycle test.
        for (int i = 0; i < 4; i++) game.AdvanceDay();
        var held = Assert.Single(game.ResidentialConstruction.Values);
        Assert.True(held.Blocked);
        Assert.Equal(0, held.Step);
        game.Hero.X = 50;
        game.AdvanceDay();
        Assert.False(Assert.Single(game.ResidentialConstruction.Values).Blocked);
        Assert.True(Assert.Single(game.ResidentialConstruction.Values).Step > held.Step);
    }

    [Fact]
    public void DemolitionCannotLeaveAConstructionSiteThatLaterReappears()
    {
        var game = TestCity.Flat();
        var area = TestCity.Stamp(game, "Cottage", new(10, 10));
        game.BeginResidentialConstruction(area);
        Assert.True(game.Demolish(area).Success);
        Assert.Empty(game.ResidentialConstruction);
        game.Update(.5);
        Assert.Empty(game.ResidentialConstruction);
        TestCity.Advance(game, 3);
        Assert.Null(game.Map.BuildingAt(area.X, area.Y));
    }

    [Fact]
    public void InvalidSavedConstructionCannotOccupyACompletedHome()
    {
        var game = TestCity.Flat();
        var area = TestCity.Stamp(game, "Cottage", new(10, 10), new Household(2, 1, 0));
        var type = game.Map.BuildingAt(area.X, area.Y)!;
        Assert.Throws<InvalidDataException>(() => game.RestoreResidentialConstruction(
            [new(new(area.X, area.Y), area, type.Id, 0, 30)]));
    }

    [Fact]
    public void FullRulesResidentialClickReservesACompletePlotIncludingAtTheMapEdge()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        var session = new GameSession(game, showGuide: false);
        session.PlaceCursor(new(game.Map.Width - 5, game.Map.Height - 5));
        Assert.True(session.Zone(ZoneType.Residential).Success);
        Assert.Equal(new CellRect(game.Map.Width - 5, game.Map.Height - 5, 5, 5),
            Assert.Single(game.VacantPlots(ZoneType.Residential)));
    }

    [Fact]
    public void NarrowResidentialStripsExplainMissingSpaceInsteadOfSqueezingHomes()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        Assert.True(game.Designate(new(10, 19, 20, 1), ZoneType.Residential).Success);
        Assert.Empty(game.VacantPlots(ZoneType.Residential));
        Assert.Equal(GrowthStatus.NeedsSpace, GrowthDiagnostics.ForZone(game, ZoneType.Residential).Status);
        TestCity.Advance(game, 8);
        Assert.Empty(game.Map.BuildingFootprints);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    public void FullRulesHomesUseMostlyMinimumPlotsWithHorizontalVarietyAndRoundTrip(int seed)
    {
        var game = TestCity.Flat(seed: seed, rules: CityRules.Full);
        Assert.True(game.Designate(new(10, 5, 40, 15), ZoneType.Residential).Success);
        var fuel = game.Map.Content.Buildings.Get("Woodlot");
        game.Map.SetBuildingFootprint(fuel, fuel.FootprintAt(52, 5));
        var water = game.Map.Content.Buildings.Get("Town Well");
        game.Map.SetBuildingFootprint(water, water.FootprintAt(52, 15));
        game.Designate(new(10, 31, 40, 5), ZoneType.Commercial);
        game.Designate(new(60, 31, 20, 5), ZoneType.Industrial);
        game.Touch();
        TestCity.Advance(game, 16);
        var plots = game.Map.BuildingFootprints.Values.Where(area =>
            game.Map.BuildingAt(area.X, area.Y)!.Zone == ZoneType.Residential).ToArray();
        Assert.NotEmpty(plots);
        Assert.All(plots, area =>
        {
            Assert.InRange(area.Width, 5, 10);
            Assert.InRange(area.Height, 5, 10);
        });
        Assert.True(plots.Count(area => area.Area == 25) > plots.Length / 2);
        Assert.True(plots.Select(area => (area.Width, area.Height)).Distinct().Count() > 1);
        var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(plots.OrderBy(area => area.Y).ThenBy(area => area.X),
            restored.Map.BuildingFootprints.Values.Where(area =>
                restored.Map.BuildingAt(area.X, area.Y)!.Zone == ZoneType.Residential).OrderBy(area => area.Y).ThenBy(area => area.X));
    }

    [Fact]
    public void FullRulesHomesFitTheMinimumWhenNoLargerPlotFits()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        var area = new CellRect(10, 10, 5, 5);
        Assert.True(game.Designate(area, ZoneType.Residential).Success);
        TestCity.Advance(game, 8);
        Assert.Equal(area, Assert.Single(game.Map.BuildingFootprints.Values));
    }

    [Fact]
    public void ExpandedHomesRoundTripWithoutChangingTheirCapacity()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        var area = new CellRect(10, 25, 20, 20);
        var cottage = game.Map.Content.Buildings.Get("Cottage");
        game.Designate(area, ZoneType.Residential);
        game.Map.SetBuildingFootprint(cottage, area);
        game.Touch();
        var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(area, Assert.Single(restored.Map.BuildingFootprints.Values));
        Assert.Equal(cottage.Capacity, restored.Map.BuildingAt(area.Right, area.Bottom)!.Capacity);
    }

    [Fact]
    public void PreScaleNarrowHomeLayoutsAreRejectedRatherThanSilentlyExpanded()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        var area = new CellRect(10, 19, 2, 1);
        game.Designate(area, ZoneType.Residential);
        game.Map.SetBuildingFootprint(game.Map.Content.Buildings.Get("Cottage"), area);
        game.Touch();
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(SaveGameStore.Serialize(game)));
    }
}
