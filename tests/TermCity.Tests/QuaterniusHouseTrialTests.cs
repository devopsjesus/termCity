using TermCity.Core.Simulation;
using TermCity.Core.Persistence;
using TermCity.GodotApp;

namespace TermCity.Tests;

public class QuaterniusHouseTrialTests
{
    [Fact]
    public void TrialIsExplicitIsolatedAndCannotReplaceALoadedCity()
    {
        Assert.False(GodotOptions.Parse([]).QuaterniusHouseTrial);
        if (!CityGame.DebugToolsAvailable)
        {
            Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-house-trial"]));
            return;
        }
        var options = GodotOptions.Parse(["--quaternius-house-trial"]);
        Assert.True(options.HeroPlayground);
        Assert.True(options.QuaterniusHouseTrial);
        Assert.False(options.SmokeTest);
        Assert.Equal(QuaterniusHouseMode.Merged, options.QuaterniusHouseMode);
        var smoke = GodotOptions.Parse(["--quaternius-house-smoke-test", "--quaternius-house-mode", "Modules"]);
        Assert.True(smoke.SmokeTest && smoke.QuaterniusHouseSmokeTest && smoke.QuaterniusHouseTrial);
        Assert.Equal(QuaterniusHouseMode.Modules, smoke.QuaterniusHouseMode);
        var walking = GodotOptions.Parse(["--hero-walking-smoke-test", "--quaternius-house-mode", "Current"]);
        Assert.True(walking.HeroWalkingSmokeTest && walking.SmokeTest);
        Assert.Equal(QuaterniusHouseMode.Current, walking.QuaterniusHouseMode);
        Assert.True(GodotOptions.Parse(["--quaternius-house-trial", "--quaternius-house-populated"]).QuaterniusHousePopulated);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-house-populated"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(
            ["--quaternius-house-smoke-test", "--hero-walking-smoke-test"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-house-trial", "--load", "/tmp/city.json"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-house-trial", "--size", "CHI"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-house-trial", "--hero-performance-test"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-house-mode", "Modules"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-house-trial", "--quaternius-house-mode", "99"]));
    }

    [Fact]
    public void PlaygroundKeepsItsLogicalHouseAndProvidesAPeacefulInspectionApproach()
    {
        if (!CityGame.DebugToolsAvailable)
        {
            Assert.Throws<InvalidOperationException>(() => HeroPlayground.CreateQuaterniusHouseTrial(42));
            return;
        }
        var baseline = HeroPlayground.Create(42);
        var trial = HeroPlayground.CreateQuaterniusHouseTrial(42);
        var anchor = HeroPlayground.QuaterniusHouseAnchor;
        var original = baseline.Map.BuildingFootprintAt(41, 32);
        var expanded = trial.Map.BuildingFootprintAt(anchor.X, anchor.Y);
        Assert.All(original.Cells(), p => Assert.True(expanded.Contains(p)));
        Assert.Equal("Cottage", trial.Map.BuildingAt(anchor.X, anchor.Y)!.Name);
        Assert.Equal(baseline.Settlement!.Bounds, trial.Settlement!.Bounds);
        Assert.Empty(trial.Settlement.Enemies);
        Assert.Equal(trial.Settlement.NextWaveIntervalSeconds, trial.Settlement.NextWaveSeconds);
        Assert.NotNull(trial.Hero);
        Assert.True(trial.Hero.Z > expanded.Bottom);
        Assert.Equal(0, trial.Hero.Yaw);
        var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(trial));
        Assert.Equal(trial.Hero.Position, restored.Hero!.Position);
        Assert.Equal(trial.Map.BuildingFootprints, restored.Map.BuildingFootprints);
        foreach (var plot in HeroPlayground.QuaterniusHousePlots)
        {
            Assert.Equal(plot, trial.Map.BuildingFootprintAt(plot.X, plot.Y));
            Assert.Equal("Cottage", trial.Map.BuildingAt(plot.X, plot.Y)!.Name);
            Assert.DoesNotContain(baseline.Settlement.Bounds.Cells(), p =>
                plot.Contains(p) && baseline.Map.BuildingAt(p.X, p.Y) is { Name: not "Cottage" });
            Assert.All(plot.Cells(), p =>
            {
                Assert.Equal(baseline.Map.TerrainAt(p.X, p.Y).Name, trial.Map.TerrainAt(p.X, p.Y).Name);
                Assert.Equal(baseline.Map.HasRoad(p.X, p.Y), trial.Map.HasRoad(p.X, p.Y));
                Assert.True(trial.Map.TerrainAt(p.X, p.Y).Buildable);
                Assert.False(trial.Map.HasRoad(p.X, p.Y));
            });
        }
        Assert.Equal(0, trial.Stats.Population);
        var populated = HeroPlayground.CreateQuaterniusHouseTrial(42, populated: true);
        Assert.Equal(100, populated.Stats.Population);
        Assert.Equal(100, SaveGameStore.Deserialize(SaveGameStore.Serialize(populated)).Stats.Population);
    }
}
