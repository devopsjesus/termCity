using System.Collections.Immutable;
using System.Numerics;
using TermCity.Core.Util;

namespace TermCity.Core.Simulation;

internal sealed class CaveScoutYieldSearch
{
    public int OtherId { get; set; }
    public float OtherX { get; set; }
    public float OtherY { get; set; }
    public float DirectionX { get; set; }
    public float DirectionY { get; set; }
    public ImmutableList<CaveScoutSearchNode> Nodes { get; set; } = [];
    public int Expanded { get; set; }
    internal ImmutableHashSet<Pos> At = ImmutableHashSet<Pos>.Empty;

    internal CaveScoutYieldSearch Copy() => new()
    {
        OtherId = OtherId, OtherX = OtherX, OtherY = OtherY, DirectionX = DirectionX, DirectionY = DirectionY,
        Nodes = Nodes, Expanded = Expanded, At = At,
    };

    internal void Add(Pos cell, int previous, int depth)
    {
        At = At.Add(cell);
        Nodes = Nodes.Add(new(cell, previous, depth));
    }
}

public sealed partial class SettlementState
{
    private static void ClearScoutYield(CaveScoutMission mission)
    {
        mission.StalledSeconds = 0;
        mission.YieldTo = null;
        mission.YieldRoute.Clear();
        mission.YieldIndex = 0;
        mission.YieldSearch = null;
    }

    private bool ScoutYieldSegmentClear(CityGame game, SiegeEnemy scout, Vector2 from, Vector2 to)
    {
        int samples = Math.Max(1, (int)Math.Ceiling(Vector2.Distance(from, to) * 8));
        for (int step = 0; step <= samples; step++)
        {
            var point = Vector2.Lerp(from, to, step / (float)samples);
            if (!EnemyGroundClear(game, point.X, point.Y, scout.CollisionRadius)) return false;
        }
        bool fromActor = from.X == (float)scout.X && from.Y == (float)scout.Y;
        double fromX = fromActor ? scout.X : from.X, fromY = fromActor ? scout.Y : from.Y;
        double dx = to.X - fromX, dy = to.Y - fromY;
        double length = dx * dx + dy * dy;
        foreach (var other in EnemyList.Where(other => other.Id != scout.Id && other.Health > 0 && other.Elevation < .3f))
        {
            double t = length > 0 ? Math.Clamp(((other.X - fromX) * dx + (other.Y - fromY) * dy) / length, 0, 1) : 0;
            double distance = Math.Pow(other.X - fromX - dx * t, 2) + Math.Pow(other.Y - fromY - dy * t, 2);
            if (distance + 1e-10 < Math.Pow(scout.CollisionRadius + other.CollisionRadius + .000001, 2)) return false;
        }
        return true;
    }

    private bool TryYieldCaveScout(CityGame game, CaveScoutMission mission, SiegeEnemy scout, Vector2 desired)
    {
        var point = new Vector2((float)scout.X, (float)scout.Y);
        var other = mission.YieldSearch is { } pending
            ? EnemyList.FirstOrDefault(other => other.Id == pending.OtherId && other.Health > 0)
            : EnemyList.Where(other => other.Id < scout.Id && other.Health > 0 && other.Elevation < .3f &&
            Vector2.DistanceSquared(new((float)other.X, (float)other.Y), desired) <
                Math.Pow(scout.CollisionRadius + other.CollisionRadius + .05, 2)).OrderBy(other => other.Id).FirstOrDefault();
        if (other is null) { mission.YieldSearch = null; return false; }
        var otherPoint = new Vector2((float)other.X, (float)other.Y);
        var otherGoal = other.Route[other.RouteIndex];
        var direction = new Vector2(otherGoal.X + .5f, otherGoal.Y + .5f) - otherPoint;
        if (direction.LengthSquared() < .000001f) direction = point - otherPoint;
        if (direction.LengthSquared() < .000001f) return false;
        direction = Vector2.Normalize(direction);
        if (mission.YieldSearch is { } previous &&
            (Vector2.DistanceSquared(otherPoint, new(previous.OtherX, previous.OtherY)) > .01f ||
             Vector2.Dot(direction, new(previous.DirectionX, previous.DirectionY)) < .99f))
            mission.YieldSearch = null;
        var cell = new Pos((int)scout.X, (int)scout.Y);
        if (mission.YieldSearch is null)
        {
            mission.YieldSearch = new()
            {
                OtherId = other.Id, OtherX = otherPoint.X, OtherY = otherPoint.Y,
                DirectionX = direction.X, DirectionY = direction.Y,
            };
            foreach (var start in Neighbors(cell).Prepend(cell).OrderBy(start =>
                Vector2.DistanceSquared(point, new(start.X + .5f, start.Y + .5f))))
            {
                var center = new Vector2(start.X + .5f, start.Y + .5f);
                var delta = center - point;
                if (Math.Abs(delta.X) + Math.Abs(delta.Y) > 1.00001 ||
                    Math.Abs(delta.X) > .00001 && Math.Abs(delta.Y) > .00001 ||
                    !CaveEdgeClear(game, cell, start, scout.CollisionRadius) ||
                    !ScoutYieldSegmentClear(game, scout, point, center)) continue;
                mission.YieldSearch.Add(start, -1, 0);
            }
        }
        var search = mission.YieldSearch;
        var normal = new Vector2(-search.DirectionY, search.DirectionX);
        int budget = Math.Min(32, Math.Max(0, ScoutExplorationNodesPerStep - ScoutExplorationWorkLastStep));
        while (search.Expanded < search.Nodes.Count && budget-- > 0)
        {
            int index = search.Expanded++;
            ScoutExplorationWorkLastStep++;
            var current = search.Nodes[index].Cell;
            var center = new Vector2(current.X + .5f, current.Y + .5f);
            if (Math.Abs(Vector2.Dot(center - otherPoint, normal)) > scout.CollisionRadius + other.CollisionRadius + .05)
            {
                var route = new List<Pos>();
                for (int cursor = index; cursor >= 0; cursor = search.Nodes[cursor].Previous) route.Add(search.Nodes[cursor].Cell);
                route.Reverse();
                mission.ExplorationSearch = null;
                mission.ExplorationRoute.Clear();
                mission.ExplorationIndex = 0;
                mission.YieldTo = other.Id;
                mission.YieldRoute = route;
                mission.YieldIndex = 0;
                mission.YieldSearch = null;
                var next = route[mission.YieldIndex++];
                RecordScoutTrail(mission, next);
                scout.Route = [cell, next];
                scout.RouteIndex = 1;
                return true;
            }
            foreach (var next in Neighbors(current))
                if (!search.At.Contains(next) &&
                    CaveEdgeClear(game, current, next, scout.CollisionRadius) &&
                    ScoutYieldSegmentClear(game, scout, center, new(next.X + .5f, next.Y + .5f)))
                {
                    search.Add(next, index, search.Nodes[index].Depth + 1);
                }
        }
        return false;
    }

    private static void RestoreScoutYieldSearch(CityGame game, CaveScoutMission mission)
    {
        if (mission.YieldSearch is not { } search) return;
        if (search.OtherId <= 0 || mission.ScoutId is not { } id || search.OtherId >= id ||
            !float.IsFinite(search.OtherX) || !float.IsFinite(search.OtherY) ||
            search.OtherX < 0 || search.OtherY < 0 || search.OtherX >= game.Map.Width || search.OtherY >= game.Map.Height ||
            !float.IsFinite(search.DirectionX) || !float.IsFinite(search.DirectionY) ||
            Math.Abs(search.DirectionX * search.DirectionX + search.DirectionY * search.DirectionY - 1) > .001 ||
            search.Nodes is null || search.Nodes.Count > game.Map.Width * game.Map.Height ||
            search.Expanded < 0 || search.Expanded > search.Nodes.Count)
            throw new InvalidDataException("Invalid pending scout yielding search.");
        search.At = ImmutableHashSet<Pos>.Empty;
        for (int i = 0; i < search.Nodes.Count; i++)
        {
            var node = search.Nodes[i];
            if (node is null || !game.Map.InBounds(node.Cell) || search.At.Contains(node.Cell) ||
                (node.Previous == -1 ? node.Depth != 0 : node.Previous < 0 || node.Previous >= i ||
                    node.Depth != search.Nodes[node.Previous].Depth + 1 ||
                    Math.Abs(node.Cell.X - search.Nodes[node.Previous].Cell.X) +
                        Math.Abs(node.Cell.Y - search.Nodes[node.Previous].Cell.Y) != 1))
                throw new InvalidDataException("Invalid pending physical scout yielding link.");
            search.At = search.At.Add(node.Cell);
        }
    }

    private static void RecordScoutTrail(CaveScoutMission mission, Pos next)
    {
        int known = mission.Trail.IndexOf(next);
        if (known >= 0) mission.Trail.RemoveRange(known + 1, mission.Trail.Count - known - 1);
        else mission.Trail.Add(next);
        mission.Visited.Add(next);
    }
}
