using System.Diagnostics;
using Godot;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using static TermCity.GodotApp.SettlementSmoke;
using NVector3 = System.Numerics.Vector3;

namespace TermCity.GodotApp;

internal static class QuaterniusHouseSmoke
{
    internal static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        game.Paused = true;
        session.ClosePrompt();
        host.Map.SetPerspective(true);
        session.SetCameraEdgePadding(true);
        var view = host.Map.Perspective!;
        bool imported = view.QuaterniusHouseMode != QuaterniusHouseMode.Current;
        var anchor = HeroPlayground.QuaterniusHouseAnchor;
        var area = game.Map.BuildingFootprintAt(anchor.X, anchor.Y);
        session.CenterOn(new(area.X + area.Width / 2, area.Y + area.Height / 2));
        session.SetZoom(0);
        await Frames(host);
        Require(view.QuaterniusHouseTrial && (!imported || view.QuaterniusLocalFaces.Count > 0) &&
            view.IsMapObjectPresented(anchor), "The opt-in house must publish real imported geometry.");
        Require(game.Map.BuildingAt(anchor.X, anchor.Y)!.Name == "Cottage",
            "The asset trial must retain the existing logical building and footprint.");
        view.ValidateObjectBuffers();
        if (view.QuaterniusHouseMode == QuaterniusHouseMode.Merged) view.ValidateObjectPoolNodeReuse();
        string saved = SaveGameStore.Serialize(game);
        var packet = view.CaptureHeroCollision(session, game.Hero!.Position);
        Require(packet.Ready, "The imported exterior must produce a ready worker-safe collision packet.");
        double worstPick = 0;
        for (int variant = 0; variant < HeroPlayground.QuaterniusHousePlots.Count; variant++)
        {
            var plot = HeroPlayground.QuaterniusHousePlots[variant];
            anchor = new(plot.X, plot.Y);
            session.CenterOn(new(plot.X + plot.Width / 2, plot.Y + plot.Height / 2));
            int ownerIndex = game.Map.Index(anchor.X, anchor.Y);
            bool hadRotation = game.Map.BuildingRotations.TryGetValue(ownerIndex, out int originalRotation);
            foreach (int rotation in new[] { 0, 1, 2, 3 })
            {
                int staticBuilds = view.HeroHouseCollisionBuilds;
                game.Map.BuildingRotations[game.Map.Index(anchor.X, anchor.Y)] = rotation;
                game.Touch();
                foreach (double zoom in new[] { 0d, -2d, 1d })
                {
                    session.SetZoom(zoom);
                    view.Rotate(PerspectiveCity.InitialAzimuth + rotation * 90 - view.Azimuth);
                    await Show();
                    session.CenterOn(new(plot.X + plot.Width / 2, plot.Y + plot.Height / 2));
                    view.SetCameraOffset(session, Vector2.Zero);
                    await Show();
                    var panel = new Rect2(Vector2.Zero, host.Map.Size);
                    var roofPoints = view.BuildingRoofGeometry.Where(face => face.Anchor == anchor)
                        .OrderByDescending(face => (face.A.Y + face.B.Y + face.C.Y) / 3)
                        .Select(face => view.ScreenPoint((face.A + face.B + face.C) / 3))
                        .Concat(imported ? [] : view.BuildingVolumes(anchor)
                            .Select(bounds => view.ScreenPoint(bounds.GetCenter() + Vector3.Up * bounds.Size.Y / 2)))
                        .Where(panel.HasPoint).ToArray();
                    Require(roofPoints.Length > 0,
                        $"Layout {variant}/{rotation}/{zoom} picking must be exercised inside the visible panel.");
                    var pointer = roofPoints[0];
                    var watch = Stopwatch.StartNew();
                    bool hit = view.PickBuilding(pointer, out var owner);
                    worstPick = Math.Max(worstPick, watch.Elapsed.TotalMilliseconds);
                    Require(hit && owner == anchor, $"The full imported roof must pick at rotation {rotation}, zoom {zoom}.");
                    if (imported && zoom == 0)
                    {
                        ValidateExterior(view, session, plot, rotation, variant);
                        var current = view.CaptureHeroCollision(session, game.Hero!.Position);
                        Require(rotation == 0 || view.HeroHouseCollisionBuilds > staticBuilds,
                            "Changing a trial-house rotation must invalidate its retained immutable collision geometry.");
                        int retainedBuilds = view.HeroHouseCollisionBuilds;
                        Require(ReferenceEquals(current, view.CaptureHeroCollision(session, game.Hero.Position)) &&
                            view.HeroHouseCollisionBuilds == retainedBuilds,
                            "An unchanged house must retain its authoritative collision packet and static index.");
                    }
                    if (imported && zoom == 0 && rotation == 0)
                        ValidateExterior(view, session, plot, rotation, variant, packet);
                    if (imported && variant == 1 && zoom == 0)
                        await VerifyOpenDoor(plot, rotation);
                    if (capture is not null && rotation == 0 && zoom == 0)
                        await Capture(host, Variant(capture, $"layout-{variant}"));
                }
            }
            if (hadRotation) game.Map.BuildingRotations[ownerIndex] = originalRotation;
            else game.Map.BuildingRotations.Remove(ownerIndex);
            game.Touch();
        }
        anchor = HeroPlayground.QuaterniusHouseAnchor;
        session.CenterOn(new(area.X + area.Width / 2, area.Y + area.Height / 2));
        session.SetZoom(0);
        view.Rotate(PerspectiveCity.InitialAzimuth - view.Azimuth);
        await Show();
        Require(saved == SaveGameStore.Serialize(game), "Camera/rotation validation must restore the disposable fixture exactly.");
        if (capture is not null && imported)
        {
            for (int variant = 0; variant < HeroPlayground.QuaterniusHousePlots.Count; variant++)
                await EyeCapture(variant);
            for (int variant = 1; variant < HeroPlayground.QuaterniusHousePlots.Count; variant++)
                await EyeCapture(variant, service: true);
            for (int variant = 0; variant < HeroPlayground.QuaterniusHousePlots.Count; variant++)
            {
                await CornerCapture(variant, rear: false);
                await CornerCapture(variant, rear: true);
            }
            session.CenterOn(new(area.X + area.Width / 2, area.Y + area.Height / 2));
            await Show();
        }
        session.SelectHero();
        session.SetHeroCollision(view.CaptureHeroCollision(session, game.Hero.Position));
        Require(session.ToggleHeroControl(), "The imported-house trial must be inspectable in actual hero mode.");
        game.Paused = false;
        await Frames(host);
        var ready = Stopwatch.StartNew();
        while (host.HeroPreparing)
        {
            Require(ready.Elapsed.TotalSeconds < 30, $"The asset trial did not complete hero preparation: {host.HeroPreparationStatus}");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (capture is not null) await Capture(host, Variant(capture, "hero"));
        var frames = new List<double>();
        long previous = Stopwatch.GetTimestamp();
        for (int frame = 0; frame < 150; frame++)
        {
            host._Input(new InputEventMouseMotion { Relative = new(frame < 75 ? .8f : -.8f, 0) });
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            if (DisplayServer.GetName() != "headless")
                await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            long now = Stopwatch.GetTimestamp();
            if (frame >= 30) frames.Add(Stopwatch.GetElapsedTime(previous, now).TotalMilliseconds);
            previous = now;
        }
        frames.Sort();
        double p95 = frames[(int)(frames.Count * .95)];
        var look = host.HeroLookSamples.Order().ToArray();
        var acknowledgement = session.HeroAcknowledgementSamples.Order().ToArray();
        Require(look.Length >= 30 && acknowledgement.Length >= 30,
            "The asset trial must exercise actual hero look and authoritative worker input.");
        double look95 = look[(int)(look.Length * .95)];
        double ack95 = acknowledgement[(int)(acknowledgement.Length * .95)];
        session.LeaveHeroControl();
        game.Paused = true;
        await Frames(host);
        var retainedAssets = imported
            ? Enumerable.Range(0, HeroPlayground.QuaterniusHousePlots.Count).Select(view.QuaterniusFaces).ToArray() : [];
        double outbound = await Jump(new(92, 48));
        double returned = await Jump(new(area.X + area.Width / 2, area.Y + area.Height / 2));
        Require(!imported || retainedAssets.Select((faces, variant) => ReferenceEquals(faces, view.QuaterniusFaces(variant))).All(reused => reused),
            "A return visit must reuse the prepared imported model rather than reimporting or rebaking it.");
        if (capture is not null) await Capture(host, Variant(capture, "rts"));
        GD.Print($"TERMCITY_QUATERNIUS_TRIAL mode={view.QuaterniusHouseMode} nodes={view.SceneObjectCount} " +
            $"prepare={view.QuaterniusPrepareMilliseconds:0.0}ms frame-p95={p95:0.00}ms look-p95={look95:0.00}ms " +
            $"ack-p95={ack95:0.00}ms ack-worst={acknowledgement[^1]:0.00}ms pick-worst={worstPick:0.00}ms " +
            $"collision-triangles={packet.TriangleCount} static-collision-builds={view.HeroStaticCollisionBuilds} " +
            $"house-collision-builds={view.HeroHouseCollisionBuilds} " +
            $"layouts=3 imported={imported} population={game.Stats.Population} " +
            $"rotations=4 zooms=3 collision-packet=immutable native={view.NativeRenderSize} scene={view.RenderSize} msaa={view.EdgeAntialiasing} " +
            $"driver-video={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed)} " +
            $"driver-textures={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed)} " +
            $"texture-storage={view.QuaterniusTextureStorageBytes} " +
            $"gpu-upper-overage={view.GpuCacheOverageBytes} minimap-out={outbound:0.0}ms minimap-return={returned:0.0}ms asset-reused=True");
        view.PrintBuildingMeshProfile("QuaterniusTrial");
        view.PrintCacheDiagnostics("QuaterniusTrial");
        Require(p95 < 33.3 && look95 < 33.3 && ack95 < 100 && acknowledgement[^1] < 250 &&
            worstPick < 50 && view.SceneObjectCount < 512 && outbound < 250 && returned < 250,
            $"The one-house inspection exceeded a frame/picking/node budget: {p95:0.00}ms/{worstPick:0.00}ms/{view.SceneObjectCount}.");
        if (imported) ValidateTextureQuality(view);
        if (game.Stats.Population >= 100)
            await HeroPerformanceSmoke.Run(host, capture is null ? null : Variant(capture, "populated"), requireSiege: false);

        async Task VerifyOpenDoor(CellRect plot, int rotation)
        {
            int owner = game.Map.Index(plot.X, plot.Y);
            int original = game.Map.DoorState(owner);
            var before = view.CaptureHeroCollision(session, game.Hero!.Position);
            int staticBuilds = view.HeroStaticCollisionBuilds;
            int houseBuilds = view.HeroHouseCollisionBuilds;
            var world = view.QuaterniusPlacement(game.Map, plot, rotation);
            NVector3 At(Vector3 local)
            {
                var point = world * local;
                return new(point.X, point.Y, point.Z);
            }
            var outside = At(new(-2, 1, 4));
            var inside = At(new(-2, 1, 2));
            Require(before.Obstructed(outside, inside), "The unchanged imported leaf must remain physically closed.");
            try
            {
                typeof(GameMap).GetMethod("SetDoorOpen",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(game.Map, [owner, 0, true]);
                HeroSmoke.NotifyDoorGeometry(game);
                await Show();
                var opened = view.CaptureHeroCollision(session, game.Hero.Position);
                Require(!opened.Obstructed(outside, inside) && before.Obstructed(outside, inside),
                    "Opening must move the actual imported leaf while the old collision packet remains closed.");
                Require(view.HeroStaticCollisionBuilds == staticBuilds &&
                    view.HeroHouseCollisionBuilds == houseBuilds + 1,
                    "A door change must not re-index terrain or unrelated retained houses.");
                Require(view.QuaterniusOpenFaces(1).Count == view.QuaterniusFaces(1).Count &&
                    view.BuildingRoofGeometry.Any(face => face.Anchor == new Pos(plot.X, plot.Y)),
                    "The open state must retain all authored triangles and actual picking geometry.");
                view.ValidateObjectBuffers();
                if (capture is not null) await Capture(host, Variant(capture, $"door-open-{rotation}"));
                GD.Print($"TERMCITY_IMPORTED_DOOR rotation={rotation} actual-leaf=moved old-packet=closed static-rebuilds=0 house-rebuilds=1");
            }
            finally
            {
                HeroSmoke.RestoreDoorState(game.Map, owner, original);
                HeroSmoke.NotifyDoorGeometry(game);
                await Show();
            }
        }

        async Task Show()
        {
            host.Map.RefreshCells();
            view.Sync(session, host.Map.Size);
            await Frames(host);
        }

        async Task EyeCapture(int variant, bool service = false)
        {
            var plot = HeroPlayground.QuaterniusHousePlots[variant];
            session.CenterOn(new(plot.X + plot.Width / 2, plot.Y + plot.Height / 2));
            await Show();
            var placement = view.QuaterniusPlacement(game.Map, plot, 0);
            var bounds = view.QuaterniusBounds(variant);
            var target = placement * bounds.GetCenter();
            float distance = bounds.Size.Length() * placement.Basis.X.Length() * .7f;
            var direction = (service
                ? variant == 1 ? new Vector3(1, 0, -1) : new Vector3(.7f, 0, -1)
                : new Vector3(variant is 0 or 2 ? -.7f : .7f, 0, 1)).Normalized();
            var position = new Vector3(target.X, 0, target.Z) + direction * distance +
                Vector3.Up * HeroState.Height * .9f;
            await StudyCapture($"{(service ? "service" : "eye")}-{variant}", position, target);
        }

        async Task CornerCapture(int variant, bool rear)
        {
            var plot = HeroPlayground.QuaterniusHousePlots[variant];
            session.CenterOn(new(plot.X + plot.Width / 2, plot.Y + plot.Height / 2));
            await Show();
            var world = view.QuaterniusPlacement(game.Map, plot, 0);
            float width = variant == 0 ? 7 : variant == 1 ? 5 : 3;
            float depth = variant == 2 ? 5.5f : 3;
            int sx = variant == 1 || rear ? 1 : -1, sz = rear ? -1 : 1;
            var target = world * new Vector3(sx * width, variant == 1 ? 1.5f : 2.8f, sz * depth);
            var position = new Vector3(target.X, world.Origin.Y + HeroState.Height * .9f, target.Z) +
                new Vector3(sx, 0, sz).Normalized() * 4.5f;
            await StudyCapture($"corner-{variant}-{(rear ? "rear" : "front")}", position, target);
        }

        async Task StudyCapture(string suffix, Vector3 position, Vector3 target)
        {
            var camera = Descendants(view).OfType<Camera3D>().Single();
            var study = new Camera3D
            {
                Projection = Camera3D.ProjectionType.Perspective,
                Fov = 70,
                Near = .025f,
                Far = camera.Far,
                Environment = camera.Environment,
                Position = position
            };
            camera.GetParent().AddChild(study);
            try
            {
                study.LookAt(target, Vector3.Up);
                study.MakeCurrent();
                await Frames(host);
                await Capture(host, Variant(capture!, suffix));
            }
            finally { study.Free(); camera.MakeCurrent(); }
        }

        static void ValidateExterior(PerspectiveCity view, TermCity.Core.Session.GameSession session,
            CellRect plot, int rotation, int variant, HeroCollisionWorld? authoritative = null)
        {
            var world = view.QuaterniusPlacement(session.Game.Map, plot, rotation);
            NVector3 At(Vector3 point)
            {
                var p = world * point;
                return new(p.X, p.Y, p.Z);
            }
            // Isolate each rendered exterior from the playground's nearby practice obstacles at rotated approaches.
            var anchor = new TermCity.Core.Util.Pos(plot.X, plot.Y);
            var triangles = view.BuildingRoofGeometry.Where(face => face.Anchor == anchor)
                .Select(face => new HeroCollisionTriangle(new(face.A.X, face.A.Y, face.A.Z),
                    new(face.B.X, face.B.Y, face.B.Z), new(face.C.X, face.C.Y, face.C.Z))).ToArray();
            Require(triangles.Length == view.QuaterniusFaces(variant).Count / 3,
                "The isolated collision check must consume every actual rendered exterior triangle.");
            var packet = authoritative ?? new HeroCollisionWorld(new(new(plot.X - 8, -256, plot.Y - 8),
                new(plot.Right + 8, 1024, plot.Bottom + 8)), triangles);
            float doorX = -2;
            float front = variant == 2 ? 5 : 3;
            var outside = At(new(doorX, .03f, front + 2));
            var target = At(new(doorX, .03f, front - 2));
            Require(packet.Ready && packet.Contains(outside, HeroState.Radius, HeroState.Height),
                $"Layout {variant}/{rotation} needs a clear door approach and ready collision.");
            var feet = outside;
            var direction = NVector3.Normalize(target - outside);
            for (int step = 0; step < 100; step++)
                feet = packet.Move(feet, direction * .04f - NVector3.UnitY * .01f,
                    HeroState.Radius, HeroState.Height).Feet;
            Require(NVector3.Dot(feet - At(new(doorX, 0, front - .2f)), direction) < 0,
                $"Layout {variant}/{rotation} must block walking through its closed door.");
            Require(packet.SweepProjectile(At(new(doorX, 1, front + 2)), At(new(doorX, 1, front - 2)), .025f, out _) &&
                packet.Obstructed(At(new(doorX, 1, front + 2)), At(new(doorX, 1, front - 2))),
                $"Layout {variant}/{rotation} must use actual projectile/occlusion geometry.");
            var roofProbe = variant == 0 ? new Vector3(-5, 0, 1) :
                variant == 1 ? new Vector3(1, 0, 1) : new Vector3(.8f, 0, 2);
            float belowRoof = variant == 1 ? 3.3f : 6.4f;
            Require(packet.Obstructed(At(roofProbe + Vector3.Up * 12), At(roofProbe + Vector3.Up * belowRoof)),
                $"Layout {variant}/{rotation} must have an actual roof skin away from its ridge and wall tops.");
            bool supported = false;
            var faces = view.QuaterniusFaces(variant);
            float roofHeight = variant == 1 ? 3.4f : 6.3f;
            for (int i = 0; i < faces.Count; i += 3)
            {
                var a = faces[i]; var b = faces[i + 1]; var c = faces[i + 2];
                if (Math.Abs((b - a).Cross(c - a).Normalized().Y) < .55f ||
                    (a.Y + b.Y + c.Y) / 3 < roofHeight) continue;
                var sample = At((a + b + c) / 3) + NVector3.UnitY * .25f;
                if (packet.Contains(sample, HeroState.Radius, HeroState.Height) &&
                    packet.Move(sample, -NVector3.UnitY * .5f, HeroState.Radius, HeroState.Height).Grounded)
                { supported = true; break; }
            }
            Require(supported, $"Layout {variant}/{rotation} must retain usable roof support.");
            if (variant == 2)
            {
                var underJetty = At(new(-2, .1f, 5.24f));
                var approach = At(new(-2, .1f, 7.5f));
                var motion = underJetty - approach;
                var moved = packet.Move(approach, motion, HeroState.Radius, HeroState.Height).Feet;
                Require(NVector3.Distance(new(moved.X, 0, moved.Z), new(underJetty.X, 0, underJetty.Z)) < .2f,
                    "The upper-story jetty must leave real headroom on the ground-floor door approach.");
            }
            var bounds = view.QuaterniusBounds(variant);
            var placed = world * bounds;
            Require(placed.Size.X <= plot.Width && placed.Size.Z <= plot.Height,
                $"Layout {variant} must fit its reserved logical plot including roof overhangs.");
            ValidateArchitecture(view, packet, variant, world);
            ValidateWallJoins(packet, variant, world);
            GD.Print($"TERMCITY_QUATERNIUS_EXTERIOR variant={variant} rotation={rotation} authoritative={authoritative is not null} " +
                $"door=closed roof=supported jetty-clearance={(variant == 2 ? "walkable" : "none")} plot=contained");
        }

        static void ValidateArchitecture(PerspectiveCity view, HeroCollisionWorld packet, int variant, Transform3D world)
        {
            double area = PerspectiveCity.ReferenceUsableSquareMeters(variant);
            int people = PerspectiveCity.ReferenceDesignResidents(variant);
            Require(area >= people * 8 && (variant != 1 || area >= 55),
                "Household designs need usable living area after wall, hearth, stair and shop allowances.");
            NVector3 At(Vector3 p)
            {
                var q = world * p;
                return new(q.X, q.Y, q.Z);
            }
            if (variant == 0)
            {
                float ridge = view.ReferenceHallRoofHeight;
                Require(packet.Obstructed(At(new(0, ridge - .5f, 0)), At(new(0, ridge + .4f, 0))),
                    $"The hall must have a closed pack roof at its former vent (ridge height {ridge}).");
                Require(view.QuaterniusBounds(0).End.Y <= view.ReferenceHallRoofPeak + .01f,
                    $"The hall must have no rooftop structure above the pack peak {view.ReferenceHallRoofPeak}; " +
                    $"actual top is {view.QuaterniusBounds(0).End.Y}.");
                Require(!packet.Obstructed(At(new(0, .3f, 0)), At(new(0, 1.5f, 0))),
                    "Removing the hall exhaust must also remove its unvented open hearth.");
            }
            else
            {
                var flue = view.ReferenceFlueGeometry(variant);
                Require(!packet.Obstructed(At(flue.Base + Vector3.Up * (flue.Top + .3f)),
                    At(flue.Base + Vector3.Up * 1.2f)),
                    "A fireplace flue must stay hollow through intermediate floors and the roof.");
                var facing = new Basis(Vector3.Up, flue.Rotation * Mathf.Pi / 2) * Vector3.Back;
                Require(!packet.Obstructed(At(flue.Base + Vector3.Up + facing), At(flue.Base + Vector3.Up)),
                    "A masonry firebox must open into the room, not be blocked by a wall or floor.");
                Require(packet.Obstructed(At(flue.Base + new Vector3(.48f, flue.Top + .3f, .48f)),
                    At(flue.Base + new Vector3(.48f, .3f, .48f))),
                    "The chimney must have continuous grounded masonry around its clear flue.");
                Require(view.ReferenceWindowsClearFlue(variant),
                    "Windows must stay clear of the hearth/flue service bay.");
            }
            GD.Print($"TERMCITY_REFERENCE_ARCHITECTURE variant={variant} design-residents={people} " +
                $"usable-estimate={area:0.0}m2 fireplace=clear " +
                $"exhaust={(variant == 0 ? "no-open-hearth" : "hollow-masonry-flue")} roof=bearing-supported");
        }

        async Task<double> Jump(Pos target)
        {
            var elapsed = Stopwatch.StartNew();
            var pointer = host.Minimap.ScreenPoint(target);
            host.Minimap.EmitSignal(Control.SignalName.GuiInput,
                new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = pointer });
            host.Minimap.EmitSignal(Control.SignalName.GuiInput,
                new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = pointer });
            await Show();
            if (DisplayServer.GetName() != "headless")
            {
                view.RequestRender();
                var drawn = host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                RenderingServer.ForceDraw();
                await drawn;
            }
            return elapsed.Elapsed.TotalMilliseconds;
        }
    }

    private static string Variant(string path, string suffix) =>
        Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)}.{suffix}.png");

    private static void ValidateWallJoins(HeroCollisionWorld packet, int variant, Transform3D world)
    {
        float width = variant == 0 ? 7 : variant == 1 ? 5 : 3;
        int floors = variant == 1 ? 1 : 2;
        var inverse = world.AffineInverse();
        NVector3 At(Vector3 p)
        {
            var q = world * p;
            return new(q.X, q.Y, q.Z);
        }
        void Face(Vector3 start, Vector3 end, bool xPlane, float coordinate)
        {
            var a = At(start); var b = At(end);
            Require(packet.SweepProjectile(a, b, .003f, out float fraction),
                $"House {variant} has an open wall seam near {end}.");
            var hit = a + (b - a) * fraction;
            var local = inverse * new Vector3(hit.X, hit.Y, hit.Z);
            Require(Math.Abs((xPlane ? local.X : local.Z) - coordinate) < .16f,
                $"House {variant} wall run does not meet its actual corner plane at {end}: {local}.");
        }
        for (int floor = 0; floor < floors; floor++)
        {
            float depth = variant == 2 ? floor == 0 ? 5 : 6 : 3;
            foreach (float height in new[] { floor * 3 + .44f, floor * 3 + 1.4f })
                foreach (int side in new[] { -1, 1 })
                    foreach (int end in new[] { -1, 1 })
                    {
                        Face(new(side * (width - .5f), height, end * (depth + .7f)),
                            new(side * (width - .5f), height, end * (depth - .12f)), false, end * depth);
                        Face(new(side * (width + .7f), height, end * (depth - .5f)),
                            new(side * (width - .12f), height, end * (depth - .5f)), true, side * width);
                        Require(!packet.Obstructed(At(new(side * (width + .9f), height, end * (depth + .45f))),
                            At(new(side * (width - .55f), height, end * (depth + .45f)))),
                            $"House {variant} has a side-wall tail extending beyond its front/back corner.");
                        Require(!packet.Obstructed(At(new(side * (width + .45f), height, end * (depth + .9f))),
                            At(new(side * (width + .45f), height, end * (depth - .55f)))),
                            $"House {variant} has a front/back-wall tail extending beyond its side corner.");
                    }
        }
        GD.Print($"TERMCITY_PACK_WALL_JOINS variant={variant} floors={floors} corners=closed planes=aligned tails=none");
    }

    private static void ValidateTextureQuality(PerspectiveCity view)
    {
        var roofs = view.QuaterniusRoofMaterials;
        Require(view.ReferenceFacadeZonesCoherent,
            "Timber panels must not contain masonry patches, and merchant masonry must stay below its timber upper storey.");
        Require(view.ReferenceStoneCornerTops.Count == 8 &&
            view.ReferenceStoneCornerTops.All(top => top is > 2.8f and < 2.877f),
            "All stone corner caps must meet below the continuous pack timber sill/header beam, not interrupt it.");
        Require(roofs.Count == 3 && roofs.All(material => material.AlbedoTexture is { } texture &&
            texture.GetWidth() == 2048 && material.NormalEnabled && material.NormalTexture is not null &&
            material.RoughnessTexture is not null &&
            material.TextureFilter == BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic) &&
            roofs.Select(material => material.AlbedoTexture!.GetInstanceId()).Distinct().Count() == 1 &&
            view.ReferenceTextureStorageBytes == 0,
            "Pack roofs must retain shared original tile PBR maps, not homegrown pixel textures.");
        var hall = view.QuaterniusBounds(0); var croft = view.QuaterniusBounds(1); var merchant = view.QuaterniusBounds(2);
        Require(hall.Size.X > hall.Size.Z * 1.8f && croft.Size.X > croft.Size.Z * 1.4f &&
            merchant.Size.Z > merchant.Size.X * 1.4f && croft.Size.X > 10,
            "The household layouts must keep broad family houses and a deep merchant plot beneath the authored roofs.");
        Require(view.QuaterniusTextures.Count > 0 &&
            view.QuaterniusTextures.Select(texture => texture.Path).Distinct().Count() == view.QuaterniusTextures.Count,
            "Imported materials must share unique texture resources.");
        Require(view.GpuCacheOverageBytes == 0, "The compressed one-house trial must fit the normal GPU-cache target.");
        foreach (var info in view.QuaterniusTextures)
        {
            bool normal = info.Path.Contains("_Normal.", StringComparison.Ordinal);
            bool vine = info.Path.Contains("VineLeaf", StringComparison.Ordinal);
            Require(info.Format == (normal ? Image.Format.RgtcRg :
                info.Path.Contains("VineLeaf", StringComparison.Ordinal) ? Image.Format.Dxt5 : Image.Format.Dxt1),
                $"Texture {info.Path} did not retain the intended supported GPU compression format.");
            var texture = GD.Load<Texture2D>(info.Path) ??
                throw new IOException($"Imported texture {info.Path} is unavailable.");
            using var decoded = texture.GetImage();
            using var source = new Image();
            Require(source.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(info.Path)) == Error.Ok,
                "Texture fidelity validation requires the original source PNG from the Debug checkout.");
            Require(decoded.HasMipmaps() && decoded.GetSize() == source.GetSize(),
                "GPU compression must preserve source dimensions and full mipmaps.");
            Require(decoded.Decompress() == Error.Ok, "The compressed image could not be decoded for fidelity validation.");
            decoded.Convert(Image.Format.Rgba8);
            source.Convert(Image.Format.Rgba8);
            var a = source.GetData();
            var b = decoded.GetData();
            double squared = 0;
            int samples = 0, colorSamples = 0, alphaChanges = 0;
            var angles = new int[181];
            // Coprime sampling covers different 4x4 compression-block phases without a full-frame benchmark stall.
            for (int pixel = 0; pixel < info.Width * info.Height; pixel += 17)
            {
                int offset = pixel * 4;
                if ((a[offset + 3] >= 128) != (b[offset + 3] >= 128)) alphaChanges++;
                if (normal)
                {
                    Vector3 Direction(byte x, byte y)
                    {
                        float nx = x / 127.5f - 1, ny = y / 127.5f - 1;
                        return new Vector3(nx, ny, MathF.Sqrt(Math.Max(0, 1 - nx * nx - ny * ny))).Normalized();
                    }
                    var original = Direction(a[offset], a[offset + 1]);
                    var compressed = Direction(b[offset], b[offset + 1]);
                    int angle = (int)Math.Ceiling(Math.Acos(Math.Clamp(original.Dot(compressed), -1, 1)) * 180 / Math.PI);
                    angles[Math.Clamp(angle, 0, 180)]++;
                }
                else if (!vine || a[offset + 3] >= 128)
                {
                    colorSamples++;
                    for (int channel = 0; channel < 3; channel++)
                    {
                        int difference = a[offset + channel] - b[offset + channel];
                        squared += difference * difference;
                    }
                }
                samples++;
            }
            int count = 0, p95 = 0;
            for (; p95 < angles.Length - 1; p95++)
            {
                count += angles[p95];
                if (count >= samples * .95) break;
            }
            Require(normal || colorSamples > 0, "A color texture must have visible fidelity samples.");
            double rmse = normal ? 0 : Math.Sqrt(squared / (colorSamples * 3));
            GD.Print($"TERMCITY_QUATERNIUS_TEXTURE_QUALITY file={Path.GetFileName(info.Path)} samples={samples} " +
                $"rgb-rmse={rmse:0.00}/255 normal-p95={(normal ? p95 : 0)}deg alpha-mask-changes={alphaChanges}");
            Require(normal ? p95 <= 5 : rmse <= 6,
                $"Compression exceeded the texture fidelity limit for {info.Path}.");
            if (info.Path.Contains("VineLeaf", StringComparison.Ordinal))
                Require(alphaChanges <= samples / 1000, "Compression changed too much of the vine alpha silhouette.");
        }
    }
}
