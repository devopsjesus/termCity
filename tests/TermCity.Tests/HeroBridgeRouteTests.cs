using System.Numerics;
using TermCity.Core.Simulation;
using TermCity.Core.Terrain;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HeroBridgeRouteTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PlaygroundCommandCrossesOnlyThePhysicalDeckAndReplansNewlyPreparedWater(bool preparedInitially)
    {
        var (game, world) = Course(deck: true);
        var hero = game.Hero!;
        game.HeroCollision = preparedInitially ? world : BanksOnly();
        var result = game.CommandHero(new(64, 39));
        Assert.True(result.Success, result.Message);
        if (preparedInitially)
            Assert.All(hero.Route.Where(p => game.Map.IsRiver(p.X, p.Y)), p => Assert.Equal(39, p.Y));
        else
        {
            // A queued route may have used wider logical coverage before this packet was prepared.
            hero.Route = Enumerable.Range(51, 14).Select(x => new TermCity.Core.Util.Pos(x, 37))
                .Concat([new(64, 38), new(64, 39)]).ToArray();
            hero.RouteIndex = 0;
        }
        game.HeroCollision = world;
        bool crossed = false;
        for (int i = 0; i < 1200 && hero.RouteIndex < hero.Route.Length; i++)
        {
            game.Update(1.0 / 60);
            Assert.False(hero.Incapacitated);
            Assert.False(hero.IsWading);
            Assert.Equal(0, hero.WaterRescueSequence);
            if (hero.X >= 55 && hero.X < 61)
            {
                crossed = true;
                Assert.InRange(hero.Z, 39.2f, 39.8f);
                Assert.InRange(hero.Y, .1f, .14f);
            }
        }
        Assert.True(crossed);
        Assert.False(hero.RouteBridgeBlocked);
        Assert.Equal(hero.Route.Length, hero.RouteIndex);
        Assert.InRange(Vector2.Distance(new(hero.X, hero.Z), new(64.5f, 39.5f)), 0, .08f);
        Assert.True(hero.Grounded);
    }

    [Fact]
    public void MissingPhysicalBridgeStopsTheOrderAfterOneBoundedReplan()
    {
        var (game, world) = Course(deck: false);
        var hero = game.Hero!;
        game.HeroCollision = BanksOnly();
        Assert.True(game.CommandHero(new(64, 39)).Success);
        game.HeroCollision = world;
        for (int i = 0; i < 600 && !hero.RouteBridgeBlocked; i++) game.Update(1.0 / 60);
        Assert.True(hero.RouteBridgeBlocked);
        Assert.Empty(hero.Route);
        Assert.True(hero.X < 55);
        Assert.False(hero.Incapacitated);
        for (int i = 0; i < 120; i++) game.Update(1.0 / 60);
        Assert.Equal(30, hero.BlockedSeconds);
        Assert.Empty(hero.Route);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GradedDryApproachUsesTheRampInsteadOfTheUnclimbableHighSide(bool queuedRoute)
    {
        var (game, world) = Course(deck: true, graded: true);
        var hero = game.Hero!;
        game.HeroCollision = world;
        if (queuedRoute)
        {
            hero.SetPosition(new(54.49996f, 0, 37.5198f));
            hero.Route = [new(54, 38), new(54, 39), new(55, 39), new(56, 39), new(57, 39),
                new(58, 39), new(59, 39), new(60, 39), new(61, 39), new(62, 39), new(63, 39), new(64, 39)];
            hero.RouteIndex = 0;
        }
        else Assert.True(game.CommandHero(new(64, 39)).Success);
        bool crossed = false;
        for (int i = 0; i < 1800 && hero.RouteIndex < hero.Route.Length; i++)
        {
            game.Update(1.0 / 60);
            Assert.False(hero.Incapacitated);
            Assert.False(hero.IsWading);
            Assert.Equal(0, hero.WaterRescueSequence);
            Assert.True(hero.VelocityY <= 0, "A route must not invent a jump to bypass the road's high side.");
            if (hero.X >= 55 && hero.X < 61)
            {
                crossed = true;
                Assert.InRange(hero.Y, .29f, .31f);
            }
        }
        Assert.True(crossed);
        Assert.False(hero.RouteBridgeBlocked);
        Assert.Equal(hero.Route.Length, hero.RouteIndex);
        Assert.InRange(Vector2.Distance(new(hero.X, hero.Z), new(64.5f, 39.5f)), 0, .08f);
    }

    private static (CityGame Game, HeroCollisionWorld World) Course(bool deck, bool graded = false)
    {
        var game = HeroPlayground.Create();
        game.Settlement!.EnemyList.Clear();
        var water = game.Map.Content.Terrains.Get(DefaultTerrains.WaterName);
        if (!deck)
            for (int x = 55; x <= 60; x++)
                for (int z = 0; z < game.Map.Height; z++)
                {
                    game.Map.SetTerrain(x, z, water);
                    game.Map.SetRiverWater(x, z, true);
                }
        game.Touch();
        game.Paused = false; game.Speed = GameSpeed.Slow;
        game.Hero!.SetPosition(new(50.5f, 0, 37.5f));
        var boxes = new List<HeroCollisionBox>
        {
            new(new(27.5f, -.5f, 64), new(55, 1, 128), Quaternion.Identity),
            new(new(94.5f, -.5f, 64), new(67, 1, 128), Quaternion.Identity),
        };
        var triangles = new List<HeroCollisionTriangle>();
        if (deck)
        {
            boxes.Add(new(new(58, -.5f, 17.5f), new(6, 1, 35), Quaternion.Identity));
            boxes.Add(new(new(58, -.5f, 86), new(6, 1, 84), Quaternion.Identity));
            if (graded)
            {
                boxes.Add(new(new(58, .2f, 39.5f), new(7, .2f, 1.2f), Quaternion.Identity));
                boxes.Add(new(new(54.25f, .15f, 39.5f), new(.5f, .3f, 3), Quaternion.Identity));
                Ramp(51.5f, 54, 0, .3f, 38, 41);
                Ramp(61.5f, 64.5f, .3f, 0, 38.9f, 40.1f);
            }
            else boxes.Add(new(new(58, .02f, 39.5f), new(7, .2f, 1.2f), Quaternion.Identity));
        }
        return (game, new(new(new(0, -10, 0), new(128, 100, 128)), triangles, boxes, version: 2));

        void Ramp(float left, float right, float low, float high, float top, float bottom)
        {
            var a = new Vector3(left, low, top);
            var b = new Vector3(right, high, top);
            var c = new Vector3(right, high, bottom);
            var d = new Vector3(left, low, bottom);
            Quad(a, d, c, b);
            Quad(a, b, b with { Y = 0 }, a with { Y = 0 });
            Quad(d, d with { Y = 0 }, c with { Y = 0 }, c);
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            triangles.Add(new(a, b, c)); triangles.Add(new(a, c, d));
        }
    }

    private static HeroCollisionWorld BanksOnly() => new(new(new(0, -10, 0), new(55, 100, 128)),
        boxes: [new(new(27.5f, -.5f, 64), new(55, 1, 128), Quaternion.Identity)], version: 1);
}
