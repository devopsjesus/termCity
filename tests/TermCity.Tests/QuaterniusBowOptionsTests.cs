using TermCity.GodotApp;

namespace TermCity.Tests;

public class QuaterniusBowOptionsTests
{
    [Fact]
    public void IsolatedBowPlaygroundStillRequiresExplicitTrialOptIn()
    {
        Assert.False(GodotOptions.Parse([]).QuaterniusBowTrial);
        Assert.False(GodotOptions.Parse(["--hero-playground"]).QuaterniusBowTrial);
        var trial = GodotOptions.Parse(["--quaternius-bow-trial"]);
        Assert.True(trial.QuaterniusBowTrial);
        Assert.True(trial.HeroPlayground);
        Assert.True(trial.Config.HeroPrototype);
        Assert.False(trial.SmokeTest);
    }

    [Fact]
    public void DefaultBowArtworkDoesNotEnableHeroesWhenLoading()
    {
        var saved = GodotOptions.Parse(["--load", "/tmp/hero-free-city.json"]);
        Assert.True(saved.Load);
        Assert.False(saved.Config.HeroPrototype);
        Assert.False(saved.HeroPlayground);
        Assert.False(saved.QuaterniusBowTrial);
    }

    [Fact]
    public void BowAndRangedDiagnosticsRemainSeparate()
    {
        var smoke = GodotOptions.Parse(["--quaternius-bow-smoke-test"]);
        Assert.True(smoke.QuaterniusBowTrial && smoke.QuaterniusBowSmokeTest && smoke.SmokeTest);
        Assert.True(GodotOptions.Parse(["--quaternius-bow-trial", "--hero-ranged-smoke-test"]).HeroRangedSmokeTest);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-bow-smoke-test", "--hero-ranged-smoke-test"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-bow-trial", "--hero-smoke-test"]));
    }

    [Theory]
    [InlineData("--load")]
    [InlineData("--dump-map")]
    [InlineData("--quaternius-house-trial")]
    [InlineData("--debug-siege")]
    public void TrialRejectsOtherSaveAndPresetContexts(string incompatible)
    {
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--quaternius-bow-trial", incompatible]));
    }
}
