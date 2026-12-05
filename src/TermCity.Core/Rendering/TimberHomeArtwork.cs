using System.Numerics;
using TermCity.Core.Util;

namespace TermCity.Core.Rendering;

public enum TimberHomeDetail { Planter, Chimney }

public readonly record struct TimberHomeAttachment(TimberHomeDetail Detail, int Variant, Vector3 Position, int Rotation);

/// <summary>Original interchangeable detail meshes; coordinates are independent of plot scale.</summary>
public static class TimberHomeArtwork
{
    private static readonly IReadOnlyList<HouseModelPart>[] Planters =
        Enumerable.Range(0, 3).Select(Planter).ToArray();
    private static readonly IReadOnlyList<HouseModelPart>[] Chimneys =
        Enumerable.Range(0, 3).Select(Chimney).ToArray();

    public static int VariantAt(Pos anchor) => CellHash.Pick(anchor.X + 73, anchor.Y - 29, 3);

    public static IReadOnlyList<HouseModelPart> Parts(TimberHomeDetail detail, int variant)
    {
        if (variant is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(variant));
        return detail switch
        {
            TimberHomeDetail.Planter => Planters[variant],
            TimberHomeDetail.Chimney => Chimneys[variant],
            _ => throw new ArgumentOutOfRangeException(nameof(detail)),
        };
    }

    public static IEnumerable<TimberHomeAttachment> Attachments(HouseBlock block, bool entrance, int variant)
    {
        if (variant is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(variant));
        var panel = block.WallPanel(0);
        float openingHeight = Math.Min(.16f, panel.Height - .025f);
        float bottom = panel.Bottom + (panel.Height - openingHeight) * .55f;
        float height = bottom - .065f;
        foreach (int side in new[] { -1, 1 })
        {
            var bays = BuildingDetailLayout.HalfTimberFacade(block.Depth);
            yield return new(TimberHomeDetail.Planter, variant,
                new(side * (block.Width / 2 + .052f), height, bays.Center(bays.Count / 2)),
                side == 1 ? 1 : 3);
        }
        var front = BuildingDetailLayout.HalfTimberFacade(block.Width);
        for (int bay = 0; bay < front.Count; bay++)
            if (!entrance || bay != front.Count / 2)
                yield return new(TimberHomeDetail.Planter, variant,
                    new(front.Center(bay), height, block.Depth / 2 + .052f), 0);

        if (!entrance) yield break;
        float x = block.Width * (variant == 1 ? .23f : -.23f);
        float z = block.Depth * (variant == 2 ? .16f : -.16f);
        float roof = block.Height;
        for (int step = 0; step < block.RoofSteps; step++)
        {
            var course = block.RoofCourse(step);
            if (Math.Abs(x - course.Center.X) <= course.Size.X * ResidenceArtwork.RoofReliefScale / 2 &&
                Math.Abs(z - course.Center.Z) <= course.Size.Z * ResidenceArtwork.RoofReliefScale / 2)
                roof = Math.Max(roof, course.Center.Y + course.Size.Y / 2);
        }
        yield return new(TimberHomeDetail.Chimney, variant, new(x, roof - .035f, z), 0);
    }

    private static IReadOnlyList<HouseModelPart> Planter(int variant)
    {
        var parts = new List<HouseModelPart>();
        void Add(Vector3 center, Vector3 size, int color) => parts.Add(new(center, size, color, false));
        Add(new(0, .009f, 0), new(.19f, .018f, .075f), HouseAppearance.TimberColor);
        Add(new(0, .037f, .031f), new(.19f, .055f, .016f), HouseAppearance.TimberColor);
        Add(new(0, .037f, -.031f), new(.19f, .055f, .016f), HouseAppearance.TimberColor);
        foreach (int side in new[] { -1, 1 })
        {
            Add(new(side * .087f, .037f, 0), new(.016f, .055f, .046f), HouseAppearance.TimberColor);
            Add(new(side * .060f, .029f, .041f), new(.018f, .035f, .008f), HouseAppearance.SillColor);
        }
        Add(new(0, .053f, 0), new(.155f, .012f, .045f), HouseAppearance.GardenSoilColor);
        for (int flower = 0; flower < 3; flower++)
        {
            float x = (flower - 1) * .050f;
            float lift = flower == variant ? .014f : 0;
            Add(new(x, .073f + lift, 0), new(.048f, .035f, .052f), HouseAppearance.GardenLeafColor);
            Add(new(x + .010f, .083f + lift, .015f), new(.030f, .025f, .034f), HouseAppearance.GardenCropColor);
            int color = variant switch
            {
                0 => HouseAppearance.FlowerRoseColor,
                1 => HouseAppearance.FlowerGoldColor,
                _ => HouseAppearance.FlowerCreamColor,
            };
            Add(new(x, .103f + lift, .005f), new(.033f, .028f, .033f), color);
            Add(new(x, .119f + lift, .005f), new(.012f, .008f, .012f), HouseAppearance.FlowerGoldColor);
        }
        return parts.AsReadOnly();
    }

    private static IReadOnlyList<HouseModelPart> Chimney(int variant)
    {
        var parts = new List<HouseModelPart>();
        void Add(Vector3 center, Vector3 size, int color) => parts.Add(new(center, size, color, false));
        int courses = variant == 1 ? 4 : 3;
        for (int course = 0; course < courses; course++)
            Add(new(0, (course + .5f) * .065f, 0),
                new(course % 2 == 0 ? .115f : .105f, .065f, course % 2 == 0 ? .105f : .115f),
                HouseAppearance.StoneColor);
        float top = courses * .065f;
        foreach (int side in new[] { -1, 1 })
        {
            Add(new(side * .0575f, top + .018f, 0), new(.025f, .036f, .14f), HouseAppearance.StoneColor);
            Add(new(0, top + .018f, side * .0575f), new(.09f, .036f, .025f), HouseAppearance.StoneColor);
        }
        Add(new(0, top - .003f, 0), new(.09f, .008f, .09f), ResidenceArtwork.WindowColor);
        return parts.AsReadOnly();
    }
}
