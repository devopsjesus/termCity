using System.Diagnostics;
using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using static TermCity.GodotApp.SettlementSmoke;

namespace TermCity.GodotApp;

internal static class BuildingMeshSmoke
{
    internal static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        game.Paused = true;
        var map = game.Map;
        var home = map.Content.Buildings.Get("Timber Home");
        var appearance = HouseAppearance.At(home, 20, 20);
        int placed = 0;
        for (int y = 12; y + 12 < map.Height; y += 16)
            for (int x = 12; x + 12 < map.Width; x += 16)
            {
                var candidates = new CellRect(x, y, 16 - home.Width, 16 - home.Height).Cells()
                    .Where(cell => HouseAppearance.At(home, cell.X, cell.Y) == appearance).ToArray();
                if (candidates.Length == 0) continue;
                var anchor = candidates[0];
                var area = new CellRect(anchor.X, anchor.Y, home.Width, home.Height);
                foreach (var cell in area.Cells())
                {
                    map.ClearCell(cell.X, cell.Y);
                    map.SetTerrain(cell.X, cell.Y, map.Content.Terrains.Base);
                }
                map.SetBuildingFootprint(home, area);
                map.BuildingRotations[map.Index(anchor.X, anchor.Y)] = placed++ % 4;
            }
        Require(placed >= 16, "The mesh fixture needs at least sixteen full-size homes.");
        game.Touch();
        long allocated = GC.GetTotalAllocatedBytes();
        var collections = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
        var watch = Stopwatch.StartNew();
        PerformanceBudgetExceededException? budgetFailure = null;
        try { await PerspectivePerformanceSmoke.Run(host, capture); }
        catch (PerformanceBudgetExceededException error)
        {
            GD.Print($"TERMCITY_BUILDING_MESH_BUDGET_FAILURE {error.Message}");
            budgetFailure = error;
        }
        var view = host.Map.Perspective!;
        using var process = Process.GetCurrentProcess();
        GD.Print($"TERMCITY_BUILDING_MESH_ROUTE homes={placed} enabled={view.BakedBuildingMeshes} " +
            $"elapsed={watch.Elapsed.TotalMilliseconds:0.0}ms allocated={GC.GetTotalAllocatedBytes() - allocated} " +
            $"gc0={GC.CollectionCount(0) - collections[0]} gc1={GC.CollectionCount(1) - collections[1]} " +
            $"gc2={GC.CollectionCount(2) - collections[2]} cpu-cache={view.CpuCacheBytes} " +
            $"encoded={view.ObjectEncodedCacheBytes} instance-resident={view.ObjectResidentBufferBytes} " +
            $"instance-uploads={view.ObjectUploadBytes} roof-uploads={view.ObjectRoofUploadBytes} " +
            $"mesh-bytes={view.BuildingMeshBytes} driver-video={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed)} " +
            $"working-set={process.WorkingSet64}");
        view.ValidateBuildingMeshGeometry(session);
        view.ValidateObjectBuffers();
        view.ValidateObjectPoolNodeReuse();
        view.ValidateTimberDetailConstruction(session);
        var center = new Pos(map.Width / 2, map.Height / 2);
        session.SetZoom(0);
        session.CenterOn(center);
        await Show();
        var destination = view.CaptureNativeDestination();
        await Jump(new(map.Width * 4 / 5, map.Height * 4 / 5), "outbound");
        long uploads = view.ObjectUploadBytes, groundUploads = view.GroundUploadBytes;
        await Jump(center, "return");
        view.ValidateNativeDestinationReuse(destination);
        GD.Print($"TERMCITY_BUILDING_MESH_RETURN_OK resource-identity=retained destination-uploads=0 " +
            $"all-object-upload-bytes={view.ObjectUploadBytes - uploads} all-ground-upload-bytes={view.GroundUploadBytes - groundUploads}");
        foreach (double zoom in new[] { 0d, -2d, 1d })
        {
            session.SetZoom(zoom);
            session.CenterOn(new(map.Width / 2, map.Height / 2));
            await Show();
            view.ValidateBuildingMeshGeometry(session);
            foreach (float rotation in new[] { 0f, 90f, 180f, 270f })
            {
                view.Rotate(rotation - view.Azimuth);
                await Show();
                var candidates = view.BuildingGeometry
                    .Where(part => map.BuildingAt(part.Anchor.X, part.Anchor.Y)?.Name == "Timber Home")
                    .GroupBy(part => part.Anchor).OrderBy(group =>
                        Math.Abs(group.Key.X - map.Width / 2) + Math.Abs(group.Key.Y - map.Height / 2)).Take(4).ToArray();
                Require(candidates.Length > 0, "Picking needs visible representative homes.");
                foreach (var group in candidates)
                {
                    var roof = group.OrderByDescending(part => part.Bounds.End.Y).First().Bounds;
                    var pointer = view.ScreenPoint(new(roof.GetCenter().X, roof.End.Y, roof.GetCenter().Z));
                    Require(view.PickBuilding(pointer, out var owner) && owner == group.Key,
                        $"A visible roof/overhang must pick its frontmost owner at zoom {zoom}, rotation {rotation}.");
                }
            }
            if (zoom == 0)
            {
                var owner = view.BuildingGeometry.Select(part => part.Anchor).Distinct()
                    .Where(anchor => map.BuildingAt(anchor.X, anchor.Y)?.Name == "Timber Home")
                    .OrderBy(anchor => Math.Abs(anchor.X - map.Width / 2) + Math.Abs(anchor.Y - map.Height / 2)).First();
                var roof = view.BuildingGeometry.Where(part => part.Anchor == owner &&
                    part.Bounds.Size.X > WorldScale.HumanRadius * 3 && part.Bounds.Size.Z > WorldScale.HumanRadius * 3)
                    .OrderByDescending(part => part.Bounds.End.Y).First().Bounds;
                var feet = new System.Numerics.Vector3(roof.GetCenter().X, roof.End.Y + .25f, roof.GetCenter().Z);
                var packet = view.CaptureHeroCollision(session, feet);
                Require(packet.Ready, "Baked buildings must retain ready immutable worker collision.");
                var supported = packet.Move(feet, new(0, -.5f, 0), WorldScale.HumanRadius, WorldScale.HumanHeight);
                Require(supported.Grounded, "The original usable roof must still support the hero.");
                Require(packet.SweepProjectile(feet, feet - System.Numerics.Vector3.UnitY * 2, .02f, out _),
                    "Projectiles must hit the original exterior roof geometry.");
                GD.Print("TERMCITY_BUILDING_MESH_COLLISION_OK roof-support=True projectile=True packet=authoritative");
            }
        }
        var variants = new[]
        {
            new CellRect(map.Width / 2 - 12, map.Height / 2 - 12, 1, 1),
            new CellRect(map.Width / 2 + 4, map.Height / 2 - 12, 3, 5),
            new CellRect(map.Width / 2 - 12, map.Height / 2 + 4, 5, 3),
            new CellRect(map.Width / 2 + 4, map.Height / 2 + 4, home.Width, home.Height),
        };
        var beforeEdit = view.CaptureCurrentOwnershipCache();
        for (int i = 0; i < variants.Length; i++)
        {
            var area = variants[i];
            foreach (var cell in area.Cells()) map.ClearCell(cell.X, cell.Y);
            map.SetBuildingFootprint(home, area);
            map.BuildingRotations[map.Index(area.X, area.Y)] = i;
        }
        game.Touch();
        await Show();
        view.ValidateBuildingMeshGeometry(session);
        Require(view.ChangedOwnershipChunks(beforeEdit) <= 16,
            "Legacy/rotated plot changes must invalidate only their bounded ownership neighborhood.");
        GD.Print("TERMCITY_BUILDING_MESH_VARIANTS_OK legacy=True rectangular=True rotations=4 local-edit=bounded");
        if (view.TimberDetails != TimberDetailMode.Off)
        {
            var representatives = map.BuildingFootprints.Values
                .Where(area => map.BuildingAt(area.X, area.Y)?.Name == "Timber Home")
                .GroupBy(area => TimberHomeArtwork.VariantAt(new(area.X, area.Y)))
                .Select(group => group.OrderBy(area =>
                    Math.Abs(area.X - map.Width / 2) + Math.Abs(area.Y - map.Height / 2)).First()).ToArray();
            Require(representatives.Length == 3, "The pilot must display all three deterministic detail kits.");
            foreach (var area in representatives)
            {
                var anchor = new Pos(area.X, area.Y);
                session.SetZoom(1);
                session.ClearSelection();
                session.CenterOn(new(area.X + area.Width / 2, area.Y + area.Height / 2));
                view.Rotate(PerspectiveCity.InitialAzimuth - view.Azimuth);
                await Show();
                var flowers = view.BuildingGeometry.Where(part => part.Anchor == anchor &&
                    part.Color is HouseAppearance.FlowerRoseColor or HouseAppearance.FlowerGoldColor or HouseAppearance.FlowerCreamColor)
                    .ToArray();
                Require(flowers.Length > 0, "Window planters must have physical, pickable flower clusters.");
                var blossom = flowers[0].Bounds.GetCenter();
                Require(view.PickBuilding(view.ScreenPoint(blossom), out var picked) && picked == anchor,
                    "Flower/planter geometry must participate in frontmost full-model picking.");
                var ridge = view.BuildingGeometry.Where(part => part.Anchor == anchor)
                    .OrderByDescending(part => part.Bounds.End.Y).First().Bounds;
                Require(view.PickBuilding(view.ScreenPoint(new(ridge.GetCenter().X, ridge.End.Y, ridge.GetCenter().Z)), out picked) &&
                    picked == anchor, "The detailed chimney must pick its house.");
                if (capture is null) continue;
                var camera = Descendants(view).OfType<Camera3D>().Single(c => c.Current);
                var centerPoint = BuildingEntranceLayout.Center(map, area, home);
                var study = new Camera3D
                {
                    Projection = Camera3D.ProjectionType.Perspective, Fov = 48, Near = .1f, Far = 128,
                    Environment = camera.Environment,
                    Position = new(centerPoint.X + 4.5f, centerPoint.Y + 3.2f, centerPoint.Z + 6.5f),
                };
                camera.GetParent().AddChild(study);
                try
                {
                    study.LookAt(new(centerPoint.X, centerPoint.Y + 1.5f, centerPoint.Z));
                    study.Current = true;
                    await Frames(host);
                    await Capture(host, Path.Combine(Path.GetDirectoryName(capture)!,
                        $"{Path.GetFileNameWithoutExtension(capture)}.detail-{TimberHomeArtwork.VariantAt(anchor)}.png"));
                }
                finally { camera.Current = true; study.Free(); }
            }
            GD.Print($"TERMCITY_TIMBER_DETAILS_OK variants=3 planters=pickable chimney=pickable mode={view.TimberDetails}");
        }
        if (view.BakedBuildingMeshes)
            Require(view.BakedBuildingsDrawn > view.BuildingMeshesBaked,
                "The experiment must reuse templates rather than bake every building independently.");
        view.PrintCacheDiagnostics("building-mesh-final");
        view.PrintBuildingMeshProfile("validated");
        if (budgetFailure is not null) throw budgetFailure;

        async Task Show()
        {
            host.Map.RefreshCells();
            view.Sync(session, host.Map.Size);
            await view.AwaitFootpathMesh();
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        async Task Jump(Pos target, string phase)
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
            GD.Print($"TERMCITY_BUILDING_MESH_JUMP phase={phase} click-to-render={elapsed.Elapsed.TotalMilliseconds:0.0}ms");
        }
    }
}
