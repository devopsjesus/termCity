using System.Text.Json.Nodes;
using TermCity.Core.Persistence;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using TermCity.Core.Session;
using TermCity.Core.Rendering;
using TermCity.GodotApp;

namespace TermCity.Tests;

public class HeroPrototypeTests
{
    [Fact]
    public void FounderIsStandardForNewSettlementsAndRejectsRetrofittingOrMixedDiagnostics()
    {
        Assert.True(GodotOptions.Parse([]).Config.HeroPrototype);
        Assert.False(GodotOptions.Parse(["--no-hero"]).Config.HeroPrototype);
        Assert.True(GodotOptions.Parse(["--hero-prototype"]).Config.HeroPrototype);
        Assert.True(GodotOptions.Parse(["--hero-playground"]).HeroPlayground);
        Assert.True(GodotOptions.Parse(["--hero-peacetime-performance-test", "--load", "/tmp/hero.json"]).HeroPeacetimePerformanceTest);
        Assert.False(GodotOptions.Parse(["--hero-performance-test"]).HeroPeacetimePerformanceTest);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-peacetime-performance-test"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-performance-test", "--hero-peacetime-performance-test",
            "--load", "/tmp/hero.json"]));
        Assert.True(GodotOptions.Parse(["--hero-playground", "--load"]).Load);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-ladder-smoke-test", "--load", "/tmp/hero.json"]));
        Assert.True(GodotOptions.Parse(["--hero-smoke-test"]).HeroSmokeTest);
        Assert.True(GodotOptions.Parse(["--hero-performance-test", "--hero-ranged-loadouts"]).HeroRangedLoadouts);
        Assert.True(GodotOptions.Parse(["--hero-ranged-smoke-test"]).HeroRangedSmokeTest);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-ranged-loadouts"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-ranged-smoke-test", "--hero-ladder-smoke-test"]));
        Assert.True(GodotOptions.Parse(["--hero-smoke-test", "--load", "/tmp/embedded-hero.json"]).HeroSmokeTest);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-smoke-test", "--load"]));
        Assert.True(GodotOptions.Parse(["--hero-performance-test"]).HeroPerformanceTest);
        Assert.True(GodotOptions.Parse(["--hero-ladder-smoke-test"]).HeroLadderSmokeTest);
        Assert.True(GodotOptions.Parse(["--hero-performance-test", "--load", "/tmp/hero-checkpoint.json"]).Load);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-prototype", "--load", "/tmp/existing.json"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-smoke-test", "--hero-performance-test"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-playground", "--perspective-smoke-test"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-performance-test", "--load"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--hero-ladder-smoke-test", "--hero-smoke-test"]));
    }

    [Fact]
    public async Task PossessionRestoresCommandSpeedOnExitAndOnLoad()
    {
        var game = Founded();
        game.Speed = GameSpeed.Fast;
        await using var session = new GameSession(game);
        session.SetHeroCollision(HeroMovementTests.Floor());
        Assert.True(session.ToggleHeroControl());
        Assert.Equal(GameSpeed.Slow, game.Speed);
        session.SetSpeed(GameSpeed.Medium);
        Assert.Equal(GameSpeed.Slow, game.Speed);
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(GameSpeed.Fast, loaded.Speed);
        Assert.False(loaded.Hero!.DirectControl);
        session.LeaveHeroControl();
        Assert.Equal(GameSpeed.Fast, game.Speed);
    }

    [Fact]
    public void PlaygroundRoundTripsWithoutChangingItsCourseWhenRenamed()
    {
        var game = HeroPlayground.Create();
        Assert.True(game.RenameCity("New Haven").Success);
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.NotNull(loaded.Hero);
        Assert.True(loaded.Config.HeroPracticeCourse);
        Assert.Single(loaded.Settlement!.Enemies);
    }

    internal static CityGame Founded(bool enabled = true)
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 128, MapHeight = 128, HeroPrototype = enabled,
            FireIgnitionPerBuildingWeek = 0, RaidChancePerWeek = 0, FloodChancePerWeek = 0,
            OutbreakChancePerWeek = 0,
        }, rules: CityRules.Full);
        foreach (int i in game.Map.RoadCells.ToArray())
            game.Map.SetRoad(i % game.Map.Width, i / game.Map.Width, false);
        game.Touch();
        Assert.True(game.FoundSettlement(new(15, 25, 64, 64)).Success);
        return game;
    }

    [Fact]
    public void FounderIsCreatedOnlyByOptedInSuccessfulFounding()
    {
        var game = Founded();
        var hero = Assert.IsType<HeroState>(game.Hero);
        Assert.True(game.Map.TerrainAt((int)hero.X, (int)hero.Z).Buildable);
        var area = game.Map.BuildingFootprints.Values.Single(p => game.Map.BuildingAt(p.X, p.Y)!.Name == "Motte and Bailey");
        var entrance = HallEntranceLayout.ForBuilding(game.Map, area, game.Map.BuildingAt(area.X, area.Y)!);
        Assert.Equal(entrance.Feet, hero.Position);
        Assert.Equal(hero.Position, new System.Numerics.Vector3(hero.RallyX, hero.RallyY, hero.RallyZ));
        Assert.True(hero.RallyOnHallSteps);
        Assert.Equal(entrance.Outward.X, -MathF.Sin(hero.Yaw), 5);
        Assert.Equal(entrance.Outward.Y, -MathF.Cos(hero.Yaw), 5);
        Assert.False(game.FoundSettlement(new(15, 25, 64, 64)).Success);
        Assert.Same(hero, game.Hero);
        Assert.Null(Founded(false).Hero);
    }

    [Fact]
    public void AirborneActionsSurviveSaveButPossessionAndHeldInputDoNot()
    {
        var game = Founded();
        var hero = game.Hero!;
        hero.Y += 1; hero.Grounded = false; hero.VelocityY = -2;
        hero.AttackSeconds = .4; hero.HitEnemyIds = [14, 17];
        hero.RollSeconds = .2; hero.RollX = 1;
        hero.AcknowledgedInput = 18; hero.DirectControl = true;
        hero.PendingButtons = HeroButtons.Jump;
        hero.Input = new(18, 1, 0, 0, HeroButtons.Sprint);
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(hero.Position, loaded.Hero!.Position);
        Assert.Equal(-2, loaded.Hero.VelocityY);
        Assert.Equal(.4, loaded.Hero.AttackSeconds);
        Assert.Equal([14, 17], loaded.Hero.HitEnemyIds);
        Assert.False(loaded.Hero.DirectControl);
        Assert.Equal(default, loaded.Hero.Input);
        Assert.Equal(HeroButtons.Jump, loaded.Hero.PendingButtons);
    }

    [Fact]
    public void WorkerSnapshotIsIsolatedAndPublicationPreservesFounderIdentity()
    {
        var game = Founded();
        var hero = game.Hero!;
        hero.Route = [new Pos(30, 30)];
        var snapshot = game.CreateSimulationSnapshot();
        snapshot.Hero!.Health -= 12;
        snapshot.Hero.Route[0] = new(31, 31);
        Assert.Equal(HeroState.MaximumHealth, hero.Health);
        Assert.Equal(new Pos(30, 30), hero.Route[0]);
        game.PublishSimulationSnapshot(snapshot, [], copyMap: false);
        Assert.Same(hero, game.Hero);
        Assert.Equal(HeroState.MaximumHealth - 12, hero.Health);
    }

    [Fact]
    public void LegacySavesStayHeroFreeAndInvalidHeroStateIsRejected()
    {
        string old = SaveGameStore.Serialize(Founded(false));
        var data = JsonNode.Parse(old)!.AsObject();
        data["Config"]!.AsObject().Remove("HeroPrototype");
        Assert.Null(SaveGameStore.Deserialize(data.ToJsonString()).Hero);
        data = JsonNode.Parse(SaveGameStore.Serialize(Founded()))!.AsObject();
        data["Hero"]!["Health"] = -1;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(data.ToJsonString()));
        data["Hero"] = null;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(data.ToJsonString()));
    }
}
