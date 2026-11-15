using System.Numerics;
using TermCity.Core.Persistence;
using TermCity.Core.Simulation;
using TermCity.Core.Terrain;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HeroRecoveryTests
{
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
