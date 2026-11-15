using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private sealed record HeroCollisionKey(GameMap Map, int Terrain, int Navigation,
        int Yards, int Epoch, int X, int Z, object Roads, int Walls, int Bridges, bool Playground, int Radius, int Construction,
        int TrialHouses);
    private HeroCollisionKey? _heroCollisionKey;
    private HeroCollisionWorld? _heroCollisionPacket;
    private sealed record HeroStaticCollisionKey(GameMap Map, int Terrain, object Roads, int Walls, int Bridges,
        int Features, int Epoch, HeroCollisionBounds Bounds, CellRect View, bool RoadsEnabled, bool Playground);
    private HeroStaticCollisionKey? _heroStaticCollisionKey;
    private HeroCollisionWorld? _heroStaticCollision;
    private RoadMeshLayout? _heroStaticRoadLayout;
    private Dictionary<int, Vector3[]>? _heroStaticGround;
    internal long HeroCollisionPacketVersion => _heroCollisionPacket?.Version ?? 0;
    private readonly RoadVectorLayer _heroCollisionRoads = new();
    private long _heroCollisionVersion;
    private ulong _heroCollisionRetryAt;
    internal double HeroCollisionGroundMilliseconds { get; private set; }
    internal double HeroCollisionPartsMilliseconds { get; private set; }
    internal double HeroCollisionIndexMilliseconds { get; private set; }
    internal int HeroStaticCollisionBuilds { get; private set; }
    internal int HeroHouseCollisionBuilds { get; private set; }
    private sealed record HeroHouseCollisionContext(GameMap Map, int Terrain, int Epoch, object Roads, HeroCollisionBounds Bounds);
    private readonly record struct HeroHouseCollisionKey(CellRect Area, int Rotation, byte Type, int Yard);
    private HeroHouseCollisionContext? _heroHouseCollisionContext;
    private readonly Dictionary<HeroHouseCollisionKey, HeroCollisionWorld> _heroHouseCollisions = [];

    private bool StaticTrialHouse(GameSession session, Pos anchor) =>
        QuaterniusHouseMode != QuaterniusHouseMode.Current &&
        (session.Game.Map.BuildingAt(anchor.X, anchor.Y)?.StandardHousePilot == true ||
         QuaterniusHouseTrial && session.Game.Config.HeroPracticeCourse && QuaterniusVariant(anchor) >= 0 &&
         session.Game.Map.BuildingAt(anchor.X, anchor.Y)?.Name == "Cottage") &&
        session.Game.Map.BuildingAnchor(session.Game.Map.Index(anchor.X, anchor.Y)) ==
            session.Game.Map.Index(anchor.X, anchor.Y) &&
        session.Game.ConstructionAt(anchor) is null;

    private int TrialHouseCollisionSignature(GameSession session)
    {
        if (QuaterniusHouseMode == QuaterniusHouseMode.Current ||
            !QuaterniusHouseTrial && !session.Game.Config.StandardHousingPilot) return 0;
        var hash = new HashCode();
        IEnumerable<CellRect> plots = QuaterniusHouseTrial ? HeroPlayground.QuaterniusHousePlots :
            session.Game.Map.BuildingFootprints.Values.Where(plot =>
                session.Game.Map.BuildingAt(plot.X, plot.Y)?.StandardHousePilot == true);
        foreach (var plot in plots)
        {
            var anchor = new Pos(plot.X, plot.Y);
            bool complete = StaticTrialHouse(session, anchor);
            hash.Add(complete);
            if (!complete) continue;
            hash.Add(anchor);
            hash.Add(session.Game.Map.BuildingFootprintAt(anchor.X, anchor.Y));
            hash.Add(session.Game.Map.BuildingRotations.GetValueOrDefault(session.Game.Map.Index(anchor.X, anchor.Y)));
        }
        return hash.ToHashCode();
    }

    /// <summary>
    /// Main-thread capture of a bounded, full-detail neighborhood. The returned packet owns only
    /// Numerics values and can be shared with the simulation worker, even after RTS cache eviction.
    /// </summary>
    public HeroCollisionWorld CaptureHeroCollision(GameSession session, NVector3 corePosition)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!float.IsFinite(corePosition.X) || !float.IsFinite(corePosition.Y) || !float.IsFinite(corePosition.Z))
            throw new ArgumentOutOfRangeException(nameof(corePosition));
        var map = session.Game.Map;
        const int span = TerrainSprite.ChunkCells;
        bool ranged = session.Game.Hero is { } hero &&
            (hero.Weapon != HeroWeapon.SwordShield || hero.Projectiles.Length > 0);
        int radius = ranged ? 2 : 1;
        float margin = ranged ? HeroRangedCombat.CollisionMargin : span / 2;
        int captureStep = ranged ? span / 2 : span;
        int blockX = Math.Clamp((int)MathF.Floor(corePosition.X / captureStep), 0, (map.Width - 1) / captureStep);
        int blockZ = Math.Clamp((int)MathF.Floor(corePosition.Z / captureStep), 0, (map.Height - 1) / captureStep);
        if (_heroCollisionKey is { } previous && ReferenceEquals(previous.Map, map) &&
            previous.Radius == radius &&
            _heroCollisionPacket is { Ready: true } previousPacket &&
            InsideHeroCollisionMargin(corePosition.X, previousPacket.Bounds.Min.X, previousPacket.Bounds.Max.X, map.Width, margin) &&
            InsideHeroCollisionMargin(corePosition.Z, previousPacket.Bounds.Min.Z, previousPacket.Bounds.Max.Z, map.Height, margin))
        {
            blockX = previous.X;
            blockZ = previous.Z;
        }
        int halfSpan = (radius * 2 + 1) * span / 2;
        int centerX = blockX * captureStep + captureStep / 2, centerZ = blockZ * captureStep + captureStep / 2;
        int left = Math.Max(0, centerX - halfSpan), top = Math.Max(0, centerZ - halfSpan);
        int right = Math.Min(map.Width, centerX + halfSpan), bottom = Math.Min(map.Height, centerZ + halfSpan);
        var bounds = new HeroCollisionBounds(new(left, -256, top), new(right, 1024, bottom));
        var view = new CellRect(Math.Max(0, left - span), Math.Max(0, top - span),
            Math.Min(map.Width, right + span) - Math.Max(0, left - span),
            Math.Min(map.Height, bottom + span) - Math.Max(0, top - span));
        var walls = session.Game.Settlement?.Walls.Where(w =>
            w.Center.X + WallDamageLayout.Width(w) >= view.X &&
            w.Center.X - WallDamageLayout.Width(w) <= view.Right + 1 &&
            w.Center.Y + WallDamageLayout.Width(w) >= view.Y &&
            w.Center.Y - WallDamageLayout.Width(w) <= view.Bottom + 1).ToArray() ?? [];
        var wallHash = new HashCode();
        foreach (var wall in walls)
        {
            wallHash.Add(wall.Id); wallHash.Add(wall.Cell); wallHash.Add(wall.Center); wallHash.Add(wall.Tangent);
            wallHash.Add(wall.Material); wallHash.Add(WallDamageLayout.DamageBand(wall));
            wallHash.Add(wall.Health == wall.MaxHealth); wallHash.Add(wall.Health > 0);
            wallHash.Add(WallDamageLayout.IsBurning(wall)); wallHash.Add(wall.IsGateWing);
            wallHash.Add(wall.IsTower); wallHash.Add(wall.IsGate); wallHash.Add(wall.JunctionTower);
            wallHash.Add(WallDamageLayout.Width(wall)); wallHash.Add(WallDamageLayout.Depth(wall));
            wallHash.Add(WallDamageLayout.ExteriorSide(wall));
        }
        var bridgeHash = new HashCode();
        foreach (var bridge in map.Footbridges)
        {
            bridgeHash.Add(bridge.Start); bridgeHash.Add(bridge.End);
            bridgeHash.Add(bridge.Complete); bridgeHash.Add(bridge.Progress);
        }
        // Footpath wear and UI-only map revisions do not change emitted physical geometry.
        var key = new HeroCollisionKey(map, map.TerrainVersion, map.NavigationVersion,
            map.HouseYardCells.Count, _objectCacheEpoch, blockX, blockZ,
            session.Game.Network, wallHash.ToHashCode(), bridgeHash.ToHashCode(),
            session.Game.Config.HeroPracticeCourse, radius, session.Game.ConstructionRevision,
            TrialHouseCollisionSignature(session));
        if (_heroCollisionKey == key && _heroCollisionPacket is { } retained &&
            (retained.Ready || Time.GetTicksMsec() < _heroCollisionRetryAt)) return retained;
        if (_objectCapture is not null || _capturingBuilding is not null)
            throw new InvalidOperationException("Hero collision must be captured outside renderer geometry emission.");
        _heroCollisionKey = key;
        try
        {
            _heroCollisionPacket = EmitHeroCollision(session, bounds, view, walls, ++_heroCollisionVersion);
            if (System.Environment.GetEnvironmentVariable("TERMCITY_HERO_COLLISION_PROFILE") == "1")
                GD.Print($"TERMCITY_HERO_COLLISION {_heroCollisionPacket.ProfileQueries(corePosition,
                    WorldScale.HumanRadius, WorldScale.HumanHeight)}");
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or IOException)
        {
            GD.PushError($"Hero collision preparation failed; traversal is stopped: {error}");
            _heroCollisionRetryAt = Time.GetTicksMsec() + 1000;
            _heroCollisionPacket = new(bounds, version: ++_heroCollisionVersion, ready: false);
        }
        return _heroCollisionPacket;
    }

    private HeroCollisionWorld EmitHeroCollision(GameSession session, HeroCollisionBounds bounds, CellRect view,
        WallComponent[] walls, long version)
    {
        long phase = System.Diagnostics.Stopwatch.GetTimestamp();
        _constructionGame = session.Game;
        var map = session.Game.Map;
        _heroCollisionRoads.Sync(session.Game);
        var features = new HashCode();
        foreach (var cell in view.Cells())
            if (map.FeatureAt(cell.X, cell.Y) is { } feature &&
                TerrainSprite.NaturalFeatureVisible(session.Game, cell.X, cell.Y))
            {
                features.Add(cell);
                features.Add(feature.Id);
            }
        var fullKey = _heroCollisionKey ?? throw new InvalidOperationException("Collision capture requires a world key.");
        var staticKey = new HeroStaticCollisionKey(map, map.TerrainVersion, session.Game.Network,
            fullKey.Walls, fullKey.Bridges, features.ToHashCode(), _objectCacheEpoch, bounds, view,
            RoadRenderingEnabled, session.Game.Config.HeroPracticeCourse);
        var houseContext = new HeroHouseCollisionContext(map, map.TerrainVersion, _objectCacheEpoch,
            session.Game.Network, bounds);
        if (_heroHouseCollisionContext != houseContext)
        {
            _heroHouseCollisionContext = houseContext;
            _heroHouseCollisions.Clear();
        }
        bool rebuildStatic = _heroStaticCollisionKey != staticKey;
        var layout = rebuildStatic
            ? new RoadMeshLayout(map, RoadRenderingEnabled ? _heroCollisionRoads.Paths : [])
            : _heroStaticRoadLayout ?? throw new InvalidOperationException("Static collision has no retained road layout.");
        var triangles = new List<HeroCollisionTriangle>();
        var boxes = new List<HeroCollisionBox>();
        var ground = rebuildStatic ? new Dictionary<int, Vector3[]>() :
            _heroStaticGround ?? throw new InvalidOperationException("Static collision has no retained ground.");
        const int span = TerrainSprite.ChunkCells;
        if (rebuildStatic)
        {
            if (session.Game.Config.HeroPracticeCourse)
                foreach (var (center, size) in HeroPlayground.PracticeSteps)
                    boxes.Add(new(center, size, NQuaternion.Identity));
            var surfaces = new RoadSurfaceMeshes(layout, litGround: DepthStudyArtwork.UsesLighting(DepthTreatment),
                litInfrastructure: TerrainStudyFixture.LitInfrastructure(TerrainTreatment),
                edgeRelief: TerrainStudyFixture.EdgeRelief(TerrainTreatment));
            for (int z = view.Y / span; z <= view.Bottom / span; z++)
                for (int x = view.X / span; x <= view.Right / span; x++)
                {
                    var packet = surfaces.Prepare(session, x, z);
                    AddMesh(packet.Ground, omitWater: true);
                    if (packet.Roads is { } roads) AddMesh(roads);
                    if (packet.Banks is { } banks) AddMesh(banks);
                    foreach (var pair in packet.Faces) ground[pair.Key] = pair.Value;
                }
        }

        HeroCollisionGroundMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(phase).TotalMilliseconds;
        phase = System.Diagnostics.Stopwatch.GetTimestamp();
        var previousGround = _groundFaces.ToArray();
        var oldView = _view;
        var oldLayout = _roadLayout;
        var oldTransform = _buildingTransform;
        float oldScale = _buildingModelScale;
        bool oldLod = _overviewLodActive, oldPreview = _drawingPreview, oldYard = _drawingYard;
        int oldBuildings = BuildingsDrawn, oldDoorTriangles = DoorApproachTrianglesDrawn;
        int oldBridges = BridgeSegmentsDrawn, oldFootbridges = CivilianFootbridgesDrawn;
        int oldRailCount = _bridgeRails.Count;
        var oldFootbridgeFaces = _footbridgeFaces.ToArray();
        var oldYards = _houseYards;
        var capture = new ObjectGeometry();
        HeroCollisionWorld composedStatic;
        _objectCapture = capture;
        _view = view;
        _roadLayout = layout;
        _buildingTransform = Transform3D.Identity;
        _buildingModelScale = 1;
        _overviewLodActive = _drawingPreview = _drawingYard = false;
        _groundFaces.Clear();
        foreach (var pair in ground) _groundFaces[pair.Key] = pair.Value;
        try
        {
            // Read only established yards. Creating yards here would mutate the simulation map.
            _houseYards = map.HouseYardCells.ToDictionary(pair => map.PosOf(pair.Key), pair =>
            {
                var area = map.BuildingFootprintAt(pair.Key % map.Width, pair.Key / map.Width);
                var cell = map.PosOf(pair.Value);
                return new HouseYard(cell, cell.Y > area.Bottom ? new(0, 1) :
                    cell.Y < area.Y ? new(0, -1) : cell.X < area.X ? new(-1, 0) : new(1, 0));
            });
            var owners = new HashSet<int>();
            foreach (var cell in view.Cells())
            {
                if (map.BuildingAt(cell.X, cell.Y) is not null) owners.Add(map.BuildingAnchor(map.Index(cell.X, cell.Y)));
                if (!rebuildStatic || map.FeatureAt(cell.X, cell.Y) is not { } feature ||
                    !TerrainSprite.NaturalFeatureVisible(session.Game, cell.X, cell.Y)) continue;
                var at = new Vector3(cell.X + .5f,
                    RenderedGroundHeight(map, cell.X + .5f, cell.Y + .5f), cell.Y + .5f);
                if (feature.Name == "Tree") Tree(at);
                else Rock(at, CellHash.Pick(cell.X, cell.Y, 6), .8f + CellHash.Pick(cell.X, cell.Y, 4) * .1f,
                    CellHash.Pick(cell.X, cell.Y, 4));
            }
            if (rebuildStatic)
            {
                DrawBridges(map);
                DrawCivilianFootbridges(map);
                foreach (var wall in walls)
                {
                    if (wall.IsGateWing) continue;
                    var basis = WallBasis(wall);
                    var origin = new Vector3(wall.Center.X, WallDamageLayout.GroundHeight(wall, map), wall.Center.Y);
                    foreach (var model in WallModelParts(wall, map, foundations: true))
                    {
                        var part = model.Fragment;
                        var center = origin + basis * new Vector3(part.Center.X, part.Center.Y, part.Center.Z);
                        AddBox(new(basis * Basis.Identity.Scaled(new(part.Size.X, part.Size.Y, part.Size.Z)), center));
                    }
                }
                AppendGeometry(capture);
                _heroStaticCollision = new(bounds, triangles, boxes);
                HeroStaticCollisionBuilds++;
                _heroStaticRoadLayout = layout;
                _heroStaticGround = ground;
                _heroStaticCollisionKey = staticKey;
                triangles = [];
                boxes = [];
                capture = new ObjectGeometry();
                _objectCapture = capture;
            }
            var shared = new List<HeroCollisionWorld>
            {
                _heroStaticCollision ?? throw new InvalidOperationException("Static collision must precede building composition.")
            };
            var wantedHouses = new HashSet<HeroHouseCollisionKey>();
            foreach (int owner in owners.Order())
            {
                var cell = map.PosOf(owner);
                if (!StaticTrialHouse(session, cell) || map.BuildingAt(cell.X, cell.Y) is not { } type) continue;
                var area = map.BuildingFootprintAt(cell.X, cell.Y);
                var key = new HeroHouseCollisionKey(area, map.BuildingRotations.GetValueOrDefault(owner),
                    type.Id, map.HouseYardCells.GetValueOrDefault(owner, -1));
                wantedHouses.Add(key);
                if (!_heroHouseCollisions.TryGetValue(key, out var retainedHouse))
                {
                    BuildBuilding(map, area, type);
                    AppendGeometry(capture);
                    retainedHouse = new(bounds, triangles, boxes);
                    _heroHouseCollisions.Add(key, retainedHouse);
                    HeroHouseCollisionBuilds++;
                    triangles = [];
                    boxes = [];
                    capture = new ObjectGeometry();
                    _objectCapture = capture;
                }
                shared.Add(retainedHouse);
            }
            foreach (var key in _heroHouseCollisions.Keys.Where(key => !wantedHouses.Contains(key)).ToArray())
                _heroHouseCollisions.Remove(key);
            composedStatic = HeroCollisionWorld.Combine(shared);
            foreach (int owner in owners.Order())
            {
                var cell = map.PosOf(owner);
                if (StaticTrialHouse(session, cell)) continue;
                if (map.BuildingAt(cell.X, cell.Y) is { } type)
                    BuildBuilding(map, map.BuildingFootprintAt(cell.X, cell.Y), type);
            }
            foreach (var (owner, yard) in _houseYards)
                if (view.Contains(yard.Cell) && map.BuildingAt(owner.X, owner.Y) is not null)
                {
                    _drawingYard = true;
                    try { HouseYard(map, yard, owner); }
                    finally { _drawingYard = false; }
                }
            AppendGeometry(capture);
        }
        finally
        {
            _objectCapture = null;
            _view = oldView; _roadLayout = oldLayout;
            _buildingTransform = oldTransform; _buildingModelScale = oldScale;
            _overviewLodActive = oldLod; _drawingPreview = oldPreview; _drawingYard = oldYard;
            _houseYards = oldYards;
            BuildingsDrawn = oldBuildings; DoorApproachTrianglesDrawn = oldDoorTriangles;
            BridgeSegmentsDrawn = oldBridges; CivilianFootbridgesDrawn = oldFootbridges;
            _bridgeRails.RemoveRange(oldRailCount, _bridgeRails.Count - oldRailCount);
            _footbridgeFaces.Clear(); _footbridgeFaces.AddRange(oldFootbridgeFaces);
            _groundFaces.Clear();
            foreach (var (index, faces) in previousGround) _groundFaces[index] = faces;
        }
        HeroCollisionPartsMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(phase).TotalMilliseconds;
        phase = System.Diagnostics.Stopwatch.GetTimestamp();
        var world = new HeroCollisionWorld(bounds, triangles, boxes, version, staticGeometry: composedStatic);
        HeroCollisionIndexMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(phase).TotalMilliseconds;
        if (OS.IsStdOutVerbose())
            GD.Print($"TERMCITY_HERO_COLLISION_BUILD ground={HeroCollisionGroundMilliseconds:0.00}ms " +
                $"parts={HeroCollisionPartsMilliseconds:0.00}ms index={HeroCollisionIndexMilliseconds:0.00}ms " +
                $"boxes={boxes.Count} triangles={triangles.Count} static-rebuilt={rebuildStatic} construction={session.Game.ConstructionRevision}");
        return world;

        void AppendGeometry(ObjectGeometry geometry)
        {
            foreach (var transform in geometry.Instances.Values.SelectMany(parts => parts)) AddBox(transform);
            foreach (var vertices in geometry.Roofs.Values.Concat(geometry.Dirt.Values))
                for (int i = 0; i < vertices.Count; i += 3)
                    AddTriangle(vertices[i].Point, vertices[i + 1].Point, vertices[i + 2].Point);
        }

        void AddMesh(RoadSurfaceMeshes.MeshData mesh, bool omitWater = false)
        {
            int count = mesh.Indices?.Length ?? mesh.Points.Length;
            for (int i = 0; i < count; i += 3)
            {
                int a = mesh.Indices?[i] ?? i, b = mesh.Indices?[i + 1] ?? i + 1, c = mesh.Indices?[i + 2] ?? i + 2;
                if (omitWater && mesh.Colors[a].A == 0 && mesh.Colors[b].A == 0 && mesh.Colors[c].A == 0) continue;
                AddTriangle(mesh.Points[a], mesh.Points[b], mesh.Points[c]);
            }
        }
        void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            var min = a.Min(b).Min(c);
            var max = a.Max(b).Max(c);
            if (max.X < bounds.Min.X || min.X > bounds.Max.X ||
                max.Z < bounds.Min.Z || min.Z > bounds.Max.Z) return;
            triangles.Add(new(Core(a), Core(b), Core(c)));
        }
        void AddBox(Transform3D transform)
        {
            var half = (transform.Basis.X.Abs() + transform.Basis.Y.Abs() + transform.Basis.Z.Abs()) / 2;
            var min = transform.Origin - half;
            var max = transform.Origin + half;
            if (max.X < bounds.Min.X || min.X > bounds.Max.X ||
                max.Z < bounds.Min.Z || min.Z > bounds.Max.Z) return;
            var size = new Vector3(transform.Basis.X.Length(), transform.Basis.Y.Length(), transform.Basis.Z.Length());
            if (size.X <= .00001f || size.Y <= .00001f || size.Z <= .00001f) return;
            var q = transform.Basis.Orthonormalized().GetRotationQuaternion();
            boxes.Add(new(Core(transform.Origin), Core(size), NQuaternion.Normalize(new(q.X, q.Y, q.Z, q.W))));
        }
    }

    private static bool InsideHeroCollisionMargin(float value, float min, float max, int extent, float margin) =>
        value >= (min > 0 ? min + margin : HeroState.Radius) &&
        value <= (max < extent ? max - margin : extent - HeroState.Radius);

    private static NVector3 Core(Vector3 value) => new(value.X, value.Y, value.Z);
}
