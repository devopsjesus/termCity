using System.Diagnostics;
using TermCity.Core.Persistence;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.World;
using Xunit.Abstractions;

namespace TermCity.Tests;

public class HeroSchedulingTests(ITestOutputHelper output)
{
    [Fact]
    public void PreparedLadderGraphSurvivesSnapshotsAndRejectsChangedGeometry()
    {
        var game = HeroPrototypeTests.Founded();
        string before = SaveGameStore.Serialize(game);
        var prepared = game.CreateSimulationSnapshot();
        prepared.Settlement!.PrepareGarrisonNavigation(prepared);
        var links = prepared.Settlement.HeroLadders(prepared);
        Assert.NotEmpty(links);
        game.PublishPreparedAnalysis(prepared);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        Assert.Same(links, game.Settlement!.HeroLadders(game));
        var snapshot = game.CreateSimulationSnapshot();
        Assert.Same(links, snapshot.Settlement!.HeroLadders(snapshot));
        game.SetTax(ZoneType.Residential, .12);
        Assert.Same(links, game.Settlement.HeroLadders(game));
        game.Map.SetTerrain(0, 0, game.Map.Content.Terrains.Get("Water"));
        Assert.NotSame(links, game.Settlement.HeroLadders(game));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SupersededEmptyPreparationReusesOnlyTopologyCompatibleNavigation(bool navigationChanged)
    {
        var fixture = SettlementGarrisonTests.Founded();
        SettlementGarrisonTests.PlaceGarrison(fixture, "Archer Barracks");
        fixture.Settlement!.AdvanceDefenders(fixture, .1);
        var game = SaveGameStore.Deserialize(SaveGameStore.Serialize(fixture));
        game.Paused = true;
        await using var session = new GameSession(game, showGuide: false);
        session.UpdateResponsive(0);
        Assert.True(session.BackgroundSimulationPending);
        if (navigationChanged)
        {
            game.Map.SetRoad(0, 0, !game.Map.HasRoad(0, 0));
            game.Touch();
        }
        else RegisterAvailableHouseYard(game);
        string before = SaveGameStore.Serialize(game);
        var timeout = Stopwatch.StartNew();
        while (!session.SimulationPreparationReady)
        {
            Assert.True(timeout.Elapsed.TotalSeconds < 10);
            await Task.Delay(1);
            session.UpdateResponsive(0);
        }
        Assert.Equal(1, session.RetriedSimulationUpdates);
        Assert.Equal(navigationChanged ? 0 : 1, session.ReusedStaleSimulationPreparations);
        Assert.Equal(before, SaveGameStore.Serialize(game));
    }

    [Fact]
    public async Task YardOnlyEpochResetRetainsPublishedNavigationWithoutPublishingActorState()
    {
        var fixture = SettlementGarrisonTests.Founded();
        SettlementGarrisonTests.PlaceGarrison(fixture, "Archer Barracks");
        fixture.Settlement!.AdvanceDefenders(fixture, .1);
        var game = SaveGameStore.Deserialize(SaveGameStore.Serialize(fixture));
        game.Paused = true;
        game.ProfileUpdates = true;
        var unit = Assert.Single(game.Settlement!.Defenders);
        string before = SaveGameStore.Serialize(game);
        await using var session = new GameSession(game, showGuide: false);
        await Prepare();
        Assert.Equal(before, SaveGameStore.Serialize(game));
        int builds = game.Settlement.DefenderStaticReachabilityBuilds;
        Assert.True(builds > 0);
        int navigation = game.Map.NavigationVersion;
        RegisterAvailableHouseYard(game);
        Assert.Equal(navigation, game.Map.NavigationVersion);
        before = SaveGameStore.Serialize(game);
        Assert.False(session.SimulationPreparationReady);
        await Prepare();
        Assert.Equal(2, session.SimulationStateCaptures);
        Assert.Contains("Yards:", session.LastSimulationResetReason!);
        Assert.Equal(builds, game.Settlement.DefenderStaticReachabilityBuilds);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        Assert.Same(unit, Assert.Single(game.Settlement.Defenders));
        output.WriteLine(string.Join(Environment.NewLine, session.SimulationResetReasons));

        async Task Prepare()
        {
            session.UpdateResponsive(0);
            var timeout = Stopwatch.StartNew();
            while (!session.SimulationPreparationReady)
            {
                Assert.True(timeout.Elapsed.TotalSeconds < 10, "Derived preparation must complete.");
                await Task.Delay(1);
                session.UpdateResponsive(0);
            }
        }

    }

    private static void RegisterAvailableHouseYard(CityGame game)
    {
        var area = game.Map.BuildingFootprints.Values.First(area =>
            game.Map.BuildingAt(area.X, area.Y)!.Zone == ZoneType.Residential &&
            !game.Map.HouseYardCells.ContainsKey(game.Map.Index(area.X, area.Y)));
        var yard = area.Cells().SelectMany(cell => new[] { cell.Offset(0, -1), cell.Offset(-1, 0),
            cell.Offset(1, 0), cell.Offset(0, 1) }).First(cell => game.Map.InBounds(cell) &&
                game.Map.BuildingAt(cell.X, cell.Y) is null && !game.Map.HasRoad(cell.X, cell.Y) &&
                !game.Map.HouseYardCells.Values.Contains(game.Map.Index(cell.X, cell.Y)));
        game.Map.RegisterHouseYard(game.Map.Index(area.X, area.Y), game.Map.Index(yard.X, yard.Y));
    }

    [Fact]
    public void PreparedNavigationPublicationDoesNotCopyWorkerActorsOrRandomState()
    {
        var fixture = SettlementGarrisonTests.Founded();
        SettlementGarrisonTests.PlaceGarrison(fixture, "Archer Barracks");
        fixture.Settlement!.AdvanceDefenders(fixture, .1);
        var game = SaveGameStore.Deserialize(SaveGameStore.Serialize(fixture));
        var prepared = game.CreateSimulationSnapshot();
        prepared.Settlement!.PrepareGarrisonNavigation(prepared);
        Assert.Single(prepared.Settlement.Defenders).Health = 1;
        prepared.Rng.State ^= 1;
        string before = SaveGameStore.Serialize(game);
        game.PublishPreparedAnalysis(prepared);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        Assert.True(game.Settlement!.DefenderStaticReachabilityBuilds > 0);
    }

    [Fact]
    public async Task InitialEmptyWorkerResetPreparesGarrisonNavigationWithoutAdvancingTheWorld()
    {
        var game = SettlementGarrisonTests.Founded();
        SettlementGarrisonTests.PlaceGarrison(game, "Archer Barracks");
        game.Settlement!.AdvanceDefenders(game, .1);
        game.Paused = true;
        string before = SaveGameStore.Serialize(game);
        await using var worker = new SimulationWorker();
        var prepared = await worker.Advance(game.CreateSimulationSnapshot(), [], null);
        Assert.Equal(0, prepared.Processed);
        Assert.False(prepared.SiegeChanged);
        Assert.False(prepared.MapChanged);
        Assert.Equal(before, SaveGameStore.Serialize(prepared.State));
        Assert.True(prepared.State.Settlement!.DefenderStaticReachabilityBuilds > 0);
        int builds = prepared.State.Settlement.DefenderStaticReachabilityBuilds;
        var again = await worker.Advance(null, [], null);
        Assert.Equal(builds, again.State.Settlement!.DefenderStaticReachabilityBuilds);
        var cold = game.CreateSimulationSnapshot();
        cold.Paused = prepared.State.Paused = false;
        for (int i = 0; i < 20; i++)
        {
            cold.Settlement!.AdvanceDefenders(cold, .1);
            prepared.State.Settlement.AdvanceDefenders(prepared.State, .1);
        }
        Assert.Equal(SaveGameStore.Serialize(cold), SaveGameStore.Serialize(prepared.State));
        await using var session = new GameSession(game, showGuide: false);
        Assert.False(session.SimulationPreparationReady);
        session.UpdateResponsive(0);
        var timeout = Stopwatch.StartNew();
        while (!session.SimulationPreparationReady)
        {
            Assert.True(timeout.Elapsed.TotalSeconds < 10, "Pure garrison preparation must complete.");
            await Task.Delay(1);
            session.UpdateResponsive(0);
        }
        Assert.Equal(before, SaveGameStore.Serialize(game));
    }

    [Fact]
    public async Task PublishedWorldChangesRefreshCollisionBeforeQueuedInputsResume()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        game.DayProgressSeconds = game.Config.SecondsPerWeek(GameSpeed.Slow) / game.Config.DaysPerWeek - .01;
        await using var session = new GameSession(game);
        session.SetHeroCollision(HeroMovementTests.Floor());
        var updated = HeroMovementTests.Floor();
        int refreshed = 0;
        session.HeroGeometryChanged += () => { refreshed++; session.SetHeroCollision(updated); };
        session.UpdateResponsive(1.0 / 60);
        session.UpdateResponsive(1.0 / 60);
        game.Paused = true;
        var timeout = Stopwatch.StartNew();
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            Assert.True(timeout.Elapsed.TotalSeconds < 10, "The queued hero updates must drain.");
            await Task.Delay(1);
            session.UpdateResponsive(0);
        }
        Assert.True(refreshed > 0);
        Assert.Same(updated, game.HeroCollision);
        Assert.Equal(2, game.Hero!.Tick);
    }

    [Fact]
    public async Task SequencedHeroInputsPublishWithoutSiegeTicksOrWorldRecapture()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false;
        game.Speed = GameSpeed.Slow;
        await using var worker = new SimulationWorker();
        var collision = HeroMovementTests.Floor();
        var before = SaveGameStore.Serialize(game);
        var first = await worker.Advance(game.CreateSimulationSnapshot(),
            [new(1.0 / 60, GameSpeed.Slow, new HeroInput(1, 0, 0, 0, HeroButtons.None), Collision: collision)], null);
        Assert.Equal(1, first.State.Hero!.AcknowledgedInput);
        Assert.Equal(1, first.State.Hero.Tick);
        Assert.False(first.SiegeChanged);
        Assert.False(first.MapChanged);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        var second = await worker.Advance(null,
            [new(1.0 / 60, GameSpeed.Slow, new HeroInput(2, 0, 0, 0, HeroButtons.Jump), Collision: collision)], null);
        Assert.Equal(2, second.State.Hero!.AcknowledgedInput);
        Assert.Equal(2, second.State.Hero.Tick);
        var retry = await worker.Advance(game.CreateSimulationSnapshot(),
            [new(1.0 / 60, GameSpeed.Slow, new HeroInput(1, 0, 0, 0, HeroButtons.None)),
             new(1.0 / 60, GameSpeed.Slow, new HeroInput(2, 0, 0, 0, HeroButtons.Jump))], null);
        Assert.InRange(retry.Processed, 1, 2);
        if (retry.Processed == 1)
            retry = await worker.Advance(null,
                [new(1.0 / 60, GameSpeed.Slow, new HeroInput(2, 0, 0, 0, HeroButtons.Jump))], null);
        Assert.Equal(2, retry.State.Hero!.Tick);
        Assert.Equal(2, retry.State.Hero.AcknowledgedInput);
    }

    [Fact]
    public async Task ActiveCombatAndDailyBoundaryExposeWorkerLatency()
    {
        var game = HeroPlayground.Create();
        game.Paused = false;
        game.ProfileUpdates = true;
        game.DayProgressSeconds = game.Config.SecondsPerWeek(GameSpeed.Slow) / game.Config.DaysPerWeek - 1.0 / 60;
        await using var worker = new SimulationWorker();
        var samples = new List<double>();
        CityGame? reset = game.CreateSimulationSnapshot();
        var collision = HeroMovementTests.Floor();
        for (int i = 1; i <= 120; i++)
        {
            long start = Stopwatch.GetTimestamp();
            var result = await worker.Advance(reset,
                [new(1.0 / 60, GameSpeed.Slow, new HeroInput(i, 0, 0, 0, HeroButtons.None), Collision: collision)], null);
            reset = null;
            samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            Assert.Equal(i, result.State.Hero!.AcknowledgedInput);
            Assert.Equal(i, result.State.Hero.Tick);
            Assert.InRange(result.Timings.HeroController, 0, result.Timings.Siege);
            Assert.InRange(result.Timings.DefenderTargeting, 0, result.Timings.Garrison);
        }
        samples.Sort();
        output.WriteLine($"Hero worker acknowledgement: p95={samples[(int)(samples.Count * .95)]:F2}ms " +
            $"worst={samples[^1]:F2}ms, 120 ordered inputs including daily work and an active orc.");
    }

    [Fact]
    public async Task FeatureOffWorkerRemainsByteEquivalentToSerialSimulation()
    {
        var game = HeroPrototypeTests.Founded(false);
        game.Paused = false;
        var serial = game.CreateSimulationSnapshot();
        await using var worker = new SimulationWorker();
        var result = await worker.Advance(game.CreateSimulationSnapshot(), [new(.1, game.Speed)], null);
        serial.Update(.1);
        Assert.Equal(SaveGameStore.Serialize(serial), SaveGameStore.Serialize(result.State));
    }
}
