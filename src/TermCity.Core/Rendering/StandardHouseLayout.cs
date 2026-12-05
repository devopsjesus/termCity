using System.Numerics;

namespace TermCity.Core.Rendering;

public static class StandardHouseLayout
{
    public const float Scale = 5f / 6f;
    public const int PlotSize = 10;
    public static Vector3 DoorHinge => new(-2.5f, 0, 2.99f);

    public static ModelEntrance Entrance(float modelScale)
    {
        if (!float.IsFinite(modelScale) || modelScale <= 0)
            throw new ArgumentOutOfRangeException(nameof(modelScale));
        return new(new Vector3(-2, 0, 3) * (Scale / modelScale), Vector2.UnitY,
            Scale / modelScale, BuildingAccessKind.Door);
    }

    public static int ConstructionPhase(int step) => step switch
    {
        < 0 or > 9 => throw new ArgumentOutOfRangeException(nameof(step)),
        < 2 => 0,
        < 4 => 2,
        4 => 4,
        5 => 5,
        < 8 => 6,
        8 => 8,
        _ => 10,
    };
}
