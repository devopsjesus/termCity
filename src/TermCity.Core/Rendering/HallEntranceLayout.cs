using System.Numerics;
using TermCity.Core.Buildings;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Rendering;

public readonly record struct HallEntrance(Vector3 Feet, Vector2 Outward, CellRect Clearance);

public static class HallEntranceLayout
{
    public const float TreadDepth = .72f;

    public static IReadOnlyList<HouseModelPart> Steps(HallLayout hall, float scale)
    {
        if (!float.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        float tread = TreadDepth / scale;
        float width = Math.Max(hall.DoorWidth, (2 * WorldScale.HumanRadius + .2f) / scale);
        return [
            new(new(hall.Width / 2 + tread / 2, HallArtwork.Floor / 2, 0),
                new(tread, HallArtwork.Floor, width), HouseAppearance.StoneColor, false),
            new(new(hall.Width / 2 + tread * 1.5f, HallArtwork.Floor / 4, 0),
                new(tread, HallArtwork.Floor / 2, width), HouseAppearance.StoneColor, false),
        ];
    }

    public static HallEntrance ForBuilding(GameMap map, CellRect area, BuildingType type, int? previewRotation = null)
    {
        if (type.Name != "Motte and Bailey")
            throw new ArgumentException("Hall steps require a Motte and Bailey.", nameof(type));
        int rotation = previewRotation ?? map.BuildingRotations.GetValueOrDefault(map.Index(area.X, area.Y));
        float scale = BuildingEntranceLayout.ModelScale(type, area, rotation);
        int width = Math.Max(1, (int)((rotation % 2 == 0 ? area.Width : area.Height) / scale));
        int depth = Math.Max(1, (int)((rotation % 2 == 0 ? area.Height : area.Width) / scale));
        var body = BuildingEntranceLayout.Body(width, depth, type.Level);
        var hall = HallArtwork.Layout(body.Width, body.Depth, scale);
        var step = Steps(hall, scale)[0];
        var center = BuildingEntranceLayout.Center(map, area, type);
        var offset = BuildingEntranceLayout.Rotate(new(step.Center.X, step.Center.Z), rotation) * scale;
        var feet = center + new Vector3(offset.X, HallArtwork.Floor * scale, offset.Y);
        var outward = BuildingEntranceLayout.Rotate(Vector2.UnitX, rotation);
        float halfWidth = step.Size.Z * scale / 2 + WorldScale.HumanRadius;
        float near = hall.Width * scale / 2;
        float far = near + TreadDepth * 2 + 1;
        var corners = new[] { new Vector2(near, -halfWidth), new(far, -halfWidth),
            new Vector2(near, halfWidth), new(far, halfWidth) }
            .Select(p => BuildingEntranceLayout.Rotate(p, rotation) + new Vector2(center.X, center.Z)).ToArray();
        int left = (int)MathF.Floor(corners.Min(p => p.X)), top = (int)MathF.Floor(corners.Min(p => p.Y));
        int right = (int)MathF.Floor(corners.Max(p => p.X)), bottom = (int)MathF.Floor(corners.Max(p => p.Y));
        return new(feet, outward, new(left, top, right - left + 1, bottom - top + 1));
    }
}
