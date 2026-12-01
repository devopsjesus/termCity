using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.World;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private sealed class HeroWallCollision(WallGeometrySnapshot geometry,
        (HeroCollisionBox Box, HeroCollisionBounds Bounds)[] boxes,
        HeroCollisionBounds extent)
    {
        internal readonly WallGeometrySnapshot Geometry = geometry;
        internal readonly (HeroCollisionBox Box, HeroCollisionBounds Bounds)[] Boxes = boxes;
        internal readonly HeroCollisionBounds Extent = extent;
        internal readonly Dictionary<HeroCollisionBounds, HeroCollisionWorld> Windows = [];
    }

    private (GameMap Map, int Terrain, int Epoch, DepthTreatment Treatment)? _heroWallCollisionContext;
    private readonly Dictionary<int, HeroWallCollision> _heroWallCollisions = [];
    private HashSet<int> _heroPreviousWallWindow = [];
    internal int HeroWallCollisionBuilds { get; private set; }
    internal IEnumerable<(int Id, HeroCollisionBounds Clip, HeroCollisionWorld World)> HeroWallCollisionPackets =>
        _heroWallCollisions.SelectMany(wall => wall.Value.Windows.Select(window => (wall.Key, window.Key, window.Value)));

    private HeroCollisionWorld WallCollisionPacket(SettlementState settlement, WallComponent wall, GameMap map,
        HeroCollisionBounds bounds)
    {
        var state = CaptureWallState(settlement, wall, map);
        var geometry = CaptureWallGeometry(settlement, wall, state, map);
        if (!_heroWallCollisions.TryGetValue(wall.Id, out var chunk) || !SameWallGeometry(chunk.Geometry, geometry))
        {
            var boxes = new List<(HeroCollisionBox Box, HeroCollisionBounds Bounds)>();
            var min = new NVector3(float.PositiveInfinity);
            var max = new NVector3(float.NegativeInfinity);
            var basis = WallBasis(wall);
            var origin = new Vector3(wall.Center.X, WallDamageLayout.GroundHeight(wall, map), wall.Center.Y);
            foreach (var model in WallModelParts(wall, map, foundations: true))
            {
                var part = model.Fragment;
                if (part.Kind is WallFragmentKind.Door or WallFragmentKind.DoorBrace or WallFragmentKind.DoorStud) continue;
                var center = origin + basis * new Vector3(part.Center.X, part.Center.Y, part.Center.Z);
                var transform = new Transform3D(basis * Basis.Identity.Scaled(new(part.Size.X, part.Size.Y, part.Size.Z)), center);
                if (!TryCollisionBox(transform, out var box, out var low, out var high)) continue;
                boxes.Add((box, new(low, high)));
                min = NVector3.Min(min, low); max = NVector3.Max(max, high);
            }
            _heroWallCollisions[wall.Id] = chunk = new(geometry, boxes.ToArray(), new(min, max));
            HeroWallCollisionBuilds++;
        }
        var clip = new HeroCollisionBounds(NVector3.Max(chunk.Extent.Min, bounds.Min),
            NVector3.Min(chunk.Extent.Max, bounds.Max));
        if (chunk.Windows.TryGetValue(clip, out var retained)) return retained;
        var world = new HeroCollisionWorld(bounds, boxes: chunk.Boxes.Where(box =>
            box.Bounds.Max.X >= bounds.Min.X && box.Bounds.Min.X <= bounds.Max.X &&
            box.Bounds.Max.Z >= bounds.Min.Z && box.Bounds.Min.Z <= bounds.Max.Z).Select(box => box.Box));
        if (chunk.Windows.Count >= 4) chunk.Windows.Clear();
        chunk.Windows.Add(clip, world);
        return world;
    }

    private static bool TryCollisionBox(Transform3D transform, out HeroCollisionBox box,
        out NVector3 min, out NVector3 max)
    {
        var half = (transform.Basis.X.Abs() + transform.Basis.Y.Abs() + transform.Basis.Z.Abs()) / 2;
        min = Core(transform.Origin - half); max = Core(transform.Origin + half);
        var size = new Vector3(transform.Basis.X.Length(), transform.Basis.Y.Length(), transform.Basis.Z.Length());
        box = default;
        if (size.X <= .00001f || size.Y <= .00001f || size.Z <= .00001f) return false;
        var q = transform.Basis.Orthonormalized().GetRotationQuaternion();
        box = new(Core(transform.Origin), Core(size), NQuaternion.Normalize(new(q.X, q.Y, q.Z, q.W)));
        return true;
    }
}
