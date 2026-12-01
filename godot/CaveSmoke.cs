using Godot;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using static TermCity.GodotApp.SettlementSmoke;
using NVector3 = System.Numerics.Vector3;
using NVector2 = System.Numerics.Vector2;

namespace TermCity.GodotApp;

internal static class CaveSmoke
{
    internal static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        Require(game.Config.PersistentEnemyCave && game.Settlement is null, "Cave smoke needs a fresh isolated city.");
        if (game.Config.CaveScouting)
            Require(game.Map.Caves.Count > 0 && game.Map.Caves.All(cave =>
                    cave.GeometryVersion == CaveArtwork.LatestGeometryVersion),
                "The seeded artwork fixture must contain current-version physical cave hills before founding.");
        host.SetProcess(false);
        game.Paused = true;
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            session.UpdateResponsive(0);
            await Task.Delay(1);
        }
        CellRect? site = null;
        for (int y = 8; y + 72 < game.Map.Height && site is null; y += 8)
            for (int x = 8; x + 72 < game.Map.Width; x += 8)
            {
                var area = new CellRect(x, y, 64, 64);
                if (game.SettlementPlacementError(area) is not null) continue;
                site = area;
                break;
            }
        Require(site.HasValue && game.FoundSettlement(site.Value).Success, "A natural cave founding site must fit.");
        var state = game.Settlement!;
        var cave = state.Cave ?? throw new InvalidOperationException("Founding did not commit its cave.");
        if (game.Config.CaveScouting)
            Require(game.Map.Caves.Contains(cave) && state.Caves.SequenceEqual(game.Map.Caves),
                "Founding must retain the seeded world cave descriptors rather than substituting a legacy cave.");
        Require(game.HighestPopulation < 100 && CellInspector.Summary(game, cave.Mouth).Contains("Known cave"),
            "The cave must be inspectable before the first population threshold.");
        host.Map.SetPerspective(true);
        session.ClosePrompt();
        session.PlaceCursor(cave.Mouth);
        var view = host.Map.Perspective!;
        var focus = cave.World(new(0, 3));
        var triangles = CaveArtwork.Mesh(cave).Triangles;
        var surfaceSamples = triangles.Select(face => (face.A + face.B + face.C) / 3)
            .Select(point => new Vector3(point.X, point.Y, point.Z)).ToArray();
        int checks = 0;
        foreach (int angle in new[] { 0, 90, 180, 270 })
            foreach (double zoom in new[] { -2d, GameSession.ThreeQuarterZoom, 0d, 1d })
            {
                session.SetZoom(zoom);
                view.Rotate(PerspectiveCity.InitialAzimuth + angle - view.Azimuth);
                host.Map.Invalidate(true);
                await Frames(host);
                session.CenterOn(new((int)focus.X, (int)focus.Y));
                view.SetCameraOffset(session, Vector2.Zero);
                await Frames(host);
                var samples = surfaceSamples
                    .Select(view.ScreenPoint).Where(new Rect2(Vector2.Zero, host.Map.Size).HasPoint).ToArray();
                bool picked = samples.Any(point => view.PickNaturalFeature(point, out var owner) && owner == cave.Mouth);
                if (!picked)
                {
                    var camera = Descendants(view).OfType<Camera3D>().Single();
                    GD.Print($"CAVE_PICK_DIAGNOSTIC mouth={cave.Mouth} facing={cave.Facing} panel={host.Map.Size} " +
                        $"camera={camera.Position} span={camera.Size} session={session.CameraX},{session.CameraY} " +
                        $"cells={session.ViewWidth},{session.ViewHeight} stride={session.Stride} volumes={view.NaturalVolumes(cave.Mouth).Count}");
                    foreach (var surface in surfaceSamples.Where((_, index) => index % 8 == 0))
                    {
                        var point = view.ScreenPoint(surface);
                        bool natural = view.PickNaturalFeature(point, out var owner);
                        bool building = view.PickBuilding(point, out var structure);
                        GD.Print($"CAVE_PICK_TRIANGLE world={surface} screen={point} natural={natural}:{owner} " +
                            $"building={building}:{structure} ground={view.GroundCell(point)}");
                    }
                    await Capture(host, capture is null ? null : Path.ChangeExtension(capture, "picking-failure.png"));
                }
                Require(picked, $"Cave rock geometry must be frontmost-pickable: angle={angle}, zoom={zoom}.");
                await RefreshFixtureUi();
                await Capture(host, Variant($"view-{angle}-zoom-{zoom}"));
                checks++;
            }
        VerifyRenderedShell();
        VerifyRenderedGroundCover();
        await ShowMouth();
        using (var image = view.CaptureDisplayImage())
        {
            int samples = 0, green = 0;
            for (int y = 8; y < image.GetHeight(); y += 16)
                for (int x = 8; x < image.GetWidth(); x += 16)
                {
                    var color = image.GetPixel(x, y);
                    samples++;
                    if (color.G > color.R * 1.08f && color.G > color.B * 1.1f) green++;
                }
            Require(green > samples * .2f,
                "The cave's surrounding grass must render green, not a neutral shader-compilation fallback.");
        }
        VerifyMarker("minimap");
        await Capture(host, capture);
        if (cave.GeometryVersion >= 2)
        {
            var hillside = cave.World(new(0, 10));
            session.SetZoom(-2);
            session.CenterOn(new((int)hillside.X, (int)hillside.Y));
            view.SetCameraOffset(session, Vector2.Zero);
            await Frames(host);
            await RefreshFixtureUi();
            await Capture(host, Variant("hill-context"));
            await ShowMouth();
        }
        var center = cave.World(new(0, -4));
        var feet = new NVector3(center.X, cave.GroundHeight + .1f, center.Y);
        var collision = view.CaptureHeroCollision(session, feet);
        Require(collision.Ready, "The cave needs a ready native collision packet.");
        float trollRadius = (float)(SiegeEnemies.StoneTroll.CollisionRadius(5) * 1.375);
        const float trollHeight = 11 * .225f;
        // Keep the entire initial body on the reserved apron, clear of untouched neighboring features.
        float approachDepth = cave.GeometryVersion >= 1 ? -.9f - trollRadius - .05f : -4;
        foreach (float lane in new[] { -7f, -4f, -1f, 2f, 5f, 8f })
        {
            var start = At(lane, approachDepth);
            var end = At(lane, 5);
            Require(collision.Contains(start, trollRadius, trollHeight),
                $"The six-lane sweep must start with an actual clear troll cylinder on the cave's reserved apron: lane={lane}.");
            var actual = Sweep(start, end, trollRadius, trollHeight);
            Require(NVector2.Distance(new(actual.X, actual.Z), new(end.X, end.Z)) < .05f,
                $"The actual largest 11-foot stone troll must sweep through mouth lane {lane}: {actual} -> {end}.");
            GD.Print($"TERMCITY_CAVE_CYLINDER lane={lane} radius={trollRadius:0.000} height={trollHeight:0.000} " +
                $"start-depth={approachDepth:0.000} end-depth=5 actual={actual} target={end}");
        }
        var pillarStart = At(12, cave.GeometryVersion >= 2 ? -4.3f : approachDepth);
        Require(collision.Contains(pillarStart, trollRadius, trollHeight),
            "The solid-pillar sweep must begin outside the hill with a genuinely clear body.");
        var stopped = Sweep(pillarStart, At(12, 5), trollRadius, trollHeight);
        Require(NVector3.Distance(stopped, At(12, 5)) > 5,
            "The same swept troll body must stop at the real pillar.");
        var well = game.Map.Content.Buildings.Get("Town Well");
        session.PreviewBuilding(well);
        session.MoveBuildingPlacement(cave.Mouth);
        await Frames(host);
        await RefreshFixtureUi();
        Require(session.Preview is { ValidCells.Count: 0 } &&
            session.BuildingPlacementError?.Contains("cave", StringComparison.OrdinalIgnoreCase) == true &&
            !game.PlaceBuilding(well, well.FootprintAt(cave.Mouth.X, cave.Mouth.Y)).Success,
            "Actual placement preview and commit must reject the reserved cave footprint.");
        await Capture(host, Variant("reserved-preview"));
        session.CancelPreview();
        session.ClosePrompt();
        await WalkFounder();
        state = game.Settlement!;
        if (game.Config.CaveScouting)
        {
            Require(state.WaveNumber == 0 && state.QueuedEnemyCount == 0 && game.HighestPopulation < 100,
                "The artwork/physical fixture must not fabricate a reported cave or bypass the real raid gates.");
            await ShowMouth();
            VerifyMarker("minimap");
            await Capture(host, Variant("faceted-after-traversal"));
            host.Map.SetPerspective(false);
            await Frames(host);
            await RefreshFixtureUi();
            await Capture(host, Variant("overhead"));
            await VerifySceneLifecycle();
            GD.Print($"TERMCITY_CAVE_ART_PHYSICAL_OK geometry={cave.GeometryVersion} caves={game.Map.Caves.Count} " +
                $"triangles={triangles.Count} views={checks} material=original-TermCity-rock-PBR " +
                $"collision=11ft-stone-troll-6-lanes-depth5,pillar-solid hero=worker-walked " +
                $"markers=minimap,chart preview=rejected raids=not-tested report-gates=unchanged");
            host.SetProcess(true);
            return;
        }
        for (int day = 0; day < 180 && game.Stats.Population < 100; day++) game.AdvanceDay();
        Require(game.Stats.Population >= 100, "Normal immigration must reach the first assault without stamped households.");
        Require(state.Enemies.Count == 6 && state.QueuedEnemyCount == 18, "The first normal assault must reserve exactly 24 goblins.");
        string savePath = ProjectSettings.GlobalizePath("user://smoke/cave/assault.json");
        SaveGameStore.Save(game, savePath);
        var loaded = SaveGameStore.Load(savePath);
        Require(SaveGameStore.Serialize(game) == SaveGameStore.Serialize(loaded), "A detached mid-release disk save must round-trip exactly.");
        game.Paused = false;
        loaded.Paused = false;
        game.Speed = loaded.Speed = GameSpeed.Medium;
        double release = 0;
        for (int step = 0; step < 200 && state.QueuedEnemyCount > 0; step++)
        {
            game.Update(.1);
            loaded.Update(.1);
            release = (step + 1) / 10d;
            Require(state.QueuedAssailants.SequenceEqual(loaded.Settlement!.QueuedAssailants) &&
                state.Enemies.Select(enemy => (enemy.Id, enemy.Kind, enemy.AppearanceSeed, enemy.X, enemy.Y))
                    .SequenceEqual(loaded.Settlement.Enemies.Select(enemy => (enemy.Id, enemy.Kind, enemy.AppearanceSeed, enemy.X, enemy.Y))),
                "The detached save must retain identical actual releases and emerging actor positions.");
            if (step == 13)
            {
                game.Paused = true;
                await ShowMouth();
                Require(game.Hero is { CollisionReady: true, GeometryBlocked: false },
                    "The emerging capture must retain a safely restored founder, not a stale geometry-blocked fixture.");
                Require(state.Enemies.Any(enemy => NVector2.Distance(new((float)enemy.X, (float)enemy.Y),
                    new(cave.Mouth.X + .5f, cave.Mouth.Y + .5f)) < 9),
                    "The emerging capture must show real live actors still at their cave, not at a substituted spawn.");
                await Capture(host, Variant("emerging"));
                game.Paused = false;
            }
        }
        game.Paused = true;
        Require(state.QueuedEnemyCount == 0 && !state.CaveExitBlocked && release >= 16 && release <= 20,
            $"An open mouth must actually finish its finite grouped release in 16-20 simulation seconds: {release:0.0}s.");
        string completedSave = SaveGameStore.Serialize(game);
        Require(state.WaveNumber == 1 && loaded.Settlement!.QueuedEnemyCount == 0 &&
            state.Enemies.All(enemy => enemy.Kind == SiegeEnemyKind.Goblin) && state.Enemies.Count <= 24 &&
            completedSave == SaveGameStore.Serialize(SaveGameStore.Deserialize(completedSave)),
            "The completed first assault must retain its exact validated goblin roster and released progress in a fresh save.");
        host.Map.Invalidate(true);
        await Frames(host);
        host.Map.SetPerspective(false);
        await Frames(host);
        await RefreshFixtureUi();
        await Capture(host, Variant("overhead"));
        GD.Print($"TERMCITY_CAVE_GEOMETRY_OK views={checks} collision=11ft-stone-troll-6-lanes,pillar-solid " +
            $"hero=walked markers=minimap,chart preview=rejected population={game.Stats.Population} " +
            $"roster=24 release={release:0.0}s detached-save={savePath}");

        void VerifyRenderedShell()
        {
            var origin = new Vector3(cave.Mouth.X + .5f, cave.GroundHeight, cave.Mouth.Y + .5f);
            var rendered = Descendants(view).OfType<MeshInstance3D>().SingleOrDefault(node =>
                node.IsVisibleInTree() && node.Transform.Origin.DistanceTo(origin) < .001f &&
                node.Mesh is { } candidate && candidate.GetSurfaceCount() > 0 &&
                IsCaveShell(candidate.SurfaceGetMaterial(0)))
                ?? throw new InvalidOperationException("The selected cave must have one visible shared original-rock shell.");
            var mesh = rendered.Mesh!;
            var faces = mesh.GetFaces();
            Require(faces.Length == triangles.Count * 3,
                "The visible cave shell must retain every authoritative physical triangle.");
            for (int index = 0; index < triangles.Count; index++)
            {
                var face = triangles[index];
                Require(Matches(faces[index * 3], face.A) && Matches(faces[index * 3 + 1], face.C) &&
                    Matches(faces[index * 3 + 2], face.B),
                    $"Rendered cave triangle {index} must match its actual shared world-space physical surface.");
            }
            var stone = mesh.SurfaceGetMaterial(0);
            var maps = CaveRockMaps(stone);
            Require((stone is ShaderMaterial || stone is StandardMaterial3D
                    { AlbedoColor: var color, NormalEnabled: true, Metallic: 0 } && color == Colors.White) &&
                maps.All(texture => texture is ImageTexture && string.IsNullOrEmpty(texture.ResourcePath)) &&
                maps.Select(texture => texture.GetInstanceId()).Distinct().Count() == 3,
                "The cave needs independent original albedo, normal and roughness maps, without imported building textures or a tint fallback.");
            foreach (var texture in maps)
            {
                using var image = texture.GetImage();
                Require(image is not null && image.HasMipmaps() && image.GetWidth() >= 128 && image.GetHeight() >= 128,
                    "Original rock maps must retain full mip chains and native detail.");
            }
            using var albedo = maps[0].GetImage() ??
                throw new InvalidOperationException("The original cave albedo must retain its CPU image for native material validation.");
            var shades = new List<float>();
            for (int y = 0; y < albedo.GetHeight(); y += 8)
                for (int x = 0; x < albedo.GetWidth(); x += 8)
                    shades.Add(albedo.GetPixel(x, y).G);
            Require(shades.Distinct().Count() >= 4 && shades.Max() - shades.Min() is > .02f and < .15f,
                "The original stone must contain broad low-contrast surface patches, not a flat fallback or high-contrast speckling.");
            if (stone is ShaderMaterial blend)
            {
                var land = Descendants(view).OfType<MeshInstance3D>()
                    .SelectMany(node => node.Mesh is { } groundMesh
                        ? Enumerable.Range(0, groundMesh.GetSurfaceCount()).Select(node.GetActiveMaterial)
                        : Enumerable.Empty<Material>())
                    .OfType<ShaderMaterial>().FirstOrDefault(material =>
                        material.Shader?.Code.Contains("uniform sampler2D terrain_data", StringComparison.Ordinal) == true)
                    ?? throw new InvalidOperationException("The cave blend must be compared with the actual surrounding ground material.");
                foreach (string uniform in new[] { "environment_grass", "environment_earth", "environment_earth_normal" })
                    Require(CaveTexture(blend, uniform).GetInstanceId() == CaveTexture(land, uniform).GetInstanceId(),
                        $"Cave transition {uniform} must borrow the actual world ground map rather than tint stone green.");
                using var arrays = mesh.SurfaceGetArrays(0);
                var weights = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
                Require(weights.Any(weight => weight.R > .98f) && weights.Any(weight => weight.R < .02f) &&
                    weights.All(weight => weight.A == 1),
                    "The physical hill needs opaque grass-toe and rock-mouth regions without alpha-hidden rock colliders.");
            }
            GD.Print($"TERMCITY_CAVE_RENDERED_SHELL geometry={cave.GeometryVersion} triangles={triangles.Count} " +
                $"world-geometry=physical material={stone.ResourceName} textures=3-original-mipmapped");

            bool Matches(Vector3 local, NVector3 world) =>
                (rendered.Transform * local).DistanceTo(new(world.X, world.Y, world.Z)) < .001f;
        }

        void VerifyRenderedGroundCover()
        {
            var origin = new Vector3(cave.Mouth.X + .5f, cave.GroundHeight, cave.Mouth.Y + .5f);
            var rendered = Descendants(view).OfType<MeshInstance3D>().SingleOrDefault(node =>
                node.IsVisibleInTree() && node.Transform.Origin.DistanceTo(origin) < .001f &&
                node.Mesh is { } candidate && candidate.GetSurfaceCount() > 0 &&
                candidate.SurfaceGetMaterial(0) is { } material &&
                material.ResourceName == PerspectiveCity.CaveEarthMaterialName)
                ?? throw new InvalidOperationException("The selected cave must render a real dirt clearing, not exposed grass.");
            var mesh = rendered.Mesh!;
            var faces = mesh.GetFaces();
            var ground = CaveArtwork.GroundCover(cave);
            Require(faces.Length == ground.Count * 3, "The cave dirt clearing must retain its complete authored outline.");
            for (int i = 0; i < ground.Count; i++)
            {
                var face = ground[i];
                Require(Matches(faces[i * 3], face.A) && Matches(faces[i * 3 + 1], face.C) &&
                    Matches(faces[i * 3 + 2], face.B), "The dirt clearing must align with the supported physical cave floor.");
            }
            var earth = mesh.SurfaceGetMaterial(0);
            var texture = earth is ShaderMaterial blend ? CaveTexture(blend, "mud_albedo") :
                (earth as StandardMaterial3D)?.AlbedoTexture;
            using var image = texture?.GetImage() ??
                throw new InvalidOperationException("The rendered dirt clearing requires its original earth texture.");
            Require(image.HasMipmaps(), "The cave earth material must retain mipmapped native detail.");
            var sample = image.GetPixel(image.GetWidth() / 2, image.GetHeight() / 2);
            Require(sample.R > sample.G && sample.G > sample.B,
                "The clearing must render as warm earth rather than reuse the rock or grass material.");
            if (earth is ShaderMaterial mud)
            {
                Require(sample.R < .42f && sample.A is > .65f and < .85f,
                    "The cave clearing must use dark, damp mud rather than dry light-colored earth.");
                using var normalImage = CaveTexture(mud, "mud_normal").GetImage();
                Require(normalImage.HasMipmaps(), "The cave mud relief must retain mipmapped native detail.");
            }
            using var arrays = mesh.SurfaceGetArrays(0);
            var opacity = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            Require(opacity.Any(color => color.A == 0) && opacity.Any(color => color.A == 1),
                "The irregular dirt apron must retain both a solid floor and an explicit feathered border.");
            GD.Print($"TERMCITY_CAVE_DIRT_OK triangles={ground.Count} material={earth.ResourceName} " +
                $"floor-height={cave.GroundHeight + FootpathArtwork.SurfaceLift:0.000} outline=irregular");

            bool Matches(Vector3 local, NVector3 world) =>
                (rendered.Transform * local).DistanceTo(new(world.X, world.Y, world.Z)) < .001f;
        }

        async Task VerifySceneLifecycle()
        {
            host.Map.SetPerspective(true);
            var originalNodes = CaveNodes();
            Require(originalNodes.Length == game.Map.Caves.Count,
                "Each seeded world cave needs exactly one scene shell, not only the active settlement cave.");
            var stone = CaveRockMaps(originalNodes[0].Mesh!.SurfaceGetMaterial(0));
            var retainedMaps = stone.Select(texture => texture.GetInstanceId()).ToArray();
            var legacyConfig = game.Config with { CaveScouting = false, PersistentEnemyCave = false };
            session.NewGame(legacyConfig);
            await SyncReplacement();
            Require(session.Game.Map.Caves.Count == 0 && CaveNodes().Length == 0 &&
                originalNodes.All(node => !GodotObject.IsInstanceValid(node) || !node.IsInsideTree()),
                "New City with no caves must immediately detach every old cave node instead of retaining ghost geometry.");
            string path = ProjectSettings.GlobalizePath("user://smoke/cave/zero-cave-lifecycle.json");
            SaveGameStore.Save(session.Game, path);
            session.NewGame(game.Config);
            await SyncReplacement();
            var replacement = CaveNodes();
            Require(!ReferenceEquals(session.Game.Map, game.Map) && session.Game.Settlement is null &&
                session.Game.Map.Caves.Count > 0 &&
                replacement.Length == session.Game.Map.Caves.Count &&
                replacement.All(node => CaveRockMaps(node.Mesh!.SurfaceGetMaterial(0))
                    .Select(texture => texture.GetInstanceId()).SequenceEqual(retainedMaps)),
                "A new seeded map must mount its own cave nodes before founding while retaining borrowed shared stone maps.");
            Require(session.LoadFrom(path), "The zero-cave legacy-rule lifecycle save must load through the real session API.");
            await SyncReplacement();
            Require(!session.Game.Config.CaveScouting && session.Game.Map.Caves.Count == 0 && CaveNodes().Length == 0 &&
                replacement.All(node => !GodotObject.IsInstanceValid(node) || !node.IsInsideTree()),
                "Loading a zero-cave map must clear the replacement world's cave nodes and picking state.");
            GD.Print($"TERMCITY_CAVE_LIFECYCLE_OK new-city=zero-caves world-replacement=seeded-before-founding " +
                $"legacy-load=zero-caves ghost-nodes=0 shared-maps=retained geometry-cache=reset save={path}");

            MeshInstance3D[] CaveNodes() => Descendants(view).OfType<MeshInstance3D>().Where(node =>
                node.IsVisibleInTree() && node.Mesh is { } mesh && mesh.GetSurfaceCount() > 0 &&
                IsCaveShell(mesh.SurfaceGetMaterial(0))).ToArray();
            async Task SyncReplacement()
            {
                session.ClosePrompt();
                host.Map.Invalidate(true);
                host.Map.RefreshCells();
                view.Sync(session, host.Map.Size);
                await Frames(host);
            }
        }

        NVector3 At(float lateral, float depth)
        {
            var point = cave.World(new(lateral, depth));
            return new(point.X, cave.GroundHeight + .1f, point.Y);
        }
        NVector3 Sweep(NVector3 from, NVector3 to, float radius, float height)
        {
            var current = collision.Move(from, -NVector3.UnitY * .3f, radius, height).Feet;
            var delta = (to - from) / 90;
            for (int step = 0; step < 90; step++)
                current = collision.Move(current, delta - NVector3.UnitY * .01f, radius, height).Feet;
            return current;
        }
        async Task ShowMouth()
        {
            session.SetZoom(-1);
            session.ClosePrompt();
            view.Rotate(Mathf.RadToDeg(MathF.Atan2(cave.Forward.X, cave.Forward.Y)) + 25 - view.Azimuth);
            host.Map.RefreshCells();
            await Frames(host);
            session.CenterOn(new((int)focus.X, (int)focus.Y));
            view.SetCameraOffset(session, Vector2.Zero);
            await Frames(host);
            session.ClosePrompt();
            await RefreshFixtureUi();
        }
        async Task RefreshFixtureUi()
        {
            Require(game.Paused, "Fixture UI refresh must not advance the game clock.");
            Rect2[]? previous = null;
            int stable = 0;
            for (int pass = 0; pass < 12 && stable < 2; pass++)
            {
                host._Process(.1);
                Require(game.Paused, "Normal fixture presentation must keep the game clock paused.");
                var frames = new[] { "FounderHud", "FounderMana", "FounderEquipment", "FounderStatus", "FounderCommand" }
                    .Select(name => host.Map.GetNode<TerminalFrame>(name)).ToArray();
                foreach (var frame in frames)
                {
                    frame.QueueSort();
                    foreach (var container in Descendants(frame).OfType<Container>()) container.QueueSort();
                }
                await Frames(host);
                var current = frames.Where(frame => frame.IsVisibleInTree()).Select(frame => frame.GetRect()).ToArray();
                stable = !host.HeroPreparing && previous is not null && previous.SequenceEqual(current) ? stable + 1 : 0;
                previous = current;
            }
            Require(stable >= 2, "Founder HUD layout must settle before a cave capture.");
            HeroSmoke.VerifyAttributeHud(host);
            using var image = host.GetViewport().GetTexture().GetImage();
            foreach (var frame in new[] { "FounderHud", "FounderMana", "FounderEquipment", "FounderStatus", "FounderCommand" }
                .Select(name => host.Map.GetNode<TerminalFrame>(name)).Where(frame => frame.IsVisibleInTree()))
            {
                var labels = Descendants(frame).OfType<Label>().Where(label => label.IsVisibleInTree()).ToArray();
                Require(frame.Size.Y <= 180 && labels.Any(label => !string.IsNullOrWhiteSpace(label.Text)),
                    $"A real compact, populated HUD must be drawn, not an empty terminal panel: {frame.Name}={frame.GetRect()}.");
                bool ink = labels.Where(label => !string.IsNullOrWhiteSpace(label.Text)).Any(label =>
                {
                    var rect = label.GetGlobalRect();
                    var expected = label.GetThemeColor("font_color");
                    for (int y = Math.Max(0, (int)rect.Position.Y); y < Math.Min(image.GetHeight(), rect.End.Y); y++)
                        for (int x = Math.Max(0, (int)rect.Position.X); x < Math.Min(image.GetWidth(), rect.End.X); x++)
                        {
                            var pixel = image.GetPixel(x, y);
                            if (Math.Abs(pixel.R - expected.R) + Math.Abs(pixel.G - expected.G) + Math.Abs(pixel.B - expected.B) < .1f)
                                return true;
                        }
                    return false;
                });
                Require(ink, $"The rendered {frame.Name} must contain actual label ink, not only a blank frame.");
                GD.Print($"TERMCITY_CAVE_HUD name={frame.Name} rect={frame.GetRect()} " +
                    $"text={string.Join(" | ", labels.Select(label => label.Text.Replace('\n', ' ')))}");
            }
        }
        void VerifyMarker(string kind)
        {
            Require(host.Minimap.CaveMarkerPoint.HasValue, $"The early {kind} must draw a cave marker.");
            var expectedPoint = host.Minimap.HeroChartActive
                ? host.Minimap.ChartScreenPoint(new(cave.Mouth.X + .5f, cave.Mouth.Y + .5f))
                : host.Minimap.ScreenPoint(cave.Mouth);
            Require(host.Minimap.CaveMarkerPoint!.Value.DistanceTo(expectedPoint) < .01f,
                $"The visible {kind} marker must identify the actual physical cave mouth.");
            var point = host.Minimap.GlobalPosition + host.Minimap.CaveMarkerPoint!.Value;
            using var image = host.GetViewport().GetTexture().GetImage();
            bool ink = false;
            var expected = new Color("#d2bea0");
            for (int y = (int)point.Y - 6; y <= point.Y + 6; y++)
                for (int x = (int)point.X - 6; x <= point.X + 6; x++)
                    if (x >= 0 && y >= 0 && x < image.GetWidth() && y < image.GetHeight())
                    {
                        var color = image.GetPixel(x, y);
                        ink |= Math.Abs(color.R - expected.R) + Math.Abs(color.G - expected.G) + Math.Abs(color.B - expected.B) < .08f;
                    }
            Require(ink && game.HighestPopulation < 100, $"The actual early {kind} capture must contain the cave arch.");
        }
        async Task WalkFounder()
        {
            const float founderLane = 2; // Leave the real cave scout's centre lane unobstructed.
            var hero = game.Hero ?? throw new InvalidOperationException("The normal cave fixture must retain its founder.");
            var original = hero.Position;
            bool grounded = hero.Grounded;
            float velocity = hero.VelocityY;
            float originalYaw = hero.Yaw, originalPitch = hero.Pitch;
            float yaw = MathF.Atan2(cave.Forward.X, cave.Forward.Y);
            SetPosition(At(founderLane, -4));
            session.SetHeroCollision(view.CaptureHeroCollision(session, game.Hero!.Position));
            Require(session.ToggleHeroControl(), "The real founder must be possessable at the cave.");
            await Walk(1, yaw, 65);
            Require(NVector2.Distance(new(game.Hero!.X, game.Hero.Z), new(At(founderLane, 5).X, At(founderLane, 5).Z)) < 1.6f,
                $"Actual worker-driven founder input must enter through the cave mouth: {game.Hero.Position}.");
            await Walk(0, yaw + Mathf.Pi, 1);
            view.HeroLookYaw = yaw + Mathf.Pi;
            view.HeroLookPitch = 0;
            host.Map.RefreshCells();
            await RefreshFixtureUi();
            VerifyMarker("chart");
            if (!game.Config.CaveScouting)
                Require(host.Minimap.ChartContacts.Count == 0, "The known cave marker must not fabricate enemy contacts.");
            else
            {
                var presented = session.PresentedSiege ??
                    throw new InvalidOperationException("The scouting chart needs its actual presented settlement.");
                var expected = new List<HeroChartContact>();
                foreach (var enemy in presented.Enemies)
                    if (host.Minimap.ChartProjection.TryContact(game.Map, game.Hero!, presented, enemy, out var contact))
                        expected.Add(contact);
                Require(host.Minimap.ChartContacts.SequenceEqual(expected),
                    "The scouting chart must show precisely the real in-range contacts, never a contact invented by its cave marker.");
            }
            await Capture(host, Variant("founder-inside-chart"));
            await Walk(-1, yaw, 65);
            Require(NVector2.Distance(new(game.Hero.X, game.Hero.Z), new(At(founderLane, -4).X, At(founderLane, -4).Z)) < .25f,
                $"The actual founder must walk back out through the same mouth: actual={game.Hero.Position}, " +
                $"expected={At(founderLane, -4)}, blocked={game.Hero.GeometryBlocked}, " +
                $"enemies={string.Join(';', game.Settlement!.Enemies.Select(enemy => $"{enemy.Id}@{enemy.X},{enemy.Y}"))}.");
            SetPosition(At(12, -4));
            session.SetHeroCollision(view.CaptureHeroCollision(session, game.Hero.Position));
            await Walk(1, yaw, 65);
            Require(NVector3.Distance(game.Hero.Position, At(12, 5)) > 5,
                "Actual founder input must stop at the physical pillar, not only a Contains query.");
            session.LeaveHeroControl();
            SetPosition(original);
            Set(nameof(HeroState.Grounded), grounded);
            Set(nameof(HeroState.VelocityY), velocity);
            Set(nameof(HeroState.Yaw), originalYaw);
            Set(nameof(HeroState.Pitch), originalPitch);
            var restored = view.CaptureHeroCollision(session, original);
            Require(restored.Ready, "The restored founder needs its own ready collision neighborhood.");
            Require(restored.TryResolvePenetration(original, HeroState.Radius, HeroState.Height, out var clear),
                "The founder fixture must restore to real, prepared body-clear world geometry.");
            SetPosition(clear);
            session.SetHeroCollision(restored);
            await Walk(0, originalYaw, 2);
            Require(game.Hero!.CollisionReady && !game.Hero.GeometryBlocked &&
                restored.Contains(game.Hero.Position, HeroState.Radius, HeroState.Height),
                "Normal worker ticks must confirm the restored founder is clear before immigration and emerging captures.");
            game.Paused = true;
            await RefreshFixtureUi();
            GD.Print("TERMCITY_CAVE_FOUNDER_OK worker-input=enter,exit,pillar-blocked chart=visible-before100");

            async Task Walk(float forward, float heading, int steps)
            {
                game.Paused = false;
                for (int i = 0; i < steps; i++)
                {
                    session.SetHeroInput(forward, 0, heading, HeroButtons.None);
                    session.UpdateResponsive(.05);
                    while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
                    {
                        session.UpdateResponsive(0);
                        await Task.Delay(1);
                    }
                }
                session.SetHeroInput(0, 0, heading, HeroButtons.None);
                game.Paused = true;
            }
            void Set(string property, object value) => typeof(HeroState).GetProperty(property)!.SetValue(game.Hero, value);
            void SetPosition(NVector3 position)
            {
                Set(nameof(HeroState.X), position.X);
                Set(nameof(HeroState.Y), position.Y);
                Set(nameof(HeroState.Z), position.Z);
                Set(nameof(HeroState.Grounded), true);
                Set(nameof(HeroState.VelocityY), 0f);
            }
        }
        string? Variant(string suffix) => capture is null ? null : Path.ChangeExtension(capture, suffix + ".png");
    }

    private static bool IsCaveShell(Material? material) => material is not null &&
        (material.ResourceName == PerspectiveCity.CaveStoneMaterialName ||
            material.ResourceName == PerspectiveCity.CaveTerrainMaterialName);

    private static Texture2D CaveTexture(ShaderMaterial material, string name) =>
        material.GetShaderParameter(name).AsGodotObject() as Texture2D ??
            throw new InvalidOperationException($"Cave material is missing its shared {name} map.");

    private static Texture2D[] CaveRockMaps(Material material) => material switch
    {
        ShaderMaterial blend => [CaveTexture(blend, "rock_albedo"), CaveTexture(blend, "rock_normal"),
            CaveTexture(blend, "rock_roughness")],
        StandardMaterial3D stone => [stone.AlbedoTexture ?? throw new InvalidOperationException("Missing cave albedo."),
            stone.NormalTexture ?? throw new InvalidOperationException("Missing cave normal map."),
            stone.RoughnessTexture ?? throw new InvalidOperationException("Missing cave roughness map.")],
        _ => throw new InvalidOperationException("The cave must use its original rock maps or the shared terrain blend."),
    };

}
