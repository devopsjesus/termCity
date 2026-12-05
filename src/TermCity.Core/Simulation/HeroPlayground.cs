using TermCity.Core.Util;
using TermCity.Core.World;
using System.Numerics;

namespace TermCity.Core.Simulation;

public static class HeroPlayground
{
    public static Pos QuaterniusHouseAnchor { get; } = new(32, 32);
    public static IReadOnlyList<CellRect> QuaterniusHousePlots { get; } =
        Array.AsReadOnly(new[] { new CellRect(32, 32, 15, 15), new CellRect(26, 50, 11, 11), new CellRect(37, 48, 13, 13) });

    public static CityGame CreateQuaterniusHouseTrial(int seed = 42, bool populated = false)
    {
        var game = Create(seed);
        game.CityName = "Quaternius Trial";
        var cottage = game.Map.Content.Buildings.Get("Cottage");
        var oldHouse = game.Map.BuildingFootprintAt(41, 32);
        foreach (var plot in QuaterniusHousePlots)
        {
            if (plot.Cells().Any(p => game.Map.BuildingAt(p.X, p.Y) is not null && !oldHouse.Contains(p)))
                throw new InvalidOperationException("The house variety trial overlaps an existing playground building.");
            game.Map.SetBuildingFootprint(cottage, plot);
        }
        if (populated)
        {
            int remaining = 100;
            foreach (var plot in QuaterniusHousePlots.Concat(
                from y in Enumerable.Range(0, 4)
                from x in Enumerable.Range(0, 8)
                select cottage.FootprintAt(28 + x * 7, 57 + y * 7)))
            {
                if (remaining == 0) break;
                bool trialPlot = QuaterniusHousePlots.Contains(plot);
                if (!trialPlot && plot.Cells().Any(p => game.Map.BuildingAt(p.X, p.Y) is not null)) continue;
                if (!trialPlot) game.Map.SetBuildingFootprint(cottage, plot);
                int people = Math.Min(remaining, cottage.Capacity);
                int adults = Math.Min(people, 4);
                game.Map.SetHousehold(plot.X, plot.Y, new Household((byte)adults, (byte)(people - adults), 0));
                remaining -= people;
            }
            if (remaining != 0) throw new InvalidOperationException("The house trial could not accommodate 100 residents.");
        }
        game.Touch();
        var hero = game.Hero!;
        var area = game.Map.BuildingFootprintAt(QuaterniusHouseAnchor.X, QuaterniusHouseAnchor.Y);
        hero.SetPosition(new(area.X + area.Width / 2f - 5f / 3, 0, area.Y + area.Height / 2f + 12));
        hero.RallyX = hero.X; hero.RallyZ = hero.Z;
        hero.Yaw = 0;
        hero.Grounded = true;
        var cleared = game.DebugRemoveGoblins();
        if (!cleared.Success) throw new InvalidOperationException(cleared.Message);
        return game;
    }

    public static CityGame CreateTopLadderCourse(int seed = 42)
    {
        var game = CreateLadderCourse(seed);
        var hero = game.Hero!;
        var link = game.Settlement!.HeroLadders(game)
            .OrderBy(ladder => Vector3.Distance(ladder.BottomLanding, hero.Position)).First();
        game.Settlement.EnemyList.Clear();
        hero.SetPosition(link.TopLanding - link.Outward * .35f);
        hero.Grounded = true;
        hero.Yaw = MathF.Atan2(-link.Outward.X, -link.Outward.Z);
        return game;
    }

    public static CityGame CreateRoofCourse(int seed = 42)
    {
        var game = Create(seed);
        var hero = game.Hero!;
        hero.SetPosition(new(35.8f, 0, 30));
        hero.RallyX = hero.X; hero.RallyZ = hero.Z;
        hero.Yaw = -MathF.PI / 2;
        return game;
    }

    public static CityGame CreateLadderCourse(int seed = 42)
    {
        var game = Create(seed);
        var settlement = game.Settlement!;
        var enemy = settlement.Enemies[0];
        var link = settlement.HeroLadders(game).Where(ladder =>
            ladder.Top.Y - ladder.Bottom.Y > HeroState.Height &&
            ladder.SupportsBody(HeroState.Radius, HeroState.Height) &&
            ladder.SupportsBody((float)enemy.CollisionRadius, WorldScale.Feet((float)enemy.HeightFeet)) &&
            Math.Abs(ladder.Bottom.Y - Rendering.TerrainSprite.Elevation(game.Map,
                (int)ladder.Bottom.X, (int)ladder.Bottom.Z)) < .3f)
            .OrderBy(ladder => Vector3.Distance(ladder.BottomLanding, game.Hero!.Position)).First();
        var start = link.BottomLanding + link.Outward * .8f;
        var hero = game.Hero!;
        hero.SetPosition(start);
        hero.RallyX = start.X; hero.RallyZ = start.Z;
        hero.Yaw = MathF.Atan2(link.Outward.X, link.Outward.Z);
        var spawn = start + link.Outward * 5;
        enemy.X = enemy.PreviousX = spawn.X; enemy.Y = enemy.PreviousY = spawn.Z;
        var wall = settlement.Walls.Single(w => w.Id == link.WallId);
        var cell = new Pos((int)spawn.X, (int)spawn.Z);
        enemy.Route = [cell];
        while (cell.X != wall.Cell.X)
        {
            cell = cell.Offset(Math.Sign(wall.Cell.X - cell.X), 0);
            enemy.Route.Add(cell);
        }
        while (cell.Y != wall.Cell.Y)
        {
            cell = cell.Offset(0, Math.Sign(wall.Cell.Y - cell.Y));
            enemy.Route.Add(cell);
        }
        game.Paused = true;
        return game;
    }

    public static IReadOnlyList<(Vector3 Center, Vector3 Size)> PracticeSteps { get; } =
        Array.AsReadOnly(Enumerable.Range(0, 8).Select(i =>
            (new Vector3(37 + i * 1.2f, (i + 1) * .25f, 30),
             new Vector3(1.2f, (i + 1) * .5f, 2)))
            .Concat(new[]
            {
                (new Vector3(48, .95f, 29), new Vector3(3, .2f, 3)),
                (new Vector3(46.65f, .45f, 29), new Vector3(.3f, .9f, 3)),
                (new Vector3(49.35f, .45f, 29), new Vector3(.3f, .9f, 3)),
            }).ToArray());

    public static CityGame Create(int seed = 42)
    {
        var game = CityGame.New(new GameConfig
        {
            Seed = seed, MapWidth = 128, MapHeight = 128, HeroPrototype = true, HeroPracticeCourse = true,
            StartingYear = 1226, FireIgnitionPerBuildingWeek = 0, RaidChancePerWeek = 0,
            OutbreakChancePerWeek = 0, FloodChancePerWeek = 0,
        });
        foreach (var cell in new CellRect(0, 0, 128, 128).Cells())
        {
            game.Map.ClearCell(cell.X, cell.Y);
            game.Map.SetRoad(cell.X, cell.Y, false);
            game.Map.SetTerrain(cell.X, cell.Y, game.Map.Content.Terrains.Base);
        }
        game.Touch();
        var result = game.FoundSettlement(new(24, 24, 64, 64), BaileyGateSide.Bottom);
        if (!result.Success) throw new InvalidOperationException("Hero playground founding failed: " + result.Message);
        var hero = game.Hero!;
        game.CityName = "Hero Playground";
        hero.X = hero.RallyX = 34.5f; hero.Z = hero.RallyZ = 35.5f; hero.Y = 0;
        hero.Yaw = MathF.PI;
        var cottage = game.Map.Content.Buildings.Get("Cottage");
        game.Map.SetBuildingFootprint(cottage, cottage.FootprintAt(41, 32));
        game.Map.SetFeature(44, 42, game.Map.Content.Features.Get(Features.DefaultFeatures.TreeName));
        foreach (var cell in new CellRect(55, 35, 6, 9).Cells())
        {
            game.Map.SetTerrain(cell.X, cell.Y, game.Map.Content.Terrains.Get(Terrain.DefaultTerrains.WaterName));
            game.Map.SetRiverWater(cell.X, cell.Y, true);
        }
        var road = game.Map.Content.Roads.Get("King's Road");
        for (int x = 52; x <= 64; x++) game.Map.SetRoad(x, 39, road);
        foreach (var cell in new CellRect(67, 35, 6, 8).Cells())
            game.Map.SetTerrain(cell.X, cell.Y, game.Map.Content.Terrains.Get(Terrain.DefaultTerrains.HillName));
        var state = game.Settlement!;
        state.WaveNumber = 1;
        state.OrcsIntroduced = true;
        game.HighestPopulation = 250;
        game.HighestMilestone = 250;
        state.NextWaveSeconds = 120;
        state.EnemyList.Add(new SiegeEnemy
        {
            Id = state.NextEnemyId++, Kind = SiegeEnemyKind.Orc, Tier = 2,
            X = 34.5, Y = 40.5, PreviousX = 34.5, PreviousY = 40.5,
            Health = SiegeEnemies.Orc.MaxHealth(2, 1), MaxHealth = SiegeEnemies.Orc.MaxHealth(2, 1), MotionInitialized = true,
            Route = Enumerable.Range(0, 11).Select(i => new Pos(34 - i, 40)).ToList(),
        });
        game.Speed = GameSpeed.Slow;
        game.Paused = true;
        game.Touch();
        return game;
    }
}
