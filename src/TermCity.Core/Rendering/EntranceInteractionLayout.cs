using System.Numerics;
using TermCity.Core.Buildings;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Rendering;

public sealed record EntranceInteraction(int Owner, int Door, int? WallId, Vector3 Threshold,
    Vector2 Outward, float Width, float Height, bool Open)
{
    public string Prompt => $"[E] {(Open ? "Close" : "Open")} {(WallId.HasValue ? "gate" : "door")}";
}

public static class EntranceInteractionLayout
{
    public const float Reach = 2.5f;

    public static IReadOnlyList<EntranceInteraction> Building(GameMap map, CellRect area, BuildingType type)
    {
        int owner = map.Index(area.X, area.Y);
        int rotation = map.BuildingRotations.GetValueOrDefault(owner);
        float scale = BuildingEntranceLayout.ModelScale(type, area, rotation);
        var center = BuildingEntranceLayout.Center(map, area, type);
        if (type.StandardHousePilot)
        {
            var entrance = BuildingEntranceLayout.ForBuilding(map, area, type)[0];
            return [new(owner, 0, null, entrance.Threshold -
                new Vector3(entrance.Direction.X, 0, entrance.Direction.Y) * (.01f * StandardHouseLayout.Scale), entrance.Direction,
                entrance.Width, 2.1f * StandardHouseLayout.Scale, map.DoorOpen(owner, 0, false))];
        }
        if (type.Name != "Motte and Bailey") return [];
        int width = Math.Max(1, (int)((rotation % 2 == 0 ? area.Width : area.Height) / scale));
        int depth = Math.Max(1, (int)((rotation % 2 == 0 ? area.Height : area.Width) / scale));
        var body = BuildingEntranceLayout.Body(width, depth, type.Level);
        var hall = HallArtwork.Layout(body.Width, body.Depth, scale);
        return new[] { 1, -1 }.Select((side, door) =>
        {
            var outward = BuildingEntranceLayout.Rotate(Vector2.UnitX * side, rotation);
            return new EntranceInteraction(owner, door, null,
                center + new Vector3(outward.X * (hall.Width / 2 + .035f) * scale,
                    HallArtwork.Floor * scale, outward.Y * (hall.Width / 2 + .035f) * scale),
                outward, hall.DoorWidth * scale, hall.DoorHeight * scale, map.DoorOpen(owner, door, true));
        }).ToArray();
    }

    public static EntranceInteraction Gate(GameMap map, WallComponent gate) =>
        new(-1, 0, gate.Id,
            new(gate.Center.X, WallDamageLayout.GroundHeight(gate, map), gate.Center.Y),
            new Vector2(-gate.Tangent.Y, gate.Tangent.X) * WallDamageLayout.ExteriorSide(gate),
            WallDamageLayout.Width(gate) - .75f,
            WallDamageLayout.Fragments(gate).Where(part => part.Kind == WallFragmentKind.Door)
                .Select(part => part.Size.Y).DefaultIfEmpty(0).Min(), gate.GateOpen == true);

    public static Vector3 Look(float yaw, float pitch) =>
        new(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));

    public static bool Aim(EntranceInteraction target, Vector3 eye, Vector3 look, out float distance)
    {
        distance = 0;
        var normal = new Vector3(target.Outward.X, 0, target.Outward.Y);
        float denominator = Vector3.Dot(look, normal);
        if (Math.Abs(denominator) < .0001f) return false;
        distance = Vector3.Dot(target.Threshold - eye, normal) / denominator;
        if (distance <= .05f || distance > Reach) return false;
        var delta = eye + look * distance - target.Threshold;
        var across = new Vector3(-normal.Z, 0, normal.X);
        return Math.Abs(Vector3.Dot(delta, across)) < target.Width / 2 - .025f &&
            delta.Y > .03f && delta.Y < target.Height - .03f;
    }

    public static bool BodyInOpening(EntranceInteraction door, Vector3 feet, float radius, float height)
    {
        var delta = feet - door.Threshold;
        var normal = new Vector3(door.Outward.X, 0, door.Outward.Y);
        return delta.Y < door.Height && delta.Y + height > 0 &&
            Math.Abs(Vector3.Dot(delta, normal)) < radius + .3f &&
            Math.Abs(Vector3.Dot(delta, new(-normal.Z, 0, normal.X))) < door.Width / 2 + radius;
    }
}
