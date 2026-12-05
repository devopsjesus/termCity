using System.Diagnostics;
using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using static TermCity.GodotApp.SettlementSmoke;
using NVector3 = System.Numerics.Vector3;

namespace TermCity.GodotApp;

internal static class StandardHousingSmoke
{
    internal static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        Require(game.Config.StandardHousingPilot && !game.Config.HeroPracticeCourse && game.Settlement is null,
            "The housing pilot must start in a fresh normal-rule city, not the artwork playground.");
        game.Paused = true;
        host.SetProcess(false);
        var drain = Stopwatch.StartNew();
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            Require(drain.Elapsed.TotalSeconds < 30, "Normal housing startup work did not drain.");
            session.UpdateResponsive(0);
            await Task.Delay(1);
        }
        session.ClosePrompt();
        host.Map.SetPerspective(true);
        var map = game.Map;
        CellRect? founding = null;
        for (int y = 8; y + 72 < map.Height && founding is null; y += 4)
            for (int x = 8; x + 104 < map.Width; x += 4)
            {
                var annex = new CellRect(x + 64, y + 16, 32, 32);
                if (annex.Cells().Any(p => !map.TerrainAt(p.X, p.Y).Buildable || map.HasRoad(p.X, p.Y))) continue;
                var proposed = new CellRect(x, y, 64, 64);
                if (game.SettlementPlacementError(proposed) is not null) continue;
                founding = proposed;
                break;
            }
        Require(founding.HasValue, "The selected natural map needs a normal 64x64 founding site and dry first-extension land.");
        var bounds = founding!.Value;
        Require(game.FoundSettlement(bounds).Success, "Normal founding must succeed at the validated full-size site.");
        session.CenterOn(new(bounds.X + 32, bounds.Y + 32));
        session.SetZoom(-1);
        var view = host.Map.Perspective!;
        await Show();
        await Shot("founding");
        Pos? house = null;
        for (int day = 0; day < 140 && house is null; day++)
        {
            AdvanceDay();
            house = game.ResidentialConstruction.Values
                .Where(site => map.BuildingAt(site.Anchor.X, site.Anchor.Y)?.StandardHousePilot == true)
                .Select(site => (Pos?)site.Anchor).FirstOrDefault();
        }
        Require(house.HasValue, "Normal immigration must commission a full-size Stone Home without fixture stamping.");
        var anchor = house!.Value;
        var area = map.BuildingFootprintAt(anchor.X, anchor.Y);
        Require(area.Width == 10 && area.Height == 10, "A Stone Home must reserve its complete 10x10 normal-gameplay plot.");
        session.CenterOn(new(area.X + 5, area.Y + 5));
        session.SetZoom(0);
        var phases = new HashSet<int>();
        while (game.ConstructionAt(anchor) is { } site)
        {
            int phase = StandardHouseLayout.ConstructionPhase(site.Step);
            if (phases.Add(phase))
            {
                await Show();
                int triangles = view.BuildingRoofGeometry.Count(face => face.Anchor == anchor);
                Require(triangles == view.StandardHouseStageTriangles(phase),
                    "Every construction stage must publish precisely its rendered pack triangles.");
                Require(view.StandardHouseStageMeshTriangles(phase) == triangles &&
                    view.StandardHouseStageUsesPackMaterials(phase),
                    "Captured stages must use the actual shared pack mesh surfaces and original PBR maps, not a procedural substitute.");
                Require(map.HouseholdAt(anchor.X, anchor.Y).IsEmpty, "Unfinished pack houses cannot create residents.");
                Require(view.CaptureHeroCollision(session, game.Hero!.Position).Ready,
                    "Pack construction must supply a ready immutable worker collision packet.");
                await Shot($"stage-{phase}");
            }
            AdvanceDay();
        }
        Require(phases.Count >= 6 && view.StandardHouseStageCount == 7 &&
            view.StandardHouseStageTriangles(0) < view.StandardHouseStageTriangles(10) &&
            view.QuaterniusFaces(0).Count == 0 && view.QuaterniusFaces(2).Count == 0,
            "The normal pilot needs distinct shared construction stages and must not load the other trial houses.");
        Require(map.HouseholdAt(anchor.X, anchor.Y).Total > 0, "A reachable completed Stone Home must admit its household.");
        var previewType = map.BuildingAt(anchor.X, anchor.Y)!;
        CellRect? previewArea = null;
        for (int y = 8; y + area.Height < map.Height && previewArea is null; y += 4)
            for (int x = 8; x + area.Width < map.Width; x += 4)
            {
                var candidate = previewType.FootprintAt(x, y);
                if (game.PlanBuildings(previewType, candidate).Count != 1) continue;
                previewArea = candidate;
                break;
            }
        Require(previewArea.HasValue, "The diagnostic house preview needs one empty, unzoned, physically placeable footprint.");
        var diagnosticArea = previewArea!.Value;
        // Automatic housing stays non-player-placeable; this diagnostic renders without committing a building.
        session.PreviewBuilding(previewType);
        session.MoveBuildingPlacement(new(diagnosticArea.X, diagnosticArea.Y));
        var diagnosticPreview = session.Preview ??
            throw new InvalidOperationException("The noncommitting house diagnostic did not create its placement preview.");
        Require(diagnosticPreview.Building == previewType &&
            game.PlanBuildings(previewType, diagnosticPreview.Area, diagnosticPreview.Rotation).Count == 1 &&
            diagnosticPreview.Quote.Cells == diagnosticArea.Area &&
            !previewType.PlayerPlaceable && diagnosticPreview.ValidCells is { Count: 0 },
            "The noncommitting diagnostic must enter the real preview renderer without enabling player placement or using an empty plan.");
        session.CenterOn(new(diagnosticArea.X + 5, diagnosticArea.Y + 5));
        await Show();
        Require(view.StandardHousePreviewTriangles == view.StandardHouseStageMeshTriangles(10) &&
            view.StandardHouseStageUsesPackMaterials(10),
            "The actual placement indicator must show the complete authored house mesh, including its pack roof.");
        await Shot("pack-placement-preview");
        GD.Print($"TERMCITY_STANDARD_PREVIEW diagnostic-noncommitting=True planned=1 " +
            $"triangles={view.StandardHousePreviewTriangles} player-placeable={previewType.PlayerPlaceable} area={diagnosticArea}");
        session.CancelPreview();
        session.CenterOn(new(area.X + 5, area.Y + 5));
        await Show();
        int cornerSupportChecks = 0;
        var originalRotation = map.BuildingRotations.GetValueOrDefault(map.Index(anchor.X, anchor.Y));
        bool hadRotation = map.BuildingRotations.ContainsKey(map.Index(anchor.X, anchor.Y));
        foreach (int rotation in new[] { 0, 1, 2, 3 })
        {
            map.BuildingRotations[map.Index(anchor.X, anchor.Y)] = rotation;
            game.Touch();
            foreach (double zoom in new[] { 0d, -2d, 1d })
            {
                session.SetZoom(zoom);
                view.Rotate(PerspectiveCity.InitialAzimuth + rotation * 90 - view.Azimuth);
                await Show();
                session.CenterOn(new(area.X + 5, area.Y + 5));
                view.SetCameraOffset(session, Vector2.Zero);
                await Show();
                var panel = new Rect2(Vector2.Zero, host.Map.Size);
                float aboveEaves = BuildingEntranceLayout.Center(map, area, map.BuildingAt(anchor.X, anchor.Y)!).Y +
                    3 * StandardHouseLayout.Scale + .2f;
                var points = view.BuildingRoofGeometry.Where(face => face.Anchor == anchor &&
                        (face.A.Y + face.B.Y + face.C.Y) / 3 > aboveEaves)
                    .OrderByDescending(face => (face.A.Y + face.B.Y + face.C.Y) / 3)
                    .Select(face => view.ScreenPoint((face.A + face.B + face.C) / 3))
                    .Where(panel.HasPoint).ToArray();
                bool picked = points.Where((_, index) => index % Math.Max(1, points.Length / 200) == 0)
                    .Any(point => view.PickBuilding(point, out var owner) && owner == anchor);
                if (!picked) await Shot($"picking-failure-{rotation}-{zoom}");
                Require(picked,
                    $"The pack house must retain frontmost picking: rotation={rotation}, zoom={zoom}, visible-samples={points.Length}.");
            }
            ValidateCollision(rotation);
            await VerifyDoor(rotation);
        }
        if (hadRotation) map.BuildingRotations[map.Index(anchor.X, anchor.Y)] = originalRotation;
        else map.BuildingRotations.Remove(map.Index(anchor.X, anchor.Y));
        game.Touch();
        session.SetZoom(0);
        view.Rotate(PerspectiveCity.InitialAzimuth - view.Azimuth);
        await Show();
        session.CenterOn(new(area.X + 5, area.Y + 5));
        view.SetCameraOffset(session, Vector2.Zero);
        await Show();
        await Shot("complete");
        var probeCell = new Pos(area.X + 5, area.Y + 5);
        var originalTerrain = map.TerrainAt(probeCell.X, probeCell.Y);
        int supportedBefore = cornerSupportChecks;
        try
        {
            map.SetTerrain(probeCell.X, probeCell.Y, map.Content.Terrains.Get("Hill"));
            game.Touch();
            await Show();
            Require(view.BuildingFoundationVolumes(anchor).Count > 0,
                "A one-cell terrace edit must invalidate the old flat foundation.");
            ValidateCollision(0);
            Require(cornerSupportChecks > supportedBefore, "The terrace probe must actually exercise lower stone-corner support.");
            await Shot("terrace-foundation");
        }
        finally
        {
            map.SetTerrain(probeCell.X, probeCell.Y, originalTerrain);
            game.Touch();
            await Show();
        }

        float wallX = bounds.Right + .5f, top = bounds.Y + 16.5f, bottom = bounds.Y + 48.5f;
        foreach (var (a, b) in new (System.Numerics.Vector2, System.Numerics.Vector2)[]
        {
            (new(wallX, top), new(wallX + 32, top)),
            (new(wallX + 32, top), new(wallX + 32, bottom)),
            (new(wallX + 32, bottom), new(wallX, bottom)),
        })
            Require(game.BuildWallRun(a, b).Success, "The first ordinary wall extension must connect around the original gate.");
        Pos? expanded = null;
        for (int day = 0; day < 420 && (expanded is null || game.Stats.Population < 100); day++)
        {
            AdvanceDay();
            expanded = map.BuildingFootprints.Values.Where(plot => plot.X > bounds.Right &&
                    map.BuildingAt(plot.X, plot.Y)?.StandardHousePilot == true &&
                    game.ConstructionAt(new(plot.X, plot.Y)) is null && map.HouseholdAt(plot.X, plot.Y).Total > 0)
                .Select(plot => (Pos?)new Pos(plot.X, plot.Y)).FirstOrDefault();
        }
        Require(expanded.HasValue, "Normal growth must complete and occupy a full-size Stone Home in the connected first extension.");
        Require(game.Stats.Population >= 100, "The normal-growth pilot must reach a populated 100-resident workload.");
        var extension = expanded!.Value;
        var expandedArea = map.BuildingFootprintAt(extension.X, extension.Y);
        Require(expandedArea.Area == 100 && expandedArea.Cells().All(p => game.Settlement!.AcceptsArrivals(game, p)),
            "The first-extension household needs an intact enclosure, real gate route and complete plot.");
        session.CenterOn(new(extension.X + 5, extension.Y + 5));
        session.SetZoom(-1);
        await Show();
        await Shot("first-expansion");
        double outward = await Jump(new(anchor.X + 5, anchor.Y + 5));
        double returned = await Jump(new(extension.X + 5, extension.Y + 5));
        Require(outward < 250 && returned < 250 && view.SceneObjectCount < 512,
            $"Normal pilot minimap/node budget exceeded: {outward:0.0}/{returned:0.0}ms, {view.SceneObjectCount} nodes.");
        view.ValidateObjectBuffers();
        view.ValidateObjectPoolNodeReuse();
        view.PrintBuildingMeshProfile("StandardHousingPilot");
        GD.Print($"TERMCITY_STANDARD_HOUSING population={game.Stats.Population} week={game.Week} construction-phases={phases.Count} " +
            $"founding=64x64 plot=10x10 natural-terrain=True extension=occupied immigration=normal rules=unchanged " +
            $"nodes={view.SceneObjectCount} minimap-out={outward:0.0}ms minimap-return={returned:0.0}ms " +
            $"texture-bytes={view.QuaterniusTextureStorageBytes} gpu-overage={view.GpuCacheOverageBytes}");
        host.SetProcess(true);
        session.SelectHero();
        await HeroPerformanceSmoke.Run(host, capture is null ? null : Variant("populated"), requireSiege: false);

        void AdvanceDay()
        {
            if (game.Settlement!.Enemies.Count > 0)
                Require(game.DebugRemoveGoblins().Success, "The housing growth diagnostic must keep combat in its separate benchmark.");
            game.AdvanceDay();
        }

        async Task Show(bool drainHalo = true)
        {
            session.ClosePrompt();
            host.Map.RefreshCells();
            view.Sync(session, host.Map.Size);
            await view.AwaitFootpathMesh();
            if (drainHalo) await view.AwaitCachePreparation();
            await Frames(host);
        }

        async Task VerifyDoor(int rotation)
        {
            int owner = map.Index(anchor.X, anchor.Y);
            var hero = game.Hero!;
            var position = hero.Position;
            bool controlled = hero.DirectControl, grounded = hero.Grounded;
            var household = map.HouseholdAt(anchor.X, anchor.Y);
            var door = EntranceInteractionLayout.Building(map, area, map.BuildingAt(anchor.X, anchor.Y)!)[0];
            var world = view.QuaterniusPlacement(map, area, rotation);
            NVector3 At(Vector3 local)
            {
                var point = world * local;
                return new(point.X, point.Y, point.Z);
            }
            NVector3 outside = At(new(-2, 1, 4)), inside = At(new(-2, 1, 2));
            try
            {
                Set(nameof(HeroState.X), door.Threshold.X + door.Outward.X * 1.3f);
                Set(nameof(HeroState.Y), door.Threshold.Y);
                Set(nameof(HeroState.Z), door.Threshold.Z + door.Outward.Y * 1.3f);
                Set(nameof(HeroState.DirectControl), true);
                Set(nameof(HeroState.Grounded), true);
                var closed = view.CaptureHeroCollision(session, hero.Position);
                session.SetHeroCollision(closed);
                int staticBuilds = view.HeroStaticCollisionBuilds, houseBuilds = view.HeroHouseCollisionBuilds;
                float yaw = MathF.Atan2(door.Outward.X, door.Outward.Y);
                var result = Operate();
                Require(result.Success, $"Normal Stone Home opening failed: {result.Message}");
                await Show();
                var opened = view.CaptureHeroCollision(session, hero.Position);
                session.SetHeroCollision(opened);
                Require(map.DoorOpen(owner, 0, false) && !opened.Obstructed(outside, inside) &&
                    closed.Obstructed(outside, inside),
                    "A normal Stone Home must move its rendered leaf and open the actual immutable collision aperture.");
                Require(view.HeroStaticCollisionBuilds == staticBuilds &&
                    view.HeroHouseCollisionBuilds == houseBuilds + 1 &&
                    view.BuildingRoofGeometry.Count(face => face.Anchor == anchor) == view.StandardHouseStageTriangles(10),
                    "Opening one normal house must retain terrain, other house collision and all authored picking triangles.");
                await Shot($"door-open-{rotation}");
                result = Operate();
                Require(!result.Success && result.Message.Contains("civilian", StringComparison.Ordinal),
                    $"An occupied normal home must retain civilian access: {result.Message}");
                map.SetHousehold(anchor.X, anchor.Y, default);
                result = Operate();
                Require(result.Success, $"Empty normal Stone Home closing failed: {result.Message}");
                await Show();
                var reclosed = view.CaptureHeroCollision(session, hero.Position);
                Require(!map.DoorOpen(owner, 0, false) && reclosed.Obstructed(outside, inside) &&
                    !opened.Obstructed(outside, inside),
                    "Closing a normal house must restore its real leaf without modifying the published open packet.");
                await Shot($"door-closed-{rotation}");
                GD.Print($"TERMCITY_STANDARD_DOOR rotation={rotation} normal-home=True open/close=physical occupied-close=denied static-rebuilds=0 house-open-rebuilds=1");

                ActionResult Operate()
                {
                    game.Paused = false;
                    var action = game.InteractHeroEntrance(yaw, 0);
                    game.Paused = true;
                    return action;
                }
            }
            finally
            {
                game.Paused = true;
                map.SetHousehold(anchor.X, anchor.Y, household);
                HeroSmoke.RestoreDoorState(map, owner, 0);
                HeroSmoke.NotifyDoorGeometry(game);
                Set(nameof(HeroState.X), position.X);
                Set(nameof(HeroState.Y), position.Y);
                Set(nameof(HeroState.Z), position.Z);
                Set(nameof(HeroState.DirectControl), controlled);
                Set(nameof(HeroState.Grounded), grounded);
                await Show();
                session.SetHeroCollision(view.CaptureHeroCollision(session, hero.Position));
            }

            void Set(string property, object value) => typeof(HeroState).GetProperty(property)!.SetValue(hero, value);
        }

        void ValidateCollision(int rotation)
        {
            var center = BuildingEntranceLayout.Center(map, area, map.BuildingAt(anchor.X, anchor.Y)!);
            var pose = new Transform3D(new Basis(Vector3.Up, -rotation * Mathf.Pi / 2)
                .Scaled(Vector3.One * StandardHouseLayout.Scale), new(center.X, center.Y, center.Z));
            NVector3 At(Vector3 p)
            {
                var q = pose * p;
                return new(q.X, q.Y, q.Z);
            }
            var packet = view.CaptureHeroCollision(session, At(Vector3.Zero));
            Require(packet.Ready && packet.SweepProjectile(At(new(-2, 1, 4)), At(new(-2, 1, 2)), .025f, out _) &&
                packet.Obstructed(At(new(1, 9, 1)), At(new(1, 3.3f, 1))),
                "The full-size house must retain actual door impacts and its roof in the worker packet.");
            var entrance = BuildingEntranceLayout.ForBuilding(map, area, map.BuildingAt(anchor.X, anchor.Y)!).Single();
            var door = At(new(-2, 0, 3));
            Require(NVector3.Distance(entrance.Threshold, door) < .001f,
                "Normal service and footpath entrances must meet the real imported door.");
            var foundations = view.BuildingFoundationVolumes(anchor);
            foreach (var vertex in view.QuaterniusFaces(1)
                .Where(p => p.Y is >= -.02f and < .04f && Math.Abs(p.X) > 4.9f && Math.Abs(p.Z) > 2.9f))
            {
                var point = pose * vertex;
                float terrain = TerrainSprite.Elevation(map, (int)MathF.Floor(point.X), (int)MathF.Floor(point.Z));
                if (center.Y - terrain < .05f) continue;
                cornerSupportChecks++;
                Require(foundations.Any(foundation => foundation.Grow(.005f)
                    .HasPoint(new(point.X, center.Y - .02f, point.Z))),
                    "Terrace foundations must support the protruding stone corner bases, not just the wall plane.");
            }
        }

        async Task<double> Jump(Pos target)
        {
            var watch = Stopwatch.StartNew();
            var point = host.Minimap.ScreenPoint(target);
            host.Minimap.EmitSignal(Control.SignalName.GuiInput,
                new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = point });
            host.Minimap.EmitSignal(Control.SignalName.GuiInput,
                new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = point });
            await Show(drainHalo: false);
            Require(!view.FootpathMeshPending, "A minimap timing sample must wait for the real visible destination, not a buffered frame.");
            if (DisplayServer.GetName() != "headless")
            {
                view.RequestRender();
                var drawn = host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                RenderingServer.ForceDraw();
                await drawn;
            }
            return watch.Elapsed.TotalMilliseconds;
        }

        string Variant(string suffix) => Path.Combine(Path.GetDirectoryName(capture!)!,
            $"{Path.GetFileNameWithoutExtension(capture!)}.{suffix}.png");
        Task Shot(string suffix) => capture is null ? Task.CompletedTask : Capture(host, Variant(suffix));
    }
}
