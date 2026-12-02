using System.Numerics;
using System.Text.Json.Nodes;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.World;
using TermCity.GodotApp;
using Xunit.Abstractions;

namespace TermCity.Tests;

public class HeroEnemyTraversalTests(ITestOutputHelper output)
{
    private static (CityGame Game, LadderLink Link) Course(bool side = false, bool blockedApproach = false)
    {
        var game = HeroPrototypeTests.Founded();
        var state = game.Settlement!;
        state.WaveNumber = 2;
        state.OrcsIntroduced = true;
        game.HighestPopulation = 250;
        var link = state.HeroLadders(game).First(l => side == l.LowerWallId.HasValue);
        var tower = state.Walls.First(w => w.Id == link.WallId);
        game.Hero!.SetPosition(new(tower.Center.X, link.Top.Y, tower.Center.Y));
        game.Hero.Grounded = true;
        game.HeroCollision = Fortifications(game, link, blockedApproach);
        return (game, link);
    }

    private static HeroCollisionWorld Fortifications(CityGame game, LadderLink link, bool blockedApproach = false,
        bool rendered = false, bool deckLip = false)
    {
        var boxes = new List<HeroCollisionBox>
        {
            new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity),
        };
        foreach (var wall in game.Settlement!.Walls)
        {
            wall.ArrowCooldown = wall.DefenseCooldown = 1000;
            var tangent = wall.Tangent;
            var normal = new Vector2(-tangent.Y, tangent.X);
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.Atan2(tangent.Y, tangent.X));
            var fragments = rendered ? DepthStudyArtwork.WallFragments(wall, true, game.Map) :
                WallDamageLayout.Fragments(wall);
            if (rendered && wall.Material == WallMaterial.Wood)
                fragments = PalisadeArtwork.WallParts(wall, fragments).Select(part => part.Fragment);
            foreach (var fragment in fragments.Concat(rendered ? WallDamageLayout.Foundations(wall, game.Map) : []))
            {
                var plane = wall.Center + tangent * fragment.Center.X + normal * fragment.Center.Z;
                boxes.Add(new(new(plane.X, WallDamageLayout.GroundHeight(wall, game.Map) + fragment.Center.Y,
                    plane.Y), fragment.Size, rotation));
            }
        }
        if (blockedApproach)
            boxes.Add(new(link.Bottom + link.Outward + Vector3.UnitY * .7f, new(40, 1.4f, .15f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(link.Outward.X, link.Outward.Z))));
        if (deckLip)
            boxes.Add(new(link.Top - link.Outward *
                (WallDamageLayout.LadderWallOffset + WallDamageLayout.LadderClimberOffset -
                    WallDamageLayout.WalkFloorOverhang + 2) -
                Vector3.UnitY * .081f, new(4, .16f, 4),
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(link.Outward.X, link.Outward.Z))));
        return new(new(new(0, -10, 0), new(128, 100, 128)), boxes: boxes);
    }

    private static SiegeEnemy Pursuer(CityGame game, LadderLink link, SiegeEnemyKind kind)
    {
        var feet = link.Bottom + link.Outward * 2;
        var enemy = new SiegeEnemy
        {
            Id = game.Settlement!.NextEnemyId++, Kind = kind, Tier = 2, X = feet.X, Y = feet.Z,
            Health = SiegeEnemies.Get(kind).MaxHealth(2, game.Settlement.WaveNumber),
            MaxHealth = SiegeEnemies.Get(kind).MaxHealth(2, game.Settlement.WaveNumber),
            Route = [game.Settlement.Walls.First(w => w.Id == link.WallId).Cell],
            Elevation = Math.Max(0, feet.Y - TerrainSprite.Elevation(game.Map, (int)feet.X, (int)feet.Z)),
        };
        game.Settlement.EnemyList.Add(enemy);
        return enemy;
    }

    [Theory]
    [InlineData(SiegeEnemyKind.Orc, false)]
    [InlineData(SiegeEnemyKind.Goblin, false)]
    [InlineData(SiegeEnemyKind.Orc, true)]
    [InlineData(SiegeEnemyKind.Goblin, true)]
    public void PursuerClimbsActualLadderAndPhysicallyDescendsBeforeSiegeFallback(SiegeEnemyKind kind, bool side)
    {
        var (game, link) = Course(side);
        var enemy = Pursuer(game, link, kind);
        Assert.True(game.Settlement!.EnemyWalkLink(game, enemy, enemy.WorldFeet(game.Map), link.BottomLanding),
            $"Cannot approach {link.BottomLanding} from {enemy.WorldFeet(game.Map)}");
        Assert.True(game.Settlement.EnemyWalkLink(game, enemy, link.TopLanding, game.Hero!.Position),
            $"Cannot cross platform {link.TopLanding} to {game.Hero.Position}; contains=" +
            game.HeroCollision!.Contains(link.TopLanding, (float)enemy.CollisionRadius, WorldScale.Feet((float)enemy.HeightFeet)));
        var route = enemy.Route.ToArray();
        const int maxPlanningTicks = 1024;
        int planningTicks = 0, movementTicks = 0;
        bool climbed = false;
        while (movementTicks < 160 && planningTicks < maxPlanningTicks)
        {
            var previous = enemy.WorldFeet(game.Map);
            long passes = game.Settlement.EnemyTraversalPlanningPasses;
            game.Settlement!.Advance(game, .1);
            if (game.Settlement.EnemyTraversalPlanningPasses != passes) planningTicks++;
            else movementTicks++;
            Assert.InRange(Vector3.Distance(previous, enemy.WorldFeet(game.Map)), 0, .26f);
            if (enemy.IsClimbing)
            {
                climbed = true;
                Assert.False(enemy.OrcAttacking);
            }
            if (climbed && !enemy.IsClimbing && enemy.Elevation > .5f) break;
        }
        Assert.True(planningTicks < maxPlanningTicks, "Ascent planning did not finish within the bounded budget.");
        Assert.True(climbed, $"Never climbed: {enemy.WorldFeet(game.Map)}, target {game.Hero!.Position}, link {link}");
        Assert.False(enemy.IsClimbing, $"Stopped at {enemy.WorldFeet(game.Map)}, progress={enemy.LadderProgress}, link={link}");
        Assert.InRange(enemy.WorldFeet(game.Map).Y, link.Top.Y - .03f, link.Top.Y + .03f);
        Assert.Equal(route, enemy.Route);
        game.Hero = null;
        planningTicks = movementTicks = 0;
        bool descended = false;
        while (movementTicks < 300 && planningTicks < maxPlanningTicks &&
            (enemy.Elevation > .01f || enemy.IsClimbing))
        {
            var previous = enemy.WorldFeet(game.Map);
            long passes = game.Settlement.EnemyTraversalPlanningPasses;
            game.Settlement!.Advance(game, .1);
            if (game.Settlement.EnemyTraversalPlanningPasses != passes) planningTicks++;
            else movementTicks++;
            Assert.InRange(Vector3.Distance(previous, enemy.WorldFeet(game.Map)), 0, .26f);
            descended |= enemy.IsClimbing;
        }
        output.WriteLine($"Traversal {kind}, side={side}: planning passes={game.Settlement!.EnemyTraversalPlanningPasses}, " +
            $"worst={game.Settlement.EnemyTraversalPlanningWorstMilliseconds:F3}ms, " +
            $"probes={game.Settlement.EnemyTraversalWalkProbes}, cache hits={game.Settlement.EnemyTraversalConnectionCacheHits}");
        Assert.True(planningTicks < maxPlanningTicks, "Descent planning did not finish within the bounded budget.");
        Assert.True(descended);
        Assert.False(enemy.IsClimbing, $"Descent stopped at {enemy.WorldFeet(game.Map)}, progress={enemy.LadderProgress}, " +
            $"mount={enemy.LadderMounting}, link={game.Settlement!.HeroLadders(game).FirstOrDefault(l => l.WallId == enemy.LadderWallId && l.Slot == enemy.LadderSlot)}");
        Assert.InRange(enemy.Elevation, 0, .01f);
        Assert.Equal(route, enemy.Route);
    }

    [Fact]
    public void MultiplePursuersDoNotOverlapAndTrollCannotUseHumanLadder()
    {
        var (game, link) = Course();
        var first = Pursuer(game, link, SiegeEnemyKind.Orc);
        var second = Pursuer(game, link, SiegeEnemyKind.Goblin);
        second.X += link.Outward.X * 1.5;
        second.Y += link.Outward.Z * 1.5;
        var troll = Pursuer(game, link, SiegeEnemyKind.StoneTroll);
        troll.X -= link.Outward.Z * 3;
        troll.Y += link.Outward.X * 3;
        for (int i = 0; i < 90; i++)
        {
            game.Settlement!.Advance(game, .1);
            Assert.False(troll.IsClimbing);
            var a = first.WorldFeet(game.Map); var b = second.WorldFeet(game.Map);
            if (a.Y < b.Y + WorldScale.Feet((float)second.HeightFeet) &&
                b.Y < a.Y + WorldScale.Feet((float)first.HeightFeet))
                Assert.True(Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z)) >=
                    first.CollisionRadius + second.CollisionRadius - .001);
        }
    }

    [Fact]
    public void ClimbSaveAndPresentationRetainElevationTargetAndLaneIdentity()
    {
        var (game, link) = Course();
        var enemy = Pursuer(game, link, SiegeEnemyKind.Orc);
        for (int i = 0; i < 80 && (!enemy.IsClimbing || enemy.LadderProgress < .25f); i++)
            game.Settlement!.Advance(game, .1);
        Assert.True(enemy.IsClimbing);
        var presentation = new SiegePresentation();
        presentation.Advance(game, 0, running: false);
        var shown = Assert.Single(presentation.Current!.Enemies);
        Assert.Equal(enemy.LadderWallId, shown.LadderWallId);
        Assert.Equal(enemy.Elevation, shown.Elevation);
        Assert.True(Vector2.Dot(SiegeMotion.Enemy(presentation.Current, shown).Forward,
            new(link.Facing.X, link.Facing.Z)) > .999f);
        foreach (var wall in game.Settlement!.Walls)
        {
            wall.ArrowCooldown = WallDefenses.Get(WallDefenseKind.None).ReloadSeconds;
            wall.DefenseCooldown = WallDefenses.MaximumReload;
        }
        string json = SaveGameStore.Serialize(game);
        var restored = SaveGameStore.Deserialize(json);
        var loaded = Assert.Single(restored.Settlement!.Enemies);
        Assert.Equal(enemy.LadderWallId, loaded.LadderWallId);
        Assert.Equal(enemy.LadderSlot, loaded.LadderSlot);
        Assert.Equal(enemy.LadderProgress, loaded.LadderProgress);
        Assert.Equal(enemy.WorldFeet(game.Map), loaded.WorldFeet(restored.Map));
        Assert.True(loaded.PursuingHero);
        restored.HeroCollision = game.HeroCollision;
        restored.Settlement.Advance(restored, .1);
        Assert.True(loaded.LadderProgress > enemy.LadderProgress);
        var invalid = JsonNode.Parse(json)!;
        invalid["Settlement"]!["Goblins"]![0]!["LadderWallId"] = int.MaxValue;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(invalid.ToJsonString()));
    }

    [Fact]
    public void SwordProjectileAndDeathUseTheSameElevatedFeet()
    {
        var (game, link) = Course();
        var elevated = Pursuer(game, link, SiegeEnemyKind.Goblin);
        elevated.X = game.Hero!.X + 1;
        elevated.Y = game.Hero.Z;
        elevated.Elevation = elevated.PreviousElevation = game.Hero.Y;
        var below = Pursuer(game, link, SiegeEnemyKind.Goblin);
        below.X = elevated.X; below.Y = elevated.Y;
        double health = elevated.Health;
        game.Hero.Yaw = -MathF.PI / 2;
        game.Hero.AttackSeconds = 0;
        game.AdvanceHeroCombat(.75);
        Assert.Equal(health - HeroCombatGeometry.SwordDamage, elevated.Health);
        Assert.Equal(health, below.Health);
        game.Settlement!.ProjectileList.Add(new SiegeProjectile
        {
            Id = 1, TargetId = elevated.Id, Damage = 1000, Kind = WallDefenseKind.None,
            TravelSeconds = .1, StartX = elevated.X - .5, StartY = elevated.Y,
            EndX = elevated.X + .5, EndY = elevated.Y,
            WorldStartHeight = elevated.WorldFeet(game.Map).Y + .5f,
            WorldEndHeight = elevated.WorldFeet(game.Map).Y + .5f,
        });
        game.Settlement.AdvanceCommittedAttacks(game, .1);
        Assert.Equal(0, elevated.Health);
        Assert.Equal(health, below.Health);
        Assert.Equal(elevated.Elevation, Assert.Single(game.Settlement.Deaths).Elevation);
    }

    [Fact]
    public void RemovedLadderDetachesPursuerIntoOrdinaryFalling()
    {
        var (game, link) = Course();
        var enemy = Pursuer(game, link, SiegeEnemyKind.Orc);
        for (int i = 0; i < 80 && (!enemy.IsClimbing || enemy.LadderProgress < .3f); i++)
            game.Settlement!.Advance(game, .1);
        Assert.True(enemy.IsClimbing);
        float height = enemy.WorldFeet(game.Map).Y;
        game.Settlement!.Walls.First(w => w.Id == link.WallId).Health = 0;
        game.Settlement.InvalidateWallTopology();
        game.Settlement.Advance(game, .1);
        Assert.False(enemy.IsClimbing);
        Assert.False(enemy.OrcAttacking);
        Assert.InRange(enemy.WorldFeet(game.Map).Y, height - .11f, height - .01f);
    }

    [Fact]
    public void MidLadderTargetUsesItsStableLandingWithoutSearchingTheWholeNetwork()
    {
        var (game, link) = Course();
        var enemy = Pursuer(game, link, SiegeEnemyKind.Orc);
        var hero = game.Hero!;
        hero.IsClimbing = true;
        hero.LadderWallId = link.WallId;
        hero.LadderSlot = link.Slot;
        hero.Grounded = false;
        for (int i = 0; i < 80; i++)
        {
            hero.LadderProgress = .25f + i / 160f;
            hero.SetPosition(link.At(hero.LadderProgress));
            game.Settlement!.Advance(game, .1);
        }
        var state = game.Settlement!;
        Assert.True(enemy.PursuingHero);
        Assert.False(enemy.IsClimbing);
        Vector3 actorLanding = link.BottomLanding + link.At(0, (float)enemy.CollisionRadius) - link.Bottom;
        Assert.InRange(Vector3.Distance(enemy.WorldFeet(game.Map), actorLanding), 0, .03f);
        Assert.Equal(1, state.EnemyTraversalSearchesStarted);
        Assert.Equal(1, state.EnemyTraversalPlanningPasses);
        Assert.Equal(1, state.EnemyTraversalWalkProbes);
        output.WriteLine($"Occupied-ladder planning: total={state.EnemyTraversalPlanningMilliseconds:F3}ms, " +
            $"worst={state.EnemyTraversalPlanningWorstMilliseconds:F3}ms, probes={state.EnemyTraversalWalkProbes}");
    }

    [Fact]
    public void LadderNetworkSearchIsResumableAndBoundsExactCollisionProbesAcrossWorkerCopies()
    {
        var (game, link) = Course();
        Pursuer(game, link, SiegeEnemyKind.Orc);
        game.Hero!.Grounded = true;
        for (int i = 0; i < 30; i++)
        {
            var state = game.Settlement!;
            long probes = state.EnemyTraversalWalkProbes;
            state.Advance(game, .1);
            Assert.InRange(state.EnemyTraversalWalkProbes - probes, 0,
                SettlementState.EnemyTraversalProbesPerPass);
            game.Settlement = state.ForkForSimulation(game);
        }
        Assert.True(game.Settlement!.EnemyTraversalSearchesStarted > 0);
        Assert.True(game.Settlement.EnemyTraversalPlanningPasses > 1);
        Assert.True(game.Settlement.EnemyTraversalWalkProbes > SettlementState.EnemyTraversalProbesPerPass);
        output.WriteLine($"Ladder planning: passes={game.Settlement.EnemyTraversalPlanningPasses}, " +
            $"worst={game.Settlement.EnemyTraversalPlanningWorstMilliseconds:F3}ms, " +
            $"worst probe={game.Settlement.EnemyTraversalWalkProbeWorstMilliseconds:F3}ms, " +
            $"cache hits={game.Settlement.EnemyTraversalConnectionCacheHits}");
    }

    [Fact]
    public void BlockedMidLadderApproachCannotRunTheEntireGraphInOneSiegeTick()
    {
        var (game, link) = Course(blockedApproach: true);
        Pursuer(game, link, SiegeEnemyKind.Orc);
        game.Hero!.IsClimbing = true;
        game.Hero.LadderWallId = link.WallId;
        game.Hero.LadderSlot = link.Slot;
        game.Hero.LadderProgress = .5f;
        game.Hero.Grounded = false;
        game.Hero.SetPosition(link.At(.5f));
        for (int i = 0; i < 40; i++)
        {
            long probes = game.Settlement!.EnemyTraversalWalkProbes;
            game.Settlement.Advance(game, .1);
            Assert.InRange(game.Settlement.EnemyTraversalWalkProbes - probes, 0,
                SettlementState.EnemyTraversalProbesPerPass);
            game.Settlement = game.Settlement.ForkForSimulation(game);
        }
        Assert.True(game.Settlement!.EnemyTraversalPlanningPasses > 1);
        output.WriteLine($"Blocked occupied-ladder planning: passes={game.Settlement.EnemyTraversalPlanningPasses}, " +
            $"worst={game.Settlement.EnemyTraversalPlanningWorstMilliseconds:F3}ms, " +
            $"worst probe={game.Settlement.EnemyTraversalWalkProbeWorstMilliseconds:F3}ms, " +
            $"probes={game.Settlement.EnemyTraversalWalkProbes}, cache hits={game.Settlement.EnemyTraversalConnectionCacheHits}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlaygroundAcquiredTargetSurvivesMidClimbLoadAndOccludedTowerLanding(bool rendered)
    {
        var game = HeroPlayground.CreateLadderCourse();
        var hero = game.Hero!;
        var state = game.Settlement!;
        var enemy = Assert.Single(state.Enemies);
        var link = state.HeroLadders(game).OrderBy(l => Vector3.Distance(l.BottomLanding, hero.Position)).First();
        var collision = Fortifications(game, link, rendered: rendered);
        game.HeroCollision = collision;
        state.Advance(game, .1);
        Assert.True(enemy.PursuingHero, state.HeroEnemyTraversalDebug(game, enemy.Id));
        hero.IsClimbing = true; hero.LadderWallId = link.WallId; hero.LadderSlot = link.Slot;
        hero.LadderProgress = .3f; hero.Grounded = false;
        hero.SetPosition(link.At(.3f));
        for (int i = 0; i < 10; i++) state.Advance(game, .1);
        foreach (var wall in state.Walls)
        {
            wall.ArrowCooldown = WallDefenses.Get(WallDefenseKind.None).ReloadSeconds;
            wall.DefenseCooldown = WallDefenses.MaximumReload;
        }
        game = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        state = game.Settlement!; hero = game.Hero!; enemy = Assert.Single(state.Enemies);
        foreach (var wall in state.Walls) wall.ArrowCooldown = wall.DefenseCooldown = 1000;
        game.HeroCollision = collision;
        hero.IsClimbing = false; hero.LadderWallId = null; hero.Grounded = true;
        hero.SetPosition(link.TopLanding - link.Outward * 1.3f);
        for (int i = 0; i < 250 && enemy.Elevation < .35f; i++) state.Advance(game, .1);
        Assert.True(enemy.IsClimbing && enemy.Elevation > .35f, state.HeroEnemyTraversalDebug(game, enemy.Id));
        output.WriteLine(state.HeroEnemyTraversalDebug(game, enemy.Id));
    }

    [Fact]
    public void EquivalentCollisionPublicationsCannotStarveAnAcquiredRoofPursuit()
    {
        var game = HeroPlayground.CreateLadderCourse();
        var state = game.Settlement!;
        var hero = game.Hero!;
        var enemy = Assert.Single(state.Enemies);
        var link = state.HeroLadders(game).OrderBy(l => Vector3.Distance(l.BottomLanding, hero.Position)).First();
        var first = Fortifications(game, link, rendered: true);
        var second = Fortifications(game, link, rendered: true);
        game.HeroCollision = first;
        state.Advance(game, .1);
        Assert.True(enemy.PursuingHero);
        hero.Grounded = true;
        hero.SetPosition(link.TopLanding - link.Outward * 1.3f);
        for (int i = 0; i < 160 && enemy.Elevation < .35f; i++)
        {
            game.Touch();
            game.HeroCollision = i % 2 == 0 ? second : first;
            state.Advance(game, .1);
            game.Settlement = state.ForkForSimulation(game);
            state = game.Settlement;
            enemy = Assert.Single(state.Enemies);
        }
        Assert.True(enemy.IsClimbing && enemy.Elevation > .35f, state.HeroEnemyTraversalDebug(game, enemy.Id));
        Assert.Equal(1, state.EnemyTraversalSearchesStarted);
        output.WriteLine(state.HeroEnemyTraversalDebug(game, enemy.Id));
    }

    [Fact]
    public void FullSizeOrcClearsNativeDeckLipAndLegacyClimbSaveRealignsThroughCollision()
    {
        var (game, link) = Course();
        var enemy = Pursuer(game, link, SiegeEnemyKind.Orc);
        float radius = (float)enemy.CollisionRadius, height = WorldScale.Feet((float)enemy.HeightFeet);
        var collision = Fortifications(game, link, rendered: true, deckLip: true);
        game.HeroCollision = collision;
        var blocked = collision.Move(link.At(0), link.Top - link.Bottom, radius, height);
        Assert.True(blocked.HitCeiling);
        Assert.InRange(blocked.Feet.Y, link.Top.Y - height - .18f, link.Top.Y - height - .15f);
        var cleared = collision.Move(link.At(0, radius), link.At(1, radius) - link.At(0, radius), radius, height);
        Assert.False(cleared.HitCeiling);
        Assert.InRange(Vector3.Distance(cleared.Feet, link.At(1, radius)), 0, .002f);
        var heroSweep = collision.Move(link.At(0), link.Top - link.Bottom, HeroState.Radius, HeroState.Height);
        Assert.False(heroSweep.HitCeiling);
        Assert.Equal(link.At(.5f), link.At(.5f, HeroState.Radius));

        for (int i = 0; i < 160 && (!enemy.IsClimbing || enemy.LadderProgress < .7f); i++)
            game.Settlement!.Advance(game, .1);
        Assert.True(enemy.IsClimbing);
        Assert.InRange(Vector3.Distance(enemy.WorldFeet(game.Map), link.At(enemy.LadderProgress, radius)), 0, .002f);
        foreach (var wall in game.Settlement!.Walls)
        {
            wall.ArrowCooldown = WallDefenses.Get(WallDefenseKind.None).ReloadSeconds;
            wall.DefenseCooldown = WallDefenses.MaximumReload;
        }
        string json = SaveGameStore.Serialize(game);
        var restored = SaveGameStore.Deserialize(json);
        var loaded = Assert.Single(restored.Settlement!.Enemies);
        Assert.Equal(enemy.WorldFeet(game.Map), loaded.WorldFeet(restored.Map));

        var legacy = JsonNode.Parse(json)!;
        Vector3 oldAxis = link.At(enemy.LadderProgress);
        legacy["Settlement"]!["Goblins"]![0]!["X"] = oldAxis.X;
        legacy["Settlement"]!["Goblins"]![0]!["Y"] = oldAxis.Z;
        restored = SaveGameStore.Deserialize(legacy.ToJsonString());
        restored.HeroCollision = collision;
        loaded = Assert.Single(restored.Settlement!.Enemies);
        float progress = loaded.LadderProgress;
        restored.Settlement.Advance(restored, .1);
        Assert.Equal(progress, loaded.LadderProgress);
        Assert.InRange(Vector3.Distance(loaded.WorldFeet(restored.Map), link.At(progress, radius)), 0, .002f);
        foreach (var wall in restored.Settlement.Walls) wall.ArrowCooldown = wall.DefenseCooldown = 1000;
        for (int i = 0; i < 100 && loaded.IsClimbing; i++) restored.Settlement.Advance(restored, .1);
        Assert.False(loaded.IsClimbing, restored.Settlement.HeroEnemyTraversalDebug(restored, loaded.Id));
        Assert.InRange(Vector3.Distance(loaded.WorldFeet(restored.Map), link.TopLanding), 0, .03f);
        Assert.Equal(radius, loaded.CollisionRadius, 6);
        restored.Hero = null;
        for (int i = 0; i < 160 && (loaded.IsClimbing || loaded.Elevation > .01f); i++)
            restored.Settlement.Advance(restored, .1);
        Assert.False(loaded.IsClimbing);
        Assert.InRange(loaded.Elevation, 0, .01f);
    }

    [Fact]
    public void RoofPursuitUsesSupportedMeleeApproachWhenHeroFitsBesideParapetButOrcDoesNot()
    {
        var game = HeroPlayground.CreateLadderCourse();
        var state = game.Settlement!;
        var hero = game.Hero!;
        var enemy = Assert.Single(state.Enemies);
        var link = state.HeroLadders(game).OrderBy(l => Vector3.Distance(l.BottomLanding, hero.Position)).First();
        var collision = Fortifications(game, link, rendered: true, deckLip: true);
        game.HeroCollision = collision;
        state.Advance(game, .1);
        Assert.True(enemy.PursuingHero);
        hero.Grounded = true;
        hero.SetPosition(link.TopLanding - link.Outward * 2);
        Assert.True(collision.Contains(hero.Position, HeroState.Radius, HeroState.Height));
        Assert.False(collision.Contains(hero.Position, (float)enemy.CollisionRadius, WorldScale.Feet((float)enemy.HeightFeet)));
        double health = hero.Health;
        for (int i = 0; i < 400 && hero.Health == health; i++) state.Advance(game, .1);
        Assert.True(enemy.Elevation > .5f && !enemy.IsClimbing, state.HeroEnemyTraversalDebug(game, enemy.Id));
        Assert.True(hero.Health < health, state.HeroEnemyTraversalDebug(game, enemy.Id));
        Assert.Equal(new Vector2(hero.X, hero.Z), enemy.HeroTarget);
        Assert.InRange(Vector3.Distance(enemy.WorldFeet(game.Map), hero.Position), 0, SettlementState.MeleeDistance(enemy));
        Assert.True(collision.Contains(enemy.WorldFeet(game.Map), (float)enemy.CollisionRadius,
            WorldScale.Feet((float)enemy.HeightFeet)));
        Assert.True(state.EnemyElevationSupported(game, enemy));
    }
}
