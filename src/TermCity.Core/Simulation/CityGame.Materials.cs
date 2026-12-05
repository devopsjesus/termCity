using TermCity.Core.Buildings;
using TermCity.Core.Features;
using TermCity.Core.Terrain;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public readonly record struct Materials(int Wood, int Stone)
{
    internal bool Covers(Materials cost) => Wood >= cost.Wood && Stone >= cost.Stone;

    internal Materials Less(Materials cost) => new(Wood - cost.Wood, Stone - cost.Stone);

    public override string ToString() => $"{Wood:N0} wood, {Stone:N0} stone";
}

public sealed partial class CityGame
{
    public Materials Stockpile { get; internal set; }
    public int HallTier { get; internal set; }
    public int Workers { get; internal set; }
    public const int FinalHallTier = 8;
    private const int QuarryRange = 24;
    public int WorkerCapacity => HallTier == 0 ? 0 : 12 + (HallTier - 1) * 8;
    public Materials NextHallCost => HallTier is > 0 and < FinalHallTier
        ? new(180 + HallTier * 40, 100 + HallTier * 50) : default;
    public Materials StorageCapacity => new(400 + SupplyBuildings("Woodlot").Count() * 200, 220 + HallTier * 80);
    internal HashSet<int> ForestHarvest { get; } = [];
    internal HashSet<int> HillHarvest { get; } = [];
    public bool IsHarvestDesignated(Pos cell, bool stone) => Map.InBounds(cell) &&
        (stone ? HillHarvest : ForestHarvest).Contains(Map.Index(cell.X, cell.Y));
    public (int Forest, int Hills) HarvestCells => (ForestHarvest.Count, HillHarvest.Count);
    public Materials LastMaterialOutput { get; internal set; }
    public int HarvestWorkers { get; internal set; }
    public string HarvestStatus { get; internal set; } = "Found the hall to start gathering.";
    private TravelRoutes? _harvestRoutes;
    private int _harvestRoutesVersion = -1;
    private int _harvestWallRevision = -1;

    public static int TierForPopulationGate(int gate) => gate switch
    {
        <= 0 => 1, <= 100 => 2, <= 250 => 3, <= 500 => 4, <= 1_000 => 5,
        <= 2_500 => 6, <= 5_000 => 7, _ => 8,
    };

    public bool MeetsSiegeGate(int population) => population <= 0 || (Config.HallMaterialEconomy
        ? HallTier >= TierForPopulationGate(population) : HighestPopulation >= population);

    public string? ProgressionGateError(int population) => MeetsSiegeGate(population) ? null : Config.HallMaterialEconomy
        ? $"Requires hall tier {TierForPopulationGate(population)}." : $"Unlocks at {population:N0} souls.";

    public string? HallUpgradeError() => !Config.HallMaterialEconomy || HallTier == 0 ? "Found the hall first." :
        HallTier == FinalHallTier ? "The hall is fully upgraded." :
        !AvailableForConstruction(NextHallCost) ? $"The next hall tier requires {NextHallCost}." : null;

    public ActionResult UpgradeHall()
    {
        if (HallUpgradeError() is { } error) return ActionResult.Fail(error);
        var cost = NextHallCost;
        Stockpile = Stockpile.Less(cost);
        HallTier++;
        if (Config.HallAssaults && HallTier == 2 && Settlement is { WaveNumber: 0 } settlement)
            foreach (var mission in settlement.ScoutMissions.Where(mission => mission.Reported))
                mission.PreparationSeconds = SettlementState.CavePreparationSeconds;
        Notify(roadsChanged: false, servicesChanged: true);
        return ActionResult.Ok($"Upgraded the hall to tier {HallTier} for {cost}.");
    }

    public ActionResult DesignateHarvest(CellRect area, bool stone, bool remove = false)
    {
        if (!Config.HallMaterialEconomy) return ActionResult.Fail("Harvesting is available in hall-only games.");
        if (!remove && !HasHarvestSupport(stone))
            return ActionResult.Fail(stone ? "Complete a Quarry before mining stone." : "Complete a Woodlot before collecting wood.");
        var targets = stone ? HillHarvest : ForestHarvest;
        int changed = 0;
        foreach (var cell in area.Cells().Where(Map.InBounds))
        {
            int index = Map.Index(cell.X, cell.Y);
            if (remove ? targets.Remove(index) : CanHarvest(cell, stone) && targets.Add(index)) changed++;
        }

        if (changed == 0) return ActionResult.Fail(remove ? "No harvest designations to clear." :
            stone ? "Select undesignated hill terrain." : "Select undesignated forest terrain.");
        NotifyStateChanged();
        return ActionResult.Ok($"{(remove ? "Cleared" : "Designated")} {changed} {(stone ? "hill" : "forest")} cell(s).", cells: changed);
    }

    public bool HasHarvestSupport(bool stone) => Config.HallMaterialEconomy &&
        SupplyBuildings(stone ? "Quarry" : "Woodlot").Any(i => ConstructionAt(Map.PosOf(i)) is null);

    public bool CanHarvest(Pos cell, bool stone) => Config.HallMaterialEconomy && Map.InBounds(cell) &&
        !IsSettlementWall(cell.X, cell.Y) && Map.BuildingAt(cell.X, cell.Y) is null && !Map.HasRoad(cell.X, cell.Y) &&
        (stone ? Map.TerrainAt(cell.X, cell.Y).Name == DefaultTerrains.HillName :
            Map.FeatureAt(cell.X, cell.Y)?.Name == DefaultFeatures.TreeName);

    private IEnumerable<int> SupplyBuildings(string name)
    {
        if (Map.Content.Buildings.Find(name) is not { } type) yield break;
        foreach (int i in Map.BuildingFootprints.Keys)
            if (Map.BuildingLayer[i] == type.Id) yield return i;
    }

    internal IEnumerable<int> BuildingApproaches(int index)
    {
        var p = Map.PosOf(index);
        var type = Map.Content.Buildings[Map.BuildingLayer[index]];
        var area = type.FootprintAt(p.X, p.Y, Map.BuildingRotations.GetValueOrDefault(index));
        return area.Cells().SelectMany(cell => RoadNetwork.Neighbors.Select(d => cell.Offset(d.Dx, d.Dy)))
            .Where(cell => !area.Contains(cell) && Map.InBounds(cell))
            .Select(cell => Map.Index(cell.X, cell.Y))
            .Where(cell => Map.BuildingLayer[cell] == 0 && TravelRoutes.Walkable(Map, cell)).Distinct();
    }

    private void AdvanceHallEconomy()
    {
        if (HallTier == 0) return;
        Workers = Math.Min(WorkerCapacity, Workers + 1);
        LastMaterialOutput = default;
        HarvestWorkers = 0;
        if (ForestHarvest.Count + HillHarvest.Count == 0)
        {
            HarvestStatus = "Designate forest and hills to start gathering.";
            return;
        }
        int hall = SupplyBuildings("Motte and Bailey").FirstOrDefault(-1);
        if (hall < 0) return;
        int wallRevision = Settlement?.TopologyRevision ?? 0;
        if (_harvestRoutes is null || _harvestRoutesVersion != Map.NavigationVersion || _harvestWallRevision != wallRevision)
        {
            _harvestRoutes = TravelRoutes.Compute(Map, BuildingApproaches(hall), avoidBuildings: true);
            _harvestRoutesVersion = Map.NavigationVersion;
            _harvestWallRevision = wallRevision;
        }
        var routes = _harvestRoutes;
        bool SourceReachable(int index) => double.IsFinite(routes.Cost[index]);
        var capacity = StorageCapacity;
        int available = Workers;
        string woodStatus = "", stoneStatus = "";
        int wood = Produce("Woodlot", ForestHarvest, false, capacity.Wood - Stockpile.Wood, 8);
        int stone = Produce("Quarry", HillHarvest, true, capacity.Stone - Stockpile.Stone, 6);
        HarvestWorkers = Workers - available;
        LastMaterialOutput = new(wood, stone);
        Stockpile = new(Stockpile.Wood + wood, Stockpile.Stone + stone);
        HarvestStatus = $"Wood: {woodStatus}; stone: {stoneStatus}.";

        int Produce(string name, HashSet<int> targets, bool stone, int room, int rate)
        {
            var sites = SupplyBuildings(name).Where(i => BuildingApproaches(i).Any(SourceReachable)).ToArray();
            int workers = 0;
            string status;
            if (room <= 0) status = "storage full";
            else if (sites.Length == 0) status = $"needs a reachable {name}";
            else
            {
                int sources = targets.Count(i => CanHarvest(Map.PosOf(i), stone) && SourceReachable(i) &&
                    (!stone || sites.Any(site =>
                    {
                        var a = Map.PosOf(site);
                        var b = Map.PosOf(i);
                        return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) <= QuarryRange;
                    })));
                workers = Math.Min(Math.Min(available, sites.Length * 3), sources);
                status = sources == 0 ? "no reachable designated terrain" : workers == 0 ? "no workers" : $"{workers} working";
            }
            if (stone) stoneStatus = status; else woodStatus = status;
            available -= workers;
            return workers == 0 ? 0 : Math.Min(room, workers * rate);
        }
    }

    private Materials StarterReserve(string? placing = null)
    {
        if (!Config.HallMaterialEconomy) return default;
        int wood = 0, stone = 0;
        foreach (string name in new[] { "Town Well", "Woodlot", "Quarry" })
        {
            if (placing == "Founding" && !Config.ManualStarterUtilities && name is "Town Well" or "Woodlot") continue;
            if (string.Equals(placing, name, StringComparison.OrdinalIgnoreCase) || SupplyBuildings(name).Any()) continue;
            var cost = PricePlacement(1, Map.Content.Buildings.Get(name).Cost, 0).MaterialCost;
            wood += cost.Wood;
            stone += cost.Stone;
        }
        return new(wood, stone);
    }

    private bool AvailableForConstruction(Materials cost, string? placing = null) =>
        Stockpile.Covers(cost) && Stockpile.Less(cost).Covers(StarterReserve(placing));

    private bool QuarrySiteValid(CellRect area) =>
        Enumerable.Range(-QuarryRange, QuarryRange * 2 + 1).Any(dy =>
            Enumerable.Range(-(QuarryRange - Math.Abs(dy)), (QuarryRange - Math.Abs(dy)) * 2 + 1).Any(dx =>
            {
                var p = new Pos(area.X + dx, area.Y + dy);
                return !area.Contains(p) && CanHarvest(p, stone: true);
            }));

    private bool IsSupplyBuilding(string name) => name is "Woodlot" or "Quarry" or "Town Well";

    private Quote PricePlacement(int cells, int cost, int skipped, bool stoneHeavy = false)
    {
        if (!Config.HallMaterialEconomy) return new(cells, cost, skipped);
        int units = cost == 0 ? 0 : (cost - 1) / 100 + 1;
        var materials = stoneHeavy ? new Materials(units / 3, units) : new Materials(units, units / 4);
        return new(cells, 0, skipped) { MaterialCost = materials };
    }

    private void SpendPlacement(Quote quote)
    {
        if (Config.HallMaterialEconomy) Stockpile = Stockpile.Less(quote.MaterialCost);
        else Money -= quote.Cost;
    }

    public string PlacementPrice(Quote quote) => Config.HallMaterialEconomy
        ? quote.MaterialCost.ToString()
        : Fmt.Money(quote.Cost);

    public string? PlacementFundingError(Quote quote, string what) => CheckSpend(quote, what)?.Message;

    public bool CanBuyMaterials(Materials cost) => AvailableForConstruction(cost);

    public string CatalogPrice(int cost, bool stoneHeavy = false) => PlacementPrice(PricePlacement(1, cost, 0, stoneHeavy));

    public string? CatalogFundingError(int cost, string name, bool stoneHeavy = false) =>
        PlacementFundingError(PricePlacement(1, cost, 0, stoneHeavy), name);
}
