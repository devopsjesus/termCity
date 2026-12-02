using TermCity.Core.Roads;
using TermCity.Core.Persistence;
using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Tests;

public class SessionFeatureTests
{
    [Fact]
    public void CompletedWeeksDoNotReplaceBottomBarFeedbackWithRecurringSummaries()
    {
        var session = Session();
        session.SetMessage("");
        session.Game.AdvanceWeek();
        session.Game.AdvanceWeek();
        Assert.Equal("", session.Message);
        Assert.NotNull(session.Game.LastReport);
        session.ShowReport();
        Assert.Contains(session.Prompt!.Tabs!, tab => tab.Title == "Population" &&
            tab.Text.Contains("LAST COMPLETED WEEK", StringComparison.Ordinal));
    }

    [Fact]
    public void DisabledQuitConfirmationQuitsImmediatelyWithoutOpeningPrompt()
    {
        var session = new GameSession(TestCity.Flat()) { ConfirmQuit = false };
        bool quit = false;
        session.QuitRequested += () => quit = true;
        session.RequestQuit();
        Assert.True(quit);
        Assert.Null(session.Prompt);
    }

    private static GameSession Session() => new(TestCity.Flat(),
        Path.Combine(Path.GetTempPath(), "termcity-session-" + Guid.NewGuid().ToString("N") + ".json"));

    [Fact]
    public void RenamingIsBoundedPersistedAndMarksTheCityDirty()
    {
        var session = Session();
        string initial = session.Game.CityName;
        Assert.True(CityGame.IsValidCityName(initial));
        Assert.Equal(initial, TestCity.Flat().CityName);
        string snapshot = SaveGameStore.Serialize(session.Game);
        Assert.False(session.Game.RenameCity(new string('X', 17)).Success);
        Assert.False(session.Game.RenameCity("").Success);
        Assert.False(session.Game.RenameCity("Bad\nName").Success);
        Assert.False(session.Game.RenameCity("\uD800").Success);
        Assert.Equal(snapshot, SaveGameStore.Serialize(session.Game));
        Assert.True(session.QuickSave());
        Assert.False(session.HasUnsavedChanges);
        int mapVersion = session.Game.MapVersion;
        Assert.True(session.Game.RenameCity("1234567890123456").Success);
        Assert.True(session.HasUnsavedChanges);
        Assert.Equal(mapVersion, session.Game.MapVersion);
        Assert.Equal("1234567890123456", SaveGameStore.Deserialize(SaveGameStore.Serialize(session.Game)).CityName);
        File.Delete(session.SavePath);
    }

    [Fact]
    public void PreviewDoesNotSpendOrAdvanceAndConfirmationCanBeUndone()
    {
        var session = Session();
        session.BeginDrag(new Pos(10, 18));
        session.UpdateDrag(new Pos(12, 18));
        session.EndSelection();
        string before = SaveGameStore.Serialize(session.Game);
        session.PreviewRoad();
        Assert.Equal(3, session.Preview!.Quote.Cells);
        Assert.Equal(1_500, session.Preview.Quote.Cost);
        session.Update(0.5);
        Assert.Equal(before, SaveGameStore.Serialize(session.Game));
        Assert.True(session.ConfirmPreview().Success);
        Assert.Equal(48_500, session.Game.Money);
        Assert.True(session.RoadToolActive);
        Assert.NotNull(session.Preview);
        session.Game.Paused = true;
        session.RequestUndo();
        Assert.True(session.Game.Paused);
        Assert.Contains("entire city", session.Prompt!.Text);
        session.SelectPrompt(0);
        session.Game.Paused = false;
        Assert.Equal(before, SaveGameStore.Serialize(session.Game));
        Assert.False(session.CanUndo);
    }

    [Fact]
    public void BlockedBridgePreviewHasNoBuildableCellsAndCanBeCancelled()
    {
        var session = Session();
        var game = session.Game;
        game.Map.SetTerrain(11, 18, game.Map.Content.Terrains.Get("Water"));
        game.Designate(CellRect.Single(new Pos(12, 18)), ZoneType.Residential);
        session.BeginDrag(new Pos(10, 18));
        session.UpdateDrag(new Pos(13, 18));
        session.EndSelection();
        session.PreviewRoad();
        var preview = session.Preview!;
        Assert.Equal(new Quote(0, 0, 4), preview.Quote);
        Assert.False(preview.IsValid(game, 10, 18));
        Assert.False(preview.IsValid(game, 11, 18));
        Assert.False(preview.IsValid(game, 12, 18));
        var result = session.ConfirmPreview();
        Assert.False(result.Success);
        Assert.Contains("Bridge crossing blocked", result.Message);
        Assert.False(game.Map.HasRoad(10, 18));
        Assert.False(game.Map.HasRoad(11, 18));
        Assert.False(game.Map.HasRoad(13, 18));
        session.CancelPreview();
        Assert.Null(session.Preview);
        Assert.Equal(50_000, game.Money);
    }

    [Fact]
    public void FailedConfirmationKeepsPreviewAndSurfacesError()
    {
        var session = Session();
        session.Game.Money = 1;
        session.PlaceCursor(new Pos(10, 18));
        session.PreviewRoad();
        Assert.False(session.ConfirmPreview().Success);
        Assert.NotNull(session.Preview);
        Assert.Equal(MessageKind.Error, session.MessageKind);
        Assert.Contains("Not enough gold", session.Message);
        Assert.False(session.CanUndo);
    }

    [Fact]
    public void BuildingPlacementIgnoresSelectionMovesAndSupportsUndo()
    {
        var session = Session();
        var game = session.Game;
        var building = game.Map.Content.Buildings.Register(new BuildingType
        {
            Name = "Shrine",
            Glyphs = ["X"],
            Foreground = Rgb.Hex(0xffffff),
            Cost = 1_000,
            PlayerPlaceable = true,
        });
        game.Map.SetTerrain(15, 10, game.Map.Content.Terrains.Get("Hill"));
        game.Touch();
        session.BeginDrag(new Pos(10, 10));
        session.UpdateDrag(new Pos(11, 10));
        session.EndSelection();
        string before = SaveGameStore.Serialize(game);
        session.PreviewBuilding(building);
        Assert.Null(session.Selection);
        Assert.Equal(new CellRect(11, 10, 5, 5), session.Preview!.Area);
        Assert.Equal(new Quote(25, 1_020, 0), session.Preview.Quote);
        session.MoveCursor(-1, 0);
        Assert.Equal(new CellRect(10, 10, 5, 5), session.Preview.Area);
        Assert.Null(session.BuildingPlacementError);
        Assert.Equal(50_000, game.Money);
        Assert.True(session.ConfirmPreview().Success);
        Assert.Equal(49_000, game.Money);
        Assert.Same(building, game.Map.BuildingAt(10, 10));
        session.Game.Paused = true;
        session.RequestUndo();
        session.SelectPrompt(0);
        session.Game.Paused = false;
        Assert.Equal(before, SaveGameStore.Serialize(session.Game));
    }

    [Fact]
    public void BuildingPlacementExplainsWhyTheCurrentFootprintIsBlocked()
    {
        var session = Session();
        var building = session.Game.Map.Content.Buildings.Get("Town Well");
        session.Game.Map.SetRoad(10, 18, session.Game.Map.Content.Roads.Default);
        session.Game.Touch();
        session.PlaceCursor(new Pos(10, 18));

        session.PreviewBuilding(building);

        Assert.True(session.BuildingToolActive);
        Assert.Contains("road blocks", session.BuildingPlacementError);
        Assert.False(session.ConfirmPreview().Success);
        Assert.NotNull(session.Preview);
    }

    [Theory]
    [InlineData("Woodlot")]
    [InlineData("Town Well")]
    [InlineData("Aqueduct")]
    public void RemoteUtilitiesOperateWithoutRoadWarnings(string name)
    {
        var session = new GameSession(TestCity.Flat(config: new GameConfig(), rules: CityRules.Full));
        var game = session.Game;
        var type = game.Map.Content.Buildings.Get(name);
        game.Map.SetTerrain(29, 5, game.Map.Content.Terrains.Get("Water"));
        game.Touch();
        session.PlaceCursor(new Pos(30, 5));
        int money = game.Money;
        session.PreviewBuilding(type);

        Assert.Null(session.BuildingPlacementError);
        Assert.Null(session.BuildingPlacementWarning);
        Assert.Equal(money, game.Money);
        var placed = session.ConfirmPreview();
        Assert.True(placed.Success, placed.Message);
        Assert.DoesNotContain("Warning:", placed.Message);
        Assert.Equal(MessageKind.Success, session.MessageKind);
        Assert.Equal(1, game.Services.ActiveCounts[(int)type.Service]);
        Assert.Contains("Active", CellInspector.Summary(game, new Pos(30, 5)));

        var road = game.BuildRoad(new CellRect(30, 7, 1, 14));
        Assert.True(road.Success, road.Message);
        Assert.Equal(1, game.Services.ActiveCounts[(int)type.Service]);
        Assert.Null(game.BuildingPlacementWarning(type, game.Map.BuildingFootprintAt(30, 5)));
        Assert.Contains("Active", CellInspector.Summary(game, new Pos(30, 5)));
    }

    [Fact]
    public void ConnectedUtilitiesPlaceWithoutAnInactiveWarning()
    {
        var session = new GameSession(TestCity.Flat(config: new GameConfig(), rules: CityRules.Full));
        session.PlaceCursor(new Pos(10, 10));
        var type = session.Game.Map.Content.Buildings.Get("Woodlot");
        session.PreviewBuilding(type);
        Assert.Null(session.BuildingPlacementWarning);
        Assert.True(session.ConfirmPreview().Success);
        Assert.Equal(MessageKind.Success, session.MessageKind);
        Assert.DoesNotContain("Warning:", session.Message);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(0)]
    [InlineData(1)]
    public void RoadToolDrawsStraightLinesAtEveryZoom(int zoom)
    {
        var session = Session();
        session.SetZoom(zoom);
        session.PlaceCursor(new Pos(10, 18));
        session.BeginRoadLine();
        session.UpdateDrag(new Pos(15, 18));
        Assert.Equal(new CellRect(10, 18, 6, 1), session.Preview!.Area);
        session.UpdateDrag(new Pos(10, 13));
        Assert.Equal(new CellRect(10, 13, 1, 6), session.Preview.Area);
        Assert.True(session.ConfirmPreview().Success);
        Assert.Equal(6, session.Game.Map.RoadCells.Count(i => i % session.Game.Map.Width == 10 && i / session.Game.Map.Width < 20));
        Assert.True(session.RoadToolActive);
        Assert.NotNull(session.Preview);
        session.CancelPreview();
        Assert.False(session.RoadToolActive);
    }

    [Fact]
    public void RoadToolDrawsLinesAtAnyAngle()
    {
        var session = Session();
        session.PlaceCursor(new Pos(10, 10));
        session.BeginRoadLine();
        session.UpdateDrag(new Pos(16, 13));
        var preview = session.Preview!;
        Assert.Equal(new CellRect(10, 10, 7, 4), preview.Area);
        Assert.Equal(10, preview.Cells!.Count);
        Assert.Equal(10, preview.Quote.Cells);
        Assert.True(session.ConfirmPreview().Success);
        var map = session.Game.Map;
        Assert.Equal(10, map.RoadCells.Count(i => preview.Cells.Contains(new Pos(i % map.Width, i / map.Width))));
        Assert.False(map.HasRoad(10, 13));
        Assert.False(map.HasRoad(16, 10));
    }

    [Theory]
    [InlineData("Dirt Track")]
    [InlineData("Cobbled Road")]
    [InlineData("King's Road")]
    public void RoadPlacementRetainsTheSelectedTypeAndReanchorsUntilCancelled(string name)
    {
        var session = Session();
        var type = session.Game.Map.Content.Roads.Get(name);
        session.PlaceCursor(new(10, 10));
        session.BeginRoadLine(type);
        session.UpdateDrag(new(18, 10));
        int cost = session.Preview!.Quote.Cost;
        Assert.True(session.ConfirmPreview().Success);
        Assert.True(session.RoadToolActive);
        Assert.Same(type, session.Preview!.Road);
        Assert.Equal(new CellRect(18, 10, 1, 1), session.Preview.Area);
        session.UpdateDrag(new(26, 10));
        Assert.Equal(new CellRect(18, 10, 9, 1), session.Preview.Area);
        cost += session.Preview.Quote.Cost;
        Assert.True(session.ConfirmPreview().Success);
        Assert.Equal(50_000 - cost, session.Game.Money);
        Assert.True(session.RoadToolActive);
        Assert.All(Enumerable.Range(10, 17), x => Assert.Same(type, session.Game.Map.RoadTypeAt(x, 10)));
        session.CancelPreview();
        Assert.False(session.RoadToolActive);
        Assert.Null(session.Preview);
        Assert.Equal(17, session.Game.Map.RoadCells.Count(i => i / session.Game.Map.Width == 10));
    }

    [Fact]
    public void FailedRoadStrokeDoesNotSpendOrExitTheSelectedTool()
    {
        var session = Session();
        session.PlaceCursor(new(10, 10));
        var type = session.Game.Map.Content.Roads.Get(DefaultRoads.CobbledName);
        session.Game.Map.SetZone(10, 10, ZoneType.Residential);
        session.Game.Touch();
        session.BeginRoadLine(type);
        int money = session.Game.Money;
        Assert.False(session.ConfirmPreview().Success);
        Assert.Equal(money, session.Game.Money);
        Assert.True(session.RoadToolActive);
        Assert.Same(type, session.Preview!.Road);
        session.BeginDrag(new(20, 10));
        session.UpdateDrag(new(26, 10));
        Assert.True(session.ConfirmPreview().Success);
        Assert.True(session.RoadToolActive);
        session.CancelPreview();
    }

    [Fact]
    public void SteepRoadRejectionIsExplainedInThePreviewAndKeepsTheToolActive()
    {
        var session = Session();
        var map = session.Game.Map;
        map.SetPreviewElevationProfile(TerrainElevationProfile.Triple);
        foreach (var cell in new CellRect(40, 40, 11, 21).Cells())
            map.SetTerrain(cell.X, cell.Y, map.Content.Terrains.Get("Hill"));
        session.Game.Touch();
        session.PlaceCursor(new(30, 50));
        session.BeginRoadLine();
        session.UpdateDrag(new(60, 50));
        Assert.Contains("grade exceeds 20%", session.Preview!.Name);
        Assert.Equal(0, session.Preview.Quote.Cells);
        Assert.Empty(session.Preview.ValidCells!);
        int money = session.Game.Money;
        var result = session.ConfirmPreview();
        Assert.False(result.Success);
        Assert.Contains("grade exceeds 20%", result.Message);
        Assert.Equal(money, session.Game.Money);
        Assert.True(session.RoadToolActive);
        Assert.All(Enumerable.Range(30, 31), x => Assert.False(map.HasRoad(x, 50)));
    }

    [Fact]
    public void ParallelRoadRejectionIsExplainedInTheLivePreviewAndKeepsTheToolActive()
    {
        var session = Session();
        Assert.True(session.Game.BuildRoad(new CellRect(10, 8, 20, 1)).Success);
        session.PlaceCursor(new(12, 9));
        session.BeginRoadLine();
        session.UpdateDrag(new(25, 9));
        Assert.Equal(0, session.Preview!.Quote.Cells);
        Assert.Contains("alongside", session.Preview.Name);
        int money = session.Game.Money;
        Assert.False(session.ConfirmPreview().Success);
        Assert.Equal(money, session.Game.Money);
        Assert.True(session.RoadToolActive);
        session.CancelPreview();
    }

    [Fact]
    public void RoadToolSnapsBothVisibleHighwayHalvesToTheActualLogicalJoin()
    {
        var session = Session();
        var map = session.Game.Map;
        var highway = map.Content.Roads.Get(DefaultRoads.KingsRoadName);
        for (int x = 10; x <= 35; x++) map.SetRoad(x, 10, highway);
        session.Game.Touch();
        session.PlaceCursor(new(20, 11));
        session.BeginRoadLine();
        Assert.Equal(new Pos(20, 10), session.Cursor);
        session.UpdateDrag(new(20, 17));
        Assert.True(session.ConfirmPreview().Success);
        Assert.True(session.RoadToolActive);
        session.CancelPreview();
        Assert.Equal(new Pos(20, 17), session.Cursor);
        session.SelectCell(new(25, 11));
        Assert.Equal(new Pos(25, 11), session.Cursor);
    }

    [Fact]
    public void KeyboardEndpointCanMovePastBothHighwayHalvesWithoutGettingStuck()
    {
        var session = Session();
        var highway = session.Game.Map.Content.Roads.Get(DefaultRoads.KingsRoadName);
        for (int x = 10; x <= 35; x++) session.Game.Map.SetRoad(x, 10, highway);
        session.Game.Touch();
        session.PlaceCursor(new(20, 10));
        session.BeginRoadLine();
        session.MoveCursor(0, 1);
        Assert.Equal(new Pos(20, 11), session.Cursor);
        session.MoveCursor(0, 1);
        Assert.Equal(new Pos(20, 12), session.Cursor);
        Assert.True(session.Preview!.Quote.Cells > 0);
        session.CancelPreview();
    }

    [Fact]
    public void UndoWhileBuildingRestoresTheLastStrokeAndResumesTheSameRoadType()
    {
        var session = Session();
        session.Game.Paused = true;
        var type = session.Game.Map.Content.Roads.Get(DefaultRoads.CobbledName);
        session.PlaceCursor(new(10, 10));
        session.BeginRoadLine(type);
        session.UpdateDrag(new(15, 10));
        Assert.True(session.ConfirmPreview().Success);
        session.UpdateDrag(new(20, 10));
        Assert.True(session.ConfirmPreview().Success);
        Assert.Equal(2, session.UndoCount);
        session.RequestUndo();
        Assert.Equal("Undo last action", session.Prompt!.Title);
        session.SelectPrompt(0);
        Assert.True(session.RoadToolActive);
        Assert.Equal(type.Name, session.Preview!.Road!.Name);
        Assert.False(session.Game.Map.HasRoad(20, 10));
        Assert.True(session.Game.Map.HasRoad(15, 10));
        Assert.Equal(1, session.UndoCount);
        session.CancelPreview();
        Assert.Null(session.Prompt);
    }

    [Fact]
    public void LineCellsJoinEdgeToEdgeAtEveryAngle()
    {
        foreach (var (a, b) in new[]
        {
            (new Pos(3, 3), new Pos(3, 3)), (new Pos(3, 3), new Pos(9, 4)), (new Pos(9, 4), new Pos(3, 3)),
            (new Pos(3, 3), new Pos(8, 12)), (new Pos(8, 12), new Pos(3, 3)), (new Pos(5, 5), new Pos(11, 11)),
            (new Pos(5, 5), new Pos(0, 9)), (new Pos(5, 5), new Pos(5, 0)),
        })
        {
            var line = CellLines.Between(a, b);
            Assert.Equal(a, line[0]);
            Assert.Equal(b, line[^1]);
            Assert.Equal(Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + 1, line.Count);
            for (int i = 1; i < line.Count; i++)
            {
                Assert.Equal(1, Math.Abs(line[i].X - line[i - 1].X) + Math.Abs(line[i].Y - line[i - 1].Y));
            }
        }
    }

    [Fact]
    public void RoadLineRejectsWideningThroughBlockedClearanceAtomically()
    {
        var session = Session();
        var game = session.Game;
        game.Map.SetZone(11, 18, ZoneType.Residential);
        game.Map.SetRoad(12, 18, game.DefaultRoad);
        game.Touch();
        session.PlaceCursor(new Pos(10, 18));
        session.BeginRoadLine(game.Map.Content.Roads.Get(DefaultRoads.CobbledName));
        session.UpdateDrag(new Pos(12, 18));
        Assert.Equal(new Quote(0, 0, 3), session.Preview!.Quote);
        Assert.False(session.ConfirmPreview().Success);
        Assert.False(game.Map.HasRoad(10, 18));
        Assert.Equal(game.DefaultRoad, game.Map.RoadTypeAt(12, 18));
    }

    [Fact]
    public void ExistingRoadCellsAreSkippedButAreNotGapsInALine()
    {
        var session = Session();
        session.Game.Map.SetRoad(11, 18, session.Game.DefaultRoad);
        session.Game.Touch();
        session.PlaceCursor(new Pos(10, 18));
        session.BeginRoadLine();
        session.UpdateDrag(new Pos(12, 18));
        Assert.Equal(new Quote(2, 1_000, 1), session.Preview!.Quote);
        Assert.DoesNotContain("gaps", session.Preview.Name);
    }

    [Fact]
    public void DemolitionPreviewAndUndoRestoreHighwaysFeaturesAndHouseholds()
    {
        var session = Session();
        var game = session.Game;
        FillHomes(game, 1);
        game.Map.SetFeature(1, 21, game.Map.Content.Features.Get("Tree"));
        game.Touch();
        session.BeginDrag(new Pos(0, 20));
        session.UpdateDrag(new Pos(1, 21));
        session.EndSelection();
        string before = SaveGameStore.Serialize(game);
        session.PreviewDemolish();
        Assert.Equal(4, session.Preview!.Quote.Cells);
        Assert.True(session.ConfirmPreview().Success);
        session.Game.Paused = true;
        session.RequestUndo();
        session.SelectPrompt(0);
        session.Game.Paused = false;
        Assert.Equal(before, SaveGameStore.Serialize(session.Game));
    }

    [Fact]
    public void UndoRequiresPauseAndRetainsOlderActionsUntilPaused()
    {
        var session = Session();
        session.PlaceCursor(new Pos(10, 18));
        Assert.True(session.BuildRoad().Success);
        for (int i = 0; i < 7; i++) session.Game.AdvanceDay();
        Assert.False(session.CanUndo);
        session.Game.Update(0.1);
        Assert.False(session.CanUndo);
        session.RequestUndo();
        Assert.Null(session.Prompt);
        Assert.False(session.Game.Paused);
        Assert.Equal(MessageKind.Error, session.MessageKind);
        session.TogglePause();
        Assert.True(session.CanUndo);
        session.RequestUndo();
        session.SelectPrompt(0);
        Assert.Equal(0, session.Game.Week);
        Assert.Equal(0, session.Game.Day);
        Assert.True(session.Game.Paused);
        Assert.False(session.Game.Map.HasRoad(10, 18));
    }

    [Fact]
    public void CancellingUndoKeepsCityIntactAndPaused()
    {
        var session = Session();
        session.PlaceCursor(new Pos(10, 18));
        session.BuildRoad();
        session.Game.Paused = true;
        session.RequestUndo();
        session.SelectPrompt(1);
        Assert.True(session.Game.Paused);
        Assert.True(session.Game.Map.HasRoad(10, 18));
        Assert.True(session.CanUndo);
    }

    [Fact]
    public void FailedActionsDoNotReplaceTheUndoSnapshot()
    {
        var session = Session();
        session.PlaceCursor(new Pos(10, 18));
        session.BuildRoad();
        Assert.False(session.BuildRoad().Success);
        session.Game.Paused = true;
        session.RequestUndo();
        session.SelectPrompt(0);
        Assert.Equal(50_000, session.Game.Money);
        Assert.False(session.Game.Map.HasRoad(10, 18));
    }

    [Fact]
    public void MidweekRestorePreservesPlansReportsRandomnessAndCustomTiming()
    {
        var session = new GameSession(TestCity.Flat(config: new GameConfig { SlowSecondsPerWeek = 14 }));
        session.Game.Designate(new CellRect(0, 21, 30, 1), ZoneType.Residential);
        session.Game.AdvanceWeek();
        for (int i = 0; i < 3; i++) session.Game.AdvanceDay();
        session.Game.Update(0.1);
        string before = SaveGameStore.Serialize(session.Game);
        var control = SaveGameStore.Deserialize(before);
        session.PlaceCursor(new Pos(50, 18));
        session.BuildRoad();
        session.Game.AdvanceWeek();
        session.Game.Paused = true;
        session.RequestUndo();
        session.SelectPrompt(0);
        session.Game.Paused = false;
        Assert.Equal(before, SaveGameStore.Serialize(session.Game));
        session.Game.AdvanceWeek();
        control.AdvanceWeek();
        Assert.Equal(SaveGameStore.Serialize(control), SaveGameStore.Serialize(session.Game));
    }

    [Fact]
    public void RotatingAutosavesRetainThreeStatesWithoutOverwritingQuickSave()
    {
        using var files = new SaveFiles();
        var session = files.Session();
        Assert.True(session.QuickSave());
        string manual = File.ReadAllText(session.SavePath);
        for (int i = 1; i <= 4; i++)
        {
            session.Game.Money = i;
            session.Game.Touch();
            Assert.True(session.Autosave());
        }

        Assert.Equal(4, SaveGameStore.Load(session.AutosavePath(1)).Money);
        Assert.Equal(3, SaveGameStore.Load(session.AutosavePath(2)).Money);
        Assert.Equal(2, SaveGameStore.Load(session.AutosavePath(3)).Money);
        Assert.Equal(manual, File.ReadAllText(session.SavePath));
        Assert.True(session.LoadFrom(session.AutosavePath(2)));
        Assert.True(session.Game.Paused);
        Assert.Equal(3, session.Game.Money);
        Assert.False(session.CanUndo);
    }

    [Fact]
    public async Task AutosaveRunsAfterSixtySecondsAndSkipsUnchangedPausedCity()
    {
        using var files = new SaveFiles();
        var session = files.Session();
        session.Game.Paused = true;
        session.Update(59);
        Assert.False(File.Exists(session.AutosavePath(1)));
        session.Update(1);
        Assert.True(session.BackgroundAutosavePending);
        await session.WaitForAutosaveAsync();
        Assert.True(File.Exists(session.AutosavePath(1)));
        session.Update(60);
        await session.WaitForAutosaveAsync();
        Assert.False(File.Exists(session.AutosavePath(2)));
        session.Game.Money--;
        session.Game.Touch();
        session.Update(60);
        await session.WaitForAutosaveAsync();
        Assert.True(File.Exists(session.AutosavePath(2)));
    }

    [Fact]
    public async Task QuickSaveIncludesOrderedSimulationInputsThatHaveNotYetPublished()
    {
        using var files = new SaveFiles();
        await using var session = files.Session();
        session.Game.Paused = false;
        var serial = session.Game.CreateSimulationSnapshot();
        for (int step = 0; step < 4; step++)
        {
            session.UpdateResponsive(.05);
            serial.Update(.05);
        }
        Assert.True(session.HasUnsavedChanges);
        Assert.True(session.QuickSave());
        Assert.False(session.BackgroundSimulationPending);
        Assert.Equal(0, session.PendingSimulationSeconds);
        Assert.False(session.HasUnsavedChanges);
        Assert.Equal(SaveGameStore.Serialize(serial), SaveGameStore.Serialize(SaveGameStore.Load(session.SavePath)));
    }

    [Fact]
    public async Task BackgroundAutosaveCapturesOneConsistentStateAndRotatesLaterChanges()
    {
        using var files = new SaveFiles();
        await using var session = files.Session();
        session.Game.Paused = true;
        session.Game.Money = 100;
        session.Game.Touch();
        session.Update(60);
        session.Game.Money = 200;
        session.Game.Touch();
        await session.WaitForAutosaveAsync();
        Assert.Equal(100, SaveGameStore.Load(session.AutosavePath(1)).Money);
        Assert.Equal(200, session.Game.Money);
        session.Update(60);
        Assert.True(session.BackgroundAutosavePending);
        await session.WaitForAutosaveAsync();
        Assert.Equal(200, SaveGameStore.Load(session.AutosavePath(1)).Money);
        Assert.Equal(100, SaveGameStore.Load(session.AutosavePath(2)).Money);
        Assert.Empty(Directory.GetFiles(files.DirectoryPath, "*.pending*"));
    }

    [Fact]
    public async Task BackgroundAutosaveFailureIsVisibleAndPreservesTheNewestBackup()
    {
        using var files = new SaveFiles();
        await using var session = files.Session();
        session.Game.Paused = true;
        Assert.True(session.Autosave());
        session.Game.Money = 42;
        Assert.True(session.Autosave());
        string newest = File.ReadAllText(session.AutosavePath(1));
        string blocker = session.AutosavePath(3);
        Directory.CreateDirectory(blocker);
        try
        {
            session.Game.Money = 43;
            session.Game.Touch();
            session.Update(60);
            await session.WaitForAutosaveAsync();
            Assert.Equal(MessageKind.Error, session.MessageKind);
            Assert.Contains("Autosave failed", session.Message);
            Assert.Equal(newest, File.ReadAllText(session.AutosavePath(1)));
            Assert.Empty(Directory.GetFiles(files.DirectoryPath, "*.pending*"));
        }
        finally { Directory.Delete(blocker); }
    }

    [Fact]
    public void SaveFailuresPreventContinuationAndAreVisible()
    {
        using var files = new SaveFiles();
        string blocker = Path.Combine(files.DirectoryPath, "blocked");
        File.WriteAllText(blocker, "not a directory");
        var session = new GameSession(TestCity.Flat(), Path.Combine(blocker, "quicksave.json"));
        bool quit = false;
        session.QuitRequested += () => quit = true;
        session.RequestQuit();
        session.SelectPrompt(0);
        Assert.False(quit);
        Assert.NotNull(session.Prompt);
        Assert.Equal(MessageKind.Error, session.MessageKind);
        Assert.Contains("Save failed", session.Message);
        Assert.False(session.Autosave());
        Assert.Contains("Autosave failed", session.Message);
    }

    [Fact]
    public void RotationFailureDoesNotDestroyTheNewestAutosave()
    {
        using var files = new SaveFiles();
        var session = files.Session();
        session.Autosave();
        session.Game.Money = 42;
        session.Autosave();
        string latest = File.ReadAllText(session.AutosavePath(1));
        string blocker = session.AutosavePath(3);
        Directory.CreateDirectory(blocker);
        try
        {
            session.Game.Money = 43;
            Assert.False(session.Autosave());
            Assert.Equal(latest, File.ReadAllText(session.AutosavePath(1)));
            Assert.Equal(MessageKind.Error, session.MessageKind);
        }
        finally
        {
            Directory.Delete(blocker);
        }
    }

    [Fact]
    public void QuitPromptSupportsSavingDiscardingAndCancelling()
    {
        using var files = new SaveFiles();
        var session = files.Session();
        bool quit = false;
        session.QuitRequested += () => quit = true;
        session.RequestQuit();
        Assert.Contains("before quitting", session.Prompt!.Text);
        Assert.DoesNotContain("continu", session.Prompt.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Save and quit", session.Prompt.Choices[0].Label);
        Assert.Equal("Quit without saving", session.Prompt.Choices[1].Label);
        Assert.Null(session.Prompt.Footer);
        session.SelectPrompt(2);
        Assert.False(quit);
        session.RequestQuit();
        session.SelectPrompt(0);
        Assert.True(quit);
        Assert.True(File.Exists(session.SavePath));
        Assert.False(session.HasUnsavedChanges);
        quit = false;
        session.Game.AdvanceDay();
        Assert.True(session.HasUnsavedChanges);
        session.RequestQuit();
        session.SelectPrompt(1);
        Assert.True(quit);
    }

    [Theory]
    [InlineData("Quit")]
    [InlineData("New")]
    [InlineData("Restart")]
    [InlineData("Load")]
    public void SaveGuardsDoNotIncludeTheQuickSavePath(string action)
    {
        var session = Session();
        switch (action)
        {
            case "Quit": session.RequestQuit(); break;
            case "New": session.RequestNewCity(restart: false); break;
            case "Restart": session.RequestNewCity(restart: true); break;
            case "Load": session.RequestLoad(session.SavePath); break;
        }
        Assert.NotNull(session.Prompt);
        Assert.True(session.Prompt.IsSaveDialog);
        Assert.Null(session.Prompt.Footer);
        Assert.DoesNotContain(session.SavePath, session.Prompt.Text);
        Assert.DoesNotContain("Quick-save file:", session.Prompt.Text);
        session.CancelPrompt();
        Assert.Null(session.Prompt);
    }

    [Fact]
    public void OnlySaveDialogsRequestTheQuickSavePath()
    {
        var session = Session();
        session.ShowSessionMenu();
        Assert.False(session.Prompt!.IsSaveDialog);
        session.RequestQuit();
        Assert.True(session.Prompt!.IsSaveDialog);
        session.CancelPrompt();
        Assert.False(session.Prompt!.IsSaveDialog);
        session.ShowLoadMenu();
        Assert.False(session.Prompt!.IsSaveDialog);
        session.ShowAreaMenu();
        Assert.False(session.Prompt!.IsSaveDialog);
    }

    [Fact]
    public void QuickSaveDisplayPathAbbreviatesTheHomeDirectory()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var session = new GameSession(TestCity.Flat(), Path.Combine(home, "city.json"));
        Assert.Equal("~" + Path.DirectorySeparatorChar + "city.json", session.SaveDisplayPath);
    }

    [Fact]
    public void QuickSaveDisplayPathPreservesPathsOutsideTheHomeDirectory()
    {
        string path = Path.Combine(Path.GetPathRoot(Path.GetFullPath("."))!, "termcity-saves", "city.json");
        var session = new GameSession(TestCity.Flat(), path);
        Assert.Equal(path, session.SaveDisplayPath);
    }

    [Fact]
    public void RestartAndLoadGuardUnsavedProgressAndResetUndo()
    {
        using var files = new SaveFiles();
        var session = files.Session();
        session.PlaceCursor(new Pos(10, 18));
        session.BuildRoad();
        int seed = session.Game.Config.Seed;
        session.RequestNewCity(restart: true);
        session.SelectPrompt(2);
        Assert.True(session.Game.Map.HasRoad(10, 18));
        session.RequestNewCity(restart: true);
        session.SelectPrompt(1);
        Assert.Equal(seed, session.Game.Config.Seed);
        Assert.Equal(50_000, session.Game.Money);
        Assert.True(session.Game.Paused);
        Assert.True(session.GuideVisible);
        Assert.False(session.CanUndo);
        Assert.Null(session.Prompt);
        session.ClosePrompt();
        session.QuickSave();
        session.PlaceCursor(new Pos(20, 18));
        session.Zone(ZoneType.Residential);
        session.RequestLoad(session.SavePath);
        session.SelectPrompt(1);
        Assert.Equal(0, session.Game.Stats.Residential.Zoned);
        Assert.True(session.Game.Paused);
        Assert.False(session.CanUndo);
    }

    [Fact]
    public void PromptsFreezeSimulationAndFreshCityGuideCanBeDismissedAndSaved()
    {
        var session = new GameSession(TestCity.Flat(), showGuide: true);
        Assert.True(session.Game.Paused);
        Assert.True(session.GuideVisible);
        Assert.Null(session.Prompt);
        session.SetSpeed(GameSpeed.Fast);
        session.ShowReport();
        double before = session.Game.ElapsedDays;
        session.Update(0.5);
        Assert.Equal(before, session.Game.ElapsedDays);
        session.ClosePrompt();
        session.DismissGuide();
        Assert.False(session.GuideVisible);
        Assert.True(SaveGameStore.Deserialize(SaveGameStore.Serialize(session.Game)).GuideDismissed);
    }

    [Fact]
    public void MilestonesAreInclusivePersistedAndNotRepeatedAfterLoad()
    {
        using var files = new SaveFiles();
        var session = files.Session();
        FillHomes(session.Game, 20, people: 5);
        Assert.Equal(100, session.Game.HighestMilestone);
        Assert.Contains("City Grew! Hamlet: 100", session.Message);
        Assert.Equal("Your City Grew!", session.Prompt!.Title);
        session.QuickSave();
        Assert.True(session.LoadFrom(session.SavePath));
        session.SetMessage("");
        session.Game.Touch();
        Assert.DoesNotContain("milestone", session.Message);
        FillHomes(session.Game, 100, people: 5);
        Assert.Equal(500, session.Game.HighestMilestone);
        Assert.Equal(1_000, session.NextMilestone);
        session.ShowReport();
        Assert.Contains("Current size: Village", session.Prompt!.Text);
        Assert.DoesNotContain("Next size:", session.Prompt.Text);
        int milestoneTab = session.Prompt.Tabs!.ToList().FindIndex(tab => tab.Title == MilestoneReport.ReportTabTitle);
        session.SelectTab(milestoneTab);
        Assert.Contains("Next milestone: Market Town: 1,000 people", session.Prompt!.Text);
        Assert.DoesNotContain("[Locked]", session.Prompt.Text);
        session.ShowGuide();
        string milestones = session.Prompt!.Tabs!.Single(tab => tab.Title == "Milestones").Text;
        Assert.Contains("[Reached] Village: 500 souls", milestones);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1_000)]
    [InlineData(2_500)]
    [InlineData(5_000)]
    [InlineData(10_000)]
    public void EveryMilestoneTriggersAtItsExactPopulation(int threshold)
    {
        var session = Session();
        var game = session.Game;
        Pos last = default;
        for (int i = 0; i < threshold / 5; i++)
        {
            last = game.Map.PosOf(game.Map.Width * 30 + i);
            game.Map.SetZone(last.X, last.Y, ZoneType.Residential);
            game.Map.SetBuilding(last.X, last.Y, game.Map.Content.Buildings.ForZone(ZoneType.Residential)!);
            game.Map.SetHousehold(last.X, last.Y, new Household(3, 2, 0));
        }

        game.Map.SetHousehold(last.X, last.Y, new Household(2, 2, 0));
        game.Touch();
        Assert.Equal(threshold - 1, game.Stats.Population);
        Assert.True(game.HighestMilestone < threshold);
        game.Map.SetHousehold(last.X, last.Y, new Household(3, 2, 0));
        game.Touch();
        Assert.Equal(threshold, game.HighestMilestone);
    }

    [Fact]
    public void TenHomesUnlockMessageAndWeeklyReportReflectActualSimulation()
    {
        var session = Session();
        FillHomes(session.Game, 9, people: 2);
        session.SetMessage("");
        FillHomes(session.Game, 10, people: 2);
        Assert.Contains("markets and workshops unlocked", session.Message);
        session.Game.Designate(new CellRect(10, 21, 20, 1), ZoneType.Residential);
        session.Game.AdvanceWeek();
        session.ShowReport();
        session.SelectTab(session.Prompt!.Tabs!.ToList().FindIndex(tab => tab.Title == "Population"));
        Assert.Contains($"New homes: {session.Game.LastReport!.NewHouseholds}", session.Prompt!.Text);
        Assert.Contains(Fmt.Money(session.Game.LastReport.Income), session.Prompt.Text);
    }

    [Theory]
    [InlineData(ZoneType.Commercial, 20, 21)]
    [InlineData(ZoneType.Industrial, 10, 11)]
    public void GrowthDiagnosticsUseExactUnlockAndCapacityThresholds(ZoneType zone, int homes, int next)
    {
        var game = TestCity.Flat();
        game.Designate(new CellRect(0, 10, 15, 5), zone);
        FillHomes(game, 9);
        Assert.Equal(GrowthStatus.NeedsHomes, GrowthDiagnostics.ForCell(game, 6, 10).Status);
        FillHomes(game, 10);
        Assert.Equal(GrowthStatus.Ready, GrowthDiagnostics.ForCell(game, 6, 10).Status);
        game.Map.SetBuildingFootprint(game.Map.Content.Buildings.ForZone(zone)!, new(0, 10, 5, 5));
        FillHomes(game, homes);
        var diagnostic = GrowthDiagnostics.ForCell(game, 6, 10);
        Assert.Equal(GrowthStatus.CapacityReached, diagnostic.Status);
        Assert.Contains($"at {next} occupied homes", diagnostic.Message);
        FillHomes(game, next);
        Assert.Equal(GrowthStatus.Ready, GrowthDiagnostics.ForCell(game, 6, 10).Status);
    }

    [Fact]
    public void GrowthDiagnosticsAreReadOnlyAndPauseDoesNotHideStructuralBlockers()
    {
        var game = TestCity.Flat();
        game.Designate(new CellRect(10, 18, 2, 1), ZoneType.Residential);
        game.Map.SetTerrain(10, 19, game.Map.Content.Terrains.Get("Water"));
        game.Map.SetTerrain(11, 19, game.Map.Content.Terrains.Get("Water"));
        game.Paused = true;
        game.Touch();
        string before = SaveGameStore.Serialize(game);
        Assert.Equal(GrowthStatus.NeedsSpace, GrowthDiagnostics.ForCell(game, 10, 18).Status);
        Assert.True(GrowthDiagnostics.ForCell(game, 10, 18).Paused);
        Assert.Contains("Paused", CellInspector.Summary(game, new Pos(10, 18)));
        var diagnostic = GrowthDiagnostics.ForZone(game, ZoneType.Residential);
        Assert.Equal(2, diagnostic.EligibleVacancies);
        Assert.Equal(before, SaveGameStore.Serialize(game));
    }

    [Fact]
    public void GrowthSummaryCountsServedVacanciesNotOccupiedCells()
    {
        var game = TestCity.Flat();
        FillHomes(game, 10);
        game.Designate(new CellRect(10, 21, 2, 1), ZoneType.Residential);
        game.Designate(new CellRect(0, 30, 5, 1), ZoneType.Residential);
        Assert.Equal(7, GrowthDiagnostics.ForZone(game, ZoneType.Residential).EligibleVacancies);
        game.Designate(new CellRect(0, 10, 10, 5), ZoneType.Commercial);
        Assert.True(game.Demand.Commercial > 0);
        Assert.Equal(GrowthStatus.Ready, GrowthDiagnostics.ForZone(game, ZoneType.Commercial).Status);
    }

    [Fact]
    public void LocalRoadsAndWalkableLandMakeVacantCellsEligible()
    {
        var game = TestCity.Flat();
        game.Map.SetRoad(0, 20, false);
        game.Map.SetRoad(game.Map.Width - 1, 20, false);
        game.Touch();
        game.Designate(new CellRect(10, 21, 5, 5), ZoneType.Residential);
        var diagnostic = GrowthDiagnostics.ForZone(game, ZoneType.Residential);
        Assert.Equal(GrowthStatus.Ready, diagnostic.Status);
        Assert.Equal(25, diagnostic.EligibleVacancies);
        Assert.Contains("walking", diagnostic.Message);
    }

    private static void FillHomes(CityGame game, int count, byte people = 2)
    {
        for (int x = 0; x < count; x++)
        {
            game.Map.SetZone(x, 21, ZoneType.Residential);
            game.Map.SetBuilding(x, 21, game.Map.Content.Buildings.ForZone(ZoneType.Residential)!);
            game.Map.SetHousehold(x, 21, new Household(people, 0, 0));
        }

        game.Touch();
    }

    private sealed class SaveFiles : IDisposable
    {
        public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "termcity-session-files-" + Guid.NewGuid().ToString("N"));
        public SaveFiles() => Directory.CreateDirectory(DirectoryPath);
        public GameSession Session() => new(TestCity.Flat(), Path.Combine(DirectoryPath, "quicksave.json"));
        public void Dispose()
        {
            foreach (string file in Directory.GetFiles(DirectoryPath)) File.Delete(file);
            Directory.Delete(DirectoryPath);
        }
    }
}
