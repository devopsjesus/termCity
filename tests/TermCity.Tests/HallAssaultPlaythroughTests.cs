using TermCity.Core.Persistence;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HallAssaultPlaythroughTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("TestTier", "Extended")]
    public void CaveRaidCanDestroyAnUndefendedHallOrBeRepelledWithMinedMaterials(bool defend)
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 160,
            MapHeight = 120,
            GenerateRoads = false,
            ManualStarterUtilities = true,
            HallAssaults = true,
            HallMaterialEconomy = true,
            CaveScouting = true,
            PersistentEnemyCave = true,
        }, rules: CityRules.Full);
        foreach (int i in game.Map.RoadCells.ToArray())
        {
            var p = game.Map.PosOf(i);
            game.Map.SetRoad(p.X, p.Y, false);
        }
        game.Map.CaveList.Clear();
        game.Map.CaveList.Add(new(new(40, 76), BaileyGateSide.Right, 0, 1));
        var bounds = new CellRect(77, 50, 46, 50);
        var founded = game.FoundSettlement(bounds);
        Assert.True(founded.Success, founded.Message);
        var siege = game.Settlement!;
        Place("Town Well", 88, 65);
        Place("Woodlot", 85, 82);
        var trees = new CellRect(127, 73, 3, 1);
        var hills = new CellRect(127, 83, 3, 1);
        foreach (var p in trees.Cells()) game.Map.SetFeature(p.X, p.Y, game.Map.Content.Features.Get("Tree"));
        foreach (var p in hills.Cells()) game.Map.SetTerrain(p.X, p.Y, game.Map.Content.Terrains.Get("Hill"));
        Place("Quarry", 109, 84);
        Assert.True(game.DesignateHarvest(trees, false).Success);
        Assert.True(game.DesignateHarvest(hills, true).Success);
        Assert.NotNull(game.HallUpgradeError());
        game.Paused = false;
        game.Speed = GameSpeed.Medium;
        var session = new GameSession(game);
        bool mined = false;
        for (int step = 0; step < 1_800 && (game.HallUpgradeError() is not null ||
            defend && game.Stockpile.Wood < game.NextHallCost.Wood + 20); step++)
        {
            game.Update(.1);
            mined |= game.LastMaterialOutput.Wood > 0 && game.LastMaterialOutput.Stone > 0;
            Assert.Equal(0, siege.WaveNumber);
        }
        Assert.True(mined);
        Assert.True(game.UpgradeHall().Success);
        if (defend)
        {
            Place("Guard Post", 96, 59);
            var barracks = game.Map.Content.Buildings.Get("Archer Barracks");
            var site = bounds.Cells().First(p => game.CanPlaceBuilding(barracks, p.X, p.Y));
            Place(barracks.Name, site.X, site.Y);
        }
        int raidSize = 0;
        bool defendersReady = false;
        bool sawBreach = false;
        for (int step = 0; step < 3_000 && !siege.HallDestroyed; step++)
        {
            game.Update(.1);
            if (raidSize == 0 && siege.WaveNumber == 1)
            {
                raidSize = siege.Enemies.Count + siege.QueuedEnemyCount;
                defendersReady = siege.Defenders.Any(unit => unit.Kind == DefenderKind.Archer) &&
                    siege.Defenders.Any(unit => unit.Kind == DefenderKind.Soldier);
                Assert.Contains(siege.CaveScouts, scout => scout.Reported && scout.PreparationSeconds == 0);
            }
            sawBreach |= siege.InteriorRaid is not null;
            if (defend && raidSize > 0 && !siege.AssaultUnfinished) break;
        }
        Assert.Equal(24, raidSize);
        if (defend)
        {
            Assert.True(defendersReady);
            Assert.False(siege.HallDestroyed);
            Assert.False(siege.AssaultUnfinished);
        }
        else
        {
            Assert.True(sawBreach);
            Assert.True(siege.HallDestroyed, $"Hall {siege.HallHealth}; survey {siege.RaidSurvey.Count}; hall sight {siege.SpottedHall}; " +
                $"attackers {string.Join("; ", siege.Enemies.Select(e => $"{e.Kind}@{e.X:F1},{e.Y:F1}"))}.");
            Assert.Equal("Settlement lost", session.Prompt?.Title);
            var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
            Assert.True(restored.Settlement!.HallDestroyed);
            double elapsed = restored.ElapsedDays;
            restored.Paused = false;
            restored.Update(.2);
            restored.AdvanceDay();
            Assert.Equal(elapsed, restored.ElapsedDays);
        }

        void Place(string name, int x, int y)
        {
            var result = game.PlaceBuilding(game.Map.Content.Buildings.Get(name), new(x, y, 1, 1));
            Assert.True(result.Success, result.Message);
        }
    }

    [Fact]
    public void OrcBetweenBreachWaypointsCanRejoinFromAnUnmappedCell()
    {
        var game = TestCity.Flat();
        var siege = new SettlementState(new(30, 30, 30, 30), terrain: game.Map);
        var orc = new SiegeEnemy
        {
            Id = 1, Kind = SiegeEnemyKind.Orc, Tier = 1, Health = 100,
            X = 24.7, Y = 40.35, PreviousX = 24.7, PreviousY = 40.35,
        };
        siege.EnemyList.Add(orc);
        var entry = new Pos(25, 40);
        var field = new Dictionary<Pos, (Pos Next, int Distance)> { [entry] = (entry, 0) };
        for (int tick = 0; tick < 10 && orc.X < 25.49; tick++)
        {
            orc.PreviousX = orc.X;
            orc.PreviousY = orc.Y;
            Assert.True(siege.TryEntryDetour(game, orc, new((int)orc.X, (int)orc.Y),
                new((float)orc.X, (float)orc.Y), .2, field));
        }
        Assert.InRange(orc.X, 25.49, 25.51);
        Assert.InRange(orc.Y, 40.49, 40.51);
    }

    [Fact]
    public void StalledGoblinPassesAStationaryRaiderWithoutBodyOverlap()
    {
        var game = TestCity.Flat();
        var siege = new SettlementState(new(30, 30, 30, 30), terrain: game.Map);
        var follower = new SiegeEnemy
        {
            Id = 1, Kind = SiegeEnemyKind.ArmoredGoblin, Tier = 1, Health = 100,
            X = 24.3, Y = 40.5, BlockedSeconds = .6,
        };
        var blocker = new SiegeEnemy
        {
            Id = 2, Kind = SiegeEnemyKind.ArmoredGoblin, Tier = 1, Health = 100,
            X = 25.3, Y = 40.5, PreviousX = 25.3, PreviousY = 40.5,
        };
        siege.EnemyList.AddRange([follower, blocker]);
        var field = new CellRect(20, 37, 10, 7).Cells().ToDictionary(p => p, p => (p.Offset(1, 0), 30 - p.X));
        double separation = follower.CollisionRadius + blocker.CollisionRadius;

        for (int tick = 0; tick < 40 && follower.X < 26.4; tick++)
        {
            follower.PreviousX = follower.X;
            follower.PreviousY = follower.Y;
            Assert.True(siege.TryEntryDetour(game, follower, new((int)follower.X, (int)follower.Y),
                new((float)follower.X, (float)follower.Y), .2, field));
            Assert.True(System.Numerics.Vector2.Distance(
                new((float)follower.X, (float)follower.Y), new((float)blocker.X, (float)blocker.Y)) >= separation - .0001);
        }
        Assert.True(follower.X >= 26.4);
    }

    [Fact]
    public void AnUnseenHallBehindAnInnerWallRequiresAnotherBreach()
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 128,
            MapHeight = 120,
            HallMaterialEconomy = true,
            HallAssaults = true,
            ManualStarterUtilities = true,
            GenerateRoads = false,
        });
        var bounds = new CellRect(35, 40, 42, 34);
        Assert.True(game.FoundSettlement(bounds).Success);
        var siege = game.Settlement!;
        game.HallTier = 2;
        game.Stockpile = game.StorageCapacity;
        var barrier = game.BuildWallRun(new(47.5f, 40.5f), new(47.5f, 73.5f));
        Assert.True(barrier.Success, barrier.Message);
        var inner = siege.Walls.Where(w => !w.IsOriginal && !w.IsTower && w.Cell.X == 47).ToArray();
        Assert.NotEmpty(inner);
        var outer = siege.Walls.Single(w => w.Cell == new Pos(35, 49));
        foreach (var wall in siege.Walls.Where(w => w.Cell.X == 35 && Math.Abs(w.Cell.Y - 49) <= 3))
            wall.Health = 0;
        siege.EnemyList.Clear();
        siege.WaveNumber = 1;
        siege.NextWaveSeconds = 120;
        siege.EnemyList.Add(new SiegeEnemy
        {
            Id = siege.NextEnemyId++,
            Kind = SiegeEnemyKind.ArmoredGoblin,
            Tier = 1,
            X = 34.5,
            Y = 49.5,
            Health = 500,
            MaxHealth = 500,
            Route = [new(34, 49), outer.Cell],
        });
        siege.BeginInteriorRaid(game, outer);
        for (int step = 0; step < 3_000 && siege.SpottedHall is null; step++)
        {
            siege.ProjectileList.Clear();
            siege.Advance(game, SettlementState.StepSeconds);
        }
        Assert.True(inner.Any(w => w.Health == 0),
            $"Hall spotted at {siege.SpottedHall}; survey {siege.RaidSurvey.Count}; " +
            $"attackers {string.Join("; ", siege.Enemies.Select(e => $"{e.X:F1},{e.Y:F1}"))}.");
        Assert.NotNull(siege.SpottedHall);
    }
}
