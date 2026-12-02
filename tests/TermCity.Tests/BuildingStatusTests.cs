using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Tests;

public class BuildingStatusTests
{
    [Fact]
    public void LocationOmitsInspectionDetailsEvenWhenTheCellHasABuildingOrGrowthAdvice()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        var at = new Pos(30, 30);
        string location = CellInspector.Location(game, at);
        var well = game.Map.Content.Buildings.Get("Town Well");
        game.Map.SetBuildingFootprint(well, well.FootprintAt(at.X, at.Y));
        game.Touch();
        Assert.Equal($"({at.X},{at.Y}) {game.Map.TerrainAt(at.X, at.Y).Name}", location);
        Assert.Equal(location, CellInspector.Location(game, at));
        Assert.Contains("Town Well", CellInspector.Summary(game, at));
        Assert.Empty(CellInspector.Location(game, new(-1, -1)));
    }

    [Fact]
    public void BuildingsStayActiveAwayFromRoads()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        var building = game.Map.Content.Buildings.Get("Woodlot");
        Assert.True(game.PlaceBuilding(building, new(80, 5, 1, 1)).Success);
        var active = CellInspector.Status(game, new Pos(80, 5))!;
        Assert.Equal("Active", active.Text);
        Assert.Equal(Rgb.Hex(0x88ee99), active.Color);
        Assert.DoesNotContain("Active (", CellInspector.Summary(game, new Pos(80, 5)));
        Assert.True(game.PlaceBuilding(building, new(30, 5, 1, 1)).Success);
        var inactive = CellInspector.Status(game, new Pos(30, 5))!;
        Assert.Equal("Active", inactive.Text);
        Assert.Equal(Rgb.Hex(0x88ee99), inactive.Color);
    }

    [Fact]
    public void ReducedFundingIsYellowAndNoFundingIsRed()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        game.HighestMilestone = 250;
        Assert.True(game.PlaceBuilding(game.Map.Content.Buildings.Get("Fire Watch"), new(80, 5, 1, 1)).Success);
        game.Budget.SetFunding(ServiceKind.Fire, 0.5);
        game.Touch();
        Assert.Equal(Rgb.Hex(0xffe066), CellInspector.Status(game, new Pos(80, 5))!.Color);
        Assert.Equal($"{0.5:P0} funded", CellInspector.Status(game, new Pos(80, 5), concise: true)!.Text);
        game.Budget.SetFunding(ServiceKind.Fire, 0);
        game.Touch();
        Assert.Equal("Inactive: no funding", CellInspector.Status(game, new Pos(80, 5))!.Text);
        Assert.Equal(Rgb.Hex(0xff7777), CellInspector.Status(game, new Pos(80, 5))!.Color);
        Assert.Equal("Unfunded", CellInspector.Status(game, new Pos(80, 5), concise: true)!.Text);
    }

    [Theory]
    [InlineData(.9, "Near")]
    [InlineData(1.1, "At")]
    public void ConciseCapacityKeepsSeverityPercentageAndWarningColor(double load, string state)
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        var source = TestCity.Stamp(game, "Woodlot", new(80, 5));
        var woodlot = game.Map.BuildingAt(source.X, source.Y)!;
        var home = Assert.IsType<BuildingType>(game.Map.Content.Buildings.ForZone(ZoneType.Residential));
        int count = (int)Math.Ceiling(woodlot.Capacity * load / home.PowerUse);
        for (int index = 0; index < count; index++)
        {
            int x = 10 + index % 100, y = 30 + index / 100;
            game.Map.SetZone(x, y, ZoneType.Residential);
            game.Map.SetBuilding(x, y, home);
        }
        game.Touch();
        var at = new Pos(source.X, source.Y);
        var status = CellInspector.Status(game, at, concise: true)!;
        Assert.Equal($"{state} capacity ({game.Services.Workload(ServiceKind.Power):P0})", status.Text);
        Assert.Equal(Rgb.Hex(0xffe066), status.Color);
        Assert.Contains("Deliveries", CellInspector.Status(game, at)!.Text);
    }
}
