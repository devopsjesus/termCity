using System.Numerics;

namespace TermCity.Core.Rendering;

public readonly record struct ClimbingGrips(Vector3 Left, Vector3 Right);

public static class ClimbingPose
{
    public static ClimbingGrips Hands(Vector3 feet, Vector3 bottom, Vector3 outward, float width,
        float offset, float shoulderHeight, double attackSeconds = -1)
    {
        var normal = Vector3.Normalize(new(outward.X, 0, outward.Z));
        var across = Vector3.Cross(Vector3.UnitY, normal);
        float progress = Math.Max(0, feet.Y - bottom.Y) / (WallDamageLayout.LadderRungSpacing * 2);
        float cycle = MathF.Floor(progress);
        float phase = progress - cycle;
        float step = WallDamageLayout.LadderRungSpacing * 2;
        float baseY = bottom.Y + cycle * step +
            MathF.Round(shoulderHeight / WallDamageLayout.LadderRungSpacing) * WallDamageLayout.LadderRungSpacing;
        float leftY = baseY + Smooth((phase - .5f) * 2) * step;
        float rightY = baseY - step / 2 + Smooth(phase * 2) * step;
        if (attackSeconds >= 0)
        {
            float rung = bottom.Y + MathF.Round((leftY - bottom.Y) / WallDamageLayout.LadderRungSpacing) *
                WallDamageLayout.LadderRungSpacing;
            leftY = float.Lerp(leftY, rung, Smooth((float)(attackSeconds / HeroGripSeconds)));
        }
        var center = feet - normal * offset;
        return new(new(center.X - across.X * width, leftY, center.Z - across.Z * width),
            new(center.X + across.X * width, rightY, center.Z + across.Z * width));
    }

    public const double HeroGripSeconds = .15;

    public static Vector3 Elbow(Vector3 shoulder, Vector3 wrist, float upper, float lower, Vector3 bendHint)
    {
        var delta = wrist - shoulder;
        float length = delta.Length();
        if (length <= 1e-6f || upper <= 0 || lower <= 0 || length > upper + lower + .001f ||
            length < Math.Abs(upper - lower) - .001f)
            throw new ArgumentOutOfRangeException(nameof(wrist), "Climbing hand is outside the fixed-length arm reach.");
        var axis = delta / length;
        var bend = bendHint - axis * Vector3.Dot(bendHint, axis);
        if (bend.LengthSquared() < 1e-8f)
            throw new ArgumentOutOfRangeException(nameof(bendHint), "The elbow bending plane must be defined.");
        bend = Vector3.Normalize(bend);
        float along = (upper * upper - lower * lower + length * length) / (2 * length);
        float rise = MathF.Sqrt(Math.Max(0, upper * upper - along * along));
        return shoulder + axis * along + bend * rise;
    }

    private static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
