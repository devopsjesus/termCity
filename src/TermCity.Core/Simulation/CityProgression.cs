using TermCity.Core.Buildings;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed record CityMilestone(int Population, string Name, string Advice);
public sealed record CitySizeProgress(string CurrentName, string? NextName, int Population, int From, int? Target)
{
    public double Fraction => Target is { } target
        ? Math.Clamp((Population - From) / (double)(target - From), 0, 1) : 1;
}

/// <summary>Permanent city-size achievements, independent of the optional guide.</summary>
public static class CityProgression
{
    public const int CareUnlockPopulation = 250;
    public const int GrainUnlockPopulation = 500;
    public static CitySizeProgress SizeProgress(CityGame game)
    {
        var current = Milestones.LastOrDefault(m => m.Population <= game.HighestMilestone);
        var next = Milestones.FirstOrDefault(m => m.Population > game.HighestMilestone);
        return new(current?.Name ?? "Settlement", next?.Name, game.Stats.Population,
            current?.Population ?? 0, next?.Population);
    }

    public static IReadOnlyList<CityMilestone> Milestones { get; } = Array.AsReadOnly(new[]
    {
        new CityMilestone(100, "Hamlet", "Keep jobs, fuel and water growing with homes. Local care unlocks at 250 souls."),
        new CityMilestone(CareUnlockPopulation, "Growing Hamlet", "Fire Watch, sheriff's watch, physic and learning unlock. Fund care as the surplus allows."),
        new CityMilestone(500, "Village", "Grain management, Market Cross and Granary unlock. Burgage houses need a motte, room and land value."),
        new CityMilestone(1_000, "Market Town", "Expand fuel and water before zoning another district; retain a winter reserve."),
        new CityMilestone(2_500, "Borough", "A castle anchors the town. Check traffic and upgrade the busiest tracks."),
        new CityMilestone(5_000, "City", "Build a cathedral only when its upkeep is affordable; maintain jobs and services."),
        new CityMilestone(10_000, "Great City", "All city-size gates are open! Continue expanding at a sustainable weekly surplus."),
    });

    public static int RequiredPopulation(BuildingType building) =>
        building.MinPopulation <= 0 ? 0 :
            Milestones.FirstOrDefault(m => m.Population >= building.MinPopulation)?.Population ?? building.MinPopulation;

    public static bool IsUnlocked(CityGame game, BuildingType building) =>
        (!building.DebugOnly || CityGame.DebugToolsAvailable) &&
        (game.Config.HallMaterialEconomy
            ? building.Zone != ZoneType.Residential && Math.Max(1, game.HallTier) >= TierForBuilding(building)
            : building.Name != "Quarry" && (building.IsMonument && CityGame.DebugToolsAvailable ||
            building.MinPopulation <= 0 || Math.Max(Math.Max(game.HighestMilestone, game.HighestPopulation),
                game.Stats.Population) >= RequiredPopulation(building)));

    public static int TierForBuilding(BuildingType building) => CityGame.TierForPopulationGate(RequiredPopulation(building));

    public static string BuildingLock(CityGame game, BuildingType building) => game.Config.HallMaterialEconomy
        ? $"Requires hall tier {TierForBuilding(building)}."
        : $"Requires {RequiredPopulation(building):N0} souls.";

    public static bool IsServiceUnlocked(CityGame game, ServiceKind kind, int population) =>
        kind == ServiceKind.None || game.ServiceUnlockGate(kind) is { } required &&
            (game.Config.HallMaterialEconomy ? game.HallTier >= CityGame.TierForPopulationGate(required) :
                required <= Math.Max(game.HighestMilestone, population));

    public static int ServiceUnlockPopulation(CityGame game, ServiceKind kind) =>
        game.ServiceUnlockGate(kind) ?? int.MaxValue;

    public static int GoldBonus(CityGame game, CityMilestone milestone)
    {
        long bonus = 0;
        foreach (var size in Milestones.Where(size => size.Population <= milestone.Population))
        {
            long buildingCosts = game.Map.Content.Buildings
                .Where(building => building.PlayerPlaceable && building.MinPopulation > 0 &&
                    RequiredPopulation(building) == size.Population)
                .OrderBy(building => building.Cost).Take(2).Sum(building => (long)building.Cost);
            bonus = Math.Max(bonus, Math.Max(buildingCosts, size.Population * 5L));
        }
        return checked((int)bonus);
    }

    public static string Unlocks(CityGame game, CityMilestone milestone)
    {
        var names = game.Map.Content.Buildings
            .Where(b => b.PlayerPlaceable && b.MinPopulation > 0 && RequiredPopulation(b) == milestone.Population)
            .Select(b => b.Name).ToList();
        if (milestone.Population == 500) names.Add("burgage-house redevelopment (with a lord's seat and land value)");
        if (milestone.Population == 5_000) names.Add("tenement redevelopment (with a keep, clear land and land value)");
        foreach (var kind in Enum.GetValues<WallDefenseKind>().Where(k => k != WallDefenseKind.None))
        {
            var defense = WallDefenses.Get(kind);
            if (defense.RequiredPopulation == milestone.Population) names.Add(defense.Name);
        }
        if (milestone.Population == 100) names.Add("goblin attacks and automatic tower arrows");
        if (milestone.Population == 250) names.Add("stone wall upgrade");
        if (milestone.Population == 1_000) names.Add("iron-reinforced stone wall upgrade");
        return names.Count == 0 ? "All earlier buildings remain available." : "Now available: " + string.Join(", ", names) + ".";
    }

    public static string Announcement(CityGame game, IEnumerable<CityMilestone> milestones) =>
        string.Join("\n\n", milestones.Select(m =>
            $"City Grew! {m.Name} - {m.Population:N0} souls\nGold grant: {Fmt.Money(GoldBonus(game, m))}\n{Unlocks(game, m)}\n{m.Advice}"));

    public static string NextStep(CityGame game)
    {
        if (game.Settlement is { } settlement)
        {
            if (settlement.Walls.Any(w => w.Health < w.MaxHealth * 0.5))
                return "Walls need repair! G: repair or upgrade walls. Right-click a wall for health.";
            return game.HighestMilestone < 100
                ? "P resumes settlement. Homes and jobs grow inside the bailey; no roads needed. G: Garrison."
                : $"Wave {settlement.WaveNumber}: {settlement.Enemies.Count} attackers, {settlement.Defenders.Count} defenders. " +
                    "G: recruit troops, mount defenses or repair walls. Click troops to command.";
        }
        if (game.Config.Scenario == CityScenario.Random && game.Stats.Residential.Zoned == 0)
            return "G > enclosure: click a corner, move to size the bailey, click again. No roads needed.";
        if (game.Stats.Residential.Zoned == 0)
            return "1. Zone broad homesteads (R); leave service plots. Roads speed arrivals. F6: guide.";
        if (GrowthDiagnostics.ForZone(game, World.ZoneType.Residential).EligibleVacancies == 0 &&
            game.Stats.Residential.Occupied == 0)
        {
            var size = game.MinimumGrowthSize(World.ZoneType.Residential);
            return $"2. Give cottages clear {size.Width}x{size.Height} plots. Water crossings need bridges. F8 checks growth.";
        }
        if (game.Stats.Residential.Occupied == 0 && game.VacantPlots(World.ZoneType.Residential).Count == 0)
        {
            var size = game.MinimumGrowthSize(World.ZoneType.Residential);
            return $"2. Cottages need adjacent zoned cells in a {size.Width}x{size.Height} plot. Drag a wider area with R; P resumes settlement.";
        }
        if (game.Config.FullRules && game.Services.ActiveCounts[(int)ServiceKind.Power] == 0)
            return "3. Build a Woodlot (8,000g) near homes: Enter > Services. Roads speed fuel deliveries.";
        if (game.Config.FullRules && game.Services.ActiveCounts[(int)ServiceKind.Water] == 0)
            return "4. Build a Town Well (4,000g) near homes. Save gold for roads and winter.";
        if (game.Config.FullRules && (game.Services.Power.Ratio < 1 || game.Services.Water.Ratio < 1))
            return "Deliveries are at capacity! Add fuel/water before homes; shorten journeys with roads.";
        if (game.Stats.Residential.Occupied < game.Config.MinResidentialCells)
            return $"5. {(game.Paused ? "Resume (P)" : "Let families settle")}: reach {game.Config.MinResidentialCells} occupied homes, then zone jobs (C/I).";
        if (game.Stats.Commercial.Zoned == 0 || game.Stats.Industrial.Zoned == 0 || game.Indicators.Unemployment > 0.12)
            return "6. Zone shops (C) and workshops (I) by roads. Keep smoky workshops away from homes.";
        if (game.Config.FullRules && game.Finance.Net <= 0)
            return "Balance the budget before more services. Try 75% local funding; save gold for grain and tribute.";
        if (game.Config.FullRules && game.Stats.Population >= 100 && game.Indicators.Happiness < 55 &&
            game.Indicators.Complaints.FirstOrDefault() is { } complaint)
            return complaint.Reason == "Smoke"
                ? "Smoke holds growth back. Move workshops away from homes; greens help. Keep fuel sources clean."
                : $"Care: {complaint.Reason} holds growth back. Improve nearby cover; save for it. F6: Happiness.";
        if (game.VacantPlots(ZoneType.Residential).Count < 20)
            return "Expand a short connected track and zone homes. Leave service plots; do not spend your reserve.";
        if (game.Config.FullRules && game.Services.SeatRank == 0)
            return "7. Save for a Motte and Bailey (14,000g): settlers, defence and denser homes at 500 souls.";
        var next = Milestones.FirstOrDefault(m => m.Population > game.HighestMilestone);
        return next is null
            ? "Great City achieved! Keep supplies, jobs and local services in step. F6: Milestones reviews unlocks."
            : $"Next: {next.Name}, {next.Population:N0} souls. Expand homes, jobs, supplies and care. F6: Milestones.";
    }
}
