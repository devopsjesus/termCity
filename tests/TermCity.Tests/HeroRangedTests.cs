using System.Numerics;
using System.Text.Json.Nodes;
using TermCity.Core.Persistence;
using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HeroRangedTests
{
    private static void Input(CityGame game, HeroButtons buttons, float pitch = 0)
    {
        var hero = game.Hero!;
        game.ApplyHeroInput(new(hero.AcknowledgedInput + 1, 0, 0, 0, buttons, pitch), true, game.HeroCollision);
    }

    [Fact]
    public void BowReleaseSurvivesAReplacementInputBeforeTheNextSimulationStep()
    {
        var game = HeroCombatTests.Arena();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        game.Hero!.Weapon = HeroWeapon.Bow;
        game.Hero.BowDrawSeconds = .7;
        Input(game, HeroButtons.ReleaseBow);
        Input(game, HeroButtons.None);
        game.Update(1d / 60);
        Assert.Equal(1, game.Hero.ShotSequence);
        Assert.Equal(HeroWeapon.Bow, Assert.Single(game.Hero.Projectiles).Kind);
        game.Update(1d / 60);
        Assert.Equal(1, game.Hero.ShotSequence);
    }

    [Fact]
    public void BowDrawsOnHoldAndReleaseLaunchesOnlyOnePhysicalArrow()
    {
        var game = HeroCombatTests.Arena();
        var hero = game.Hero!;
        hero.Weapon = HeroWeapon.Bow;
        var target = HeroCombatTests.Enemy(game, z: 56);
        Input(game, HeroButtons.DrawBow);
        game.AdvanceHeroCombat(1);
        Assert.Empty(hero.Projectiles);
        Assert.Equal(1, hero.BowDrawSeconds);
        Input(game, HeroButtons.None);
        game.AdvanceHeroCombat(1d / 60, HeroButtons.ReleaseBow);
        Assert.Single(hero.Projectiles);
        Assert.Equal(1000, target.Health);
        for (int i = 0; i < 30; i++) game.AdvanceHeroProjectiles(1d / 60);
        Assert.Equal(945, target.Health, 5);
        Assert.Empty(hero.Projectiles);
        game.AdvanceHeroCombat(.5, HeroButtons.ReleaseBow);
        Assert.Equal(1, hero.ShotSequence);
    }

    [Theory]
    [InlineData(HeroWeapon.Bow)]
    [InlineData(HeroWeapon.FireBolt)]
    public void ThinWorldGeometryBlocksShotsWithoutTunnelling(HeroWeapon weapon)
    {
        var game = HeroCombatTests.Arena(new HeroCollisionBox(new(60, 1, 58), new(4, 2, .02f), Quaternion.Identity));
        var target = HeroCombatTests.Enemy(game, z: 56);
        Fire(game, weapon);
        game.AdvanceHeroProjectiles(.5);
        Assert.Equal(1000, target.Health);
        Assert.Empty(game.Hero!.Projectiles);
    }

    [Theory]
    [InlineData(HeroWeapon.Bow)]
    [InlineData(HeroWeapon.FireBolt)]
    public void FriendlyBodiesAbsorbShotsWithoutFriendlyDamage(HeroWeapon weapon)
    {
        var game = HeroCombatTests.Arena();
        var target = HeroCombatTests.Enemy(game, z: 55);
        var defender = new SettlementDefender { Id = 1, X = 60, Y = 58, Health = 100 };
        game.Settlement!.DefenderList.Add(defender);
        Fire(game, weapon);
        game.AdvanceHeroProjectiles(.4);
        Assert.Equal(100, defender.Health);
        Assert.Equal(1000, target.Health);
        Assert.Empty(game.Hero!.Projectiles);
    }

    [Fact]
    public void FireBoltUsesPitchHitsTheNearestElevatedTargetAndPaysManaOnce()
    {
        var game = HeroCombatTests.Arena();
        var near = HeroCombatTests.Enemy(game, z: 55);
        near.Elevation = 2;
        var behind = HeroCombatTests.Enemy(game, z: 52);
        behind.Elevation = 2;
        game.Hero!.Pitch = .3f;
        Fire(game, HeroWeapon.FireBolt, .3f);
        Assert.Equal(75, game.Hero.Mana);
        game.AdvanceHeroCombat(.1, HeroButtons.Attack);
        Assert.Equal(1, game.Hero.ShotSequence);
        game.AdvanceHeroProjectiles(.3);
        Assert.Equal(925, near.Health);
        Assert.Equal(1000, behind.Health);
        Assert.Empty(game.Hero.Projectiles);
    }

    [Fact]
    public void EmptyManaAndClimbingBowCannotFireButClimbingFireBoltCan()
    {
        var game = HeroCombatTests.Arena();
        var hero = game.Hero!;
        hero.IsClimbing = true;
        hero.Weapon = HeroWeapon.Bow;
        Input(game, HeroButtons.DrawBow);
        game.AdvanceHeroCombat(1);
        game.AdvanceHeroCombat(.01, HeroButtons.ReleaseBow);
        Assert.Empty(hero.Projectiles);
        hero.Weapon = HeroWeapon.FireBolt;
        hero.Mana = 0;
        game.AdvanceHeroCombat(.01, HeroButtons.Attack);
        Assert.Empty(hero.Projectiles);
        game.AdvanceHeroCombat(2.1, HeroButtons.Attack);
        Assert.Single(hero.Projectiles);
        Assert.InRange(hero.Mana, 0, 1);
        Assert.False(hero.Blocking);
    }

    [Fact]
    public void SwitchingCancelsDrawAndDoesNotConvertReleaseIntoAnotherAttack()
    {
        var game = HeroCombatTests.Arena();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        hero.Weapon = HeroWeapon.Bow;
        hero.BowDrawSeconds = .8;
        game.ApplyHeroInput(new(1, 0, 0, 0, HeroButtons.ReleaseBow, Weapon: HeroWeapon.FireBolt), true, game.HeroCollision);
        game.Update(1d / 60);
        Assert.Equal(HeroWeapon.FireBolt, hero.Weapon);
        Assert.Equal(0, hero.BowDrawSeconds);
        Assert.Empty(hero.Projectiles);
        Assert.Equal(100, hero.Mana);
    }

    [Fact]
    public void ReleasingWithoutEnoughDrawOrCancellingHoldNeverFires()
    {
        var game = HeroCombatTests.Arena();
        var hero = game.Hero!;
        hero.Weapon = HeroWeapon.Bow;
        Input(game, HeroButtons.DrawBow);
        game.AdvanceHeroCombat(.05);
        game.AdvanceHeroCombat(.01, HeroButtons.ReleaseBow);
        Assert.Empty(hero.Projectiles);
        game.AdvanceHeroCombat(.5);
        Input(game, HeroButtons.None);
        game.AdvanceHeroCombat(.01);
        Assert.Equal(0, hero.BowDrawSeconds);
        Assert.Equal(0, hero.ShotSequence);
    }

    [Fact]
    public void FireBoltCreatesOneFireDeathWithoutAreaDamage()
    {
        var game = HeroCombatTests.Arena();
        var target = HeroCombatTests.Enemy(game, z: 56, health: 50);
        var adjacent = HeroCombatTests.Enemy(game, x: 61.5f, z: 56);
        Fire(game, HeroWeapon.FireBolt);
        game.AdvanceHeroProjectiles(.3);
        Assert.Equal(0, target.Health);
        Assert.Equal(1000, adjacent.Health);
        Assert.Equal(SiegeDeathCause.Fire, Assert.Single(game.Settlement!.Deaths).Cause);
    }

    [Fact]
    public void LegacyHeroSavesDefaultToSwordAndFullMana()
    {
        var json = JsonNode.Parse(SaveGameStore.Serialize(HeroPlayground.Create()))!;
        var hero = json["Hero"]!.AsObject();
        hero.Remove("Weapon"); hero.Remove("Mana"); hero.Remove("Projectiles");
        var loaded = SaveGameStore.Deserialize(json.ToJsonString());
        Assert.Equal(HeroWeapon.SwordShield, loaded.Hero!.Weapon);
        Assert.Equal(HeroRangedCombat.MaximumMana, loaded.Hero.Mana);
        Assert.Empty(loaded.Hero.Projectiles);
    }

    [Fact]
    public void ProjectilesAndResourcesSurviveSaveAndSnapshotsWithoutAliasing()
    {
        var game = HeroPlayground.Create();
        game.HeroCollision = HeroMovementTests.Floor();
        Fire(game, HeroWeapon.FireBolt);
        var snapshot = game.CreateSimulationSnapshot();
        var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        var original = Assert.Single(game.Hero!.Projectiles);
        Assert.Equal(original, Assert.Single(restored.Hero!.Projectiles));
        Assert.Equal(HeroWeapon.FireBolt, restored.Hero.Weapon);
        Assert.Equal(game.Hero.Mana, restored.Hero.Mana);
        game.AdvanceHeroProjectiles(.1);
        Assert.NotEqual(original.Position, snapshot.Hero!.Projectiles[0].Position);
        var corrupt = JsonNode.Parse(SaveGameStore.Serialize(restored))!;
        corrupt["Hero"]!["Mana"] = -1;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(corrupt.ToJsonString()));
    }

    private static void Fire(CityGame game, HeroWeapon weapon, float pitch = 0)
    {
        var hero = game.Hero!;
        hero.Weapon = weapon; hero.Pitch = pitch;
        Input(game, weapon == HeroWeapon.Bow ? HeroButtons.DrawBow : HeroButtons.None, pitch);
        if (weapon == HeroWeapon.Bow) game.AdvanceHeroCombat(1);
        game.AdvanceHeroCombat(1d / 60, weapon == HeroWeapon.Bow ? HeroButtons.ReleaseBow : HeroButtons.Attack);
    }
}
