using System.Numerics;
using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.Core.Rendering;

public readonly record struct HeroChartContact(int Id, SiegeEnemyKind Kind, Vector2 Position, int Height);

public readonly struct HeroChartProjection
{
    public static readonly float Radius = WorldScale.Feet(120);
    public static readonly float HeightThreshold = WorldScale.Feet(6);
    public Vector2 Center { get; }
    private readonly Vector2 _right, _forward;

    public HeroChartProjection(Vector2 center, float yaw)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(yaw))
            throw new ArgumentOutOfRangeException(nameof(center), "Chart position and heading must be finite.");
        Center = center;
        _right = new(MathF.Cos(yaw), -MathF.Sin(yaw));
        _forward = new(-MathF.Sin(yaw), -MathF.Cos(yaw));
    }

    public Vector2 Fraction(Vector2 point)
    {
        var delta = point - Center;
        return new Vector2(.5f) + new Vector2(Vector2.Dot(delta, _right), -Vector2.Dot(delta, _forward)) / (2 * Radius);
    }

    public Vector2 MapPoint(Vector2 fraction)
    {
        var delta = (fraction - new Vector2(.5f)) * (2 * Radius);
        return Center + _right * delta.X - _forward * delta.Y;
    }

    public bool TryContact(GameMap map, HeroState hero, SettlementState siege, SiegeEnemy enemy,
        out HeroChartContact contact)
    {
        var point = SiegeMotion.EnemyPosition(siege, enemy);
        bool onMap = float.IsFinite(point.X) && float.IsFinite(point.Y) &&
            point.X >= 0 && point.Y >= 0 && point.X < map.Width && point.Y < map.Height;
        if (enemy.Health <= 0 || !onMap || Vector2.DistanceSquared(Center, point) > Radius * Radius)
        {
            contact = default;
            return false;
        }
        float feet = TerrainSprite.Elevation(map, (int)point.X, (int)point.Y) +
            SiegeMotion.EnemyElevation(siege, enemy);
        float difference = feet - hero.Y;
        // Feet converted to world floats can straddle the exact threshold after subtracting terrain.
        const float tolerance = .00001f;
        int height = difference > HeightThreshold + tolerance ? 1 : difference < -HeightThreshold - tolerance ? -1 : 0;
        contact = new(enemy.Id, enemy.Kind, point, height);
        return true;
    }
}
