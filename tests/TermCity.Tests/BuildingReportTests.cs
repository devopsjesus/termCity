using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Tests;

public class BuildingReportTests
{
    [Fact]
    public void BuildingTableRetainsArrivalStateWithoutJourneyDurations()
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        var position = new Pos(80, 30);
        game.Map.SetZone(position.X, position.Y, ZoneType.Residential);
        game.Map.SetBuilding(position.X, position.Y, game.Map.Content.Buildings.ForZone(ZoneType.Residential));
        game.Touch();
        Assert.Equal("No fuel", BuildingReport.Build(game, position).Groups[0].Rows
            .Single(row => row[0].Text == "Status")[1].Text);
        Assert.True(game.PlaceBuilding(game.Map.Content.Buildings.Get("Woodlot"), new(80, 5, 1, 1)).Success);
        game.Touch();
        Assert.Contains("day journey", CellInspector.Status(game, position)!.Text);
        var report = BuildingReport.Build(game, position);
        Assert.DoesNotContain("day journey", report.Text);
        Assert.Contains("awaiting first arrival", report.Text);
        Assert.Equal("Fuel pending", report.Groups[0].Rows.Single(row => row[0].Text == "Status")[1].Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GranaryStatusWorksFromAnyFootprintCellAndShowsActualStorage(bool connected)
    {
        var game = TestCity.Flat(rules: CityRules.Full);
        game.HighestMilestone = 500;
        var granary = game.Map.Content.Buildings.Get("Granary");
        var position = connected ? new Pos(80, 15) : new Pos(30, 5);
        Assert.True(game.PlaceBuilding(granary, new(position.X, position.Y, 1, 1)).Success);
        var secondCell = position.Offset(1, 0);
        var session = new GameSession(game);
        session.ShowBuildingStatus(secondCell);
        Assert.Equal(BuildingReport.Title, session.Prompt!.Title);
        Assert.True(session.ClockSuspended);
        Assert.Contains("Active", session.Prompt.Text);
        var report = BuildingReport.Build(game, secondCell);
        var rows = report.Groups[0].Rows;
        Assert.Equal("4,000 grain measures",
            rows.Single(row => row[0].Text == "Active storage")[1].Text);
        Assert.Contains("City grain reserve", session.Prompt.Text);
        Assert.Contains("Import capacity", session.Prompt.Text);
        Assert.Contains("do not produce grain", session.Prompt.Text);
        session.SelectPrompt(1);
        Assert.Null(session.Prompt);
        Assert.False(game.Paused);
    }
}
