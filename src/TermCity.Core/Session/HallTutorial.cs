using TermCity.Core.Features;
using TermCity.Core.Simulation;
using TermCity.Core.Util;

namespace TermCity.Core.Session;

public sealed partial class GameSession
{
    public const string HallTutorialTitle = "Founding tutorial";

    private static readonly PromptTab[] HallTutorialTabs =
    [
        new("Settle", "Choose dry ground near a grove and a rocky hillside. Leave space for a clear gate and starter buildings. Use Find a site for a suggested enclosure, or open Garrison (G) and choose Motte and Bailey to place your own."),
        new("Build", "Use the starting stockpile to build a Town Well, Woodlot, and Quarry. Press M for Area menu > Services. Put the Quarry within 24 cells of hills and leave land access to the hall and the resources. Walk on land or use footbridges; roads unlock at the final hall tier."),
        new("Harvest", "Once the Woodlot is built, right-click trees and choose Collect wood. Once the Quarry is built, right-click a rocky hillside and choose Mine stone. To order a whole area, Shift-drag a selection first. Press P to resume. Workers gather automatically; click the stockpile to check output and upgrade the hall."),
        new("Defend", "Cave scouts can bring raiders back to your settlement. Keep the enclosure intact and leave access for repairs. Open Garrison (G) to inspect defenses and repair damage with materials. Save some wood and stone for repairs, and upgrade the hall to unlock more defenses."),
    ];

    public void ShowHallTutorial(int tab = 0)
    {
        var choices = new List<SessionChoice>();
        if (Game.Settlement is null)
            choices.Add(new("Find a site", PreviewTutorialSite));
        choices.Add(new("Close", ClosePrompt));
        if (!Game.GuideDismissed) choices.Add(new("Skip tutorial", DismissGuide));
        ShowTabbedPrompt(HallTutorialTitle, HallTutorialTabs, tab, choices);
    }

    private void PreviewTutorialSite()
    {
        var map = Game.Map;
        const int size = 40, step = 12;
        var sites = new List<CellRect>();
        for (int y = 2; y <= map.Height - size - 2; y += step)
            for (int x = 2; x <= map.Width - size - 2; x += step)
                sites.Add(new(x, y, size, size));
        foreach (var site in sites.OrderBy(site =>
            Math.Abs(site.X + size / 2 - map.Width / 2) + Math.Abs(site.Y + size / 2 - map.Height / 2)))
        {
            var gate = new Pos(site.Right + 1, site.Y + size / 2);
            if (!map.TerrainAt(gate.X, gate.Y).Buildable) continue;
            var neighbors = new CellRect(site.Right + 3, gate.Y - 20, 32, 41).Cells()
                .Where(map.InBounds).ToArray();
            if (!neighbors.Any(p => Game.CanHarvest(p, false)) ||
                !neighbors.Any(p => Game.CanHarvest(p, true))) continue;
            var quote = Game.QuoteSettlement(site, BaileyGateSide.Right);
            if (quote.Cells == 0 || Game.PlacementFundingError(quote, "Founding") is not null) continue;
            var routes = TravelRoutes.Compute(map, [map.Index(gate.X, gate.Y)], avoidBuildings: true);
            bool Reaches(bool stone) => neighbors.Any(p => Game.CanHarvest(p, stone) &&
                double.IsFinite(routes.Cost[map.Index(p.X, p.Y)]));
            if (!Reaches(false) || !Reaches(true)) continue;
            ClosePrompt();
            BeginSettlementPlacement();
            if (!SettlementToolActive) return;
            SettlementGateSide = BaileyGateSide.Right;
            _settlementAnchor = new(site.X, site.Y);
            MoveSettlementPlacement(new(site.Right, site.Bottom));
            CenterOn(new(site.X + size / 2, site.Y + size / 2));
            SetMessage("Suggested site: Enter to found, or Esc to choose your own corners.");
            return;
        }
        SetMessage("No suggested site found. Look for dry ground near trees and hills, then use Garrison to choose your own enclosure.", MessageKind.Info);
        ClosePrompt();
    }
}
