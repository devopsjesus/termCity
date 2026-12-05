using System.Diagnostics;
using Godot;
using TermCity.Core.Simulation;
using static TermCity.GodotApp.SettlementSmoke;

namespace TermCity.GodotApp;

internal static class QuaterniusBowSmoke
{
    internal static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        var hero = game.Hero!;
        host.Map.SetPerspective(true);
        session.ClosePrompt();
        session.SelectHero();
        await Frames(host);
        var view = host.Map.Perspective!;
        Require(view.QuaterniusBowTrial && session.SavePath ==
            ProjectSettings.GlobalizePath("user://smoke/quaternius-bow-trial/quicksave.json"),
            "The imported bow diagnostic must be explicitly opted in and use an isolated save path.");
        Require(session.ToggleHeroControl(), "The bow trial founder must be possessable.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, "Bow trial preparation stalled.");
        game.Paused = false;
        KeyEvent(Key.Key2);
        await Until(() => hero.Weapon == HeroWeapon.Bow, "The trial must equip the bow through normal committed input.");
        var roots = Descendants(view).OfType<Node3D>().Where(node => node.Name == "QuaterniusHeroBow").ToArray();
        Require(roots.Length == 2 && view.QuaterniusBowMeshBuilds == 1,
            "First-person and world bows must share a single prepared artwork cache.");
        foreach (string name in new[] { "QuaterniusBowWood", "QuaterniusBowUpperString", "QuaterniusBowLowerString" })
        {
            var a = roots[0].GetNode<MeshInstance3D>(name);
            var b = roots[1].GetNode<MeshInstance3D>(name);
            Require(ReferenceEquals(a.Mesh, b.Mesh), "Both bow presentations must share cached geometry.");
            Require(a.MaterialOverride is null && Enumerable.Range(0, a.Mesh.GetSurfaceCount()).All(surface =>
                a.Mesh.SurfaceGetMaterial(surface) is StandardMaterial3D
                {
                    NoDepthTest: false, Transparency: BaseMaterial3D.TransparencyEnum.Disabled,
                }), "Imported bow surfaces must retain their original opaque depth-tested materials.");
        }
        VerifyPose();
        await Picture("rest");
        await CompareFraming("rest");
        Mouse(true);
        foreach (double draw in new[] { .25, .5, HeroRangedCombat.FullDrawSeconds })
        {
            await Until(() => hero.BowDrawSeconds >= draw, "Held input did not reach the requested draw pose.");
            VerifyPose();
            await Picture($"draw-{draw:0.00}");
        }
        await CompareFraming("full");
        float originalPitch = view.HeroLookPitch;
        try
        {
            foreach (float pitch in new[] { -1.45f, 0, 1.45f })
            {
                host._Input(new InputEventMouseMotion
                {
                    Relative = new(0, (view.HeroLookPitch - pitch) / .0025f),
                });
                await Until(() => Math.Abs(hero.Pitch - pitch) < .001f &&
                    hero.BowDrawSeconds == HeroRangedCombat.FullDrawSeconds,
                    "The extreme-pitch trial must retain an actual committed full draw.");
                await Frames(host);
                VerifyPose();
                await Picture(pitch < 0 ? "full-pitch-down" : pitch > 0 ? "full-pitch-up" : "full-pitch-neutral");
            }
        }
        finally
        {
            host._Input(new InputEventMouseMotion
            {
                Relative = new(0, (view.HeroLookPitch - originalPitch) / .0025f),
            });
            await Frames(host);
        }
        long sequence = hero.ShotSequence;
        Mouse(false);
        await Until(() => hero.ShotSequence > sequence, "Normal release did not launch the authoritative arrow.");
        Require(!hero.Blocking, "The imported bow must not add shield blocking.");
        game.Paused = true;
        session.LeaveHeroControl();
        session.SelectHero();
        await Frames(host);
        float azimuth = view.Azimuth;
        for (int turn = 0; turn < 4; turn++)
            foreach (double zoom in new[] { -1d, 0d, 1d })
            {
                session.SetZoom(zoom);
                host.Map.RefreshCells();
                view.Rotate(azimuth + turn * 90 - view.Azimuth);
                session.SelectHero();
                await Frames(host);
                var root = roots.Single(node => node.IsVisibleInTree());
                var tip = root.GlobalTransform * (PerspectiveCity.QuaterniusBowTransform * new Vector3(.98f, 2.652f, 0));
                var point = view.ScreenPoint(tip);
                Require(new Rect2(Vector2.Zero, host.Map.Size).HasPoint(point) && view.PickHero(session, point),
                    "The visible imported upper limb must remain part of founder picking at every rotation and zoom.");
                if (zoom == 0) await Picture($"world-{turn}");
            }
        var originalSize = host.GetWindow().Size;
        try
        {
            Require(session.ToggleHeroControl(), "The bow must remain available for narrow-window review.");
            host.GetWindow().Size = new(800, 800);
            await Frames(host);
            await Until(() => !host.HeroPreparing, "Narrow bow trial preparation stalled.");
            HeroSmoke.VerifyAttributeHud(host);
            await Picture("narrow");
        }
        finally
        {
            session.LeaveHeroControl();
            host.GetWindow().Size = originalSize;
        }
        Require(view.QuaterniusBowMeshBuilds == 1, "Draw, camera and loadout updates must not rebuild bow artwork.");
        Require(!view.QuaterniusBowRoomierView, "The comparison must restore the current framing, not promote the proposal.");
        GD.Print("TERMCITY_QUATERNIUS_BOW grips=source string=original-attachments arrow=forward " +
            "mesh-builds=1 draws=rest,quarter,half,full full-pitch=-1.45,0,1.45 rotations=4 zooms=3 save=isolated");

        async Task CompareFraming(string state)
        {
            bool hostProcessing = host.IsProcessing(), viewProcessing = view.IsProcessing();
            host.SetProcess(false);
            try
            {
                var timer = Stopwatch.StartNew();
                while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
                {
                    Require(timer.Elapsed.TotalSeconds < 30, "Bow framing comparison could not drain retained simulation.");
                    session.UpdateResponsive(0);
                    await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                view.SyncHero(session);
                await Frames(host);
                view.SetProcess(false);
                var camera = Descendants(view).OfType<Camera3D>().Single();
                var cameraPose = camera.GlobalTransform;
                var committed = (hero.Tick, hero.Position, hero.Yaw, hero.Pitch, hero.BowDrawSeconds, hero.ShotSequence,
                    game.MapVersion, game.AnalysisVersion);
                var enemies = EnemyPoses();
                var resources = ResourceIds();
                Require(hero.BowDrawSeconds == (state == "full" ? HeroRangedCombat.FullDrawSeconds : 0),
                    "Framing options must compare the same committed rest or full-draw state.");
                foreach (bool roomier in new[] { false, true })
                {
                    view.QuaterniusBowRoomierView = roomier;
                    view.SyncHero(session);
                    await Frames(host);
                    VerifyPose();
                    if (roomier)
                    {
                        var parent = roots.Single(node => node.IsVisibleInTree()).GetParent();
                        foreach (var hand in parent.GetChildren().OfType<MeshInstance3D>().Where(node =>
                            node.Name == "HeroArtHand" || node.Name == "HeroArtLeftHand"))
                        {
                            var bounds = hand.Mesh.GetAabb();
                            for (int corner = 0; corner < 8; corner++)
                            {
                                var local = bounds.Position + bounds.Size * new Vector3(
                                    (corner & 1) == 0 ? 0 : 1, (corner & 2) == 0 ? 0 : 1, (corner & 4) == 0 ? 0 : 1);
                                var point = view.ScreenPoint(hand.GlobalTransform * local);
                                Require(new Rect2(Vector2.Zero, host.Map.Size).HasPoint(point),
                                    "The roomier view must keep both complete hand bounds inside the native panel.");
                            }
                        }
                    }
                    await Picture($"framing-{(roomier ? "roomier" : "current")}-{state}");
                    Require(committed == (hero.Tick, hero.Position, hero.Yaw, hero.Pitch, hero.BowDrawSeconds, hero.ShotSequence,
                            game.MapVersion, game.AnalysisVersion) &&
                        camera.GlobalTransform == cameraPose && EnemyPoses().SequenceEqual(enemies),
                        "Framing captures must retain the exact same frozen world, camera and committed draw.");
                    Require(ResourceIds().SequenceEqual(resources),
                        "Framing changes must preserve every bow mesh and material resource identity.");
                }
                GD.Print($"TERMCITY_BOW_FRAMING state={state} world=frozen camera=identical " +
                    $"draw={hero.BowDrawSeconds:0.00} cache=identical roomier-hands=onscreen");
            }
            finally
            {
                view.QuaterniusBowRoomierView = false;
                view.SyncHero(session);
                view.SetProcess(viewProcessing);
                host.SetProcess(hostProcessing);
            }

            (int Id, double X, double Y, double Health, double Phase)[] EnemyPoses() =>
                game.Settlement!.Enemies.Select(enemy => (enemy.Id, enemy.X, enemy.Y, enemy.Health, enemy.OrcAttackSeconds)).ToArray();
            ulong[] ResourceIds() => roots.SelectMany(Descendants).OfType<MeshInstance3D>().SelectMany(part =>
                Enumerable.Range(0, part.Mesh.GetSurfaceCount()).Select(surface =>
                    (part.MaterialOverride ?? part.Mesh.SurfaceGetMaterial(surface) ??
                        throw new InvalidOperationException("A bow comparison surface has no material.")).GetInstanceId())
                    .Prepend(part.Mesh.GetInstanceId())).ToArray();
        }

        void VerifyPose()
        {
            var nock = PerspectiveCity.QuaterniusBowRestNock + Vector3.Back * (.4f * (float)hero.BowDrawSeconds);
            foreach (var root in roots)
            {
                var upper = root.GetNode<Node3D>("QuaterniusBowUpperString");
                var lower = root.GetNode<Node3D>("QuaterniusBowLowerString");
                Require((upper.Transform * new Vector3(0, .5f, 0)).DistanceTo(PerspectiveCity.QuaterniusBowUpperTip) < .00001f &&
                    (upper.Transform * new Vector3(0, -.5f, 0)).DistanceTo(nock) < .00001f &&
                    (lower.Transform * new Vector3(0, -.5f, 0)).DistanceTo(PerspectiveCity.QuaterniusBowLowerTip) < .00001f &&
                    (lower.Transform * new Vector3(0, .5f, 0)).DistanceTo(nock) < .00001f,
                    "Both original string halves must meet the moving nock while retaining their authored attachments.");
                var parent = root.GetParent();
                var left = parent.GetChildren().OfType<Node3D>().Single(node => node.Name == "HeroArtLeftHand");
                var right = parent.GetChildren().OfType<Node3D>().Single(node => node.Name == "HeroArtHand");
                Require(left.GlobalPosition.DistanceTo(root.GlobalPosition) < .0001f &&
                    right.GlobalPosition.DistanceTo(root.GlobalTransform * nock) < .0001f,
                    "Both hands must follow the imported grip and committed draw nock.");
                var arrow = root.GetChildren().OfType<MeshInstance3D>().Single(node => node.Name == "HeroArtArrow");
                var bounds = arrow.Mesh.GetAabb();
                Require((arrow.Transform * new Vector3(0, 0, bounds.End.Z)).DistanceTo(nock) < .0001f &&
                    (arrow.Transform * new Vector3(0, 0, bounds.Position.Z)).Z < 0,
                    "The held arrow must end at the string and retain a point ahead of the grip even at full draw.");
            }
            Require(view.HeroRangedBoneError < .001f && view.QuaterniusBowMeshBuilds == 1,
                "Draw updates must preserve arm lengths and cached artwork.");
        }

        void KeyEvent(Key key) =>
            host._Input(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        void Mouse(bool pressed) =>
            host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed });
        async Task Until(Func<bool> condition, string message)
        {
            var timer = Stopwatch.StartNew();
            while (!condition())
            {
                Require(timer.Elapsed.TotalSeconds < 30, message);
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        Task Picture(string suffix) => Capture(host, capture is null ? null :
            Path.Combine(Path.GetDirectoryName(capture)!, Path.GetFileNameWithoutExtension(capture) + "." + suffix + ".png"));
    }
}
