using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public readonly record struct LadderLink(int WallId, int Slot, Vector3 Bottom, Vector3 Top,
    Vector3 BottomLanding, Vector3 TopLanding, Vector3 Outward, float Width, int TopologyVersion, int? LowerWallId)
{
    public Vector3 Facing => -Outward;
    public Vector3 At(float progress) => Vector3.Lerp(Bottom, Top, Math.Clamp(progress, 0, 1));
    public Vector3 At(float progress, float radius)
    {
        if (!float.IsFinite(radius) || radius <= 0) throw new ArgumentOutOfRangeException(nameof(radius));
        // Clear the overhanging walk floor and the circumscribed collision hull, not only the body radius.
        float offset = Math.Max(0, radius * 1.02f + .005f -
            (WallDamageLayout.LadderWallOffset + WallDamageLayout.LadderClimberOffset - WallDamageLayout.WalkFloorOverhang));
        return At(progress) + Outward * offset;
    }
    public bool SupportsBody(float radius, float height) =>
        float.IsFinite(radius) && float.IsFinite(height) && radius > 0 && height > 0 &&
        radius * 2 <= Width && height <= WorldScale.HumanHeight * 1.25f;
}

public sealed partial class SettlementState
{
    private IReadOnlyList<LadderLink> _heroLadders = Array.Empty<LadderLink>();
    private int _heroLadderTopology = -1, _heroLadderNavigation = -1, _heroLadderTerrain = -1;

    public IReadOnlyList<LadderLink> HeroLadders(CityGame game)
    {
        if (_heroLadderTopology == TopologyRevision && _heroLadderNavigation == game.Map.NavigationVersion &&
            _heroLadderTerrain == game.Map.TerrainVersion) return _heroLadders;
        var links = new List<LadderLink>();
        foreach (var tower in Walls.Where(w => w.IsTower && w.Health > 0).OrderBy(w => w.Id))
        {
            float top = TerrainSprite.Elevation(game.Map, tower.Cell.X, tower.Cell.Y) +
                WallDamageLayout.ActorWalkHeight(tower, game.Map);
            if (WallDamageLayout.HasAccessLadder(tower) && GroundLadder(tower) is { } access)
            {
                var axis = access.Position + access.Inward * (WallDamageLayout.LadderClimberOffset + .08f);
                float bottom = TerrainSprite.Elevation(game.Map, (int)axis.X, (int)axis.Y);
                if (game.Map.InBounds((int)axis.X, (int)axis.Y) &&
                    game.Map.TerrainAt((int)axis.X, (int)axis.Y).Buildable &&
                    game.Map.BuildingAt((int)axis.X, (int)axis.Y) is null &&
                    LadderCorridorClear(tower, axis, HeroState.Radius + .04f))
                    Add(0, axis, access.Inward, bottom, null);
            }
            foreach (var ladder in TowerWalkwayLadders(tower))
            {
                var axis = ladder.Position + ladder.Direction * (WallDamageLayout.LadderClimberOffset + .08f);
                float bottom = WallDamageLayout.GroundHeight(ladder.Walkway, game.Map) +
                    WallDamageLayout.WalkHeight(ladder.Walkway);
                Add(ladder.Walkway.Id, axis, ladder.Direction, bottom, ladder.Walkway.Id);
            }

            void Add(int slot, Vector2 axis, Vector2 normal, float bottom, int? lower)
            {
                if (top <= bottom + .1f) return;
                var outward = new Vector3(normal.X, 0, normal.Y);
                var low = new Vector3(axis.X, bottom + .001f, axis.Y);
                var high = new Vector3(axis.X, top + .001f, axis.Y);
                // Clear the tower face and put the whole body beyond the lip, not its center alone.
                var upperLanding = high - outward * (WallDamageLayout.LadderWallOffset +
                    WallDamageLayout.LadderClimberOffset + .08f + .7f);
                float across = Math.Abs(Vector2.Dot(axis - tower.Center, new Vector2(-normal.Y, normal.X)));
                float corridor = Math.Min(WallDamageLayout.LadderBodyWidth,
                    2 * (WallDamageLayout.Depth(tower) / 2 - WorldScale.Feet(1) - across));
                if (corridor < HeroState.Radius * 2) return;
                links.Add(new(tower.Id, slot, low, high, low, upperLanding, outward, corridor,
                    TopologyRevision, lower));
            }
        }
        _heroLadderTopology = TopologyRevision;
        _heroLadderNavigation = game.Map.NavigationVersion;
        _heroLadderTerrain = game.Map.TerrainVersion;
        return _heroLadders = links.AsReadOnly();
    }

    private bool CopyPreparedHeroLadders(CityGame game, SettlementState source)
    {
        if (source._heroLadderTopology != _topologyRevision ||
            source._heroLadderNavigation != game.Map.NavigationVersion ||
            source._heroLadderTerrain != game.Map.TerrainVersion) return false;
        _heroLadders = source._heroLadders;
        _heroLadderTopology = source._heroLadderTopology;
        _heroLadderNavigation = source._heroLadderNavigation;
        _heroLadderTerrain = source._heroLadderTerrain;
        return true;
    }

    public bool LadderSupported(CityGame game, LadderLink link) =>
        HeroLadders(game).Any(current => current == link);

    public bool LadderLaneClear(CityGame game, LadderLink link, Vector3 feet, float radius, float height,
        int? ignoreEnemyId = null, bool ignoreHero = false)
    {
        if (!link.SupportsBody(radius, height) || !LadderSupported(game, link)) return false;
        bool Overlaps(Vector3 other, float otherRadius, float otherHeight) =>
            feet.Y < other.Y + otherHeight && feet.Y + height > other.Y &&
            Vector2.DistanceSquared(new(feet.X, feet.Z), new(other.X, other.Z)) <
                MathF.Pow(radius + otherRadius + .04f, 2);
        if (!ignoreHero && game.Hero is { Incapacitated: false } hero &&
            (hero.IsClimbing && hero.LadderWallId == link.WallId && hero.LadderSlot == link.Slot ||
             Overlaps(hero.Position, HeroState.Radius, HeroState.Height))) return false;
        foreach (var enemy in Enemies)
            if (enemy.Health > 0 && enemy.Id != ignoreEnemyId &&
                (enemy.IsClimbing && enemy.LadderWallId == link.WallId && enemy.LadderSlot == link.Slot ||
                 Overlaps(enemy.WorldFeet(game.Map), (float)enemy.CollisionRadius, (float)enemy.BodyScale * 1.6f)))
                return false;
        foreach (var defender in Defenders)
            if (defender.Health > 0 && Overlaps(new((float)defender.X,
                TerrainSprite.Elevation(game.Map, (int)defender.X, (int)defender.Y) + defender.Elevation,
                (float)defender.Y), WorldScale.HumanRadius, WorldScale.HumanHeight)) return false;
        return true;
    }
}
