using TermCity.Core.Simulation;
using TermCity.Core.Persistence;
using TermCity.Core.Roads;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Tests;

public class EconomyTests
{
    [Fact]
    public void StartsWithFiftyThousandDollars()
    {
        Assert.Equal(50_000, TestCity.Flat().Money);
    }

    [Fact]
    public void RoadsCostFiveHundredPerCell()
    {
        var game = TestCity.Flat();
        var result = game.BuildRoad(new CellRect(10, 18, 1, 2));
        Assert.True(result.Success, result.Message);
        Assert.Equal(1000, result.Cost);
        Assert.Equal(49_000, game.Money);
        Assert.True(game.Map.HasRoad(10, 18));
        Assert.True(game.Map.HasRoad(10, 19));
    }

    [Fact]
    public void RoadsOnHillsCostMore()
    {
        var game = TestCity.Flat();
        game.Map.SetTerrain(5, 5, game.Map.Content.Terrains.Get("Hill"));
        Assert.Equal(750, game.RoadCostAt(5, 5));
    }

    [Fact]
    public void RoadsAndTemplatesUnlockOnlyAtTheFinalHallTier()
    {
        var game = TestCity.Flat(config: new GameConfig { HallMaterialEconomy = true }.WithLateRoads());
        var origin = new Pos(10, 10);
        var plot = CellRect.Single(origin);
        var template = RoadTemplate.TrafficCircle;
        game.HallTier = CityGame.FinalHallTier - 1;
        var balance = game.Stockpile;

        Assert.Equal(0, game.QuoteRoad(plot).Cells);
        Assert.Equal(0, game.QuoteRoadTemplate(template, origin).Cells);
        Assert.Contains("hall tier 8", game.BuildRoad(plot).Message);
        Assert.Contains("hall tier 8", game.BuildRoadTemplate(template, origin).Message);
        Assert.Equal(balance, game.Stockpile);
        Assert.False(game.Map.HasRoad(origin.X, origin.Y));

        game.HallTier = CityGame.FinalHallTier;
        var restored = SaveGameStore.Deserialize(SaveGameStore.Serialize(
            CityGame.New(new GameConfig { MapWidth = 160, MapHeight = 96 }.WithHallEconomy())));
        Assert.NotNull(restored.RoadUnlockError);
        Assert.True(game.BuildRoadTemplate(template, origin).Success);
        Assert.True(game.BuildRoad(new CellRect(10, 17, 1, 1)).Success);
        Assert.NotEqual(balance, game.Stockpile);
    }

    [Fact]
    public void MaterialPlacementRequiresBothResourcesAndChargesTheQuotedAmounts()
    {
        var game = TestCity.Flat(config: new GameConfig { HallMaterialEconomy = true });
        var road = game.Map.Content.Roads.Get("Cobbled Road");
        var area = new CellRect(10, 18, 1, 2);
        var quote = game.QuoteRoad(area, road);
        Assert.True(quote.MaterialCost.Wood > 0);
        Assert.True(quote.MaterialCost.Stone > 0);
        Assert.Equal(0, quote.Cost);
        game.Stockpile = quote.MaterialCost with { Stone = quote.MaterialCost.Stone - 1 };
        var insufficient = game.Stockpile;

        Assert.False(game.BuildRoad(area.Cells(), road).Success);
        Assert.Equal(insufficient, game.Stockpile);
        Assert.False(game.Map.HasRoad(10, 18));

        game.Stockpile = quote.MaterialCost;
        var result = game.BuildRoad(area.Cells(), road);
        Assert.True(result.Success, result.Message);
        Assert.True(game.Map.HasRoad(10, 18));
        Assert.Equal(default, game.Stockpile);
        Assert.Equal(0, game.Money);
    }

    [Fact]
    public void MaterialRulesRejectResidentialZoning()
    {
        var game = TestCity.Flat(config: new GameConfig { HallMaterialEconomy = true });
        Assert.False(game.Designate(new CellRect(10, 10, 10, 10), ZoneType.Residential).Success);
        Assert.Empty(game.Map.ZoneCells(ZoneType.Residential));
    }

    [Fact]
    public void FoundingChargesOneMaterialQuote()
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            HallMaterialEconomy = true, ManualStarterUtilities = true, StandardHousingPilot = true, GenerateRoads = false,
        });
        var bounds = new CellRect(16, 26, 40, 40);
        var quote = game.QuoteSettlement(bounds);
        Assert.True(quote.MaterialCost.Wood > 0, game.SettlementPlacementError(bounds));
        Assert.True(quote.MaterialCost.Stone > 0);

        game.Stockpile = quote.MaterialCost with { Wood = quote.MaterialCost.Wood - 1 };
        var insufficient = game.Stockpile;
        Assert.False(game.FoundSettlement(bounds).Success);
        Assert.Equal(insufficient, game.Stockpile);
        Assert.Null(game.Settlement);

        game.Stockpile = new(400, 180);
        var starting = game.Stockpile;
        var result = game.FoundSettlement(bounds);
        Assert.True(result.Success, result.Message);
        Assert.NotNull(game.Settlement);
        Assert.Equal(starting.Less(quote.MaterialCost), game.Stockpile);
    }

    [Fact]
    public void HallOpeningHarvestsBothMaterialsAndUpgradesAfterReload()
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 112, MapHeight = 96, HallMaterialEconomy = true, ManualStarterUtilities = true,
        });
        var bounds = new CellRect(16, 29, 40, 40);
        Assert.True(game.FoundSettlement(bounds).Success, game.SettlementPlacementError(bounds));
        Place("Town Well", 28, 41);
        Place("Woodlot", 74, 46);
        Assert.False(game.UpgradeHall().Success);
        var forest = new CellRect(82, 43, 3, 1);
        var hill = new CellRect(82, 58, 3, 1);
        foreach (var p in forest.Cells()) game.Map.SetFeature(p.X, p.Y, game.Map.Content.Features.Get("Tree"));
        foreach (var p in hill.Cells()) game.Map.SetTerrain(p.X, p.Y, game.Map.Content.Terrains.Get("Hill"));
        Place("Quarry", 75, 58);
        Assert.False(game.DesignateHarvest(forest, stone: true).Success);
        Assert.True(game.DesignateHarvest(forest, stone: false).Success);
        Assert.True(game.DesignateHarvest(hill, stone: true).Success);
        game.AdvanceDay();
        Assert.True(game.LastMaterialOutput.Wood > 0 && game.LastMaterialOutput.Stone > 0, game.HarvestStatus);
        game = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal((3, 3), game.HarvestCells);
        for (int day = 0; day < 40 && game.HallUpgradeError() is not null; day++) game.AdvanceDay();
        Assert.InRange(game.Workers, 7, game.WorkerCapacity);
        var balance = game.Stockpile;
        var cost = game.NextHallCost;
        var upgrade = game.UpgradeHall();
        Assert.True(upgrade.Success, upgrade.Message);
        Assert.Equal(balance.Less(cost), game.Stockpile);
        Assert.Equal(2, game.HallTier);
        for (int day = 0; day < 30; day++) game.AdvanceDay();
        Assert.Equal(game.WorkerCapacity, game.Workers);
        Assert.Equal(0, game.Money);
        Assert.Empty(game.Map.ZoneCells(ZoneType.Residential));

        void Place(string name, int x, int y)
        {
            var result = game.PlaceBuilding(game.Map.Content.Buildings.Get(name), new(x, y, 1, 1));
            Assert.True(result.Success, result.Message);
        }
    }

        [Theory]
        [InlineData(1)]
        [InlineData(42)]
        [InlineData(97)]
        public void GeneratedHallOpeningCanSupplyBothMaterialsWithoutRoads(int seed)
        {
            var game = CityGame.New(new GameConfig { MapWidth = 160, MapHeight = 160, Seed = seed }.WithHallEconomy());
            var map = game.Map;
            var site = Enumerable.Range(0, 7).SelectMany(y => Enumerable.Range(0, 7)
                    .Select(x => new CellRect(8 + x * 16, 8 + y * 16, 40, 40)))
                .FirstOrDefault(area => game.QuoteSettlement(area).Cells > 0);
            Assert.True(site.Area > 0, $"No affordable founding site for seed {seed}.");
            var founded = game.FoundSettlement(site);
            Assert.True(founded.Success, founded.Message);
            int hall = map.BuildingFootprints.Keys.Single();
            var route = TravelRoutes.Compute(map, game.BuildingApproaches(hall), avoidBuildings: true);
            var reachable = new CellRect(0, 0, map.Width, map.Height).Cells()
                .Where(p => double.IsFinite(route.Cost[map.Index(p.X, p.Y)]) && !game.IsSettlementWall(p.X, p.Y)).ToArray();
            Place("Town Well");
            Place("Woodlot");
            Place("Quarry");
            Assert.True(game.DesignateHarvest(new(0, 0, map.Width, map.Height), stone: false).Success);
            Assert.True(game.DesignateHarvest(new(0, 0, map.Width, map.Height), stone: true).Success);
            for (int day = 0; day < 40 && game.HallUpgradeError() is not null; day++) game.AdvanceDay();
            var upgrade = game.UpgradeHall();
            Assert.True(upgrade.Success, $"{upgrade.Message} {game.HarvestStatus}");
            Assert.Equal(0, map.RoadCount);

            void Place(string name)
            {
                var building = map.Content.Buildings.Get(name);
                foreach (var p in reachable)
                    if (game.BuildingPlacementError(building, p.X, p.Y) is null &&
                        game.PlaceBuilding(building, CellRect.Single(p)).Success) return;
                Assert.Fail($"No valid {name} site for seed {seed}.");
            }
        }
    [Fact]
    public void ZoningIsFree()
    {
        var game = TestCity.Flat();
        var result = game.Designate(new CellRect(10, 10, 5, 5), ZoneType.Residential);
        Assert.True(result.Success);
        Assert.Equal(50_000, game.Money);
        Assert.Equal(25, game.Stats.Residential.Zoned);
    }

    [Fact]
    public void CannotBuildWithoutEnoughMoneyAndNothingIsChanged()
    {
        var game = TestCity.Flat();
        var result = game.BuildRoad(new CellRect(0, 0, 101, 1)); // $50,500
        Assert.False(result.Success);
        Assert.Equal(50_000, game.Money);
        Assert.False(game.Map.HasRoad(0, 0));
    }

    [Fact]
    public void ExactlySpendingAllMoneyThenBlocksFurtherBuilding()
    {
        var game = TestCity.Flat();
        Assert.True(game.BuildRoad(new CellRect(0, 0, 100, 1)).Success);
        Assert.Equal(0, game.Money);

        var blocked = game.BuildRoad(new CellRect(0, 2, 1, 1));
        Assert.False(blocked.Success);
        Assert.Contains("out of gold", blocked.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(game.Map.HasRoad(0, 2));
    }

    [Fact]
    public void WaterAcceptsBridgeRoadsButNotZonesAndExistingRoadsAreSkipped()
    {
        var game = TestCity.Flat();
        game.Map.SetTerrain(3, 3, game.Map.Content.Terrains.Get("Water"));
        game.Touch();
        var quote = game.QuoteRoad(new CellRect(3, 3, 1, 1));
        Assert.Equal(1, quote.Cells);
        Assert.True(game.BuildRoad(new CellRect(3, 3, 1, 1)).Success);
        Assert.False(game.BuildRoad(new CellRect(3, 20, 1, 1)).Success);
        Assert.False(game.Designate(new CellRect(3, 3, 1, 1), ZoneType.Commercial).Success);
    }

    [Fact]
    public void BuildingOverTreesClearsThem()
    {
        var game = TestCity.Flat();
        game.Map.SetFeature(4, 4, game.Map.Content.Features.Get("Tree"));
        Assert.True(game.BuildRoad(new CellRect(4, 4, 1, 1)).Success);
        Assert.Null(game.Map.FeatureAt(4, 4));
    }

    [Fact]
    public void DemolishClearsEverythingInTheArea()
    {
        var game = TestCity.Flat();
        game.Designate(new CellRect(5, 5, 3, 3), ZoneType.Industrial);
        Assert.True(game.Demolish(new CellRect(5, 5, 3, 3)).Success);
        Assert.Equal(0, game.Stats.Industrial.Zoned);
        Assert.False(game.Demolish(new CellRect(5, 5, 3, 3)).Success);
    }

    [Fact]
    public void WeeklyTaxIsFivePercentOfAResidentialCellsTwoHundredDollarValue()
    {
        var game = TestCity.Flat();
        for (int x = 0; x < 15; x += 5) TestCity.Stamp(game, "Cottage", new(x, 21), new(2, 2, 0));
        game.Touch();
        TestCity.Advance(game, 1);
        // Three completed homes: 3 x $200 x 5% = $30.
        Assert.Equal(3, game.Stats.Residential.Filled);
        Assert.Equal(30, game.LastReport!.Income);
        Assert.Equal(50_030, game.Money);
    }

    [Fact]
    public void IncomeScalesWithTaxRate()
    {
        var game = TestCity.Flat();
        for (int x = 0; x < 15; x += 5) TestCity.Stamp(game, "Cottage", new(x, 21), new(2, 2, 0));
        game.Taxes.Residential = 0.10;
        game.Touch();
        Assert.Equal(60, game.Stats.WeeklyIncome);
    }

    [Fact]
    public void WeeklyValuesPerFilledCellMatchSpec()
    {
        var game = TestCity.Flat();
        var map = game.Map;
        var buildings = map.Content.Buildings;
        void Fill(int x, int y, ZoneType z)
        {
            map.SetZone(x, y, z);
            map.SetBuilding(x, y, buildings.ForZone(z));
        }

        for (int x = 0; x < 10; x++)
        {
            Fill(x, 22, ZoneType.Residential);
            Fill(x, 23, ZoneType.Commercial);
            Fill(x, 24, ZoneType.Industrial);
        }

        game.Touch();
        // 10 x ($200 + $350 + $500) x 5%
        Assert.Equal(525, game.Stats.WeeklyIncome);
    }
}