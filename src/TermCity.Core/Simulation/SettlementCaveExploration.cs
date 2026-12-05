using System.Collections.Immutable;
using System.Numerics;
using TermCity.Core.Util;

namespace TermCity.Core.Simulation;

internal sealed record CaveScoutSearchNode(Pos Cell, int Previous, int Depth);
internal readonly record struct CaveScoutOpen(int Score, int Cost, int Node) : IComparable<CaveScoutOpen>
{
    public int CompareTo(CaveScoutOpen other)
    {
        int score = Score.CompareTo(other.Score);
        if (score != 0) return score;
        int cost = other.Cost.CompareTo(Cost);
        return cost != 0 ? cost : Node.CompareTo(other.Node);
    }
}

internal sealed class CaveScoutSearch
{
    public ImmutableList<CaveScoutSearchNode> Nodes { get; set; } = [];
    public ImmutableSortedSet<CaveScoutOpen> Open { get; set; } = [];
    public int Version { get; set; }
    public int Expanded { get; set; }
    public Pos Goal { get; set; }
    public Pos RequestedGoal { get; set; }
    public bool GoalResolved { get; set; }
    public int GoalProbe { get; set; }
    public bool Exact { get; set; }
    public int Closest { get; set; }
    public double ClosestDistance { get; set; }
    internal ImmutableDictionary<Pos, int> At = ImmutableDictionary<Pos, int>.Empty;

    internal CaveScoutSearch Copy() => new()
    {
        Nodes = Nodes, Open = Open, Version = Version, Expanded = Expanded, Goal = Goal,
        RequestedGoal = RequestedGoal, GoalResolved = GoalResolved, GoalProbe = GoalProbe, Exact = Exact,
        Closest = Closest, ClosestDistance = ClosestDistance, At = At,
    };

    internal void Add(Pos cell, int previous, int depth)
    {
        Open = Open.Add(new(Priority(cell, depth), depth, Nodes.Count));
        At = At.SetItem(cell, Nodes.Count);
        Nodes = Nodes.Add(new(cell, previous, depth));
    }

    internal int Priority(Pos cell, int depth)
    {
        int remaining = Math.Max(0, Math.Abs(cell.X - Goal.X) + Math.Abs(cell.Y - Goal.Y) - (Exact ? 0 : 20));
        return depth + remaining * (Version >= 3 && !Exact ? 3 : 1);
    }
}

public sealed partial class SettlementState
{
    public const int ScoutExplorationNodesPerStep = 256;
    public int ScoutExplorationWorkLastStep { get; private set; }
    private const int ScoutSurveyCellSize = 7;
    private const int ScoutSurveyRegionSize = 56;
    private const int ScoutGoalProbeRadius = ScoutSurveyRegionSize / 2 + 14;
    private const int ScoutGoalProbeLimit = (ScoutGoalProbeRadius * 2 + 1) * (ScoutGoalProbeRadius * 2 + 1);

    private static Pos ScoutGoalProbe(Pos center, int index)
    {
        if (index == 0) return center;
        int radius = (int)Math.Ceiling((Math.Sqrt(index + 1) - 1) / 2);
        int side = radius * 2, offset = index - (side - 1) * (side - 1);
        int along = offset % side;
        return (offset / side) switch
        {
            0 => center.Offset(-radius + along, -radius),
            1 => center.Offset(radius, -radius + along),
            2 => center.Offset(radius - along, radius),
            _ => center.Offset(-radius, radius - along),
        };
    }

    private static Pos? ScoutSurveyFrontier(CityGame game, CaveScoutMission mission, Pos current, Pos heading)
    {
        int width = (game.Map.Width + ScoutSurveyRegionSize - 1) / ScoutSurveyRegionSize;
        int height = (game.Map.Height + ScoutSurveyRegionSize - 1) / ScoutSurveyRegionSize;
        var region = new Pos(current.X / ScoutSurveyRegionSize, current.Y / ScoutSurveyRegionSize);
        bool Inside(Pos cell) => cell.X >= 0 && cell.Y >= 0 && cell.X < width && cell.Y < height;
        if (mission.SurveyedSectors.Count == 0) mission.SurveyedSectors.Add(region);
        if (mission.SurveyGoal is { } goal &&
            Vector2.DistanceSquared(new(current.X, current.Y), new(goal.X, goal.Y)) > 14 * 14) return goal;
        if (mission.SurveyGoal is { } reached)
            mission.SurveyedSectors.Add(mission.SurveySector ?? new(reached.X / ScoutSurveyRegionSize, reached.Y / ScoutSurveyRegionSize));
        var frontier = mission.SurveyedSectors.SelectMany(Neighbors).Where(cell =>
            Inside(cell) && !mission.SurveyedSectors.Contains(cell)).Distinct();
        int UnseenSpan(Pos cell)
        {
            var direction = new Pos(Math.Sign(cell.X - region.X), Math.Sign(cell.Y - region.Y));
            if (direction == new Pos(0, 0)) return 0;
            int span = 0;
            for (var next = cell; Inside(next) && !mission.SurveyedSectors.Contains(next); next = next.Offset(direction.X, direction.Y))
                span++;
            return span;
        }
        var nextRegion = frontier.OrderByDescending(cell =>
                Math.Sign(cell.X - region.X) * mission.SurveyHeading.X + Math.Sign(cell.Y - region.Y) * mission.SurveyHeading.Y)
            .ThenBy(cell => Math.Abs(cell.X - region.X) + Math.Abs(cell.Y - region.Y))
            .ThenByDescending(UnseenSpan)
            .ThenByDescending(cell => (cell.X - region.X) * heading.X + (cell.Y - region.Y) * heading.Y)
            .ThenBy(cell => cell.Y).ThenBy(cell => cell.X).Select(cell => (Pos?)cell).FirstOrDefault();
        if (nextRegion is not { } next) return null;
        mission.SurveySector = next;
        int dx = next.X - region.X, dy = next.Y - region.Y;
        mission.SurveyHeading = Math.Abs(dx) >= Math.Abs(dy) ? new(Math.Sign(dx), 0) : new(0, Math.Sign(dy));
        return new Pos(Math.Min(game.Map.Width - 2, next.X * ScoutSurveyRegionSize + ScoutSurveyRegionSize / 2),
            Math.Min(game.Map.Height - 2, next.Y * ScoutSurveyRegionSize + ScoutSurveyRegionSize / 2));
    }

    internal List<CaveScoutMission> CaptureScoutMissions()
    {
        var copies = ScoutMissions.Select(mission => mission.Copy()).ToList();
        if (!CaveNavigationCurrent)
            foreach (var mission in copies)
            {
                mission.ExplorationSearch = null;
                mission.ExplorationRoute.Clear();
                mission.ExplorationIndex = 0;
                mission.ExplorationExhausted = false;
                mission.YieldSearch = null;
            }
        return copies;
    }

    private static void ClearScoutExploration(CaveScoutMission mission)
    {
        mission.Surveyed.Clear();
        mission.SurveyedSectors.Clear();
        mission.ExplorationRoute.Clear();
        mission.ExplorationIndex = 0;
        mission.ExplorationSearch = null;
        mission.ExplorationExhausted = false;
        mission.FrontierGoal = null;
        mission.SurveyGoal = null;
        mission.SurveySector = null;
        mission.SurveyHeading = new(0, 0);
        ClearScoutYield(mission);
    }

    private static void SurveyScoutGround(CityGame game, CaveScoutMission mission, Pos cell)
    {
        int cx = cell.X / ScoutSurveyCellSize, cy = cell.Y / ScoutSurveyCellSize;
        for (int y = cy - 2; y <= cy + 2; y++)
            for (int x = cx - 2; x <= cx + 2; x++)
            {
                var sample = new Vector2((x + .5f) * ScoutSurveyCellSize, (y + .5f) * ScoutSurveyCellSize);
                if (game.Map.InBounds((int)sample.X, (int)sample.Y) &&
                    Vector2.DistanceSquared(sample, new(cell.X + .5f, cell.Y + .5f)) <= 14 * 14)
                    mission.Surveyed.Add(new(x, y));
            }
    }

    private Pos? ScoutSurveyWhilePlanning(CityGame game, CaveScoutMission mission, Pos anchor, double radius)
    {
        // Return to the search root so the pending route can be appended without restarting it.
        if (mission.ExplorationSearch is not { Exact: false } search || search.Nodes[0].Cell != anchor)
            return null;
        var route = mission.ExplorationRoute;
        route.Clear();
        var current = anchor;
        while (route.Count < 6 && ScoutExplorationWorkLastStep < ScoutExplorationNodesPerStep)
        {
            ScoutExplorationWorkLastStep++;
            int bearing = (search.Expanded + search.GoalProbe) % 4;
            var next = Neighbors(current)
                .Select((cell, index) => (cell, rank: (index + 4 - bearing) % 4))
                .Where(candidate => candidate.cell != anchor && !route.Contains(candidate.cell) &&
                    CaveEdgeClear(game, current, candidate.cell, radius))
                .OrderBy(candidate => mission.Visited.Contains(candidate.cell))
                .ThenBy(candidate => candidate.rank)
                .Select(candidate => candidate.cell)
                .Select(cell => (Pos?)cell).FirstOrDefault();
            if (next is not { } step) break;
            route.Add(step);
            current = step;
        }
        mission.ExplorationIndex = 0;
        if (route.Count == 0) return null;
        for (int i = route.Count - 2; i >= 0; i--) route.Add(route[i]);
        route.Add(anchor);
        mission.ExplorationIndex = 1;
        return route[0];
    }

    private (bool Pending, Pos? Next) ScoutFrontierStep(CityGame game, CaveScoutMission mission,
        SettlementCave cave, SiegeEnemy scout, Pos current, bool returning = false, bool lookahead = false)
    {
        if (!lookahead) SurveyScoutGround(game, mission, current);
        if (mission.Emerged != true)
        {
            var exit = ScoutCaveExit(cave);
            var next = current.X != exit.X ? current.Offset(Math.Sign(exit.X - current.X), 0) :
                current.Offset(0, Math.Sign(exit.Y - current.Y));
            if (!CaveEdgeClear(game, current, next, scout.CollisionRadius))
            {
                WarnScoutRouteBlocked(game, mission, next);
                return (true, null);
            }
            return (false, next);
        }
        if (!lookahead && mission.ExplorationIndex < mission.ExplorationRoute.Count)
            return (false, mission.ExplorationRoute[mission.ExplorationIndex++]);
        if (mission.ExplorationExhausted) return (false, null);
        if (mission.ExplorationSearch is null)
        {
            var heading = lookahead && mission.ExplorationRoute.Count > 1
                ? new Pos(current.X - mission.ExplorationRoute[^2].X, current.Y - mission.ExplorationRoute[^2].Y)
                : mission.Trail.Count > 1
                ? new Pos(current.X - mission.Trail[^2].X, current.Y - mission.Trail[^2].Y)
                : new Pos((int)cave.Forward.X, (int)cave.Forward.Y);
            Pos? requested = returning ? cave.Lane(2) : ScoutSurveyFrontier(game, mission, current, heading);
            if (!returning) mission.SurveyGoal = requested;
            if (requested is not { } goal)
            {
                mission.ExplorationExhausted = true;
                return (false, null);
            }
            mission.ExplorationSearch = new()
            {
                Version = 3, Goal = goal, RequestedGoal = goal, Exact = returning,
                ClosestDistance = Vector2.DistanceSquared(new(current.X, current.Y), new(goal.X, goal.Y)),
            };
            mission.ExplorationSearch.Add(current, -1, 0);
        }
        var search = mission.ExplorationSearch;
        int budget = Math.Min(Math.Max(1, ScoutExplorationNodesPerStep / Math.Max(1, ScoutMissions.Count)),
            Math.Max(0, ScoutExplorationNodesPerStep - ScoutExplorationWorkLastStep));
        if (!lookahead && !returning) budget = Math.Max(0, budget - 6);
        if (search.Exact && (!CaveCellClear(game, search.Goal, scout.CollisionRadius) ||
            CaveGroundKnownDisconnected(current, search.Goal, scout.CollisionRadius)))
        {
            mission.ExplorationSearch = null;
            mission.ExplorationExhausted = true;
            return (false, null);
        }
        if (search.GoalResolved && CaveGroundKnownDisconnected(current, search.Goal, scout.CollisionRadius))
        {
            search.GoalResolved = false;
            search.GoalProbe = 0;
        }
        while (!search.GoalResolved && search.GoalProbe < ScoutGoalProbeLimit && budget > 0)
        {
            budget--;
            ScoutExplorationWorkLastStep++;
            var candidate = ScoutGoalProbe(search.RequestedGoal, search.GoalProbe++);
            if (!game.Map.InBounds(candidate) || !CaveCellClear(game, candidate, scout.CollisionRadius) ||
                CaveGroundKnownDisconnected(current, candidate, scout.CollisionRadius)) continue;
            search.Goal = candidate;
            search.GoalResolved = true;
            search.Nodes = [];
            search.Open = [];
            search.At = ImmutableDictionary<Pos, int>.Empty;
            search.Expanded = 0;
            search.Closest = 0;
            search.ClosestDistance = Vector2.DistanceSquared(new(current.X, current.Y), new(candidate.X, candidate.Y));
            search.Add(current, -1, 0);
        }
        if (!search.GoalResolved)
        {
            if (search.GoalProbe < ScoutGoalProbeLimit) return (true, null);
            if (mission.SurveySector is { } blocked) mission.SurveyedSectors.Add(blocked);
            mission.SurveyGoal = null;
            mission.ExplorationSearch = null;
            return (true, null);
        }
        int found = -1;
        while (budget-- > 0 && search.Open.Count > 0)
        {
            var entry = search.Open.Min;
            search.Open = search.Open.Remove(entry);
            int index = entry.Node;
            var node = search.Nodes[index];
            search.Expanded++;
            ScoutExplorationWorkLastStep++;
            if (search.At[node.Cell] != index) continue;
            double distance = Vector2.DistanceSquared(new(node.Cell.X, node.Cell.Y), new(search.Goal.X, search.Goal.Y));
            if (distance < search.ClosestDistance)
            {
                search.Closest = index;
                search.ClosestDistance = distance;
            }
            if (search.Exact ? node.Cell == search.Goal : distance <= 14 * 14) { found = index; break; }
            foreach (var next in Neighbors(node.Cell))
                if ((!search.At.TryGetValue(next, out int known) || search.Nodes[known].Depth > node.Depth + 1) &&
                    CaveEdgeClear(game, node.Cell, next, scout.CollisionRadius))
                    search.Add(next, index, node.Depth + 1);
        }
        if (found < 0 && search.Open.Count > 0) return (true, null);
        if (found < 0 && search.Exact)
        {
            mission.ExplorationSearch = null;
            mission.ExplorationExhausted = true;
            return (false, null);
        }
        if (found < 0) found = search.Closest;
        if (lookahead) mission.ExplorationRoute.RemoveRange(0, mission.ExplorationIndex);
        else mission.ExplorationRoute.Clear();
        mission.ExplorationIndex = 0;
        if (found > 0)
        {
            int index = found;
            var extension = new List<Pos>();
            mission.FrontierGoal = search.Nodes[index].Cell;
            if (!returning) mission.SurveyGoal = search.Nodes[index].Cell;
            while (search.Nodes[index].Previous >= 0)
            {
                extension.Add(search.Nodes[index].Cell);
                index = search.Nodes[index].Previous;
            }
            extension.Reverse();
            mission.ExplorationRoute.AddRange(extension);
        }
        else
        {
            if (mission.SurveySector is { } rejected) mission.SurveyedSectors.Add(rejected);
            mission.SurveyGoal = null;
        }
        mission.ExplorationSearch = null;
        if (lookahead) return (false, null);
        return mission.ExplorationRoute.Count > 0
            ? (false, mission.ExplorationRoute[mission.ExplorationIndex++]) : (true, null);
    }

    private static void RestoreScoutExploration(CityGame game, CaveScoutMission mission)
    {
        bool Adjacent(Pos a, Pos b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) == 1;
        if (mission.Surveyed is null || mission.Surveyed.Count > game.Map.Width * game.Map.Height ||
            mission.Surveyed.Any(cell => cell.X < 0 || cell.Y < 0 ||
                cell.X > (game.Map.Width - 1) / ScoutSurveyCellSize || cell.Y > (game.Map.Height - 1) / ScoutSurveyCellSize) ||
            mission.SurveyedSectors is null || mission.SurveyedSectors.Any(cell => cell.X < 0 || cell.Y < 0 ||
                cell.X > (game.Map.Width - 1) / ScoutSurveyRegionSize || cell.Y > (game.Map.Height - 1) / ScoutSurveyRegionSize) ||
            mission.ExplorationRoute is null || mission.ExplorationRoute.Count > MaximumCaveRouteLength ||
            mission.ExplorationIndex < 0 || mission.ExplorationIndex > mission.ExplorationRoute.Count ||
            mission.FrontierGoal is { } goal && !game.Map.InBounds(goal) ||
            mission.SurveyGoal is { } surveyGoal && !game.Map.InBounds(surveyGoal))
            throw new InvalidDataException("Invalid scout exploration coverage or route.");
        if (Math.Abs(mission.SurveyHeading.X) + Math.Abs(mission.SurveyHeading.Y) > 1)
            throw new InvalidDataException("Invalid scout survey heading.");
        if (!double.IsFinite(mission.StalledSeconds) || mission.StalledSeconds is < 0 or > 1 ||
            mission.YieldRoute is null || mission.YieldRoute.Count > MaximumCaveRouteLength ||
            mission.YieldIndex < 0 || mission.YieldIndex > mission.YieldRoute.Count ||
            mission.YieldTo is { } other && (other <= 0 || mission.ScoutId is not { } own || other >= own) ||
            mission.YieldTo is null && (mission.YieldRoute.Count != 0 || mission.YieldIndex != 0))
            throw new InvalidDataException("Invalid scout yielding task.");
        for (int i = 0; i < mission.YieldRoute.Count; i++)
            if (!game.Map.InBounds(mission.YieldRoute[i]) || i > 0 && !Adjacent(mission.YieldRoute[i - 1], mission.YieldRoute[i]))
                throw new InvalidDataException("Invalid physical scout yielding route.");
        for (int i = 0; i < mission.ExplorationRoute.Count; i++)
            if (!game.Map.InBounds(mission.ExplorationRoute[i]) ||
                i > 0 && !Adjacent(mission.ExplorationRoute[i - 1], mission.ExplorationRoute[i]))
                throw new InvalidDataException("Invalid physical scout exploration route.");
        if (mission.ExplorationSearch is not { } search) return;
        if (search.Version < 2) { mission.ExplorationSearch = null; return; }
        if (search.Version is not (2 or 3) || search.Nodes is null || search.Nodes.Count is < 1 or > MaximumCaveRouteLength * 4 ||
            search.Nodes.Any(node => node is null) || !game.Map.InBounds(search.RequestedGoal) ||
            search.GoalProbe < 0 || search.GoalProbe > ScoutGoalProbeLimit ||
            search.Expanded < 0 || search.Expanded > search.Nodes.Count ||
            search.Closest < 0 || search.Closest >= search.Nodes.Count || !double.IsFinite(search.ClosestDistance) ||
            search.ClosestDistance < 0 || !game.Map.InBounds(search.Goal) || search.Open is null ||
            search.Open.Any(entry => entry.Node < 0 || entry.Node >= search.Nodes.Count ||
                entry.Cost != search.Nodes[entry.Node].Depth ||
                entry.Score != search.Priority(search.Nodes[entry.Node].Cell, entry.Cost)))
            throw new InvalidDataException("Invalid pending scout frontier search.");
        search.At = ImmutableDictionary<Pos, int>.Empty;
        for (int i = 0; i < search.Nodes.Count; i++)
        {
            var node = search.Nodes[i];
            if (node is null || !game.Map.InBounds(node.Cell) ||
                search.At.TryGetValue(node.Cell, out int previous) && search.Nodes[previous].Depth <= node.Depth ||
                (i == 0 ? node.Previous != -1 || node.Depth != 0 : node.Previous < 0 || node.Previous >= i ||
                    node.Depth != search.Nodes[node.Previous].Depth + 1 || !Adjacent(node.Cell, search.Nodes[node.Previous].Cell)))
                throw new InvalidDataException("Invalid pending scout frontier link.");
            search.At = search.At.SetItem(node.Cell, i);
        }
    }
}
