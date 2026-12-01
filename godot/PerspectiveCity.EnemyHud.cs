using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    internal bool TryEnemyHealthPoint(SettlementState siege, SiegeEnemy enemy, out Vector2 point)
    {
        point = default;
        if (_map is null || RenderedEnemyPosition(enemy.Id) is null ||
            _heroCollisionPacket is not { Ready: true } collision) return false;
        var position = SiegeMotion.EnemyPosition(siege, enemy);
        var anchor = new Vector3(position.X, 0, position.Y);
        anchor.Y = EnemyRenderHeight(enemy, anchor, (float)siege.InterpolationFraction) +
            WorldScale.Feet((float)enemy.HeightFeet) + .18f;
        if (_camera.GlobalBasis.Z.Dot(anchor - _camera.GlobalPosition) >= -_camera.Near) return false;
        var head = Num(anchor - Vector3.Up * .2f);
        if (head.X < collision.Bounds.Min.X || head.X > collision.Bounds.Max.X ||
            head.Y < collision.Bounds.Min.Y || head.Y > collision.Bounds.Max.Y ||
            head.Z < collision.Bounds.Min.Z || head.Z > collision.Bounds.Max.Z ||
            collision.Obstructed(Num(_camera.GlobalPosition), head)) return false;
        point = ScreenPoint(anchor);
        return new Rect2(Vector2.Zero, DisplaySize).Grow(-4).HasPoint(point);
    }
}
