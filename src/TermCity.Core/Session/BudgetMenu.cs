using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.Core.Session;

public sealed partial class GameSession
{
    private static readonly double[] FundingSteps = [1.0, 0.75, 0.5, 0.25, 0.0];

    private void ShowHallEconomy()
    {
        var (forest, hills) = Game.HarvestCells;
        var choices = new List<SessionChoice>();
        if (Game.HallTier == 0)
            choices.Add(new("Found the hall", () => { ClosePrompt(); BeginSettlementPlacement(); }));
        else if (Game.HallTier < CityGame.FinalHallTier)
        {
            string unlocks = string.Join(", ", Game.Map.Content.Buildings
                .Where(b => b.PlayerPlaceable && b.Zone != ZoneType.Residential &&
                    CityProgression.TierForBuilding(b) == Game.HallTier + 1).Select(b => b.Name));
            choices.Add(new($"Upgrade hall ({Game.NextHallCost})", () =>
            {
                Execute(Game.UpgradeHall);
                ShowHallEconomy();
            }, [unlocks]));
        }
        choices.Add(new("Back", CancelPrompt));
        ShowPrompt("Hall and materials",
            $"Tier {Game.HallTier} | Workers {Game.Workers}/{Game.WorkerCapacity} ({Game.HarvestWorkers} gathering)\n" +
            $"Stockpile: {Game.Stockpile} / {Game.StorageCapacity}\n" +
            $"{forest} forest and {hills} hill cells designated. Last day: {Game.LastMaterialOutput}.\n{Game.HarvestStatus}\n" +
            "Right-click trees or a rocky hillside to start or stop harvesting.", choices);
    }

    public void ShowBudgetMenu()
    {
        if (Game.Config.HallMaterialEconomy)
        {
            ShowHallEconomy();
            return;
        }
        if (!Game.Config.FullRules)
        {
            ShowPrompt("Treasury", "Classic rules have one flat tithe and no running costs.", [new("Back", CancelPrompt)]);
            return;
        }

        var finance = Game.Finance;
        var choices = new List<SessionChoice>();
        foreach (var kind in ServiceKinds.Area.Prepend(ServiceKind.None))
        {
            var service = kind;
            double level = service == ServiceKind.None ? Game.Budget.Roads : Game.Budget.Funding(service);
            choices.Add(new(CityReport.ServiceName(service), () =>
            {
                Game.SetFunding(service, NextFunding(level));
                ShowBudgetMenu();
            }, [$"{level:P0}", "Funding: select to step down by a quarter"]));
        }

        foreach (var zone in Zones.Placeable)
        {
            var z = zone;
            choices.Add(new(TaxName(z), () =>
            {
                double next = Game.Taxes.Get(z) + 0.01;
                Game.SetTax(z, next > 0.2001 ? 0.01 : next);
                ShowBudgetMenu();
            }, [$"{Game.Taxes.Get(z):P0}", "Tax: select to raise a point, wraps at 20%"]));
        }

        choices.Add(new("Borrow", () => { SetMessage(Game.TakeLoan(10_000).Message); ShowBudgetMenu(); },
            [Fmt.Money(10_000), $"From the moneylenders: owed {Fmt.Money(Game.Budget.Loan)}, limit {Fmt.Money(Game.MaxLoan)}"]));
        choices.Add(new("Repay", () => { SetMessage(Game.RepayLoan(10_000).Message); ShowBudgetMenu(); },
            [Fmt.Money(10_000), "Pay back part of the loan"]));
        choices.Add(new("Back", CancelPrompt, ["", "Return to the previous menu"]));
        ShowPrompt("Treasury, tithes and loans",
            $"Tithes and rents {Fmt.Money(finance.Income)}/wk, services {Fmt.Money(finance.ServiceUpkeep)}, roads {Fmt.Money(finance.RoadUpkeep)}, " +
            $"usury {Fmt.Money(finance.Interest)}, net {Fmt.Money(finance.Net)}/wk. Fuel and water are always paid in full.",
            choices, columns: BudgetMenuColumns);
    }

    private static readonly IReadOnlyList<TableColumn> BudgetMenuColumns = ["ITEM", TableColumn.Right("NOW"), "SELECT TO"];

    /// <summary>What the levy on each kind of plot is called: the rent and tithe of homes, market tolls and guild dues.</summary>
    public static string TaxName(ZoneType zone) => zone switch
    {
        ZoneType.Residential => "Hearth tithe and rents",
        ZoneType.Commercial => "Market tolls",
        ZoneType.Industrial => "Guild dues",
        _ => Zones.Get(zone).Name,
    };

    private static double NextFunding(double current)
    {
        foreach (double step in FundingSteps)
        {
            if (step < current - 0.001)
            {
                return step;
            }
        }

        return 1.0;
    }

    public MapOverlay Overlay { get; private set; }
    private MapOverlay _lastOverlay = MapOverlay.Power;

    public void ToggleOverlay() => SetOverlay(Overlay == MapOverlay.Off ? _lastOverlay : MapOverlay.Off);

    public void CycleOverlay()
        => SetOverlay(MapOverlays.Next(Overlay));

    public void SetOverlay(MapOverlay overlay)
    {
        if (!Enum.IsDefined(overlay)) throw new ArgumentOutOfRangeException(nameof(overlay));
        Overlay = Game.Config.FullRules ? overlay : MapOverlay.Off;
        if (Overlay != MapOverlay.Off) _lastOverlay = Overlay;
        SetMessage(Game.Config.FullRules ? MapOverlays.Label(Overlay) : "Overlays need the full rules.");
        Changed?.Invoke();
    }

    public void ShowHealthReport() =>
        ShowPrompt("City health", CityReport.Health(Game), [new("Close", CancelPrompt)]);
}
