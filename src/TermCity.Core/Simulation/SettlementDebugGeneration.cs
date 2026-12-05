using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed class DebugSettlementSiteUnavailableException(string message) : InvalidOperationException(message);

public static partial class SettlementDebugSetup
{
    public static (CityGame Game, Pos Target, int RegeneratedMaps) Create(GameConfig config, bool siege = false,
        BaileyGateSide gateSide = BaileyGateSide.Right, int? wallWidth = null, int? wallHeight = null,
        GameContent? content = null, DateTime? startingDate = null, CancellationToken cancellationToken = default,
        bool caveAdjacent = false, bool returningScout = false) =>
        Create(config, settings => CityGame.New(settings, content, startingDate), siege, gateSide,
            wallWidth, wallHeight, cancellationToken, caveAdjacent, returningScout);

    internal static (CityGame Game, Pos Target, int RegeneratedMaps) Create(GameConfig config,
        Func<GameConfig, CityGame> generate, bool siege = false, BaileyGateSide gateSide = BaileyGateSide.Right,
        int? wallWidth = null, int? wallHeight = null, CancellationToken cancellationToken = default,
        bool caveAdjacent = false, bool returningScout = false)
    {
        if (!CityGame.DebugToolsAvailable) throw new InvalidOperationException("Settlement presets require a Debug build.");
        if (config.Scenario != CityScenario.Random)
            throw new InvalidOperationException("Debug settlement regeneration requires a random map.");
        if (!Enum.IsDefined(gateSide)) throw new ArgumentOutOfRangeException(nameof(gateSide));
        if (returningScout)
        {
            config = config with { CaveScouting = true, PersistentEnemyCave = true };
            siege = caveAdjacent = true;
        }
        if (wallWidth is null && wallHeight is null) wallWidth = wallHeight = DefaultWallSize;
        int regenerated = 0;
        bool feasible = false;
        int seed = config.Seed;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var game = generate(config with { Seed = seed });
            cancellationToken.ThrowIfCancellationRequested();
            if (EnclosureSizeError(game, wallWidth, wallHeight) is { } sizeError)
                throw new InvalidOperationException(sizeError);
            double cheapest = game.Map.Content.Terrains.Where(terrain => terrain.Buildable)
                .Select(terrain => terrain.BuildCostModifier).DefaultIfEmpty(double.PositiveInfinity).Min();
            if (!double.IsFinite(cheapest))
                throw new InvalidOperationException("Debug settlements require registered buildable terrain.");
            double minimum = (2L * wallWidth!.Value + 2L * wallHeight!.Value - 4) * 20 +
                new[] { "Motte and Bailey", "Town Well", "Woodlot" }.Sum(name =>
                    Math.Round(game.Map.Content.Buildings.Get(name).Cost * cheapest));
            if (!game.Config.HallMaterialEconomy && game.Money < minimum)
                throw new InvalidOperationException($"The debug enclosure needs at least {minimum:N0} gold for its walls and starter buildings.");
            try
            {
                var target = Apply(game, siege, gateSide, wallWidth, wallHeight, caveAdjacent);
                if (returningScout)
                    target = StageReturningScout(game, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return (game, target, regenerated);
            }
            catch (DebugSettlementSiteUnavailableException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ((returningScout || config.HallMaterialEconomy) && regenerated >= 19)
                    throw new DebugSettlementSiteUnavailableException(
                        "Could not stage the debug siege on 20 consecutive maps. Try a different seed or smaller walls.");
                if (!feasible && !config.HallMaterialEconomy)
                {
                    VerifyPresetFeasible(config, game.Map.Content, siege, gateSide, wallWidth.Value, wallHeight.Value);
                    feasible = true;
                }
                regenerated++;
                seed = unchecked(seed + 1);
            }
        }
    }

    private static Pos StageReturningScout(CityGame game, CancellationToken cancellationToken)
    {
        var state = game.Settlement!;
        // Advance only the siege simulation; the city calendar and residents stay at their staged start.
        for (int step = 0; step < 450 && state.ScoutMissions.Count > 0; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state.Advance(game, SettlementState.StepSeconds);
            var mission = state.ScoutMissions.FirstOrDefault(m => m.Discovered && m.ScoutId.HasValue);
            if (mission is null) continue;
            var scout = state.Enemies.Single(enemy => enemy.Id == mission.ScoutId && enemy.Health > 0);
            game.Paused = true;
            return new((int)scout.X, (int)scout.Y);
        }
        throw new DebugSettlementSiteUnavailableException("No cave scout sighted the staged bailey on this map.");
    }

    private static void VerifyPresetFeasible(GameConfig config, GameContent content, bool siege,
        BaileyGateSide gateSide, int width, int height)
    {
        var probe = CityGame.New(config, content);
        foreach (int index in probe.Map.RoadCells.ToArray())
            probe.Map.SetRoad(index % probe.Map.Width, index / probe.Map.Width, false);
        var area = new CellRect(0, 0, Math.Min(probe.Map.Width, width + 18), Math.Min(probe.Map.Height, height + 18));
        foreach (var cell in area.Cells())
        {
            probe.Map.ClearCell(cell.X, cell.Y);
            probe.Map.SetTerrain(cell.X, cell.Y, content.Terrains.Base);
        }
        probe.Touch();
        try
        {
            Apply(probe, siege, gateSide, width, height);
        }
        catch (DebugSettlementSiteUnavailableException error)
        {
            throw new InvalidOperationException("The requested debug preset cannot fit even on clear land. " +
                "Choose larger walls or a map with sufficient room and gold.", error);
        }
    }
}
