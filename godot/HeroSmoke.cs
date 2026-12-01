using System.Diagnostics;
using Godot;
using TermCity.Core.Persistence;
using TermCity.Core.Simulation;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using static TermCity.GodotApp.SettlementSmoke;

namespace TermCity.GodotApp;

internal static class HeroSmoke
{
    internal static void NotifyDoorGeometry(CityGame game) =>
        typeof(CityGame).GetMethod("Notify",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(game, [false, true, true]);

    internal static void RestoreDoorState(TermCity.Core.World.GameMap map, int owner, int state)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        if (typeof(TermCity.Core.World.GameMap).GetField("DoorStates", flags)!.GetValue(map) is not Dictionary<int, int> states)
            throw new InvalidOperationException("The diagnostic doorway state is unavailable.");
        if (state == 0) states.Remove(owner);
        else states[owner] = state;
        typeof(TermCity.Core.World.GameMap).GetMethod("InvalidateTravel", flags)!.Invoke(map, null);
    }

    internal static void VerifyShieldPresentation(Main host)
    {
        var view = host.Map.Perspective!;
        var camera = Descendants(view).OfType<Camera3D>().Single();
        var shield = Descendants(view).OfType<Node3D>().Single(node => node.Name == "HeroViewShield");
        var sword = Descendants(view).OfType<Node3D>().Single(node => node.Name == "HeroViewSword");
        var hero = host.Session.Game.Hero!;
        bool expected = host.Session.HeroControlled && !hero.Incapacitated && !hero.IsClimbing &&
            (hero.Weapon == HeroWeapon.SwordShield || hero.AttackSeconds >= 0);
        Require(shield.IsVisibleInTree() == expected, "The shield view must only appear with non-climbing sword/shield.");
        if (expected)
        {
            var cameraRelative = camera.GlobalTransform.AffineInverse() * shield.GlobalTransform;
            Require(cameraRelative.Basis.X.DistanceTo(Vector3.Right) < .0001f &&
                shield.GlobalBasis.Y.DistanceTo(Vector3.Up) < .0001f,
                $"Horizontal camera reversals must not rotate the shield relative to the camera: {cameraRelative.Basis}.");
            var forward = -camera.GlobalBasis.Z;
            forward.Y = 0;
            forward = forward.Normalized();
            var offset = hero.Blocking ? camera.GlobalBasis.X * .12f + Vector3.Up * .1f + forward * .06f : Vector3.Zero;
            Require(shield.GlobalPosition.DistanceTo(camera.GlobalPosition + offset) < .0001f,
                "The lowered/raised shield offset must remain camera-yaw-relative at the current eye position.");
        }
        else
            Require(shield.Transform.Basis.IsEqualApprox(Basis.Identity),
                "Hidden ladder/ranged/command transitions must reset the temporary shield basis.");
        if (expected)
        {
            float swing = hero.AttackSeconds < 0 ? -.45f : HeroCombatGeometry.SwingAngle(hero.AttackSeconds);
            var cameraRelative = camera.GlobalTransform.AffineInverse() * sword.GlobalTransform;
            var expectedBasis = new Basis(Vector3.Right, -view.HeroLookPitch) * new Basis(Vector3.Up, swing);
            Require(cameraRelative.Basis.IsEqualApprox(expectedBasis) &&
                sword.GlobalBasis.Y.DistanceTo(Vector3.Up) < .0001f,
                "The first-person sword must follow immediate yaw without inheriting camera pitch or roll.");
            var viewFeet = camera.GlobalPosition - Vector3.Up * HeroState.Height * .9f;
            Require(sword.GlobalPosition.DistanceTo(viewFeet + Vector3.Up * HeroCombatGeometry.BladeHeight) < .0001f,
                "The held sword must follow the rendered walking pose; committed endpoints remain authoritative.");
            var upper = Descendants(view).OfType<Node3D>().Single(node => node.Name == "HeroViewRightUpper");
            var forearm = Descendants(view).OfType<Node3D>().Single(node => node.Name == "HeroViewRightForearm");
            var hand = sword.GetChildren().OfType<Node3D>().Single(node => node.Name == "HeroArtHand");
            var shoulder = camera.GlobalPosition + new Basis(Vector3.Up, view.HeroLookYaw) *
                new Vector3(.22f, 1.02f - HeroState.Height * .9f, 0);
            Require(upper.IsVisibleInTree() && forearm.IsVisibleInTree() &&
                (upper.GlobalTransform * new Vector3(0, -.5f, 0)).DistanceTo(shoulder) < .0001f &&
                (upper.GlobalTransform * new Vector3(0, .5f, 0)).DistanceTo(
                    forearm.GlobalTransform * new Vector3(0, -.5f, 0)) < .0001f &&
                (forearm.GlobalTransform * new Vector3(0, .5f, 0)).DistanceTo(hand.GlobalPosition) < .0001f,
                "The visible sword arm must keep its camera-yaw-relative shoulder and connected elbow/grip during look reversals.");
        }
        else
            Require(sword.Transform.Basis.IsEqualApprox(new Basis(Vector3.Up,
                hero.AttackSeconds < 0 ? -.45f : HeroCombatGeometry.SwingAngle(hero.AttackSeconds))),
                "Ladder/ranged/command transitions must reset the temporary sword look correction.");
        if (hero.AttackSeconds >= 0)
        {
            var worldSword = Descendants(view).OfType<Node3D>().Single(node => node.Name == "HeroWorldSword");
            var authoritativeBase = HeroCombatGeometry.SwordBase(hero);
            var authoritativeTip = HeroCombatGeometry.SwordTip(hero);
            var basePoint = new Vector3(authoritativeBase.X, authoritativeBase.Y, authoritativeBase.Z);
            var tipPoint = new Vector3(authoritativeTip.X, authoritativeTip.Y, authoritativeTip.Z);
            Require((worldSword.GlobalTransform * new Vector3(0, 0, -HeroCombatGeometry.BladeInnerRadius))
                    .DistanceTo(basePoint) < .0001f &&
                (worldSword.GlobalTransform * new Vector3(0, 0, -HeroState.SwordReach)).DistanceTo(tipPoint) < .0001f,
                "The committed world sword must retain exact authoritative sweep endpoints independently of immediate first-person yaw.");
            if (hero.IsClimbing)
                Require((sword.GlobalTransform * new Vector3(0, 0, -HeroCombatGeometry.BladeInnerRadius))
                        .DistanceTo(basePoint) < .0001f &&
                    (sword.GlobalTransform * new Vector3(0, 0, -HeroState.SwordReach)).DistanceTo(tipPoint) < .0001f,
                    "Climbing first-person sword rendering must preserve exact authoritative sweep endpoints.");
        }
    }

    internal static void VerifyHeroArtwork(Main host)
    {
        var view = host.Map.Perspective!;
        var parts = Descendants(view).OfType<MeshInstance3D>()
            .Where(mesh => mesh.Name.ToString().StartsWith("HeroArt", StringComparison.Ordinal)).ToArray();
        Require(parts.Length > 0 && parts.All(part => part.Mesh is ArrayMesh mesh && mesh.GetSurfaceCount() == 1 &&
            part.MaterialOverride is StandardMaterial3D { VertexColorUseAsAlbedo: true,
                Transparency: BaseMaterial3D.TransparencyEnum.Disabled, NoDepthTest: false,
                CullMode: BaseMaterial3D.CullModeEnum.Back }),
            "Detailed hero pieces must stay merged, opaque, depth-tested and back-face-culled, not create a node per detail.");
        foreach (var part in parts.DistinctBy(part => part.Mesh.GetInstanceId()))
        {
            using var arrays = part.Mesh.SurfaceGetArrays(0);
            var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            for (int i = 0; i < vertices.Length; i += 3)
            {
                var winding = (vertices[i + 1] - vertices[i]).Cross(vertices[i + 2] - vertices[i]).Normalized();
                Require(winding.Dot(normals[i]) < -.999f &&
                    winding.Dot(normals[i + 1]) < -.999f && winding.Dot(normals[i + 2]) < -.999f,
                    $"{part.Name}: outward lighting normals must agree with Godot's clockwise front faces, including shield layers and weapon tips.");
            }
        }
        var tunic = parts.Single(part => part.Name == "HeroArtTunic");
        using (var arrays = tunic.Mesh.SurfaceGetArrays(0))
        {
            var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            Require(colors.Distinct().Count() >= 5 && colors.Count(color => color.G > color.R && color.G > color.B) > 0,
                "The founder must use green cloth with distinct broad leather/metal detail colors.");
        }
        var swords = parts.Where(part => part.Name == "HeroArtSword").ToArray();
        Require(swords.Length == 2 && ReferenceEquals(swords[0].Mesh, swords[1].Mesh) &&
            Math.Abs(swords[0].Mesh.GetAabb().Position.Z + HeroState.SwordReach) < .0001f,
            "World/first-person swords must share cached artwork and retain the authoritative blade tip.");
        var hands = parts.Where(part => part.Name == "HeroArtHand").ToArray();
        Require(hands.All(hand => ReferenceEquals(hand.Mesh, hands[0].Mesh)),
            "First-person and world hand details must reuse cached rig meshes.");
        foreach (var part in parts.Where(part => part.Name == "HeroArtBolt"))
            Require(part.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off &&
                part.MaterialOverride is StandardMaterial3D { ShadingMode: BaseMaterial3D.ShadingModeEnum.Unshaded } &&
                part.Mesh.GetAabb().End.Z > .4f,
                "Fire bolts must have a short merged coarse trail without extra light/shadow passes.");
    }

    internal static void VerifyAttributeHud(Main host)
    {
        HeroChartSmoke.Verify(host);
        var groups = new[] { "FounderHud", "FounderMana", "FounderEquipment", "FounderStatus", "FounderCommand" }
            .Select(name => host.Map.GetNode<TerminalFrame>(name)).Where(frame => frame.IsVisibleInTree()).ToArray();
        if (host.Session.Game.Hero is not { } hero)
        {
            Require(groups.Length == 0, "A hero-free settlement must not display founder HUD remnants.");
            return;
        }
        foreach (var frame in groups)
        {
            var rect = frame.GetRect();
            Require(rect.Position.X >= 0 && rect.Position.Y >= 0 &&
                rect.End.X <= host.Map.Size.X + 1 && rect.End.Y <= host.Map.Size.Y + 1,
                $"Every hero HUD group must fit inside the map: {frame.Name}={rect} map={host.Map.Size}.");
            foreach (var other in groups)
                if (frame != other)
                    Require(!rect.Intersects(other.GetRect()),
                        $"Hero HUD groups must not overlap: {frame.Name}={rect} {other.Name}={other.GetRect()}.");
            CheckContents(frame);
        }
        bool controlled = host.Session.HeroControlled;
        Require(host.HeroCompactVisible == !controlled, "RTS must show only a compact founder summary.");
        Require(host.HeroManaVisible == (controlled && hero.Weapon == HeroWeapon.FireBolt),
            "Mana must appear only for possessed fire-bolt loadouts.");
        Require(host.HeroHealthBar.Value == hero.Health && host.HeroHealthBar.MaxValue == HeroState.MaximumHealth &&
            host.HeroStaminaBar.Value == hero.Stamina && host.HeroStaminaBar.MaxValue == HeroState.MaximumStamina &&
            host.HeroManaBar.Value == hero.Mana && host.HeroManaBar.MaxValue == HeroRangedCombat.MaximumMana,
            "Resource bars must display exact committed values and their gameplay maxima.");
        if (controlled && hero.Weapon == HeroWeapon.Bow && hero.BowDrawSeconds < HeroRangedCombat.MinimumDrawSeconds)
            Require(!host.HeroActionText.Contains("RELEASE LEFT TO FIRE"),
                "The bow HUD must not advertise firing before the minimum committed draw.");

        static void CheckContents(Control parent)
        {
            Require(parent.MouseFilter == Control.MouseFilterEnum.Ignore &&
                parent.FocusMode == Control.FocusModeEnum.None, "HUD controls must not consume input or keyboard focus.");
            foreach (var child in parent.GetChildren().OfType<Control>().Where(child => child.IsVisibleInTree()))
            {
                var rect = child.GetRect();
                Require(rect.Position.X >= -.1f && rect.Position.Y >= -.1f &&
                    rect.End.X <= parent.Size.X + 1 && rect.End.Y <= parent.Size.Y + 1,
                    $"Hero HUD content must not clip: {child.Name}={rect} parent={parent.Size}.");
                if (child is Label label)
                    Require(label.GetVisibleLineCount() == label.GetLineCount(),
                        $"Hero HUD text must remain readable: {label.Name}.");
                CheckContents(child);
            }
        }
    }

    public static async Task RunLoadedRecovery(Main host)
    {
        var session = host.Session;
        var game = session.Game;
        var hero = game.Hero ?? throw new InvalidOperationException("Recovery smoke needs an existing hero.");
        game.Paused = true;
        session.ClosePrompt();
        host.Map.SetPerspective(true);
        session.SelectHero();
        await Frames(host);
        var view = host.Map.Perspective!;
        var original = hero.Position;
        var collision = view.CaptureHeroCollision(session, original);
        Require(collision.Ready && !collision.Contains(original, HeroState.Radius, HeroState.Height),
            "The loaded regression checkpoint must reproduce an embedded hero in ready collision.");
        double health = hero.Health;
        Require(session.ToggleHeroControl(), "The saved hero must be possessable.");
        await Frames(host);
        var timer = Stopwatch.StartNew();
        while (host.HeroPreparing)
        {
            Require(timer.Elapsed.TotalSeconds < 30, "Loaded hero preparation stalled.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        long tick = hero.Tick;
        game.Paused = false;
        timer.Restart();
        while (hero.Tick < tick + 6)
        {
            Require(timer.Elapsed.TotalSeconds < 10, "Loaded hero recovery did not advance.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        Require(!hero.GeometryBlocked &&
            view.CaptureHeroCollision(session, hero.Position).Contains(hero.Position, HeroState.Radius, HeroState.Height),
            "The actual saved hero must recover a clear standing volume.");
        Require(hero.Health == health, "Stale falling velocity must not damage the recovered hero.");
        var clear = hero.Position;
        host._Input(new InputEventKey { Keycode = Key.W, PhysicalKeycode = Key.W, Pressed = true });
        tick = hero.Tick;
        timer.Restart();
        while (hero.Tick < tick + 12)
        {
            Require(timer.Elapsed.TotalSeconds < 10, "Recovered movement did not advance.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        host._Input(new InputEventKey { Keycode = Key.W, PhysicalKeycode = Key.W, Pressed = false });
        game.Paused = true;
        session.LeaveHeroControl();
        Require(System.Numerics.Vector3.Distance(clear, hero.Position) > .02f,
            "Actual WASD input must move the recovered hero.");
        GD.Print($"TERMCITY_HERO_RECOVERY original={original} clear={clear} moved={hero.Position} health={hero.Health}");
    }

    public static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        game.ProfileUpdates = true;
        var hero = game.Hero ?? throw new InvalidOperationException("Hero smoke needs the playground founder.");
        host.Map.SetPerspective(true);
        session.ClosePrompt();
        session.SetZoom(0);
        session.SelectHero();
        await Frames(host);
        var view = host.Map.Perspective!;
        await Ready();
        VerifyHeroArtwork(host);
        double artZoom = session.ZoomLevel;
        session.SetZoom(1);
        await Frames(host);
        for (int angle = 0; angle < 4; angle++)
        {
            session.SelectHero();
            await Frames(host);
            await Ready();
            var headPoint = view.ScreenPoint(new(hero.X, hero.Y + HeroState.Height * .85f, hero.Z));
            Require(new Rect2(Vector2.Zero, host.Map.Size).HasPoint(headPoint) && view.PickHero(session, headPoint),
                "The detailed founder's visible head/body must remain clickable at every rotation.");
            await CaptureScene(Variant("hero-art-" + angle));
            host.Map.RotateMap();
        }
        session.SetZoom(artZoom);
        await Frames(host);
        session.SelectHero();
        await Frames(host);
        await Ready();
        var camera = Descendants(view).OfType<Camera3D>().Single();
        var clouds = Descendants(view).OfType<MeshInstance3D>().Single(node => node.Name == "HeroClouds");
        var cityEnvironment = Descendants(view).OfType<WorldEnvironment>().Single().Environment;
        Require(camera.Environment is null && !clouds.Visible &&
            cityEnvironment.BackgroundMode == Godot.Environment.BGMode.Color,
            "Command view must retain its solid-color environment.");
        var collisionBeforePaths = view.CaptureHeroCollision(session, hero.Position);
        var nextChunk = hero.Position with
        {
            X = (MathF.Floor(hero.X / TerrainSprite.ChunkCells) + 1) * TerrainSprite.ChunkCells + .01f,
        };
        Require(ReferenceEquals(collisionBeforePaths, view.CaptureHeroCollision(session, nextChunk)),
            "Crossing an inner chunk boundary must reuse the prepared collision neighborhood.");
        int pathX = (int)hero.X, pathZ = (int)hero.Z;
        int oldWear = game.Map.PathWearAt(pathX, pathZ);
        game.Map.SetPathWear(pathX, pathZ, oldWear == 0 ? 3 : 0);
        Require(ReferenceEquals(collisionBeforePaths, view.CaptureHeroCollision(session, hero.Position)),
            "Footpath wear must not recapture unchanged physical hero geometry.");
        game.Map.SetPathWear(pathX, pathZ, oldWear);
        session.ClearSelection();
        var founderPoint = view.ScreenPoint(new(hero.X, hero.Y + HeroState.Height * .65f, hero.Z));
        host._Input(new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Left, Pressed = true, Position = host.Map.GlobalPosition + founderPoint,
        });
        Require(session.HeroSelected, "Clicking the actual visible founder body must select that founder.");
        await CaptureScene(Variant("command"));
        int geometry = view.GeometryBuilds;
        var previousSpeed = game.Speed = GameSpeed.Medium;
        var previousCamera = (session.CameraX, session.CameraY, session.ZoomLevel, view.Azimuth, view.Elevation);
        host._Input(new InputEventKey { Keycode = Key.F4, PhysicalKeycode = Key.F4, Pressed = true });
        await Frames(host);
        Require(session.HeroControlled && game.Speed == GameSpeed.Slow, "Possession must force existing Slow/1x.");
        await Entered();
        await Ready();
        await VerifyEnemyHealthBars();
        await VerifyDoorInteraction();
        var selectionProbe = game.Map.BuildingFootprints.Values.First();
        var selectionCell = new Pos(selectionProbe.X, selectionProbe.Y);
        int selectionCityBuilds = view.GeometryBuilds, selectionSiegeBuilds = view.SiegeGeometryBuilds;
        var selectionCursor = session.Cursor;
        bool selectionHasCursor = session.HasCursor;
        try
        {
            session.BeginDrag(selectionCell);
            session.EndSelection();
            view.Sync(session, host.Map.Size);
            Require(session.Selection is not null && view.HighlightedStructure is null &&
                view.HighlightedBoxCount == 0 && view.HighlightedRoofTriangleCount == 0 &&
                view.IndicatorObjectCount == 0 && view.SelectionVisualFootprint is null && !view.WeaponRangeVisible,
                "Hero view must suppress command selection tints, outlines and range guides even when a command selection remains in the session.");
            Require(view.GeometryBuilds == selectionCityBuilds && view.SiegeGeometryBuilds == selectionSiegeBuilds,
                "Suppressing command selection in hero view must not rebuild city or fortification geometry.");
        }
        finally
        {
            // Viewport resizing follows visible cursors; restore the fixture, not the camera.
            session.PlaceCursor(selectionCursor);
            session.ClearSelection();
            session.GetType().GetProperty(nameof(session.HasCursor))!.SetValue(session, selectionHasCursor);
            view.Sync(session, host.Map.Size);
        }
        Require(previousCamera == (session.CameraX, session.CameraY, session.ZoomLevel, view.Azimuth, view.Elevation),
            "The command-selection smoke fixture must not navigate the saved RTS camera.");
        await HeroChartSmoke.Run(host, capture);
        await VerifySky();
        await VerifyShieldLook(frozen: true);

        async Task VerifyEnemyHealthBars()
        {
            bool paused = game.Paused;
            float yaw = view.HeroLookYaw, pitch = view.HeroLookPitch;
            try
            {
                var enemy = game.Settlement!.Enemies.First(enemy => enemy.Health > 0);
                float targetYaw = MathF.Atan2((float)(hero.X - enemy.X), (float)(hero.Z - enemy.Y));
                Look(targetYaw, 0);
                await Frames(host);
                Require(host.Map.HeroEnemyHealthBarsDrawn > 0,
                    "A visible living enemy must have a health bar in first person, including at full health.");
                Require(!host.HeroStatusText.Contains("PAUSED", StringComparison.Ordinal),
                    "Pausing must remain in the header, not repeat inside the map.");
                await CaptureScene(Variant("enemy-health"));
                Look(targetYaw + Mathf.Pi, 0);
                await Frames(host);
                Require(host.Map.HeroEnemyHealthBarsDrawn == 0,
                    "Enemies behind the hero must not project health bars onto the screen.");
            }
            finally
            {
                Look(yaw, pitch);
                await Frames(host);
                game.Paused = paused;
            }

            void Look(float targetYaw, float targetPitch)
            {
                game.Paused = false;
                host._Input(new InputEventMouseMotion
                {
                    Relative = new((view.HeroLookYaw - targetYaw) / .0025f,
                        (view.HeroLookPitch - targetPitch) / .0025f),
                });
                game.Paused = true;
            }
        }

        async Task VerifyDoorInteraction()
        {
            bool paused = game.Paused;
            game.Paused = true;
            session.InteractHeroEntrance(view.HeroLookYaw, view.HeroLookPitch);
            var retainedPosition = hero.Position;
            bool retainedGrounded = hero.Grounded;
            float retainedVelocity = hero.VelocityY, retainedYaw = hero.Yaw;
            float originalYaw = view.HeroLookYaw, originalPitch = view.HeroLookPitch;
            var window = host.GetWindow();
            bool headless = DisplayServer.GetName() == "headless";
            var originalSize = headless ? window.ContentScaleSize : window.Size;
            var hall = game.Map.BuildingFootprints.Values.Single(area =>
                game.Map.BuildingAt(area.X, area.Y)!.Name == "Motte and Bailey");
            int owner = game.Map.Index(hall.X, hall.Y), originalDoors = game.Map.DoorState(owner);
            var door = EntranceInteractionLayout.Building(game.Map, hall, game.Map.BuildingAt(hall.X, hall.Y)!)[0];
            try
            {
                SetPosition(door.Threshold + new System.Numerics.Vector3(door.Outward.X, 0, door.Outward.Y) * 1.3f);
                Set(nameof(HeroState.Grounded), true);
                Set(nameof(HeroState.VelocityY), 0f);
                session.SetHeroCollision(view.CaptureHeroCollision(session, hero.Position));
                float yaw = MathF.Atan2(door.Outward.X, door.Outward.Y);
                game.Paused = false;
                host._Input(new InputEventMouseMotion
                {
                    Relative = new((view.HeroLookYaw - yaw) / .0025f, view.HeroLookPitch / .0025f),
                });
                host.UpdateHeroInteractionHud();
                Require(host.HeroInteractionFrame.Visible && host.HeroInteractionText == "[E] Close door" &&
                    host.HeroInteractionFrame.GetThemeStylebox("panel").ContentMarginLeft == TerminalFrame.Inset,
                    "A reachable actual hall door must display the shared terminal-framed contextual E prompt.");
                var originalPacket = view.CaptureHeroCollision(session, hero.Position);
                host._Input(new InputEventKey { Keycode = Key.E, PhysicalKeycode = Key.E, Pressed = true });
                Require(!game.Map.DoorOpen(owner, 0, true), $"Actual E input must close the aimed hall door: " +
                    $"message={session.Message} state={host.HeroDiagnosticStatus} feet={hero.Position} target={door.Threshold}.");
                var closed = view.CaptureHeroCollision(session, hero.Position);
                Require(originalPacket.Contains(door.Threshold, HeroState.Radius, HeroState.Height) &&
                    !closed.Contains(door.Threshold, HeroState.Radius, HeroState.Height),
                    "The E action must update real collision without modifying an old published packet.");
                host._Input(new InputEventKey { Keycode = Key.E, PhysicalKeycode = Key.E, Pressed = true });
                Require(game.Map.DoorOpen(owner, 0, true), "A second E input must reopen that same physical door.");
                await Frames(host);
                if (capture is not null) await Capture(host, Variant("interaction"));
                if (headless) window.ContentScaleSize = new(640, Main.MinimumWindowHeight);
                else window.Size = new(640, 480);
                await Frames(host);
                await FocusWindow(host);
                host.UpdateHeroInteractionHud();
                var promptBounds = host.HeroInteractionFrame.GetGlobalRect();
                var mapBounds = host.Map.GetGlobalRect();
                Require(host.HeroInteractionFrame.Visible &&
                    promptBounds.Position.X >= mapBounds.Position.X && promptBounds.End.X <= mapBounds.End.X &&
                    promptBounds.Position.Y >= mapBounds.Position.Y && promptBounds.End.Y <= mapBounds.End.Y &&
                    !host.HeroInteractionFrame.JoinLeft && !host.HeroInteractionFrame.JoinRight,
                    "The compact contextual prompt must keep its closed terminal frame inside a narrow map panel.");
                if (capture is not null) await Capture(host, Variant("interaction-narrow"));
                GD.Print("TERMCITY_HERO_INTERACTION input=E hall=close/open frame=TerminalFrame collision=authoritative");
            }
            finally
            {
                game.Paused = true;
                session.InteractHeroEntrance(view.HeroLookYaw, view.HeroLookPitch);
                SetPosition(retainedPosition);
                Set(nameof(HeroState.Grounded), retainedGrounded);
                Set(nameof(HeroState.VelocityY), retainedVelocity);
                Set(nameof(HeroState.Yaw), retainedYaw);
                RestoreDoorState(game.Map, owner, originalDoors);
                NotifyDoorGeometry(game);
                session.SetHeroCollision(view.CaptureHeroCollision(session, hero.Position));
                game.Paused = false;
                host._Input(new InputEventMouseMotion
                {
                    Relative = new((view.HeroLookYaw - originalYaw) / .0025f,
                        (view.HeroLookPitch - originalPitch) / .0025f),
                });
                game.Paused = paused;
                if (headless) window.ContentScaleSize = originalSize;
                else window.Size = originalSize;
                await Frames(host);
                await FocusWindow(host);
            }

            void Set(string property, object value) => typeof(HeroState).GetProperty(property)!.SetValue(hero, value);
            void SetPosition(System.Numerics.Vector3 position)
            {
                Set(nameof(HeroState.X), position.X);
                Set(nameof(HeroState.Y), position.Y);
                Set(nameof(HeroState.Z), position.Z);
            }
        }
        game.Paused = false;
        await Ticks(10);
        var start = hero.Position;
        KeyEvent(Key.W, true); KeyEvent(Key.Shift, true);
        await Ticks(24);
        KeyEvent(Key.W, false); KeyEvent(Key.Shift, false);
        Require(System.Numerics.Vector3.Distance(start, hero.Position) > .3f, "Sprint input must move the authoritative founder.");
        VerifyShieldPresentation(host);
        Require(clouds.MaterialOverride is ShaderMaterial movingClouds &&
            movingClouds.GetShaderParameter("camera_position").AsVector3() == camera.Position,
            "Real hero translation must reach the cloud parallax shader.");
        var jumpingTarget = game.Settlement!.Enemies.First(e => e.Kind == SiegeEnemyKind.Orc);
        var awareness = Stopwatch.StartNew();
        while (!jumpingTarget.PursuingHero && awareness.Elapsed.TotalSeconds < 1)
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(jumpingTarget.PursuingHero, "The nearby orc must acquire the founder before the jump.");
        KeyEvent(Key.Space, true); KeyEvent(Key.Space, false);
        float baseHeight = hero.Y;
        var jumpWait = Stopwatch.StartNew();
        while ((hero.Grounded || hero.Y <= baseHeight + .1f) && jumpWait.Elapsed.TotalMilliseconds < 500)
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(hero.Y > baseHeight + .1f && !hero.Grounded,
            $"Jump must lift the real body: position={hero.Position} grounded={hero.Grounded} climb={hero.IsClimbing} " +
            $"stamina={hero.Stamina} pending={session.PendingSimulationSeconds:0.000}s ack={hero.AcknowledgedInput}.");
        var apex = Stopwatch.StartNew();
        while (hero.Y < baseHeight + .85f && apex.Elapsed.TotalSeconds < 1)
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(!hero.Grounded && jumpingTarget.PursuingHero,
            "The orc must retain awareness above the retired three-foot jump targeting cutoff.");
        await Ticks(70);
        Require(hero.Grounded, "Jump must land on authoritative geometry.");
        KeyEvent(Key.S, true);
        KeyEvent(Key.Ctrl, true); KeyEvent(Key.Ctrl, false);
        await Ticks(8);
        Require(hero.RollSeconds > 0, "Roll must enter its committed movement phase.");
        await Ticks(30);
        KeyEvent(Key.S, false);
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true });
        var shieldWait = Stopwatch.StartNew();
        while (!hero.Blocking && shieldWait.Elapsed.TotalMilliseconds < 250)
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(hero.Blocking, $"Held shield input must reach authoritative combat: " +
            $"control={session.HeroControlled}/{hero.DirectControl} health={hero.Health} stamina={hero.Stamina} " +
            $"roll={hero.RollSeconds} attack={hero.AttackSeconds} tick={hero.Tick}.");
        await VerifyShieldLook(frozen: false);
        await CaptureScene(Variant("shield"));
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false });
        int tickBeforePause = (int)hero.Tick;
        KeyEvent(Key.P, true);
        await Frames(host);
        var pauseDrain = Stopwatch.StartNew();
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            Require(pauseDrain.Elapsed.TotalSeconds < 30,
                $"Paused hero updates did not drain: backlog={session.PendingSimulationSeconds:0.000}s.");
            session.UpdateResponsive(0);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        long pausedTick = hero.Tick;
        await Frames(host);
        Require(hero.Tick == pausedTick, "Pause must freeze hero ticks after retained work drains.");
        KeyEvent(Key.P, true);
        await Ticks(3);
        Require(!hero.Blocking, "Pause must clear held shield input.");
        VerifyShieldPresentation(host);
        await CaptureScene(Variant("first-person"));
        if (capture is not null)
        {
            float oldPitch = view.HeroLookPitch;
            host._Input(new InputEventMouseMotion { Relative = new(0, (oldPitch + .45f) / .0025f) });
            await Frames(host);
            await CaptureScene(Variant("equipment-detail"));
            host._Input(new InputEventMouseMotion { Relative = new(0, (view.HeroLookPitch - oldPitch) / .0025f) });
            await Frames(host);
        }
        var enemy = game.Settlement!.Enemies.FirstOrDefault(e => e.Kind == SiegeEnemyKind.Orc && e.Health > 0);
        Require(enemy is not null, "The staged enemy must remain available for the native sword encounter.");
        var approach = Stopwatch.StartNew();
        while (Math.Sqrt(Math.Pow(enemy!.X - hero.X, 2) + Math.Pow(enemy.Y - hero.Z, 2)) > 2.1)
        {
            Require(approach.Elapsed.TotalSeconds < 10, "The staged orc must approach the playable founder.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        float targetYaw = MathF.Atan2(-(float)(enemy.X - hero.X), -(float)(enemy.Y - hero.Z));
        host._Input(new InputEventMouseMotion { Relative = new((view.HeroLookYaw - targetYaw) / .0025f, 0) });
        await Ticks(8);
        double enemyHealth = enemy.Health;
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false });
        await Ticks(30);
        Require(hero.HitEnemyIds.Contains(enemy.Id) &&
            game.Settlement.Enemies.All(e => e.Id != enemy.Id || e.Health < enemyHealth),
            "The rendered sword sweep must damage the same authoritative orc.");
        VerifyShieldPresentation(host);
        await CaptureScene(Variant("sword"));
        var battle = Stopwatch.StartNew();
        while (game.Settlement.Enemies.Any(e => e.Id == enemy.Id && e.Health > 0))
        {
            Require(battle.Elapsed.TotalSeconds < 35 && !hero.Incapacitated,
                $"The normal sword/shield duel did not finish: health={hero.Health} stamina={hero.Stamina}.");
            var live = game.Settlement.Enemies.Single(e => e.Id == enemy.Id);
            float yaw = MathF.Atan2(hero.X - (float)live.X, hero.Z - (float)live.Y);
            float turn = MathF.IEEERemainder(view.HeroLookYaw - yaw, MathF.Tau);
            host._Input(new InputEventMouseMotion { Relative = new(turn / .0025f, 0) });
            double contact = OrcCombatAnimation.ImpactSeconds.Select(time =>
                time > live.OrcAttackSeconds + 1e-6 ? time : time + OrcCombatAnimation.Duration).Min();
            double untilContact = live.OrcAttacking
                ? (contact - live.OrcAttackSeconds) / (OrcCombatAnimation.PlaybackRate * .5) : 2;
            bool block = untilContact < .4 && hero.AttackSeconds < 0;
            host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = block });
            bool attack = !block && untilContact > HeroState.AttackDuration + .25 &&
                hero.AttackSeconds < 0 && hero.Stamina >= 10;
            host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = attack });
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false });
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false });
        await CaptureScene(Variant("victory"));
        game.Paused = true;
        var validationDrain = Stopwatch.StartNew();
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            Require(validationDrain.Elapsed.TotalSeconds < 30, "Victory updates did not drain before save validation.");
            session.UpdateResponsive(0);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        // Serialization probes are validation work, not sampled combat input.
        string saved = SaveGameStore.Serialize(game);
        var restored = SaveGameStore.Deserialize(saved);
        Require(restored.Hero?.Position == hero.Position && restored.Hero?.DirectControl == false,
            "A saved founder must retain position and load into command view.");
        KeyEvent(Key.F4, true);
        await Frames(host);
        Require(!session.HeroControlled && game.Speed == previousSpeed, "Command view must restore prior speed.");
        HeroChartSmoke.Verify(host);
        Require(camera.Environment is null && !clouds.Visible &&
            cityEnvironment.BackgroundMode == Godot.Environment.BGMode.Color,
            "Leaving hero control must restore the original RTS environment.");
        Require(previousCamera == (session.CameraX, session.CameraY, session.ZoomLevel, view.Azimuth, view.Elevation),
            "Possession must not move the saved RTS camera.");
        int beforePurchase = game.Money;
        var purchase = game.BuildRoad(new CellRect(34, 45, 2, 1));
        Require(purchase.Success && game.Money < beforePurchase,
            "After battle the same settlement must accept a paid road purchase: " + purchase.Message);
        int paidCost = beforePurchase - game.Money;
        session.SelectHero();
        session.CenterOn(new(58, 39));
        game.Paused = false;
        await Frames(host);
        var bridgeGoal = view.ScreenPoint(new(64.5f, TerrainSprite.Elevation(game.Map, 64, 39), 39.5f));
        host._Input(new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Right, Pressed = true, Position = host.Map.GlobalPosition + bridgeGoal,
        });
        Require(hero.Route.Length > 0, "A real RTS right-click must issue the bridge-crossing order.");
        var crossing = Stopwatch.StartNew();
        while (Math.Abs(hero.X - 64.5f) + Math.Abs(hero.Z - 39.5f) > .3f)
        {
            Require(crossing.Elapsed.TotalSeconds < 25 && !hero.Incapacitated,
                $"The founder did not physically cross the road bridge: position={hero.Position}, blocked={hero.BlockedSeconds}.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await CaptureScene(Variant("bridge-crossing"));
        for (int i = 0; i < 4; i++) { host.Map.RotateMap(); await Frames(host); }
        host.Map.SetZoom(1); await Frames(host); host.Map.SetZoom(0);
        await Frames(host);
        var cottage = game.Map.BuildingFootprints.Values.First(area =>
            game.Map.BuildingAt(area.X, area.Y)?.Name == "Cottage");
        var roofProbe = new System.Numerics.Vector3(cottage.X + cottage.Width / 2f, 50, cottage.Y + cottage.Height / 2f);
        var roofWorld = view.CaptureHeroCollision(session, roofProbe);
        Require(roofWorld.TryGround(roofProbe, 60, out var roof, out _) && roof.Y > .5f,
            "The actual cottage roof must be a physical support surface.");
        var landing = roofWorld.Move(roof + System.Numerics.Vector3.UnitY * 2,
            -System.Numerics.Vector3.UnitY * 3, HeroState.Radius, HeroState.Height);
        Require(landing.Grounded && landing.Feet.Y > .5f, "A swept founder body must land on the rendered roof.");
        var bridgeProbe = new System.Numerics.Vector3(58.5f, 50, 39.5f);
        var bridgeWorld = view.CaptureHeroCollision(session, bridgeProbe);
        Require(bridgeWorld.TryGround(bridgeProbe, 60, out var deck, out _) &&
            deck.Y > TerrainSprite.Elevation(game.Map, 58, 39) + .02f,
            "The rendered road bridge must support the founder above the water surface.");
        var bridgeLanding = bridgeWorld.Move(deck + System.Numerics.Vector3.UnitY,
            -System.Numerics.Vector3.UnitY * 2, HeroState.Radius, HeroState.Height);
        Require(bridgeLanding.Grounded && bridgeLanding.Feet.Y > TerrainSprite.Elevation(game.Map, 58, 39) + .02f,
            "Swept body landing must retain the actual bridge deck, not the water below.");
        var oldSize = host.GetWindow().Size;
        bool wasPaused = game.Paused;
        game.Paused = true;
        Require(session.ToggleHeroControl(), "Narrow-window first-person HUD must remain available.");
        host.GetWindow().Size = new(800, 800);
        await Frames(host);
        await FocusWindow(host);
        await Entered();
        VerifyCoverage();
        VerifyAttributeHud(host);
        await CaptureScene(Variant("narrow"));
        session.LeaveHeroControl();
        game.Paused = wasPaused;
        host.GetWindow().Size = oldSize;
        await Frames(host);
        await FocusWindow(host);
        int previousWave = game.Settlement.WaveNumber;
        session.SetSpeed(GameSpeed.Fast);
        var nextWave = Stopwatch.StartNew();
        while (game.Settlement.WaveNumber == previousWave)
        {
            Require(nextWave.Elapsed.TotalSeconds < 70 && !session.ClockSuspended,
                $"The subsequent ordinary wave did not arrive: next={game.Settlement.NextWaveSeconds:0.00}s " +
                $"frontend={host.HeroDiagnosticStatus}.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        Require(game.Settlement.Enemies.Count > 0, "The next wave must contain real spawned enemies.");
        game.Paused = true;
        await CaptureScene(capture);
        GD.Print($"TERMCITY_HERO_INTEGRATION ticks={hero.Tick} initial-geometry={geometry} final-geometry={view.GeometryBuilds} " +
            $"health={hero.Health:0.0} stamina={hero.Stamina:0.0} paused-start={tickBeforePause} " +
            $"capture-native={DisplayServer.GetName() != "headless"}");
        GD.Print($"TERMCITY_HERO_FULL_LOOP victory=normal-combat paid-road={paidCost} " +
            $"next-wave={game.Settlement.WaveNumber} enemies={game.Settlement.Enemies.Count} input=real");
        var acknowledgements = session.HeroAcknowledgementSamples.Order().ToArray();
        Require(acknowledgements.Length > 10, "The hero diagnostic needs actual submitted/committed input samples.");
        double p95 = acknowledgements[(int)(acknowledgements.Length * .95)];
        GD.Print($"TERMCITY_HERO_LATENCY samples={acknowledgements.Length} ack-p95={p95:0.00}ms " +
            $"ack-worst={acknowledgements[^1]:0.00}ms budget-p95=100ms budget-worst=250ms " +
            $"within-budget={p95 <= 100 && acknowledgements[^1] <= 250}");
        GD.Print($"TERMCITY_HERO_LATENCY_CAUSE worst-worker={session.WorstHeroAcknowledgementWorkerMilliseconds:0.00}ms " +
            $"phases={session.WorstHeroAcknowledgementWork} collision-worst={host.HeroCollisionPreparationWorstMilliseconds:0.00}ms");
        if (p95 > 100 || acknowledgements[^1] > 250)
            throw new PerformanceBudgetExceededException(
                $"Hero integration acknowledgement p95/worst={p95:0.00}/{acknowledgements[^1]:0.00}ms exceeds 100/250ms.");

        async Task CaptureScene(string? path)
        {
            if (path is null) return;
            bool paused = game.Paused;
            game.Paused = true;
            var timeout = Stopwatch.StartNew();
            try
            {
                while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
                {
                    Require(timeout.Elapsed.TotalSeconds < 30, "Capture inputs did not drain before image readback.");
                    session.UpdateResponsive(0);
                    await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                await Capture(host, path);
            }
            finally { game.Paused = paused; }
        }

        string? Variant(string suffix) => capture is null ? null :
            Path.Combine(Path.GetDirectoryName(capture)!, Path.GetFileNameWithoutExtension(capture) + "." + suffix + ".png");

        void KeyEvent(Key key, bool pressed) =>
            host._Input(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });

        async Task Ticks(int count)
        {
            long target = hero.Tick + count;
            var timeout = Stopwatch.StartNew();
            while (hero.Tick < target)
            {
                Require(timeout.Elapsed.TotalSeconds < 20,
                    $"Hero ticks stalled at {hero.Tick}, target={target}: {session.Message}; {host.HeroDiagnosticStatus}");
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        async Task Ready()
        {
            var timeout = Stopwatch.StartNew();
            while (!view.VisibleTerrainReady || view.ObjectStreamingPending || !view.PathPresentationReady)
            {
                Require(timeout.Elapsed.TotalSeconds < 60, $"Hero view did not prepare: {view.PreparationPendingDescription}");
                view.RequestRender();
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        async Task Entered()
        {
            var timeout = Stopwatch.StartNew();
            while (host.HeroPreparing)
            {
                Require(timeout.Elapsed.TotalSeconds < 30,
                    $"First-person transition did not prepare: {host.HeroDiagnosticStatus}");
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        async Task VerifyShieldLook(bool frozen)
        {
            bool paused = game.Paused;
            float yaw = view.HeroLookYaw, pitch = view.HeroLookPitch;
            if (frozen)
            {
                game.Paused = true;
                var drain = Stopwatch.StartNew();
                while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
                {
                    Require(drain.Elapsed.TotalSeconds < 10, "Shield validation did not drain pending simulation.");
                    session.UpdateResponsive(0);
                    await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                }
            }
            var position = hero.Position;
            long tick = hero.Tick;
            double mismatch = 0;
            int sample = 0;
            try
            {
                foreach (float offset in new[] { .02f, .04f, .06f, .04f, .02f, 0, .6f, -.6f, .6f, -.6f, 0 })
                {
                    game.Paused = false;
                    host._Input(new InputEventMouseMotion
                    {
                        Relative = new((view.HeroLookYaw - yaw - offset) / .0025f,
                            (view.HeroLookPitch - .2f) / .0025f),
                    });
                    if (frozen) game.Paused = true;
                    await Frames(host);
                    VerifyShieldPresentation(host);
                    mismatch = Math.Max(mismatch, Math.Abs(MathF.IEEERemainder(view.HeroLookYaw - hero.Yaw, MathF.Tau)));
                    Require(frozen || hero.Blocking, "Raised shield look samples must retain actual held block input.");
                    await Capture(host, Variant($"shield-look-{(frozen ? "lowered" : "raised")}-{sample++:00}"));
                }
                if (frozen)
                    Require(hero.Position == position && hero.Tick == tick && mismatch > .5,
                        "Stationary look validation must exercise real camera/auth-yaw disagreement without moving the hero.");
                await CaptureScene(Variant(frozen ? "shield-look-lowered" : "shield-look-raised"));
            }
            finally
            {
                game.Paused = false;
                host._Input(new InputEventMouseMotion
                {
                    Relative = new((view.HeroLookYaw - yaw) / .0025f, (view.HeroLookPitch - pitch) / .0025f),
                });
                game.Paused = paused;
                await Frames(host);
            }
            GD.Print($"TERMCITY_HERO_SHIELD_LOOK stationary={frozen} max-authoritative-yaw-gap={mismatch:0.000} " +
                "camera-relative=stable pitch=yaw-only sword=immediate-yaw arm=connected");
        }

        async Task VerifySky()
        {
            var environment = camera.Environment;
            Require(environment is not null && environment != cityEnvironment &&
                environment.BackgroundMode == Godot.Environment.BGMode.Sky &&
                environment.Sky?.SkyMaterial is ShaderMaterial,
                "Only the possessed camera must use the static flat-cloud sky.");
            Require(environment!.AmbientLightSource == cityEnvironment.AmbientLightSource &&
                environment.AmbientLightColor == cityEnvironment.AmbientLightColor &&
                environment.AmbientLightEnergy == cityEnvironment.AmbientLightEnergy &&
                environment.ReflectedLightSource == cityEnvironment.ReflectedLightSource &&
                environment.TonemapMode == cityEnvironment.TonemapMode,
                "Adding a sky must not change scene lighting, reflections or tone mapping.");
            var cloudMesh = clouds.Mesh as ArrayMesh;
            Require(clouds.Visible && cloudMesh is not null && cloudMesh.GetSurfaceCount() == 1 &&
                clouds.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off &&
                clouds.MaterialOverride is ShaderMaterial,
                "Dimensional clouds must share one opaque surface without scene lighting or cloud shadows.");
            using (var arrays = cloudMesh!.SurfaceGetArrays(0))
            {
                var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var weights = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                var centers = arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
                var tiers = weights.Select(weight => weight.X).Distinct().Order().ToArray();
                Require(tiers.Length == 3 && tiers[0] > 0 && tiers[^1] / tiers[0] >= 5 &&
                    centers.Distinct().Count() == 9 &&
                    centers.Max(center => center.Length()) / centers.Min(center => center.Length()) > 2,
                    "Cloud geometry must include distinct near/mid/far depths with stronger nearby translation parallax.");
                Require(cloudMesh.GetAabb().Size.Y > .75f &&
                    normals.Any(normal => normal.Y > .9f) && normals.Any(normal => normal.Y < -.9f) &&
                    normals.Any(normal => Math.Abs(normal.Y) < .1f),
                    "Cloud clusters must have real thickness, top/underside faces and closed sides.");
            }
            if (DisplayServer.GetName() == "headless") return;
            bool paused = game.Paused;
            game.Paused = true;
            float yaw = view.HeroLookYaw, pitch = view.HeroLookPitch;
            try
            {
                for (int direction = 0; direction < 4; direction++)
                {
                    Look(yaw + direction * Mathf.Pi / 2, .3f);
                    await Frames(host);
                    VerifyCoverage();
                    await CaptureScene(Variant($"sky-{direction}"));
                    Require(ReferenceEquals(environment, camera.Environment),
                        "Looking around must reuse the same sky environment.");
                    Require(ReferenceEquals(cloudMesh, clouds.Mesh),
                        "Looking around must reuse the same batched cloud geometry.");
                }
                Look(yaw, .4f);
                await Frames(host);
                var parallax = (ShaderMaterial)clouds.MaterialOverride!;
                var originalCamera = parallax.GetShaderParameter("camera_position").AsVector3();
                RenderingServer.ForceDraw();
                using var beforeParallax = view.CaptureDisplayImage();
                try
                {
                    parallax.SetShaderParameter("camera_position", originalCamera + new Vector3(8, 0, 0));
                    await Frames(host);
                    RenderingServer.ForceDraw();
                    using var afterParallax = view.CaptureDisplayImage();
                    int changed = 0;
                    for (int y = 0; y < beforeParallax.GetHeight() * .65f; y += 4)
                        for (int x = 0; x < beforeParallax.GetWidth(); x += 4)
                        {
                            var first = beforeParallax.GetPixel(x, y);
                            var second = afterParallax.GetPixel(x, y);
                            if (Math.Abs(first.R - second.R) + Math.Abs(first.G - second.G) + Math.Abs(first.B - second.B) > .04f)
                                changed++;
                        }
                    Require(changed >= 20, $"Cloud translation must change actual rendered sky pixels, not just metadata: changed={changed}.");
                    Require(ReferenceEquals(cloudMesh, clouds.Mesh), "Cloud parallax must not rebuild mesh geometry.");
                    GD.Print($"TERMCITY_HERO_CLOUD_PARALLAX displacement=8 changed-samples={changed} mesh-rebuilt=False");
                    await CaptureScene(Variant("sky-parallax"));
                }
                finally { parallax.SetShaderParameter("camera_position", originalCamera); }
                Look(view.HeroLookYaw, 1.45f);
                await Frames(host);
                RenderingServer.ForceDraw();
                using var image = view.CaptureDisplayImage();
                var pixel = image.GetPixel(image.GetWidth() / 2, image.GetHeight() / 2);
                Require(pixel.B > .35f && pixel.B > pixel.R,
                    $"Looking upward must render blue sky, not the old dark background: {pixel}; " +
                    $"frontend={host.HeroDiagnosticStatus} camera={camera.Rotation}.");
                var minimum = new Vector3(1, 1, 1);
                var maximum = Vector3.Zero;
                for (int row = 1; row <= 5; row++)
                    for (int column = 1; column <= 5; column++)
                    {
                        var sample = image.GetPixel(image.GetWidth() * column / 6, image.GetHeight() * row / 6);
                        var rgb = new Vector3(sample.R, sample.G, sample.B);
                        minimum = minimum.Min(rgb);
                        maximum = maximum.Max(rgb);
                    }
                var spread = maximum - minimum;
                Require(Math.Max(spread.X, Math.Max(spread.Y, spread.Z)) <= .15f,
                    $"The overhead sky must not form a strong dark cap or bright curved rim: {spread}.");
                await CaptureScene(Variant("sky-up"));
                using var probeMesh = new BoxMesh { Size = Vector3.One * 2 };
                using var probeMaterial = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    AlbedoColor = Colors.Magenta,
                };
                var probe = new MeshInstance3D
                {
                    Mesh = probeMesh, MaterialOverride = probeMaterial, Position = new(0, 0, -40),
                };
                camera.AddChild(probe);
                try
                {
                    await Frames(host);
                    RenderingServer.ForceDraw();
                    using var distant = view.CaptureDisplayImage();
                    var rendered = distant.GetPixel(distant.GetWidth() / 2, distant.GetHeight() / 2);
                    Require(rendered.R > .8f && rendered.B > .8f && rendered.G < .2f,
                        "A real mesh forty units away must render beyond the retired 28-unit far plane.");
                }
                finally { probe.Free(); }
            }
            finally
            {
                Look(yaw, pitch);
                await Frames(host);
                game.Paused = paused;
            }
            GD.Print("TERMCITY_HERO_SKY dimensional-clouds=True depth-tiers=3 cloud-surfaces=1 shadows=False lighting=unchanged cardinal-views=4 zenith=blue");

            void Look(float targetYaw, float targetPitch)
            {
                game.Paused = false;
                host._Input(new InputEventMouseMotion
                {
                    Relative = new((view.HeroLookYaw - targetYaw) / .0025f,
                        (view.HeroLookPitch - targetPitch) / .0025f),
                });
                game.Paused = true;
            }
        }

        void VerifyCoverage()
        {
            Require(camera.Far == view.HeroDrawDistance,
                "The possessed camera must use the selected landscape draw distance.");
            var size = new Vector2(view.RenderSize.X, view.RenderSize.Y);
            foreach (var corner in new[] { Vector2.Zero, new(size.X, 0), size, new(0, size.Y) })
            {
                var world = camera.ProjectPosition(corner, camera.Far);
                if (world.X < 0 || world.Z < 0 || world.X >= game.Map.Width || world.Z >= game.Map.Height)
                    continue;
                var coverage = view.RenderedView;
                Require(world.X >= coverage.X && world.Z >= coverage.Y &&
                    world.X < coverage.Right + 1 && world.Z < coverage.Bottom + 1,
                    $"Far-plane corner {world} must remain inside prepared landscape {coverage}.");
            }
        }
    }
}
