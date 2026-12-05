using TermCity.Core.Buildings;
using TermCity.Core.Simulation;
using TermCity.Core.Util;

namespace TermCity.Core.Session;

public sealed partial class GameSession
{
    private Pos? _settlementAnchor;
    private bool _defenseFacingChosen;
    private int _defenseFacing = 1;
    public BaileyGateSide SettlementGateSide { get; set; } = BaileyGateSide.Right;
    public (Pos Cell, WallDefenseKind Kind)? ActiveWallDefenseGuide
    {
        get
        {
            if (!HasCursor || Game.Settlement is not { } siege || SelectedWallComponent is not { } wall) return null;
            if (Preview is { Kind: PlacementKind.WallDefense } preview) return (wall.Cell, preview.Defense);
            if (FixedPlacementToolActive || Selection is null || Selection != BlockAt(Cursor) || Anchor is not null)
                return null;
            var owner = wall.IsGateWing ? siege.Walls.First(part => part.Id == wall.SectionId) : wall;
            return owner.Health > 0 && (owner.Defense != WallDefenseKind.None || owner.IsTower)
                ? (owner.Cell, owner.Defense) : null;
        }
    }

    public void BeginSettlementPlacement()
    {
        if (Game.Settlement is not null)
        {
            SetMessage("A bailey is already founded. Use Garrison to mount defenses, repair or upgrade its walls.", MessageKind.Error);
            return;
        }
        var hall = Game.Map.Content.Buildings.FirstOrDefault(b => b.Name == "Motte and Bailey");
        if (hall is null)
        {
            SetMessage("Motte and Bailey is not registered in this world's building catalog.", MessageKind.Error);
            return;
        }
        if (BuildingPurchaseError(hall) is { } error)
        {
            SetMessage(error, MessageKind.Error);
            return;
        }
        _previewMenu = CaptureMenu() ?? _selectedMenu;
        HasCursor = true;
        Anchor = null;
        Selection = null;
        _settlementAnchor = null;
        RefreshSettlementPlacement();
    }

    private void MoveSettlementPlacement(Pos position)
    {
        Cursor = Clamp(position);
        RefreshSettlementPlacement();
        FollowCursor();
    }

    public bool ResetSettlementPlacementCorner()
    {
        if (!SettlementToolActive || _settlementAnchor is null) return false;
        _settlementAnchor = null;
        Anchor = null;
        Selection = null;
        _selectionOrigin = null;
        RefreshSettlementPlacement();
        SelectionChanged?.Invoke();
        return true;
    }

    private void RefreshSettlementPlacement()
    {
        var bounds = CellRect.FromCorners(_settlementAnchor ?? Cursor, Cursor);
        var walls = bounds.Cells().Where(p =>
            p.X == bounds.X || p.X == bounds.Right || p.Y == bounds.Y || p.Y == bounds.Bottom).ToHashSet();
        bool valid = _settlementAnchor is not null && Game.SettlementPlacementError(bounds, SettlementGateSide) is null;
        Preview = new(PlacementKind.Settlement, bounds, Game.QuoteSettlement(bounds, SettlementGateSide), "Motte and Bailey enclosure",
            Cells: walls, ValidCells: valid ? walls : []);
        Changed?.Invoke();
    }

    public string? WallDefensePurchaseError(WallDefenseKind kind)
    {
        var definition = WallDefenses.Get(kind);
        if (Game.Settlement is null) return "Found a Motte and Bailey before mounting defenses.";
        if (Game.Config.HallMaterialEconomy)
            return Game.ProgressionGateError(definition.RequiredPopulation) ??
                Game.CatalogFundingError(definition.Cost, definition.Name);
        if (Math.Max(Game.HighestPopulation, Game.HighestMilestone) < definition.RequiredPopulation)
            return $"{definition.Name} unlocks at {definition.RequiredPopulation:N0} souls.";
        return Game.Money < definition.Cost ? $"{definition.Name} costs {Fmt.Money(definition.Cost)}." : null;
    }

    public ActionResult UpgradeWalls() => Execute(Game.UpgradeSettlementWalls);
    public ActionResult RepairWalls() => Execute(Game.RepairSettlementWalls);

    public void PreviewWallDefense(WallDefenseKind kind)
    {
        _defenseFacingChosen = false;
        if (WallDefensePurchaseError(kind) is { } error)
        {
            SetMessage(error, MessageKind.Error);
            return;
        }
        _previewMenu = CaptureMenu() ?? _selectedMenu;
        HasCursor = true;
        Anchor = null;
        Selection = null;
        RefreshWallDefensePlacement(kind);
    }

    private void MoveWallDefensePlacement(Pos position)
    {
        Cursor = Clamp(position);
        RefreshWallDefensePlacement(Preview!.Defense);
        FollowCursor();
    }

    private void RefreshWallDefensePlacement(WallDefenseKind kind)
    {
        if (!_defenseFacingChosen && SelectedWallComponent is { Start: not null } wall)
        {
            var normal = new System.Numerics.Vector2(-wall.Tangent.Y, wall.Tangent.X);
            _defenseFacing = Game.Settlement!.WallNetwork.Contains(wall.Center + normal) ? -1 : 1;
        }
        var definition = WallDefenses.Get(kind);
        var cells = new HashSet<Pos> { Cursor };
        bool valid = Game.WallDefensePlacementError(Cursor, kind, SelectedWallComponent?.Id) is null;
        Preview = new(PlacementKind.WallDefense, CellRect.Single(Cursor),
            new(valid ? 1 : 0, definition.Cost, valid ? 0 : 1), definition.Name,
            Cells: cells, ValidCells: valid ? cells : [], Defense: kind, Rotation: _defenseFacing < 0 ? 2 : 0);
        Changed?.Invoke();
    }

    public void FlipWallDefenseFacing()
    {
        if (!WallDefenseToolActive || SelectedWallComponent?.Start is null) return;
        _defenseFacingChosen = true;
        _defenseFacing = -_defenseFacing;
        RefreshWallDefensePlacement(Preview!.Defense);
    }

    public string? WallStatus(Pos cell)
    {
        var wall = cell == Cursor ? SelectedWallComponent : Game.Settlement?.Walls.FirstOrDefault(w => w.Cell == cell);
        if (wall is null) return null;
        string name = wall.IsGate ? "Gate" : wall.IsTower ? "Arrow tower" :
            wall.Start is not null ? $"Wall ({wall.Length:0.##} cells)" : $"Wall ({wall.SectionLength} cells)";
        return $"{name}: {wall.Health:0}/{wall.MaxHealth:0} health; {Game.Settlement!.MaterialFor(wall)}" +
            (Game.Settlement.UpgradeTargetMaterial is { } target ? $"; upgrading to {target}: {Game.Settlement.OverallUpgradeProgress:P0}" : "") +
            (wall.Defense == WallDefenseKind.None ? wall.IsTower ? "; arrows 24 damage / 2s; maximum reach 10, obstruction applies" : "" :
                $"; {WallDefenses.Get(wall.Defense).Name}: {WallDefenses.Get(wall.Defense).Damage} damage / " +
                $"{WallDefenses.Get(wall.Defense).ReloadSeconds}s; " +
                (wall.Defense is WallDefenseKind.OilCauldron or WallDefenseKind.Rocks ? "station footprint" : "maximum reach; obstruction applies"));
    }

    public void ShowGarrisonMenu()
    {
        var choices = new List<SessionChoice>
        {
            new("Motte and Bailey enclosure", () =>
            {
                BeginSettlementPlacement();
                if (SettlementToolActive) ClosePrompt();
            }, ["Found", Game.Config.HallMaterialEconomy ? "Two corners; keep the hall, gate and repair approaches clear." : Game.Config.StandardHousingPilot
                ? "Two corners; 64x64 is comfortable. Smaller sites must fit starters, two full-size home plots and clear access."
                : "Two corners; automatic walls, towers, gate, homes and jobs"]),
        };
        choices.Add(new("Extend walls", () => { BeginWallPlacement(); if (WallToolActive) ClosePrompt(); },
            ["Draw", "Connected straight runs at any angle; closed, connected districts can attract settlers"]));
        choices.Add(new("Insert gate", () => { BeginWallPlacement(PlacementKind.Gate); if (WallToolActive) ClosePrompt(); },
            ["Gate", "Explicit road crossing; rotate to match the wall direction"]));
        choices.Add(new("Remove wall section", () => { BeginWallPlacement(PlacementKind.RemoveWall); if (WallToolActive) ClosePrompt(); },
            ["Remove", "Preview and confirm; existing residents remain"]));
        foreach (var kind in Enum.GetValues<WallDefenseKind>().Where(k => k != WallDefenseKind.None))
        {
            var definition = WallDefenses.Get(kind);
            bool unlocked = Game.ProgressionGateError(definition.RequiredPopulation) is null;
            choices.Add(new(definition.Name, () =>
            {
                PreviewWallDefense(kind);
                if (WallDefenseToolActive) ClosePrompt();
            }, [Game.CatalogPrice(definition.Cost), unlocked
                ? $"Damage {definition.Damage}; reload {definition.ReloadSeconds}s; maximum reach {definition.MinimumRange}-{definition.Range}"
                : Game.ProgressionGateError(definition.RequiredPopulation)!],
                ChoiceHelpContent.WallDefense(kind)));
        }
        choices.Add(new("Upgrade all walls", () => UpgradeWalls(),
            ["Upgrade", Game.Config.HallMaterialEconomy ? "Stone at hall tier 3; reinforced stone at tier 5" : "Wood -> stone (250) -> iron-reinforced stone (1,000 souls)"]));
        choices.Add(new("Repair all walls", () => RepairWalls(),
            ["Repair", Game.Config.HallMaterialEconomy ? "Restore walls, towers and gates with materials" : "Restore damaged walls, towers and gate for gold"]));
        foreach (var building in Game.Map.Content.Buildings.Where(b =>
            b.PlayerPlaceable && b.Service == ServiceKind.Defence && b.Name != "Motte and Bailey"))
            choices.Add(new(building.Name, () =>
            {
                PreviewBuilding(building);
                if (BuildingToolActive) ClosePrompt();
            }, [Game.CatalogPrice(building.Cost), Game.Config.HallMaterialEconomy ? CityProgression.BuildingLock(Game, building) : SettlementState.RosterCapacity(building) > 0
                ? $"{SettlementState.RosterCapacity(building)} defenders; unlock {CityProgression.RequiredPopulation(building):N0} souls"
                : $"Lord's seat; unlock {CityProgression.RequiredPopulation(building):N0} souls"]));
        choices.Add(new("Back", CancelPrompt, ["", "Return"]));
        var settlement = Game.Settlement;
        string status = settlement is null ? "Found a rectangular bailey on open land. No roads or manual zoning are required."
            : $"{settlement.Material} walls; {settlement.WallSections.Count(w => w.Health > 0)}/{settlement.WallSections.Count()} sections intact. " +
                (settlement.UpgradeTargetMaterial is { } target ? $"Upgrading to {target}: {settlement.OverallUpgradeProgress:P0}. " : "") +
                $"Wave {settlement.WaveNumber}; {settlement.Enemies.Count(g => g.Kind == SiegeEnemyKind.Goblin)} goblins, " +
                $"{settlement.Enemies.Count(g => g.Kind == SiegeEnemyKind.Orc)} Orcs; {settlement.Defenders.Count} defenders; " +
                $"{settlement.QueuedEnemyCount} still in the cave; next wave in {settlement.NextWaveSeconds:0}s." +
                (settlement.Cave is { } cave ? $" Known cave at {cave.Mouth.X}, {cave.Mouth.Y}." : "") +
                (settlement.CaveExitBlocked ? " Cave exit blocked: assault deferred, not relocated." : "");
        ShowPrompt("Garrison", status + (Game.Config.HallMaterialEconomy
            ? "\nRepairs spend materials. Hall upgrades unlock additional defenses."
            : "\nTowers and troops fight automatically. Repairs continue during combat; gold repairs are immediate. " +
              "Recruit at 100 souls; Orcs appear from 250. Click/Shift-click defenders, right-click to command."),
            choices, columns: ["COMPONENT", "COST / ACTION", "CAPABILITY"]);
    }

    public void ShowWallStatus(Pos cell)
    {
        ShowPrompt("Wall inspection", WallStatus(cell) ?? "No wall at this cell.",
            [new("Garrison", ShowGarrisonMenu), new("Back", CancelPrompt)]);
    }
}
