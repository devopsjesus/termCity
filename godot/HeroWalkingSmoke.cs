using System.Diagnostics;
using Godot;
using TermCity.Core.Simulation;
using static TermCity.GodotApp.SettlementSmoke;

namespace TermCity.GodotApp;

internal static class HeroWalkingSmoke
{
    internal static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        game.ProfileUpdates = true;
        game.Paused = true;
        session.ClosePrompt();
        host.Map.SetPerspective(true);
        session.SelectHero();
        session.SetZoom(0);
        await Frames(host);
        var view = host.Map.Perspective!;
        session.SetHeroCollision(view.CaptureHeroCollision(session, game.Hero!.Position));
        Require(session.ToggleHeroControl(), "Walking diagnosis needs actual hero control.");
        game.Paused = false;
        await Frames(host);
        var ready = Stopwatch.StartNew();
        while (host.HeroPreparing)
        {
            Require(ready.Elapsed.TotalSeconds < 30, "Walking diagnosis did not prepare.");
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        var camera = Descendants(view).OfType<Camera3D>().Single(c => c.Current);
        var samples = new List<(double Frame, float Camera, float Authority, long Ticks, double Worker)>();
        long previousTime = Stopwatch.GetTimestamp(), previousTick = game.Hero.Tick;
        var previousCamera = camera.GlobalPosition;
        var previousHero = game.Hero.Position;
        long groundUploads = view.GroundUploadBytes, objectUploads = view.ObjectUploadBytes;
        int builds = view.GeometryBuilds;
        for (int frame = 0; frame < 600; frame++)
        {
            bool left = frame / 90 % 2 == 0;
            host._Input(new InputEventKey { Keycode = Key.A, PhysicalKeycode = Key.A, Pressed = left });
            host._Input(new InputEventKey { Keycode = Key.D, PhysicalKeycode = Key.D, Pressed = !left });
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            if (DisplayServer.GetName() != "headless")
                await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            long now = Stopwatch.GetTimestamp();
            var current = camera.GlobalPosition;
            var hero = game.Hero!;
            if (frame % 90 is >= 15 and < 75)
            {
                samples.Add((Stopwatch.GetElapsedTime(previousTime, now).TotalMilliseconds,
                    new Vector2(current.X - previousCamera.X, current.Z - previousCamera.Z).Length(),
                    new Vector2(hero.X - previousHero.X, hero.Z - previousHero.Z).Length(),
                    hero.Tick - previousTick, session.LastBackgroundSimulationMilliseconds));
                if (frame % 30 == 0) HeroSmoke.VerifyShieldPresentation(host);
            }
            previousTime = now;
            previousCamera = current;
            previousHero = hero.Position;
            previousTick = hero.Tick;
        }
        host._Input(new InputEventKey { Keycode = Key.A, PhysicalKeycode = Key.A, Pressed = false });
        host._Input(new InputEventKey { Keycode = Key.D, PhysicalKeycode = Key.D, Pressed = false });
        game.Paused = true;
        Require(samples.Sum(s => s.Authority) > 5, "The camera test must actually walk over clear ground.");
        double Percentile(IEnumerable<double> values) => values.Order().ElementAt((int)(samples.Count * .95));
        int held = samples.Count(s => s.Camera < .00001f);
        int jumps = samples.Count(s => s.Camera > 2.5 * s.Frame / 1000 * 1.6);
        GD.Print($"TERMCITY_HERO_WALK mode={view.QuaterniusHouseMode} samples={samples.Count} " +
            $"distance={samples.Sum(s => s.Authority):0.000} frame-p95={Percentile(samples.Select(s => s.Frame)):0.00}ms " +
            $"frame-worst={samples.Max(s => s.Frame):0.00}ms camera-held={held} over-nominal-steps={jumps} " +
            $"camera-max-step={samples.Max(s => s.Camera):0.00000} authority-held={samples.Count(s => s.Authority < .00001f)} " +
            $"tick-max-batch={samples.Max(s => s.Ticks)} worker-p95={Percentile(samples.Select(s => s.Worker)):0.00}ms " +
            $"worker-worst={samples.Max(s => s.Worker):0.00}ms collision-worst={host.HeroCollisionPreparationWorstMilliseconds:0.00}ms " +
            $"static-builds={view.GeometryBuilds - builds} ground-upload-bytes={view.GroundUploadBytes - groundUploads} " +
            $"object-upload-bytes={view.ObjectUploadBytes - objectUploads} backlog={session.PendingSimulationSeconds:0.000}");
        Require(held <= 1 && samples.Max(s => s.Camera) < .15f &&
            Percentile(samples.Select(s => s.Frame)) < 33.3,
            $"Walking view must remain continuous: held={held}, maximum step={samples.Max(s => s.Camera):0.000}.");
        if (capture is not null) await Capture(host, capture);
    }
}
