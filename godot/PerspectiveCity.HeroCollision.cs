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
    private static IEnumerable<SettlementCave> HeroCollisionCaves(GameSession session) =>
        session.Game.Map.Caves.Concat(session.Game.Settlement?.Caves ?? []).Distinct();

    private sealed record HeroCollisionKey(GameMap Map, int Terrain, int Navigation,
        int Yards, int Epoch, int X, int Z, object Roads, int Walls, int Bridges, bool Playground, int Radius, int Construction,
        int TrialHouses, int Gates, int Caves);
    private HeroCollisionKey? _heroCollisionKey;
    private HeroCollisionWorld? _heroCollisionPacket;
    private sealed record HeroStaticCollisionKey(GameMap Map, int Terrain, object Roads, int Walls, int Bridges,
        int Features, int Epoch, HeroCollisionBounds Bounds, CellRect View, bool RoadsEnabled, bool Playground, int Ground);
    private HeroStaticCollisionKey? _heroStaticCollisionKey;
    private HeroCollisionWorld? _heroStaticCollision;
    private sealed record HeroDynamicCollisionKey(HeroGroundCollisionKey Ground, int Navigation, int Yards,
        int Epoch, int Construction, int Houses, int Gates, int Doors);
    private HeroDynamicCollisionKey? _heroDynamicCollisionKey;
    private HeroCollisionWorld? _heroDynamicCollision;
    private sealed record HeroGroundCollisionKey(GameMap Map, int Terrain, object Roads, int Buildings,
        HeroCollisionBounds Bounds, CellRect View, bool RoadsEnabled, bool Playground,
        bool LitGround, bool LitInfrastructure, bool EdgeRelief);
    private HeroGroundCollisionKey? _heroGroundCollisionKey;
    private HeroCollisionWorld? _heroGroundCollision;
    private RoadMeshLayout? _heroGroundRoadLayout;
    private Dictionary<int, Vector3[]>? _heroGroundFaces;
    private IReadOnlyList<RoadPath> _heroGroundRoadPaths = [];
    private HashSet<int> _heroGroundBuildingCells = [];
    private int _heroGroundBuildingRevision;
    internal long HeroCollisionPacketVersion => _heroCollisionPacket?.Version ?? 0;
    private readonly RoadVectorLayer _heroCollisionRoads = new();
    private long _heroCollisionVersion;
    private ulong _heroCollisionRetryAt;
    internal double HeroCollisionGroundMilliseconds { get; private set; }
    internal double HeroCollisionPartsMilliseconds { get; private set; }
    internal double HeroCollisionIndexMilliseconds { get; private set; }
    internal int HeroStaticCollisionBuilds { get; private set; }
    internal int HeroHouseCollisionBuilds { get; private set; }
    internal int HeroGroundCollisionBuilds { get; private set; }
    internal readonly record struct HeroCollisionPartTimings(double Features, double Walls, double Bridges,
        double Buildings, double Composition, double Houses, double Yards);
    internal readonly record struct HeroCollisionCaptureTimings(ulong Frame, long Version, double Total,
        long Allocated, string Reason, string StaticReason, int StaticBuilds, int HouseBuilds, int GroundBuilds,
        int GateGenerations, int GateParts, int GateLeaves, double Gates, double Ground, double Parts, double Index,
        HeroCollisionPartTimings PartStages = default, int GroundChunks = 0, int GroundIndexes = 0, int WallPackets = 0);
    internal HeroCollisionCaptureTimings LastHeroCollisionCapture { get; private set; }
    private sealed record HeroHouseCollisionContext(GameMap Map, int Terrain, int Epoch, object Roads,
        bool RoadsEnabled, bool LitGround, bool LitInfrastructure, bool EdgeRelief);
    private readonly record struct HeroHouseCollisionKey(CellRect Area, int Rotation, byte Type, int Yard, int Doors,
        int GroundBuildings);
    private HeroHouseCollisionContext? _heroHouseCollisionContext;
    private readonly Dictionary<HeroHouseCollisionKey, HeroCollisionWorld> _heroHouseCollisions = [];
    private HashSet<HeroHouseCollisionKey> _heroPreviousHouseWindow = [];
    internal IEnumerable<(CellRect Area, int Doors, HeroCollisionWorld World)> HeroHouseCollisionPackets =>
        _heroPreviousHouseWindow.Select(key => (key.Area, key.Doors, _heroHouseCollisions[key]));

    private bool StaticTrialHouse(GameSession session, Pos anchor) =>
        (session.Game.Map.BuildingAt(anchor.X, anchor.Y)?.StandardHousePilot == true ||
         QuaterniusHouseMode != QuaterniusHouseMode.Current &&
         QuaterniusHouseTrial && session.Game.Config.HeroPracticeCourse && QuaterniusVariant(anchor) >= 0 &&
         session.Game.Map.BuildingAt(anchor.X, anchor.Y)?.Name == "Cottage") &&
        session.Game.Map.BuildingAnchor(session.Game.Map.Index(anchor.X, anchor.Y)) ==
            session.Game.Map.Index(anchor.X, anchor.Y) &&
        session.Game.ConstructionAt(anchor) is null;

    private int TrialHouseCollisionSignature(GameSession session)
    {
        if (!session.Game.Config.StandardHousingPilot &&
            (QuaterniusHouseMode == QuaterniusHouseMode.Current || !QuaterniusHouseTrial)) return 0;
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
        var gateHash = new HashCode();
        foreach (var wall in walls)
        {
            wallHash.Add(wall.Id); wallHash.Add(wall.Cell); wallHash.Add(wall.Center); wallHash.Add(wall.Tangent);
            wallHash.Add(wall.Material); wallHash.Add(WallDamageLayout.DamageBand(wall));
            wallHash.Add(wall.Health == wall.MaxHealth); wallHash.Add(wall.Health > 0);
            wallHash.Add(WallDamageLayout.IsBurning(wall)); wallHash.Add(wall.IsGateWing);
            wallHash.Add(wall.IsTower); wallHash.Add(wall.IsGate); wallHash.Add(wall.JunctionTower);
            if (wall.IsGate) { gateHash.Add(wall.Id); gateHash.Add(wall.GateOpen); }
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
        var caveHash = new HashCode();
        foreach (var cave in HeroCollisionCaves(session)) caveHash.Add(cave);
        var key = new HeroCollisionKey(map, map.TerrainVersion, map.NavigationVersion,
            map.HouseYardCells.Count, _objectCacheEpoch, blockX, blockZ,
            session.Game.Network, wallHash.ToHashCode(), bridgeHash.ToHashCode(),
            session.Game.Config.HeroPracticeCourse, radius, session.Game.ConstructionRevision,
            TrialHouseCollisionSignature(session), gateHash.ToHashCode(), caveHash.ToHashCode());
        if (_heroCollisionKey == key && _heroCollisionPacket is { } retained &&
            (retained.Ready || Time.GetTicksMsec() < _heroCollisionRetryAt)) return retained;
        if (_objectCapture is not null || _capturingBuilding is not null)
            throw new InvalidOperationException("Hero collision must be captured outside renderer geometry emission.");
        bool profile = session.Game.ProfileUpdates;
        long captureStarted = profile ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        long allocatedBefore = profile ? GC.GetAllocatedBytesForCurrentThread() : 0;
        int staticBefore = HeroStaticCollisionBuilds, housesBefore = HeroHouseCollisionBuilds,
            groundBefore = HeroGroundCollisionBuilds, chunksBefore = HeroGroundChunkBuilds,
            groundIndexesBefore = HeroGroundChunkIndexBuilds, wallsBefore = HeroWallCollisionBuilds;
        string reason = profile ? CollisionChanges(_heroCollisionKey, key) : "";
        _heroCollisionKey = key;
        try
        {
            _heroCollisionPacket = EmitHeroCollision(session, bounds, view, walls, ++_heroCollisionVersion);
            if (profile)
                LastHeroCollisionCapture = LastHeroCollisionCapture with
                {
                    Frame = Engine.GetProcessFrames(),
                    Version = _heroCollisionPacket.Version,
                    Total = System.Diagnostics.Stopwatch.GetElapsedTime(captureStarted).TotalMilliseconds,
                    Allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore,
                    Reason = reason,
                    StaticBuilds = HeroStaticCollisionBuilds - staticBefore,
                    HouseBuilds = HeroHouseCollisionBuilds - housesBefore,
                    GroundBuilds = HeroGroundCollisionBuilds - groundBefore,
                    GroundChunks = HeroGroundChunkBuilds - chunksBefore,
                    GroundIndexes = HeroGroundChunkIndexBuilds - groundIndexesBefore,
                    WallPackets = HeroWallCollisionBuilds - wallsBefore,
                };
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

    private static string CollisionChanges(HeroCollisionKey? before, HeroCollisionKey after)
    {
        if (before is null) return "initial";
        string changes = (before.Map != after.Map ? "map," : "") +
            (before.Terrain != after.Terrain ? "terrain," : "") +
            (before.Navigation != after.Navigation ? "navigation," : "") +
            (before.Yards != after.Yards ? "yards," : "") +
            (before.Epoch != after.Epoch ? "epoch," : "") +
            (before.X != after.X || before.Z != after.Z || before.Radius != after.Radius ? "bounds," : "") +
            (before.Roads != after.Roads ? "roads," : "") +
            (before.Walls != after.Walls ? "walls," : "") +
            (before.Bridges != after.Bridges ? "bridges," : "") +
            (before.Playground != after.Playground ? "practice," : "") +
            (before.Construction != after.Construction ? "construction," : "") +
            (before.TrialHouses != after.TrialHouses ? "houses," : "") +
            (before.Gates != after.Gates ? "gates," : "");
        return changes.Length == 0 ? "retry" : changes.TrimEnd(',');
    }

    private static string StaticCollisionChanges(HeroStaticCollisionKey? before, HeroStaticCollisionKey after)
    {
        if (before is null) return "initial";
        string changes = (before.Map != after.Map ? "map," : "") +
            (before.Terrain != after.Terrain ? "terrain," : "") +
            (before.Roads != after.Roads ? "roads," : "") +
            (before.Walls != after.Walls ? "walls," : "") +
            (before.Bridges != after.Bridges ? "bridges," : "") +
            (before.Features != after.Features ? "features," : "") +
            (before.Epoch != after.Epoch ? "epoch," : "") +
            (before.Bounds != after.Bounds || before.View != after.View ? "bounds," : "") +
            (before.RoadsEnabled != after.RoadsEnabled ? "road-mode," : "") +
            (before.Playground != after.Playground ? "practice," : "") +
            (before.Ground != after.Ground ? "ground," : "");
        return changes.Length == 0 ? "retained" : changes.TrimEnd(',');
    }

    internal static bool SameHeroRoadPaths(IReadOnlyList<RoadPath> before, IReadOnlyList<RoadPath> after)
    {
        if (ReferenceEquals(before, after)) return true;
        if (before.Count != after.Count) return false;
        for (int i = 0; i < before.Count; i++)
        {
            var a = before[i]; var b = after[i];
            if (a.Type != b.Type || a.Closed != b.Closed || a.Connected != b.Connected ||
                !a.Xs.SequenceEqual(b.Xs) || !a.Ys.SequenceEqual(b.Ys) ||
                !a.SourceCells.SequenceEqual(b.SourceCells)) return false;
        }
        return true;
    }

    private HeroCollisionWorld EmitHeroCollision(GameSession session, HeroCollisionBounds bounds, CellRect view,
        WallComponent[] walls, long version)
    {
        long phase = System.Diagnostics.Stopwatch.GetTimestamp();
        _constructionGame = session.Game;
        var map = session.Game.Map;
        _heroCollisionRoads.Sync(session.Game);
        if (!SameHeroRoadPaths(_heroGroundRoadPaths, _heroCollisionRoads.Paths))
            _heroGroundRoadPaths = _heroCollisionRoads.Paths;
        var buildingCells = new HashSet<int>();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                if (map.BuildingAt(x, y) is not null) buildingCells.Add(map.Index(x, y));
        if (!_heroGroundBuildingCells.SetEquals(buildingCells))
        {
            _heroGroundBuildingCells = buildingCells;
            _heroGroundBuildingRevision++;
        }
        var fullKey = _heroCollisionKey ?? throw new InvalidOperationException("Collision capture requires a world key.");
        var features = new HashCode();
        features.Add(fullKey.Caves);
        foreach (var cell in view.Cells())
            if (map.FeatureAt(cell.X, cell.Y) is { } feature &&
                TerrainSprite.NaturalFeatureVisible(session.Game, cell.X, cell.Y))
            {
                features.Add(cell);
                features.Add(feature.Id);
            }
        bool profile = session.Game.ProfileUpdates;
        int gateGenerations = 0, gateParts = 0, gateLeaves = 0;
        double gateMilliseconds = 0;
        var groundKey = new HeroGroundCollisionKey(map, map.TerrainVersion, _heroGroundRoadPaths,
            _heroGroundBuildingRevision, bounds, view, RoadRenderingEnabled, session.Game.Config.HeroPracticeCourse,
            DepthStudyArtwork.UsesLighting(DepthTreatment), TerrainStudyFixture.LitInfrastructure(TerrainTreatment),
            TerrainStudyFixture.EdgeRelief(TerrainTreatment));
        bool naturalGroundChanged = NaturalGroundCollisionChanged(map, view);
        bool rebuildGround = _heroGroundCollisionKey != groundKey || naturalGroundChanged;
        var chunkContext = new HeroGroundChunkContext(map, map.TerrainVersion, _heroGroundRoadPaths,
            RoadRenderingEnabled, session.Game.Config.HeroPracticeCourse,
            groundKey.LitGround, groundKey.LitInfrastructure, groundKey.EdgeRelief);
        bool changedGround = _heroGroundChunkContext != chunkContext;
        if (changedGround)
        {
            _heroGroundChunkContext = chunkContext;
            _heroGroundChunks.Clear();
        }
        var layout = changedGround
            ? new RoadMeshLayout(map, RoadRenderingEnabled ? _heroGroundRoadPaths : [])
            : _heroGroundRoadLayout ?? throw new InvalidOperationException("Ground collision has no retained road layout.");
        var triangles = new List<HeroCollisionTriangle>();
        var boxes = new List<HeroCollisionBox>();
        bool completeHouse = false;
        var houseMin = new NVector3(float.PositiveInfinity);
        var houseMax = new NVector3(float.NegativeInfinity);
        var ground = rebuildGround ? new Dictionary<int, Vector3[]>() :
            _heroGroundFaces ?? throw new InvalidOperationException("Ground collision has no retained ground.");
        const int span = TerrainSprite.ChunkCells;
        if (rebuildGround)
        {
            var surfaces = new RoadSurfaceMeshes(layout, litGround: groundKey.LitGround,
                litInfrastructure: groundKey.LitInfrastructure, edgeRelief: groundKey.EdgeRelief);
            var packets = new List<HeroCollisionWorld>();
            for (int z = view.Y / span; z <= view.Bottom / span; z++)
                for (int x = view.X / span; x <= view.Right / span; x++)
                {
                    var packet = GroundCollisionChunk(session, surfaces, x, z);
                    packets.Add(GroundCollisionWindow(packet, bounds));
                    foreach (var pair in packet.Faces) ground[pair.Key] = pair.Value;
                }
            _heroGroundCollision = HeroCollisionWorld.Combine(bounds, packets);
            _heroGroundRoadLayout = layout;
            _heroGroundFaces = ground;
            _heroGroundCollisionKey = groundKey;
            HeroGroundCollisionBuilds++;
            triangles = [];
            boxes = [];
        }
        var staticKey = new HeroStaticCollisionKey(map, map.TerrainVersion, _heroGroundRoadPaths,
            fullKey.Walls, fullKey.Bridges, features.ToHashCode(), _objectCacheEpoch, bounds, view,
            RoadRenderingEnabled, session.Game.Config.HeroPracticeCourse, HeroGroundCollisionBuilds);
        string staticReason = profile ? StaticCollisionChanges(_heroStaticCollisionKey, staticKey) : "";
        bool rebuildStatic = _heroStaticCollisionKey != staticKey;
        var wallContext = (map, map.TerrainVersion, _objectCacheEpoch, DepthTreatment);
        if (_heroWallCollisionContext != wallContext)
        {
            _heroWallCollisionContext = wallContext;
            _heroWallCollisions.Clear();
            _heroPreviousWallWindow.Clear();
        }
        var houseContext = new HeroHouseCollisionContext(map, map.TerrainVersion, _objectCacheEpoch,
            _heroGroundRoadPaths, RoadRenderingEnabled, groundKey.LitGround, groundKey.LitInfrastructure, groundKey.EdgeRelief);
        if (_heroHouseCollisionContext != houseContext)
        {
            _heroHouseCollisionContext = houseContext;
            _heroHouseCollisions.Clear();
            _heroPreviousHouseWindow.Clear();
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
        RoadSurfaceMeshes? houseSurfaces = null;
        var houseGroundChunks = new HashSet<(int X, int Z)>();
        HeroCollisionWorld composedStatic;
        HeroCollisionWorld? retainedDynamic = null;
        HeroDynamicCollisionKey? dynamicKey = null;
        double featureMilliseconds = 0, wallMilliseconds = 0, bridgeMilliseconds = 0,
            buildingMilliseconds = 0, compositionMilliseconds = 0, houseMilliseconds = 0, yardMilliseconds = 0;
        long stage = System.Diagnostics.Stopwatch.GetTimestamp();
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
            if (rebuildStatic && session.Game.Config.HeroPracticeCourse)
                foreach (var (center, size) in HeroPlayground.PracticeSteps)
                    boxes.Add(new(center, size, NQuaternion.Identity));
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
            featureMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
            if (rebuildStatic)
            {
                stage = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (var cave in HeroCollisionCaves(session))
                    if (cave.GeometryVersion == 0)
                    {
                        foreach (var part in CaveArtwork.Parts(cave))
                            boxes.Add(new(part.Center, part.Size, NQuaternion.Identity));
                    }
                    else
                        foreach (var face in CaveArtwork.Mesh(cave).Triangles)
                            AddTriangle(GodotVector(face.A), GodotVector(face.B), GodotVector(face.C));
                DrawBridges(map);
                DrawCivilianFootbridges(map);
                bridgeMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
                stage = System.Diagnostics.Stopwatch.GetTimestamp();
                var staticPackets = new List<HeroCollisionWorld> { new(bounds, boxes: boxes) };
                boxes = [];
                var wantedWalls = new HashSet<int>();
                foreach (var wall in walls)
                {
                    if (wall.IsGateWing) continue;
                    wantedWalls.Add(wall.Id);
                    staticPackets.Add(WallCollisionPacket(session.Game.Settlement!, wall, map, bounds));
                }
                foreach (int id in _heroWallCollisions.Keys.Where(id =>
                    !wantedWalls.Contains(id) && !_heroPreviousWallWindow.Contains(id)).ToArray())
                    _heroWallCollisions.Remove(id);
                _heroPreviousWallWindow = wantedWalls;
                wallMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
                stage = System.Diagnostics.Stopwatch.GetTimestamp();
                AppendGeometry(capture);
                staticPackets.Add(new(bounds, boxes: boxes));
                staticPackets.Add(_heroGroundCollision ?? throw new InvalidOperationException("Ground collision must precede static composition."));
                staticPackets.Add(new(bounds, triangles));
                _heroStaticCollision = HeroCollisionWorld.Combine(bounds, staticPackets);
                HeroStaticCollisionBuilds++;
                _heroStaticCollisionKey = staticKey;
                triangles = [];
                boxes = [];
                capture = new ObjectGeometry();
                _objectCapture = capture;
                compositionMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
            }
            stage = System.Diagnostics.Stopwatch.GetTimestamp();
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
                var sampleArea = HouseGroundArea(area, type);
                var groundBuildings = new HashCode();
                foreach (var sample in sampleArea.Cells())
                    if (map.BuildingAt(sample.X, sample.Y) is not null) groundBuildings.Add(sample);
                var key = new HeroHouseCollisionKey(area, map.BuildingRotations.GetValueOrDefault(owner),
                    type.Id, map.HouseYardCells.GetValueOrDefault(owner, -1), map.DoorState(owner),
                    groundBuildings.ToHashCode());
                wantedHouses.Add(key);
                if (!_heroHouseCollisions.TryGetValue(key, out var retainedHouse))
                {
                    PrepareHouseGround(sampleArea);
                    completeHouse = true;
                    houseMin = new(float.PositiveInfinity);
                    houseMax = new(float.NegativeInfinity);
                    try
                    {
                        BuildBuilding(map, area, type);
                        AppendGeometry(capture);
                    }
                    finally { completeHouse = false; }
                    if (!float.IsFinite(houseMin.X) || !float.IsFinite(houseMax.X))
                        throw new InvalidOperationException("A completed house emitted no collision geometry.");
                    retainedHouse = new(new(houseMin - new NVector3(.001f), houseMax + new NVector3(.001f)),
                        triangles, boxes);
                    _heroHouseCollisions.Add(key, retainedHouse);
                    HeroHouseCollisionBuilds++;
                    triangles = [];
                    boxes = [];
                    capture = new ObjectGeometry();
                    _objectCapture = capture;
                }
                shared.Add(retainedHouse);
            }
            foreach (var key in _heroHouseCollisions.Keys.Where(key =>
                !wantedHouses.Contains(key) && !_heroPreviousHouseWindow.Contains(key)).ToArray())
                _heroHouseCollisions.Remove(key);
            _heroPreviousHouseWindow = wantedHouses;
            composedStatic = HeroCollisionWorld.Combine(bounds, shared);
            houseMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
            var gateGeometry = new HashCode();
            foreach (var wall in walls.Where(wall => wall.IsGate))
            {
                gateGeometry.Add(wall.Id);
                gateGeometry.Add(CaptureWallState(session.Game.Settlement!, wall, map));
            }
            var doors = new HashCode();
            foreach (int owner in owners.Order())
            {
                doors.Add(owner);
                doors.Add(map.DoorState(owner));
            }
            foreach (var yard in map.HouseYardCells.OrderBy(pair => pair.Key))
            {
                doors.Add(yard.Key); doors.Add(yard.Value);
            }
            dynamicKey = new(groundKey, fullKey.Navigation, fullKey.Yards, fullKey.Epoch,
                fullKey.Construction, fullKey.TrialHouses, gateGeometry.ToHashCode(), doors.ToHashCode());
            if (_heroDynamicCollisionKey == dynamicKey)
                retainedDynamic = _heroDynamicCollision;
            if (retainedDynamic is null)
            {
                long gatesStarted = profile ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                foreach (var wall in walls.Where(wall => wall.IsGate))
                {
                    if (profile) gateGenerations++;
                    var basis = WallBasis(wall);
                    var origin = new Vector3(wall.Center.X, WallDamageLayout.GroundHeight(wall, map), wall.Center.Y);
                    foreach (var model in WallModelParts(wall, map))
                    {
                        if (profile) gateParts++;
                        var part = model.Fragment;
                        if (part.Kind is not (WallFragmentKind.Door or WallFragmentKind.DoorBrace or WallFragmentKind.DoorStud)) continue;
                        if (profile) gateLeaves++;
                        var center = origin + basis * new Vector3(part.Center.X, part.Center.Y, part.Center.Z);
                        AddBox(new(basis.Scaled(new(part.Size.X, part.Size.Y, part.Size.Z)), center));
                    }
                }
                if (profile) gateMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(gatesStarted).TotalMilliseconds;
                stage = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (int owner in owners.Order())
                {
                    var cell = map.PosOf(owner);
                    if (StaticTrialHouse(session, cell)) continue;
                    if (map.BuildingAt(cell.X, cell.Y) is { } type)
                        BuildBuilding(map, map.BuildingFootprintAt(cell.X, cell.Y), type);
                }
                buildingMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
                stage = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (var (owner, yard) in _houseYards)
                    if (view.Contains(yard.Cell) && map.BuildingAt(owner.X, owner.Y) is not null)
                    {
                        _drawingYard = true;
                        try { HouseYard(map, yard, owner); }
                        finally { _drawingYard = false; }
                    }
                AppendGeometry(capture);
                yardMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
            }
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
        TrimHeroGroundChunks();
        phase = System.Diagnostics.Stopwatch.GetTimestamp();
        if (retainedDynamic is null)
        {
            retainedDynamic = new(bounds, triangles, boxes);
            _heroDynamicCollision = retainedDynamic;
            _heroDynamicCollisionKey = dynamicKey;
        }
        var world = new HeroCollisionWorld(bounds, version: version,
            staticGeometry: HeroCollisionWorld.Combine([composedStatic, retainedDynamic]));
        HeroCollisionIndexMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(phase).TotalMilliseconds;
        if (profile)
            LastHeroCollisionCapture = new(0, version, 0, 0, "", staticReason, 0, 0, 0,
                gateGenerations, gateParts, gateLeaves, gateMilliseconds,
                HeroCollisionGroundMilliseconds, HeroCollisionPartsMilliseconds, HeroCollisionIndexMilliseconds,
                new(featureMilliseconds, wallMilliseconds, bridgeMilliseconds, buildingMilliseconds,
                    compositionMilliseconds, houseMilliseconds, yardMilliseconds));
        if (OS.IsStdOutVerbose())
            GD.Print($"TERMCITY_HERO_COLLISION_BUILD ground={HeroCollisionGroundMilliseconds:0.00}ms " +
                $"parts={HeroCollisionPartsMilliseconds:0.00}ms index={HeroCollisionIndexMilliseconds:0.00}ms " +
                $"boxes={boxes.Count} triangles={triangles.Count} static-rebuilt={rebuildStatic} construction={session.Game.ConstructionRevision}");
        return world;

        CellRect HouseGroundArea(CellRect area, TermCity.Core.Buildings.BuildingType type)
        {
            float left = area.X, top = area.Y, right = area.Right + 1, bottom = area.Bottom + 1;
            foreach (var entrance in BuildingEntranceLayout.ForBuilding(map, area, type))
                foreach (var point in entrance.Approach)
                {
                    left = Math.Min(left, point.X); right = Math.Max(right, point.X);
                    top = Math.Min(top, point.Y); bottom = Math.Max(bottom, point.Y);
                }
            int x = Math.Max(0, (int)MathF.Floor(left) - 2), z = Math.Max(0, (int)MathF.Floor(top) - 2);
            return new(x, z, Math.Min(map.Width, (int)MathF.Ceiling(right) + 2) - x,
                Math.Min(map.Height, (int)MathF.Ceiling(bottom) + 2) - z);
        }

        void PrepareHouseGround(CellRect area)
        {
            foreach (var cell in area.Cells())
            {
                if (_groundFaces.ContainsKey(map.Index(cell.X, cell.Y))) continue;
                var chunk = (X: cell.X / span, Z: cell.Y / span);
                if (!houseGroundChunks.Add(chunk)) continue;
                houseSurfaces ??= new(layout, groundKey.LitGround, groundKey.LitInfrastructure, groundKey.EdgeRelief);
                var packet = GroundCollisionChunk(session, houseSurfaces, chunk.X, chunk.Z);
                foreach (var pair in packet.Faces) _groundFaces[pair.Key] = pair.Value;
            }
        }

        void AppendGeometry(ObjectGeometry geometry)
        {
            foreach (var transform in geometry.Instances.Values.SelectMany(parts => parts)) AddBox(transform);
            foreach (var vertices in geometry.Roofs.Values.Concat(geometry.Dirt.Values))
                for (int i = 0; i < vertices.Count; i += 3)
                    AddTriangle(vertices[i].Point, vertices[i + 1].Point, vertices[i + 2].Point);
        }

        void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            var min = a.Min(b).Min(c);
            var max = a.Max(b).Max(c);
            if (!completeHouse && (max.X < bounds.Min.X || min.X > bounds.Max.X ||
                max.Z < bounds.Min.Z || min.Z > bounds.Max.Z)) return;
            if (completeHouse)
            {
                houseMin = NVector3.Min(houseMin, Core(min));
                houseMax = NVector3.Max(houseMax, Core(max));
            }
            triangles.Add(new(Core(a), Core(b), Core(c)));
        }
        void AddBox(Transform3D transform)
        {
            if (!TryCollisionBox(transform, out var box, out var min, out var max)) return;
            if (!completeHouse && (max.X < bounds.Min.X || min.X > bounds.Max.X ||
                max.Z < bounds.Min.Z || min.Z > bounds.Max.Z)) return;
            if (completeHouse)
            {
                houseMin = NVector3.Min(houseMin, min);
                houseMax = NVector3.Max(houseMax, max);
            }
            boxes.Add(box);
        }
    }

    private static bool InsideHeroCollisionMargin(float value, float min, float max, int extent, float margin) =>
        value >= (min > 0 ? min + margin : HeroState.Radius) &&
        value <= (max < extent ? max - margin : extent - HeroState.Radius);

    private static NVector3 Core(Vector3 value) => new(value.X, value.Y, value.Z);
}
