using System.Reflection;
using Godot;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using static TermCity.GodotApp.SettlementSmoke;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace TermCity.GodotApp;

internal static class ArmoredGoblinSmoke
{
    internal static Task Verify(Main host, int enemyId, string? capturePath)
    {
        var session = host.Session;
        Require(session.Game.Paused && !session.BackgroundSimulationPending && session.PendingSimulationSeconds == 0 &&
            !session.HeroControlled && session.Prompt is null,
            "Armor review requires a paused, drained, unpossessed raid without a modal prompt.");
        var siege = session.Game.Settlement ?? throw new InvalidOperationException("Armor review needs the actual first raid.");
        var enemy = siege.Enemies.Single(unit => unit.Id == enemyId);
        Require(siege.WaveNumber > 0 && enemy.Kind == SiegeEnemyKind.ArmoredGoblin &&
            enemy.Health > 0 && !siege.IsCaveScout(enemy.Id),
            "Armor review must start from a live armored goblin actually emitted by the raid, not a scout or stamped substitute.");
        Require(DisplayServer.GetName() != "headless" && host.Map.PerspectiveEnabled,
            "Armor review needs the actual graphical perspective renderer.");
        return host.Map.Perspective!.VerifyArmoredGoblinArtwork(host, enemy, capturePath);
    }
}

public partial class PerspectiveCity
{
    private readonly record struct GoblinDiagnosticPart(int Color, Transform3D Transform);

    internal async Task VerifyArmoredGoblinArtwork(Main host, SiegeEnemy original, string? capturePath)
    {
        var session = host.Session;
        var game = session.Game;
        var siege = game.Settlement!;
        string savedGame = SaveGameStore.Serialize(game);
        bool processing = host.IsProcessing(), actorsVisible = _siegeActors.Visible;
        double zoom = session.ZoomLevel;
        float azimuth = Azimuth;
        var center = new Pos(session.CameraX + session.VisibleCellsX / 2, session.CameraY + session.VisibleCellsY / 2);
        var offset = _cameraOffset;
        var inverse = _rigInverse;
        var deathTransform = _deathActorTransform;
        bool charred = _deathCharred;
        int reused = ActorRigsReusedLastFrame, deathsDrawn = DeathsDrawn;
        var savedDeaths = siege.Deaths.ToArray();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var deaths = typeof(SettlementState).GetField("_deaths", flags)?.GetValue(siege) as List<SiegeDeath> ??
            throw new InvalidOperationException("The existing death-rendering diagnostic list is unavailable.");
        Require(_capturingRig is null, "Armor review cannot interrupt an in-progress actor-rig capture.");
        const int diagnosticId = int.MinValue + 1;
        Require(!_actorRigs.ContainsKey((false, diagnosticId)), "The bounded armor diagnostic rig slot is already occupied.");
        var root = new Node3D { Name = "PosedGoblinArtworkDiagnostic" };
        var instances = new Dictionary<int, MultiMeshInstance3D>();
        var meshes = new List<MultiMesh>();
        var diagnosticBatches = new Dictionary<int, List<Transform3D>>();
        var label = new Label
        {
            Text = $"ACTUAL FIRST RAID: armored goblin {original.Id}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new(Math.Clamp(host.Map.Size.X - 48, 100, 580), 0),
        };
        label.AddThemeFontSizeOverride("font_size", 14);
        label.AddThemeColorOverride("font_color", Colors.Cyan);
        var banner = new TerminalFrame { JoinAdjacent = false, Position = new(12, 12) };
        banner.AddChild(label);
        host.SetProcess(false);
        try
        {
            _viewport.AddChild(root);
            host.Map.AddChild(banner);
            session.SetZoom(2);
            ResetCameraOffset();
            await Show(new((float)original.X,
                RenderedGroundHeight(game.Map, (float)original.X, (float)original.Y) + .75f * (float)original.BodyScale,
                (float)original.Y));
            Require(ActorBuffersMatch && RenderedEnemyPosition(original.Id).HasValue,
                "The real emitted armored goblin must already be present in matching native actor buffers.");
            await Capture(host, Shot("actual-first-raid"));

            var origin = new Pos((int)original.X, (int)original.Y);
            var stage = Enumerable.Range(-24, 49).SelectMany(y => Enumerable.Range(-24, 49)
                    .Select(x => origin.Offset(x, y))).OrderBy(cell =>
                    (cell.X - origin.X) * (cell.X - origin.X) + (cell.Y - origin.Y) * (cell.Y - origin.Y))
                .Where(cell => game.Map.InBounds(cell) && new CellRect(cell.X - 1, cell.Y - 1, 3, 3).Cells().All(p =>
                    game.Map.InBounds(p) && game.CanBuildOn(p.X, p.Y) && game.Map.FeatureAt(p.X, p.Y) is null &&
                    game.Map.Caves.All(cave => !cave.Reservation.Contains(p)) &&
                    Math.Abs(TerrainSprite.Elevation(game.Map, p.X, p.Y) -
                        TerrainSprite.Elevation(game.Map, cell.X, cell.Y)) < .01f))
                .Where(ClearCaveSight)
                .Select(cell => (Pos?)cell).FirstOrDefault();
            Require(stage.HasValue, "Armor review needs existing clear, level ground; it must not clear or flatten the world.");
            var cell = stage!.Value;
            var feet = new Vector3(cell.X + .5f, RenderedGroundHeight(game.Map, cell.X + .5f, cell.Y + .5f), cell.Y + .5f);
            var ladder = siege.HeroLadders(game).FirstOrDefault(link => link.Top.Y - link.Bottom.Y > WorldScale.HumanHeight);
            Require(ladder != default, "The climbing comparison needs a real existing settlement ladder.");
            var climbingFeet = GodotVector(ladder.At(.5f, (float)original.CollisionRadius));
            var phases = new (string Name, Vector3 Feet, NVector2 Forward, float Stride, float Attack)[]
            {
                ("walk", feet, -NVector2.UnitY, .8f, 0),
                ("attack-windup", feet, -NVector2.UnitY, 0, -.95f),
                ("attack-strike", feet, -NVector2.UnitY, 0, .95f),
                ("climb", climbingFeet, new(ladder.Facing.X, ladder.Facing.Z), 0, 0),
                ("death", feet, -NVector2.UnitY, 0, 0),
            };
            int comparisons = 0, picked = 0;
            bool skinPixels = false, rigReused = false;
            _siegeActors.Visible = false;
            foreach (var phase in phases)
            {
                var pose = new SiegeEnemyPose(new(phase.Feet.X, phase.Feet.Z), phase.Forward, phase.Stride,
                    Math.Abs(phase.Stride) * .065f, phase.Stride * .045f, phase.Attack);
                var baseline = Render(SiegeEnemyKind.Goblin);
                var armored = Render(SiegeEnemyKind.ArmoredGoblin);
                Require(baseline.All(part => armored.Any(other => SameGoblinDiagnosticPart(part, other))),
                    $"Armor must retain the exact approved goblin anatomy, limb and weapon transforms: posed {phase.Name}.");
                var extra = armored.Where(part => !baseline.Any(other => SameGoblinDiagnosticPart(part, other))).ToArray();
                Require(extra.Length > 0 && armored.All(FiniteGoblinDiagnosticPart),
                    $"Posed {phase.Name} must contain finite additional armor, not a recolor or a replacement rig.");
                foreach (var armor in extra)
                    Require(baseline.Any(body => GoblinSurfaceDistance(body.Transform, armor.Transform.Origin) < .20f * original.BodyScale),
                        $"Every posed {phase.Name} armor plate must remain attached to its original goblin body.");
                if (phase.Name != "death")
                    Require(extra.All(part => _siegeActorPickBoxes.Any(box =>
                        box.Id == diagnosticId && !box.Friendly && box.Transform.IsEqualApprox(part.Transform))),
                        "Every emitted armor plate must enter the full-part actor picking packet.");
                foreach (int angle in new[] { 0, 90 })
                {
                    float heading = Mathf.RadToDeg(MathF.Atan2(phase.Forward.X, phase.Forward.Y));
                    Rotate(heading + 35 + angle - Azimuth);
                    await Show(phase.Feet + Vector3.Up * (.75f * (float)original.BodyScale));
                    foreach (var kind in new[] { SiegeEnemyKind.Goblin, SiegeEnemyKind.ArmoredGoblin })
                    {
                        label.Text = $"POSED ARTWORK: {phase.Name} / {kind} / {angle} degrees - simulation not advanced";
                        Render(kind);
                        Upload();
                        await Frames(host);
                        Require(armored.All(part => new Rect2(Vector2.Zero, DisplaySize)
                            .HasPoint(ScreenPoint(part.Transform.Origin))),
                            $"Every posed {phase.Name} part must be inside the actual rendered map panel.");
                        if (kind == SiegeEnemyKind.ArmoredGoblin && phase.Name != "death")
                        {
                            picked += extra.Count(part => PickSiegeActor(ScreenPoint(part.Transform.Origin),
                                out bool friendly, out int id) && !friendly && id == diagnosticId);
                            using var image = host.GetViewport().GetTexture().GetImage();
                            foreach (var part in armored.Where(part => part.Color is 0x66834c or 0x718c4e))
                            {
                                var point = host.Map.GlobalPosition + ScreenPoint(part.Transform.Origin);
                                for (int y = (int)point.Y - 3; y <= point.Y + 3; y++)
                                    for (int x = (int)point.X - 3; x <= point.X + 3; x++)
                                    {
                                        if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight()) continue;
                                        var pixel = image.GetPixel(x, y);
                                        skinPixels |= pixel.G > pixel.R + .02f && pixel.G > pixel.B + .02f &&
                                            PickSiegeActor(new Vector2(x, y) - host.Map.GlobalPosition,
                                                out bool friend, out int owner) && !friend && owner == diagnosticId;
                                    }
                            }
                        }
                        await Capture(host, Shot($"posed-{phase.Name}-{kind}-{angle}"));
                    }
                }
                if (phase.Name == "walk")
                {
                    var batches = new Dictionary<int, List<Transform3D>>();
                    _siegeActorPickBoxes.Clear();
                    int signature = _actorRigs[(false, diagnosticId)].Signature;
                    var behind = _camera.GlobalPosition + _camera.GlobalBasis.Z * 4 - Vector3.Up;
                    rigReused = ReuseInvisibleRig(batches, false, diagnosticId, signature, behind);
                    Require(rigReused && batches.Sum(pair => pair.Value.Count) == armored.Length &&
                        _siegeActorPickBoxes.Count == armored.Length,
                        "Offscreen rig reuse must preserve every original body and added armor part, including picking.");
                }
                comparisons++;

                GoblinDiagnosticPart[] Render(SiegeEnemyKind kind)
                {
                    diagnosticBatches.Clear();
                    _siegeActorPickBoxes.Clear();
                    if (phase.Name == "death")
                    {
                        deaths.Clear();
                        var death = new SiegeDeath(pose.Position, 0, false, default, kind, (float)original.BodyScale,
                            SiegeDeathCause.Blade, pose.Forward) { Tier = original.Tier, AppearanceSeed = original.AppearanceSeed };
                        typeof(SiegeDeath).GetProperty(nameof(SiegeDeath.Seconds))!.SetValue(death, death.Duration * .45);
                        deaths.Add(death);
                        try { DrawSiegeDeaths(diagnosticBatches, siege); }
                        finally { deaths.Clear(); deaths.AddRange(savedDeaths); }
                    }
                    else
                    {
                        var appearance = new SiegeDeath(pose.Position, 0, false, default, kind, (float)original.BodyScale,
                            SiegeDeathCause.Blade, pose.Forward)
                            { Tier = original.Tier, AppearanceSeed = original.AppearanceSeed }.EnemyAppearance;
                        typeof(SiegeEnemy).GetProperty(nameof(SiegeEnemy.Id))!.SetValue(appearance, diagnosticId);
                        if (phase.Name == "climb")
                        {
                            typeof(SiegeEnemy).GetProperty(nameof(SiegeEnemy.LadderWallId))!.SetValue(appearance, ladder.WallId);
                            typeof(SiegeEnemy).GetProperty(nameof(SiegeEnemy.LadderSlot))!.SetValue(appearance, ladder.Slot);
                        }
                        BeginActorRig(false, diagnosticId, (int)kind, new(Basis.LookingAt(
                            new(pose.Forward.X, 0, pose.Forward.Y), Vector3.Up), phase.Feet));
                        try { DrawEnemy(diagnosticBatches, phase.Feet, pose, appearance); }
                        finally { EndActorRig(); }
                    }
                    return diagnosticBatches.SelectMany(pair =>
                        pair.Value.Select(transform => new GoblinDiagnosticPart(pair.Key, transform))).ToArray();
                }
            }
            Require(skinPixels && picked > 0 && rigReused,
                "Native armor review must expose real green anatomy pixels, frontmost armor picking and complete cached rig reuse.");
            GD.Print($"TERMCITY_ARMORED_GOBLIN_ART_OK actual-raid-id={original.Id} posed-comparisons={comparisons} " +
                $"views=2 green-anatomy-pixels={skinPixels} armor-pick-hits={picked} rig-reused={rigReused} " +
                $"motion=original-goblin simulation-advanced=False");
        }
        finally
        {
            deaths.Clear();
            deaths.AddRange(savedDeaths);
            DeathsDrawn = deathsDrawn;
            _deathActorTransform = deathTransform;
            _deathCharred = charred;
            _capturingRig = null;
            _rigInverse = inverse;
            _actorRigs.Remove((false, diagnosticId));
            ActorRigsReusedLastFrame = reused;
            _siegeActors.Visible = actorsVisible;
            banner.Free();
            root.Free();
            foreach (var mesh in meshes) mesh.Dispose();
            session.SetZoom(zoom);
            Rotate(azimuth - Azimuth);
            session.CenterOn(center);
            SetCameraOffset(session, offset);
            _siegeFraction = -1;
            host.Map.RefreshCells();
            await Frames(host);
            host.SetProcess(processing);
        }
        Require(SaveGameStore.Serialize(game) == savedGame,
            "Posed armor comparisons must restore the exact serialized real raid, actors, deaths and clock.");

        bool ClearCaveSight(Pos cell)
        {
            var ground = new NVector3(cell.X + .5f,
                RenderedGroundHeight(game.Map, cell.X + .5f, cell.Y + .5f),
                cell.Y + .5f);
            float elevation = Mathf.DegToRad(Elevation);
            foreach (float height in new[] { .1f, .75f, 1.5f })
            foreach (int angle in new[] { 35, 125 })
            {
                var at = ground + NVector3.UnitY * (height * (float)original.BodyScale);
                float azimuth = Mathf.DegToRad(180 + angle);
                var eye = at + new NVector3(Mathf.Sin(azimuth) * Mathf.Cos(elevation),
                    Mathf.Sin(elevation), Mathf.Cos(azimuth) * Mathf.Cos(elevation)) * 150;
                if (game.Map.Caves.Any(cave => CaveArtwork.SegmentHit(cave, at, eye) is not null)) return false;
            }
            return true;
        }

        async Task Show(Vector3 target)
        {
            await Frames(host);
            host.Map.RefreshCells();
            session.CenterOn(new((int)target.X, (int)target.Z));
            SetCameraOffset(session, Vector2.Zero);
            Sync(session, host.Map.Size);
            host.Map.PanPerspective(host.Map.BeginPerspectivePan(ScreenPoint(target)), DisplaySize / 2);
            Sync(session, host.Map.Size);
            await Frames(host);
        }
        string? Shot(string name) => capturePath is null ? null : Path.ChangeExtension(capturePath, $"armor-{name}.png");
        void Upload()
        {
            foreach (var node in instances.Values) node.Visible = false;
            foreach (var (color, transforms) in diagnosticBatches)
            {
                if (!instances.TryGetValue(color, out var node))
                {
                    var mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = _cube };
                    meshes.Add(mesh);
                    root.AddChild(node = new MultiMeshInstance3D { Multimesh = mesh, MaterialOverride = Material(color, solid: true) });
                    instances.Add(color, node);
                }
                node.Multimesh.InstanceCount = transforms.Count;
                for (int i = 0; i < transforms.Count; i++) node.Multimesh.SetInstanceTransform(i, transforms[i]);
                node.Visible = true;
            }
            RequestRender();
        }
    }

    private static bool SameGoblinDiagnosticPart(GoblinDiagnosticPart a, GoblinDiagnosticPart b) =>
        a.Color == b.Color && a.Transform.IsEqualApprox(b.Transform);
    private static bool FiniteGoblinDiagnosticPart(GoblinDiagnosticPart part) =>
        part.Transform.Origin.IsFinite() && part.Transform.Basis.X.IsFinite() &&
        part.Transform.Basis.Y.IsFinite() && part.Transform.Basis.Z.IsFinite() &&
        Math.Abs(part.Transform.Basis.Determinant()) > .00000001f;
    private static float GoblinSurfaceDistance(Transform3D body, Vector3 point)
    {
        var local = body.AffineInverse() * point;
        return (body * new Vector3(Math.Clamp(local.X, -.5f, .5f), Math.Clamp(local.Y, -.5f, .5f),
            Math.Clamp(local.Z, -.5f, .5f))).DistanceTo(point);
    }
}
