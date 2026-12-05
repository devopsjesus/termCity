using System.Diagnostics;
using Godot;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using static TermCity.GodotApp.SettlementSmoke;

namespace TermCity.GodotApp;

internal static class ResidenceSmoke
{
    internal static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        game.Paused = true;
        host.SetProcess(false);
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            session.UpdateResponsive(0);
            await Task.Delay(1);
        }
        session.ClosePrompt();
        Require(game.DebugRemoveGoblins().Success, "Residence validation needs a peaceful construction site.");
        host.Map.SetPerspective(true);
        for (int day = 0; day < 14 && game.ResidentialConstruction.Count == 0; day++) game.AdvanceDay();
        Require(game.ResidentialConstruction.Count > 0, "Normal residential growth must start a construction site.");
        var site = game.ResidentialConstruction.Values.First();
        var hero = game.Hero!;
        session.SetZoom(0);
        session.CenterOn(new(site.Area.X + site.Area.Width / 2, site.Area.Y + site.Area.Height / 2));
        await Frames(host);
        var view = host.Map.Perspective!;
        var stages = new HashSet<int>();
        var counts = new List<int>();
        while (game.ConstructionAt(site.Anchor) is { } current)
        {
            if (stages.Add(current.Step))
            {
                await Show();
                var geometry = view.BuildingGeometry.Where(part => part.Anchor == site.Anchor).ToArray();
                Require(geometry.Length > 0, $"Construction step {current.Step} must have physical visible geometry.");
                counts.Add(geometry.Length);
                Require(game.Map.HouseholdAt(site.Anchor.X, site.Anchor.Y).IsEmpty,
                    "Residents cannot move in during construction.");
                var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
                Require(restored.ConstructionAt(site.Anchor) == current, "Construction must round-trip at every stage.");
                await Capture(host, Variant($"stage-{current.Step}"));
                var packet = view.CaptureHeroCollision(session, hero.Position);
                Require(packet.Ready, "Each stage must provide a ready canonical collision packet.");
                session.SetHeroCollision(packet);
                Require(view.ConstructionWorkersDrawn > 0 && view.ConstructionWorkersDrawn <= 8,
                    "Visible construction must show a bounded crew.");
                if (current.Step == 3)
                {
                    var window = host.GetWindow();
                    var originalSize = window.Size;
                    try
                    {
                        window.Size = new(960, 800);
                        session.ShowBuildingStatus(site.Anchor);
                        await Frames(host);
                        await Capture(host, Variant("construction-status-narrow"));
                    }
                    finally
                    {
                        session.ClosePrompt();
                        window.Size = originalSize;
                    }
                    await Show();
                    int builds = view.GeometryBuilds;
                    var owners = view.CaptureCurrentOwnershipCache();
                    game.Paused = false;
                    game.Update(.25);
                    game.Paused = true;
                    await Show();
                    Require(view.GeometryBuilds == builds && view.ChangedOwnershipChunks(owners) == 0,
                        "A progress/tool-pose update must reuse every static ownership chunk.");
                    if (DisplayServer.GetName() != "headless") await ProfileConstruction();
                }
            }
            game.AdvanceDay();
        }
        Require(stages.Count >= 9 && counts.Max() > counts.Min() * 2,
            "Construction must progress through distinct foundation, frame, wall and roof geometry.");
        Require(game.Map.HouseholdAt(site.Anchor.X, site.Anchor.Y).Total > 0,
            $"Eligible households must arrive only after construction completes: " +
            $"served={game.Map.BuildingIsServed(game.Map.Index(site.Anchor.X, site.Anchor.Y), game.Network.IsServed)} " +
            $"eligible={site.Area.Cells().All(p => game.Settlement!.AcceptsArrivals(game, p))} " +
            $"report={game.LastReport?.NewHouseholds}.");
        await Show();
        foreach (float rotation in new[] { 0f, 90f, 180f, 270f })
        {
            view.Rotate(rotation - view.Azimuth);
            await Show();
            var roof = view.BuildingGeometry.Where(part => part.Anchor == site.Anchor)
                .OrderByDescending(part => part.Bounds.End.Y).First().Bounds;
            var point = view.ScreenPoint(new(roof.GetCenter().X, roof.End.Y, roof.GetCenter().Z));
            Require(view.PickBuilding(point, out var owner) && owner == site.Anchor,
                "The visible residence roof must pick its owner at every rotation.");
            await Capture(host, Variant($"rotation-{rotation}"));
        }
        session.SetZoom(-1);
        await Show();
        session.SetZoom(1);
        await Show();
        session.SelectHero(center: false);
        session.SetHeroCollision(view.CaptureHeroCollision(session, hero.Position));
        Require(session.ToggleHeroControl(), "Residence close-up must use the hero projection and environment.");
        await Show();
        var camera = Descendants(view).OfType<Camera3D>().Single();
        var location = BuildingEntranceLayout.Center(game.Map, site.Area,
            game.Map.BuildingAt(site.Anchor.X, site.Anchor.Y)!);
        if (Variant("eye-level") is { } eyeCapture)
        {
            var study = new Camera3D
            {
                Projection = Camera3D.ProjectionType.Perspective, Fov = camera.Fov,
                Near = camera.Near, Far = camera.Far, Environment = camera.Environment,
                Position = new(location.X, location.Y + HeroState.Height * .9f, site.Area.Bottom + 2.5f),
            };
            camera.GetParent().AddChild(study);
            try
            {
                study.LookAt(new(location.X, location.Y + 1.2f, location.Z), Vector3.Up);
                study.MakeCurrent();
                await Frames(host);
                RenderingServer.ForceDraw();
                using var eyeImage = study.GetViewport().GetTexture().GetImage();
                Require(eyeImage.SavePng(eyeCapture) == Error.Ok,
                    "The residence eye-level study must save its actual rendered pixels.");
            }
            finally
            {
                study.Free();
                camera.MakeCurrent();
            }
        }
        session.LeaveHeroControl();
        await Show();
        await Capture(host, capture);
        GD.Print($"TERMCITY_RESIDENCE_STAGES steps={stages.Count} min-parts={counts.Min()} max-parts={counts.Max()} " +
            $"workers-max=8 rotations=4 save=all-stages occupancy=completion progress-only-static-reuse=True native={DisplayServer.GetName() != "headless"}");

        async Task Show()
        {
            view = host.Map.Perspective!;
            view.Sync(session, host.Map.Size);
            await view.AwaitFootpathMesh();
            await view.AwaitCachePreparation();
            await Frames(host);
        }

        async Task ProfileConstruction()
        {
            var samples = new List<double>();
            int sites = game.ResidentialConstruction.Count, workers = 0;
            game.Speed = GameSpeed.Slow;
            game.Paused = false;
            host.SetProcess(true);
            long previous = Stopwatch.GetTimestamp();
            var watch = Stopwatch.StartNew();
            try
            {
                while (watch.Elapsed.TotalSeconds < 4)
                {
                    await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    long now = Stopwatch.GetTimestamp();
                    samples.Add(Stopwatch.GetElapsedTime(previous, now).TotalMilliseconds);
                    previous = now;
                    sites = Math.Max(sites, game.ResidentialConstruction.Count);
                    workers = Math.Max(workers, view.ConstructionWorkersDrawn);
                }
            }
            finally
            {
                game.Paused = true;
                host.SetProcess(false);
            }
            var drain = Stopwatch.StartNew();
            while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
            {
                Require(drain.Elapsed.TotalSeconds < 30, "Construction profiling publications did not drain.");
                session.UpdateResponsive(0);
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            samples.Sort();
            double p90 = samples[(int)((samples.Count - 1) * .9)];
            GD.Print($"TERMCITY_CONSTRUCTION_PERFORMANCE sites-peak={sites} workers-peak={workers} " +
                $"frame-p90={p90:0.00}ms worst={samples[^1]:0.00}ms budget=60ms population={game.Stats.Population} " +
                "simulation=normal-worker graphical=True mature-city=False");
            Require(sites > 0 && workers > 0 && workers <= 8 && p90 < 60,
                "Live construction must animate visible crews within the existing RTS frame budget.");
        }

        string? Variant(string suffix) => capture is null ? null :
            Path.Combine(Path.GetDirectoryName(capture)!, Path.GetFileNameWithoutExtension(capture) + "." + suffix + ".png");
    }
}
