using System.Numerics;
using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HeroMovementTests
{
    internal static HeroCollisionWorld Floor() => new(new(new(0, -10, 0), new(128, 100, 128)),
        boxes: [new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity)], version: 1);

    [Fact]
    public void UnreadyCollisionSuspendsMovementActionsAndGravityUntilPreparationCompletes()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        hero.SetPosition(new(35, 0, 40));
        var start = hero.Position;
        var unready = new HeroCollisionWorld(new(new(0, -10, 0), new(128, 100, 128)),
            boxes: [new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity)], ready: false);
        game.ApplyHeroInput(new(1, 1, 0, 0, HeroButtons.Attack), true, unready);
        Assert.False(hero.CollisionReady);
        for (int i = 0; i < 120; i++) game.Update(1.0 / 60);
        Assert.False(hero.CollisionReady);
        Assert.Equal(start, hero.Position);
        Assert.Equal(0, hero.VelocityY);
        Assert.True(hero.Grounded);
        Assert.Equal(-1, hero.AttackSeconds);
        Assert.Equal(HeroState.MaximumStamina, hero.Stamina);
        game.ApplyHeroInput(new(2, 1, 0, 0, HeroButtons.None), true, Floor());
        game.Update(1.0 / 60);
        Assert.True(hero.CollisionReady);
        Assert.True(hero.Grounded);
        Assert.Equal(0, hero.VelocityY);
        Assert.Equal(0, hero.Y);
        Assert.Equal(HeroState.MaximumHealth, hero.Health);
        Assert.True(hero.AttackSeconds >= 0);
        Assert.True(hero.Z < start.Z);
    }

    [Fact]
    public void ChangedGeometryReleasesAnEmbeddedHeroWithoutStoredFallDamage()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        hero.SetPosition(new(35, 0, 40));
        hero.VelocityY = -488;
        var collision = new HeroCollisionWorld(Floor().Bounds, boxes: [
            new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity),
            new(new(35.2f, 1, 40), new(.6f, 2, 4), Quaternion.Identity)], version: 2);
        Assert.False(collision.Contains(hero.Position, HeroState.Radius, HeroState.Height));
        game.ApplyHeroInput(new(1, 1, 0, 0, HeroButtons.None), true, collision);
        game.Update(1d / 60);
        Assert.True(collision.Contains(hero.Position, HeroState.Radius, HeroState.Height));
        Assert.True(hero.CollisionReady);
        Assert.False(hero.GeometryBlocked);
        Assert.True(hero.Z < 40);
        Assert.True(hero.Grounded);
        Assert.Equal(0, hero.VelocityY);
        Assert.Equal(HeroState.MaximumHealth, hero.Health);
    }

    [Fact]
    public void EnclosedHeroWaitsWithoutAccumulatingGravityOrSpendingStamina()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        hero.SetPosition(new(35, 0, 40));
        hero.VelocityY = -488;
        var start = hero.Position;
        var collision = new HeroCollisionWorld(Floor().Bounds, boxes: [
            new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity),
            new(new(35, 5, 40), new(20, 10, 20), Quaternion.Identity)]);
        game.ApplyHeroInput(new(1, 1, 0, 0, HeroButtons.Sprint | HeroButtons.Jump), true, collision);
        for (int i = 0; i < 120; i++) game.Update(1d / 60);
        Assert.True(hero.CollisionReady);
        Assert.True(hero.GeometryBlocked);
        Assert.Equal(start, hero.Position);
        Assert.Equal(0, hero.VelocityY);
        Assert.Equal(HeroState.MaximumStamina, hero.Stamina);
        Assert.Equal(HeroState.MaximumHealth, hero.Health);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void MovementUsesFixedStepsAcrossInputRates(int rate)
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        game.Hero!.SetPosition(new(35, 0, 40));
        float start = game.Hero.Z;
        for (int i = 1; i <= rate; i++)
        {
            game.ApplyHeroInput(new(i, 1, 0, 0, HeroButtons.None), true, Floor());
            game.Update(1.0 / rate);
        }
        Assert.Equal(60, game.Hero.Tick);
        Assert.Equal(start - 2.5f, game.Hero.Z, 3);
    }

    [Fact]
    public void JumpIsNotResetByRepeatedAirborneInputAndRollHasAStaminaCost()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var floor = Floor();
        var hero = game.Hero!;
        game.ApplyHeroInput(new(1, 0, 0, 0, HeroButtons.Jump), true, floor);
        game.Update(1.0 / 60);
        Assert.False(hero.Grounded);
        float initialVelocity = hero.VelocityY;
        game.ApplyHeroInput(new(2, 0, 0, 0, HeroButtons.Jump), true, floor);
        game.Update(1.0 / 60);
        Assert.True(hero.VelocityY < initialVelocity);
        for (int i = 0; i < 80; i++) game.Update(1.0 / 60);
        Assert.True(hero.Grounded);
        double before = hero.Stamina;
        game.ApplyHeroInput(new(3, 0, 0, 0, HeroButtons.Roll), true, floor);
        game.Update(1.0 / 60);
        Assert.True(hero.RollSeconds > 0);
        Assert.True(hero.Stamina <= before - 24);
    }

    [Fact]
    public void HeroCannotWalkThroughEnemyBodies()
    {
        var game = HeroPlayground.Create();
        game.Paused = false;
        var hero = game.Hero!;
        var enemy = game.Settlement!.Enemies[0];
        hero.SetPosition(new((float)enemy.X, 0, (float)enemy.Y - 1));
        game.ApplyHeroInput(new(1, 1, 0, MathF.PI, HeroButtons.Sprint), true, Floor());
        game.Update(1.0 / 60);
        Assert.True(Vector2.Distance(new(hero.X, hero.Z), new((float)enemy.X, (float)enemy.Y)) >=
            HeroState.Radius + enemy.CollisionRadius - .01f);
    }

    [Fact]
    public void RecoveryWaitsForSafeSupportAndNeverChargesTheTreasury()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        game.HeroCollision = new(new(new(0, -10, 0), new(128, 100, 128)), ready: false);
        hero.Health = 0; hero.RecoverySeconds = 0;
        int money = game.Money;
        game.Update(1.0 / 60);
        Assert.True(hero.Incapacitated);
        game.HeroCollision = Floor();
        for (int i = 0; i < 61; i++) game.Update(1.0 / 60);
        Assert.False(hero.Incapacitated);
        Assert.Equal(money, game.Money);
        Assert.Equal(hero.RallyX, hero.X);
        Assert.Equal(hero.RallyZ, hero.Z);
    }

    [Fact]
    public void WaterContactIncapacitatesButStandingAboveItDoesNot()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        game.Map.SetTerrain(35, 40, game.Map.Content.Terrains.Get(TermCity.Core.Terrain.DefaultTerrains.WaterName));
        var hero = game.Hero!;
        hero.SetPosition(new(35.5f, 0, 40.5f));
        game.ApplyHeroInput(new(1, 0, 0, 0, HeroButtons.None), true, Floor());
        game.Update(1.0 / 60);
        Assert.False(hero.Incapacitated);
        hero.SetPosition(new(35.5f, -.04f, 40.5f));
        game.HeroCollision = new(new(new(0, -10, 0), new(128, 100, 128)),
            boxes: [new(new(64, -.54f, 64), new(128, 1, 128), Quaternion.Identity)]);
        game.Update(1.0 / 60);
        Assert.True(hero.Incapacitated);
        Assert.Equal(15, hero.RecoverySeconds);
    }

    [Fact]
    public void HardLandingDamagesTheHeroWithoutShieldProtection()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        hero.SetPosition(new(35, .04f, 40)); hero.VelocityY = -10; hero.Grounded = false;
        game.ApplyHeroInput(new(1, 0, 0, 0, HeroButtons.Block), true, Floor());
        game.Update(1.0 / 60);
        Assert.True(hero.Grounded);
        Assert.InRange(hero.Health, 1, HeroState.MaximumHealth - 1);
        Assert.Equal(HeroState.MaximumStamina, hero.Stamina);
    }

    [Fact]
    public void CommandOrdersCanReachThePlaygroundBridgeDeck()
    {
        var game = HeroPlayground.Create();
        var result = game.CommandHero(new(58, 39));
        Assert.True(result.Success, result.Message);
        Assert.Contains(game.Hero!.Route, p => game.Map.IsRiver(p.X, p.Y));
    }
}
