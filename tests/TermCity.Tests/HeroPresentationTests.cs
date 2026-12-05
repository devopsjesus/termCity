using System.Numerics;
using TermCity.Core.Persistence;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HeroPresentationTests
{
    [Fact]
    public async Task PendingWalkingAdvancesTheViewWithoutMutatingAuthority()
    {
        var game = HeroPlayground.Create();
        game.Hero!.SetPosition(new(42, 0, 45));
        await using var session = new GameSession(game, showGuide: false);
        session.SetHeroCollision(Floor());
        Assert.True(session.ToggleHeroControl());
        game.Paused = false;
        session.SetHeroInput(0, 1, 0, HeroButtons.None);
        session.UpdateResponsive(.12);
        string before = SaveGameStore.Serialize(game);
        var view = session.PredictHeroWalkingPosition(0);
        Assert.InRange(view.X - game.Hero.X, HeroState.WalkSpeed * .12f - .001f, HeroState.WalkSpeed * .12f + .001f);
        Assert.Equal(game.Hero.Z, view.Z);
        Assert.Equal(before, SaveGameStore.Serialize(game));
    }

    [Fact]
    public async Task ViewPredictionIsBoundedAndClippedByTheRealCollisionPacket()
    {
        var game = HeroPlayground.Create();
        game.Hero!.SetPosition(new(42, 0, 45));
        await using var session = new GameSession(game, showGuide: false);
        session.SetHeroCollision(Floor());
        Assert.True(session.ToggleHeroControl());
        game.Paused = false;
        session.SetHeroInput(0, 1, 0, HeroButtons.None);
        session.UpdateResponsive(.5);
        Assert.InRange(session.PredictHeroWalkingPosition(0).X - game.Hero.X,
            HeroState.WalkSpeed * .2f - .001f, HeroState.WalkSpeed * .2f + .001f);
        session.SetHeroCollision(Floor(new HeroCollisionBox(new(42.4f, 1, 45), new(.1f, 2, 4), Quaternion.Identity)));
        Assert.InRange(session.PredictHeroWalkingPosition(0).X - game.Hero.X, .06f, .071f);
    }

    [Fact]
    public async Task PausedClimbingAndCombatPresentationStayAuthoritative()
    {
        var game = HeroPlayground.Create();
        game.Hero!.SetPosition(new(42, 0, 45));
        await using var session = new GameSession(game, showGuide: false);
        session.SetHeroCollision(Floor());
        Assert.True(session.ToggleHeroControl());
        game.Paused = false;
        session.SetHeroInput(0, 1, 0, HeroButtons.None);
        session.UpdateResponsive(.1);
        game.Paused = true;
        Assert.Equal(game.Hero.Position, session.PredictHeroWalkingPosition(0));
        game.Paused = false;
        game.Hero.IsClimbing = true;
        Assert.Equal(game.Hero.Position, session.PredictHeroWalkingPosition(0));
        game.Hero.IsClimbing = false;
        game.Hero.IsWading = true;
        Assert.Equal(game.Hero.Position, session.PredictHeroWalkingPosition(0));
        game.Hero.IsWading = false;
        game.Hero.WaterRescuePending = true;
        Assert.Equal(game.Hero.Position, session.PredictHeroWalkingPosition(0));
        game.Hero.WaterRescuePending = false;
        game.Hero.AttackSeconds = .3;
        Assert.Equal(game.Hero.Position, session.PredictHeroWalkingPosition(0));
        game.Hero.AttackSeconds = -1;
        session.SetHeroInput(0, 1, 0, HeroButtons.Attack);
        Assert.Equal(game.Hero.Position, session.PredictHeroWalkingPosition(0));
    }

    private static HeroCollisionWorld Floor(params HeroCollisionBox[] extra) => new(
        new(new(0, -10, 0), new(128, 40, 128)),
        boxes: new[] { new HeroCollisionBox(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity) }.Concat(extra));
}
