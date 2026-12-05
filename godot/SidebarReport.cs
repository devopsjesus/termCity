using TermCity.Core.Simulation;
using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.Session;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public readonly record struct SidebarCell(string Text, Rgb Color);

public static class SidebarReport
{
    public static string? SelectedBuilding(GameSession session)
    {
        var map = session.Game.Map;
        var cell = session.Cursor;
        if (!session.HasCursor || session.HeroSelected || session.HeroControlled ||
            session.SelectedDefenderIds.Count > 0 || !map.InBounds(cell) ||
            map.BuildingAt(cell.X, cell.Y) is not { } building)
            return null;
        return building.Name;
    }

    public static IReadOnlyList<SidebarCell[]> SelectedBuildingRows(GameSession session)
    {
        if (SelectedBuilding(session) is null) return [];
        return BuildingReport.Build(session.Game, session.Cursor).Groups.SelectMany(group => group.Rows)
            .Where(row => row[0].Text is "Type" or "Status" or "Location" or "Footprint" or
                "Upkeep" or "Staffing" or "Workload" or "Capacity" or "Roster")
            .Select(row => new SidebarCell[]
            {
                new(row[0].Text == "Roster" ? "Capacity" : row[0].Text, LabelColor),
                new(row[1].Text, row[1].Color),
            }).ToArray();
    }

    public static SidebarCell NextWaveStatus(CityGame game)
    {
        if (game.Settlement is not { } siege) return new("No settlement", NoneColor);
        if (siege.CaveExitBlocked)
            return new(game.Config.CaveScouting ? "Cave exit blocked" : "Cave exit blocked: assault deferred", BadColor);
        if (siege.QueuedEnemyCount > 0)
            return new(game.Config.CaveScouting ? $"Raid: {siege.QueuedEnemyCount} emerging"
                : $"Cave assault: {siege.QueuedEnemyCount} still emerging", BadColor);
        if (siege.CaveRaidRallying) return new("Raid: rallying", BadColor);
        if (game.Config.CaveScouting && siege.WaveNumber == 0)
        {
            var scouts = siege.CaveScouts;
            if (scouts.Count == 0) return new("No scouts active", NoneColor);
            double preparation = double.PositiveInfinity;
            bool returning = false, searching = false;
            foreach (var scout in scouts)
            {
                bool active = scout.ScoutId is { } id && siege.Enemies.Any(enemy => enemy.Id == id && enemy.Health > 0);
                returning |= active && scout.Returning;
                searching |= active && !scout.Returning;
                if (scout.Reported) preparation = Math.Min(preparation, scout.PreparationSeconds);
            }
            if (double.IsPositiveInfinity(preparation))
                return new(returning ? "Scout returning" : searching ? "Scouts searching" : "Scouts pending", NoneColor);
            if (!game.MeetsSiegeGate(100)) return new(game.Config.HallMaterialEconomy ? "Report: needs hall tier 2" : "Report: needs 100", WarningColor);
            if (preparation <= 0) return new("Raid route pending", WarningColor);
            int remaining = (int)Math.Ceiling(preparation);
            return new($"Raid prep {remaining / 60}:{remaining % 60:00}", BadColor);
        }
        if (siege.WaveNumber == 0) return new(game.Config.HallMaterialEconomy ? "Attacks at hall tier 2" : "Attacks at 100 souls", NoneColor);
        if (siege.TrollApproachExpected)
            return new(game.Config.CaveScouting ? "Trolls incoming" : "First trolls approaching", BadColor);
        if (siege.FirstOrcApproach is { } side)
            return new(game.Config.CaveScouting ? "Orcs incoming"
                : $"First Orcs: {side.ToString().ToUpperInvariant()} WALL", BadColor);
        if (siege.NextWaveSeconds <= 0 && siege.AssaultUnfinished)
            return new(game.Config.CaveScouting ? "Battle underway" : "Waiting for battle's end", BadColor);
        if (game.Config.CaveScouting && siege.NextWaveSeconds <= 0)
            return new("Raid pending", WarningColor);
        int seconds = (int)Math.Ceiling(siege.NextWaveSeconds);
        return new($"{(game.Config.CaveScouting ? "Raid" : "Wave")} {siege.WaveNumber + 1} in {seconds / 60}:{seconds % 60:00}",
            siege.NextWaveFraction <= 0.2 ? BadColor : WarningColor);
    }

    public static double CoverageRefreshDays(GameConfig config, GameSpeed speed) =>
        3 * config.FastSecondsPerWeek / config.SecondsPerWeek(speed) * config.DaysPerWeek;

    public static SidebarCell ServiceStatus(CityGame game, ServiceKind kind)
    {
        if (!game.Config.FullRules)
            return new("Service coverage is not simulated in classic rules.", NoneColor);
        if (!CityProgression.IsServiceUnlocked(game, kind, game.Stats.Population))
            return new($"Locked until {CityProgression.ServiceUnlockPopulation(game, kind):N0} souls; not expected", NoneColor);
        if (kind is ServiceKind.Power or ServiceKind.Water)
        {
            var supply = kind == ServiceKind.Power ? game.Services.Power : game.Services.Water;
            double level = SupplyLevel(supply);
            return new($"{CityReport.ServiceName(kind)} supply",
                SupplyLevelColor(level));
        }
        if (kind == ServiceKind.Granary)
            return new("Grain storage and reserves",
                game.Hunger >= 0.1 ? BadColor : game.GrainWeeks < 2 ? WarningColor : GoodColor);
        double coverage = game.Indicators.CoverageOf(kind);
        return new($"{CityReport.ServiceName(kind)} coverage",
            coverage < 70 ? BadColor : coverage < 95 ? WarningColor : GoodColor);
    }

    public static string ServiceStatusDetails(CityGame game, ServiceKind kind)
    {
        if (!game.Config.FullRules) return ServiceStatus(game, kind).Text;
        if (!CityProgression.IsServiceUnlocked(game, kind, game.Stats.Population))
            return ServiceStatus(game, kind).Text;
        if (kind is ServiceKind.Power or ServiceKind.Water)
        {
            var supply = kind == ServiceKind.Power ? game.Services.Power : game.Services.Water;
            return $"{CityReport.ServiceName(kind)}: {supply.Supply:N0} / {supply.Demand:N0} units ({SupplyLevel(supply):P0})";
        }
        return kind == ServiceKind.Granary
            ? $"Grain storage: {game.Services.GranaryCapacity:N0} measures | Reserve: {game.GrainWeeks:0.#} weeks"
            : $"{CityReport.ServiceName(kind)} coverage: {game.Indicators.CoverageOf(kind):0.#}% of residents";
    }

    public const double GrainReserveTargetWeeks = 2;
    public static double GrainLevel(CityGame game) => game.GrainWeeks / GrainReserveTargetWeeks;

    public static double SupplyLevel(ServiceSupply supply) =>
        supply.Demand <= 0 ? 1 : supply.Supply / (double)supply.Demand;

    public static Rgb SupplyLevelColor(double level) =>
        level < 0.95 ? BadColor : level < 1.05 ? WarningColor : GoodColor;

    public static int ReportTabFor(string metric) => metric switch
    {
        "Adults" or "Children" or "Elders" or "Hearths" or "Mood" => 1,
        "Fuel" or "Water" or "Services" or "Complaint" => 3,
        "Season" or "Grain" => 5,
        _ => throw new ArgumentException($"No report section for sidebar metric '{metric}'.", nameof(metric)),
    };

    public static readonly Rgb LabelColor = Rgb.Hex(0x9fb4c7);
    public static readonly Rgb PeopleColor = Rgb.Hex(0x70d7ff);
    public static readonly Rgb GoodColor = Rgb.Hex(0x88ee99);
    public static readonly Rgb WarningColor = Rgb.Hex(0xffe066);
    public static readonly Rgb BadColor = Rgb.Hex(0xff7777);
    public static readonly Rgb NoneColor = Rgb.Hex(0x888888);

    public static IReadOnlyList<SidebarCell[]> CityRows(CityGame game)
    {
        var stats = game.Stats;
        var rows = new List<SidebarCell[]>();
        Add("Adults", $"{stats.Adults:N0}", PeopleColor);
        Add("Children", $"{stats.Children:N0}", PeopleColor);
        Add("Elders", $"{stats.Seniors:N0}", PeopleColor);
        Add("Hearths", $"{stats.Households:N0}", PeopleColor);
        if (game.Config.FullRules)
        {
            var indicators = game.Indicators;
            Add("Season", Seasons.Name(game.Season), PeopleColor);
            Add("Grain", game.GrainRequired ? $"{game.GrainWeeks:0.#} weeks" + (game.Hunger >= 0.1 ? " FAMINE" : "") :
                "Village (500)",
                !game.GrainRequired ? NoneColor : game.Hunger >= 0.1 ? BadColor : game.GrainWeeks < 2 ? WarningColor : GoodColor);
            Add("Mood", indicators.Mood,
                indicators.Happiness < 50 ? BadColor : indicators.Happiness < 65 ? WarningColor : GoodColor);
            double fuel = SupplyLevel(game.Services.Power), water = SupplyLevel(game.Services.Water);
            Add("Fuel", $"{fuel:P0}", SupplyLevelColor(fuel));
            Add("Water", $"{water:P0}", SupplyLevelColor(water));
        }
        return rows;

        void Add(string label, string value, Rgb color) =>
            rows.Add([new(label, LabelColor), new(value, color)]);
    }

    private static Rgb SupplyColor(double ratio) => ratio >= 1 ? GoodColor : ratio >= 0.8 ? WarningColor : BadColor;
}
