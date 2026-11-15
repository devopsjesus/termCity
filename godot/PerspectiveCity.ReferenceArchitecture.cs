using Godot;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private readonly record struct ReferenceFlue(Vector3 Base, float Top, int Rotation);
    private ReferenceFlue HouseFlue(int variant) => variant == 1
        ? new(new(4, 0, 0), _packRoofPeaks[variant] + .9f, 3)
        : new(new(0, 0, -4), _packRoofPeaks[variant] + .9f, 0);

    internal (Vector3 Base, float Top, int Rotation) ReferenceFlueGeometry(int variant)
    {
        var flue = HouseFlue(variant);
        return (flue.Base, flue.Top, flue.Rotation);
    }

    internal bool ReferenceWindowsClearFlue(int variant)
    {
        var flue = HouseFlue(variant);
        foreach (var part in QuaterniusAssembly(variant))
        {
            if (!part.Asset.StartsWith("Window_", StringComparison.Ordinal)) continue;
            var half = ModuleBasis(part.Rotation) * Vector3.Right * .85f;
            var a = new Vector2(part.Position.X - half.X, part.Position.Z - half.Z);
            var b = new Vector2(part.Position.X + half.X, part.Position.Z + half.Z);
            var center = new Vector2(flue.Base.X, flue.Base.Z);
            var edge = b - a;
            float t = Mathf.Clamp((center - a).Dot(edge) / edge.LengthSquared(), 0, 1);
            if (center.DistanceTo(a + edge * t) < 1.3f) return false;
        }
        return true;
    }

    private Vector2[] FlueCutout(int variant)
    {
        var center = HouseFlue(variant).Base;
        return [new(center.X - .8f, center.Z - .8f), new(center.X + .8f, center.Z - .8f),
            new(center.X + .8f, center.Z + .8f), new(center.X - .8f, center.Z + .8f)];
    }

    internal float ReferenceHallRoofHeight => PackRoofHeight(0, Vector3.Zero);
    internal float ReferenceHallRoofPeak => _packRoofPeaks[0];

    internal static int ReferenceDesignResidents(int variant) => variant == 1 ? 4 : 12;
    internal static double ReferenceUsableSquareMeters(int variant)
    {
        double localArea = variant switch
        {
            0 => 13.4 * 4.8 + 2 * 3.4 * 4.8 - 8,
            1 => 9.2 * 5.2 - 4,
            2 => 5.4 * 9.4 + 5.4 * 11.4 - 19.5,
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };
        double metersPerLocalUnit = 5d / 6 * .3048 / WorldScale.UnitsPerFoot;
        return localArea * metersPerLocalUnit * metersPerLocalUnit;
    }

    private void RoofWithoutFlue(Vector3[] polygon, int variant, Action<Vector3, Vector3, Vector3> triangle)
    {
        if (variant == 0)
        {
            for (int i = 1; i < polygon.Length - 1; i++) triangle(polygon[0], polygon[i], polygon[i + 1]);
            return;
        }
        var cut = FlueCutout(variant);
        if (polygon.Max(p => p.X) <= cut[0].X || polygon.Min(p => p.X) >= cut[1].X ||
            polygon.Max(p => p.Z) <= cut[0].Y || polygon.Min(p => p.Z) >= cut[2].Y)
        {
            for (int i = 1; i < polygon.Length - 1; i++) triangle(polygon[0], polygon[i], polygon[i + 1]);
            return;
        }
        var remaining = polygon;
        Vector3[] Clip(Vector3[] source, Func<Vector3, float> distance, bool inside)
        {
            if (source.Length == 0) return [];
            var result = new List<Vector3>();
            var previous = source[^1]; float old = distance(previous);
            foreach (var current in source)
            {
                float next = distance(current);
                bool a = inside ? old >= 0 : old <= 0, b = inside ? next >= 0 : next <= 0;
                if (a != b) result.Add(previous.Lerp(current, old / (old - next)));
                if (b) result.Add(current);
                previous = current; old = next;
            }
            return result.ToArray();
        }
        foreach (var plane in new Func<Vector3, float>[] { p => p.X - cut[0].X, p => cut[1].X - p.X,
            p => p.Z - cut[0].Y, p => cut[2].Y - p.Z })
        {
            var outside = Clip(remaining, plane, false);
            for (int i = 1; i < outside.Length - 1; i++)
                if ((outside[i] - outside[0]).Cross(outside[i + 1] - outside[0]).LengthSquared() > 1e-12f)
                    triangle(outside[0], outside[i], outside[i + 1]);
            remaining = Clip(remaining, plane, true);
            if (remaining.Length < 3) break;
        }
    }
}
