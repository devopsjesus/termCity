using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Tests;

public class GoblinCrowdTests
{
    private static CityGame Swarm(int tier = 1)
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 100, MapHeight = 80, StartingMoney = 100_000,
            FireIgnitionPerBuildingWeek = 0, RaidChancePerWeek = 0, FloodChancePerWeek = 0,
            OutbreakChancePerWeek = 0,
        }, rules: CityRules.Full);
        Assert.True(game.FoundSettlement(new(20, 25, 32, 32)).Success);
        game.HighestPopulation = tier == 5 ? 2_500 : 100;
        game.HighestMilestone = 100;
        Assert.True(game.Settlement!.SpawnWave(game, 120));
        return game;
    }

    private static void Spaced(SettlementState state, double fraction = 1)
    {
        for (int first = 0; first < state.Enemies.Count; first++)
            for (int last = first + 1; last < state.Enemies.Count; last++)
            {
                var a = state.Enemies[first];
                var b = state.Enemies[last];
                double ax = a.MotionInitialized ? a.PreviousX + (a.X - a.PreviousX) * fraction : a.X;
                double ay = a.MotionInitialized ? a.PreviousY + (a.Y - a.PreviousY) * fraction : a.Y;
                double bx = b.MotionInitialized ? b.PreviousX + (b.X - b.PreviousX) * fraction : b.X;
                double by = b.MotionInitialized ? b.PreviousY + (b.Y - b.PreviousY) * fraction : b.Y;
                double distance = Math.Sqrt(Math.Pow(ax - bx, 2) + Math.Pow(ay - by, 2));
                Assert.True(distance + 1e-7 >= a.CollisionRadius + b.CollisionRadius,
                    $"Enemies {a.Id}/{b.Id} overlap at blend {fraction}: distance {distance}, " +
                    $"required {a.CollisionRadius + b.CollisionRadius}.");
            }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void FullSwarmsStaySeparatedAtSpawnAndThroughoutInterpolatedMovement(int tier)
    {
        var game = Swarm(tier);
        var state = game.Settlement!;
        Assert.Equal(120, state.Enemies.Count);
        Assert.Equal(120, state.Enemies.Select(g => (g.X, g.Y)).Distinct().Count());
        Spaced(state);
        foreach (var wall in state.Walls) wall.IsTower = false;
        bool reachedWall = false;
        for (int step = 0; step < 80; step++)
        {
            game.Update(0.2);
            foreach (double fraction in new[] { 0d, 0.25, 0.5, 0.75, 1 }) Spaced(state, fraction);
            reachedWall |= state.Walls.Any(wall => wall.Health < wall.MaxHealth);
        }
        Assert.True(reachedWall);
    }

    [Fact]
    public void QueuedAttackersFindOpenWallFrontagesInsteadOfStandingBehindTheSameTarget()
    {
        var game = Swarm();
        var state = game.Settlement!;
        state.EnemyList.Clear();
        foreach (var wall in state.Walls) wall.IsTower = false;
        var target = new Pos(30, 25);
        for (int n = 0; n < 3; n++)
            state.EnemyList.Add(new SiegeEnemy
            {
                Id = n + 1, X = 30.5, Y = 24.5 - n, Health = 96, MaxHealth = 96, Tier = 1,
                Route = Enumerable.Range(0, n + 1).Select(i => new Pos(30, 24 - n + i)).Append(target).ToList(),
            });
        var attacked = new HashSet<int>();
        for (int n = 0; n < 140; n++)
        {
            state.Advance(game, 0.1);
            foreach (var unit in state.Enemies)
                if (unit.AttackCooldown > 0) attacked.Add(unit.Id);
            Spaced(state, 0.5);
            Spaced(state);
        }
        Assert.Equal(3, attacked.Count);
        Assert.Contains(state.Enemies, unit => unit.Route[^1] != target);
        var template = new SettlementState(state.Bounds, state.GateSide,
            spacedFoundingTowers: state.SpacedFoundingTowers);
        for (int n = 0; n < state.Walls.Count; n++) state.WallList[n].IsTower = template.Walls[n].IsTower;
        var copy = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        for (int n = 0; n < 10; n++)
        {
            state.Advance(game, 0.1);
            copy.Settlement!.Advance(copy, 0.1);
        }
        Assert.Equal(SaveGameStore.Serialize(game), SaveGameStore.Serialize(copy));
    }

    [Fact]
    public void RearGoblinsCannotStackOrAttackThroughTheFrontRank()
    {
        var game = Swarm();
        var state = game.Settlement!;
        state.EnemyList.Clear();
        foreach (var wall in state.Walls) wall.IsTower = false;
        var target = state.Walls.Single(wall => wall.Cell == new Pos(30, 25));
        SiegeEnemy Unit(int id, double y) => new()
        {
            Id = id, X = 30.5, Y = y, Health = 500, MaxHealth = 500, Tier = 1,
            Route = [new(30, 24), target.Cell],
        };
        var front = Unit(1, 24.5);
        var rear = Unit(2, 23.5);
        state.EnemyList.AddRange([front, rear]);
        state.Advance(game, .1);
        Spaced(state);
        Assert.Equal(target.MaxHealth - 6, target.Health);
        Assert.True(rear.Y < front.Y - 0.9);
        Assert.Equal(0, SiegeMotion.Enemy(state, rear).Attack);
    }

    [Theory]
    [InlineData(SiegeEnemyKind.Goblin)]
    [InlineData(SiegeEnemyKind.Orc)]
    [InlineData(SiegeEnemyKind.ArmoredGoblin)]
    public void CaveRaidRearRanksReachDistinctWallLanesWithoutOverlapping(SiegeEnemyKind kind)
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 192, MapHeight = 160, StartingMoney = 100_000, PersistentEnemyCave = true,
        }, rules: CityRules.Full);
        foreach (int i in game.Map.RoadCells.ToArray())
            game.Map.SetRoad(i % game.Map.Width, i / game.Map.Width, false);
        game.Touch();
        Assert.True(game.FoundSettlement(new(35, 40, 64, 64)).Success);
        game.Paused = false;
        game.SetFunding(TermCity.Core.Buildings.ServiceKind.Defence, 0);
        var state = game.Settlement!;
        var cave = Assert.IsType<SettlementCave>(state.Cave);
        state.WaveNumber = 1;
        state.NextWaveSeconds = 999;
        var wall = state.Walls.First(w => w.Cell.Y == state.Bounds.Y && !w.IsTower && !w.IsGate && !w.IsGateWing &&
            state.Walls.Where(t => t.IsTower).All(t => System.Numerics.Vector2.Distance(t.Center, w.Center) > 5) &&
            !cave.Reservation.Contains(w.Cell.Offset(0, -8)));
        foreach (var section in state.Walls)
        {
            section.MaxHealth = section.Health = 100_000;
            section.ArrowCooldown = section.DefenseCooldown = 999;
        }
        for (int n = 0; n < 3; n++)
        {
            int y = wall.Cell.Y - 3 - n * 2;
            state.EnemyList.Add(new SiegeEnemy
            {
                Id = state.NextEnemyId++, Kind = kind, Tier = 2,
                X = wall.Cell.X + .5, Y = y + .5, Health = 1000, MaxHealth = 1000,
                Route = Enumerable.Range(y, wall.Cell.Y - y + 1).Select(cy => new Pos(wall.Cell.X, cy)).ToList(),
            });
        }
        var attacking = new HashSet<int>();
        for (int tick = 0; tick < 300; tick++)
        {
            state.Advance(game, .1);
            foreach (var enemy in state.Enemies)
                if (enemy.OrcAttacking || enemy.AttackCooldown > 0) attacking.Add(enemy.Id);
            Spaced(state, .5);
            Spaced(state);
        }
        Assert.True(attacking.Count == 3, $"Attackers={string.Join(",", attacking)}; " +
            string.Join("; ", state.Enemies.Select(enemy =>
                $"{enemy.Id}@{enemy.X:F3},{enemy.Y:F3} next={enemy.Route[enemy.RouteIndex]} target={state.AttackableWall(enemy)?.Cell}")));
        Assert.True(state.Enemies.Select(enemy => enemy.Route[^1]).Distinct().Count() >= 2);
    }

    [Fact]
    public void SavesRemainDeterministicAndOldStackedAttackersAreSafelySeparatedOnLoad()
    {
        var game = Swarm();
        var state = game.Settlement!;
        var first = state.EnemyList[0];
        var second = state.EnemyList[1];
        second.X = first.X;
        second.Y = first.Y;
        second.Route = new(first.Route);
        second.RouteIndex = first.RouteIndex;
        int count = state.Enemies.Count;
        ulong random = game.Rng.State;
        var migrated = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.Equal(count, migrated.Settlement!.Enemies.Count);
        Assert.Equal(random, migrated.Rng.State);
        Spaced(migrated.Settlement);
        string saved = SaveGameStore.Serialize(migrated);
        var copy = SaveGameStore.Deserialize(saved);
        Assert.Equal(saved, SaveGameStore.Serialize(copy));
        for (int n = 0; n < 30; n++) { migrated.Update(0.2); copy.Update(0.2); }
        Assert.Equal(SaveGameStore.Serialize(migrated), SaveGameStore.Serialize(copy));
        Spaced(migrated.Settlement);
    }

    [Fact]
    public void ForcedSwarmWithoutEnoughPhysicalSpaceFailsWithoutReplacingTheCurrentWave()
    {
        if (!CityGame.DebugToolsAvailable) return;
        var game = Swarm();
        Assert.True(game.DebugRemoveGoblins().Success);
        var state = game.Settlement!;
        var water = game.Map.Content.Terrains.Get("Water");
        for (int y = 0; y < game.Map.Height; y++)
            for (int x = 0; x < game.Map.Width; x++)
                if (!state.Bounds.Contains(new(x, y)) && (x != 30 || y is not (23 or 24)))
                    game.Map.SetTerrain(x, y, water);
        game.Touch();
        string saved = SaveGameStore.Serialize(game);
        Assert.False(game.DebugStartSiegeWave(3).Success);
        Assert.Equal(saved, SaveGameStore.Serialize(game));
    }
}
