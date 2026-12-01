using System.Diagnostics;
using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using static TermCity.GodotApp.SettlementSmoke;

namespace TermCity.GodotApp;

internal static class HeroPerformanceSmoke
{
    public static async Task Run(Main host, string? capture, bool requireSiege = true, bool exerciseLoadouts = false)
    {
        var session = host.Session;
        var game = session.Game;
        game.ProfileUpdates = true;
        Require(game.Hero is not null && game.Stats.Population >= 100 && game.Settlement is not null &&
            (!requireSiege || game.Settlement.Enemies.Count > 0),
            "Hero performance requires a populated settlement and, unless explicitly profiling peacetime, an active siege.");
        host.Map.SetPerspective(true);
        session.ClosePrompt();
        session.SelectHero();
        session.SetZoom(0);
        await Frames(host);
        var view = host.Map.Perspective!;
        string distanceSetting = OS.GetEnvironment("TERMCITY_HERO_DRAW_DISTANCE");
        if (!string.IsNullOrEmpty(distanceSetting))
        {
            Require(float.TryParse(distanceSetting, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float distance) &&
                float.IsFinite(distance) && distance is >= 8 and <= 256,
                "TERMCITY_HERO_DRAW_DISTANCE must be a finite distance between 8 and 256.");
            view.HeroDrawDistance = distance;
        }
        GD.Print($"TERMCITY_HERO_DISPLAY window={host.GetWindow().Size} panel={host.Map.Size} " +
            $"native={view.NativeRenderSize} render={view.RenderSize} msaa={view.EdgeAntialiasing} " +
            $"requires-siege={requireSiege} ranged-loadouts={exerciseLoadouts} far={view.HeroDrawDistance}");
        var ready = Stopwatch.StartNew();
        while (!view.VisibleTerrainReady || view.ObjectStreamingPending || !view.PathPresentationReady)
        {
            Require(ready.Elapsed.TotalSeconds < 60, "Populated hero scene did not become ready.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        VerifyGroundRetention(host);
        VerifyHouseWindowRetention(host);
        Require(session.ToggleHeroControl(), "The populated founder must be possessable.");
        var entry = Stopwatch.StartNew();
        await Frames(host);
        while (host.HeroPreparing)
        {
            Require(entry.Elapsed.TotalSeconds < 30, $"First-person preparation did not finish: {host.HeroPreparationStatus}");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        double entryReadyMilliseconds = entry.Elapsed.TotalMilliseconds;
        VerifyActorRigProjection(view);
        game.Paused = false;
        long rangedShotsStart = game.Hero!.ShotSequence;
        var frames = new List<double>();
        var hostFrames = new List<(double Frame, double Preparation, double Simulation, double Animation, double Ui,
            double Sync, PerspectiveCity.FrameTimings Rendering, PerspectiveCity.HeroCollisionCaptureTimings Collision)>();
        var collisionSamples = new List<PerspectiveCity.HeroCollisionCaptureTimings>();
        long lastCollisionVersion = view.HeroCollisionPacketVersion;
        var workerSamples = new List<(double Milliseconds, TermCity.Core.Session.SimulationTimings Costs)>();
        double peakBacklog = 0;
        int peakConstructionSites = game.ResidentialConstruction.Count, peakConstructionWorkers = 0;
        double worstFrame = 0, worstFrameAt = 0;
        view.EnableFrameTimings(host.GetViewport());
        long previous = Stopwatch.GetTimestamp();
        var duration = Stopwatch.StartNew();
        int selectedLoadout = -1;
        while (duration.Elapsed.TotalSeconds < 10)
        {
            double phase = duration.Elapsed.TotalSeconds % 3;
            int loadout = exerciseLoadouts ? (int)(duration.Elapsed.TotalSeconds / 3) % 3 : 0;
            if (exerciseLoadouts && loadout != selectedLoadout)
            {
                var key = loadout == 0 ? Key.Key1 : loadout == 1 ? Key.Key2 : Key.Key3;
                host._Input(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
                selectedLoadout = loadout;
            }
            host._Input(new InputEventKey { Keycode = Key.D, PhysicalKeycode = Key.D, Pressed = phase < .2 });
            host._Input(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Pressed = phase > .35 && phase < (loadout == 1 ? 1.45 : exerciseLoadouts ? .85 : .45),
            });
            host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = phase is > 1 and < 1.4 });
            host._Input(new InputEventMouseMotion { Relative = new(.8f, 0) });
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            if (DisplayServer.GetName() != "headless")
                await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            long now = Stopwatch.GetTimestamp();
            frames.Add(Stopwatch.GetElapsedTime(previous, now).TotalMilliseconds);
            hostFrames.Add((frames[^1], host.HeroPreparationMilliseconds, host.HeroSimulationHostMilliseconds,
                host.HeroAnimationMilliseconds, host.HeroUiMilliseconds, host.Map.PerspectiveSyncMilliseconds,
                view.ReadFrameTimings(host.GetViewport()), view.LastHeroCollisionCapture));
            if (view.LastHeroCollisionCapture.Version > lastCollisionVersion)
            {
                collisionSamples.Add(view.LastHeroCollisionCapture);
                lastCollisionVersion = view.LastHeroCollisionCapture.Version;
            }
            if (frames[^1] > worstFrame) { worstFrame = frames[^1]; worstFrameAt = duration.Elapsed.TotalSeconds; }
            previous = now;
            peakBacklog = Math.Max(peakBacklog, session.PendingSimulationSeconds);
            peakConstructionSites = Math.Max(peakConstructionSites, game.ResidentialConstruction.Count);
            peakConstructionWorkers = Math.Max(peakConstructionWorkers, view.ConstructionWorkersDrawn);
            if (session.SimulationCompleted)
                workerSamples.Add((session.LastBackgroundSimulationMilliseconds, session.LastSimulationTimings));
        }
        game.Paused = true;
        GD.Print($"TERMCITY_HERO_CONSTRUCTION_WORKLOAD sites-peak={peakConstructionSites} workers-peak={peakConstructionWorkers}");
        double pending = session.PendingSimulationSeconds;
        await Capture(host, capture is null ? null : Path.ChangeExtension(capture, ".hero.png"));
        session.LeaveHeroControl();
        await Frames(host);
        await Capture(host, capture);
        if (exerciseLoadouts)
            Require(game.Hero!.ShotSequence >= rangedShotsStart + 2,
                "The ranged performance workload must actually release an arrow and cast a fire bolt.");
        var samples = session.HeroAcknowledgementSamples.Order().ToArray();
        var rendered = session.HeroRenderedSamples.Order().ToArray();
        var look = host.HeroLookSamples.Order().ToArray();
        frames.Sort();
        Require(samples.Length >= 30 && frames.Count >= 30, "Hero performance needs enough actual frame/input samples.");
        double ack95 = samples[(int)(samples.Length * .95)], frame95 = frames[(int)(frames.Count * .95)];
        var failures = new List<string>();
        if (ack95 > 100) failures.Add($"Hero acknowledgement p95 {ack95:0.00}ms exceeds 100ms.");
        if (samples[^1] > 250) failures.Add($"Hero acknowledgement worst {samples[^1]:0.00}ms exceeds 250ms.");
        if (frame95 > 33.3) failures.Add($"Hero frame p95 {frame95:0.00}ms exceeds 33.3ms.");
        GD.Print($"TERMCITY_HERO_PERFORMANCE population={game.Stats.Population} enemies={game.Settlement!.Enemies.Count} " +
            $"entry-ready={entryReadyMilliseconds:0.00}ms " +
            $"samples={samples.Length} ack-p95={ack95:0.00}ms ack-worst={samples[^1]:0.00}ms " +
            $"frame-p95={frame95:0.00}ms frame-worst={frames[^1]:0.00}ms frame-worst-at={worstFrameAt:0.000}s " +
            $"backlog-peak={peakBacklog:0.000}s backlog-stop={pending:0.000}s " +
            $"retries={session.RetriedSimulationUpdates} captures={session.SimulationStateCaptures} " +
            $"collision-runtime-worst={host.HeroCollisionPreparationWorstMilliseconds:0.00}ms " +
            $"orc-motion-cold={PerspectiveCity.OrcMotionLoadMilliseconds:0.00}ms " +
            $"collision-packet-version={view.HeroCollisionPacketVersion} " +
            $"ack-budget=100/250ms frame-budget=33.3ms " +
            $"ack-frame-within-budget={ack95 <= 100 && samples[^1] <= 250 && frame95 <= 33.3} " +
            $"graphical={DisplayServer.GetName() != "headless"}");
        if (DisplayServer.GetName() != "headless")
        {
            Require(rendered.Length >= 30 && look.Length >= 30, "Graphical hero timing needs actual rendered look/input samples.");
            if (rendered[(int)(rendered.Length * .95)] > 100)
                failures.Add($"Hero rendered-response p95 {rendered[(int)(rendered.Length * .95)]:0.00}ms exceeds 100ms.");
            if (look[(int)(look.Length * .95)] > 33.3)
                failures.Add($"Hero look p95 {look[(int)(look.Length * .95)]:0.00}ms exceeds 33.3ms.");
            GD.Print($"TERMCITY_HERO_RENDER_LATENCY response-p95={rendered[(int)(rendered.Length * .95)]:0.00}ms " +
                $"look-p95={look[(int)(look.Length * .95)]:0.00}ms response-budget=100ms look-budget=33.3ms");
        }
        GD.Print($"TERMCITY_HERO_ENEMY_HEALTH bars={host.Map.HeroEnemyHealthBarsDrawn} " +
            $"worst-draw={host.Map.HeroEnemyHealthWorstMilliseconds:0.00}ms");
        foreach (var sample in workerSamples.OrderByDescending(s => s.Milliseconds).Take(5))
            GD.Print($"TERMCITY_HERO_WORKER total={sample.Milliseconds:0.00}ms hero-siege={sample.Costs.Siege:0.00}ms " +
                $"day={sample.Costs.Day:0.00}ms analysis={sample.Costs.Analysis:0.00}ms navigation={sample.Costs.Navigation:0.00}ms " +
                $"stats={sample.Costs.StatsAnalysis:0.00}ms services={sample.Costs.ServiceAnalysis:0.00}ms " +
                $"indicators={sample.Costs.IndicatorAnalysis:0.00}ms finance={sample.Costs.FinanceAnalysis:0.00}ms " +
                $"stats-services={sample.Costs.StatsServiceCompute:0.00}ms " +
                $"route-hits={sample.Costs.TravelCacheHits} route-misses={sample.Costs.TravelCacheMisses} " +
                $"route-build={sample.Costs.TravelCacheBuild:0.00}ms route-invalidation={sample.Costs.TravelInvalidation}");
        GD.Print($"TERMCITY_HERO_COLLISION_TOTAL captures={collisionSamples.Count} " +
            $"static-builds={collisionSamples.Sum(s => s.StaticBuilds)} house-builds={collisionSamples.Sum(s => s.HouseBuilds)} " +
            $"ground-builds={collisionSamples.Sum(s => s.GroundBuilds)} " +
            $"gate-generations={collisionSamples.Sum(s => s.GateGenerations)} gate-parts={collisionSamples.Sum(s => s.GateParts)} " +
            $"gate-leaves={collisionSamples.Sum(s => s.GateLeaves)} gate-ms={collisionSamples.Sum(s => s.Gates):0.00} " +
            $"thread-allocated={collisionSamples.Sum(s => s.Allocated)}");
        foreach (var sample in collisionSamples.OrderByDescending(s => s.Total).Take(5))
            GD.Print($"TERMCITY_HERO_COLLISION_COST frame={sample.Frame} version={sample.Version} total={sample.Total:0.00}ms " +
                $"reason={sample.Reason} static-reason={sample.StaticReason} " +
                $"static-builds={sample.StaticBuilds} house-builds={sample.HouseBuilds} ground-builds={sample.GroundBuilds} thread-allocated={sample.Allocated} " +
                $"ground={sample.Ground:0.00}ms parts={sample.Parts:0.00}ms index={sample.Index:0.00}ms " +
                $"ground-chunks={sample.GroundChunks} ground-indexes={sample.GroundIndexes} " +
                $"wall-packets={sample.WallPackets} " +
                $"features={sample.PartStages.Features:0.00}ms walls={sample.PartStages.Walls:0.00}ms " +
                $"bridges={sample.PartStages.Bridges:0.00}ms buildings={sample.PartStages.Buildings:0.00}ms " +
                $"composition={sample.PartStages.Composition:0.00}ms houses={sample.PartStages.Houses:0.00}ms " +
                $"yards={sample.PartStages.Yards:0.00}ms " +
                $"gate-generations={sample.GateGenerations} gate-parts={sample.GateParts} gate-leaves={sample.GateLeaves} gates={sample.Gates:0.00}ms");
        foreach (var sample in hostFrames.OrderByDescending(s => s.Frame).Take(3))
            GD.Print($"TERMCITY_HERO_HOST frame={sample.Frame:0.00}ms preparation={sample.Preparation:0.00}ms " +
                $"simulation={sample.Simulation:0.00}ms animation={sample.Animation:0.00}ms ui={sample.Ui:0.00}ms " +
                $"sync={sample.Sync:0.00}ms renderer={sample.Rendering.Host:0.00}ms " +
                $"actors={sample.Rendering.Actors:0.00}ms walls={sample.Rendering.Walls:0.00}ms " +
                $"walls-regenerated={sample.Rendering.RegeneratedWalls} wall-assembly={sample.Rendering.WallAssembly:0.00}ms " +
                $"wall-pages={sample.Rendering.WallPages:0.00}ms wall-tops={sample.Rendering.WallTops:0.00}ms " +
                $"wall-top-uploads={sample.Rendering.TopWrites} wall-top-upload={sample.Rendering.TopUploads:0.00}ms " +
                $"host-frame={sample.Rendering.Frame} collision-frame={sample.Collision.Frame} collision-version={sample.Collision.Version} " +
                $"collision={sample.Collision.Total:0.00}ms collision-reason={sample.Collision.Reason} " +
                $"render-cpu={sample.Rendering.RenderCpu:0.00}ms render-gpu={sample.Rendering.RenderGpu:0.00}ms " +
                $"setup={sample.Rendering.SetupCpu:0.00}ms allocated={sample.Rendering.Allocated} " +
                $"gc={sample.Rendering.Gen0}/{sample.Rendering.Gen1}/{sample.Rendering.Gen2}");
        if (peakBacklog >= 1) failures.Add($"Hero pending time reached {peakBacklog:0.000}s; budget is less than 1s.");
        GD.Print($"TERMCITY_HERO_BUDGET_RESULT within-budget={failures.Count == 0} failures={failures.Count}");
        if (failures.Count > 0) throw new PerformanceBudgetExceededException(string.Join(" ", failures));
    }

    private static void VerifyActorRigProjection(PerspectiveCity view)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var camera = (Camera3D)typeof(PerspectiveCity).GetField("_camera", flags)!.GetValue(view)!;
        var reuse = typeof(PerspectiveCity).GetMethod("ReuseInvisibleRig", flags)!;
        var transform = camera.GetCameraTransform();
        foreach (var probe in new[] { transform.Origin, transform.Origin + transform.Basis.Z })
        {
            var batches = new Dictionary<int, List<Transform3D>>();
            Require(reuse.Invoke(view, [batches, false, int.MaxValue, 0, probe - Vector3.Up]) is false &&
                batches.Count == 0,
                "Camera-plane and behind-camera rig probes must not project or invent visible rig coordinates.");
        }
        var front = view.ScreenPoint(transform.Origin - transform.Basis.Z * 2);
        Require(float.IsFinite(front.X) && float.IsFinite(front.Y),
            "Valid in-front rig projections must remain finite.");
        GD.Print("TERMCITY_HERO_RIG_PROJECTION on-plane=not-projected behind=not-projected front=finite");
    }

    private static void VerifyHouseWindowRetention(Main host)
    {
        var session = host.Session;
        var game = session.Game;
        var map = game.Map;
        var view = host.Map.Perspective!;
        var plots = map.BuildingFootprints.Values.Where(area =>
            map.BuildingAt(area.X, area.Y)?.StandardHousePilot == true &&
            game.ConstructionAt(new(area.X, area.Y)) is null &&
            area.X >= 32 && area.Right < map.Width - 48 && area.Y >= 24 && area.Bottom < map.Height - 24).ToArray();
        if (plots.Length == 0)
        {
            GD.Print("TERMCITY_HERO_HOUSE_RETENTION applicable=False");
            return;
        }

        var plot = plots[0];
        var position = new System.Numerics.Vector3(plot.X + plot.Width / 2f, game.Hero!.Y, plot.Y + plot.Height / 2f);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var captureKey = typeof(PerspectiveCity).GetField("_heroCollisionKey", flags)!;
        captureKey.SetValue(view, null);
        var first = view.CaptureHeroCollision(session, position);
        var retained = view.HeroHouseCollisionPackets.ToArray();
        var groundPackets = view.HeroGroundChunkPackets.ToArray();
        var house = retained.Single(packet => packet.Area == plot &&
            packet.Doors == map.DoorState(map.Index(plot.X, plot.Y))).World;
        int builds = view.HeroHouseCollisionBuilds;
        var shiftedPosition = position with { X = first.Bounds.Max.X - 1 };
        var shifted = view.CaptureHeroCollision(session, shiftedPosition);
        Require(first.Bounds != shifted.Bounds,
            "The retained-house diagnostic must actually cross a collision capture boundary.");
        var after = view.HeroHouseCollisionPackets.ToArray();
        int groundOverlaps = 0;
        foreach (var before in groundPackets)
        {
            var matches = view.HeroGroundChunkPackets.Where(packet =>
                packet.Chunk == before.Chunk && packet.Clip == before.Clip).ToArray();
            if (matches.Length == 0) continue;
            Require(matches.Any(packet => ReferenceEquals(packet.World, before.World)),
                "Unchanged clipped ground chunks must retain their spatial indexes.");
            groundOverlaps++;
        }
        Require(groundOverlaps > 0, "The shifted ground window must overlap retained indexed chunks.");
        int shiftedBuilds = view.HeroHouseCollisionBuilds - builds;
        int overlaps = 0;
        foreach (var before in retained)
        {
            var matches = after.Where(packet => packet.Area == before.Area && packet.Doors == before.Doors).ToArray();
            if (matches.Length == 0) continue;
            Require(matches.Any(packet => ReferenceEquals(packet.World, before.World)),
                "Changing capture bounds must not re-index an unchanged retained house.");
            overlaps++;
        }
        Require(after.Any(packet => packet.Area == plot && ReferenceEquals(packet.World, house)) && overlaps > 0,
            "The house crossing the prepared-window boundary must retain its complete indexed geometry.");
        var fields = typeof(PerspectiveCity).GetField("_heroHouseCollisions", flags)!;
        if (fields.GetValue(view) is not System.Collections.IDictionary cache)
            throw new InvalidOperationException("The retained-house diagnostic cache is unavailable.");
        if (typeof(PerspectiveCity).GetField("_heroGroundChunks", flags)!.GetValue(view) is not System.Collections.IDictionary groundCache)
            throw new InvalidOperationException("The retained-ground diagnostic cache is unavailable.");
        var groundKey = typeof(PerspectiveCity).GetField("_heroGroundCollisionKey", flags)!;
        var flatGround = view.HeroGroundCollisionReference(session);
        var indexedGround = (TermCity.Core.World.HeroCollisionWorld)typeof(PerspectiveCity)
            .GetField("_heroGroundCollision", flags)!.GetValue(view)!;
        Require(flatGround.TriangleCount == indexedGround.TriangleCount,
            "Chunk composition must retain the original filtered ground triangle count.");
        foreach (float z in new[] { shifted.Bounds.Min.Z - .5f, shifted.Bounds.Min.Z, position.Z, shifted.Bounds.Max.Z, shifted.Bounds.Max.Z + .5f })
            foreach (float x in new[] { shifted.Bounds.Min.X - .5f, shifted.Bounds.Min.X, shiftedPosition.X, shifted.Bounds.Max.X, shifted.Bounds.Max.X + .5f })
            {
                var feet = new System.Numerics.Vector3(x, game.Hero.Y, z);
                var end = feet + new System.Numerics.Vector3(.2f, -4, .3f);
                Require(flatGround.Move(feet, new(.2f, -.1f, .3f), HeroState.Radius, HeroState.Height) ==
                    indexedGround.Move(feet, new(.2f, -.1f, .3f), HeroState.Radius, HeroState.Height) &&
                    flatGround.Obstructed(feet, end) == indexedGround.Obstructed(feet, end) &&
                    flatGround.SweepProjectile(feet, end, .05f, out float a) ==
                        indexedGround.SweepProjectile(feet, end, .05f, out float b) && a == b,
                    "Ground chunks must preserve monolithic query order and outside-window projectile policy.");
            }
        cache.Clear();
        groundCache.Clear();
        groundKey.SetValue(view, null);
        captureKey.SetValue(view, null);
        var rebuilt = view.CaptureHeroCollision(session, shiftedPosition);
        Require(shifted.TriangleCount == rebuilt.TriangleCount,
            "A shifted retained-house packet must match a cold full-detail rebuild.");
        for (int z = plot.Y - 1; z <= plot.Bottom + 1; z++)
            for (int x = plot.X - 1; x <= plot.Right + 1; x++)
            {
                var feet = new System.Numerics.Vector3(x + .5f, house.Bounds.Min.Y + .01f, z + .5f);
                Require(shifted.Contains(feet, HeroState.Radius, HeroState.Height) ==
                    rebuilt.Contains(feet, HeroState.Radius, HeroState.Height) &&
                    shifted.Move(feet, new(.3f, -.01f, .2f), HeroState.Radius, HeroState.Height) ==
                    rebuilt.Move(feet, new(.3f, -.01f, .2f), HeroState.Radius, HeroState.Height),
                    "Full-house foundations and collision must not depend on the first capture window.");
                var eye = feet with { Y = house.Bounds.Max.Y + 1 };
                Require(shifted.TryGround(eye, house.Bounds.Max.Y - house.Bounds.Min.Y + 2, out var a, out var an) ==
                    rebuilt.TryGround(eye, house.Bounds.Max.Y - house.Bounds.Min.Y + 2, out var b, out var bn) && a == b && an == bn,
                    "Retained roofs and overhangs must preserve exact support across capture boundaries.");
            }
        Require(first.Bounds != rebuilt.Bounds && house.Ready,
            "A later composition must not mutate the previously published window or house packet.");
        GD.Print($"TERMCITY_HERO_HOUSE_RETENTION applicable=True overlaps={overlaps} overlap-rebuilds=0 " +
            $"house-builds-at-shift={shiftedBuilds} " +
            "full-house=True cold-rebuild=equivalent old-packet=independent");
        GD.Print($"TERMCITY_HERO_GROUND_CHUNKS overlaps={groundOverlaps} identity=retained " +
            "clipped=True monolithic-queries=equivalent cold-rebuild=equivalent");
        cache.Clear();
        groundCache.Clear();
        groundKey.SetValue(view, null);
        captureKey.SetValue(view, null);
        view.CaptureHeroCollision(session, game.Hero.Position);
    }

    private static void VerifyGroundRetention(Main host)
    {
        var session = host.Session;
        var game = session.Game;
        var map = game.Map;
        var view = host.Map.Perspective!;
        var wall = game.Settlement!.Walls.First(w => !w.IsGateWing && !w.IsGate && w.Health > 0);
        var position = new System.Numerics.Vector3(wall.Center.X, game.Hero!.Y, wall.Center.Y);
        var original = view.CaptureHeroCollision(session, position);
        int groundBuilds = view.HeroGroundCollisionBuilds;
        double health = wall.Health;
        var healthProperty = typeof(WallComponent).GetProperty(nameof(WallComponent.Health))!;
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var notify = typeof(CityGame).GetMethod("Notify", flags)!;
        var groundField = typeof(PerspectiveCity).GetField("_heroGroundCollision", flags)!;
        var dynamicField = typeof(PerspectiveCity).GetField("_heroDynamicCollision", flags)!;
        var indexedGround = groundField.GetValue(view);
        var indexedDynamic = dynamicField.GetValue(view);
        var wallPackets = view.HeroWallCollisionPackets.ToArray();
        var roadCells = new List<TermCity.Core.Util.Pos>();
        try
        {
            healthProperty.SetValue(wall, health == wall.MaxHealth ? health * .99 : wall.MaxHealth);
            int staticBuilds = view.HeroStaticCollisionBuilds;
            view.CaptureHeroCollision(session, position);
            Require(view.HeroStaticCollisionBuilds > staticBuilds && view.HeroGroundCollisionBuilds == groundBuilds,
                "Wall geometry changes must rebuild wall collision without rebuilding indexed terrain.");
            Require(ReferenceEquals(indexedGround, groundField.GetValue(view)) &&
                ReferenceEquals(indexedDynamic, dynamicField.GetValue(view)),
                "A damaged wall must not reconstruct the retained ground or unrelated building/yard indexes.");
            int retainedWalls = 0;
            foreach (var before in wallPackets.Where(packet => packet.Id != wall.Id))
                foreach (var after in view.HeroWallCollisionPackets.Where(packet =>
                    packet.Id == before.Id && packet.Clip == before.Clip))
                {
                    Require(ReferenceEquals(before.World, after.World),
                        "A damaged wall must not re-index its unchanged neighbors.");
                    retainedWalls++;
                }
            Require(retainedWalls > 0, "The wall-retention fixture must cover unchanged neighboring walls.");
            VerifyStaticComposition(view, session, position);
            GD.Print($"TERMCITY_HERO_WALL_RETENTION neighbors={retainedWalls} ground=identical dynamic=identical " +
                "box-first=True monolithic-queries=equivalent old-packets=independent");
            healthProperty.SetValue(wall, health);
            notify.Invoke(game, [true, false, true]);
            view.CaptureHeroCollision(session, position);
            Require(view.HeroGroundCollisionBuilds == groundBuilds,
                "A new navigation/network object with unchanged road curves must retain indexed ground.");

            for (int y = (int)original.Bounds.Min.Z + 3; y < original.Bounds.Max.Z - 3 && roadCells.Count == 0; y++)
                for (int x = (int)original.Bounds.Min.X + 3; x < original.Bounds.Max.X - 5 && roadCells.Count == 0; x++)
                    if (Enumerable.Range(0, 3).All(i => map.TerrainAt(x + i, y).Buildable &&
                        !map.HasRoad(x + i, y) && map.BuildingAt(x + i, y) is null))
                        roadCells.AddRange(Enumerable.Range(0, 3).Select(i => new TermCity.Core.Util.Pos(x + i, y)));
            Require(roadCells.Count == 3, "Ground invalidation needs an actual dry, unoccupied road fixture.");
            foreach (var cell in roadCells) map.SetRoad(cell.X, cell.Y, true);
            notify.Invoke(game, [true, false, true]);
            view.CaptureHeroCollision(session, position);
            Require(view.HeroGroundCollisionBuilds == groundBuilds + 1,
                "Adding actual road curves must rebuild the exact ground/road/bank packet.");
            var wider = map.Content.Roads.First(type => type.WidthCells > map.Content.Roads.Default.WidthCells);
            foreach (var cell in roadCells) map.SetRoad(cell.X, cell.Y, wider);
            notify.Invoke(game, [true, false, true]);
            view.CaptureHeroCollision(session, position);
            Require(view.HeroGroundCollisionBuilds == groundBuilds + 2,
                "Road width/type changes must invalidate road shoulders and terrain cut grades.");
        }
        finally
        {
            healthProperty.SetValue(wall, health);
            foreach (var cell in roadCells) map.SetRoad(cell.X, cell.Y, false);
            notify.Invoke(game, [true, false, true]);
        }
        view.CaptureHeroCollision(session, position);
        typeof(PerspectiveCity).GetField("_heroGroundCollisionKey", flags)!.SetValue(view, null);
        typeof(PerspectiveCity).GetField("_heroCollisionKey", flags)!.SetValue(view, null);
        var rebuilt = view.CaptureHeroCollision(session, position);
        Require(original.TriangleCount == rebuilt.TriangleCount,
            "Retained and fully rebuilt native packets must contain identical full-detail geometry.");
        for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
            {
                var feet = position + new System.Numerics.Vector3(x, 0, z);
                Require(original.Contains(feet, HeroState.Radius, HeroState.Height) ==
                    rebuilt.Contains(feet, HeroState.Radius, HeroState.Height) &&
                    original.Move(feet, new(.3f, -.01f, .2f), HeroState.Radius, HeroState.Height) ==
                    rebuilt.Move(feet, new(.3f, -.01f, .2f), HeroState.Radius, HeroState.Height),
                    "Previously published native collision must retain its exact clearance and movement after cache updates.");
                Require(original.TryGround(feet + System.Numerics.Vector3.UnitY * 5, 6, out var a, out var an) ==
                    rebuilt.TryGround(feet + System.Numerics.Vector3.UnitY * 5, 6, out var b, out var bn) && a == b && an == bn,
                    "Retained native terrain must preserve exact support points and query ordering.");
            }
        GD.Print("TERMCITY_HERO_GROUND_RETENTION wall=retained network=retained road-add=invalidated road-width=invalidated native-rebuild=equivalent old-packet=independent");
        view.CaptureHeroCollision(session, game.Hero.Position);
    }

    private static void VerifyStaticComposition(PerspectiveCity view, TermCity.Core.Session.GameSession session,
        System.Numerics.Vector3 position)
    {
        var game = session.Game;
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var staticField = typeof(PerspectiveCity).GetField("_heroStaticCollision", flags)!;
        var packet = (TermCity.Core.World.HeroCollisionWorld)staticField.GetValue(view)!;
        var type = typeof(TermCity.Core.World.HeroCollisionWorld);
        var boxAt = type.GetMethod("BoxAt", flags)!.CreateDelegate<Func<int, TermCity.Core.World.HeroCollisionBox>>(packet);
        var triangleAt = type.GetMethod("TriangleAt", flags)!.CreateDelegate<Func<int, TermCity.Core.World.HeroCollisionTriangle>>(packet);
        var isBoxFace = type.GetMethod("IsBoxFace", flags)!.CreateDelegate<Func<int, bool>>(packet);
        int boxCount = (int)type.GetProperty("BoxCount", flags)!.GetValue(packet)!;
        var flat = new TermCity.Core.World.HeroCollisionWorld(packet.Bounds,
            Enumerable.Range(0, packet.TriangleCount).Where(index => !isBoxFace(index)).Select(triangleAt),
            Enumerable.Range(0, boxCount).Select(boxAt));
        if (typeof(PerspectiveCity).GetField("_heroWallCollisions", flags)!.GetValue(view) is not System.Collections.IDictionary wallCache)
            throw new InvalidOperationException("The retained-wall diagnostic cache is unavailable.");
        wallCache.Clear();
        typeof(PerspectiveCity).GetField("_heroStaticCollisionKey", flags)!.SetValue(view, null);
        typeof(PerspectiveCity).GetField("_heroCollisionKey", flags)!.SetValue(view, null);
        view.CaptureHeroCollision(session, position);
        var cold = (TermCity.Core.World.HeroCollisionWorld)staticField.GetValue(view)!;
        Require(packet.TriangleCount == flat.TriangleCount && packet.TriangleCount == cold.TriangleCount,
            "Wall composition must preserve monolithic and cold-rebuilt triangle counts.");
        var points = game.Settlement!.Walls.Where(wall =>
            wall.Center.X >= packet.Bounds.Min.X && wall.Center.X <= packet.Bounds.Max.X &&
            wall.Center.Y >= packet.Bounds.Min.Z && wall.Center.Y <= packet.Bounds.Max.Z)
            .Select(wall => new System.Numerics.Vector3(wall.Center.X,
                WallDamageLayout.GroundHeight(wall, game.Map) + .05f, wall.Center.Y))
            .Concat([position, packet.Bounds.Min + new System.Numerics.Vector3(-.2f, 256, -.2f),
                packet.Bounds.Max - new System.Numerics.Vector3(-.2f, 1024, -.2f)]);
        foreach (var reference in new[] { flat, cold })
            foreach (var feet in points)
            {
                var delta = new System.Numerics.Vector3(.2f, -.1f, .3f);
                var end = feet + new System.Numerics.Vector3(.6f, 2, .4f);
                Require(packet.Contains(feet, HeroState.Radius, HeroState.Height) ==
                    reference.Contains(feet, HeroState.Radius, HeroState.Height) &&
                    packet.Move(feet, delta, HeroState.Radius, HeroState.Height) ==
                    reference.Move(feet, delta, HeroState.Radius, HeroState.Height) &&
                    packet.Obstructed(feet, end) == reference.Obstructed(feet, end) &&
                    packet.SweepProjectile(feet, end, .05f, out float a) ==
                    reference.SweepProjectile(feet, end, .05f, out float b) && a == b &&
                    packet.TryGround(feet + System.Numerics.Vector3.UnitY * 12, 14, out var ag, out var an) ==
                    reference.TryGround(feet + System.Numerics.Vector3.UnitY * 12, 14, out var bg, out var bn) && ag == bg && an == bn,
                    "Retained walls must preserve cold-rebuilt and box-first monolithic movement, support and projectile semantics.");
            }
    }
}
