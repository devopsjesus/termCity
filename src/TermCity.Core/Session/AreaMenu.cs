using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Session;

public sealed partial class GameSession
{
    private static readonly IReadOnlyList<TableColumn> AreaMenuColumns = ["COMMAND", "DESCRIPTION"];
    private static readonly IReadOnlyList<TableColumn> ZoneMenuColumns = ["ZONE", "COST", "DESCRIPTION"];

    private static readonly IReadOnlyList<TableColumn> RoadMenuColumns =
        ["ROAD", "ACTION", TableColumn.Right("CELLS"), TableColumn.Right("BLOCKED"), TableColumn.Right("COST")];

    private static readonly IReadOnlyList<TableColumn> BuildingMenuColumns =
        ["BUILDING", TableColumn.Right("CELLS"), TableColumn.Right("COST"), TableColumn.Right("UPKEEP/WK"), "NEEDS"];

    public void ShowAreaMenu()
    {
        HasCursor = true;
        var area = ActiveArea;
        var choices = new List<SessionChoice>
        {
            new("Zone", ShowZoneMenu, [Game.Config.HallMaterialEconomy ? "Mark markets and workshops, or dezone" : "Mark homes, markets and workshops, or dezone"]),
            new("Roads", ShowRoadMenu, [Game.RoadUnlockError ?? "Fill the area or draw a straight line"]),
            new("Services", ShowBuildingMenu, ["Fuel, water, fire, law, health and more"]),
            new("Demolish", () => { ClosePrompt(); PreviewDemolish(); }, ["Clear the area, free of charge"]),
            new("Deselect", () => { ClosePrompt(); ClearSelection(); }, ["Drop the selection"]),
            new("City menu", ShowSessionMenu, ["Save, load, budget, guide"]),
            new("Garrison", ShowGarrisonMenu, ["Found a bailey, mount weapons, inspect, repair or upgrade walls"]),
            new("Back", CancelPrompt, ["Return to the previous menu"]),
        };
        if (Game.Config.HallMaterialEconomy)
            choices.Insert(0, new("Hall and materials", ShowBudgetMenu, ["View stockpile, workforce and hall upgrades"]));
        ShowPrompt("Area menu", $"{area.Width}x{area.Height} selected ({area.Area} cells)", choices, columns: AreaMenuColumns);
    }

    public bool TryShowHarvestContext(Pos cell, bool? resource = null)
    {
        bool wood = resource != true && Game.CanHarvest(cell, false);
        bool stone = resource != false && Game.CanHarvest(cell, true);
        if (!wood && !stone) return false;
        if (wood && !Game.HasHarvestSupport(false) && stone) wood = false;
        stone = !wood;
        if (!Game.HasHarvestSupport(stone)) return false;
        PrepareContextMenuAt(cell);
        var area = Selection is { } selected && selected.Contains(cell) ? selected : CellRect.Single(cell);
        bool remove = Game.IsHarvestDesignated(cell, stone);
        string label = stone ? (remove ? "Stop mining stone" : "Mine stone") :
            (remove ? "Stop collecting wood" : "Collect wood");
        ShowPrompt(new SessionPrompt("", "", [new(label, () =>
        {
            Execute(() => Game.DesignateHarvest(area, stone, remove));
            ClosePrompt();
        })]) { IsActionOnly = true });
        return true;
    }

    private void ShowZoneMenu()
    {
        var choices = Zones.Placeable.Where(zone => !Game.Config.HallMaterialEconomy || zone != ZoneType.Residential).Select(zone => new SessionChoice(
            Zones.Get(zone).Name, () => { ClosePrompt(); Zone(zone); }, ["free", ZoneBlurb(zone)],
            new(Zones.Get(zone).EmptyGlyph, ZoneBlurb(zone),
                "Zoning is free. A single click reserves a minimum building plot; drag broader areas for varied buildings. " +
                "Sims arrive on foot; roads speed travel. Press P to resume. Fuel and water keep settlers content."))).ToList();
        choices.Add(new("Dezone", () => { ClosePrompt(); Dezone(); }, ["free", "Buildings leave over 2 to 3 weeks"]));
        choices.Add(new("Back", CancelPrompt, ["", "Return to the area menu"]));
        ShowPrompt("Zone selected area", "Zoning is free. Reserve complete plots; roads speed arrivals but are optional.", choices, columns: ZoneMenuColumns);
    }

    private static string ZoneBlurb(ZoneType zone) => zone switch
    {
        ZoneType.Residential => "Homes: the source of population",
        ZoneType.Commercial => "Shops: jobs and market tolls",
        ZoneType.Industrial => "Workshops: jobs and guild dues",
        _ => string.Empty,
    };

    private void ShowRoadMenu()
    {
        if (Game.RoadUnlockError is { } locked) { SetMessage(locked, MessageKind.Error); return; }
        var choices = new List<SessionChoice>();
        foreach (var road in Game.Map.Content.Roads.Where(r => r.PlayerPlaceable).OrderBy(r => r.Rank))
        {
            var quote = Game.QuoteRoad(ActiveArea, road);
            choices.Add(new(road.Name, () => { ClosePrompt(); PreviewRoad(road); },
                ["Fill area", quote.Cells.ToString(), quote.Skipped.ToString(), Game.PlacementPrice(quote)], ChoiceHelpContent.Road(Game, road, false)));
            choices.Add(new(road.Name, () => { ClosePrompt(); BeginRoadLine(road); }, ["Draw line", "", "", ""],
                ChoiceHelpContent.Road(Game, road, true)));
        }

        var template = TermCity.Core.Roads.RoadTemplate.TrafficCircle;
        var circleQuote = Game.QuoteRoadTemplate(template, Cursor);
        choices.Add(new(template.Name, () => { ClosePrompt(); PreviewRoadTemplate(template); },
            ["Place 5x5 ring", circleQuote.Cells.ToString(), circleQuote.Skipped.ToString(), Game.PlacementPrice(circleQuote)],
            ChoiceHelpContent.RoadTemplate(Game, template)));
        choices.Add(new("Back", CancelPrompt, ["Return to the area menu", "", "", ""]));
        ShowPrompt("Roads", "Choose a road type, then fill the area or draw a straight line.", choices, columns: RoadMenuColumns);
    }

    private void ShowBuildingMenu()
    {
        var choices = Game.Map.Content.Buildings.Where(b => b.PlayerPlaceable && (!b.DebugOnly || CityGame.DebugToolsAvailable) &&
            (Game.Config.HallMaterialEconomy ? b.Zone != ZoneType.Residential : b.Name != "Quarry")).Select(building =>
        {
            var quote = Game.QuoteBuilding(building, ActiveArea);
            bool unlocked = CityProgression.IsUnlocked(Game, building);
            string needs = $"{building.Width}x{building.Height}" +
                (!unlocked ? Game.Config.HallMaterialEconomy ? $"; {CityProgression.BuildingLock(Game, building)}" :
                    $"; LOCKED {CityProgression.RequiredPopulation(building):N0} souls" : string.Empty);
            return new SessionChoice(building.Name, () =>
            {
                if (BuildingPurchaseError(building) is null) ClosePrompt();
                PreviewBuilding(building);
            }, [unlocked ? quote.Cells.ToString() : "-", unlocked ? Game.PlacementPrice(quote) : Game.CatalogPrice(building.Cost),
                Game.Config.HallMaterialEconomy ? "-" : Fmt.Money(Game.Config.FullRules ? (int)Math.Round(building.WeeklyUpkeep * Game.Budget.Funding(building.Service)) : 0), needs],
                ChoiceHelpContent.Building(Game, building));
        }).ToList();
        bool empty = choices.Count == 0;
        choices.Add(new("Back", CancelPrompt, ["", "", "", "Return to the area menu"]));
        ShowPrompt("Service buildings", empty ? "No service buildings are registered." : "Choose a building, then click or press Enter to place it.", choices,
            columns: BuildingMenuColumns);
    }
}
