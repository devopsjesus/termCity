using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed record CaveScoutStatus(int CaveId, int? ScoutId, bool Discovered, bool Returning,
    bool Reported, double ReplacementSeconds, double PreparationSeconds, int Expeditions, bool HasEmerged = false);

public sealed record CaveScoutTrace
{
    public required int CaveId { get; init; }
    public int? ScoutId { get; init; }
    public required string Phase { get; init; }
    public Vector2? Position { get; init; }
    public Pos? Goal { get; init; }
    public int RouteIndex { get; init; }
    public int Visited { get; init; }
    public int Trail { get; init; }
    public int Surveyed { get; init; }
    public Pos? FrontierGoal { get; init; }
    public Pos? SurveyGoal { get; init; }
    public string? SurveyGoalTerrain { get; init; }
    public bool? SurveyGoalBodyClear { get; init; }
    public string? SurveyGoalDryRoute { get; init; }
    public int PlanningExpanded { get; init; }
    public int PlanningNodes { get; init; }
    public int YieldPlanningExpanded { get; init; }
    public int YieldPlanningNodes { get; init; }
    public int Expeditions { get; init; }
    public bool Blocked { get; init; }
    public bool HasEmerged { get; init; }
    public double RetrySeconds { get; init; }
    public double PreparationSeconds { get; init; }
    public bool NavigationCurrent { get; init; }
    public bool? CachedEdgeClear { get; init; }
    public required string NeighborEdges { get; init; }
    public required string NextMovement { get; init; }
    public double NextRequestedDistance { get; init; }
    public double NearestWallCenterDistance { get; init; }
    public double NearestWallFootprintDistance { get; init; }
    public double NearestBuildingFootprintDistance { get; init; }
    public required string Perception { get; init; }
    public required string DryRoute { get; init; }
    public int? DryStepsToWallApproach { get; init; }
    public int? DryTargetWallId { get; init; }
    public double GeometricReportLowerBoundSeconds { get; init; }
    public double? DryReportRouteSeconds { get; init; }
}

internal sealed class CaveScoutMission
{
    public int CaveId { get; set; }
    public int? ScoutId { get; set; }
    public bool Discovered { get; set; }
    public bool Reported { get; set; }
    public bool Blocked { get; set; }
    public bool? Emerged { get; set; }
    public double RetrySeconds { get; set; }
    public double PreparationSeconds { get; set; }
    public int Expeditions { get; set; }
    public List<Pos> Trail { get; set; } = [];
    public HashSet<Pos> Visited { get; set; } = [];
    public HashSet<Pos> Surveyed { get; set; } = [];
    public HashSet<Pos> SurveyedSectors { get; set; } = [];
    public List<Pos> ExplorationRoute { get; set; } = [];
    public int ExplorationIndex { get; set; }
    public CaveScoutSearch? ExplorationSearch { get; set; }
    public bool ExplorationExhausted { get; set; }
    public Pos? FrontierGoal { get; set; }
    public Pos? SurveyGoal { get; set; }
    public Pos? SurveySector { get; set; }
    public Pos SurveyHeading { get; set; }
    public double StalledSeconds { get; set; }
    public int? YieldTo { get; set; }
    public List<Pos> YieldRoute { get; set; } = [];
    public int YieldIndex { get; set; }
    public CaveScoutYieldSearch? YieldSearch { get; set; }

    internal CaveScoutMission Copy() => new()
    {
        CaveId = CaveId, ScoutId = ScoutId, Discovered = Discovered, Reported = Reported, Emerged = Emerged,
        Blocked = Blocked, RetrySeconds = RetrySeconds, PreparationSeconds = PreparationSeconds,
        Expeditions = Expeditions, Trail = new(Trail), Visited = new(Visited),
        Surveyed = new(Surveyed), SurveyedSectors = new(SurveyedSectors),
        ExplorationRoute = new(ExplorationRoute), ExplorationIndex = ExplorationIndex,
        ExplorationSearch = ExplorationSearch?.Copy(), ExplorationExhausted = ExplorationExhausted, FrontierGoal = FrontierGoal,
        SurveyGoal = SurveyGoal, SurveySector = SurveySector, SurveyHeading = SurveyHeading,
        StalledSeconds = StalledSeconds, YieldTo = YieldTo, YieldRoute = new(YieldRoute), YieldIndex = YieldIndex,
        YieldSearch = YieldSearch?.Copy(),
    };
}

public sealed partial class SettlementState
{
    public const double ScoutSpeedMultiplier = 1.5;
    public const double ScoutReplacementSeconds = 45;
    public const double CavePreparationSeconds = 15;
    internal readonly List<CaveScoutMission> ScoutMissions = [];
    internal readonly Dictionary<int, int> EnemyCaveOrigins = [];
    public IReadOnlyDictionary<int, int> CaveEnemyOrigins => EnemyCaveOrigins;
    public IReadOnlyList<CaveScoutStatus> CaveScouts => ScoutMissions.Select(mission =>
        new CaveScoutStatus(mission.CaveId, mission.ScoutId, mission.Discovered,
            mission.Discovered && mission.ScoutId.HasValue, mission.Reported,
            mission.RetrySeconds, mission.PreparationSeconds, mission.Expeditions, mission.Emerged == true)).ToArray();
    public bool IsCaveScout(int enemyId) => ScoutMissions.Any(mission => mission.ScoutId == enemyId);

    public void InitializeCaveScouting(CityGame game)
    {
        if (!game.Config.CaveScouting || !game.Config.PersistentEnemyCave) return;
        if (ScoutMissions.Count != 0) return;
        AttachedMap = game.Map;
        Cave = game.Map.Caves.FirstOrDefault();
        foreach (var cave in game.Map.Caves)
            ScoutMissions.Add(new() { CaveId = cave.Id, RetrySeconds = .5 + ScoutMissions.Count, Emerged = false });
        if (ScoutMissions.Count > 0) CaveField(game, SiegeEnemies.Goblin.CollisionRadius(1));
    }

    private SettlementCave? PreparedRaidCave(CityGame game)
    {
        var known = ScoutMissions.Where(mission => mission.Reported && mission.PreparationSeconds <= 1e-8)
            .OrderBy(mission => mission.CaveId).ToArray();
        bool planning = false;
        SettlementCave? blocked = null;
        for (int offset = 0; offset < known.Length; offset++)
        {
            var mission = known[(WaveNumber + offset) % known.Length];
            var cave = game.Map.Caves.Single(cave => cave.Id == mission.CaveId);
            var roster = PlanCaveAssault(game, cave);
            bool routes = CaveAssaultRoutesReady(game, cave, roster, out bool pending);
            planning |= pending;
            if (routes && CaveFirstGroupClear(game, cave, roster))
            {
                CaveExitBlocked = false;
                CaveRetrySeconds = 0;
                return cave;
            }
            blocked ??= cave;
        }
        if (!planning && blocked is not null) WarnCaveBlocked(game, blocked);
        return null;
    }

    private void AdvanceCaveScouting(CityGame game)
    {
        if (!game.Config.CaveScouting) return;
        ScoutExplorationWorkLastStep = 0;
        InitializeCaveScouting(game);
        AdvanceCaveNavigation(game);
        foreach (var id in EnemyCaveOrigins.Keys.Where(id => EnemyList.All(enemy => enemy.Id != id)).ToArray())
            EnemyCaveOrigins.Remove(id);
        foreach (var mission in ScoutMissions)
        {
            mission.PreparationSeconds = Math.Max(0, mission.PreparationSeconds - StepSeconds);
            mission.RetrySeconds = Math.Max(0, mission.RetrySeconds - StepSeconds);
            var cave = game.Map.Caves.Single(cave => cave.Id == mission.CaveId);
            var scout = mission.ScoutId is { } id ? EnemyList.FirstOrDefault(enemy => enemy.Id == id && enemy.Health > 0) : null;
            if (mission.ScoutId.HasValue && scout is null)
            {
                mission.ScoutId = null;
                mission.Discovered = false;
                mission.Emerged = false;
                mission.RetrySeconds = ScoutReplacementSeconds;
                mission.Trail.Clear();
                mission.Visited.Clear();
                ClearScoutExploration(mission);
            }
            if (mission.Reported) continue;
            if (scout is null)
            {
                if (mission.RetrySeconds <= 1e-8) LaunchCaveScout(game, cave, mission);
                continue;
            }
            AdvanceCaveScout(game, cave, mission, scout);
        }
        if (WaveNumber == 0 && game.MeetsSiegeGate(100)) SpawnWave(game);
    }

    private void LaunchCaveScout(CityGame game, SettlementCave cave, CaveScoutMission mission)
    {
        var home = cave.Lane(2);
        double radius = SiegeEnemies.Goblin.CollisionRadius(1);
        if (EnemyList.Count + QueuedEnemyCount >= MaximumEnemySwarm || !CaveCellClear(game, home, radius) ||
            !EnemySpawnClear(game, home.X + .5, home.Y + .5, radius) ||
            EnemyList.Any(enemy => enemy.Health > 0 && Math.Pow(enemy.X - home.X - .5, 2) +
                Math.Pow(enemy.Y - home.Y - .5, 2) < Math.Pow(enemy.CollisionRadius + radius, 2)))
        {
            mission.RetrySeconds = 1;
            return;
        }
        double health = SiegeEnemies.Goblin.MaxHealth(1, 1);
        var scout = new SiegeEnemy
        {
            Id = NextEnemyId++, Kind = SiegeEnemyKind.Goblin, Tier = 1,
            X = home.X + .5, Y = home.Y + .5, PreviousX = home.X + .5, PreviousY = home.Y + .5,
            Health = health, MaxHealth = health, MotionInitialized = true, Route = [home],
        };
        mission.ScoutId = scout.Id;
        mission.Expeditions++;
        mission.Discovered = false;
        mission.Emerged = false;
        mission.Blocked = false;
        mission.Trail = [home];
        mission.Visited = [home];
        ClearScoutExploration(mission);
        EnemyCaveOrigins[scout.Id] = cave.Id;
        EnemyList.Add(scout);
    }

    private void AdvanceCaveScout(CityGame game, SettlementCave cave, CaveScoutMission mission, SiegeEnemy scout,
        double movementBudget = -1)
    {
        if (movementBudget < 0)
            movementBudget = SiegeEnemies.Goblin.MovementSpeed(1) * ScoutSpeedMultiplier * StepSeconds;
        var point = new Vector2((float)scout.X, (float)scout.Y);
        if (ScoutOutsideCave(cave, point)) mission.Emerged = true;
        if (mission.Emerged == true && ScoutOutsideHollow(cave, point) && !mission.Discovered && ScoutSeesSettlement(game, point))
        {
            mission.Discovered = true;
            mission.ExplorationSearch = null;
            mission.ExplorationRoute.Clear();
            mission.ExplorationIndex = 0;
            mission.ExplorationExhausted = false;
            game.Report(new CityEvent(game.Week, EventKind.Raid,
                "A goblin scout has sighted the bailey and is returning to its cave. Stop it before it reports.",
                [game.Map.Index((int)scout.X, (int)scout.Y)], Bad: true));
        }
        var target = scout.Route[scout.RouteIndex];
        double dx = target.X + .5 - scout.X, dy = target.Y + .5 - scout.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance > .00001f)
        {
            var fromCell = scout.Route[0];
            if (!CaveEdgeClear(game, fromCell, target, scout.CollisionRadius))
            {
                WarnScoutRouteBlocked(game, mission, target);
                return;
            }
            if (movementBudget <= 1e-8) return;
            if (mission.Emerged == true && !mission.Blocked && !mission.YieldTo.HasValue &&
                movementBudget == SiegeEnemies.Goblin.MovementSpeed(1) * ScoutSpeedMultiplier * StepSeconds &&
                mission.ExplorationRoute.Count > 0 &&
                (mission.Discovered ? mission.ExplorationRoute[^1] != cave.Lane(2) :
                    mission.ExplorationRoute.Count - mission.ExplorationIndex <= 16))
                ScoutFrontierStep(game, mission, cave, scout, mission.ExplorationRoute[^1],
                    returning: mission.Discovered, lookahead: true);
            double movement = Math.Min(distance, movementBudget);
            double fraction = movement / distance;
            double nextX = scout.X + dx * fraction, nextY = scout.Y + dy * fraction;
            double walked = scout.WalkDistance, beforeX = scout.X, beforeY = scout.Y;
            MoveCrowdMember(game, scout, nextX, nextY);
            double accepted = Math.Sqrt(Math.Pow(scout.X - beforeX, 2) + Math.Pow(scout.Y - beforeY, 2));
            scout.WalkDistance = walked + accepted;
            mission.StalledSeconds = accepted > .000001 ? 0 : Math.Min(1, mission.StalledSeconds + StepSeconds);
            if (accepted > .000001)
            {
                mission.Blocked = false;
                mission.YieldSearch = null;
            }
            if (mission.YieldSearch is not null || mission.StalledSeconds >= 1 - 1e-8)
            {
                mission.StalledSeconds = 0;
                if (!TryYieldCaveScout(game, mission, scout, new((float)nextX, (float)nextY)))
                    WarnScoutRouteBlocked(game, mission, target);
                return;
            }
            if (movementBudget > movement + 1e-8 &&
                Math.Abs(scout.X - target.X - .5) + Math.Abs(scout.Y - target.Y - .5) < .00001)
                AdvanceCaveScout(game, cave, mission, scout, movementBudget - movement);
            return;
        }
        if (mission.Discovered && target == cave.Lane(2))
        {
            if (mission.Emerged != true) throw new InvalidOperationException("A scout must leave its cave before reporting.");
            if (target != cave.Lane(2)) throw new InvalidOperationException("A scout can report only at its own cave.");
            mission.Reported = true;
            mission.PreparationSeconds = CavePreparationSeconds;
            mission.ScoutId = null;
            scout.Health = 0;
            EnemyList.Remove(scout);
            EnemyCaveOrigins.Remove(scout.Id);
            mission.Trail.Clear();
            mission.Visited.Clear();
            ClearScoutYield(mission);
            game.Report(new CityEvent(game.Week, EventKind.Raid,
                $"A scout reached cave {cave.Id} with word of the bailey. Raiders prepare for {CavePreparationSeconds:0} seconds; " +
                "their first assault still requires the permanent 100-soul milestone.",
                [game.Map.Index(cave.Mouth.X, cave.Mouth.Y)], Bad: true));
            return;
        }
        Pos? nextCell = null;
        if (mission.YieldTo is { } yieldingTo)
        {
            if (mission.YieldIndex < mission.YieldRoute.Count)
                nextCell = mission.YieldRoute[mission.YieldIndex++];
            else if (EnemyList.Any(other => other.Id == yieldingTo && other.Health > 0 &&
                Vector2.DistanceSquared(point, new((float)other.X, (float)other.Y)) < 9)) return;
            else ClearScoutYield(mission);
        }
        if (nextCell is null && !mission.Discovered)
        {
            var frontier = ScoutFrontierStep(game, mission, cave, scout, target);
            if (frontier.Pending && mission.ExplorationSearch is null && mission.Emerged == true &&
                ScoutExplorationWorkLastStep < ScoutExplorationNodesPerStep)
                frontier = ScoutFrontierStep(game, mission, cave, scout, target);
            nextCell = frontier.Pending && mission.Emerged == true
                ? ScoutSurveyWhilePlanning(game, mission, target, scout.CollisionRadius)
                : frontier.Next;
            if (frontier.Pending && nextCell is null) return;
            if (nextCell is { } next)
            {
                RecordScoutTrail(mission, next);
            }
        }
        if (nextCell is null && mission.Discovered)
        {
            // Start walking the known trail while planning a shortcut from farther down it.
            if (mission.ExplorationIndex >= mission.ExplorationRoute.Count &&
                mission.ExplorationSearch is null && mission.Trail.Count > 1 &&
                mission.Trail[^1] == target)
            {
                mission.ExplorationRoute.Clear();
                mission.ExplorationIndex = 0;
                var previous = target;
                for (int i = mission.Trail.Count - 2; i >= 0 && mission.ExplorationRoute.Count < 128 &&
                    ScoutExplorationWorkLastStep < ScoutExplorationNodesPerStep; i--)
                {
                    ScoutExplorationWorkLastStep++;
                    var step = mission.Trail[i];
                    if (!CaveEdgeClear(game, previous, step, scout.CollisionRadius)) break;
                    mission.ExplorationRoute.Add(step);
                    previous = step;
                }
            }
            var home = ScoutFrontierStep(game, mission, cave, scout, target, returning: true);
            if (home.Pending) return;
            nextCell = home.Next;
            if (nextCell is null)
            {
                WarnScoutRouteBlocked(game, mission, cave.Lane(2));
                return;
            }
            RecordScoutTrail(mission, nextCell.Value);
        }
        if (nextCell is null && !mission.Discovered && mission.Trail.Count > 1)
        {
            nextCell = mission.Trail[^2];
            if (!CaveEdgeClear(game, target, nextCell.Value, scout.CollisionRadius))
            {
                WarnScoutRouteBlocked(game, mission, nextCell.Value);
                return;
            }
            mission.Trail.RemoveAt(mission.Trail.Count - 1);
        }
        if (nextCell is { } cell)
        {
            if (mission.YieldTo.HasValue) RecordScoutTrail(mission, cell);
            mission.Blocked = false;
            scout.Route = [target, cell];
            scout.RouteIndex = 1;
            AdvanceCaveScout(game, cave, mission, scout, movementBudget);
        }
        else
        {
            mission.RetrySeconds = ScoutReplacementSeconds;
            mission.ScoutId = null;
            mission.Trail.Clear();
            mission.Visited.Clear();
            ClearScoutExploration(mission);
            scout.Health = 0;
            EnemyList.Remove(scout);
            EnemyCaveOrigins.Remove(scout.Id);
        }
    }

    private void WarnScoutRouteBlocked(CityGame game, CaveScoutMission mission, Pos cell)
    {
        if (mission.Blocked) return;
        mission.Blocked = true;
        game.Report(new CityEvent(game.Week, EventKind.Raid,
            "A cave scout's dry route is obstructed. It is waiting on the ground, not reporting from afar.",
            [game.Map.Index(cell.X, cell.Y)]));
    }

    public CaveScoutTrace InspectCaveScout(CityGame game, int caveId)
    {
        var mission = ScoutMissions.Single(mission => mission.CaveId == caveId);
        var cave = game.Map.Caves.Single(cave => cave.Id == caveId);
        var home = cave.Lane(2);
        var homePoint = new Vector2(home.X + .5f, home.Y + .5f);
        var scout = mission.ScoutId is { } id ? EnemyList.FirstOrDefault(enemy => enemy.Id == id && enemy.Health > 0) : null;
        Vector2? position = scout is null ? null : new((float)scout.X, (float)scout.Y);
        var point = position ?? homePoint;
        var walls = WallList.Where(wall => wall.Health > 0 && !wall.IsGateWing).ToArray();
        double WallDistance(Vector2 from) => walls.Select(wall =>
            Vector2.Distance(from, WallFootprintPoint(wall, from))).DefaultIfEmpty(float.PositiveInfinity).Min();
        double BuildingDistance(Vector2 from) => game.Map.BuildingFootprints.Values.Select(area =>
            Vector2.Distance(from, Vector2.Clamp(from, new(area.X, area.Y), new(area.Right + 1, area.Bottom + 1))))
            .DefaultIfEmpty(float.PositiveInfinity).Min();
        double homeDistance = Math.Min(WallDistance(homePoint), BuildingDistance(homePoint));
        double speed = SiegeEnemies.Goblin.MovementSpeed(1) * ScoutSpeedMultiplier;
        var route = InspectCaveRoute(home, SiegeEnemies.Goblin.CollisionRadius(1));
        int order = game.Map.Caves.TakeWhile(site => site.Id != caveId).Count();
        double launchSeconds = .5 + order;
        bool? edge = null;
        Pos? goal = null;
        string neighbors = "no-live-scout", movement = "no-live-scout";
        double requested = 0;
        if (scout is not null)
        {
            var routeGoal = scout.Route[scout.RouteIndex];
            goal = routeGoal;
            if (_caveEdges.TryGetValue((scout.Route[0], routeGoal, scout.CollisionRadius), out bool cached)) edge = cached;
            neighbors = string.Join(";", Neighbors(routeGoal).Select(next =>
                $"{next.X},{next.Y}:visited={mission.Visited.Contains(next)}:edge=" +
                (_caveEdges.TryGetValue((routeGoal, next, scout.CollisionRadius), out bool clear) ? clear.ToString() : "unknown")));
            var destination = new Vector2(routeGoal.X + .5f, routeGoal.Y + .5f);
            float distance = Vector2.Distance(point, destination);
            movement = "at-waypoint";
            if (distance > .00001f)
            {
                requested = Math.Min(distance, speed * StepSeconds);
                var next = point + (destination - point) / distance * (float)requested;
                bool crowd = CrowdStepIsFree(scout, next.X, next.Y);
                bool ground = CrowdGroundStepClear(game, scout, next.X, next.Y, retreating: false);
                movement = !ground && !crowd ? "ground+crowd" : !ground ? "ground" : !crowd ? "crowd" : "clear";
                if (!crowd)
                    movement += ":nearby-actors=" + string.Join(",", EnemyList.Where(other =>
                        other != scout && other.Health > 0 && Vector2.Distance(next, new((float)other.X, (float)other.Y)) < 3)
                        .Select(other => $"{other.Id}@{other.X:F3},{other.Y:F3}"));
                if (edge != true)
                    movement = (edge == false ? "cached-edge-rejected:" : "edge-unknown:") + movement;
            }
        }
        string sight = "not-running";
        if (scout is not null)
            if (mission.Emerged != true || !ScoutOutsideHollow(cave, point)) sight = "not-emerged-or-inside-hollow";
            else ScoutSeesSettlement(game, point, out sight);
        float emergence = CaveFront(cave) + (float)SiegeEnemies.Goblin.CollisionRadius(1) -
            Vector2.Dot(homePoint - new Vector2(cave.Mouth.X + .5f, cave.Mouth.Y + .5f), cave.Forward);
        return new()
        {
            CaveId = caveId, ScoutId = mission.ScoutId,
            Phase = mission.Reported ? "reported" : scout is null ? "awaiting-scout" : mission.YieldSearch is not null ? "yield-planning" :
                mission.YieldTo.HasValue ? "yielding" : mission.Discovered ? "returning" :
                mission.Emerged != true ? "emerging" : mission.ExplorationSearch is not null ? "planning" :
                mission.ExplorationExhausted ? "returning-unreported" : "exploring",
            Position = position, Goal = goal, RouteIndex = scout?.RouteIndex ?? 0,
            Visited = mission.Visited.Count, Trail = mission.Trail.Count, Expeditions = mission.Expeditions,
            Surveyed = mission.Surveyed.Count, FrontierGoal = mission.FrontierGoal,
            SurveyGoal = mission.SurveyGoal,
            SurveyGoalTerrain = mission.SurveyGoal is { } survey ? game.Map.TerrainAt(survey.X, survey.Y).Name : null,
            SurveyGoalBodyClear = mission.SurveyGoal is { } surveyCell ? CaveCellClear(game, surveyCell, SiegeEnemies.Goblin.CollisionRadius(1)) : null,
            SurveyGoalDryRoute = mission.SurveyGoal is { } routeGoalCell ? InspectCaveRoute(routeGoalCell, SiegeEnemies.Goblin.CollisionRadius(1)).State : null,
            PlanningExpanded = mission.ExplorationSearch?.Expanded ?? 0, PlanningNodes = mission.ExplorationSearch?.Nodes.Count ?? 0,
            YieldPlanningExpanded = mission.YieldSearch?.Expanded ?? 0, YieldPlanningNodes = mission.YieldSearch?.Nodes.Count ?? 0,
            Blocked = mission.Blocked, RetrySeconds = mission.RetrySeconds, PreparationSeconds = mission.PreparationSeconds,
            HasEmerged = mission.Emerged == true,
            NavigationCurrent = CaveNavigationCurrent, CachedEdgeClear = edge, NeighborEdges = neighbors,
            NextMovement = movement, NextRequestedDistance = requested,
            NearestWallCenterDistance = walls.Select(wall => Vector2.Distance(point, wall.Center)).DefaultIfEmpty(float.PositiveInfinity).Min(),
            NearestWallFootprintDistance = WallDistance(point), NearestBuildingFootprintDistance = BuildingDistance(point),
            Perception = sight,
            DryRoute = route.State, DryStepsToWallApproach = route.Steps, DryTargetWallId = route.WallId,
            GeometricReportLowerBoundSeconds = launchSeconds +
                2 * Math.Max(Math.Max(0, emergence), Math.Max(0, homeDistance - ScoutStructureSight)) / speed,
            DryReportRouteSeconds = ScoutDryReportBound(game, cave, launchSeconds),
        };
    }

    private static Vector2 WallFootprintPoint(WallComponent wall, Vector2 point)
    {
        var normal = new Vector2(-wall.Tangent.Y, wall.Tangent.X);
        var delta = point - wall.Center;
        return wall.Center + wall.Tangent * Math.Clamp(Vector2.Dot(delta, wall.Tangent),
            -WallDamageLayout.Width(wall) / 2, WallDamageLayout.Width(wall) / 2) +
            normal * Math.Clamp(Vector2.Dot(delta, normal), -WallDamageLayout.Depth(wall) / 2, WallDamageLayout.Depth(wall) / 2);
    }

    internal void RestoreCaveScouting(CityGame game, IEnumerable<CaveScoutMission> missions,
        IReadOnlyDictionary<int, int> origins, IEnumerable<CaveNavigationField> navigation, long expanded)
    {
        var caves = game.Map.Caves.ToDictionary(cave => cave.Id);
        var caveIds = new HashSet<int>();
        var scoutIds = new HashSet<int>();
        foreach (var mission in missions)
        {
            if (mission is null || !caves.TryGetValue(mission.CaveId, out var cave) || !caveIds.Add(mission.CaveId) ||
                !double.IsFinite(mission.RetrySeconds) || mission.RetrySeconds is < 0 or > ScoutReplacementSeconds ||
                !double.IsFinite(mission.PreparationSeconds) || mission.PreparationSeconds is < 0 or > CavePreparationSeconds ||
                mission.Expeditions < 0 || mission.Trail is null || mission.Visited is null ||
                mission.Trail.Count > game.Map.Width * game.Map.Height ||
                mission.Visited.Count > game.Map.Width * game.Map.Height ||
                mission.Visited.Any(cell => !game.Map.InBounds(cell)) ||
                mission.Reported && (!mission.Discovered || mission.ScoutId.HasValue ||
                    mission.Trail.Count != 0 || mission.Visited.Count != 0) ||
                !mission.Reported && mission.PreparationSeconds != 0 ||
                mission.ScoutId is { } id && (id <= 0 || id >= NextEnemyId || !scoutIds.Add(id) ||
                    mission.Trail.Count == 0 || mission.Trail[0] != cave.Lane(2)) ||
                mission.ScoutId is null && (mission.Trail.Count != 0 || mission.Visited.Count != 0))
                throw new InvalidDataException("Invalid cave scout mission.");
            for (int i = 0; i < mission.Trail.Count; i++)
                if (!game.Map.InBounds(mission.Trail[i]) || !mission.Visited.Contains(mission.Trail[i]) ||
                    i > 0 && Math.Abs(mission.Trail[i].X - mission.Trail[i - 1].X) +
                        Math.Abs(mission.Trail[i].Y - mission.Trail[i - 1].Y) != 1)
                    throw new InvalidDataException("Invalid physical scout return trail.");
            mission.Emerged ??= mission.Reported || mission.Discovered ||
                EnemyList.Any(enemy => enemy.Id == mission.ScoutId &&
                    ScoutOutsideCave(cave, new((float)enemy.X, (float)enemy.Y)));
            if ((mission.Discovered || mission.Reported) && mission.Emerged != true)
                throw new InvalidDataException("A scout cannot discover or report before leaving its cave.");
            RestoreScoutExploration(game, mission);
            RestoreScoutYieldSearch(game, mission);
            ScoutMissions.Add(mission.Copy());
        }
        if (ScoutMissions.Count != 0 && ScoutMissions.Count != caves.Count || expanded < 0)
            throw new InvalidDataException("Incomplete cave scouting state.");
        foreach (var (enemyId, caveId) in origins)
        {
            if (!caves.ContainsKey(caveId) || EnemyList.All(enemy => enemy.Id != enemyId) ||
                ScoutMissions.Any(mission => mission.ScoutId == enemyId && mission.CaveId != caveId))
                throw new InvalidDataException("Invalid cave enemy origin.");
            EnemyCaveOrigins.Add(enemyId, caveId);
        }
        foreach (var mission in ScoutMissions.Where(mission => mission.ScoutId.HasValue))
            if (EnemyList.Any(enemy => enemy.Id == mission.ScoutId) &&
                (!EnemyCaveOrigins.TryGetValue(mission.ScoutId!.Value, out int origin) || origin != mission.CaveId))
                throw new InvalidDataException("A scout must retain its home cave.");
        CaveNavigationExpanded = expanded;
        RestoreCaveNavigation(game, navigation);
    }
}
