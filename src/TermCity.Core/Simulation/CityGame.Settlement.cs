using TermCity.Core.Buildings;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed partial class CityGame
{
    private SettlementState? _settlement;
    private (int Version, int Navigation, int Paths) _settlementSitesVersion = (-1, -1, -1);
    private readonly Dictionary<(CellRect Bounds, BaileyGateSide Side), List<(BuildingType Type, CellRect Area)>?> _settlementStarterSites = [];
    private readonly Dictionary<(CellRect Bounds, BaileyGateSide Side), IReadOnlyList<CellRect>> _settlementFoundingHomes = [];
    private int _hallStepReservationVersion = -1;
    private CellRect? _hallStepReservation;
    private (int Game, int Navigation, int Terrain) _cavePlanVersion = (-1, -1, -1);
    private readonly Dictionary<(CellRect, BaileyGateSide), (SettlementCave Cave, Pos[] Clearing)?> _cavePlans = [];

    private (SettlementCave Cave, Pos[] Clearing)? FoundingCavePlan(CellRect bounds, BaileyGateSide side)
    {
        var version = (_version, Map.NavigationVersion, Map.TerrainVersion);
        if (_cavePlanVersion != version || _cavePlans.Count >= 256)
        {
            _cavePlans.Clear();
            _cavePlanVersion = version;
        }
        var key = (bounds, side);
        if (!_cavePlans.TryGetValue(key, out var plan))
            _cavePlans[key] = plan = SettlementState.PlanCave(this, bounds, side);
        return plan;
    }

    private bool HallStepsReserved(CellRect area)
    {
        if (Settlement is null || Hero is null) return false;
        if (_hallStepReservationVersion != _version)
        {
            _hallStepReservationVersion = _version;
            _hallStepReservation = null;
            foreach (var footprint in Map.BuildingFootprints.Values)
                if (Map.BuildingAt(footprint.X, footprint.Y) is { Name: "Motte and Bailey" } hall)
                {
                    _hallStepReservation = Rendering.HallEntranceLayout.ForBuilding(Map, footprint, hall).Clearance;
                    break;
                }
        }
        return _hallStepReservation is { } reserved &&
            area.X <= reserved.Right && area.Right >= reserved.X &&
            area.Y <= reserved.Bottom && area.Bottom >= reserved.Y;
    }
    public SettlementState? Settlement
    {
        get => _settlement;
        internal set
        {
            _settlement = value;
            if (value is not null) value.AttachedMap = Map;
            Map.Fortifications = value;
            Map.SetSettlementBounds(value?.Bounds);
        }
    }
    internal bool LoadedFromSave { get; set; }
    internal bool SimulationStarted { get; set; }
    public event Action? SiegeChanged;
    public event Action? SiegeWaveStarted;
    internal bool IsSettlementWall(int x, int y) => Settlement is { } settlement &&
        settlement.FortificationReserved(new(x, y));

    private bool RoadWallBlocked(int x, int y)
    {
        if (Settlement is not { } state || !state.FortificationReserved(new(x, y))) return false;
        var point = new System.Numerics.Vector2(x + .5f, y + .5f);
        return state.GroundBlocked(point) || !state.Walls.Where(w => w.IsGate && w.Health > 0).Any(gate =>
        {
            var delta = point - gate.Center;
            return Math.Abs(System.Numerics.Vector2.Dot(delta, gate.Tangent)) < (Rendering.WallDamageLayout.Width(gate) - .75f) / 2 &&
                Math.Abs(-delta.X * gate.Tangent.Y + delta.Y * gate.Tangent.X) <= 3;
        });
    }

    internal void BeginSiegeWave()
    {
        Speed = GameSpeed.Slow;
        SiegeWaveStarted?.Invoke();
    }

    private string? DebugSiegeError() => !DebugToolsAvailable ? "Siege debug actions require a Debug build." :
        Settlement is null ? "Found a bailey before using siege debug actions." : null;

    public ActionResult DebugStartSiegeWave(int swarmSize)
    {
        if (DebugSiegeError() is { } error) return ActionResult.Fail(error);
        if (swarmSize is < 1 or > SettlementState.MaximumEnemySwarm)
            return ActionResult.Fail($"Swarm size must be between 1 and {SettlementState.MaximumEnemySwarm}.");
        if (!MeetsSiegeGate(100)) return ActionResult.Fail(Config.HallMaterialEconomy
            ? "Siege waves require hall tier 2." : "Siege waves require the permanent 100-population milestone.");
        if (!Settlement!.SpawnWave(this, swarmSize))
            return ActionResult.Fail("Not enough reachable exterior dry land to place that swarm without overlapping.");
        NotifyStateChanged();
        SiegeChanged?.Invoke();
        return ActionResult.Ok($"Debug: started wave {Settlement.WaveNumber} with {swarmSize} goblins, replacing the previous swarm.");
    }

    public ActionResult DebugStageSiegeEnemy(int enemyId, Pos cell)
    {
        if (DebugSiegeError() is { } error) return ActionResult.Fail(error);
        var settlement = Settlement!;
        if (!Map.InBounds(cell.X, cell.Y) || settlement.Bounds.Contains(cell.X, cell.Y) ||
            Map.Caves.Any(cave => cave.Reservation.Contains(cell)) ||
            !Map.TerrainAt(cell.X, cell.Y).Buildable || Map.BuildingAt(cell.X, cell.Y) is not null ||
            Map.FeatureAt(cell.X, cell.Y) is not null || Map.HasRoad(cell.X, cell.Y))
            return ActionResult.Fail("The staged siege enemy must occupy clear, buildable land outside the settlement and caves.");
        var enemy = settlement.EnemyList.FirstOrDefault(candidate =>
            candidate.Id == enemyId && candidate.Health > 0 && !settlement.IsCaveScout(candidate.Id));
        if (enemy is null) return ActionResult.Fail("Choose a living siege attacker, not a cave scout.");
        double x = cell.X + 0.5, y = cell.Y + 0.5;
        if (settlement.EnemyList.Any(other => other.Id != enemy.Id && other.Health > 0 &&
            Math.Pow(x - other.X, 2) + Math.Pow(y - other.Y, 2) <
            Math.Pow(enemy.CollisionRadius + other.CollisionRadius, 2)))
            return ActionResult.Fail("The staged siege enemy would overlap another living enemy.");

        enemy.X = enemy.PreviousX = x;
        enemy.Y = enemy.PreviousY = y;
        enemy.Elevation = enemy.PreviousElevation = 0;
        enemy.LadderWallId = null;
        enemy.LadderSlot = 0;
        enemy.LadderProgress = 0;
        enemy.LadderDescending = enemy.LadderMounting = false;
        enemy.FallVelocity = 0;
        enemy.PursuingHero = false;
        enemy.HeroTarget = default;
        enemy.Route = [cell];
        enemy.RouteIndex = 0;
        enemy.WalkDistance = enemy.PreviousWalkDistance = 0;
        enemy.MotionInitialized = true;
        enemy.TraversalPlan = null;
        enemy.TraversalSearch = null;
        enemy.TraversalConnections.Clear();
        enemy.AttackCooldown = enemy.BlockedSeconds = 0;
        enemy.OrcAttacking = false;
        enemy.OrcAttackSeconds = enemy.PreviousOrcAttackSeconds = 0;
        settlement.Revision++;
        NotifyStateChanged();
        SiegeChanged?.Invoke();
        return ActionResult.Ok($"Debug: staged siege enemy {enemy.Id} at {cell} for the hero performance fixture.");
    }

    public ActionResult DebugRemoveGoblins()
    {
        if (DebugSiegeError() is { } error) return ActionResult.Fail(error);
        var siege = Settlement!;
        int removed = siege.EnemyList.Count;
        siege.EnemyList.Clear();
        siege.ClearAssault();
        siege.ProjectileList.Clear();
        siege.Accumulator = 0;
        siege.NextWaveSeconds = siege.NextWaveIntervalSeconds;
        siege.Revision++;
        NotifyStateChanged();
        SiegeChanged?.Invoke();
        return ActionResult.Ok($"Debug: removed {removed} goblins and reset the next-wave countdown.");
    }

    public ActionResult DebugRepairAllBuildings()
    {
        if (DebugSiegeError() is { } error) return ActionResult.Fail(error);
        foreach (var wall in Settlement!.Walls) wall.Health = wall.MaxHealth;
        Settlement.ClearRepairCrew();
        Settlement.Revision++;
        NotifyStateChanged();
        SiegeChanged?.Invoke();
        return ActionResult.Ok("Debug: repaired all walls, gates, towers and mounted defenses for free.");
    }

    private void AdvanceSiege(double seconds)
    {
        if (Settlement is not { } settlement) return;
        int before = settlement.Revision;
        settlement.Advance(this, seconds);
        if (before != settlement.Revision) SiegeChanged?.Invoke();
    }

    private bool ValidSettlementBounds(CellRect bounds) =>
        bounds.Width is >= SettlementState.MinimumEnclosureSize and <= SettlementState.MaximumEnclosureSize &&
        bounds.Height is >= SettlementState.MinimumEnclosureSize and <= SettlementState.MaximumEnclosureSize &&
        bounds.X >= 2 && bounds.Y >= 2 &&
        (long)bounds.X + bounds.Width <= Map.Width - 2 && (long)bounds.Y + bounds.Height <= Map.Height - 2;

    private List<(BuildingType Type, CellRect Area)>? SettlementBuildings(CellRect bounds,
        BaileyGateSide gateSide = BaileyGateSide.Right)
    {
        var version = (_version, Map.NavigationVersion, Map.FootpathVersion);
        if (_settlementSitesVersion != version)
        {
            _settlementStarterSites.Clear();
            _settlementFoundingHomes.Clear();
            _settlementSitesVersion = version;
        }
        if (_settlementStarterSites.TryGetValue((bounds, gateSide), out var cached)) return cached;
        if (_settlementStarterSites.Count >= 256)
        {
            _settlementStarterSites.Clear();
            _settlementFoundingHomes.Clear();
        }
        return _settlementStarterSites[(bounds, gateSide)] = FindSettlementBuildings(bounds, gateSide);
    }

    private List<(BuildingType Type, CellRect Area)>? FindSettlementBuildings(CellRect bounds, BaileyGateSide gateSide)
    {
        var result = new List<(BuildingType Type, CellRect Area)>();
        HashSet<Pos>? reachable = null;
        SettlementState? wetLayout = null;
        Pos gateStart = default;
        HashSet<Pos> Flood(CellRect? candidate)
        {
            bool Open(Pos p) => bounds.Contains(p) && Map.TerrainAt(p.X, p.Y).Buildable &&
                candidate?.Contains(p) != true && !result.Any(existing => existing.Area.Contains(p)) &&
                !wetLayout!.GroundBlocked(new(p.X + .5f, p.Y + .5f));
            var cells = new HashSet<Pos>();
            var queue = new Queue<Pos>();
            if (Open(gateStart)) { cells.Add(gateStart); queue.Enqueue(gateStart); }
            while (queue.TryDequeue(out var p))
                foreach (var direction in RoadNetwork.Neighbors)
                {
                    var next = p.Offset(direction.Dx, direction.Dy);
                    if (!cells.Contains(next) && Open(next) && wetLayout!.CanWalk(
                        new(p.X + .5f, p.Y + .5f), new(next.X + .5f, next.Y + .5f)))
                    { cells.Add(next); queue.Enqueue(next); }
                }
            return cells;
        }
        if (Config.StandardHousingPilot || bounds.Cells().Any(p => !Map.TerrainAt(p.X, p.Y).Buildable))
        {
            var gate = gateSide switch
            {
                BaileyGateSide.Right => new Pos(bounds.Right, bounds.Y + bounds.Height / 2),
                BaileyGateSide.Bottom => new Pos(bounds.X + bounds.Width / 2, bounds.Bottom),
                BaileyGateSide.Left => new Pos(bounds.X, bounds.Y + bounds.Height / 2),
                _ => new Pos(bounds.X + bounds.Width / 2, bounds.Y),
            };
            if (!Map.TerrainAt(gate.X, gate.Y).Buildable) return null;
            gateStart = gate;
            wetLayout = new(bounds, gateSide, terrain: Map, spacedFoundingTowers: true);
            reachable = Flood(null);
        }
        foreach (string name in Config.ManualStarterUtilities
            ? new[] { "Motte and Bailey" }
            : new[] { "Motte and Bailey", "Town Well", "Woodlot" })
        {
            var type = Map.Content.Buildings.Find(name);
            if (type is null) return null;
            var positions = new CellRect(bounds.X + 2, bounds.Y + 2, bounds.Width - 4, bounds.Height - 4).Cells()
                .OrderBy(p => Math.Abs(p.X + type.Width / 2 - (bounds.X + bounds.Width / 2)) +
                    Math.Abs(p.Y + type.Height / 2 - (bounds.Y + bounds.Height / 2)))
                .ThenBy(p => p.Y).ThenBy(p => p.X);
            CellRect? chosen = null;
            foreach (var p in positions)
            {
                var area = type.FootprintAt(p.X, p.Y);
                if (area.Right >= bounds.Right - 1 || area.Bottom >= bounds.Bottom - 1 ||
                    !CanPlaceBuilding(type, p.X, p.Y) ||
                    reachable is not null && !area.Cells().All(reachable.Contains) ||
                    result.Any(existing => area.X <= existing.Area.Right && area.Right >= existing.Area.X &&
                        area.Y <= existing.Area.Bottom && area.Bottom >= existing.Area.Y)) continue;
                if (Config.StandardHousingPilot &&
                    (WallDistance(bounds, area) < 3 || !SettlementRepairAccessClear(wetLayout!, area))) continue;
                if (Config.HeroPrototype)
                {
                    var hall = result.FirstOrDefault(existing => existing.Type.Name == "Motte and Bailey");
                    if (type.Name == "Motte and Bailey")
                    {
                        var entrance = Rendering.HallEntranceLayout.ForBuilding(Map, area, type);
                        if (entrance.Clearance.Cells().Any(cell => !bounds.Contains(cell) ||
                            !Map.TerrainAt(cell.X, cell.Y).Buildable)) continue;
                    }
                    else if (hall.Type is not null &&
                        Rendering.HallEntranceLayout.ForBuilding(Map, hall.Area, hall.Type).Clearance.Cells().Any(area.Contains))
                        continue;
                }
                if (wetLayout is not null)
                {
                    var after = Flood(area);
                    bool Access(CellRect plot) => plot.Cells().Any(cell => RoadNetwork.Neighbors.Any(direction =>
                        after.Contains(cell.Offset(direction.Dx, direction.Dy))));
                    if (Config.StandardHousingPilot)
                    {
                        if (!FoundingBuildingAccess(type, area, after) ||
                            result.Any(existing => !FoundingBuildingAccess(existing.Type, existing.Area, after))) continue;
                    }
                    else if (!Access(area) || result.Any(existing => !Access(existing.Area))) continue;
                }
                chosen = area;
                break;
            }
            if (chosen is null) return null;
            result.Add((type, chosen.Value));
            if (wetLayout is not null) reachable = Flood(null);
        }
        if (Config.StandardHousingPilot && !Config.HallMaterialEconomy)
            _settlementFoundingHomes[(bounds, gateSide)] = FindFoundingHomePlots(bounds, result, wetLayout!);
        return result;
    }

    private bool FoundingBuildingAccess(BuildingType type, CellRect area, HashSet<Pos> reached) =>
        Rendering.BuildingEntranceLayout.ForBuilding(Map, area, type, previewRotation: 0).Any(entrance =>
        {
            var outside = entrance.Boundary + entrance.Direction * .01f;
            return reached.Contains(new((int)MathF.Floor(outside.X), (int)MathF.Floor(outside.Y)));
        });

    public IReadOnlyList<CellRect> SettlementFoundingHomePlots(CellRect bounds,
        BaileyGateSide gateSide = BaileyGateSide.Right)
    {
        if (!Config.StandardHousingPilot || !ValidSettlementBounds(bounds) || !Enum.IsDefined(gateSide))
            return [];
        if (SettlementBuildings(bounds, gateSide) is null) return [];
        return _settlementFoundingHomes.GetValueOrDefault((bounds, gateSide)) ?? [];
    }

    private IReadOnlyList<CellRect> FindFoundingHomePlots(CellRect bounds,
        List<(BuildingType Type, CellRect Area)> starters, SettlementState proposed)
    {
        var home = Map.Content.Buildings.Get("Stone Home");
        var hall = starters.Single(building => building.Type.Name == "Motte and Bailey");
        var steps = Config.HeroPrototype
            ? Rendering.HallEntranceLayout.ForBuilding(Map, hall.Area, hall.Type).Clearance : (CellRect?)null;
        var reservations = starters.Select(building => building.Area)
            .Concat(steps is { } clearance ? [clearance] : Array.Empty<CellRect>()).ToArray();
        bool Overlap(CellRect a, CellRect b) => a.X <= b.Right && a.Right >= b.X && a.Y <= b.Bottom && a.Bottom >= b.Y;
        HashSet<Pos> Reached(params CellRect[] homes)
        {
            bool Open(Pos cell) => bounds.Contains(cell) && Map.TerrainAt(cell.X, cell.Y).Buildable &&
                !starters.Any(building => building.Area.Contains(cell)) && !homes.Any(area => area.Contains(cell)) &&
                !proposed.GroundBlocked(new(cell.X + .5f, cell.Y + .5f));
            var reached = new HashSet<Pos>();
            var queue = new Queue<Pos>();
            foreach (var gate in proposed.Walls.Where(wall => wall.IsGate && wall.Health > 0))
                if (Open(gate.Cell) && reached.Add(gate.Cell)) queue.Enqueue(gate.Cell);
            while (queue.TryDequeue(out var cell))
                foreach (var (dx, dy) in RoadNetwork.Neighbors)
                {
                    var next = cell.Offset(dx, dy);
                    if (!reached.Contains(next) && Open(next) && proposed.CanWalk(
                        new(cell.X + .5f, cell.Y + .5f), new(next.X + .5f, next.Y + .5f)))
                    { reached.Add(next); queue.Enqueue(next); }
                }
            return reached;
        }
        bool StartersAccessible(HashSet<Pos> reached) => starters.All(building => FoundingBuildingAccess(building.Type, building.Area, reached)) &&
            (steps is null || steps.Value.Cells().Where(cell => !hall.Area.Contains(cell)).All(reached.Contains));
        var baseline = Reached();
        if (!StartersAccessible(baseline)) return [];
        var candidates = SettlementSites(bounds, home, reservations, packed: false)
            .Where(area => SettlementRepairAccessClear(proposed, area) && FoundingBuildingAccess(home, area, baseline)).ToArray();
        for (int first = 0; first < candidates.Length; first++)
        {
            var afterFirst = Reached(candidates[first]);
            if (!StartersAccessible(afterFirst) || !FoundingBuildingAccess(home, candidates[first], afterFirst)) continue;
            for (int second = first + 1; second < candidates.Length; second++)
            {
                if (Overlap(candidates[first], candidates[second])) continue;
                var reached = Reached(candidates[first], candidates[second]);
                if (StartersAccessible(reached) && FoundingBuildingAccess(home, candidates[first], reached) &&
                    FoundingBuildingAccess(home, candidates[second], reached))
                    return Array.AsReadOnly(new[] { candidates[first], candidates[second] });
            }
        }
        return [];
    }

    public string? SettlementPlacementError(CellRect bounds, BaileyGateSide gateSide = BaileyGateSide.Right)
    {
        if (Settlement is not null) return "A settlement has already been founded.";
        if (!Enum.IsDefined(gateSide)) return "Unknown gate facing.";
        if (!ValidSettlementBounds(bounds)) return "Choose a 12x12 to 160x160 enclosure with two clear cells beyond every edge.";
        foreach (var p in bounds.Cells())
        {
            if (!Map.TerrainAt(p.X, p.Y).Buildable &&
                Map.TerrainAt(p.X, p.Y).Name != Terrain.DefaultTerrains.WaterName)
                return "The enclosure needs buildable land or water for grated wall crossings.";
            if (Map.HasRoad(p.X, p.Y) || Network.RoadOverlapsCell(Map.Index(p.X, p.Y)))
                return "Roads cross the enclosure; choose clear land.";
            if (Map.BuildingAt(p.X, p.Y) is not null || Map.ZoneAt(p.X, p.Y) != ZoneType.None)
                return "The enclosure must be free of buildings and zones.";
        }
        foreach (var p in new CellRect(bounds.X - 2, bounds.Y - 2, bounds.Width + 4, bounds.Height + 4).Cells())
            if (WorldScale.FortificationReserved(bounds, p) &&
                ((!Map.TerrainAt(p.X, p.Y).Buildable && Map.TerrainAt(p.X, p.Y).Name != Terrain.DefaultTerrains.WaterName) ||
                 Map.BuildingAt(p.X, p.Y) is not null ||
                 Map.ZoneAt(p.X, p.Y) != ZoneType.None || Map.HasRoad(p.X, p.Y) ||
                 Network.RoadOverlapsCell(Map.Index(p.X, p.Y))))
                return "Towers and future wall upgrades need a clear two-cell corridor on both sides.";
        var starterBuildings = SettlementBuildings(bounds, gateSide);
        if (starterBuildings is null)
            return Config.StandardHousingPilot && !Config.HallMaterialEconomy
                ? Config.ManualStarterUtilities
                    ? "The enclosure needs a dry gate, a connected hall site and two complete 10x10 Stone Home plots with clear approaches and repair alleys."
                    : "The enclosure needs a dry gate, connected dry sites for its seat, well and woodlot, and two complete 10x10 Stone Home plots with clear approaches and repair alleys."
                : Config.ManualStarterUtilities
                    ? "The enclosure needs a dry gate and a connected dry site for its central hall."
                    : "The enclosure needs a dry gate and connected dry sites for its central seat, well and woodlot.";
        if (Config.HeroPrototype)
        {
            var proposed = new SettlementState(bounds, gateSide, terrain: Map, spacedFoundingTowers: true);
            var hall = starterBuildings.Single(building => building.Type.Name == "Motte and Bailey");
            var entrance = Rendering.HallEntranceLayout.ForBuilding(Map, hall.Area, hall.Type);
            if (entrance.Clearance.Cells().Any(p => !bounds.Contains(p) || !Map.TerrainAt(p.X, p.Y).Buildable ||
                starterBuildings.Any(building => building.Type.Name != "Motte and Bailey" && building.Area.Contains(p))) ||
                proposed.GroundBlocked(new(entrance.Feet.X, entrance.Feet.Z), HeroState.Radius))
                return "Leave clear dry ground in front of the hall steps for the founder's rally point.";
        }
        if (Config.StandardHousingPilot && !Config.HallMaterialEconomy && SettlementFoundingHomePlots(bounds, gateSide).Count < 2)
            return "The enclosure needs two complete 10x10 Stone Home plots with walkable gate and starter access, clear hall steps and repair alleys. Try more clear land; 64x64 is a comfortable starting size.";
        if (Config.CaveScouting && Map.CaveFoundingPlacementError(bounds) is { } caveError)
            return caveError;
        if (Config.PersistentEnemyCave && !Config.CaveScouting && FoundingCavePlan(bounds, gateSide) is null)
            return "The settlement needs room for a dry, body-clear cave and a reachable exterior approach within 64 route steps.";
        return null;
    }

    public Quote QuoteSettlement(CellRect bounds, BaileyGateSide gateSide = BaileyGateSide.Right)
    {
        if (SettlementPlacementError(bounds, gateSide) is not null) return new(0, 0, Math.Max(0, bounds.Area));
        var buildings = SettlementBuildings(bounds, gateSide)!;
        int wallCells = 2 * bounds.Width + 2 * bounds.Height - 4;
        int cost = wallCells * 20 + buildings.Sum(b => BuildingCostAt(b.Type, b.Area.X, b.Area.Y));
        return PricePlacement(wallCells, cost, 0);
    }

    public ActionResult FoundSettlement(CellRect bounds, BaileyGateSide gateSide = BaileyGateSide.Right)
    {
        if (!Enum.IsDefined(gateSide)) return ActionResult.Fail("Unknown gate facing.");
        string? error = SettlementPlacementError(bounds, gateSide);
        if (error is not null) return ActionResult.Fail(error);
        var buildings = SettlementBuildings(bounds, gateSide)!;
        var quote = QuoteSettlement(bounds, gateSide);
        if (Config.HallMaterialEconomy && CheckSpend(quote, "Founding") is { } failure) return failure;
        if (!Config.HallMaterialEconomy && Money < quote.Cost) return ActionResult.Fail(Config.ManualStarterUtilities
            ? $"The enclosure and hall cost {quote.Cost:N0} gold."
            : $"The enclosure, seat, well and woodlot cost {quote.Cost:N0} gold.");
        var cavePlan = Config.PersistentEnemyCave && !Config.CaveScouting ? FoundingCavePlan(bounds, gateSide) : null;
        if (Config.PersistentEnemyCave && !Config.CaveScouting && cavePlan is null)
            return ActionResult.Fail("The cave approach changed; choose a reachable dry founding site.");
        // Validate the entire transaction before changing any layer, treasury or permanent milestone.
        if (Config.HallMaterialEconomy)
        {
            foreach (var b in buildings)
            {
                Map.SetBuildingFootprint(b.Type, b.Area);
                if (b.Type.IsService)
                    Map.BuildingEstablishedDays[Map.Index(b.Area.X, b.Area.Y)] = ElapsedDays;
            }
            SpendPlacement(quote);
        }
        else
        {
            foreach (var b in buildings)
            {
                var result = PlaceBuilding(b.Type, b.Area);
                if (!result.Success) throw new InvalidOperationException("Validated settlement placement failed: " + result.Message);
            }
            Money -= quote.Cells * 20;
        }
        foreach (var p in bounds.Cells()) Map.SetFeature(p.X, p.Y, null);
        foreach (var p in new CellRect(bounds.X - 2, bounds.Y - 2, bounds.Width + 4, bounds.Height + 4).Cells())
            if (WorldScale.FortificationReserved(bounds, p)) Map.SetFeature(p.X, p.Y, null);
        Settlement = new SettlementState(bounds, gateSide, terrain: Map, spacedFoundingTowers: true);
        if (Config.HallMaterialEconomy)
        {
            HallTier = 1;
            Workers = 6;
        }
        if (Config.CaveScouting)
        {
            Settlement.InitializeCaveScouting(this);
            Report(new CityEvent(Week, EventKind.Raid,
                Map.Caves.Count > 0
                    ? "Caves lie in the wilderness. Their scouts must find the bailey and return home before raiders learn of it."
                    : "This map formed no suitable cave outcrops. No cave scouts can emerge here.", []));
        }
        if (cavePlan is { } plan)
        {
            foreach (var cell in plan.Clearing) Map.SetFeature(cell.X, cell.Y, null);
            Settlement.Cave = plan.Cave;
            Report(new CityEvent(Week, EventKind.Raid,
                "Scouts discovered a cave beyond the walls. Its mouth is marked on the map; goblins may emerge once the hamlet reaches 100 souls.",
                [Map.Index(plan.Cave.Mouth.X, plan.Cave.Mouth.Y)], Bad: true));
        }
        CreateFounder();
        Notify(roadsChanged: false, servicesChanged: true);
        return ActionResult.Ok(Config.ManualStarterUtilities
            ? $"Founded the enclosure and hall for {PlacementPrice(quote)}. Place a well and woodlot when needed."
            : $"Founded a walled settlement with a seat, well and woodlot for {PlacementPrice(quote)}.",
            quote.Cost, quote.Cells);
    }

    internal void ClearSettlementReservations()
    {
        if (Settlement is not { } settlement) return;
        foreach (var p in settlement.Bounds.Cells())
            if (Map.BuildingAt(p.X, p.Y) is null && Map.ZoneAt(p.X, p.Y) != ZoneType.None)
                Map.SetZone(p.X, p.Y, ZoneType.None);
    }

    internal int SettlementResidentialCapacity(CellRect bounds, BaileyGateSide gateSide)
    {
        var reserved = SettlementBuildings(bounds, gateSide)!;
        return SettlementSites(bounds, Map.Content.Buildings.ForZone(ZoneType.Residential)!, reserved.Select(b => b.Area).ToArray()).Count *
            (Map.Content.Buildings.ForZone(ZoneType.Residential)?.Capacity ?? 0);
    }

    public string? WallDefensePlacementError(Pos cell, WallDefenseKind kind, int? wallId = null)
    {
        if (!Enum.IsDefined(kind)) return "Unknown wall defense.";
        var wall = wallId is { } id ? Settlement?.Walls.FirstOrDefault(w => w.Id == id && w.Cell == cell) : Settlement?.WallAt(cell);
        if (wall is null) return "Choose a settlement wall or tower.";
        if (wall.IsGateWing) return "Choose the gate centre when mounting a defense.";
        if (wall.Health <= 0) return "Repair this wall before mounting a defense.";
        if (!wall.IsTower && wall.Start is not null && wall.Length < 1.2f && kind != WallDefenseKind.None)
            return "This section is too short for a safe weapon platform. Choose a longer span or tower.";
        if (wall.Defense == kind) return "This wall already has that defense.";
        var definition = WallDefenses.Get(kind);
        if (ProgressionGateError(definition.RequiredPopulation) is { } requirement) return requirement;
        if (Config.HallMaterialEconomy) return PlacementFundingError(PricePlacement(1, definition.Cost, 0), definition.Name);
        if (Money < definition.Cost) return $"{definition.Name} costs {definition.Cost:N0} gold.";
        return null;
    }

    public ActionResult PlaceWallDefense(Pos cell, WallDefenseKind kind, int? wallId = null, int facing = 1)
    {
        if (facing is not (-1 or 1)) return ActionResult.Fail("Choose one of the wall's two defended faces.");
        var error = WallDefensePlacementError(cell, kind, wallId);
        if (error is not null) return ActionResult.Fail(error);
        var wall = wallId is { } id ? Settlement!.Walls.Single(w => w.Id == id) : Settlement!.WallAt(cell)!;
        var definition = WallDefenses.Get(kind);
        var quote = PricePlacement(1, definition.Cost, 0);
        SpendPlacement(quote);
        wall.Defense = kind;
        wall.DefenseFacing = facing;
        Settlement.InvalidateAttackGeometry();
        // Remounting must not reset a spent weapon's reload.
        wall.DefenseCooldown = Math.Max(wall.DefenseCooldown, definition.ReloadSeconds);
        Settlement.Revision++;
        NotifyStateChanged();
        SiegeChanged?.Invoke();
        return ActionResult.Ok(kind == WallDefenseKind.None ? "Removed the mounted defense." :
            $"Mounted {definition.Name} for {PlacementPrice(quote)}.", quote.Cost);
    }

    public int WallUpgradeCost => Settlement is not { } settlement || settlement.Material == WallMaterial.ReinforcedStone
        ? 0 : (int)Math.Ceiling(settlement.Walls.Sum(w => (double)w.Length) *
            (settlement.Material == WallMaterial.Wood ? 60 : 120));

    public int WallRepairCost => Settlement is not { } settlement ? 0 :
        (int)Math.Ceiling(settlement.WallSections.Sum(w => w.MaxHealth - w.Health) * 0.4);

    public string? WallUpgradeError()
    {
        if (Settlement is not { } settlement) return "Found a settlement first.";
        if (settlement.UpgradeTargetMaterial is not null) return "The purchased wall upgrade is already under construction.";
        if (settlement.Material == WallMaterial.ReinforcedStone) return "The walls are fully upgraded.";
        int required = settlement.Material == WallMaterial.Wood ? 250 : 1_000;
        if (ProgressionGateError(required) is { } requirement) return requirement;
        if (Config.HallMaterialEconomy) return PlacementFundingError(PricePlacement(1, WallUpgradeCost, 0, true), "Wall upgrade");
        return Money < WallUpgradeCost ? $"The wall upgrade costs {WallUpgradeCost:N0} gold." : null;
    }

    public string? WallRepairError()
    {
        if (Settlement is null) return "Found a settlement first.";
        if (Settlement.InteriorRaid is not null) return "Drive off the raiders before rebuilding the breached wall.";
        if (WallRepairCost == 0) return "The walls need no repairs.";
        if (Config.HallMaterialEconomy) return PlacementFundingError(PricePlacement(1, WallRepairCost, 0, Settlement.Material != WallMaterial.Wood), "Wall repairs");
        return Money < WallRepairCost ? $"Wall repairs cost {WallRepairCost:N0} gold." : null;
    }

    public ActionResult UpgradeSettlementWalls()
    {
        if (Settlement?.UpgradeTargetMaterial is not null)
            return ActionResult.Fail("The purchased wall upgrade is already under construction.");
        if (WallUpgradeError() is { } error) return ActionResult.Fail(error);
        var settlement = Settlement!;
        var quote = PricePlacement(1, WallUpgradeCost, 0, true);
        SpendPlacement(quote);
        settlement.BeginUpgrade();
        NotifyStateChanged();
        SiegeChanged?.Invoke();
        return ActionResult.Ok($"Purchased {settlement.UpgradeTargetMaterial} walls for {PlacementPrice(quote)}; crews will upgrade one section at a time.", quote.Cost);
    }

    public ActionResult RepairSettlementWalls()
    {
        if (WallRepairError() is { } error) return ActionResult.Fail(error);
        var settlement = Settlement!;
        var quote = PricePlacement(1, WallRepairCost, 0, settlement.Material != WallMaterial.Wood);
        SpendPlacement(quote);
        foreach (var wall in settlement.Walls) wall.Health = wall.MaxHealth;
        settlement.ClearRepairCrew();
        settlement.Revision++;
        NotifyStateChanged();
        SiegeChanged?.Invoke();
        return ActionResult.Ok($"Repaired the settlement walls for {PlacementPrice(quote)}.", quote.Cost);
    }
}

public static partial class SettlementDebugSetup
{
    public const int DefaultWallSize = 64;

    public static string? EnclosureSizeError(CityGame game, int? wallWidth, int? wallHeight)
    {
        if (wallWidth is null && wallHeight is null) return null;
        if (wallWidth is not { } width || wallHeight is not { } height)
            return "Enter both starting wall width and height.";
        if (width is < SettlementState.MinimumEnclosureSize or > SettlementState.MaximumEnclosureSize ||
            height is < SettlementState.MinimumEnclosureSize or > SettlementState.MaximumEnclosureSize)
            return $"Wall width and height must each be {SettlementState.MinimumEnclosureSize}-{SettlementState.MaximumEnclosureSize} cells.";
        if (width > game.Map.Width - 4 || height > game.Map.Height - 4)
            return $"This map supports starting walls up to {Math.Min(SettlementState.MaximumEnclosureSize, game.Map.Width - 4)}x" +
                $"{Math.Min(SettlementState.MaximumEnclosureSize, game.Map.Height - 4)} cells, leaving space outside the walls.";
        return null;
    }

    public static Pos Apply(CityGame game, bool siege = false, BaileyGateSide gateSide = BaileyGateSide.Right,
        int? wallWidth = null, int? wallHeight = null, bool caveAdjacent = false)
    {
        if (!CityGame.DebugToolsAvailable) throw new InvalidOperationException("Settlement presets require a Debug build.");
        if (game.LoadedFromSave || game.SimulationStarted || game.Settlement is not null ||
            game.Day != 0 || game.DayProgressSeconds != 0 || game.GrowthState.Planned ||
            game.Map.BuildingFootprints.Count != 0 || game.Map.BuildingLayer.Any(id => id != 0) ||
            Zones.Placeable.Any(zone => game.Map.ZoneCells(zone).Any()))
            throw new InvalidOperationException("Settlement presets require a new empty city.");
        if (EnclosureSizeError(game, wallWidth, wallHeight) is { } error)
            throw new InvalidOperationException(error);
        CellRect? chosen = null;
        var sizes = wallWidth is { } requestedWidth && wallHeight is { } requestedHeight
            ? new[] { (Width: requestedWidth, Height: requestedHeight) }
            : siege ? new[] { (64, 64), (56, 56), (48, 48), (40, 40), (36, 36) } :
                new[] { (64, 64), (56, 56), (48, 48), (40, 40), (36, 36) };
        var selectedGateSide = gateSide;
        if (caveAdjacent)
            foreach (var (width, height) in sizes)
            {
                foreach (var cave in game.Map.Caves)
                {
                    foreach (int turn in new[] { 0, 1, 3, 2 })
                    {
                        foreach (int shift in new[] { 0, -8, 8, -16, 16, -24, 24 })
                        {
                            var caveSide = (BaileyGateSide)(((int)cave.Facing + turn) % 4);
                            var rock = cave.Reservation;
                            CellRect bounds = caveSide switch
                            {
                                BaileyGateSide.Right => new(rock.Right + GameMap.CaveFoundingClearance + 1,
                                    cave.Mouth.Y - height / 2 + shift, width, height),
                                BaileyGateSide.Left => new(rock.X - GameMap.CaveFoundingClearance - width,
                                    cave.Mouth.Y - height / 2 + shift, width, height),
                                BaileyGateSide.Bottom => new(cave.Mouth.X - width / 2 + shift,
                                    rock.Bottom + GameMap.CaveFoundingClearance + 1, width, height),
                                _ => new(cave.Mouth.X - width / 2 + shift,
                                    rock.Y - GameMap.CaveFoundingClearance - height, width, height),
                            };
                            var approachGate = caveSide switch
                            {
                                BaileyGateSide.Right => BaileyGateSide.Left,
                                BaileyGateSide.Left => BaileyGateSide.Right,
                                BaileyGateSide.Bottom => BaileyGateSide.Top,
                                _ => BaileyGateSide.Bottom,
                            };
                            if (!CanStageAt(bounds, approachGate)) continue;
                            chosen = bounds;
                            selectedGateSide = approachGate;
                            break;
                        }
                        if (chosen is not null) break;
                    }
                    if (chosen is not null) break;
                }
                if (chosen is not null) break;
            }
        foreach (var (width, height) in sizes)
        {
            if (chosen is not null) break;
            for (int y = 1; y + height < game.Map.Height && chosen is null; y++)
                for (int x = 1; x + width < game.Map.Width; x++)
                {
                    var bounds = new CellRect(x, y, width, height);
                    if (!CanStageAt(bounds, selectedGateSide)) continue;
                    chosen = bounds;
                    break;
                }
            if (chosen is not null) break;
        }
        if (chosen is not { } area)
            throw new DebugSettlementSiteUnavailableException(wallWidth is { } w && wallHeight is { } h
                ? $"No affordable {w}x{h} enclosure with dry, reachable starter sites fits this map. Choose smaller walls or a different map."
                : "No affordable enclosure with dry, reachable starter sites fits this map.");
        var result = game.FoundSettlement(area, selectedGateSide);
        if (!result.Success) throw new InvalidOperationException(result.Message);
        if (siege)
        {
            var garrisons = GarrisonSites(game, area);
            if (game.Config.HallMaterialEconomy)
            {
                game.HallTier = CityGame.TierForPopulationGate(100);
                game.Workers = game.WorkerCapacity;
                game.Stockpile = game.StorageCapacity;
            }
            else
            {
                int remaining = 100;
                var type = game.Map.Content.Buildings.ForZone(ZoneType.Residential)!;
                int homeCount = (100 + type.Capacity - 1) / type.Capacity;
                foreach (var plot in SpreadPlots(game, ZoneType.Residential, homeCount, garrisons.Select(g => g.Area).ToArray()))
                {
                    if (remaining <= 0) break;
                    var home = game.Map.Content.Buildings.Find(CellHash.Pick(plot.X, plot.Y, 2) == 0 ? "Timber Home" : "Stone Home") ?? type;
                    game.Map.SetBuildingFootprint(home, plot);
                    int people = Math.Min(remaining, type.Capacity);
                    int adults = Math.Min(people, 4);
                    game.Map.SetHousehold(plot.X, plot.Y, new Household((byte)adults, (byte)(people - adults), 0));
                    remaining -= people;
                }
                if (remaining != 0)
                    throw new DebugSettlementSiteUnavailableException("The debug enclosure cannot house 100 residents with both garrisons. Choose larger walls.");
            }
            game.Touch();
            foreach (var garrison in garrisons)
            {
                var placed = game.PlaceBuilding(garrison.Type, garrison.Area);
                if (!placed.Success)
                    throw new DebugSettlementSiteUnavailableException($"Debug siege {garrison.Type.Name} placement failed: {placed.Message}");
            }
            foreach (var zone in new[] { ZoneType.Commercial, ZoneType.Industrial })
            {
                var workplace = game.Map.Content.Buildings.ForZone(zone);
                if (workplace is null) continue;
                int supported = game.SupportedCells(zone);
                foreach (var plot in SpreadPlots(game, zone, supported))
                {
                    string trade = zone == ZoneType.Commercial ? "Supply Shop" :
                        CellHash.Pick(plot.X, plot.Y, 3) switch { 0 => "Blacksmith", 1 => "Woodsmith", _ => "Armory" };
                    game.Map.SetBuildingFootprint(game.Map.Content.Buildings.Find(trade) ?? workplace, plot);
                }
            }
            // This fixture represents an established hamlet. Missing establishment dates already mean
            // established service in both the simulation and legacy saves; no calendar or disasters need advancing.
            foreach (int service in game.Map.ServiceCells) game.Map.BuildingEstablishedDays.Remove(service);
            game.Touch();
        }
        game.Paused = false;
        return new(area.X + area.Width / 2, area.Y + area.Height / 2);

        bool CanStageAt(CellRect bounds, BaileyGateSide side)
        {
            var quote = game.QuoteSettlement(bounds, side);
            if (quote.Cells == 0) return false;
            return game.Config.HallMaterialEconomy
                ? game.PlacementFundingError(quote, "Founding") is null
                : quote.Cost <= game.Money && (!siege || game.SettlementResidentialCapacity(bounds, side) >= 100);
        }
    }

    private static List<(BuildingType Type, CellRect Area)> GarrisonSites(CityGame game, CellRect bounds)
    {
        var result = new List<(BuildingType Type, CellRect Area)>();
        var gate = game.Settlement!.Walls.Single(w => w.IsGate).Cell;
        foreach (string name in new[] { "Guard Post", "Archer Barracks" })
        {
            var type = game.Map.Content.Buildings.Get(name);
            var site = bounds.Cells().OrderBy(p => Math.Abs(p.X - gate.X) + Math.Abs(p.Y - gate.Y))
                .ThenBy(p => p.Y).ThenBy(p => p.X)
                .Select(p => type.FootprintAt(p.X, p.Y))
                .Where(footprint => footprint.Cells().All(p => game.CanBuildOn(p.X, p.Y)) &&
                    !result.Any(other => footprint.Cells().Any(p => other.Area.Contains(p))) &&
                    game.Settlement.GarrisonPlacementError(game, type, footprint) is null)
                .Select(footprint => (CellRect?)footprint).FirstOrDefault();
            if (site is not { } area)
                throw new DebugSettlementSiteUnavailableException($"The debug enclosure has no safe interior site for {name}.");
            result.Add((type, area));
        }
        return result;
    }

    private static IEnumerable<CellRect> SpreadPlots(CityGame game, ZoneType zone, int count,
        IReadOnlyList<CellRect>? reserved = null)
    {
        var bounds = game.Settlement!.Bounds;
        double centerX = bounds.X + bounds.Width / 2.0, centerY = bounds.Y + bounds.Height / 2.0;
        var candidates = game.VacantPlots(zone).Where(plot =>
            reserved is null || !reserved.Any(other => plot.Cells().Any(p => other.Contains(p)))).ToList();
        var selected = new List<CellRect>();
        double Distance(CellRect a, CellRect b) => Math.Pow(a.X + a.Width / 2.0 - b.X - b.Width / 2.0, 2) +
            Math.Pow(a.Y + a.Height / 2.0 - b.Y - b.Height / 2.0, 2);
        for (int n = 0; n < count && candidates.Count > 0; n++)
        {
            var plot = candidates.OrderByDescending(p => selected.Count > 0 ? selected.Min(other => Distance(p, other)) : 0)
                .ThenBy(p => Math.Pow(p.X + p.Width / 2.0 - centerX, 2) + Math.Pow(p.Y + p.Height / 2.0 - centerY, 2))
                .ThenBy(p => p.Y).ThenBy(p => p.X).First();
            candidates.Remove(plot);
            selected.Add(plot);
            yield return plot;
        }
    }
}
