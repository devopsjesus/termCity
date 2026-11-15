using System.Diagnostics;
using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Persistence;
using static TermCity.GodotApp.SettlementSmoke;
using NVector3 = System.Numerics.Vector3;

namespace TermCity.GodotApp;

internal static class HeroLadderSmoke
{
    public static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        game.ProfileUpdates = true;
        var hero = game.Hero!;
        var enemy = game.Settlement!.Enemies.Single(e => e.Kind == SiegeEnemyKind.Orc);
        var ladder = game.Settlement.HeroLadders(game)
            .OrderBy(link => NVector3.Distance(link.BottomLanding, hero.Position)).First();
        host.Map.SetPerspective(true);
        session.ClosePrompt();
        session.SelectHero();
        session.SetZoom(0);
        await Frames(host);
        Require(session.ToggleHeroControl(), "The ladder founder must be possessable.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, 30, "First-person ladder scene did not prepare.");
        game.Paused = false;
        KeyEvent(Key.W, true);
        await Until(() => hero.IsClimbing, 8, "Walking toward the real access ladder did not automatically grab it.");
        await Until(() => hero.LadderProgress >= .3f, 8, "Held forward input did not climb the ladder.");
        KeyEvent(Key.W, false);
        await Ticks(8);
        Require(hero.Y > ladder.Bottom.Y + .25f && !hero.Blocking, "The founder must physically climb above the lower landing.");
        HeroSmoke.VerifyAttributeHud(host);
        HeroSmoke.VerifyShieldPresentation(host);
        Require(host.HeroStatusText.Contains("CLIMBING") && host.HeroStatusText.Contains("shield stowed"),
            "The edge HUD must retain ladder and shield restrictions.");
        await Capture(host, Variant("hero-climbing"));
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true });
        KeyEvent(Key.Ctrl, true); KeyEvent(Key.Ctrl, false);
        await Ticks(4);
        Require(hero.IsClimbing && !hero.Blocking && hero.RollSeconds == 0,
            "The ladder must stow the shield and disallow rolls without detaching the founder.");
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false });
        KeyEvent(Key.W, true);
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false });
        await Until(() => hero.AttackSeconds >= 0, .5, "A one-handed sword attack did not start while attached.");
        float swingHeight = hero.Y;
        await Ticks(8);
        Require(hero.IsClimbing && Math.Abs(hero.Y - swingHeight) < .02f,
            "The committed climbing sword swing must pause vertical motion.");
        HeroSmoke.VerifyShieldPresentation(host);
        KeyEvent(Key.W, false);
        await Capture(host, Variant("climbing-sword"));
        await Until(() => hero.AttackSeconds < 0, 3, "The climbing sword recovery did not complete.");
        long shotsBeforeLadder = hero.ShotSequence;
        KeyEvent(Key.Key2, true);
        await Until(() => hero.Weapon == HeroWeapon.Bow, 3, "Ladder bow selection did not commit.");
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
        await Ticks(12);
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false });
        await Ticks(3);
        Require(hero.ShotSequence == shotsBeforeLadder && hero.BowDrawSeconds == 0,
            "The two-handed bow must not draw or fire on a real ladder.");
        Require(host.HeroActionText.Contains("UNAVAILABLE") && !host.HeroManaVisible,
            "Ladder HUD must explain unavailable bow use without showing an unrelated mana bar.");
        KeyEvent(Key.Key3, true);
        await Until(() => hero.Weapon == HeroWeapon.FireBolt, 3, "Ladder spell selection did not commit.");
        host._Input(new InputEventMouseMotion { Relative = new(0, -400) });
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false });
        await Until(() => hero.ShotSequence > shotsBeforeLadder, 3, "One-handed fire bolt did not cast on the ladder.");
        float castHeight = hero.Y;
        KeyEvent(Key.W, true);
        await Ticks(6);
        Require(hero.IsClimbing && Math.Abs(hero.Y - castHeight) < .02f && !hero.Blocking,
            "A ladder cast must briefly pause climbing without enabling shield blocking.");
        KeyEvent(Key.W, false);
        await Capture(host, Variant("climbing-fire-bolt"));
        host._Input(new InputEventMouseMotion { Relative = new(0, 400) });
        KeyEvent(Key.Key1, true);
        await Until(() => hero.Weapon == HeroWeapon.SwordShield, 3, "Sword selection did not return after ladder casting.");
        KeyEvent(Key.P, true);
        await Drain();
        Require(session.QuickSave(), "The mid-climb frontend save must succeed: " + session.Message);
        var savedPosition = hero.Position;
        int cueCount = host.HeroCuePlayCount;
        Require(session.LoadFrom(session.SavePath), "The mid-climb frontend load must succeed: " + session.Message);
        game = session.Game; hero = game.Hero!;
        enemy = game.Settlement!.Enemies.Single(e => e.Id == enemy.Id);
        await Frames(host);
        Require(hero.IsClimbing && NVector3.Distance(hero.Position, savedPosition) < .01f && !session.HeroControlled,
            "Loading must retain the real ladder attachment while returning to command view.");
        Require(host.HeroCuePlayCount == cueCount, "Loading must not replay old combat feedback.");
        ladder = game.Settlement.HeroLadders(game).Single(link => link.WallId == hero.LadderWallId && link.Slot == hero.LadderSlot);
        Require(session.ToggleHeroControl(), "A loaded attached founder must be possessable.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, 30, "Loaded first-person ladder view did not prepare.");
        game.Paused = false;
        KeyEvent(Key.W, true);
        await Until(() => !hero.IsClimbing && hero.Y >= ladder.TopLanding.Y - .1f, 12,
            "The founder did not physically exit onto the upper landing.");
        KeyEvent(Key.W, false);
        await MoveTo(ladder.TopLanding - ladder.Outward * 2);
        await Capture(host, Variant("top-landing"));
        await Until(() => enemy.IsClimbing && enemy.Elevation > .35f, 25,
            "The pursuing orc did not physically ascend the same compatible ladder.");
        await Ticks(3);
        game.Paused = true;
        await Drain();
        session.LeaveHeroControl();
        session.SelectHero();
        session.CenterOn(new((int)enemy.X, (int)enemy.Y));
        await Frames(host);
        Require(host.Map.Perspective!.ClimbingOrcsDrawn > 0 && host.Map.Perspective.ClimbingBoneError < .001f,
            $"The actual orc must render a fixed-length climbing rig with its weapon stowed: " +
            $"climbers={host.Map.Perspective.ClimbingOrcsDrawn} bones={host.Map.Perspective.ClimbingBoneError} " +
            $"orcs={host.Map.Perspective.OrcsDrawn} reused={host.Map.Perspective.ActorRigsReusedLastFrame} " +
            $"source={enemy.IsClimbing}/{enemy.LadderWallId}/{enemy.LadderSlot}/{enemy.Elevation} " +
            $"presented={session.PresentedSiege?.Enemies.FirstOrDefault(e => e.Id == enemy.Id)?.IsClimbing}.");
        await Capture(host, Variant("orc-climbing"));
        for (int i = 0; i < 2; i++)
        {
            host.Map.RotateMap();
            await Frames(host);
            await Capture(host, Variant("orc-side-" + i));
        }
        Require(session.QuickSave() && session.LoadFrom(session.SavePath),
            "Elevated enemy pursuit must survive an actual frontend save/load.");
        game = session.Game; hero = game.Hero!;
        enemy = game.Settlement!.Enemies.Single(e => e.Id == enemy.Id);
        await Frames(host);
        Require(enemy.IsClimbing && enemy.Elevation > 0, "The loaded orc must retain its authoritative climb height.");
        game.Paused = false;
        await Until(() => !enemy.IsClimbing && enemy.Elevation > .5f, 15, "The orc did not finish its physical ascent.");
        Require(session.ToggleHeroControl(), "The founder must remain playable after the pursuer climbs.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, 30, "The upper combat view did not prepare.");
        game.Paused = false;
        await MoveTo(ladder.TopLanding - ladder.Outward * 2);
        await Until(() => enemy.OrcAttacking, 5, "The orc did not resume its approved combat from the supported upper platform.");
        game.Paused = true;
        await Drain();
        session.LeaveHeroControl();
        await Capture(host, capture);
        GD.Print($"TERMCITY_HERO_LADDER_ROUTE hero-y={hero.Y:0.000} enemy-y={enemy.WorldFeet(game.Map).Y:0.000} " +
            $"link={ladder.WallId}/{ladder.Slot} feedback={host.HeroCuePlayCount} renderer=canonical source=real-input");
        await RunTopDescentCourse(host, capture);
        await RunRoofCourse(host, capture);

        string? Variant(string suffix) => capture is null ? null :
            Path.Combine(Path.GetDirectoryName(capture)!, Path.GetFileNameWithoutExtension(capture) + "." + suffix + ".png");

        void KeyEvent(Key key, bool pressed) =>
            host._Input(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });

        async Task Until(Func<bool> condition, double seconds, string message)
        {
            var timeout = Stopwatch.StartNew();
            while (!condition())
            {
                Require(timeout.Elapsed.TotalSeconds < seconds,
                    $"{message} hero={hero.Position} ladder={hero.LadderWallId}/{hero.LadderSlot} " +
                    $"progress={hero.LadderProgress} landing={hero.LadderLandingDirection}/{hero.LadderLandingProgress} " +
                    $"attack={hero.AttackSeconds} stamina={hero.Stamina} ack={hero.AcknowledgedInput} " +
                    $"pending={session.PendingSimulationSeconds:0.000}s worker={session.LastBackgroundSimulationMilliseconds:0.00}ms " +
                    $"costs={session.LastSimulationTimings} enemy={enemy.WorldFeet(game.Map)} hp={enemy.Health} " +
                    $"present={game.Settlement!.Enemies.Any(e => e.Id == enemy.Id)} " +
                    $"route={game.Settlement.HeroEnemyTraversalDebug(game, enemy.Id)} " +
                    $"frontend={host.HeroDiagnosticStatus} status={session.Message}");
                if (session.SimulationCompleted && session.LastBackgroundSimulationMilliseconds > 25)
                    GD.Print($"HERO_LADDER_WORKER total={session.LastBackgroundSimulationMilliseconds:0.00}ms " +
                        $"pending={session.PendingSimulationSeconds:0.000}s phases={session.LastSimulationTimings}");
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }

        }

        async Task Ticks(int count)
        {
            long target = hero.Tick + count;
            await Until(() => hero.Tick >= target, 8, "Ladder simulation ticks stopped.");
        }

        async Task Drain()
        {
            var timeout = Stopwatch.StartNew();
            while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
            {
                Require(timeout.Elapsed.TotalSeconds < 30, "Pending ladder simulation did not drain.");
                session.UpdateResponsive(0);
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        async Task MoveTo(NVector3 point)
        {
            var timeout = Stopwatch.StartNew();
            while (NVector3.Distance(new(hero.X, point.Y, hero.Z), point) > .16f)
            {
                Require(timeout.Elapsed.TotalSeconds < 5, "The founder could not clear the ladder landing.");
                float yaw = MathF.Atan2(hero.X - point.X, hero.Z - point.Z);
                float change = MathF.IEEERemainder(host.Map.Perspective!.HeroLookYaw - yaw, MathF.Tau);
                host._Input(new InputEventMouseMotion { Relative = new(change / .0025f, 0) });
                KeyEvent(Key.W, true);
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            KeyEvent(Key.W, false);
            await Ticks(3);
        }
    }

    private static async Task RunTopDescentCourse(Main host, string? capture)
    {
        var session = host.Session;
        SaveGameStore.Save(HeroPlayground.CreateTopLadderCourse(), session.SavePath);
        Require(session.LoadFrom(session.SavePath), "The isolated top-entry course must load through the frontend.");
        await Frames(host);
        var game = session.Game;
        var hero = game.Hero!;
        var ladder = game.Settlement!.HeroLadders(game)
            .OrderBy(link => NVector3.Distance(link.TopLanding, hero.Position)).First();
        session.SelectHero();
        host.Map.SetZoom(0);
        await Frames(host);
        Require(session.ToggleHeroControl(), "The upper-platform founder must be possessable.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, 30, "The top-entry view did not prepare.");
        game.Paused = false;
        var start = hero.Position;
        float yaw = hero.Yaw;
        host._Input(new InputEventKey { Keycode = Key.W, PhysicalKeycode = Key.W, Pressed = true });
        await Until(() => hero.IsClimbing && hero.LadderProgress < .8f, 8,
            "Holding forward at the opening did not mount and begin descent.");
        Require(hero.LadderForwardDescent && hero.Y < start.Y - .3f,
            "The original held W must continue downward without reversing input.");
        Require(Math.Abs(MathF.IEEERemainder(hero.Yaw - yaw, MathF.Tau)) < .001f,
            "Top entry must not rotate the player's free-look yaw.");
        HeroSmoke.VerifyAttributeHud(host);
        Require(host.HeroStatusText.Contains("CLIMBING DOWN"), "The HUD must explain the entry-specific forward descent.");
        await Capture(host, capture is null ? null : Path.ChangeExtension(capture, ".top-forward-descent.png"));
        await Until(() => !hero.IsClimbing && hero.Grounded && hero.Y < ladder.Bottom.Y + .1f, 12,
            "The same held forward input did not complete the physical ladder descent.");
        host._Input(new InputEventKey { Keycode = Key.W, PhysicalKeycode = Key.W, Pressed = false });
        Require(!hero.LadderForwardDescent, "Leaving the ladder must clear the temporary input override.");
        game.Paused = true;
        session.LeaveHeroControl();
        GD.Print($"TERMCITY_HERO_TOP_DESCENT start={start} end={hero.Position} held-input=W camera-yaw=preserved");

        async Task Until(Func<bool> ready, double seconds, string message)
        {
            var timeout = Stopwatch.StartNew();
            while (!ready())
            {
                Require(timeout.Elapsed.TotalSeconds < seconds,
                    $"{message} position={hero.Position} ladder={hero.LadderWallId}/{hero.LadderSlot} " +
                    $"progress={hero.LadderProgress} landing={hero.LadderLandingProgress} blocked={hero.LadderExitBlocked} " +
                    $"forward-descent={hero.LadderForwardDescent} {host.HeroDiagnosticStatus}");
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
    }

    private static async Task RunRoofCourse(Main host, string? capture)
    {
        var session = host.Session;
        var course = HeroPlayground.CreateRoofCourse();
        SaveGameStore.Save(course, session.SavePath);
        Require(session.LoadFrom(session.SavePath), "The separate roof course must load through the frontend.");
        await Frames(host);
        var hero = session.Game.Hero!;
        session.SelectHero();
        host.Map.SetZoom(0);
        await Frames(host);
        Require(session.ToggleHeroControl(), "The roof-course founder must be possessable.");
        await Frames(host);
        var preparation = Stopwatch.StartNew();
        while (host.HeroPreparing)
        {
            Require(preparation.Elapsed.TotalSeconds < 30, "The roof-course first-person scene did not prepare.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        session.Game.Paused = false;
        KeyEvent(Key.W, true);
        for (int jump = 0; jump < 8 && hero.Y < 3.9f; jump++)
        {
            await Until(() => hero.Grounded, 3, "The founder must stand on a step before the next jump.");
            float takeoff = hero.Y;
            KeyEvent(Key.W, true);
            KeyEvent(Key.Space, true); KeyEvent(Key.Space, false);
            await Until(() => !hero.Grounded && hero.VelocityY > 0 && hero.Y > takeoff + .05f, 2,
                "A stair jump did not lift the actual founder.");
            await Until(() => hero.Grounded || hero.X >= 45, 3, "The stair jump did not approach a landing.");
            if (hero.X >= 45) KeyEvent(Key.W, false);
            await Until(() => hero.Grounded, 3, "The founder did not land on the next practice step.");
        }
        KeyEvent(Key.W, false);
        await Frames(host);
        Require(hero.Y >= 3.9f && hero.X >= 44,
            $"Real jumps must climb the course to its upper step: position={hero.Position} yaw={hero.Yaw} " +
            $"weapon={hero.Weapon} stamina={hero.Stamina} grounded={hero.Grounded} velocity={hero.VelocityY}.");
        var cottage = session.Game.Map.BuildingFootprints.Values.First(area =>
            session.Game.Map.BuildingAt(area.X, area.Y)?.Name == "Cottage");
        float roofYaw = MathF.Atan2(hero.X - cottage.X - cottage.Width / 2f, hero.Z - cottage.Y - cottage.Height / 2f);
        host._Input(new InputEventMouseMotion
        {
            Relative = new(MathF.IEEERemainder(host.Map.Perspective!.HeroLookYaw - roofYaw, MathF.Tau) / .0025f, 0),
        });
        await Frames(host);
        await Until(() => hero.Grounded && hero.Y >= 3.9f, 3,
            "The founder must stand on the upper step before the roof jump.");
        float roofTakeoff = hero.Y;
        KeyEvent(Key.W, true);
        KeyEvent(Key.Shift, true);
        KeyEvent(Key.Space, true); KeyEvent(Key.Space, false);
        await Until(() => !hero.Grounded && hero.VelocityY > 0 && hero.Y > roofTakeoff + .05f, 1,
            "The roof jump did not lift off from the upper step.");
        await Until(OnRoof, 4, "The founder did not jump from the steps onto the cottage roof.");
        KeyEvent(Key.W, false);
        KeyEvent(Key.Shift, false);
        Require(hero.Y > 1 && session.Game.Map.BuildingAt((int)hero.X, (int)hero.Z)?.Name == "Cottage",
            $"The landed founder must occupy the actual cottage roof, not a stand-in support plane: " +
            $"position={hero.Position} building={session.Game.Map.BuildingAt((int)hero.X, (int)hero.Z)?.Name} " +
            $"cottage={session.Game.Map.BuildingFootprints.Values.First(area => session.Game.Map.BuildingAt(area.X, area.Y)?.Name == "Cottage")}.");
        session.Game.Paused = true;
        var drain = Stopwatch.StartNew();
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            Require(drain.Elapsed.TotalSeconds < 30, "The roof landing did not drain before capture.");
            session.UpdateResponsive(0);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        session.LeaveHeroControl();
        session.SelectHero();
        await Frames(host);
        await Capture(host, capture is null ? null : Path.ChangeExtension(capture, ".roof-landing.png"));
        GD.Print($"TERMCITY_HERO_ROOF_TRAVERSAL position={hero.Position} input=real jumps=physical geometry=canonical");

        bool OnRoof()
        {
            if (!hero.Grounded || !cottage.Contains(new((int)hero.X, (int)hero.Z))) return false;
            var collision = host.Map.Perspective!.CaptureHeroCollision(session, hero.Position);
            return collision.TryGround(hero.Position + NVector3.UnitY * 30, 40, out var surface, out _) &&
                hero.Y >= surface.Y - .1f && hero.Y > 1;
        }

        void KeyEvent(Key key, bool pressed) =>
            host._Input(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });

        async Task Until(Func<bool> condition, double seconds, string message)
        {
            var timeout = Stopwatch.StartNew();
            while (!condition())
            {
                Require(timeout.Elapsed.TotalSeconds < seconds,
                    $"{message} position={hero.Position} grounded={hero.Grounded} velocity={hero.VelocityY} " +
                    $"frontend={host.HeroDiagnosticStatus}.");
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
    }
}
