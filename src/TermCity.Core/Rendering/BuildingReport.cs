using TermCity.Core.Buildings;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;

namespace TermCity.Core.Rendering;

public static class BuildingReport
{
    public const string Title = "Building Status";

    public static ReportPage Build(CityGame game, Pos position)
    {
        var map = game.Map;
        if (!map.InBounds(position) || map.BuildingAt(position.X, position.Y) is not { } building)
            throw new ArgumentException("No building at the selected position.", nameof(position));
        var footprint = map.BuildingFootprintAt(position.X, position.Y);
        var status = CellInspector.Status(game, position, concise: true)!;
        var rows = new List<ReportCell[]>();
        ReportCell[] Row(string label, string value, Rgb? color = null) =>
            [new(label, Rgb.Hex(0x70d7ff)), new(value, color ?? Rgb.Hex(0x9fb4c7))];
        string type = building.Zone != World.ZoneType.None ? World.Zones.Get(building.Zone).Name :
            building.Service != ServiceKind.None ? CityReport.ServiceName(building.Service) :
            building.IsMonument ? "Monument" : "Civic building";
        rows.Add(Row("Type", type));
        rows.Add(Row("Status", status.Text, status.Color));
        rows.Add(Row("Description", building.Description));
        rows.Add(Row("Location", $"{footprint.X}, {footprint.Y}"));
        rows.Add(Row("Footprint", $"{footprint.Width} x {footprint.Height} cells"));
        if (game.ConstructionAt(position) is { } site)
        {
            rows.Add(Row("Construction", $"{site.Stage}; {site.Progress:P0} complete"));
            rows.Add(Row("Remaining", $"{Math.Max(0, site.Duration - site.Seconds):0.0} seconds at Slow"));
            rows.Add(Row("Capacity", "Pending; no residents, income or upkeep until complete"));
            return new(building.Name, [new(building.Name.ToUpperInvariant(), rows)]);
        }
        bool connected = map.BuildingIsServed(map.Index(position.X, position.Y), game.Network.IsServed);
        rows.Add(Row("Travel", connected ? "Walkable; roads speed journeys" : "Unreachable over land"));
        rows.Add(Row("Upkeep", $"{Fmt.Money(game.Config.FullRules ?
            (int)Math.Round(building.WeeklyUpkeep * game.Budget.Funding(building.Service)) : 0)}/week"));
        if (building.Capacity > 0) rows.Add(Row("Capacity", ChoiceHelpContent.CapacityText(building)));
        int roster = SettlementState.RosterCapacity(building);
        if (roster > 0)
        {
            var home = new Pos(footprint.X, footprint.Y);
            var units = game.Settlement?.Defenders.Where(d => d.Home == home && d.Health > 0).ToArray() ?? [];
            rows.Add(Row("Roster", $"{units.Length}/{roster} living defenders; replacements funded by upkeep"));
            rows.Add(Row("Orders", $"{units.Count(d => d.Order == DefenderOrder.Automatic)} automatic; " +
                $"{units.Count(d => d.Order == DefenderOrder.Move)} moving; {units.Count(d => d.Order == DefenderOrder.Attack)} attacking assigned targets"));
            rows.Add(Row("Recruitment", game.Insolvent || game.Budget.Funding(building.Service) <= 0
                ? "Stopped: restore treasury and garrison funding" : "2 siege seconds per recruit; 18-second casualty replacement cooldown"));
        }
        if (building.Radius > 0 && roster == 0)
        {
            rows.Add(Row("Staffing", $"{building.StaffingCapacity:N0} residents max"));
            rows.Add(Row("Response target", $"{building.ResponseTargetDays:0.00} days; no distance cutoff"));
            rows.Add(Row("Workload", $"{game.Services.Workload(building.Service):P0}"));
        }
        if (building.Zone != World.ZoneType.None && game.Config.FullRules)
            foreach (var kind in ServiceKinds.All.Where(k => k != ServiceKind.Granary))
            {
                int index = map.BuildingAnchor(map.Index(position.X, position.Y));
                double days = game.Services.ResponseDays(kind, index);
                rows.Add(Row(CityReport.ServiceName(kind),
                    !CityProgression.IsServiceUnlocked(game, kind, game.Stats.Population)
                        ? $"Locked until {CityProgression.ServiceUnlockPopulation(game, kind):N0} souls; not expected" :
                    double.IsPositiveInfinity(days) ? "No reachable dispatch" :
                    game.Services.HasArrived(kind, index) ? "arriving" : "awaiting first arrival"));
            }
        if (building.Service == ServiceKind.Granary && game.Config.FullRules)
        {
            rows.Add(Row("Active storage", connected ? $"{building.Capacity:N0} grain measures" : "0 grain measures"));
            rows.Add(Row("City grain reserve", $"{game.GrainWeeks:0.0} weeks"));
            rows.Add(Row("City storage limit", $"{Harvest.StoreCapacity(game):0.0} weeks"));
            rows.Add(Row("Weekly food need", $"{Harvest.NeedPerWeek(game):N0} measures"));
            rows.Add(Row("Food status", game.Hunger >= 0.1 ? "FAMINE" : game.Hunger > 0 ? "Food shortage" : "Fed",
                Rgb.Hex(game.Hunger > 0 ? 0xff7777 : 0x88ee99)));
            rows.Add(Row("Hunger", $"{game.Hunger:P0} unmet need"));
            rows.Add(Row("Buying grain", game.BuyingGrain ? "Yes" : "No"));
            rows.Add(Row("Import capacity", $"{0.4 + 0.6 * Harvest.TradeReach(game):P0} of weekly need"));
            rows.Add(Row("Season", Seasons.Name(game.Season)));
            rows.Add(Row("Harvest quality", $"{game.HarvestQuality:0.00}x"));
            rows.Add(Row("Note", "Granaries store surplus; they do not produce grain. Market Cross coverage improves food imports."));
        }
        return new(building.Name, [new(building.Name.ToUpperInvariant(), rows)]);
    }
}
