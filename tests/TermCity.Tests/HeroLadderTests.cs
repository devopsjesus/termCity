using System.Numerics;
using System.Text.Json.Nodes;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HeroLadderTests
{
    private static HeroCollisionWorld Fortifications(CityGame game, bool blockExit = false, LadderLink link = default)
    {
        var boxes = new List<HeroCollisionBox>
        {
            new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity),
        };
        foreach (var wall in game.Settlement!.Walls.Where(w => w.Health > 0))
        {
            var tangent = wall.Tangent;
            var normal = new Vector2(-tangent.Y, tangent.X);
            float ground = WallDamageLayout.GroundHeight(wall, game.Map);
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.Atan2(tangent.Y, tangent.X));
            foreach (var fragment in WallDamageLayout.Fragments(wall))
            {
                var plane = wall.Center + tangent * fragment.Center.X + normal * fragment.Center.Z;
                boxes.Add(new(new(plane.X, ground + fragment.Center.Y, plane.Y), fragment.Size, rotation));
            }
        }
        if (blockExit) boxes.Add(new(link.TopLanding + Vector3.UnitY * .7f, new(.7f, 1.4f, .7f), Quaternion.Identity));
        return new(new(new(0, -10, 0), new(128, 100, 128)), boxes: boxes);
    }

    private static (CityGame Game, LadderLink Link) Course(bool side = false)
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var link = game.Settlement!.HeroLadders(game).First(l => side == l.LowerWallId.HasValue);
        game.Hero!.SetPosition(link.Bottom);
        game.Hero.Grounded = !side;
        game.HeroCollision = Fortifications(game);
        return (game, link);
    }

    private static void Input(CityGame game, float forward, HeroButtons buttons = HeroButtons.None, float? yaw = null)
    {
        var hero = game.Hero!;
        game.ApplyHeroInput(new(hero.AcknowledgedInput + 1, forward, 0, yaw ?? hero.Yaw, buttons), true, game.HeroCollision);
        game.Update(1.0 / 60);
    }

    private static void Mount(CityGame game, LadderLink link)
    {
        Input(game, 1, yaw: MathF.Atan2(-link.Facing.X, -link.Facing.Z));
        Assert.True(game.Hero!.IsClimbing, $"Mount rejected at {game.Hero.Position}, link {link}, contains={game.HeroCollision!.Contains(game.Hero.Position, HeroState.Radius, HeroState.Height)}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void JumpApproachMountsOnceAndOnlyAFreshJumpReleases(bool airborne)
    {
        var (game, link) = Course();
        var hero = game.Hero!;
        if (airborne)
        {
            hero.SetPosition(link.At(.2f));
            hero.Grounded = false; hero.VelocityY = 3;
        }
        double stamina = hero.Stamina;
        Input(game, 1, HeroButtons.Jump, MathF.Atan2(-link.Facing.X, -link.Facing.Z));
        Assert.True(hero.IsClimbing);
        Assert.Equal(0, hero.VelocityY);
        Assert.Equal(stamina, hero.Stamina);
        game.Update(1d / 60);
        Assert.True(hero.IsClimbing, "The consumed mount press must not become a delayed jump-off.");
        Input(game, 0);
        Input(game, 1, HeroButtons.Jump);
        Assert.False(hero.IsClimbing);
        Assert.True(hero.VelocityY > 0);
        Assert.True(hero.LadderGrabCooldown > 0);
        Assert.InRange(hero.Stamina, stamina - 12, stamina - 11);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActualAccessAndSideLinksMountClimbAndExit(bool side)
    {
        var (game, link) = Course(side);
        Mount(game, link);
        for (int i = 0; i < 600 && game.Hero!.IsClimbing; i++) game.Update(1.0 / 60);
        Assert.False(game.Hero!.IsClimbing, $"Stopped at {game.Hero.Position}, progress={game.Hero.LadderProgress}, blocked={game.Hero.LadderExitBlocked}, link={link}");
        Assert.True(game.Hero.Grounded);
        Assert.InRange(Vector3.Distance(game.Hero.Position, link.TopLanding), 0, .02f);
    }

    [Fact]
    public void ClimbingAttackFreezesMotionAndStowsShieldWithoutRollOrSprint()
    {
        var (game, link) = Course();
        Mount(game, link);
        float before = game.Hero!.Y;
        Input(game, 1, HeroButtons.Attack | HeroButtons.Block | HeroButtons.Roll | HeroButtons.Sprint);
        Assert.True(game.Hero.AttackSeconds >= 0);
        Assert.Equal(before, game.Hero.Y);
        Assert.False(game.Hero.Blocking);
        Assert.Equal(0, game.Hero.RollSeconds);
        for (int i = 0; i < 50; i++) game.Update(1.0 / 60);
        Assert.True(game.Hero.Y > before);
    }

    [Fact]
    public void JumpOffCannotImmediatelyRegrabAndSupportLossFalls()
    {
        var (game, link) = Course();
        Mount(game, link);
        for (int i = 0; i < 40; i++) game.Update(1.0 / 60);
        Input(game, 1, HeroButtons.Jump);
        Assert.False(game.Hero!.IsClimbing);
        Assert.True(game.Hero.VelocityY > 0);
        Input(game, 1);
        Assert.False(game.Hero.IsClimbing, $"Stopped at {game.Hero.Position}, progress={game.Hero.LadderProgress}, blocked={game.Hero.LadderExitBlocked}, link={link}");
        Assert.True(game.Hero.LadderGrabCooldown > 0);

        game.Hero.SetPosition(link.At(.5f)); game.Hero.LadderGrabCooldown = 0;
        Mount(game, link);
        game.Settlement!.Walls.First(w => w.Id == link.WallId).Health = 0;
        game.Settlement.InvalidateWallTopology();
        game.HeroCollision = Fortifications(game);
        Input(game, 0);
        Assert.False(game.Hero.IsClimbing);
        Assert.True(game.Hero.VelocityY < 0);
    }

    [Fact]
    public void BlockedExitWaitsAttachedAndResumesWhenClear()
    {
        var (game, link) = Course();
        game.Hero!.SetPosition(link.At(.98f));
        Mount(game, link);
        game.HeroCollision = Fortifications(game, true, link);
        for (int i = 0; i < 30; i++) game.Update(1.0 / 60);
        Assert.True(game.Hero.IsClimbing);
        Assert.True(game.Hero.LadderExitBlocked);
        game.HeroCollision = Fortifications(game);
        for (int i = 0; i < 60 && game.Hero.IsClimbing; i++) game.Update(1.0 / 60);
        Assert.False(game.Hero.IsClimbing);
    }

    [Fact]
    public void AttachmentSurvivesPauseSnapshotAndLoadButInvalidProgressIsRejected()
    {
        var (game, link) = Course();
        Mount(game, link);
        for (int i = 0; i < 30; i++) game.Update(1.0 / 60);
        var hero = game.Hero!;
        var position = hero.Position;
        game.Paused = true; game.Update(2);
        Assert.Equal(position, hero.Position);
        Assert.True(hero.Copy().IsClimbing);
        var saved = SaveGameStore.Serialize(game);
        var loaded = SaveGameStore.Deserialize(saved);
        Assert.True(loaded.Hero!.IsClimbing);
        Assert.Equal(hero.LadderProgress, loaded.Hero.LadderProgress);
        Assert.Equal(position, loaded.Hero.Position);
        Assert.False(loaded.Hero.DirectControl);
        var json = JsonNode.Parse(saved)!;
        json["Hero"]!["LadderProgress"] = 2;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
    }

    [Fact]
    public void SharedLanesRespectOccupantsAndRejectOversizedBodies()
    {
        var (game, link) = Course();
        Assert.True(link.SupportsBody(.62f, 1.35f));
        Assert.False(link.SupportsBody(.91f, 2));
        Assert.False(game.Settlement!.LadderLaneClear(game, link, game.Hero!.Position, .62f, 1.35f));
        Assert.True(game.Settlement.LadderLaneClear(game, link, game.Hero.Position, .62f, 1.35f, ignoreHero: true));
        Assert.True(game.Settlement.LadderSupported(game, link));
        game.Settlement.InvalidateWallTopology();
        Assert.False(game.Settlement.LadderSupported(game, link));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeldForwardTopEntryDescendsWithoutAnOvershootOrBackwardCorrection(bool side)
    {
        var (game, link) = Course(side);
        var hero = game.Hero!;
        hero.SetPosition(link.TopLanding - link.Outward * .4f);
        hero.Grounded = true;
        var start = hero.Position;
        float yaw = MathF.Atan2(-link.Outward.X, -link.Outward.Z);
        float previousAlong = Vector3.Dot(hero.Position - start, link.Outward);
        for (int i = 0; i < 180 && (!hero.IsClimbing || hero.LadderProgress > .9f); i++)
        {
            var before = hero.Position;
            Input(game, 1, yaw: yaw);
            float along = Vector3.Dot(hero.Position - start, link.Outward);
            Assert.True(along >= previousAlong - .0001f, $"Forward entry moved backward: {before} -> {hero.Position}");
            Assert.InRange(Vector3.Distance(before, hero.Position), 0, .045f);
            previousAlong = along;
        }
        Assert.True(hero.IsClimbing);
        Assert.True(hero.LadderForwardDescent);
        Assert.InRange(hero.LadderProgress, .01f, .9f);
        Assert.InRange(Vector2.Distance(new(hero.X, hero.Z), new(link.Top.X, link.Top.Z)), 0, .005f);
        for (int i = 0; i < 600 && hero.IsClimbing; i++) game.Update(1d / 60);
        Assert.False(hero.IsClimbing);
        Assert.True(hero.Grounded);
        Assert.False(hero.LadderForwardDescent);
        Assert.InRange(Vector3.Distance(hero.Position, link.BottomLanding), 0, .02f);
    }

    [Fact]
    public void ReleasingTopEntryForwardRestoresNormalControlsAndSnapshotsKeepOnlyLiveIntent()
    {
        var (game, link) = Course();
        var hero = game.Hero!;
        hero.SetPosition(link.TopLanding);
        hero.Grounded = true;
        Input(game, 1, yaw: MathF.Atan2(-link.Outward.X, -link.Outward.Z));
        for (int i = 0; i < 180 && hero.LadderProgress > .8f; i++) game.Update(1d / 60);
        Assert.True(hero.LadderForwardDescent);
        var snapshot = game.CreateSimulationSnapshot();
        Assert.True(snapshot.Hero!.LadderForwardDescent);
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.True(loaded.Hero!.IsClimbing);
        Assert.False(loaded.Hero.LadderForwardDescent);
        Assert.Equal(hero.Position, loaded.Hero.Position);
        float before = hero.Y;
        game.Paused = true;
        Input(game, 0);
        Assert.False(hero.LadderForwardDescent);
        game.Update(.5);
        Assert.Equal(before, hero.Y);
        game.Paused = false;
        Input(game, 1);
        Assert.True(hero.Y > before, "A fresh W press after release must climb up.");
        before = hero.Y;
        Input(game, -1);
        Assert.True(hero.Y < before, "S must retain ordinary downward climbing.");
    }

    [Fact]
    public void OccupiedTopEntryWaitsAtTheEdgeAndContinuesForwardWhenTheLaneClears()
    {
        var (game, link) = Course();
        var hero = game.Hero!;
        hero.SetPosition(link.TopLanding - link.Outward * .3f);
        hero.Grounded = true;
        var start = hero.Position;
        var blocker = new SettlementDefender
        {
            Id = 1, Health = 100, X = link.TopLanding.X, Y = link.TopLanding.Z,
            Elevation = link.TopLanding.Y - TerrainSprite.Elevation(game.Map, (int)link.TopLanding.X, (int)link.TopLanding.Z),
        };
        game.Settlement!.DefenderList.Add(blocker);
        Input(game, 1, yaw: MathF.Atan2(-link.Outward.X, -link.Outward.Z));
        Assert.Equal(start, hero.Position);
        Assert.False(hero.IsClimbing);
        Assert.True(hero.LadderExitBlocked);
        Assert.Equal(0, hero.VelocityY);
        game.Settlement.DefenderList.Clear();
        for (int i = 0; i < 180 && (!hero.IsClimbing || hero.LadderProgress > .9f); i++) game.Update(1d / 60);
        Assert.True(hero.LadderForwardDescent);
        Assert.True(hero.LadderProgress < .9f);
        Assert.False(hero.LadderExitBlocked);
    }

    [Fact]
    public void ForwardTopEntryCanJumpOffAndPossessionChangesDoNotRetainTheInputOverride()
    {
        var (game, link) = Course();
        var hero = game.Hero!;
        hero.SetPosition(link.TopLanding);
        hero.Grounded = true;
        Input(game, 1, yaw: MathF.Atan2(-link.Outward.X, -link.Outward.Z));
        for (int i = 0; i < 120 && hero.LadderProgress > .9f; i++) game.Update(1d / 60);
        Assert.True(hero.LadderForwardDescent);
        game.ApplyHeroInput(new(hero.AcknowledgedInput + 1, 0, 0, hero.Yaw, HeroButtons.None), false, game.HeroCollision);
        Assert.False(hero.LadderForwardDescent);
        Assert.True(hero.IsClimbing);
        Input(game, 1, HeroButtons.Jump);
        Assert.False(hero.IsClimbing);
        Assert.False(hero.LadderForwardDescent);
        Assert.True(hero.VelocityY > 0);
        Assert.True(hero.LadderGrabCooldown > 0);
    }

    [Fact]
    public void TopApproachCanDescendAndCommandOrderUsesTheAccessLadder()
    {
        var (game, link) = Course();
        game.Hero!.SetPosition(link.TopLanding);
        game.Hero.Grounded = true;
        Input(game, 1, yaw: MathF.Atan2(-link.Outward.X, -link.Outward.Z));
        Assert.True(game.Hero.IsClimbing);
        Input(game, -1);
        for (int i = 0; i < 60 && game.Hero.LadderProgress == 1; i++) game.Update(1.0 / 60);
        Assert.True(game.Hero.LadderProgress < 1);
        game.Hero.DirectControl = false;
        Assert.True(game.CommandHero(new(40, 40)).Success);
        for (int i = 0; i < 600 && game.Hero.IsClimbing; i++) game.Update(1.0 / 60);
        Assert.False(game.Hero.IsClimbing);
        Assert.True(game.Hero.Grounded);
        Assert.Null(game.Hero.DescentWallId);
    }

    [Fact]
    public void PassingDoesNotMagnetizeButDeliberateAirborneCatchAttaches()
    {
        var (game, link) = Course();
        var across = new Vector3(-link.Outward.Z, 0, link.Outward.X);
        Input(game, 1, yaw: MathF.Atan2(-across.X, -across.Z));
        Assert.False(game.Hero!.IsClimbing);
        game.Hero.SetPosition(link.At(.35f) + link.Outward * .2f);
        game.Hero.Grounded = false;
        Mount(game, link);
        Assert.InRange(game.Hero.LadderProgress, .34f, .36f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompatibleAccessProvidesFullOrcBodyClearanceFromGroundToPlatform(bool side)
    {
        var (game, _) = Course();
        var link = game.Settlement!.HeroLadders(game).First(l =>
            side == l.LowerWallId.HasValue && l.SupportsBody(.62f, 1.35f));
        var world = game.HeroCollision!;
        var feet = link.Bottom;
        Assert.True(world.Contains(feet, .62f, 1.35f), $"Body blocked at base of {link}");
        for (int i = 1; i <= 120; i++)
        {
            var next = link.At(i / 120f);
            Assert.True(world.Contains(next, .62f, 1.35f), $"Body blocked at {next} on {link}");
            var moved = world.Move(feet, next - feet, .62f, 1.35f).Feet;
            Assert.InRange(Vector3.Distance(moved, next), 0, .005f);
            feet = moved;
        }
        Assert.True(world.Contains(link.TopLanding, .62f, 1.35f), $"Body blocked at exit of {link}");
        Assert.InRange(Vector3.Distance(world.Move(feet, link.TopLanding - feet, .62f, 1.35f).Feet,
            link.TopLanding), 0, .005f);
    }

    [Fact]
    public void TopMountAlignmentMovesContinuouslyAndPersistsAcrossLoad()
    {
        var (game, link) = Course();
        var hero = game.Hero!;
        hero.SetPosition(link.TopLanding); hero.Grounded = true;
        Input(game, 1, yaw: MathF.Atan2(-link.Outward.X, -link.Outward.Z));
        Assert.True(hero.IsClimbing);
        Assert.Equal(1, hero.LadderLandingProgress);
        var start = hero.Position;
        Input(game, -1);
        Assert.InRange(Vector3.Distance(start, hero.Position), .01f, .04f);
        Assert.InRange(hero.LadderLandingProgress, .01f, .99f);
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(hero.Position, loaded.Hero!.Position);
        Assert.Equal(hero.LadderLandingProgress, loaded.Hero.LadderLandingProgress);
        Assert.Equal(-1, loaded.Hero.LadderLandingDirection);
        Assert.True(loaded.Hero.IsClimbing);
    }

    [Theory]
    [InlineData(60, false)]
    [InlineData(120, false)]
    [InlineData(60, true)]
    [InlineData(120, true)]
    public async Task ResponsiveSingleFrameSwordPulseFreezesWholeSwingThenResumesClimbing(int rate, bool publicationOnlyFrame)
    {
        var (game, link) = Course();
        game.Hero!.SetPosition(link.At(.4f));
        Mount(game, link);
        await using var session = new GameSession(game);
        session.SetHeroCollision(game.HeroCollision!);
        Assert.True(session.ToggleHeroControl());
        float start = game.Hero.Y;
        double stamina = game.Hero.Stamina;
        float yaw = MathF.Atan2(-link.Facing.X, -link.Facing.Z);
        session.SetHeroInput(1, 0, yaw, HeroButtons.Attack);
        session.UpdateResponsive(publicationOnlyFrame ? 0 : 1.0 / rate);
        bool observedSwing = false, completedSwing = false;
        for (int i = 0; i < rate * 2; i++)
        {
            session.SetHeroInput(1, 0, yaw, HeroButtons.None);
            await Task.Delay(1);
            session.UpdateResponsive(1.0 / rate);
            if (game.Hero.AttackSeconds >= 0)
            {
                observedSwing = true;
                Assert.Equal(start, game.Hero.Y);
                Assert.False(game.Hero.Blocking);
                Assert.Equal(0, game.Hero.RollSeconds);
            }
            else if (observedSwing) completedSwing = true;
        }
        game.Paused = true;
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            Assert.True(timeout.Elapsed.TotalSeconds < 10, "Responsive climbing input did not drain.");
            await Task.Delay(1);
            session.UpdateResponsive(0);
        }
        Assert.True(observedSwing, $"Sword pulse lost: attack={game.Hero.AttackSeconds}, stamina={game.Hero.Stamina}/{stamina}, ack={game.Hero.AcknowledgedInput}");
        Assert.True(completedSwing);
        Assert.True(game.Hero.Y > start + .05f);
    }

    [Fact]
    public async Task ResponsiveSwordPulseSurvivesPublicationBeforeItsFirstFixedTick()
    {
        var (game, link) = Course();
        game.Hero!.SetPosition(link.At(.4f));
        Mount(game, link);
        await using var session = new GameSession(game);
        session.SetHeroCollision(game.HeroCollision!);
        Assert.True(session.ToggleHeroControl());
        var hero = game.Hero;
        long tick = hero.Tick;
        float height = hero.Y;
        session.SetHeroInput(1, 0, hero.Yaw, HeroButtons.Attack);
        session.UpdateResponsive(.016);
        await Drain();
        Assert.Equal(tick, hero.Tick);
        Assert.Equal(-1, hero.AttackSeconds);
        Assert.Equal(HeroButtons.Attack, hero.PendingButtons);
        session.SetHeroInput(1, 0, hero.Yaw, HeroButtons.None);
        session.UpdateResponsive(.016);
        await Drain();
        Assert.Equal(tick + 1, hero.Tick);
        Assert.True(hero.AttackSeconds >= 0);
        Assert.Equal(HeroButtons.None, hero.PendingButtons);
        Assert.Equal(height, hero.Y);

        async Task Drain()
        {
            var timeout = System.Diagnostics.Stopwatch.StartNew();
            while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
            {
                Assert.True(timeout.Elapsed.TotalSeconds < 10, "A fractional hero input did not publish.");
                await Task.Delay(1);
                session.UpdateResponsive(0);
            }
        }
    }
}
