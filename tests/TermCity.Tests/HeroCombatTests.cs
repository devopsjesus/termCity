using System.Numerics;
using System.Text.Json.Nodes;
using System.Diagnostics;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.World;
using Xunit.Abstractions;

namespace TermCity.Tests;

public class HeroCombatTests(ITestOutputHelper output)
{
    internal static CityGame Arena(params HeroCollisionBox[] obstacles)
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 128, MapHeight = 128, StartingMoney = 2_000_000,
        });
        game.Settlement = new(new(40, 40, 40, 40), terrain: game.Map);
        game.Settlement.WaveNumber = 2;
        game.Settlement.OrcsIntroduced = true;
        foreach (var wall in game.Settlement!.Walls) wall.ArrowCooldown = wall.DefenseCooldown = 1000;
        game.Hero = new HeroState { X = 60, Y = .001f, Z = 60, DirectControl = true, Grounded = true };
        game.HeroCollision = new(new(Vector3.Zero - Vector3.UnitY * 10, new(128, 30, 128)),
            boxes: [new(new(64, -1, 64), new(128, 2, 128), Quaternion.Identity), .. obstacles]);
        return game;
    }

    internal static SiegeEnemy Enemy(CityGame game, float x = 60, float z = 58.5f,
        SiegeEnemyKind kind = SiegeEnemyKind.Orc, double health = 1000)
    {
        var state = game.Settlement!;
        var enemy = new SiegeEnemy
        {
            Id = state.NextEnemyId++, X = x, Y = z, Kind = kind, Tier = 2,
            Health = health, MaxHealth = health, Route = [new(60, 40)],
        };
        state.EnemyList.Add(enemy);
        return enemy;
    }

    [Fact]
    public void SweptSwordContactsOncePerAttackIncludingLargeStepsAndRetainsDeaths()
    {
        var game = Arena();
        var enemy = Enemy(game, health: 50);
        var untouched = Enemy(game, z: 62);
        game.Hero!.AttackSeconds = 0;
        game.AdvanceHeroCombat(.17);
        Assert.Equal(50, enemy.Health);
        game.AdvanceHeroCombat(.3);
        Assert.Equal(0, enemy.Health);
        Assert.Equal(1000, untouched.Health);
        Assert.Contains(enemy, game.Settlement!.Enemies);
        Assert.Equal(SiegeDeathCause.Blade, Assert.Single(game.Settlement.Deaths).Cause);
        game.AdvanceHeroCombat(.4);
        Assert.Single(game.Settlement.Deaths);
    }

    [Fact]
    public void FineTicksAndOneLargeSweepProduceIdenticalDamage()
    {
        var fine = Arena();
        var coarse = Arena();
        var first = Enemy(fine, x: 61.3f, z: 59.4f);
        var second = Enemy(coarse, x: 61.3f, z: 59.4f);
        fine.Hero!.AttackSeconds = coarse.Hero!.AttackSeconds = 0;
        for (int i = 0; i < 45; i++) fine.AdvanceHeroCombat(1d / 60);
        coarse.AdvanceHeroCombat(.75);
        Assert.Equal(1000 - HeroCombatGeometry.SwordDamage, first.Health);
        Assert.Equal(first.Health, second.Health);
        Assert.Single(fine.Hero.HitEnemyIds);
    }

    [Fact]
    public void SwordRequiresRangeHeightFacingAndAnUnobstructedBlade()
    {
        var game = Arena(new HeroCollisionBox(new(60, 1, 59.25f), new(3, 2, .08f), Quaternion.Identity));
        var screened = Enemy(game);
        var distant = Enemy(game, x: 65);
        var rear = Enemy(game, z: 61.5f);
        game.Hero!.AttackSeconds = 0;
        game.AdvanceHeroCombat(.75);
        Assert.All(new[] { screened, distant, rear }, enemy => Assert.Equal(1000, enemy.Health));
        game = Arena();
        var below = Enemy(game);
        game.Hero!.Y = 3;
        game.Hero.AttackSeconds = 0;
        game.AdvanceHeroCombat(.75);
        Assert.Equal(1000, below.Health);
    }

    [Fact]
    public void CommandHeroDefendsLocallyWithoutPursuingAndPaysTheSameAttackCost()
    {
        var game = Arena();
        var enemy = Enemy(game, x: 61.5f, z: 60);
        var hero = game.Hero!;
        hero.DirectControl = false;
        game.AdvanceHeroCombat(.31);
        Assert.Equal(1000 - HeroCombatGeometry.SwordDamage, enemy.Health);
        Assert.Equal(90, hero.Stamina);
        Assert.Equal(new Vector3(60, .001f, 60), hero.Position);
        Assert.InRange(hero.Yaw, -MathF.PI / 2 - .001f, -MathF.PI / 2 + .001f);
        var distantGame = Arena();
        distantGame.Hero!.DirectControl = false;
        Enemy(distantGame, z: 55);
        distantGame.AdvanceHeroCombat(1);
        Assert.Equal(-1, distantGame.Hero.AttackSeconds);
        Assert.Equal(100, distantGame.Hero.Stamina);
    }

    [Fact]
    public void ShieldOnlyBlocksFrontalContactsAndBreaksWithPartialDamageWhenExhausted()
    {
        var game = Arena();
        var hero = game.Hero!;
        hero.Blocking = true;
        game.HurtHero(40, new(60, 1, 58));
        Assert.Equal(HeroState.MaximumHealth, hero.Health);
        Assert.Equal(70, hero.Stamina);
        game.HurtHero(20, new(60, 1, 62));
        Assert.Equal(HeroState.MaximumHealth - 20, hero.Health);
        Assert.Equal(70, hero.Stamina);
        hero.Stamina = 15;
        game.HurtHero(40, new(60, 1, 58));
        Assert.Equal(HeroState.MaximumHealth - 40, hero.Health, 8);
        Assert.Equal(0, hero.Stamina);
        Assert.False(hero.Blocking);
    }

    [Fact]
    public void RollsAreNotInvulnerabilityAndEnvironmentalDamageBypassesTheShield()
    {
        var game = Arena();
        var hero = game.Hero!;
        hero.RollSeconds = .3;
        hero.Blocking = true;
        game.HurtHero(25, new(60, 1, 58));
        Assert.Equal(HeroState.MaximumHealth - 25, hero.Health);
        hero.RollSeconds = 0;
        game.HurtHero(10, hero.Position);
        Assert.Equal(HeroState.MaximumHealth - 35, hero.Health);
        Assert.Equal(100, hero.Stamina);
        hero.AttackSeconds = .2;
        hero.HitEnemyIds = [1];
        game.HurtHero(1000, hero.Position);
        Assert.Equal(0, hero.Health);
        Assert.Equal(15, hero.RecoverySeconds);
        Assert.Equal(-1, hero.AttackSeconds);
        Assert.Empty(hero.HitEnemyIds);
        Assert.False(hero.Blocking);
    }

    [Fact]
    public void OrcHeroDamageOccursAtApprovedContactsAndPreservesDpsAndRoute()
    {
        var game = Arena();
        var hero = game.Hero!;
        hero.Blocking = true;
        hero.Stamina = HeroState.MaximumStamina;
        var enemy = Enemy(game, z: 60 - EnemyContactGeometry.OrcHeroStandOff);
        var route = enemy.Route.ToArray();
        double damage = 0;
        int contacts = 0;
        for (int i = 0; i < 30; i++)
        {
            hero.Health = HeroState.MaximumHealth;
            hero.Blocking = false;
            game.Settlement!.Advance(game, .1);
            double hit = HeroState.MaximumHealth - hero.Health;
            if (hit > 0) contacts++;
            damage += hit;
            if (i < 8) Assert.Equal(0, hit);
        }
        Assert.Equal(3, contacts);
        Assert.Equal(enemy.Definition.AttackDamage(enemy.Tier) * OrcCombatAnimation.CycleSeconds, damage, 7);
        Assert.Equal(route, enemy.Route);
        Assert.True(enemy.OrcAttacking);
    }

    [Fact]
    public void LocalEnemyApproachUsesBodySweepWithoutChangingItsSiegeRoute()
    {
        var game = Arena();
        var enemy = Enemy(game, z: 55);
        var route = enemy.Route.ToArray();
        game.Settlement!.Advance(game, .1);
        Assert.InRange(enemy.Y, 55.09, 55.11);
        Assert.Equal(route, enemy.Route);
        Assert.Equal(0, enemy.RouteIndex);
        Assert.Equal(HeroState.MaximumHealth, game.Hero!.Health);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChestVisibilityDoesNotPermitChasingThroughLowBarriersOrAcrossWater(bool water)
    {
        var game = water ? Arena() : Arena(new HeroCollisionBox(new(60, .15f, 57),
            new(3, .3f, .08f), Quaternion.Identity));
        if (water)
            for (int x = 58; x <= 62; x++)
                game.Map.SetTerrain(x, 57, game.Map.Content.Terrains.Get("Water"));
        var enemy = Enemy(game, z: 55);
        game.Settlement!.Advance(game, .1);
        Assert.True(enemy.Y < 55, "An unreachable hero must leave the original northbound siege approach active.");
        Assert.Equal(HeroState.MaximumHealth, game.Hero!.Health);
    }

    [Fact]
    public void EnemyCannotAttackThroughWallOrFromBelowRoofAndFallsBackToSiegeAi()
    {
        var game = Arena(new HeroCollisionBox(new(60, 1, 59.2f), new(3, 2, .08f), Quaternion.Identity));
        var enemy = Enemy(game, z: 58.25f);
        game.Settlement!.Advance(game, 1);
        Assert.Equal(HeroState.MaximumHealth, game.Hero!.Health);
        Assert.False(enemy.OrcAttacking);
        game = Arena();
        game.Hero!.Y = 4;
        enemy = Enemy(game, z: 58.25f);
        game.Settlement!.Advance(game, 1);
        Assert.Equal(HeroState.MaximumHealth, game.Hero.Health);
        Assert.False(enemy.OrcAttacking);
    }

    [Fact]
    public void FriendlyArrowStillDamagesHeroTargetedEnemy()
    {
        var game = Arena();
        var enemy = Enemy(game, z: 58.25f);
        game.Settlement!.Advance(game, .1);
        game.Settlement.ProjectileList.Add(new SiegeProjectile
        {
            Id = 1, TargetId = enemy.Id, Damage = 40, Kind = WallDefenseKind.None,
            TravelSeconds = .1, StartX = 60, StartY = 56, EndX = 60, EndY = 59,
            WorldStartHeight = .7f, WorldEndHeight = .7f,
        });
        game.Settlement.AdvanceCommittedAttacks(game, .1);
        Assert.Equal(960, enemy.Health);
        Assert.Equal(HeroState.MaximumHealth, game.Hero!.Health);
    }

    [Theory]
    [InlineData(SiegeEnemyKind.Orc, 58.25f)]
    [InlineData(SiegeEnemyKind.Goblin, 58.9f)]
    public void HeroMeleePresentationFacesTheTargetAndUsesTheExistingSpeciesAttack(SiegeEnemyKind kind, float z)
    {
        var game = Arena();
        if (kind == SiegeEnemyKind.Orc) z = 60 - EnemyContactGeometry.OrcHeroStandOff;
        var enemy = Enemy(game, z: z, kind: kind);
        game.Settlement!.Advance(game, .1);
        var presentation = new SiegePresentation();
        presentation.Advance(game, 0, running: false);
        var presented = Assert.IsType<SettlementState>(presentation.Current);
        Assert.NotSame(game.Settlement, presented);
        Assert.NotSame(enemy, Assert.Single(presented.Enemies));
        var pose = SiegeMotion.Enemy(presented, Assert.Single(presented.Enemies));
        Assert.True(pose.Forward.Y > .99f);
        if (kind == SiegeEnemyKind.Orc)
        {
            Assert.True(pose.OrcAttacking);
            Assert.Equal(OrcCombatAnimation.Swing(pose.OrcAnimationSeconds), pose.Attack);
        }

        else Assert.NotEqual(0, pose.Attack);
        game.Hero!.X += .1f;
        game.Settlement.Advance(game, .1);
        presentation.Advance(game, 0, running: false);
        Assert.Same(presented, presentation.Current);
        var refreshed = SiegeMotion.Enemy(presented, Assert.Single(presented.Enemies));
        var towardHero = Vector2.Normalize(new Vector2(game.Hero.X, game.Hero.Z) - refreshed.Position);
        Assert.True(Vector2.Dot(towardHero, refreshed.Forward) > .999f);
        Assert.True(refreshed.Forward.X > .05f);
        game.Hero = null;
        presentation.Advance(game, 0, running: false);
        Assert.True(SiegeMotion.Enemy(presented, Assert.Single(presented.Enemies)).Forward.Y < -.99f);
    }

    [Fact]
    public void JumpApexRetainsPursuitFacingAndCommittedComboWithoutWallRedirection()
    {
        var game = Arena();
        var enemy = Enemy(game, z: 60 - EnemyContactGeometry.OrcHeroStandOff);
        game.Settlement!.Advance(game, .1);
        double phase = enemy.OrcAttackSeconds;
        var route = enemy.Route.ToArray();
        var walls = game.Settlement.Walls.Select(w => w.Health).ToArray();
        game.Hero!.Y = 1.38f;
        game.Hero.Grounded = false;
        for (int i = 0; i < 15; i++)
        {
            game.Settlement.Advance(game, .1);
            phase = (phase + .1 * OrcCombatAnimation.PlaybackRate) % OrcCombatAnimation.Duration;
            Assert.Equal(phase, enemy.OrcAttackSeconds, 7);
            Assert.True(enemy.PursuingHero);
            Assert.True(enemy.OrcAttacking);
            Assert.True(SiegeMotion.Enemy(game.Settlement, enemy).Forward.Y > .99f);
        }
        Assert.Equal(route, enemy.Route);
        Assert.Equal(walls, game.Settlement.Walls.Select(w => w.Health));
        game.Hero.Health = 0;
        game.Settlement.Advance(game, .1);
        Assert.False(enemy.PursuingHero);
    }

    [Theory]
    [InlineData(1, 1.3f, false)]
    [InlineData(2, .8f, true)]
    public void AirborneContactsUseTheApprovedWeaponVolumeNotFeetCutoff(int contact, float height, bool hits)
    {
        var game = Arena();
        var enemy = Enemy(game, z: 60 - EnemyContactGeometry.OrcHeroStandOff);
        enemy.HeroTarget = new(60, 60);
        game.Hero!.Y = height;
        game.Hero.Grounded = false;
        Assert.Equal(hits, EnemyContactGeometry.OrcHits(game, enemy, game.Hero, contact));
    }

    [Fact]
    public void CombatFeedbackSequencesCountCommittedContactsOnly()
    {
        var game = Arena();
        Enemy(game, health: 50);
        game.Hero!.AttackSeconds = 0;
        game.AdvanceHeroCombat(.75);
        game.AdvanceHeroCombat(.75);
        Assert.Equal(1, game.Hero.HitSequence);
        game.Hero.Blocking = true;
        game.Hero.Stamina = 10;
        game.HurtHero(40, new(60, 1, 58));
        Assert.Equal(1, game.Hero.BlockSequence);
        Assert.Equal(1, game.Hero.GuardBreakSequence);
        Assert.Equal(1, game.Hero.DamageSequence);
        game.HurtHero(0, new(60, 1, 58));
        Assert.Equal(1, game.Hero.DamageSequence);
    }

    [Fact]
    public void RouteNeutralHeroChaseRoundTripsButFeatureOffSavesRetainStrictAlignment()
    {
        var game = HeroPrototypeTests.Founded();
        var state = game.Settlement!;
        game.HighestPopulation = 100;
        state.WaveNumber = 1;
        foreach (var wall in state.Walls)
        {
            wall.ArrowCooldown = WallDefenses.Get(WallDefenseKind.None).ReloadSeconds;
            wall.DefenseCooldown = WallDefenses.MaximumReload;
        }
        var enemy = new SiegeEnemy
        {
            Id = state.NextEnemyId++, Kind = SiegeEnemyKind.Goblin, Tier = 1,
            X = 10.5, Y = 50.5, Health = 96, MaxHealth = 96,
            Route = [new(11, 50), new(12, 50), new(13, 50), new(14, 50), new(15, 50)],
        };
        state.EnemyList.Add(enemy);
        var hero = game.Hero!;
        hero.X = 10.5f; hero.Z = 52.5f; hero.Y = .001f; hero.DirectControl = true;
        game.HeroCollision = new(new(new(0, -10, 0), new(128, 30, 128)),
            boxes: [new(new(64, -1, 64), new(128, 2, 128), Quaternion.Identity)]);
        Assert.Single(SaveGameStore.Deserialize(SaveGameStore.Serialize(game)).Settlement!.Enemies);
        var route = enemy.Route.ToArray();
        state.Advance(game, .1);
        Assert.True(enemy.Y > 50.5);
        string json = SaveGameStore.Serialize(game);
        var restored = SaveGameStore.Deserialize(json);
        var loaded = Assert.Single(restored.Settlement!.Enemies);
        Assert.Equal(enemy.X, loaded.X);
        Assert.Equal(enemy.Y, loaded.Y);
        Assert.Equal(route, loaded.Route);
        Assert.Equal(enemy.RouteIndex, loaded.RouteIndex);
        restored.HeroCollision = game.HeroCollision;
        restored.Settlement.Advance(restored, .1);
        Assert.True(loaded.Y > enemy.Y);

        var legacy = JsonNode.Parse(json)!;
        legacy["Config"]!["HeroPrototype"] = false;
        legacy.AsObject().Remove("Hero");
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(legacy.ToJsonString()));
        var corruptRoute = JsonNode.Parse(json)!;
        corruptRoute["Settlement"]!["Goblins"]![0]!["Route"]![1]!["Y"] = 55;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(corruptRoute.ToJsonString()));
    }

    [Fact]
    public void SaveImmediatelyAfterHeroKillExcludesPendingCleanupWithoutRemovingTheCorpseOrReusingItsId()
    {
        var game = HeroPrototypeTests.Founded();
        var state = game.Settlement!;
        game.HighestPopulation = 100;
        state.WaveNumber = 1;
        var enemy = new SiegeEnemy
        {
            Id = state.NextEnemyId++, Kind = SiegeEnemyKind.Goblin, Tier = 1,
            X = 10.5, Y = 50.5, Health = 50, MaxHealth = 96,
            Route = [new(11, 50), new(12, 50), new(13, 50), new(14, 50), new(15, 50)],
        };
        state.EnemyList.Add(enemy);
        game.Hero!.SetPosition(new(10.5f, .001f, 52));
        game.Hero.Yaw = 0;
        game.Hero.DirectControl = true;
        game.Hero.AttackSeconds = 0;
        game.HeroCollision = new(new(new(0, -10, 0), new(128, 30, 128)),
            boxes: [new(new(64, -1, 64), new(128, 2, 128), Quaternion.Identity)]);
        game.AdvanceHeroCombat(.75);
        Assert.Equal(0, enemy.Health);
        Assert.Contains(enemy, state.Enemies);
        var corpse = Assert.Single(state.Deaths);
        int nextId = state.NextEnemyId;
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Empty(loaded.Settlement!.Enemies);
        Assert.Equal(nextId, loaded.Settlement.NextEnemyId);
        Assert.Same(corpse, Assert.Single(state.Deaths));
        Assert.Contains(enemy, state.Enemies);
    }

    [Fact]
    public async Task ContactPreparationIsSharedAcrossConcurrentCallersAndWarmsTheActualCombatPath()
    {
        var tasks = new Task<HeroContactPreparation>[16];
        Parallel.For(0, tasks.Length, i => tasks[i] = HeroCombatGeometry.PrepareContactsAsync());
        Assert.All(tasks, task => Assert.Same(tasks[0], task));
        var preparation = await tasks[0];
        Assert.Same(tasks[0], HeroCombatGeometry.PrepareContactsAsync());
        var game = Arena();
        var enemy = Enemy(game, z: 60 - EnemyContactGeometry.OrcHeroStandOff);
        long started = Stopwatch.GetTimestamp();
        game.Settlement!.Advance(game, .1);
        double firstTick = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Assert.True(enemy.OrcAttacking);
        double phase = enemy.OrcAttackSeconds;
        await HeroCombatGeometry.PrepareContactsAsync();
        Assert.Equal(phase, enemy.OrcAttackSeconds);
        output.WriteLine($"Contact preparation: bake={preparation.BakeMilliseconds:F3}ms, " +
            $"stance={preparation.StanceMilliseconds:F3}ms, total={preparation.TotalMilliseconds:F3}ms; " +
            $"first prepared siege tick={firstTick:F3}ms.");
    }

    [Fact]
    public void PausingBetweenSiegeTicksPublishesTheEntireHeroHitBatchImmediately()
    {
        var game = Arena();
        Enemy(game, health: 50);
        Enemy(game, x: 60.2f, z: 58.6f, health: 50);
        var state = game.Settlement!;
        var presentation = new SiegePresentation();
        presentation.Advance(game, 0, running: false);
        Assert.Equal(2, presentation.Current!.Enemies.Count(e => e.Health > 0));
        int revision = state.Revision, mapVersion = game.MapVersion, analysisVersion = game.AnalysisVersion;
        int events = 0;
        game.SiegeChanged += () => events++;
        game.Hero!.AttackSeconds = 0;
        game.AdvanceHeroCombat(.17);
        Assert.Equal(revision, state.Revision);
        Assert.Equal(0, events);
        game.AdvanceHeroCombat(.3);
        Assert.All(state.Enemies, enemy => Assert.Equal(0, enemy.Health));
        game.Paused = true;
        presentation.Advance(game, 0, running: false);
        Assert.DoesNotContain(presentation.Current.Enemies, enemy => enemy.Health > 0);
        Assert.Equal(2, presentation.Current.Deaths.Count);
        Assert.All(presentation.Current.Deaths, death => Assert.Equal(0, death.Seconds));
        Assert.Equal(revision + 1, state.Revision);
        Assert.Equal(1, events);
        Assert.Equal(mapVersion, game.MapVersion);
        Assert.Equal(analysisVersion, game.AnalysisVersion);
        game.AdvanceHeroCombat(.3);
        Assert.Equal(revision + 1, state.Revision);
        Assert.Equal(1, events);
    }
}
