using TermCity.Core.Buildings;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Rendering;

public sealed record BuildingCondition(string Text, Rgb Color);

/// <summary>Produces the human readable description of a cell for the inspector panel.</summary>
public static class CellInspector
{
    public static BuildingCondition? Status(CityGame game, Pos pos, bool concise = false)
    {
        var map = game.Map;
        if (game.Settlement is { Cave: { } cave } settlement && cave.Mouth == pos)
            return new(settlement.CaveExitBlocked ? "Cave exit blocked: assault deferred here, not relocated" :
                $"Known goblin cave: {settlement.QueuedEnemyCount} attackers waiting to emerge", Rgb.Hex(0xffcc88));
        if (game.Settlement?.Walls.FirstOrDefault(w => w.Cell == pos) is { } wall)
            return new($"{(wall.IsGate ? "Gate" : wall.IsTower ? "Arrow tower" : $"Wall ({wall.SectionLength} cells)")}: {wall.Health:0}/{wall.MaxHealth:0} health",
                Rgb.Hex(wall.Health <= wall.MaxHealth * 0.35 ? 0xff7777 : 0x88ee99));
        if (!map.InBounds(pos) || map.BuildingAt(pos.X, pos.Y) is not { } building) return null;
        var error = Rgb.Hex(0xff7777);
        var warning = Rgb.Hex(0xffe066);
        int index = map.BuildingAnchor(map.Index(pos.X, pos.Y));
        if (game.ConstructionAt(pos) is { } site)
            return new(concise ? site.Blocked ? "Founder blocking" : $"Building ({site.Progress:P0})" :
                site.Blocked ? $"Construction paused: move the founder clear ({site.Progress:P0})" :
                $"Under construction: {site.Stage} ({site.Progress:P0}); move-in after completion", warning);
        if (!map.BuildingIsServed(index, game.Network.IsServed))
            return new(concise ? "Needs bridge" : "Unreachable over land: needs a bridge", error);
        if (game.Config.FullRules)
        {
            bool fuel = !game.Services.IsPowered(map, index), water = !game.Services.IsWatered(map, index);
            if (building.Zone != ZoneType.None && (fuel || water))
                return DeliveryStatus(game, fuel ? ServiceKind.Power : ServiceKind.Water, index, concise);
            if (building.Service != ServiceKind.None && !building.Service.IsUtility())
            {
                double funding = game.Budget.Funding(building.Service);
                if (funding <= 0) return new(concise ? "Unfunded" : "Inactive: no funding", error);
                if (game.Insolvent) return new(concise ? "Upkeep unpaid" : "Reduced service: unpaid upkeep", warning);
                if (funding < 1) return new(concise ? $"{funding:P0} funded" : $"Reduced funding: {funding:P0}", warning);
                double load = game.Services.Workload(building.Service);
                if (load >= 0.85)
                    return new(concise ? CapacitySummary(load) :
                        load >= 1 ? $"Service at capacity: {load:P0} workload; responses delayed" :
                        $"Service nearing capacity: {load:P0} workload", warning);
            }
            else if (building.Service is ServiceKind.Power or ServiceKind.Water)
            {
                double load = game.Services.Workload(building.Service);
                if (load >= 0.85)
                    return new(concise ? CapacitySummary(load) :
                        load >= 1 ? $"Deliveries at capacity: {load:P0} demand; arrivals delayed" :
                        $"Deliveries nearing capacity: {load:P0} demand", warning);
            }
        }
        if (map.ZoneRemovalAt(pos.X, pos.Y) is { } removal)
            return new(concise ? $"Unzoned: {Math.Max(0, removal.RemoveAtDay - game.ElapsedDays):0.0}d" :
                $"Unzoned: removal in {Math.Max(0, removal.RemoveAtDay - game.ElapsedDays):0.0} game days; restore {Zones.Get(removal.Zone).Name} to keep it", warning);
        if (game.Config.FullRules && building.Zone != ZoneType.None)
        {
            foreach (var kind in ServiceKinds.Area)
            {
                if (!CityProgression.IsServiceUnlocked(game, kind, game.Stats.Population)) continue;
                if (game.Services.BuildingCounts[(int)kind] == 0) continue;
                double days = game.Services.ResponseDays(kind, index);
                string name = CityReport.ServiceName(kind);
                if (double.IsPositiveInfinity(days))
                    return new(concise ? $"{name}: needs bridge" : $"{name} arrival blocked: needs a bridge", warning);
                if (!game.Services.HasArrived(kind, index))
                    return new(concise ? $"{name}: pending" : $"{name} awaiting arrival: {days:0.0} day journey", warning);
                double load = game.Services.WorkloadAt(kind, index);
                if (load >= 0.85)
                    return new(concise ? $"{name}: {(load >= 1 ? "full" : "nearly full")}" :
                        $"{name} near/at capacity: responses delayed", warning);
                if (days > 1)
                    return new(concise ? $"{name}: slow" : $"{name} slow response: {days:0.0} day journey", warning);
            }
        }
        return new("Active", Rgb.Hex(0x88ee99));
    }

    private static string CapacitySummary(double load) =>
        $"{(load >= 1 ? "At" : "Near")} capacity ({load:P0})";

    private static BuildingCondition DeliveryStatus(CityGame game, ServiceKind kind, int index, bool concise)
    {
        string name = kind == ServiceKind.Power ? "Fuel" : "Water";
        var services = game.Services;
        string text;
        if (services.BuildingCounts[(int)kind] == 0)
            text = concise ? $"No {name.ToLowerInvariant()}" : $"{name} delivery not dispatched";
        else if (double.IsPositiveInfinity(services.ResponseDays(kind, index)))
            text = concise ? $"{name}: needs bridge" : $"{name} arrival blocked: needs a bridge";
        else if (!services.HasArrived(kind, index))
            text = concise ? $"{name} pending" : $"{name} awaiting arrival: {services.ResponseDays(kind, index):0.0} day journey";
        else
            text = concise ? $"{name} at capacity" : $"{name} deliveries at capacity: demand exceeds supply";
        return new(text, Rgb.Hex(0xffe066));
    }

    /// <summary>One-line description of a cell for the status line.</summary>
    public static string Location(CityGame game, Pos pos) =>
        game.Map.InBounds(pos) ? $"({pos.X},{pos.Y}) {game.Map.TerrainAt(pos.X, pos.Y).Name}" : "";

    public static string Summary(CityGame game, Pos pos, System.Numerics.Vector2? surfacePoint = null) =>
        string.Join(" · ", Describe(game, pos, surfacePoint));

    public static IReadOnlyList<string> Describe(CityGame game, Pos pos, System.Numerics.Vector2? surfacePoint = null)
    {
        var map = game.Map;
        if (!map.InBounds(pos))
        {
            return [];
        }

        var lines = new List<string> { Location(game, pos) };
        if (game.Settlement is { Cave: { } cave } caveState && cave.Mouth == pos)
        {
            lines.Add("Known cave: a physical rock mouth and reserved dry approach.");
            lines.Add(caveState.CaveExitBlocked ? "Exit blocked; the assault waits here. No alternate spawn." :
                $"{caveState.QueuedEnemyCount} queued attackers; groups emerge over 16 seconds.");
        }
        if (map.Footbridges.FirstOrDefault(bridge => bridge.Cells().Contains(pos)) is { } footbridge)
        {
            lines.Add(footbridge.Complete ? "Civilian footbridge: walkable pedestrian crossing" :
                SettlementFootbridges.Valid(map, footbridge, requireEnclosure: true)
                    ? $"Civilian footbridge under construction: {footbridge.Progress}/{SettlementFootbridge.ConstructionDays}"
                    : "Civilian footbridge construction paused: restore enclosure and clear both banks.");
        }
        if (game.Settlement?.Walls.FirstOrDefault(w => w.Cell == pos) is { } wall)
        {
            lines.Add($"{game.Settlement.MaterialFor(wall)} {(wall.IsGate ? "gate" : wall.IsTower ? "arrow tower" : $"wall ({wall.SectionLength} cells)")}: {wall.Health:0}/{wall.MaxHealth:0} health");
            if (game.Settlement.UpgradeTargetMaterial is { } target)
                lines.Add($"Upgrading to {target}: {game.Settlement.OverallUpgradeProgress:P0} overall; this section {game.Settlement.ProgressFor(wall):P0}");
            if (wall.Defense != WallDefenseKind.None)
            {
                var weapon = WallDefenses.Get(wall.Defense);
                lines.Add($"{weapon.Name}: {weapon.Damage:0} damage / {weapon.ReloadSeconds:0.#}s; " +
                    (wall.Defense is WallDefenseKind.OilCauldron or WallDefenseKind.Rocks
                        ? $"{DropAttackLayout.Size(wall.Defense):0.#} x {DropAttackLayout.Size(wall.Defense):0.#} station footprint; ground contact"
                        : $"maximum reach {weapon.MinimumRange:0.#}-{weapon.Range:0.#}; clear trajectory"));
            }
            if (wall.IsTower)
            {
                var arrows = WallDefenses.Get(WallDefenseKind.None);
                lines.Add($"Independent tower arrows: {arrows.Damage:0} damage / {arrows.ReloadSeconds:0.#}s; " +
                    $"maximum reach {arrows.Range:0.#}, clear shot required");
            }
            if (game.Settlement.RepairingWall == pos)
                lines.Add($"Civilian crew: {game.Settlement.RepairRatePerSecond(game):0.##} health per siege second");
            lines.Add("Right-click for Garrison, repairs and upgrades");
            return lines;
        }
        if (map.TerrainAt(pos.X, pos.Y).Name == TermCity.Core.Terrain.DefaultTerrains.WaterName &&
            TerrainSprite.Flow(map).At(pos.X, pos.Y) is { River: true } flow)
            lines.Add($"River flow: {(flow.Direction.X > 0 ? "east" : flow.Direction.X < 0 ? "west" :
                flow.Direction.Y > 0 ? "south" : "north")}");

        if (map.FeatureAt(pos.X, pos.Y) is { } feature)
        {
            lines.Add(feature.Name);
        }
        if (map.PathWearAt(pos.X, pos.Y) > 0 && !map.HasRoad(pos.X, pos.Y))
            lines.Add(map.PathWearAt(pos.X, pos.Y) >= 3 ? "Worn footpath: faster walking" : "Footpath forming");

        var pickedRoad = surfacePoint is { } point ? game.Network.RoadAt(point) : null;
        var road = surfacePoint is null ? game.Network.RoadAtCellCenter(pos.X, pos.Y) : pickedRoad?.Path;
        if (road is { } visibleRoad)
        {
            bool bridge = surfacePoint is null ? game.Network.IsBridgeAtCellCenter(pos.X, pos.Y) : pickedRoad?.Bridge == true;
            string kind = visibleRoad.Type.Name + (bridge ? " bridge" : string.Empty);
            lines.Add(visibleRoad.Connected ? $"{kind} (connected)" : $"{kind} (NOT connected)");
            double junctionDelay = TravelRoutes.JunctionDelayUnits(map, map.Index(pos.X, pos.Y));
            if (junctionDelay > 0)
                lines.Add($"Inefficient junction: +{junctionDelay / TravelRoutes.UnitsPerDay:0.00} days travel");
        }

        var zone = map.ZoneAt(pos.X, pos.Y);
        if (zone != ZoneType.None)
        {
            bool served = game.Network.IsServed(map, pos.X, pos.Y);
            lines.Add($"{Zones.Get(zone).Name} {(game.InsideSettlement(pos) ? "building" : "plot")}" +
                (served ? string.Empty : " (unreachable over land)"));
            if (map.BuildingAt(pos.X, pos.Y) is { } building)
            {
                lines.Add(building.Name);
                if (game.InsideSettlement(pos))
                    lines.Add($"Site worth: {game.SettlementLandValue(pos):0}/100. {building.Description}");
                if (Status(game, pos) is { } status) lines.Add(status.Text);
                var h = map.HouseholdAt(pos.X, pos.Y);
                if (!h.IsEmpty)
                {
                    lines.Add($"{h.Total} souls: {h.Adults}A {h.Children}C {h.Seniors}S");
                }

                AddFullRulesLines(game, pos, zone, lines);
            }
            else
            {
                var diagnostic = GrowthDiagnostics.ForCell(game, pos.X, pos.Y);
                lines.Add("Vacant: " + diagnostic.Message);
                if (diagnostic.Paused)
                {
                    lines.Add("Paused - press P to resume");
                }
            }
        }
        else if (map.BuildingAt(pos.X, pos.Y) is { } standalone)
        {
            lines.Add(standalone.Name);
            var footprint = map.BuildingFootprintAt(pos.X, pos.Y);
            if (footprint.Area > 1) lines.Add($"{footprint.Width}x{footprint.Height} cells");
            if (Status(game, pos) is { } status) lines.Add(status.Text);
            if (map.ZoneRemovalAt(pos.X, pos.Y) is { } removal)
            {
                if (Status(game, pos)?.Text.StartsWith("Unzoned:", StringComparison.Ordinal) != true)
                {
                    double days = Math.Max(0, removal.RemoveAtDay - game.ElapsedDays);
                    lines.Add($"Unzoned: removal in {days:0.0} game days; restore {Zones.Get(removal.Zone).Name} to keep it");
                }
                var h = map.HouseholdAt(pos.X, pos.Y);
                if (!h.IsEmpty)
                {
                    lines.Add($"{h.Total} souls: {h.Adults}A {h.Children}C {h.Seniors}S");
                }
            }
        }
        else if (game.Settlement is { } settlement && settlement.WallBounds.Contains(pos))
        {
            var diagnostic = GrowthDiagnostics.ForSettlementCell(game, pos);
            lines.Add("Settlement growth: " + diagnostic.Message);
            if (diagnostic.Paused) lines.Add("Paused - press P to resume");
        }

        if (map.BuildingAt(pos.X, pos.Y) is { } inspected &&
            BuildingEntranceLayout.ForBuilding(map, map.BuildingFootprintAt(pos.X, pos.Y), inspected)
                .Any(entrance => entrance.Kind != BuildingAccessKind.PublicSpace) &&
            BuildingEntranceLayout.Accesses(map, map.BuildingFootprintAt(pos.X, pos.Y)).Count == 0)
            lines.Add("Entrance approach obstructed: clear the doorway side or rotate the building.");
        return lines;
    }

    private static void AddFullRulesLines(CityGame game, Pos pos, ZoneType zone, List<string> lines)
    {
        if (!game.Config.FullRules)
        {
            return;
        }

        int i = game.Map.BuildingAnchor(game.Map.Index(pos.X, pos.Y));
        if (zone == ZoneType.Residential && !game.Map.HouseholdAt(pos.X, pos.Y).IsEmpty)
        {
            lines.Add($"Contentment {CityAnalysis.CellHappiness(game, i):0}");
        }

        lines.Add($"Land value {CityAnalysis.LandValue(game, i):0}");
    }
}
