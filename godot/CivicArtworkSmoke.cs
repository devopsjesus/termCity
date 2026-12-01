using System.Diagnostics;
using System.Reflection;
using Godot;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using static TermCity.GodotApp.SettlementSmoke;
using NVector3 = System.Numerics.Vector3;

namespace TermCity.GodotApp;

internal static class CivicArtworkSmoke
{
    internal static async Task Run(Main host, string? capture)
    {
        host.SetProcess(false);
        var session = host.Session;
        session.Game.Paused = true;
        await Drain();
        var game = CityGame.New(new GameConfig
        {
            MapWidth = 320, MapHeight = 320, Seed = 42, HeroPrototype = true,
            StartingMoney = 500_000, FireIgnitionPerBuildingWeek = 0, RaidChancePerWeek = 0,
            OutbreakChancePerWeek = 0, FloodChancePerWeek = 0,
        });
        var map = game.Map;
        foreach (var cell in new CellRect(0, 0, map.Width, map.Height).Cells())
        {
            map.ClearCell(cell.X, cell.Y);
            map.SetRoad(cell.X, cell.Y, false);
            map.SetTerrain(cell.X, cell.Y, map.Content.Terrains.Base);
        }
        game.Touch();
        Require(game.FoundSettlement(new(12, 12, 64, 64), BaileyGateSide.Bottom).Success,
            "The hall fixture must use actual settlement founding.");
        game.Paused = true;
        typeof(GameSession).GetMethod("ReplaceGame", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(session, [game, true]);
        session.ClosePrompt();
        host.Map.SetPerspective(true);
        var area = map.BuildingFootprints.Values.Single(plot => map.BuildingAt(plot.X, plot.Y)!.Name == "Motte and Bailey");
        var anchor = new Pos(area.X, area.Y);
        var type = map.BuildingAt(anchor.X, anchor.Y)!;
        var hero = game.Hero!;
        var center = BuildingEntranceLayout.Center(map, area, type);
        session.SetZoom(0);
        session.CenterOn(new((int)center.X, (int)center.Z));
        await Frames(host);
        var view = host.Map.Perspective!;
        var body = BuildingEntranceLayout.Body(type.ModelWidth, type.ModelDepth, type.Level);
        float scale = BuildingEntranceLayout.ModelScale(type, area, 0);
        var hall = HallArtwork.Layout(body.Width, body.Depth, scale);
        var hallEntrance = HallEntranceLayout.ForBuilding(map, area, type);
        Require(NVector3.Distance(hero.Position, hallEntrance.Feet) < .002f,
            "Founding must place the hero on the actual front hall steps.");
        var stepCollision = view.CaptureHeroCollision(session, hallEntrance.Feet);
        Require(stepCollision.Ready && stepCollision.Contains(hero.Position, HeroState.Radius, HeroState.Height) &&
            stepCollision.Move(hero.Position, -NVector3.UnitY * .02f, HeroState.Radius, HeroState.Height).Grounded,
            "The founded hero must have body clearance and real step support, not a terrain-height approximation.");
        string founded = SaveGameStore.Serialize(game);
        Require(SaveGameStore.Deserialize(founded).Settlement!.Bounds == game.Settlement!.Bounds,
            "Hall artwork must preserve normal settlement saves.");
        float azimuth = view.Azimuth;
        for (int turn = 0; turn < 4; turn++)
        {
            await Show();
            NVector3 At(float x, float y, float z)
            {
                var p = new System.Numerics.Vector2(x, z) * scale;
                return center + new NVector3(p.X, y * scale, p.Y);
            }
            var outside = At(-body.Width / 2 - .45f, .001f, 0);
            var packet = view.CaptureHeroCollision(session, outside);
            Require(packet.Ready && packet.Contains(outside, HeroState.Radius, HeroState.Height),
                $"The founder must start on clear ground in front of the real gateway: at={outside}, plot={area}, " +
                $"occupant={map.BuildingAt((int)outside.X, (int)outside.Z)?.Name}, " +
                $"parts={string.Join(';', view.BuildingGeometry.Where(part => part.Bounds.Grow(.3f).HasPoint(new(outside.X, outside.Y + .5f, outside.Z))).Select(part => $"{part.Anchor}:{part.Bounds}"))}.");
            var feet = outside;
            var inside = At(0, HallArtwork.Floor + .001f, 0);
            var floor = new Vector3(center.X, center.Y + HallArtwork.Floor * scale, center.Z);
            Require(view.BuildingGeometry.Count(part => part.Anchor == anchor &&
                part.Bounds.Position.X < floor.X && part.Bounds.End.X > floor.X &&
                part.Bounds.Position.Z < floor.Z && part.Bounds.End.Z > floor.Z &&
                Math.Abs(part.Bounds.End.Y - floor.Y) < .0001f) == 1,
                "The hall floor must have one exposed surface, not coplanar courtyard paving beneath the planks.");
            for (int step = 0; step < 200; step++)
            {
                var direction = inside - feet;
                direction.Y = 0;
                if (direction.Length() < .025f) break;
                direction = NVector3.Normalize(direction) * .04f;
                feet = packet.Move(feet, direction - NVector3.UnitY * .01f, HeroState.Radius, HeroState.Height).Feet;
            }
            Require(NVector3.Distance(feet, inside) < .05f &&
                packet.Move(feet, -NVector3.UnitY * .01f, HeroState.Radius, HeroState.Height).Grounded,
                $"Emitted gateway, steps and hall doorway must admit supported entry: rotation={turn}, feet={feet}, target={inside}.");
            var wall = packet.Move(feet, At(0, HallArtwork.Floor, hall.Depth * 2) - feet,
                HeroState.Radius, HeroState.Height);
            Require(NVector3.Distance(wall.Feet, feet) < hall.Depth * scale / 2,
                "The rendered hall side wall must block the founder.");
            var ceiling = packet.Move(feet, NVector3.UnitY * 10, HeroState.Radius, HeroState.Height);
            Require(ceiling.HitCeiling, "The rendered roof underside must stop an interior jump.");
            Require(packet.TryGround(At(0, hall.Eaves + 1, hall.Depth * .25f), 10,
                out var roofPoint, out _), "The hall roof must expose its actual triangle support.");
            var roof = packet.Move(roofPoint + NVector3.UnitY * .6f,
                -NVector3.UnitY * .8f, HeroState.Radius, HeroState.Height);
            Require(roof.Grounded && roof.Feet.Y > center.Y + hall.Eaves * scale,
                $"The real roof slopes must retain support independently of the hollow interior: {roof}, hall={hall}.");
            foreach (double zoom in new[] { -1d, 0d, 1d })
            {
                session.SetZoom(zoom);
                host.Map.RefreshCells();
                view.Rotate(azimuth + turn * 90 - view.Azimuth);
                await Show();
                var top = At(0, hall.Eaves + .35f, 0);
                Require(view.PickBuilding(view.ScreenPoint(new(top.X, top.Y, top.Z)), out var picked) && picked == anchor,
                    "The visible hall ridge must pick its full-model owner after rotation and zoom.");
                if (zoom == 0) await Capture(host, Variant($"hall-{turn}"));
            }
            var exit = feet;
            for (int step = 0; step < 200; step++)
            {
                var direction = outside - exit;
                direction.Y = 0;
                if (direction.Length() < .025f) break;
                exit = packet.Move(exit, NVector3.Normalize(direction) * .04f - NVector3.UnitY * .01f,
                    HeroState.Radius, HeroState.Height).Feet;
            }
            Require(NVector3.Distance(new(exit.X, 0, exit.Z), new(outside.X, 0, outside.Z)) < .05f,
                "The same open doorway and gateway must permit exit.");
        }
        map.BuildingRotations.Remove(map.Index(anchor.X, anchor.Y));
        game.Touch();
        view.InvalidateStaticScene(discardBuildingCache: true);
        session.SetZoom(0);
        await Show();
        var entrance = BuildingEntranceLayout.ForBuilding(map, area, type).Single(entry => entry.Direction.X < 0);
        var start = entrance.Threshold + new NVector3(-1.8f, -entrance.Threshold.Y + center.Y + .001f, 0);
        SetHeroPosition(start);
        var canonical = view.CaptureHeroCollision(session, start);
        session.SetHeroCollision(canonical);
        session.SelectHero(center: false);
        Require(session.ToggleHeroControl(), "The real founder must be possessable at the gateway.");
        game.Paused = false;
        await WalkTo(new(center.X, center.Y + HallArtwork.Floor * scale, center.Z));
        HeroChartSmoke.Verify(host);
        await Capture(host, Variant("hall-chart"));
        await EyeCapture("hall-interior", new(center.X - hall.Width * scale * .28f,
            hero.Y + HeroState.Height * .9f, center.Z),
            new(center.X + hall.Width * scale / 2, hero.Y + HeroState.Height * .8f, center.Z));
        foreach (float pan in new[] { -.12f, 0, .12f })
            await EyeCapture($"floor-pan-{pan}", new(center.X - hall.Width * scale * .28f,
                hero.Y + HeroState.Height * .9f, center.Z + pan),
                new(center.X + hall.Width * scale / 2, hero.Y + HeroState.Height * .8f, center.Z + pan));
        var insideHero = hero.Position;
        Require(hero.Grounded && !hero.GeometryBlocked &&
            Math.Abs(hero.Y - (center.Y + HallArtwork.Floor * scale)) < .02f,
            "The authoritative worker-driven founder must stand on the real hall floor.");
        await WalkTo(insideHero + new NVector3(.4f, 0, -.4f));
        await WalkTo(insideHero);
        string savedInside = SaveGameStore.Serialize(game);
        var loaded = SaveGameStore.Deserialize(savedInside);
        Require(NVector3.Distance(loaded.Hero!.Position, hero.Position) < .001f &&
            canonical.Contains(loaded.Hero.Position, HeroState.Radius, HeroState.Height),
            "Saving inside must retain an unembedded founder without changing the saved footprint.");
        await WalkTo(start);
        session.LeaveHeroControl();
        game.Paused = true;
        await EyeCapture("hall-exterior", new(area.X - 3, center.Y + HeroState.Height * .9f, center.Z + .15f),
            new(center.X, center.Y + 1.7f, center.Z));
        GD.Print("TERMCITY_HALL_OK rotations=4 zooms=3 entry=steps,gate,door interior=supported " +
            "exit=worker-driven collision=canonical roof=supported save=inside");
        await SelectionHighlightSmoke.VerifyPalisade(host, area, capture);
        var cottage = map.Content.Buildings.Get("Cottage");
        foreach (var at in new[] { new Pos(28, 32), new(51, 32), new(28, 52), new(52, 52) })
            map.SetBuildingFootprint(cottage, cottage.FootprintAt(at.X, at.Y));
        game.Touch();
        await Show();
        await SiegeAnimationSmoke.VerifyTextureStability(host);

        var catalogue = map.Content.Buildings.Where(building => building.Zone != ZoneType.Residential).ToArray();
        view.Rotate(azimuth - view.Azimuth);
        var plots = catalogue.Select((building, i) => building.FootprintAt(90 + i % 5 * 40, 20 + i / 5 * 40)).ToArray();
        for (int i = 0; i < catalogue.Length; i++) map.SetBuildingFootprint(catalogue[i], plots[i]);
        game.Touch();
        host.SetProcess(true);
        await Frames(host);
        host.SetProcess(false);
        await Drain();
        var previews = new RenderedModelPreviewCache { Name = "CivicSmokePreviewCache" };
        host.AddChild(previews);
        for (int i = 0; i < catalogue.Length; i++)
        {
            var building = catalogue[i];
            var plot = plots[i];
            session.CenterOn(new(plot.X + plot.Width / 2, plot.Y + plot.Height / 2));
            session.SetZoom(0);
            await Show();
            var owner = new Pos(plot.X, plot.Y);
            Require(view.BuildingGeometry.Any(part => part.Anchor == owner),
                $"The catalogue must emit physical artwork for {building.Name}.");
            if (building.Name == "Town Well")
            {
                var wellCenter = BuildingEntranceLayout.Center(map, plot, building);
                float height = Math.Max(view.BuildingGeometry.Where(part => part.Anchor == owner)
                    .Max(part => part.Bounds.End.Y), view.BuildingRoofVertices(owner).Max(vertex => vertex.Y)) - wellCenter.Y;
                Require(height > 2.4f && height < 3,
                    $"The well roof must remain human-scale within its unchanged public plot: height={height}, plot={plot}.");
                var approach = BuildingEntranceLayout.ForBuilding(map, plot, building).Single();
                var standing = approach.Threshold;
                var wellCollision = view.CaptureHeroCollision(session, standing);
                bool supported = wellCollision.TryGround(standing + NVector3.UnitY * .5f, 1,
                    out var approachGround, out var approachNormal);
                Require(wellCollision.Ready && supported &&
                    approachNormal.Y >= HeroCollisionWorld.MinimumSupportNormalY,
                    $"The well service approach must retain actual ground support: ready={wellCollision.Ready}, feet={standing}.");
                standing = approachGround + NVector3.UnitY * .001f;
                Require(wellCollision.Contains(standing, HeroState.Radius, HeroState.Height),
                    $"The smaller well and flower beds must leave its service approach body-clear: feet={standing}, " +
                    $"parts={string.Join(';', view.BuildingGeometry.Where(part => part.Anchor == owner &&
                        part.Bounds.Grow(HeroState.Radius).HasPoint(new(standing.X, standing.Y + .5f, standing.Z)))
                        .Select(part => part.Bounds))}.");
            }
            session.SelectCell(owner);
            int builds = view.GeometryBuilds;
            await Show();
            Require(view.HighlightedStructure == owner && view.GeometryBuilds == builds,
                $"Selection must reuse the cached model for {building.Name}.");
            session.ClearSelection();
            await Show();
            if (capture is not null)
                await Capture(host, Variant("catalogue-" + building.Name.Replace(' ', '-').Replace("'", "")));
            var preview = new RenderedModelPreview
            {
                Cache = previews, Subject = new(map.Content, Building: building), Visible = false,
            };
            host.AddChild(preview);
            try
            {
                previews.Request(preview);
                for (int frame = 0; frame < 300 && !preview.TextureReady && previews.GraphicsAvailable; frame++)
                {
                    Require(previews.ActivePreviewViewportCount <= 1, "Civic thumbnails must retain serialized preview rendering.");
                    await GodotSmoke.RenderedFrame(host);
                }
                Require(preview.MetadataReady && (!previews.GraphicsAvailable || preview.TextureReady),
                    $"The canonical model thumbnail must render for {building.Name}: {preview.PreviewError}.");
            }
            finally { preview.Free(); }
        }
        GD.Print($"TERMCITY_CIVIC_GALLERY_OK buildings={catalogue.Length} selection=cached previews=canonical ui=unchanged");

        async Task Drain()
        {
            var timer = Stopwatch.StartNew();
            while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
            {
                Require(timer.Elapsed.TotalSeconds < 30, "The hall smoke simulation did not drain.");
                session.UpdateResponsive(0);
                await Task.Delay(1);
            }
        }
        async Task WalkTo(NVector3 target)
        {
            for (int i = 0; i < 600; i++)
            {
                var delta = target - hero.Position;
                delta.Y = 0;
                if (delta.Length() < .055f)
                {
                    session.SetHeroInput(0, 0, hero.Yaw, HeroButtons.None);
                    await Show();
                    return;
                }
                float yaw = MathF.Atan2(-delta.X, -delta.Z);
                session.SetHeroInput(Math.Min(1, delta.Length() * 8), 0, yaw, HeroButtons.None);
                session.UpdateResponsive(1d / 60);
                await Drain();
            }
            throw new InvalidOperationException($"Founder did not traverse the rendered hall: from={hero.Position}, target={target}.");
        }
        void SetHeroPosition(NVector3 position)
        {
            typeof(HeroState).GetProperty(nameof(HeroState.X))!.SetValue(hero, position.X);
            typeof(HeroState).GetProperty(nameof(HeroState.Y))!.SetValue(hero, position.Y);
            typeof(HeroState).GetProperty(nameof(HeroState.Z))!.SetValue(hero, position.Z);
        }
        async Task Show()
        {
            view.Sync(session, host.Map.Size);
            Descendants(host).OfType<CityPanel>().Single().RefreshHeroChart();
            await view.AwaitFootpathMesh().WaitAsync(TimeSpan.FromSeconds(30));
            await view.AwaitCachePreparation().WaitAsync(TimeSpan.FromSeconds(30));
            await Frames(host);
        }
        async Task EyeCapture(string name, NVector3 position, NVector3 target)
        {
            if (capture is null) return;
            var camera = Descendants(view).OfType<Camera3D>().Single();
            var study = new Camera3D
            {
                Projection = Camera3D.ProjectionType.Perspective, Fov = 70,
                Near = .025f, Far = camera.Far, Environment = camera.Environment,
                Position = new(position.X, position.Y, position.Z),
            };
            camera.GetParent().AddChild(study);
            try
            {
                study.LookAt(new(target.X, target.Y, target.Z), Vector3.Up);
                study.MakeCurrent();
                await Frames(host);
                RenderingServer.ForceDraw();
                using var image = study.GetViewport().GetTexture().GetImage();
                Require(image.SavePng(Variant(name)!) == Error.Ok, "The civic eye-level capture must save.");
            }
            finally { study.Free(); camera.MakeCurrent(); }
        }
        string? Variant(string name) => capture is null ? null : Path.ChangeExtension(capture, $".{name}.png");
    }
}
