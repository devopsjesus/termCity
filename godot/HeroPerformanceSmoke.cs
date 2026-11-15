using System.Diagnostics;
using Godot;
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
        Require(session.ToggleHeroControl(), "The populated founder must be possessable.");
        var entry = Stopwatch.StartNew();
        await Frames(host);
        while (host.HeroPreparing)
        {
            Require(entry.Elapsed.TotalSeconds < 30, $"First-person preparation did not finish: {host.HeroPreparationStatus}");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        double entryReadyMilliseconds = entry.Elapsed.TotalMilliseconds;
        game.Paused = false;
        long rangedShotsStart = game.Hero!.ShotSequence;
        var frames = new List<double>();
        var hostFrames = new List<(double Frame, double Preparation, double Simulation, double Animation, double Ui,
            double Sync, PerspectiveCity.FrameTimings Rendering)>();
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
                view.ReadFrameTimings(host.GetViewport())));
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
        foreach (var sample in workerSamples.OrderByDescending(s => s.Milliseconds).Take(5))
            GD.Print($"TERMCITY_HERO_WORKER total={sample.Milliseconds:0.00}ms hero-siege={sample.Costs.Siege:0.00}ms " +
                $"day={sample.Costs.Day:0.00}ms analysis={sample.Costs.Analysis:0.00}ms navigation={sample.Costs.Navigation:0.00}ms");
        foreach (var sample in hostFrames.OrderByDescending(s => s.Frame).Take(3))
            GD.Print($"TERMCITY_HERO_HOST frame={sample.Frame:0.00}ms preparation={sample.Preparation:0.00}ms " +
                $"simulation={sample.Simulation:0.00}ms animation={sample.Animation:0.00}ms ui={sample.Ui:0.00}ms " +
                $"sync={sample.Sync:0.00}ms renderer={sample.Rendering.Host:0.00}ms " +
                $"actors={sample.Rendering.Actors:0.00}ms walls={sample.Rendering.Walls:0.00}ms " +
                $"render-cpu={sample.Rendering.RenderCpu:0.00}ms render-gpu={sample.Rendering.RenderGpu:0.00}ms " +
                $"setup={sample.Rendering.SetupCpu:0.00}ms allocated={sample.Rendering.Allocated} " +
                $"gc={sample.Rendering.Gen0}/{sample.Rendering.Gen1}/{sample.Rendering.Gen2}");
        if (peakBacklog >= 1) failures.Add($"Hero pending time reached {peakBacklog:0.000}s; budget is less than 1s.");
        GD.Print($"TERMCITY_HERO_BUDGET_RESULT within-budget={failures.Count == 0} failures={failures.Count}");
        if (failures.Count > 0) throw new PerformanceBudgetExceededException(string.Join(" ", failures));
    }
}
