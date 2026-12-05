using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using static TermCity.GodotApp.SettlementSmoke;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace TermCity.GodotApp;

internal static class CaveScoutingSmoke
{
    private readonly record struct Fixture(CellRect Bounds, int CaveId, double ReportSeconds);

    internal static async Task Run(Main host, string? capturePath)
    {
        Require(DisplayServer.GetName() != "headless", "Scout behavior smoke requires actual rendered native frames.");
        var session = host.Session;
        var game = session.Game;
        Require(game.Settlement is null && game.Config.CaveScouting && game.Config.PersistentEnemyCave &&
            game.Config.StandardHousingPilot && game.Config.ManualStarterUtilities && !game.Config.GenerateRoads &&
            !game.Map.RoadCells.Any() && game.Map.Caves.Count > 0 &&
            game.Map.Caves.All(cave => cave.GeometryVersion == 2),
            "Scout smoke needs fresh normal rules, seeded version-two world caves, and no generated roads.");
        host.SetProcess(false);
        game.Paused = true;
        foreach (var player in Descendants(host).OfType<AudioStreamPlayer>()) player.VolumeDb = -80;
        while (session.BackgroundSimulationPending || session.PendingSimulationSeconds > 0)
        {
            session.UpdateResponsive(0);
            await Task.Delay(1);
        }
        var window = host.GetWindow();
        var originalSize = window.Size;
        try
        {
            var fixture = await FindFixture(host);
            var founded = game.FoundSettlement(fixture.Bounds);
            Require(founded.Success, founded.Message);
            var state = game.Settlement ?? throw new InvalidOperationException("The selected legal founding site was not committed.");
            var cave = game.Map.Caves.Single(cave => cave.Id == fixture.CaveId);
            Require(game.HighestPopulation < 100 && state.WaveNumber == 0 && state.QueuedEnemyCount == 0,
                "Founding must not create an automatic raid or inject a population milestone.");
            session.ClosePrompt();
            host.Map.SetPerspective(true);
            session.SetZoom(0);
            var view = host.Map.Perspective ?? throw new InvalidOperationException("Perspective rendering was not created.");
            view.Rotate(Mathf.RadToDeg(MathF.Atan2(cave.Forward.X, cave.Forward.Y)) + 25 - view.Azimuth);
            var cameraTarget = cave.Mouth;
            session.CenterOn(cameraTarget);
            view.SetCameraOffset(session, Vector2.Zero);
            host.Map.Invalidate(true);
            var sidebar = Descendants(host).OfType<CityPanel>().Single();
            var section = Descendants(sidebar).OfType<VBoxContainer>().Single(node => node.Name == "NextWaveSection");
            var status = Descendants(section).OfType<Label>().Single(node => node.Name == "NextWaveCountdown");
            var progress = Descendants(section).OfType<ProgressBar>().Single(node => node.Name == "NextWaveProgress");
            double clock = 0;
            var founder = game.Hero ?? throw new InvalidOperationException("Fresh scouting rules must retain the living founder.");
            var foundingCollision = view.CaptureHeroCollision(session, founder.Position);
            Require(foundingCollision.Ready && view.HeroWallCollisionBuilds > 0,
                "Founding collision must capture real walls before the renderer's first map sync.");
            await Refresh();
            VerifyActivity("Scouts pending");
            VerifyCaveMesh(cave);
            VerifyTooltipTheme();
            await VerifyNarrow("Scouts pending", "pending");
            for (int step = 0; step < 30 && !state.CaveScouts.Any(mission => mission.ScoutId.HasValue); step++)
                await Step(.1);
            Require(state.Enemies.Any(enemy => state.IsCaveScout(enemy.Id) && enemy.Health > 0),
                "The pending launch must produce a live scout before the sidebar claims active searching.");
            VerifyActivity("Scouts searching");
            await VerifyNarrow("Scouts searching", "searching");
            await Capture(host, Variant("searching"));

            SiegeEnemy? scout = null;
            Vector3? firstRendered = null;
            int? firstPose = null;
            bool visibleEmergence = false, renderedMotion = false, returning = false;
            double? discovery = null, report = null;
            for (int step = 0; step < 450 && !Selected().Reported; step++)
            {
                await Step(.1);
                var mission = Selected();
                Require(game.HighestPopulation < 100 && state.WaveNumber == 0 &&
                    state.QueuedEnemyCount == 0 && state.Enemies.All(enemy => state.IsCaveScout(enemy.Id)),
                    "Every pre-report frame must stay below 100 with real scouts only and no attackers.");
                if (mission.ScoutId is { } id)
                {
                    scout = state.Enemies.Single(enemy => enemy.Id == id);
                    var rendered = view.RenderedEnemyPosition(id);
                    Require(rendered.HasValue && view.RenderedActorPoseHashes().TryGetValue((false, id), out _),
                        "A live scout must have actual rendered rig transforms before the population gate.");
                    var at = rendered!.Value;
                    VerifyUploadedActor(at);
                    int pose = view.RenderedActorPoseHashes()[(false, id)];
                    firstRendered ??= at;
                    firstPose ??= pose;
                    renderedMotion |= at.DistanceTo(firstRendered.Value) > .25f && pose != firstPose.Value;
                    if (mission.HasEmerged && !visibleEmergence)
                    {
                        Require(new Rect2(Vector2.Zero, host.Map.Size).HasPoint(view.ScreenPoint(at)) &&
                            view.PickSiegeActor(view.ScreenPoint(at), out bool friendly, out int picked) &&
                            !friendly && picked == id,
                            "The emerged scout must be visibly frontmost-pickable, not hidden behind the cave shell.");
                        visibleEmergence = true;
                        await Capture(host, Variant("emerged-before-100"));
                    }
                    if (mission.Returning)
                    {
                        discovery ??= clock;
                        Require(mission.HasEmerged, "A scout cannot discover the settlement while still spawned inside its cave.");
                        VerifyActivity("Scout returning");
                        if (!returning) await Capture(host, Variant("returning-before-100"));
                        returning = true;
                    }
                }
                if (step % 20 == 0)
                    GD.Print($"TERMCITY_SCOUT_NATIVE_TRACE time={clock:0.0} cave={cave.Id} " +
                        $"state={state.InspectCaveScout(game, cave.Id)} ui={status.Text}");
            }
            Require(Selected().Reported && scout is not null && visibleEmergence && renderedMotion && returning,
                $"A real rendered scout must emerge, move, discover and physically report within the bounded fixture: " +
                $"preflight={fixture.ReportSeconds:0.0}s actual={clock:0.0}s.");
            report = clock;
            var home = cave.Lane(2);
            Require(NVector2.Distance(new((float)scout!.X, (float)scout.Y), new(home.X + .5f, home.Y + .5f)) < .001f &&
                state.Enemies.All(enemy => enemy.Id != scout.Id),
                "The reported scout must actually reach its own home coordinate before its actor retires.");
            VerifyActivity("Report: needs 100");
            await Capture(host, Variant("reported-needs-100"));
            await VerifyNarrow("Report: needs 100", "needs-100");

            SeedPermanentMilestone(game);
            game.Touch();
            Require(session.Prompt?.Title == MilestoneReport.Title,
                "The diagnostic milestone must produce its real announcement before continuing sidebar checks.");
            session.ClosePrompt();
            await Refresh();
            Require(game.HighestPopulation == 100 && state.WaveNumber == 0 && Selected().PreparationSeconds > 0,
                "The diagnostic milestone must not skip the reported cave's actual preparation timer.");
            GD.Print($"TERMCITY_SCOUT_MILESTONE_DIAGNOSTIC permanent-population=100 actual-population={game.Stats.Population} " +
                $"immigration-claim=false time={clock:0.0}");
            VerifyActivity("Raid prep ", prefix: true);
            Require(status.Modulate != Colors.White, "The preparation warning must preserve its visible colored text.");
            string pausedText = status.Text;
            double preparation = Selected().PreparationSeconds;
            await Refresh();
            await Frames(host);
            Require(status.Text == pausedText && Selected().PreparationSeconds == preparation,
                "Paused native frames must freeze both the actual preparation timer and visible warning.");
            await VerifyNarrow("Raid prep ", "preparation", prefix: true);
            for (int step = 0; step < 11; step++) await Step(.1);
            VerifyActivity("Raid prep ", prefix: true);
            Require(Selected().PreparationSeconds < preparation - 1 && status.Text != pausedText,
                "The visible M:SS preparation countdown must decrease with actual simulation time.");
            await Capture(host, Variant("preparation-countdown"));
            double milestoneClock = report.Value;
            for (int step = 0; step < 200 && state.WaveNumber == 0; step++) await Step(.1);
            Require(state.WaveNumber == 1 && clock - milestoneClock >= preparation - .2,
                "The first raid must wait for physical reporting, the seeded 100 milestone and real preparation.");

            var origin = state.Cave ?? throw new InvalidOperationException("The first raid has no committed cave origin.");
            Require(game.Map.Caves.Contains(origin) && state.CaveScouts.Any(mission =>
                mission.CaveId == origin.Id && mission.Reported),
                "The committed source must be an actual seeded cave with permanent report knowledge.");
            var raid = state.Enemies.Where(enemy => !state.IsCaveScout(enemy.Id)).ToArray();
            var kinds = raid.Select(enemy => enemy.Kind).Concat(state.QueuedAssailants.Select(member => member.Kind)).ToArray();
            Require(kinds.Length == 24 && kinds.Count(kind => kind == SiegeEnemyKind.Orc) == 3 &&
                kinds.Count(kind => kind == SiegeEnemyKind.ArmoredGoblin) == 21,
                "The real first reported raid must share one global 24 budget: three Orcs and 21 armored goblins.");
            Require(state.QueuedAssailants.All(member => member.CaveId == origin.Id) &&
                raid.All(enemy => state.CaveEnemyOrigins.TryGetValue(enemy.Id, out int id) && id == origin.Id),
                "Every actual released or queued raider must retain the committed origin.");
            cameraTarget = origin.Mouth;
            session.CenterOn(cameraTarget);
            view.Rotate(Mathf.RadToDeg(MathF.Atan2(origin.Forward.X, origin.Forward.Y)) + 25 - view.Azimuth);
            view.SetCameraOffset(session, Vector2.Zero);
            for (int step = 0; step < 25; step++) await Step(.1);
            raid = state.Enemies.Where(enemy => !state.IsCaveScout(enemy.Id)).ToArray();
            Require(raid.Length + state.QueuedEnemyCount == 24 && state.QueuedEnemyCount > 0 &&
                raid.Any(enemy => enemy.Kind == SiegeEnemyKind.Orc) &&
                raid.Any(enemy => enemy.Kind == SiegeEnemyKind.ArmoredGoblin),
                "Actual grouped emergence must keep the finite budget and both visible first-raid species.");
            foreach (var enemy in raid)
            {
                var at = view.RenderedEnemyPosition(enemy.Id);
                Require(at.HasValue, "Every released first group member must have a rendered native rig.");
                VerifyUploadedActor(at!.Value);
            }
            Require(progress.IsVisibleInTree() && status.Text.StartsWith("Raid:", StringComparison.Ordinal) &&
                status.Text.Contains("emerging", StringComparison.Ordinal),
                "The visible UI must switch from preparation to actual emerging raiders and enable the real raid timer bar.");
            await Capture(host, Variant("actual-first-raid"));
            await VerifyNarrow("Raid:", "emerging", prefix: true);
            var armored = raid.First(enemy => enemy.Kind == SiegeEnemyKind.ArmoredGoblin);
            host.SetProcess(true);
            await ArmoredGoblinSmoke.Verify(host, armored.Id, capturePath);
            host.SetProcess(false);
            var cleared = game.DebugRemoveGoblins();
            Require(cleared.Success, cleared.Message);
            // Diagnostic expired timer: do not advance or fabricate a second raid.
            typeof(SettlementState).GetProperty(nameof(SettlementState.NextWaveSeconds))!.SetValue(state, 0d);
            await Refresh();
            Require(state.WaveNumber == 1 && !state.AssaultUnfinished && progress.Value == 0,
                "The expired-raid UI diagnostic needs a finished first assault and an actually empty countdown.");
            VerifyActivity("Raid pending");
            await VerifyNarrow("Raid pending", "raid-pending");
            GD.Print($"TERMCITY_CAVE_SCOUTING_BEHAVIOR_OK seed={game.Config.Seed} site={fixture.Bounds} caves={game.Map.Caves.Count} " +
                $"scout-rendered-before100=true emerged=true discovery={discovery:0.0}s report={report:0.0}s " +
                $"raid-observed={clock:0.0}s origin={origin.Id} budget=24 orcs=3 armored=21 " +
                $"ui=pending,searching,returning,needs100,preparation,emerging,raid-pending " +
                $"wave0-bar=hidden widths=960,640 tooltip=shared-frame");

            CaveScoutStatus Selected() => state.CaveScouts.Single(mission => mission.CaveId == cave.Id);

            async Task Step(double seconds)
            {
                game.Speed = GameSpeed.Medium;
                game.Paused = false;
                session.Update(seconds);
                game.Paused = true;
                clock += seconds;
                await Refresh();
            }

            async Task Refresh()
            {
                Require(game.Paused, "Native presentation refresh must not advance the scout clock.");
                host._Process(0);
                sidebar.Refresh();
                await Frames(host);
                host.Map.RefreshCells();
                session.CenterOn(cameraTarget);
                view.Sync(session, host.Map.Size);
                await Frames(host);
            }

            void VerifyActivity(string expected, bool prefix = false)
            {
                Require(session.Prompt is null, "Sidebar checks must not run behind a modal prompt.");
                Require(section.IsVisibleInTree() && status.IsVisibleInTree() &&
                    Descendants(section).OfType<Label>().Any(label => label.IsVisibleInTree() && label.Text == "CAVE ACTIVITY") &&
                    (prefix ? status.Text.StartsWith(expected, StringComparison.Ordinal) : status.Text == expected),
                    $"Actual native CAVE ACTIVITY label mismatch: expected={expected} actual={status.Text}.");
                Require(progress.Visible == (state.WaveNumber > 0),
                    "The actual countdown control must remain hidden before the first raid, not display a fake full bar.");
                Require(sidebar.GetGlobalRect().Grow(1).Encloses(section.GetGlobalRect()) &&
                    section.GetGlobalRect().Grow(1).Encloses(status.GetGlobalRect()),
                    "The live cave activity warning must remain inside its visible sidebar section.");
                float textWidth = status.GetThemeFont("font").GetStringSize(status.Text, HorizontalAlignment.Left,
                    -1, status.GetThemeFontSize("font_size")).X;
                Require(textWidth <= status.Size.X + 1,
                    $"The actual cave warning must not be ellipsized or clipped: text={status.Text} width={textWidth}/{status.Size.X}.");
                Require(status.TooltipText.Contains(status.Text, StringComparison.Ordinal) &&
                    status.TooltipText.Contains("return home", StringComparison.Ordinal),
                    "The live status tooltip must explain the actual scout/report gates.");
            }

            async Task VerifyNarrow(string expected, string suffix, bool prefix = false)
            {
                foreach (int width in new[] { 960, 640 })
                {
                    window.Size = new(width, Main.MinimumWindowHeight);
                    await Refresh();
                    VerifyActivity(expected, prefix);
                    VerifyTooltipTheme();
                    await Capture(host, Variant($"{suffix}-{width}"));
                }
                window.Size = originalSize;
                await Refresh();
            }

            void VerifyTooltipTheme()
            {
                Require(host.Theme.GetStylebox("panel", "TooltipPanel") is StyleBoxTexture,
                    "The existing tooltip surface must use the shared terminal frame.");
                var style = (StyleBoxTexture)host.Theme.GetStylebox("panel", "TooltipPanel");
                using var image = style.Texture.GetImage();
                Require(image.GetPixel(0, 16) == Colors.White && image.GetPixel(4, 16) == Colors.White &&
                    image.GetPixel(2, 16) == Colors.Black && image.GetPixel(16, 16) == Colors.Black &&
                    new[] { Side.Left, Side.Top, Side.Right, Side.Bottom }.All(side =>
                        style.GetContentMargin(side) == TerminalFrame.Inset && style.GetTextureMargin(side) == TerminalFrame.Inset),
                    "Cave status tooltips must retain two white lines, black background and the shared content inset.");
            }

            void VerifyUploadedActor(Vector3 position)
            {
                bool uploaded = Descendants(view).OfType<MultiMeshInstance3D>().Any(node =>
                {
                    if (!node.IsVisibleInTree() || node.Multimesh is not { } mesh) return false;
                    int count = mesh.VisibleInstanceCount < 0 ? mesh.InstanceCount : Math.Min(mesh.InstanceCount, mesh.VisibleInstanceCount);
                    for (int index = 0; index < count; index++)
                        if ((node.GlobalTransform * mesh.GetInstanceTransform(index)).Origin.DistanceTo(position) < .001f) return true;
                    return false;
                });
                Require(uploaded, "A recorded actor pose must exist in the actual visible MultiMesh buffer, not only simulation state.");
            }

            void VerifyCaveMesh(SettlementCave descriptor)
            {
                var triangles = CaveArtwork.Mesh(descriptor).Triangles;
                var samples = triangles.Where(face => NVector3.Cross(face.B - face.A, face.C - face.A).LengthSquared() > 1e-10f)
                    .Select(face => (face.A + face.B + face.C) / 3).Select(at => new Vector3(at.X, at.Y, at.Z)).ToArray();
                Require(samples.Any(at => new Rect2(Vector2.Zero, host.Map.Size).HasPoint(view.ScreenPoint(at)) &&
                    view.PickNaturalFeature(view.ScreenPoint(at), out var owner) && owner == descriptor.Mouth),
                    "An actual nondegenerate version-one mesh surface centroid must pick its seeded cave.");
            }

            string? Variant(string suffix) => capturePath is null ? null : Path.ChangeExtension(capturePath, suffix + ".png");
        }
        finally
        {
            game.Paused = true;
            window.Size = originalSize;
            host.SetProcess(true);
        }
    }

    private static void SeedPermanentMilestone(CityGame game)
    {
        // Diagnostic milestone only: do not stamp households or claim normal immigration.
        typeof(CityGame).GetProperty(nameof(CityGame.HighestPopulation))!.SetValue(game, 100);
        typeof(CityGame).GetProperty(nameof(CityGame.HighestMilestone))!.SetValue(game, 100);
    }

    private static async Task<Fixture> FindFixture(Main host)
    {
        var game = host.Session.Game;
        int attempted = 0;
        foreach (var cave in game.Map.Caves)
            foreach (int size in new[] { 64, 48, 40 })
                foreach (int turn in new[] { 0, 1, 3, 2 })
                    foreach (int shift in new[] { 0, -8, 8, -16, 16, -24, 24 })
                    {
                        var side = (BaileyGateSide)(((int)cave.Facing + turn) % 4);
                        int clearance = GameMap.CaveFoundingClearance;
                        var rock = cave.Reservation;
                        CellRect area = side switch
                        {
                            BaileyGateSide.Right => new CellRect(rock.Right + clearance + 1, cave.Mouth.Y - size / 2 + shift, size, size),
                            BaileyGateSide.Left => new(rock.X - clearance - size, cave.Mouth.Y - size / 2 + shift, size, size),
                            BaileyGateSide.Bottom => new(cave.Mouth.X - size / 2 + shift, rock.Bottom + clearance + 1, size, size),
                            _ => new(cave.Mouth.X - size / 2 + shift, rock.Y - clearance - size, size, size),
                        };
                        if (game.SettlementPlacementError(area) is not null) continue;
                        Require(++attempted <= 24, "No bounded legal native scouting fixture was found within 24 candidate simulations.");
                        var probe = game.CreateSimulationSnapshot();
                        var result = probe.FoundSettlement(area);
                        Require(result.Success, result.Message);
                        probe.Paused = false;
                        probe.Speed = GameSpeed.Medium;
                        CaveScoutStatus? reported = null;
                        double reportTime = 0;
                        for (int step = 1; step <= 300 && reported is null && probe.HighestPopulation < 100; step++)
                        {
                            probe.Update(.1);
                            reported = probe.Settlement!.CaveScouts.FirstOrDefault(mission => mission.Reported);
                            reportTime = step * .1;
                        }
                        if (reported is not null && reported.HasEmerged && probe.HighestPopulation < 100)
                        {
                            SeedPermanentMilestone(probe);
                            for (int step = 0; step < 200 && probe.Settlement!.WaveNumber == 0; step++) probe.Update(.1);
                            if (probe.Settlement!.WaveNumber == 1)
                            {
                                GD.Print($"TERMCITY_SCOUT_NATIVE_FIXTURE seed={game.Config.Seed} site={area} cave={reported.CaveId} " +
                                    $"physical-report={reportTime:0.0}s candidate={attempted} population-milestone=diagnostic");
                                return new(area, reported.CaveId, reportTime);
                            }
                        }
                        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
        throw new InvalidOperationException("No legal seeded cave site completed the bounded physical report and raid preflight.");
    }
}
