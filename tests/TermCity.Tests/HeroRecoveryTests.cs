using System.Numerics;
using TermCity.Core.Persistence;
using System.Text.Json.Nodes;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Terrain;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HeroRecoveryTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(1, false)]
    [InlineData(3, false)]
    public void RotatedHallRecoveryUsesStepsOnlyWithClearApproach(int rotation, bool clearApproach)
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        var area = game.Map.BuildingFootprints.Values.Single(p => game.Map.BuildingAt(p.X, p.Y)!.Name == "Motte and Bailey");
        var hallType = game.Map.BuildingAt(area.X, area.Y)!;
        game.Map.BuildingRotations[game.Map.Index(area.X, area.Y)] = rotation;
        var entrance = HallEntranceLayout.ForBuilding(game.Map, area, hallType);
        if (clearApproach)
        {
            // The founded layout reserves +X; rotating this fixture can otherwise face its well or woodlot.
            foreach (var cell in entrance.Clearance.Cells().Where(cell =>
                game.Map.BuildingAt(cell.X, cell.Y) is { Name: not "Motte and Bailey" }).ToArray())
                game.Map.SetBuilding(cell.X, cell.Y, null);
            game.Touch();
            Assert.All(entrance.Clearance.Cells(), cell =>
                Assert.True(game.Map.BuildingAt(cell.X, cell.Y) is null or { Name: "Motte and Bailey" },
                    $"Rotation {rotation} clearance cell {cell} contains {game.Map.BuildingAt(cell.X, cell.Y)?.Name}."));
        }
        else
            Assert.Contains(entrance.Clearance.Cells(), cell =>
                game.Map.BuildingAt(cell.X, cell.Y) is { Name: not "Motte and Bailey" });
        float scale = BuildingEntranceLayout.ModelScale(hallType, area, rotation);
        int modelWidth = (int)((rotation % 2 == 0 ? area.Width : area.Height) / scale);
        int modelDepth = (int)((rotation % 2 == 0 ? area.Height : area.Width) / scale);
        var body = BuildingEntranceLayout.Body(modelWidth, modelDepth, hallType.Level);
        var hall = HallArtwork.Layout(body.Width, body.Depth, scale);
        var center = BuildingEntranceLayout.Center(game.Map, area, hallType);
        var steps = HallEntranceLayout.Steps(hall, scale).Select(step =>
        {
            var offset = BuildingEntranceLayout.Rotate(new(step.Center.X, step.Center.Z), rotation) * scale;
            return new HeroCollisionBox(center + new Vector3(offset.X, step.Center.Y * scale, offset.Y),
                step.Size * scale, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -rotation * MathF.PI / 2));
        });
        game.HeroCollision = new(HeroMovementTests.Floor().Bounds,
            boxes: steps.Prepend(new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity)));
        Assert.True(game.HeroCollision.Contains(entrance.Feet, HeroState.Radius, HeroState.Height));
        if (clearApproach)
        {
            Assert.True(game.HeroCollision.TryGround(entrance.Feet + Vector3.UnitY * .05f, .2f, out var ground, out var normal),
                $"Missing actual step support at {entrance.Feet}.");
            Assert.True(game.HeroCollision.Contains(ground, HeroState.Radius, HeroState.Height),
                $"Returned step support {ground} is not body-clear; expected {entrance.Feet}, normal {normal}.");
        }
        hero.Health = 0; hero.RecoverySeconds = 0;
        game.Update(1d / 60);
        Assert.False(hero.Incapacitated);
        if (clearApproach)
            Assert.InRange(Vector3.Distance(entrance.Feet, hero.Position), 0, .001f);
        else
        {
            Assert.NotEqual(entrance.Feet, hero.Position);
            Assert.Null(game.Map.BuildingAt((int)hero.X, (int)hero.Z));
            Assert.True(game.HeroCollision.Contains(hero.Position, HeroState.Radius, HeroState.Height));
            Assert.True(Vector2.Dot(new(hero.X - entrance.Feet.X, hero.Z - entrance.Feet.Z), entrance.Outward) >= 0);
        }
        Assert.Equal(entrance.Feet.Y, hero.RallyY);
        Assert.Equal(entrance.Outward.X, -MathF.Sin(hero.Yaw), 5);
        Assert.Equal(entrance.Outward.Y, -MathF.Cos(hero.Yaw), 5);
    }

    [Fact]
    public void DeepWaterRescueUsesLastBankIsNonlethalAndReportsActualPenalty()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        hero.SetPosition(new(35.5f, 0, 40.5f));
        game.ApplyHeroInput(new(1, 0, 0, 0, HeroButtons.None), true, HeroMovementTests.Floor());
        game.Update(1d / 60);
        Assert.True(hero.HasSafeBank);
        var bank = hero.Position;
        FloodPatch(game, 60, 60);
        hero.SetPosition(new(62.5f, -.04f, 62.5f));
        hero.Health = 9; hero.Stamina = 40; hero.VelocityY = -30; hero.Grounded = false;
        game.ApplyHeroInput(new(2, 0, 0, 0, HeroButtons.None), true, WetPacket(hero.Position));
        game.Update(1d / 60);
        Assert.True(hero.WaterRescuePending);
        Assert.Equal(1, hero.Health);
        Assert.False(hero.Incapacitated);
        Assert.Equal(0, hero.RecoverySeconds);
        Assert.Equal(1, hero.WaterRescueSequence);
        Assert.Equal(bank + Vector3.UnitY * .05f, hero.WaterRescueCollisionFocus);
        Assert.Contains(game.Events, e => e.Bad && e.Message.Contains("8 health") &&
            e.Message.Contains("25 stamina") && e.Message.Contains("awaiting a safe bank"));
        game.HeroCollision = HeroMovementTests.Floor();
        game.Update(1d / 60);
        Assert.False(hero.WaterRescuePending);
        Assert.Equal(bank, hero.Position);
        Assert.True(hero.Grounded);
        Assert.Equal(1, hero.Health);
        Assert.Equal(1, hero.WaterRescueSequence);
        Assert.Contains(game.Events, e => !e.Bad && e.Message.Contains("rescued to safe dry ground"));
    }

    [Fact]
    public void PendingRescueSurvivesSaveSnapshotAndBlockedBankWithoutRepeatedPenalty()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        hero.SetPosition(new(35.5f, 0, 40.5f));
        game.ApplyHeroInput(new(1, 0, 0, 0, HeroButtons.None), true, HeroMovementTests.Floor());
        game.Update(1d / 60);
        var bank = hero.Position;
        FloodPatch(game, 60, 60);
        hero.SetPosition(new(62.5f, -.04f, 62.5f));
        game.ApplyHeroInput(new(2, 0, 0, 0, HeroButtons.None), true, WetPacket(hero.Position));
        game.Update(1d / 60);
        var health = hero.Health;
        var stamina = hero.Stamina;
        var snapshot = game.CreateSimulationSnapshot();
        Assert.True(snapshot.Hero!.WaterRescuePending);
        Assert.Equal(hero.WaterRescueCollisionFocus, snapshot.Hero.WaterRescueCollisionFocus);
        snapshot.Hero.SafeBankX += 1;
        Assert.Equal(bank.X, hero.SafeBankX);
        snapshot.Hero.SafeBankX -= 1;
        game.PublishSimulationSnapshot(snapshot, [], copyMap: false);
        Assert.Same(hero, game.Hero);
        Assert.True(hero.WaterRescuePending);
        var saved = SaveGameStore.Serialize(game);
        var loaded = SaveGameStore.Deserialize(saved);
        var recovered = loaded.Hero!;
        Assert.Equal(hero.WaterRescueCollisionFocus, recovered.WaterRescueCollisionFocus);
        loaded.HeroCollision = new(HeroMovementTests.Floor().Bounds,
            boxes: [new(new(64, 5, 64), new(128, 10, 128), Quaternion.Identity)]);
        for (int i = 0; i < 120; i++) loaded.Update(1d / 60);
        Assert.True(recovered.WaterRescuePending);
        Assert.True(recovered.GeometryBlocked);
        Assert.True(recovered.WaterRescueBlocked);
        Assert.Single(loaded.Events, e => e.Message.Contains("Founder rescue blocked"));
        var blockedSave = SaveGameStore.Deserialize(SaveGameStore.Serialize(loaded));
        Assert.True(blockedSave.Hero!.WaterRescueBlocked);
        Assert.Equal(health, recovered.Health);
        Assert.Equal(stamina, recovered.Stamina);
        Assert.Equal(1, recovered.WaterRescueSequence);
        loaded.HeroCollision = HeroMovementTests.Floor();
        loaded.Update(1d / 60);
        Assert.Equal(bank, recovered.Position);
        Assert.False(recovered.WaterRescuePending);
        Assert.False(recovered.WaterRescueBlocked);
        var json = JsonNode.Parse(saved)!;
        json["Hero"]!["SafeBankX"] = -1;
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
    }

    [Fact]
    public void OccupiedStepsRecoverToNearestSupportedPointInFront()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        var area = game.Map.BuildingFootprints.Values.Single(p => game.Map.BuildingAt(p.X, p.Y)!.Name == "Motte and Bailey");
        var entrance = HallEntranceLayout.ForBuilding(game.Map, area, game.Map.BuildingAt(area.X, area.Y)!);
        var boxes = new List<HeroCollisionBox>
        {
            new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity),
            new(hero.Position + Vector3.UnitY * .5f, new(1, 1, 1), Quaternion.Identity),
        };
        hero.Health = 0; hero.RecoverySeconds = 0;
        game.HeroCollision = new(HeroMovementTests.Floor().Bounds, boxes: boxes);
        game.Update(1d / 60);
        Assert.False(hero.Incapacitated);
        Assert.NotEqual(entrance.Feet, hero.Position);
        Assert.True(Vector2.Dot(new(hero.X - entrance.Feet.X, hero.Z - entrance.Feet.Z), entrance.Outward) >= 0);
        Assert.Null(game.Map.BuildingAt((int)hero.X, (int)hero.Z));
        Assert.True(game.HeroCollision.Contains(hero.Position, HeroState.Radius, HeroState.Height));
    }

    private static void FloodPatch(CityGame game, int x, int z)
    {
        var water = game.Map.Content.Terrains.Get(DefaultTerrains.WaterName);
        for (int dz = 0; dz < 5; dz++)
            for (int dx = 0; dx < 5; dx++) game.Map.SetTerrain(x + dx, z + dz, water);
        game.Touch();
    }

    private static HeroCollisionWorld WetPacket(Vector3 focus) => new(
        new(new(focus.X - 4, -10, focus.Z - 4), new(focus.X + 4, 100, focus.Z + 4)),
        boxes: [new(new(64, -.54f, 64), new(128, 1, 128), Quaternion.Identity)]);

    [Fact]
    public void DistantSafeRecoveryWaitsForItsOwnCollisionPacketAndSurvivesLoad()
    {
        var game = HeroPrototypeTests.Founded();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        var hero = game.Hero!;
        var rally = new Vector2(hero.RallyX, hero.RallyZ);
        var safe = new TermCity.Core.Util.Pos(game.Settlement!.Bounds.Right - 5, game.Settlement.Bounds.Bottom - 5);
        var dry = game.Map.TerrainAt(safe.X, safe.Y);
        var water = game.Map.Content.Terrains.Get(DefaultTerrains.WaterName);
        foreach (var cell in game.Settlement.Bounds.Cells()) game.Map.SetTerrain(cell.X, cell.Y, water);
        foreach (var gate in game.Settlement.Walls.Where(w => w.IsGate))
        {
            game.Map.SetTerrain(gate.Cell.X, gate.Cell.Y, dry);
            game.Map.SetFeature(gate.Cell.X, gate.Cell.Y,
                game.Map.Content.Features.Get(TermCity.Core.Features.DefaultFeatures.TreeName));
        }
        game.Map.SetTerrain(safe.X, safe.Y, dry);
        game.Touch();
        hero.Health = 0; hero.RecoverySeconds = 0;
        game.HeroCollision = Packet(new(hero.RallyX, 0, hero.RallyZ));
        for (int i = 0; i < 1200 && hero.RecoveryProbe != safe; i++) game.Update(1.0 / 60);
        Assert.True(hero.Incapacitated);
        Assert.Equal(safe, hero.RecoveryProbe);
        Assert.Equal(new Vector3(safe.X + .5f, .05f, safe.Y + .5f), hero.RecoveryCollisionFocus);
        Assert.Equal(rally, new Vector2(hero.RallyX, hero.RallyZ));
        var focus = hero.RecoveryCollisionFocus;
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        hero = loaded.Hero!;
        Assert.Equal(focus, hero.RecoveryCollisionFocus);
        Assert.Equal(game.Hero!.RecoverySearchIndex, hero.RecoverySearchIndex);
        loaded.HeroCollision = Packet(focus, ready: false);
        for (int i = 0; i < 61; i++) loaded.Update(1.0 / 60);
        Assert.True(hero.Incapacitated);
        Assert.Equal(focus, hero.RecoveryCollisionFocus);
        loaded.HeroCollision = Packet(focus);
        for (int i = 0; i < 61 && hero.Incapacitated; i++) loaded.Update(1.0 / 60);
        Assert.False(hero.Incapacitated);
        Assert.Equal(safe.X + .5f, hero.X);
        Assert.Equal(safe.Y + .5f, hero.Z);
        Assert.True(hero.Grounded);
        Assert.Null(hero.RecoveryProbe);
        Assert.Equal(rally, new Vector2(hero.RallyX, hero.RallyZ));
    }

    private static HeroCollisionWorld Packet(Vector3 focus, bool ready = true) => new(
        new(new(focus.X - 4, -10, focus.Z - 4), new(focus.X + 4, 100, focus.Z + 4)),
        boxes: [new(new(64, -.5f, 64), new(128, 1, 128), Quaternion.Identity)], ready: ready);
}
