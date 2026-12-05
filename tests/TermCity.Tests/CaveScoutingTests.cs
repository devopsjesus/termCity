using System.Numerics;
using System.Text.Json.Nodes;
using TermCity.Core.Persistence;
using TermCity.Core.Features;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using TermCity.GodotApp;
using Xunit.Abstractions;

namespace TermCity.Tests;

public class CaveScoutingTests(ITestOutputHelper output)
{
    private sealed class ScoutObservation
    {
        internal int? Id;
        internal SiegeEnemy? Actor;
        internal double WalkDistance, Travelled, StillSeconds, MaximumStillSeconds;
        internal int PeakVisited, PeakTrail, Expeditions, TraceCount;
        internal bool Discovered, Reported, Blocked;
        internal double? FirstSpawn;
    }

    private sealed class ExtendedScoutObservation
    {
        internal SiegeEnemy? Actor;
        internal CaveScoutSearch? Search;
        internal CaveScoutYieldSearch? YieldSearch;
        internal double WalkDistance, ExplorationDistance, ReturnDistance;
        internal double MovingSeconds, PlanningSeconds, YieldingSeconds, BlockedSeconds, IdleSeconds, WaitingSeconds;
        internal double StillSeconds, MaximumStillSeconds;
        internal double SearchStillSeconds, MaximumSearchStillSeconds;
        internal int PeakVisited, PeakSurveyed, PeakSectors, PeakSearchNodes, PeakYieldNodes;
        internal int GoalChanges, RepeatedGoals, TraceCount;
        internal Pos? Goal;
        internal bool Discovered, Reported;
        internal readonly HashSet<Pos> Goals = [];
    }

    private static CityGame ScoutCity(CellRect? bounds = null, int width = 256)
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = width, MapHeight = 160, PersistentEnemyCave = true, CaveScouting = true,
            GenerateRoads = false, StartingMoney = 100_000,
        });
        foreach (int index in game.Map.RoadCells.ToArray())
            game.Map.SetRoad(index % game.Map.Width, index / game.Map.Width, false);
        game.Map.CaveList.Clear();
        game.Map.CaveList.Add(new(new(40, 76), BaileyGateSide.Right,
            TerrainSprite.Elevation(game.Map, 40, 76), 1));
        game.Settlement = new(bounds ?? new(120, 60, 32, 32), terrain: game.Map);
        game.Settlement.InitializeCaveScouting(game);
        return game;
    }

    private static double Until(CityGame game, Func<bool> finished, double limit = 180)
    {
        double seconds = 0;
        while (!finished() && seconds < limit)
        {
            long expanded = game.Settlement!.CaveNavigationExpanded;
            game.Settlement.Advance(game, .1);
            Assert.InRange(game.Settlement.CaveNavigationExpanded - expanded, 0, SettlementState.CaveNavigationNodesPerStep);
            Assert.InRange(game.Settlement.CaveNavigationWorkLastStep, 0, SettlementState.CaveNavigationNodesPerStep);
            Assert.InRange(game.Settlement.ScoutExplorationWorkLastStep, 0, SettlementState.ScoutExplorationNodesPerStep);
            seconds += .1;
        }
        string details = "";
        if (!finished() && game.Settlement is { ScoutMissions.Count: > 0 } failed)
            details = $" {failed.InspectCaveScout(game, failed.ScoutMissions[0].CaveId)} " +
                string.Join("; ", failed.Enemies.Select(enemy => $"{enemy.Id}@{enemy.X:R},{enemy.Y:R}"));
        Assert.True(finished(), $"Cave action did not finish in {limit:0.0} simulation seconds.{details}");
        return seconds;
    }

    [Fact]
    public void FreshNormalRoadFlagDoesNotChangeLegacyDefaultsOrManualRoadPersistence()
    {
        Assert.True(new GameConfig().GenerateRoads);
        var config = new GameConfig { MapWidth = 160, MapHeight = 96, Seed = 7 };
        var game = CityGame.New(config.WithSettlementDefaults());
        Assert.False(game.Config.GenerateRoads);
        Assert.Empty(game.Map.RoadCells);
        var cell = Enumerable.Range(0, game.Map.Width * game.Map.Height).Select(game.Map.PosOf)
            .First(pos => game.Map.TerrainAt(pos.X, pos.Y).Buildable);
        game.Map.SetRoad(cell.X, cell.Y, true);
        var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.True(restored.Map.HasRoad(cell.X, cell.Y));
        Assert.Equal(game.Map.Caves, restored.Map.Caves);
        var oldConfig = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        oldConfig["Config"]!.AsObject().Remove("GenerateRoads");
        Assert.True(SaveGameStore.Deserialize(oldConfig.ToJsonString()).Config.GenerateRoads);
        Assert.True(new GameConfig { Scenario = CityScenario.SanFrancisco }.WithSettlementDefaults().GenerateRoads);
    }

    [Fact]
    public void ScoutMovesAtRoleSpeedFindsBySightAndMustReturnBeforeReporting()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        Assert.Equal("Scouts pending", SidebarReport.NextWaveStatus(game).Text);
        Until(game, () => state.ScoutMissions[0].ScoutId.HasValue);
        Assert.Equal("Scouts searching", SidebarReport.NextWaveStatus(game).Text);
        var scout = Assert.Single(state.Enemies);
        Until(game, () => scout.WalkDistance > 0);
        double walked = scout.WalkDistance;
        state.Advance(game, .1);
        Assert.Equal(SiegeEnemies.Goblin.MovementSpeed(1) * 1.5 * .1,
            scout.WalkDistance - walked, 5);
        double discovery = Until(game, () => state.ScoutMissions[0].Discovered);
        Assert.False(state.ScoutMissions[0].Reported);
        Assert.True(state.ScoutMissions[0].Emerged);
        Assert.Equal("Scout returning", SidebarReport.NextWaveStatus(game).Text);
        string returning = SaveGameStore.Serialize(game);
        var loaded = SaveGameStore.Deserialize(returning);
        Assert.Equal(returning, SaveGameStore.Serialize(loaded));
        var snapshot = game.CreateSimulationSnapshot();
        Assert.NotSame(state.ScoutMissions[0].Trail, snapshot.Settlement!.ScoutMissions[0].Trail);
        Assert.NotSame(state.ScoutMissions[0].Visited, snapshot.Settlement.ScoutMissions[0].Visited);
        for (int step = 0; step < 20; step++)
        {
            state.Advance(game, .1);
            loaded.Settlement!.Advance(loaded, .1);
            snapshot.Settlement.Advance(snapshot, .1);
        }
        Assert.Equal(SaveGameStore.Serialize(game), SaveGameStore.Serialize(loaded));
        Assert.Equal(SaveGameStore.Serialize(game), SaveGameStore.Serialize(snapshot));
        var home = state.Cave!.Lane(2);
        double minimumReturn = Vector2.Distance(new((float)scout.X, (float)scout.Y), new(home.X + .5f, home.Y + .5f)) /
            (SiegeEnemies.Goblin.MovementSpeed(1) * SettlementState.ScoutSpeedMultiplier);
        double homeward = Until(game, () => state.ScoutMissions[0].Reported);
        Assert.Empty(state.Enemies);
        Assert.Equal(0, state.WaveNumber);
        Assert.True(homeward >= minimumReturn - .1);
        Assert.Equal("Report: needs 100", SidebarReport.NextWaveStatus(game).Text);
        game.HighestPopulation = 100;
        string preparation = SidebarReport.NextWaveStatus(game).Text;
        Assert.StartsWith("Raid prep ", preparation);
        Until(game, () => preparation != SidebarReport.NextWaveStatus(game).Text, 2);
        output.WriteLine($"discovery={discovery:F1}s, remaining physical return={homeward:F1}s, origin={state.Cave.Id}");
    }

    [Fact]
    public void KilledReturningScoutCannotReportAndReplacementWaits()
    {
        var game = ScoutCity();
        game.HighestPopulation = game.HighestMilestone = 100;
        var state = game.Settlement!;
        Until(game, () => state.ScoutMissions[0].Discovered);
        var scout = Assert.Single(state.Enemies);
        int killed = scout.Id;
        scout.Health = 0;
        Assert.Equal("Scouts pending", SidebarReport.NextWaveStatus(game).Text);
        state.Advance(game, .1);
        Assert.False(state.ScoutMissions[0].Reported);
        Assert.False(state.ScoutMissions[0].Discovered);
        Assert.Equal(SettlementState.ScoutReplacementSeconds, state.ScoutMissions[0].RetrySeconds);
        Assert.Equal(0, state.WaveNumber);
        state.Advance(game, 44);
        Assert.Null(state.ScoutMissions[0].ScoutId);
        Assert.Equal("Scouts pending", SidebarReport.NextWaveStatus(game).Text);
        double remaining = Until(game, () => state.ScoutMissions[0].ScoutId.HasValue, 2);
        Assert.NotEqual(killed, state.ScoutMissions[0].ScoutId);
        Assert.False(state.ScoutMissions[0].Reported);
        Assert.Equal(2, state.ScoutMissions[0].Expeditions);
        Assert.Equal("Scouts searching", SidebarReport.NextWaveStatus(game).Text);
        output.WriteLine($"replacement clock={44 + remaining:F1}s after loss, configured wait={SettlementState.ScoutReplacementSeconds:F1}s");
    }

    [Theory]
    [InlineData(false, "Scouts searching")]
    [InlineData(true, "Scout returning")]
    public void LiveScoutStatusTakesPriorityOverAnotherCavesPendingLaunch(bool returning, string expected)
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        Until(game, () => state.ScoutMissions[0].ScoutId.HasValue);
        state.ScoutMissions[0].Discovered = returning;
        game.Map.CaveList.Add(new(new(200, 76), BaileyGateSide.Left, 0, 2));
        state.ScoutMissions.Insert(0, new() { CaveId = 2, RetrySeconds = SettlementState.ScoutReplacementSeconds });
        Assert.Equal(expected, SidebarReport.NextWaveStatus(game).Text);
        state.EnemyList.Clear();
        Assert.Equal("Scouts pending", SidebarReport.NextWaveStatus(game).Text);
    }

    [Fact]
    public void ExpiredRaidCountdownShowsPendingUnlessThePreviousAssaultIsStillActive()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        state.WaveNumber = 1;
        state.NextWaveSeconds = 0;
        Assert.Equal("Raid pending", SidebarReport.NextWaveStatus(game).Text);
        Assert.Equal(SidebarReport.WarningColor, SidebarReport.NextWaveStatus(game).Color);
        state.EnemyList.Add(new() { Id = state.NextEnemyId++, Kind = SiegeEnemyKind.ArmoredGoblin, Health = 1 });
        Assert.Equal("Battle underway", SidebarReport.NextWaveStatus(game).Text);
        state.EnemyList.Clear();
        state.CaveExitBlocked = true;
        Assert.Equal("Cave exit blocked", SidebarReport.NextWaveStatus(game).Text);
        state.CaveExitBlocked = false;
        state.NextWaveSeconds = 1;
        Assert.Equal("Raid 2 in 0:01", SidebarReport.NextWaveStatus(game).Text);
    }

    [Fact]
    public void OrcsRouteAroundTreesBeforeLeavingTheCave()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        game.HighestPopulation = game.HighestMilestone = 100;
        Until(game, () => state.ScoutMissions[0].Reported);
        var start = state.Cave!.Lane(0);
        double radius = SiegeEnemies.Orc.CollisionRadius(1);
        Until(game, () => state.CaveRoute(game, start, radius) is not null);
        var openRoute = state.CaveRoute(game, start, radius)!;
        var tree = openRoute[openRoute.Count / 2];
        game.Map.SetFeature(tree.X, tree.Y, game.Map.Content.Features.Get("Tree"));
        Assert.True(TerrainSprite.NaturalFeatureVisible(game, tree.X, tree.Y));

        Until(game, () => state.WaveNumber == 1);
        var orcs = state.Enemies.Where(enemy => enemy.Kind == SiegeEnemyKind.Orc).ToArray();
        Assert.Equal(3, orcs.Length);
        foreach (var orc in orcs)
        {
            for (int i = 1; i < orc.Route.Count; i++)
                for (int sample = 0; sample <= 8; sample++)
                {
                    var from = orc.Route[i - 1];
                    var to = orc.Route[i];
                    AssertClear(from.X + .5 + (to.X - from.X) * sample / 8d,
                        from.Y + .5 + (to.Y - from.Y) * sample / 8d, orc.CollisionRadius);
                }
        }
        for (int tick = 0; tick < 180; tick++)
        {
            state.Advance(game, SettlementState.StepSeconds);
            foreach (var orc in orcs) AssertClear(orc.X, orc.Y, orc.CollisionRadius);
        }
        Assert.All(orcs, orc => Assert.True(orc.WalkDistance > 20));

        void AssertClear(double x, double y, double bodyRadius)
        {
            double dx = Math.Max(0, Math.Max(tree.X - x, x - tree.X - 1));
            double dy = Math.Max(0, Math.Max(tree.Y - y, y - tree.Y - 1));
            Assert.True(dx * dx + dy * dy >= bodyRadius * bodyRadius - 1e-8,
                $"Orc path clips the tree at {tree} from ({x:F2}, {y:F2}).");
        }
    }

    [Fact]
    public void FirstRaidNeedsReportPermanentMilestoneAndPreparationAndUsesLongDryRoutes()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        double reported = Until(game, () => state.ScoutMissions[0].Reported);
        state.Advance(game, 20);
        Assert.Equal(0, state.WaveNumber);
        game.HighestPopulation = game.HighestMilestone = 100;
        double raid = reported + 20 + Until(game, () => state.WaveNumber == 1);
        Assert.Equal(24, state.Enemies.Count + state.QueuedEnemyCount);
        Assert.True(state.OrcsIntroduced);
        Assert.Equal(3, state.AssaultRoster.Count(member => member.Kind == SiegeEnemyKind.Orc));
        Assert.Equal(21, state.AssaultRoster.Count(member => member.Kind == SiegeEnemyKind.ArmoredGoblin));
        Assert.All(state.AssaultRoster, member => Assert.Equal(1, member.CaveId));
        Assert.False(state.CaveRaidRallying);
        Assert.All(state.AssaultRoster, member => Assert.Null(member.Rally));
        Assert.Contains(state.Enemies, enemy => enemy.Route.Count > 64);
        foreach (var enemy in state.Enemies)
        {
            Assert.Equal(1, state.CaveEnemyOrigins[enemy.Id]);
            Assert.All(enemy.Route, cell => Assert.True(game.Map.TerrainAt(cell.X, cell.Y).Buildable));
            for (int i = 1; i < enemy.Route.Count; i++)
                Assert.Equal(1, Math.Abs(enemy.Route[i].X - enemy.Route[i - 1].X) +
                    Math.Abs(enemy.Route[i].Y - enemy.Route[i - 1].Y));
        }
        var saved = SaveGameStore.Serialize(game);
        var loaded = SaveGameStore.Deserialize(saved);
        Assert.Equal(saved, SaveGameStore.Serialize(loaded));
        var fork = game.CreateSimulationSnapshot();
        loaded.Settlement!.Advance(loaded, 5);
        fork.Settlement!.Advance(fork, 5);
        Assert.Equal(SaveGameStore.Serialize(loaded), SaveGameStore.Serialize(fork));
        Assert.False(loaded.Settlement.CaveRaidRallying);
        Assert.True(loaded.Settlement.QueuedEnemyCount > 0);
        Assert.All(loaded.Settlement.Enemies, enemy =>
            Assert.True(enemy.WalkDistance > 5, "The first group must rush before later batches emerge."));
        // A temporary obstruction must defer the next batch without changing its origin or count.
        var lane = state.Cave!.Lane(state.QueuedAssailants[0].Lane);
        var originalTerrain = game.Map.TerrainAt(lane.X, lane.Y);
        game.Map.SetTerrain(lane.X, lane.Y, game.Map.Content.Terrains.Get("Water"));
        state.Advance(game, 6);
        Assert.True(state.CaveExitBlocked);
        Assert.Equal(18, state.QueuedEnemyCount);
        game.Map.SetTerrain(lane.X, lane.Y, originalTerrain);
        Until(game, () => state.QueuedEnemyCount == 0, limit: 50);
        Assert.Equal(0, state.QueuedEnemyCount);
        Assert.Equal(24, state.Enemies.Count);
        // A breach ends this fixture's assault early; isolate frontage selection from wall durability.
        foreach (var wall in state.Walls) wall.Health = wall.MaxHealth = 10_000;
        var frontage = new HashSet<int>();
        var attackers = new HashSet<int>();
        for (int tick = 0; tick < 420 && attackers.Count < 24; tick++)
        {
            state.Advance(game, .1);
            foreach (var enemy in state.Enemies)
                if (state.AttackableWall(enemy) is { } wall)
                {
                    frontage.Add(wall.Id);
                    attackers.Add(enemy.Id);
                }
        }
        Assert.True(attackers.Count == 24 && frontage.Count >= 16,
            $"Expected the raiders to spread across the wall, saw {attackers.Count} attackers on {frontage.Count} sections.");
        output.WriteLine($"home report={reported:F1}s, raid-clock={raid:F1}s, preparation={SettlementState.CavePreparationSeconds:F1}s, " +
            $"raid={state.Enemies.Count}+{state.QueuedEnemyCount}, longest released route={state.Enemies.Max(enemy => enemy.Route.Count)}");
    }

    [Fact]
    public void SecondWaveRushesWithoutWaitingForRallySpaceOutsideWeaponRange()
    {
        var game = ScoutCity(new(88, 60, 32, 32));
        var state = game.Settlement!;
        game.HighestPopulation = game.HighestMilestone = 100;
        Until(game, () => state.WaveNumber == 1);
        var wall = state.Walls.Where(w => !w.IsGate && !w.IsGateWing).MinBy(w =>
            Vector2.DistanceSquared(w.Center, new Vector2(63.5f, 76.5f)))!;
        state.EnemyList.Clear();
        state.ClearAssault();
        game.HighestPopulation = game.HighestMilestone = 1_000;
        wall.Defense = WallDefenseKind.Trebuchet;
        state.NextWaveSeconds = 0;
        Until(game, () => state.WaveNumber == 2, limit: 45);
        Assert.False(state.CaveRaidRallying);
        Assert.NotEmpty(state.Enemies);
        Assert.All(state.AssaultRoster, member => Assert.Null(member.Rally));
    }

    [Fact]
    public void ReportBeforeHundredStillLeavesFullPreparationWhenMilestoneArrivesImmediately()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        Until(game, () => state.ScoutMissions[0].Reported);
        game.HighestPopulation = game.HighestMilestone = 100;
        state.Advance(game, 14);
        Assert.Equal(0, state.WaveNumber);
        Until(game, () => state.WaveNumber == 1, 2);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(250, true)]
    public void LegacyCaveKeepsItsOriginalOrcPopulationGate(int population, bool expectsOrcs)
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 256, MapHeight = 160, PersistentEnemyCave = true, StartingMoney = 100_000,
        });
        var founded = game.FoundSettlement(new(90, 40, 64, 64));
        Assert.True(founded.Success, founded.Message);
        game.HighestPopulation = game.HighestMilestone = population;
        var state = game.Settlement!;
        Assert.True(state.SpawnWave(game));
        Assert.Equal(expectsOrcs, state.AssaultRoster.Any(member => member.Kind == SiegeEnemyKind.Orc));
        Assert.DoesNotContain(state.AssaultRoster, member => member.Kind == SiegeEnemyKind.ArmoredGoblin);
        string saved = SaveGameStore.Serialize(game);
        Assert.Equal(saved, SaveGameStore.Serialize(SaveGameStore.Deserialize(saved)));
    }

    [Fact]
    public void PauseAndUndoPreserveReturningScoutAndPermanentKnowledge()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        Until(game, () => state.ScoutMissions[0].Discovered);
        game.Paused = true;
        string before = SaveGameStore.Serialize(game);
        game.Update(10);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        var session = new GameSession(game, debugSiegeMode: true);
        Assert.True(session.DebugClearGoblins().Success);
        session.RequestUndo();
        session.SelectPrompt(0);
        Assert.Equal(before, SaveGameStore.Serialize(session.Game));
    }

    [Fact]
    public void MissingReportAndInvalidOriginNeverBecomeSuccessShapedSaves()
    {
        var game = ScoutCity();
        Until(game, () => game.Settlement!.ScoutMissions[0].Discovered);
        var data = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        data["Settlement"]!["CaveScouts"]![0]!["Reported"] = true;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(data.ToJsonString()));
        data = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        data["Settlement"]!["CaveEnemyOrigins"]!.AsObject()[game.Settlement!.Enemies[0].Id.ToString()] = 999;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(data.ToJsonString()));
    }

    [Fact]
    public void ScoutInspectionDistinguishesCrowdRejectionFromCachedDryEdgeWithoutChangingMission()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        Until(game, () => state.ScoutMissions[0].ScoutId.HasValue);
        var scout = Assert.Single(state.Enemies);
        Until(game, () => scout.WalkDistance > 0);
        var mission = state.ScoutMissions[0];
        var point = new Vector2((float)scout.X, (float)scout.Y);
        var target = scout.Route[scout.RouteIndex];
        var heading = Vector2.Normalize(new Vector2(target.X + .5f, target.Y + .5f) - point);
        var blocker = point + heading * .95f;
        state.EnemyList.Add(new()
        {
            Id = state.NextEnemyId++, Kind = SiegeEnemyKind.Goblin, Tier = 1,
            X = blocker.X, Y = blocker.Y, PreviousX = blocker.X, PreviousY = blocker.Y,
            Health = 96, MaxHealth = 96, Route = [new((int)blocker.X, (int)blocker.Y)],
        });
        string before = SaveGameStore.Serialize(game);
        var trace = state.InspectCaveScout(game, mission.CaveId);
        Assert.Equal(before, SaveGameStore.Serialize(game));
        Assert.Equal(scout.Id, trace.ScoutId);
        Assert.Equal(target, trace.Goal);
        Assert.True(trace.CachedEdgeClear);
        Assert.StartsWith("crowd:", trace.NextMovement);
        Assert.True(trace.NextRequestedDistance > 0);
    }

    [Fact]
    public void NearbyFortificationNeedsRealEmergenceDiscoveryAndReturnNotSpawnAtHomeKnowledge()
    {
        var game = ScoutCity(new(75, 60, 32, 32));
        var state = game.Settlement!;
        var mission = state.ScoutMissions[0];
        Until(game, () => mission.ScoutId.HasValue);
        var scout = Assert.Single(state.Enemies);
        var home = new Vector2((float)scout.X, (float)scout.Y);
        Assert.False(mission.Emerged);
        Assert.False(mission.Discovered);
        Assert.False(mission.Reported);
        Until(game, () => mission.Discovered, 10);
        Assert.True(mission.Emerged);
        Assert.True(scout.WalkDistance >= 2);
        Assert.True(Vector2.Distance(home, new((float)scout.X, (float)scout.Y)) >= 2);
        Assert.False(mission.Reported);
        Until(game, () => mission.Reported, 10);
        Assert.Empty(state.Enemies);
        Assert.Equal(0, state.WaveNumber);
    }

    [Fact]
    public void ScoutCanPhysicallyReportAcrossWaterWithoutCreatingAnImpossibleRaidRoute()
    {
        var game = ScoutCity(new(75, 60, 32, 32));
        var state = game.Settlement!;
        var water = game.Map.Content.Terrains.Get("Water");
        for (int y = 0; y < game.Map.Height; y++) game.Map.SetTerrain(60, y, water);
        game.HighestPopulation = game.HighestMilestone = 100;
        Until(game, () => state.ScoutMissions[0].Reported, 10);
        Assert.True(state.ScoutMissions[0].Emerged);
        Assert.Empty(state.Enemies);
        Until(game, () => state.CaveFields.All(field =>
            field.SeedCursor == state.Walls.Count && field.Expanded == field.Links.Count), 60);
        state.Advance(game, SettlementState.CavePreparationSeconds + 1);
        Assert.Equal(0, state.WaveNumber);
        Assert.True(state.CaveExitBlocked);
        var trace = state.InspectCaveScout(game, state.Cave!.Id);
        Assert.Equal("isolated", trace.DryRoute);
        Assert.NotNull(trace.DryReportRouteSeconds);
        Assert.Empty(state.AssaultRoster);
    }

    [Fact]
    public void StructureSightUsesFortificationSurfacesAtFortyCellsAndSeesBuildingsWithoutWalls()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        Assert.True(state.ScoutSeesSettlement(game, new(79, 75.5f)));
        Assert.False(state.ScoutSeesSettlement(game, new(78, 75.5f)));
        state.ClearWallNetwork();
        TestCity.Stamp(game, "Motte and Bailey", new(95, 65));
        Assert.True(state.ScoutSeesSettlement(game, new(75, 75.5f)));
    }

    [Fact]
    public void ScoutSightRaysRespectTreeRockAndTerrainOccluders()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        var cell = new Pos(100, 75);
        var start = new Vector3(90.5f, 1.1f, 75.5f);
        var end = new Vector3(110.5f, 1.1f, 75.5f);
        Assert.Null(state.ScoutSightOccluder(game, start, end));
        game.Map.SetFeature(cell.X, cell.Y, game.Map.Content.Features.Get("Tree"));
        Assert.StartsWith("tree=", state.ScoutSightOccluder(game, start, end));
        game.Map.SetFeature(cell.X, cell.Y, game.Map.Content.Features.Get(DefaultFeatures.RockName));
        var part = RockArtwork.Parts(CellHash.Pick(cell.X, cell.Y, 6)).First();
        float scale = .8f + CellHash.Pick(cell.X, cell.Y, 4) * .1f;
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, CellHash.Pick(cell.X, cell.Y, 4) * MathF.PI / 2);
        var rockCenter = new Vector3(100.5f, 0, 75.5f) + Vector3.Transform(part.Center * scale, rotation);
        Assert.StartsWith("rock=", state.ScoutSightOccluder(game, rockCenter - Vector3.UnitX, rockCenter + Vector3.UnitX));
        game.Map.SetFeature(cell.X, cell.Y, null);
        game.Map.SetTerrain(cell.X, cell.Y, game.Map.Content.Terrains.Get("Hill"));
        float belowHill = TerrainSprite.Elevation(game.Map, cell.X, cell.Y) / 2;
        Assert.True(belowHill > 0);
        Assert.StartsWith("terrain=", state.ScoutSightOccluder(game, start with { Y = belowHill }, end with { Y = belowHill }));
    }

    [Fact]
    public void ReportedUnreachableCaveCannotStarveAnotherReadyOriginAndCommittedQueueCannotRelocate()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        game.Map.CaveList.Add(new(new(200, 76), BaileyGateSide.Left, 0, 2) { GeometryVersion = 1 });
        var water = game.Map.Content.Terrains.Get("Water");
        for (int y = 0; y < game.Map.Height; y++) game.Map.SetTerrain(90, y, water);
        var first = state.ScoutMissions[0];
        first.Discovered = first.Reported = true;
        first.Emerged = true;
        state.ScoutMissions.Add(new() { CaveId = 2, Discovered = true, Reported = true, Emerged = true });
        game.HighestPopulation = game.HighestMilestone = 100;
        Until(game, () => state.WaveNumber == 1, 80);
        Assert.Equal(2, state.Cave!.Id);
        Assert.Equal(24, state.AssaultRoster.Count);
        Assert.All(state.AssaultRoster, member => Assert.Equal(2, member.CaveId));
        TestCity.Stamp(game, "Cottage", state.Cave.Lane(0));
        for (int y = 0; y < game.Map.Height; y++) game.Map.SetTerrain(90, y, game.Map.Content.Terrains.Base);
        Assert.False(state.SpawnWave(game));
        state.Advance(game, 10);
        Assert.Equal(2, state.Cave.Id);
        Assert.All(state.AssaultRoster, member => Assert.Equal(2, member.CaveId));
        Assert.All(state.CaveEnemyOrigins.Values, origin => Assert.Equal(2, origin));
        string saved = SaveGameStore.Serialize(game);
        Assert.Equal(saved, SaveGameStore.Serialize(SaveGameStore.Deserialize(saved)));
    }

    [Fact]
    public void PendingFrontierSearchSurvivesSaveLoadAndIndependentWorkerContinuation()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        var mission = state.ScoutMissions[0];
        var goal = new Pos(84, 34);
        var water = game.Map.Content.Terrains.Get("Water");
        for (int y = 16; y <= 52; y++)
            for (int x = 66; x <= 102; x++)
                game.Map.SetTerrain(x, y, water);
        Until(game, () => mission.Emerged == true);
        mission.SurveyGoal = goal;
        mission.SurveySector = new(1, 0);
        mission.ExplorationRoute.Clear();
        mission.ExplorationIndex = 0;
        mission.ExplorationSearch = null;
        Until(game, () => mission.ExplorationSearch is { GoalResolved: false, GoalProbe: > 0 });
        var scout = Assert.Single(state.Enemies);
        string saved = SaveGameStore.Serialize(game);
        var loaded = SaveGameStore.Deserialize(saved);
        var fork = game.CreateSimulationSnapshot();
        Assert.Equal(saved, SaveGameStore.Serialize(loaded));
        Assert.NotSame(state.ScoutMissions[0].ExplorationSearch, fork.Settlement!.ScoutMissions[0].ExplorationSearch);
        Assert.NotSame(state.ScoutMissions[0].Surveyed, fork.Settlement.ScoutMissions[0].Surveyed);
        for (int step = 0; step < 100; step++)
        {
            double walked = scout.WalkDistance;
            state.Advance(game, .1);
            Assert.True(scout.WalkDistance > walked, $"Scout idled at route handoff {step} while exploring clear ground.");
            loaded.Settlement!.Advance(loaded, .1);
            fork.Settlement.Advance(fork, .1);
        }
        Assert.Equal(SaveGameStore.Serialize(game), SaveGameStore.Serialize(loaded));
        Assert.Equal(SaveGameStore.Serialize(game), SaveGameStore.Serialize(fork));
    }

    [Fact]
    public void ReturningScoutWaitsForStaticObstructionAndReportsOnlyAfterPhysicalArrival()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        Until(game, () => state.ScoutMissions[0].Discovered);
        int id = state.ScoutMissions[0].ScoutId!.Value;
        var water = game.Map.Content.Terrains.Get("Water");
        for (int y = 0; y < game.Map.Height; y++) game.Map.SetTerrain(60, y, water);
        Until(game, () => state.ScoutMissions[0].Blocked, 40);
        var scout = Assert.Single(state.Enemies);
        var waiting = new Vector2((float)scout.X, (float)scout.Y);
        state.Advance(game, 5);
        Assert.False(state.ScoutMissions[0].Reported);
        Assert.Equal(waiting, new Vector2((float)scout.X, (float)scout.Y));
        for (int y = 0; y < game.Map.Height; y++) game.Map.SetTerrain(60, y, game.Map.Content.Terrains.Base);
        Until(game, () => state.ScoutMissions[0].Reported, 80);
        Assert.Null(state.ScoutMissions[0].ScoutId);
        Assert.DoesNotContain(state.Enemies, enemy => enemy.Id == id);
    }

    [Fact]
    public void BlockedScoutPhysicallyYieldsThenContinuesWhenTheOtherActorClears()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        state.NextEnemyId = 2;
        Until(game, () => state.ScoutMissions[0].ScoutId.HasValue);
        var scout = Assert.Single(state.Enemies);
        Until(game, () => scout.WalkDistance > 0);
        var origin = scout.Route[0];
        var otherCell = origin.Offset(2, 0);
        var other = new SiegeEnemy
        {
            Id = 1, Kind = SiegeEnemyKind.Goblin, Tier = 1,
            X = otherCell.X + .5, Y = otherCell.Y + .5,
            PreviousX = otherCell.X + .5, PreviousY = otherCell.Y + .5,
            Health = 96, MaxHealth = 96, Route = [otherCell],
        };
        state.EnemyList.Add(other);
        Until(game, () => state.ScoutMissions[0].YieldTo == other.Id &&
            Math.Abs(scout.Y - other.Y) > scout.CollisionRadius + other.CollisionRadius + .05, 15);
        Assert.False(state.ScoutMissions[0].Reported);
        Assert.True(scout.WalkDistance > 1);
        other.Health = 0;
        double walked = scout.WalkDistance;
        Until(game, () => state.ScoutMissions[0].YieldTo is null && scout.WalkDistance > walked + 2, 15);
        Assert.Equal(2, scout.Id);
    }

    [Fact]
    public void ScoutFindsPassingBayBeyondFourCellsThroughBoundedPhysicalYieldSearch()
    {
        var game = ScoutCity(new(450, 60, 32, 32), width: 512);
        var state = game.Settlement!;
        state.NextEnemyId = 2;
        Until(game, () => state.ScoutMissions[0].ScoutId.HasValue);
        var scout = Assert.Single(state.Enemies);
        Until(game, () => scout.X >= 335);
        var mission = state.ScoutMissions[0];
        int row = (int)scout.Y;
        var water = game.Map.Content.Terrains.Get("Water");
        for (int x = 320; x <= 360; x++)
            foreach (int y in new[] { row - 1, row + 1 }) game.Map.SetTerrain(x, y, water);
        state.Advance(game, .1);
        int current = (int)scout.X;
        mission.ExplorationRoute = Enumerable.Range(current + 1, 15).Select(x => new Pos(x, row)).ToList();
        mission.ExplorationIndex = 0;
        mission.ExplorationSearch = null;
        var otherCell = new Pos(current + 3, row);
        var other = new SiegeEnemy
        {
            Id = 1, Kind = SiegeEnemyKind.Goblin, Tier = 1,
            X = otherCell.X + .5, Y = otherCell.Y + .5,
            PreviousX = otherCell.X + .5, PreviousY = otherCell.Y + .5,
            Health = 96, MaxHealth = 96, Route = [otherCell],
        };
        state.EnemyList.Add(other);
        Until(game, () => (scout.X < 320 || scout.X > 360) &&
            (Math.Abs(scout.Y - other.Y) > scout.CollisionRadius + other.CollisionRadius + .05 || scout.Route[0].Y != row), 30);
        Assert.True(scout.X < 320 || scout.X > 360);
        var bay = scout.Route[0].Y != row ? scout.Route[0] : new Pos((int)scout.X, (int)scout.Y);
        Assert.NotEqual(row, bay.Y);
        Assert.InRange(Vector2.Distance(new((float)scout.X, (float)scout.Y), new(bay.X + .5f, bay.Y + .5f)),
            0, (float)(SiegeEnemies.Goblin.MovementSpeed(1) * SettlementState.ScoutSpeedMultiplier * .1 + .0001));
        Assert.True(game.Map.TerrainAt((int)scout.X, (int)scout.Y).Buildable);
        Assert.False(mission.Reported);
        other.Health = 0;
        double walked = scout.WalkDistance;
        Until(game, () => mission.YieldTo is null && scout.WalkDistance > walked + 2, 15);
    }

    [Fact]
    public void IsolatedDrySurveyGoalIsProjectedToReachableGroundWithoutMovingOrDiscoveringRemotely()
    {
        var game = ScoutCity();
        var state = game.Settlement!;
        var water = game.Map.Content.Terrains.Get("Water");
        for (int y = 12; y <= 54; y++)
            for (int x = 60; x <= 102; x++)
                game.Map.SetTerrain(x, y, x < 64 || x > 98 || y < 16 || y > 50
                    ? water : game.Map.Content.Terrains.Base);
        var mission = state.ScoutMissions[0];
        mission.RetrySeconds = 45;
        Until(game, () => state.CaveFields.Count == 2 && state.CaveFields.All(field =>
            field.SeedCursor == state.Walls.Count && field.Expanded == field.Links.Count), 45);
        Until(game, () => mission.ScoutId.HasValue, 46);
        var scout = Assert.Single(state.Enemies);
        var original = new Pos(81, 33);
        mission.SurveyGoal = original;
        mission.SurveySector = new(1, 0);
        mission.SurveyHeading = new(1, 0);
        mission.ExplorationSearch = null;
        mission.ExplorationRoute.Clear();
        mission.ExplorationIndex = 0;
        double start = scout.WalkDistance;
        double projection = Until(game, () => mission.SurveyGoal != original, 10);
        Assert.False(mission.Discovered);
        Assert.False(mission.Reported);
        Assert.InRange(scout.WalkDistance - start, 0, projection * SiegeEnemies.Goblin.MovementSpeed(1) * 1.5 + .0001);
        Assert.Equal("reachable", state.InspectCaveScout(game, mission.CaveId).SurveyGoalDryRoute);
        Until(game, () => mission.SurveyedSectors.Contains(new(1, 0)), 80);
        Assert.NotEqual(original, mission.SurveyGoal);
        Assert.All(scout.Route, cell => Assert.True(game.Map.TerrainAt(cell.X, cell.Y).Buildable));
    }

    [Fact]
    public void NewCaveArtworkKeepsScoutMouthOpenAndUsesRealTriangleSurfacesForShotHits()
    {
        var cave = new SettlementCave(new(50, 50), BaileyGateSide.Right, 0, 1) { GeometryVersion = 1 };
        Vector3 At(float side, float depth, float height)
        {
            var point = cave.World(new(side, depth));
            return new(point.X, height, point.Y);
        }
        Assert.False(CaveArtwork.Blocks(cave, cave.World(new(-1, 1)), SiegeEnemies.Goblin.CollisionRadius(1), WorldScale.GoblinHeight));
        Assert.Null(CaveArtwork.SegmentHit(cave, At(-1, -4, 1), At(-1, 2, 1)));
        var triangles = CaveArtwork.Mesh(cave).Triangles;
        Assert.NotEmpty(triangles);
        bool Finite(Vector3 point) => float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);
        Assert.All(triangles, face => Assert.True(Finite(face.A) && Finite(face.B) && Finite(face.C)));
        var surfaces = triangles.Where(face => Vector3.Cross(face.B - face.A, face.C - face.A).LengthSquared() > 1e-10f).ToArray();
        Assert.NotEmpty(surfaces);
        output.WriteLine($"mesh-triangles={triangles.Count}, zero-area={triangles.Count - surfaces.Length}");
        foreach (var face in surfaces.Where((_, index) => index % Math.Max(1, surfaces.Length / 8) == 0))
        {
            var normal = Vector3.Normalize(Vector3.Cross(face.B - face.A, face.C - face.A));
            var center = (face.A + face.B + face.C) / 3;
            Assert.True(float.IsFinite(normal.X) && float.IsFinite(normal.Y) && float.IsFinite(normal.Z));
            var hit = CaveArtwork.SegmentHit(cave, center + normal * .02f, center - normal * .02f);
            Assert.NotNull(hit);
            Assert.InRange(hit.Value, .01f, .99f);
        }
    }

    private void WriteScoutTrace(double clock, CaveScoutTrace trace, ScoutObservation observation)
    {
        string position = trace.Position is { } point ? $"{point.X:F6},{point.Y:F6}" : "none";
        output.WriteLine($"TRACE t={clock:F1} cave={trace.CaveId} scout={trace.ScoutId} phase={trace.Phase} " +
            $"pos={position} goal={trace.Goal} index={trace.RouteIndex} visited={trace.Visited} trail={trace.Trail} " +
            $"surveyed={trace.Surveyed} frontier={trace.FrontierGoal} survey-goal={trace.SurveyGoal} " +
            $"goal-terrain={trace.SurveyGoalTerrain} goal-clear={trace.SurveyGoalBodyClear} goal-component={trace.SurveyGoalDryRoute} " +
            $"search={trace.PlanningExpanded}/{trace.PlanningNodes} yield-search={trace.YieldPlanningExpanded}/{trace.YieldPlanningNodes} " +
            $"walked={observation.Travelled:F3} still={observation.StillSeconds:F1} max-still={observation.MaximumStillSeconds:F1} " +
            $"emerged={trace.HasEmerged} blocked={trace.Blocked} retry={trace.RetrySeconds:F1} prep={trace.PreparationSeconds:F1} expeditions={trace.Expeditions} " +
            $"navigation-current={trace.NavigationCurrent} cached-edge={trace.CachedEdgeClear} " +
            $"next-request={trace.NextRequestedDistance:F6} next-movement={trace.NextMovement} " +
            $"wall-center={trace.NearestWallCenterDistance:F3} wall-footprint={trace.NearestWallFootprintDistance:F3} " +
            $"building-footprint={trace.NearestBuildingFootprintDistance:F3} sight=[{trace.Perception}] " +
            $"neighbors=[{trace.NeighborEdges}] dry-route={trace.DryRoute} dry-steps={trace.DryStepsToWallApproach} " +
            $"dry-wall={trace.DryTargetWallId} report-lower-bound={trace.GeometricReportLowerBoundSeconds:F1} " +
            $"dry-round-trip={trace.DryReportRouteSeconds:F1}");
    }

    [Fact]
    [Trait("Category", "CaveExplorationObservation")]
    [Trait("TestTier", "Extended")]
    public void MediumSeedOneExtendedScoutingObservation()
    {
        var (game, site) = NaturalScoutCity(480, 1);
        var state = game.Settlement!;
        var observations = state.ScoutMissions.ToDictionary(mission => mission.CaveId, _ => new ExtendedScoutObservation());
        var discoveries = new Dictionary<int, double>();
        var reports = new Dictionary<int, double>();
        var reachableAtCheckpoint = new HashSet<int>();
        const double stepSeconds = .1, limit = 2400;
        double clock = 0;
        output.WriteLine($"OBSERVATION_ONLY size=480 seed=1 site={site} checkpoint=600 limit={limit:0} " +
            "completion-is-not-a-600s-behavior-pass=true");
        for (int step = 1; step <= limit / stepSeconds; step++)
        {
            state.Advance(game, stepSeconds);
            clock = step * stepSeconds;
            Assert.Equal(0, state.WaveNumber);
            Assert.Equal(0, state.QueuedEnemyCount);
            Assert.InRange(state.CaveNavigationWorkLastStep, 0, SettlementState.CaveNavigationNodesPerStep);
            Assert.InRange(state.ScoutExplorationWorkLastStep, 0, SettlementState.ScoutExplorationNodesPerStep);
            foreach (var mission in state.ScoutMissions)
            {
                var observation = observations[mission.CaveId];
                var actor = mission.ScoutId is { } id ? state.Enemies.FirstOrDefault(enemy => enemy.Id == id && enemy.Health > 0) : null;
                var completed = mission.Reported && !observation.Reported ? observation.Actor : null;
                var tracked = actor ?? completed;
                double moved = tracked is not null && observation.Actor?.Id == tracked.Id
                    ? Math.Max(0, tracked.WalkDistance - observation.WalkDistance) : 0;
                Assert.InRange(moved, 0, SiegeEnemies.Goblin.MovementSpeed(1) *
                    SettlementState.ScoutSpeedMultiplier * stepSeconds + .0001);
                if (mission.Discovered) observation.ReturnDistance += moved;
                else observation.ExplorationDistance += moved;
                if (actor is null) observation.WaitingSeconds += stepSeconds;
                else if (moved > .000001) observation.MovingSeconds += stepSeconds;
                else if (mission.YieldSearch is not null || mission.YieldTo.HasValue) observation.YieldingSeconds += stepSeconds;
                else if (mission.ExplorationSearch is not null) observation.PlanningSeconds += stepSeconds;
                else if (mission.Blocked) observation.BlockedSeconds += stepSeconds;
                else observation.IdleSeconds += stepSeconds;
                observation.StillSeconds = actor is not null && moved <= .000001
                    ? observation.StillSeconds + stepSeconds : 0;
                observation.MaximumStillSeconds = Math.Max(observation.MaximumStillSeconds, observation.StillSeconds);
                observation.SearchStillSeconds = !mission.Discovered && actor is not null &&
                    mission.Emerged == true && moved <= .000001 ? observation.SearchStillSeconds + stepSeconds : 0;
                observation.MaximumSearchStillSeconds = Math.Max(observation.MaximumSearchStillSeconds, observation.SearchStillSeconds);
                observation.PeakVisited = Math.Max(observation.PeakVisited, mission.Visited.Count);
                observation.PeakSurveyed = Math.Max(observation.PeakSurveyed, mission.Surveyed.Count);
                observation.PeakSectors = Math.Max(observation.PeakSectors, mission.SurveyedSectors.Count);
                observation.PeakSearchNodes = Math.Max(observation.PeakSearchNodes,
                    Math.Max(observation.Search?.Nodes.Count ?? 0, mission.ExplorationSearch?.Nodes.Count ?? 0));
                observation.PeakYieldNodes = Math.Max(observation.PeakYieldNodes,
                    Math.Max(observation.YieldSearch?.Nodes.Count ?? 0, mission.YieldSearch?.Nodes.Count ?? 0));
                if (mission.FrontierGoal is { } goal && goal != observation.Goal)
                {
                    observation.GoalChanges++;
                    if (!observation.Goals.Add(goal)) observation.RepeatedGoals++;
                }
                bool changed = mission.Discovered != observation.Discovered || mission.Reported != observation.Reported ||
                    actor?.Id != observation.Actor?.Id;
                if (mission.Discovered && discoveries.TryAdd(mission.CaveId, clock))
                    Assert.True(mission.Emerged);
                if (mission.Reported && reports.TryAdd(mission.CaveId, clock))
                {
                    Assert.NotNull(completed);
                    var home = game.Map.Caves.Single(cave => cave.Id == mission.CaveId).Lane(2);
                    Assert.InRange(Vector2.Distance(new((float)completed!.X, (float)completed.Y),
                        new(home.X + .5f, home.Y + .5f)), 0, .001f);
                    Assert.True(mission.Emerged);
                }
                if ((step % 100 == 0 || changed) && observation.TraceCount < 192)
                {
                    output.WriteLine($"EXTENDED time={clock:F1} {state.InspectCaveScout(game, mission.CaveId)} " +
                        $"actor-double={actor?.X:R},{actor?.Y:R} " +
                        $"exploration-distance={observation.ExplorationDistance:F1} return-distance={observation.ReturnDistance:F1} " +
                        $"moving={observation.MovingSeconds:F1} planning={observation.PlanningSeconds:F1} " +
                        $"yielding={observation.YieldingSeconds:F1} blocked={observation.BlockedSeconds:F1} " +
                        $"idle={observation.IdleSeconds:F1} maximum-still={observation.MaximumStillSeconds:F1}");
                    observation.TraceCount++;
                }
                observation.Actor = actor;
                observation.WalkDistance = actor?.WalkDistance ?? 0;
                observation.Search = mission.ExplorationSearch;
                observation.YieldSearch = mission.YieldSearch;
                observation.Goal = mission.FrontierGoal;
                observation.Discovered = mission.Discovered;
                observation.Reported = mission.Reported;
            }
            if (step % 6000 == 0)
            {
                Summarize("CHECKPOINT");
                if (step == 6000)
                {
                    foreach (var cave in game.Map.Caves)
                        if (state.InspectCaveScout(game, cave.Id).DryRoute == "reachable") reachableAtCheckpoint.Add(cave.Id);
                    var missing = reachableAtCheckpoint.Where(id => !reports.ContainsKey(id)).ToArray();
                    output.WriteLine($"HISTORICAL_600_COMPARISON={(missing.Length == 0 ? "COMPLETE" : "MISS")} " +
                        $"unreported-reachable-caves={string.Join(",", missing)} " +
                        "gameplay-deadline=false " +
                        "physical-route-time-is-not-an-unaware-exploration-guarantee=true");
                }
            }
            if (step >= 6000 && reachableAtCheckpoint.Count > 0 && reachableAtCheckpoint.All(reports.ContainsKey)) break;
        }
        Summarize("FINAL_OBSERVATION");
        output.WriteLine($"OBSERVATION_END clock={clock:F1} reachable-at600={reachableAtCheckpoint.Count} " +
            $"reported={reports.Count} all-reachable-reported={reachableAtCheckpoint.Count > 0 && reachableAtCheckpoint.All(reports.ContainsKey)}");
        if (reports.Count > 0) ObserveDiagnosticRaid(game, clock);

        void Summarize(string stage)
        {
            foreach (var mission in state.ScoutMissions)
            {
                var observation = observations[mission.CaveId];
                var trace = state.InspectCaveScout(game, mission.CaveId);
                string found = discoveries.TryGetValue(mission.CaveId, out double discovery) ? discovery.ToString("F1") : "none";
                string reported = reports.TryGetValue(mission.CaveId, out double report) ? report.ToString("F1") : "none";
                string returning = reports.ContainsKey(mission.CaveId) && discoveries.ContainsKey(mission.CaveId)
                    ? (report - discovery).ToString("F1") : "none";
                output.WriteLine($"{stage} time={clock:F1} cave={mission.CaveId} discovery={found} report={reported} physical-return={returning} " +
                    $"phase={trace.Phase} position={trace.Position} goal={trace.Goal} survey-goal={trace.SurveyGoal} " +
                    $"raid-route={trace.DryRoute} sight-route-bound={trace.DryReportRouteSeconds:F1} geometric-bound={trace.GeometricReportLowerBoundSeconds:F1} " +
                    $"exploration-distance={observation.ExplorationDistance:F1} return-distance={observation.ReturnDistance:F1} " +
                    $"peak-visited={observation.PeakVisited} peak-surveyed={observation.PeakSurveyed} peak-sectors={observation.PeakSectors} " +
                    $"goal-changes={observation.GoalChanges} repeated-goals={observation.RepeatedGoals} " +
                    $"moving={observation.MovingSeconds:F1} planning={observation.PlanningSeconds:F1} yielding={observation.YieldingSeconds:F1} " +
                    $"blocked={observation.BlockedSeconds:F1} idle={observation.IdleSeconds:F1} max-still={observation.MaximumStillSeconds:F1} " +
                    $"max-search-still={observation.MaximumSearchStillSeconds:F1} " +
                    $"peak-search-nodes={observation.PeakSearchNodes} peak-yield-nodes={observation.PeakYieldNodes} expeditions={mission.Expeditions}");
            }
        }
    }

    private void ObserveDiagnosticRaid(CityGame game, double clock)
    {
        var state = game.Settlement!;
        game.HighestPopulation = game.HighestMilestone = 100;
        double elapsed = 0;
        while (state.WaveNumber == 0 && elapsed < 20)
        {
            state.Advance(game, .1);
            elapsed += .1;
        }
        output.WriteLine($"DIAGNOSTIC_MILESTONE time={clock:F1} population-high-water=100 actual-population={game.Stats.Population} " +
            $"immigration-claim=false raid-observation-end={clock + elapsed:F1} wave={state.WaveNumber} " +
            $"roster={state.AssaultRoster.Count} queued={state.QueuedEnemyCount} source={state.Cave?.Id} blocked={state.CaveExitBlocked}");
        if (state.WaveNumber == 0)
        {
            Assert.Equal(0, state.QueuedEnemyCount);
            Assert.All(state.Enemies, enemy => Assert.True(state.IsCaveScout(enemy.Id)));
            return;
        }
        Assert.Equal(1, state.WaveNumber);
        Assert.Equal(24, state.AssaultRoster.Count);
        Assert.Equal(3, state.AssaultRoster.Count(member => member.Kind == SiegeEnemyKind.Orc));
        Assert.Equal(21, state.AssaultRoster.Count(member => member.Kind == SiegeEnemyKind.ArmoredGoblin));
        int origin = state.Cave!.Id;
        Assert.True(state.CaveScouts.Single(mission => mission.CaveId == origin).Reported);
        Assert.All(state.AssaultRoster, member => Assert.Equal(origin, member.CaveId));
        Assert.All(state.Enemies.Where(enemy => !state.IsCaveScout(enemy.Id)),
            enemy => Assert.Equal(origin, state.CaveEnemyOrigins[enemy.Id]));
    }

    private static (CityGame Game, CellRect Site) NaturalScoutCity(int size, int seed)
    {
        var game = CityGame.New(new GameConfig { MapWidth = size, MapHeight = size, Seed = seed }.WithSettlementDefaults());
        Assert.Empty(game.Map.RoadCells);
        Assert.NotEmpty(game.Map.Caves);
        var original = game.Map.Caves.ToArray();
        CellRect? site = null;
        for (int y = 8; y + 72 < size && site is null; y += 16)
            for (int x = 8; x + 72 < size; x += 16)
            {
                var area = new CellRect(x, y, 64, 64);
                if (game.SettlementPlacementError(area) is not null) continue;
                site = area;
                break;
            }
        Assert.NotNull(site);
        Assert.Null(game.Map.CaveFoundingPlacementError(site.Value));
        Assert.True(game.FoundSettlement(site.Value).Success);
        Assert.Equal(original, game.Map.Caves);
        return (game, site.Value);
    }

    [Theory]
    [InlineData(320, 1)]
    [InlineData(320, 7)]
    [InlineData(320, 42)]
    [InlineData(480, 1)]
    [InlineData(480, 7)]
    [InlineData(480, 42)]
    [InlineData(640, 1)]
    [InlineData(640, 7)]
    [InlineData(640, 42)]
    [Trait("Category", "CavePlaytest")]
    [Trait("TestTier", "Extended")]
    [Trait("Purpose", "Observation")]
    public void NaturalMapSitesAreIndependentOfFoundingAndMeasureReachableVersusIsolated(int size, int seed)
    {
        var (game, founding) = NaturalScoutCity(size, seed);
        CellRect? site = founding;
        var state = game.Settlement!;
        var discoveries = new Dictionary<int, double>();
        var reports = new Dictionary<int, double>();
        var observations = state.ScoutMissions.ToDictionary(mission => mission.CaveId, _ => new ScoutObservation());
        double clock = 0;
        const double checkpoint = 600;
        output.WriteLine($"OBSERVATION_ONLY checkpoint={checkpoint:0} gameplay-deadline=false " +
            "physical-route-time-excludes-unaware-exploration=true");
        for (int step = 1; step <= 6000; step++)
        {
            long expanded = state.CaveNavigationExpanded;
            state.Advance(game, .1);
            clock = step * .1;
            Assert.Equal(0, state.WaveNumber);
            Assert.Equal(0, state.QueuedEnemyCount);
            Assert.All(state.Enemies, enemy => Assert.True(state.IsCaveScout(enemy.Id)));
            Assert.InRange(state.CaveNavigationExpanded - expanded, 0, SettlementState.CaveNavigationNodesPerStep);
            Assert.InRange(state.CaveNavigationWorkLastStep, 0, SettlementState.CaveNavigationNodesPerStep);
            Assert.InRange(state.ScoutExplorationWorkLastStep, 0, SettlementState.ScoutExplorationNodesPerStep);
            foreach (var mission in state.ScoutMissions)
            {
                if (mission.Discovered) discoveries.TryAdd(mission.CaveId, clock);
                if (mission.Reported) reports.TryAdd(mission.CaveId, clock);
                var observation = observations[mission.CaveId];
                var scout = mission.ScoutId is { } id ? state.Enemies.FirstOrDefault(enemy => enemy.Id == id && enemy.Health > 0) : null;
                var completed = mission.Reported && !observation.Reported ? observation.Actor : null;
                if (mission.Discovered) Assert.True(mission.Emerged);
                if (completed is not null)
                {
                    var home = game.Map.Caves.Single(cave => cave.Id == mission.CaveId).Lane(2);
                    Assert.InRange(Vector2.Distance(new((float)completed.X, (float)completed.Y),
                        new(home.X + .5f, home.Y + .5f)), 0, .001f);
                }
                if (mission.Reported && !observation.Reported) Assert.NotNull(completed);
                bool changed = observation.Id != mission.ScoutId || observation.Expeditions != mission.Expeditions ||
                    observation.Discovered != mission.Discovered || observation.Reported != mission.Reported ||
                    observation.Blocked != mission.Blocked;
                var tracked = scout ?? completed;
                double travelled = tracked is not null && observation.Id == tracked.Id
                    ? Math.Max(0, tracked.WalkDistance - observation.WalkDistance) : 0;
                Assert.InRange(travelled, 0,
                    SiegeEnemies.Goblin.MovementSpeed(1) * SettlementState.ScoutSpeedMultiplier * .1 + .0001);
                observation.Travelled += travelled;
                observation.StillSeconds = scout is not null && observation.Id == scout.Id && travelled <= .000001
                    ? observation.StillSeconds + .1 : 0;
                observation.MaximumStillSeconds = Math.Max(observation.MaximumStillSeconds, observation.StillSeconds);
                observation.PeakVisited = Math.Max(observation.PeakVisited, mission.Visited.Count);
                observation.PeakTrail = Math.Max(observation.PeakTrail, mission.Trail.Count);
                if (scout is not null) observation.FirstSpawn ??= clock;
                bool stalled = observation.StillSeconds >= 1 && observation.StillSeconds < 1.1;
                if ((step == 1 || step % 100 == 0 || changed || stalled) &&
                    (observation.TraceCount < 96 || step == 6000))
                {
                    WriteScoutTrace(clock, state.InspectCaveScout(game, mission.CaveId), observation);
                    observation.TraceCount++;
                }
                observation.Id = mission.ScoutId;
                observation.Actor = scout;
                observation.WalkDistance = scout?.WalkDistance ?? 0;
                observation.Expeditions = mission.Expeditions;
                observation.Discovered = mission.Discovered;
                observation.Reported = mission.Reported;
                observation.Blocked = mission.Blocked;
            }
        }
        int reachable = game.Map.Caves.Count(cave =>
            state.CaveRoute(game, cave.Lane(2), SiegeEnemies.Goblin.CollisionRadius(1)) is not null);
        var field = Assert.Single(state.CaveFields, field => field.Radius == SiegeEnemies.Goblin.CollisionRadius(1));
        Assert.Equal(field.Links.Count, field.Expanded);
        var finalTraces = game.Map.Caves.Select(cave => state.InspectCaveScout(game, cave.Id)).ToArray();
        var knownRouteWithinCheckpoint = finalTraces.Where(trace => trace.DryRoute == "reachable" &&
            trace.DryReportRouteSeconds is { } routeSeconds && routeSeconds <= checkpoint).ToArray();
        output.WriteLine($"size={size}, seed={seed}, founding={site.Value}, seeded={game.Map.Caves.Count}, dry-reachable={reachable}, " +
            $"isolated={game.Map.Caves.Count - reachable}, found={discoveries.Count}, reported={reports.Count}, " +
            $"known-sight-route-within-checkpoint={knownRouteWithinCheckpoint.Length}, clock={clock:F1}s, expanded={state.CaveNavigationExpanded}, " +
            $"maximum-report-lower-bound={finalTraces.Max(trace => trace.GeometricReportLowerBoundSeconds):F1}s, " +
            $"first-discovery={(discoveries.Count > 0 ? discoveries.Values.Min().ToString("F1") : "none")}, " +
            $"first-report={(reports.Count > 0 ? reports.Values.Min().ToString("F1") : "none")}");
        foreach (var cave in game.Map.Caves)
        {
            var trace = finalTraces.Single(trace => trace.CaveId == cave.Id);
            var observation = observations[cave.Id];
            output.WriteLine($"cave={cave.Id}, mouth={cave.Mouth}, " +
                $"discovery={(discoveries.TryGetValue(cave.Id, out double discovery) ? discovery.ToString("F1") : "not yet")}, " +
                $"report={(reports.TryGetValue(cave.Id, out double report) ? report.ToString("F1") : "not yet")}, " +
                $"spawn={observation.FirstSpawn:F1}, peak-visited={observation.PeakVisited}, peak-trail={observation.PeakTrail}, " +
                $"walked={observation.Travelled:F1}, maximum-still={observation.MaximumStillSeconds:F1}, " +
                $"report-lower-bound={trace.GeometricReportLowerBoundSeconds:F1}, dry-round-trip={trace.DryReportRouteSeconds:F1}, " +
                $"physically-impossible-within-checkpoint={trace.GeometricReportLowerBoundSeconds > checkpoint}");
        }
        var missingDiscovery = knownRouteWithinCheckpoint.Where(trace => !discoveries.ContainsKey(trace.CaveId)).Select(trace => trace.CaveId).ToArray();
        var missingReport = knownRouteWithinCheckpoint.Where(trace => !reports.ContainsKey(trace.CaveId)).Select(trace => trace.CaveId).ToArray();
        output.WriteLine($"HISTORICAL_600_COMPARISON={(missingReport.Length == 0 ? "COMPLETE" : "MISS")} " +
            $"undiscovered-with-known-route={string.Join(",", missingDiscovery)} " +
            $"unreported-with-known-route={string.Join(",", missingReport)} gameplay-deadline=false");
        if (reports.Count > 0) ObserveDiagnosticRaid(game, clock);
    }
}
