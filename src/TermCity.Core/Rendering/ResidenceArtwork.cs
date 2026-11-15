using System.Numerics;

namespace TermCity.Core.Rendering;

public enum ResidenceModuleKind { Frame, Wall, Roof, Finish }

public readonly record struct ResidenceModule(HouseModelPart Part, ResidenceModuleKind Kind);

/// <summary>Local-space residence kit, shared by completed homes and construction stages.</summary>
public static class ResidenceArtwork
{
    public const float RoofReliefScale = 1.09f;
    public const float WallCoreInset = .11f;
    public const int WindowColor = 0x35494b;
    public const int DoorColor = 0x514637;

    public static IReadOnlyList<HouseModelPart> Parts(HouseAppearance appearance, HouseBlock block, bool entrance) =>
        Modules(appearance, block, entrance).Select(module => module.Part).ToArray();

    public static IReadOnlyList<ResidenceModule> Modules(HouseAppearance appearance, HouseBlock block, bool entrance)
    {
        if (!float.IsFinite(block.Width) || block.Width < .2f ||
            !float.IsFinite(block.Depth) || block.Depth < .2f ||
            !float.IsFinite(block.Height) || block.Height <= 0 ||
            !float.IsFinite(block.RoofRise) || block.RoofSteps < 1 ||
            block.Stories < 1 || block.Height / block.Stories <= .16f)
            throw new ArgumentOutOfRangeException(nameof(block));

        var modules = new List<ResidenceModule>();
        bool stone = appearance.Style == HouseStyle.StoneCroft;
        bool boarded = appearance.Style is HouseStyle.Shanty or HouseStyle.WallHouse;
        int frame = stone ? HouseAppearance.StoneColor : HouseAppearance.FrameColor;
        int wall = stone ? HouseAppearance.StoneColor : appearance.PlasterColor;
        float postWidth = Math.Min(.075f, Math.Min(block.Width, block.Depth) * .18f);
        float coreInset = Math.Min(WallCoreInset, Math.Min(block.Width, block.Depth) / 2 - .005f);

        void Add(Vector3 center, Vector3 size, int color, ResidenceModuleKind kind) =>
            modules.Add(new(new(center, size, color, kind == ResidenceModuleKind.Roof), kind));

        Add(new(0, block.Height / 2, 0),
            new(block.Width - coreInset * 2, block.Height, block.Depth - coreInset * 2),
            wall, ResidenceModuleKind.Wall);
        foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 })
                Add(new(x * (block.Width - postWidth) / 2, block.Height / 2,
                        z * (block.Depth - postWidth) / 2),
                    new(postWidth, block.Height, postWidth), frame, ResidenceModuleKind.Frame);

        void Face(bool alongX, int side)
        {
            float span = alongX ? block.Width : block.Depth;
            var bays = span >= .4f ? BuildingDetailLayout.HalfTimberFacade(span) :
                new FacadeBays(span - postWidth, 1);
            Vector3 Position(float along, float y, float outward) => alongX
                ? new(along, y, side * (block.Depth / 2 + outward))
                : new(side * (block.Width / 2 + outward), y, along);
            Vector3 Size(float across, float tall, float thick) => alongX
                ? new(across, tall, thick) : new(thick, tall, across);
            void Detail(float x, float y, float outward, float width, float height, float thick,
                int color, ResidenceModuleKind kind) =>
                Add(Position(x, y, outward), Size(width, height, thick), color, kind);
            void Panel(float x, float y, float width, float height) =>
                Detail(x, y, -.028f, width, height, .05f, wall, ResidenceModuleKind.Wall);

            for (int floor = 0; floor <= block.Stories; floor++)
            {
                float height = floor == 0 ? .045f : BuildingDetailLayout.HalfTimberBeamHeight;
                float y = floor == 0 ? .1025f : floor == block.Stories ?
                    block.Height - height / 2 : floor * block.Height / block.Stories;
                Detail(0, y, -.022f, span - 2 * postWidth, height, .065f,
                    stone ? HouseAppearance.SillColor : frame, ResidenceModuleKind.Frame);
            }

            for (int floor = 0; floor < block.Stories; floor++)
            {
                var panel = block.WallPanel(floor);
                for (int post = 1; post < bays.Count; post++)
                    Detail(bays.Post(post), panel.Bottom + panel.Height / 2, -.025f,
                        postWidth, panel.Height, .075f, frame, ResidenceModuleKind.Frame);

                for (int bay = 0; bay < bays.Count; bay++)
                {
                    float x = bays.Center(bay), width = bays.Spacing - postWidth;
                    bool door = entrance && alongX && side == 1 && floor == 0 && bay == bays.Count / 2;
                    bool window = !(alongX && side == -1 || !alongX && bay != bays.Count / 2);
                    if (!door && !window)
                    {
                        Panel(x, panel.Bottom + panel.Height / 2, width, panel.Height);
                        if (!stone && width > .23f)
                        {
                            // Three joined blocks make a broad, pixel-built knee brace, not surface noise.
                            float run = Math.Min(.16f, width * .45f);
                            for (int step = 0; step < 3; step++)
                                Detail(x - width / 2 + (step + .5f) * run / 3,
                                    panel.Bottom + panel.Height - (step + .5f) * run / 3,
                                    .001f, run / 3 + .008f, run / 3 + .008f, .035f,
                                    HouseAppearance.TimberColor, ResidenceModuleKind.Frame);
                        }
                        continue;
                    }

                    float openingWidth = Math.Min(door ? BuildingDetailLayout.DoorWidth : .15f, width - .04f);
                    float openingHeight = Math.Min(door ? .30f : .16f, panel.Height - .025f);
                    float bottom = door ? panel.Bottom : panel.Bottom + (panel.Height - openingHeight) * .55f;
                    float top = bottom + openingHeight, middle = (bottom + top) / 2;
                    float shoulder = (width - openingWidth) / 2;
                    foreach (int edge in new[] { -1, 1 })
                        Panel(x + edge * (openingWidth + shoulder) / 2,
                            panel.Bottom + panel.Height / 2, shoulder, panel.Height);
                    if (bottom > panel.Bottom)
                        Panel(x, (panel.Bottom + bottom) / 2, openingWidth, bottom - panel.Bottom);
                    if (top < panel.Bottom + panel.Height)
                        Panel(x, (top + panel.Bottom + panel.Height) / 2,
                            openingWidth, panel.Bottom + panel.Height - top);

                    Detail(x, middle, -.08f, openingWidth, openingHeight, .012f,
                        door ? DoorColor : WindowColor, ResidenceModuleKind.Finish);
                    foreach (int edge in new[] { -1, 1 })
                        Detail(x + edge * (openingWidth / 2 - .01f), middle, -.04f,
                            .02f, openingHeight, .08f, frame, ResidenceModuleKind.Frame);
                    Detail(x, top + .006f, -.012f, openingWidth + .035f, .035f, .09f,
                        frame, ResidenceModuleKind.Frame);
                    Detail(x, bottom - .012f, .025f, openingWidth + .04f, .024f, .13f,
                        HouseAppearance.SillColor, ResidenceModuleKind.Finish);

                    if (door)
                    {
                        foreach (float y in new[] { bottom + openingHeight * .25f, top - openingHeight * .20f })
                            Detail(x, y, -.064f, openingWidth - .045f, .018f, .014f,
                                HouseAppearance.TimberColor, ResidenceModuleKind.Finish);
                    }
                    else
                    {
                        Detail(x, middle, -.06f, .014f, openingHeight - .025f, .022f,
                            HouseAppearance.TimberColor, ResidenceModuleKind.Finish);
                        Detail(x, middle, -.06f, openingWidth - .025f, .014f, .022f,
                            HouseAppearance.TimberColor, ResidenceModuleKind.Finish);
                        float shutterWidth = Math.Min(.065f, shoulder - .014f);
                        if (shutterWidth >= .022f)
                            foreach (int edge in new[] { -1, 1 })
                            {
                                float shutterX = x + edge * (openingWidth / 2 + shutterWidth / 2 + .008f);
                                int shutter = appearance.Style is HouseStyle.WeaversHouse or HouseStyle.Burgage
                                    ? HouseAppearance.TimberColor : DoorColor;
                                Detail(shutterX, middle, .016f, shutterWidth, openingHeight, .035f,
                                    shutter, ResidenceModuleKind.Finish);
                                Detail(shutterX, middle - openingHeight * .25f, .038f,
                                    shutterWidth, .018f, .012f, frame, ResidenceModuleKind.Finish);
                            }
                    }
                }

                if (stone)
                {
                    foreach (int end in new[] { -1, 1 })
                        for (int course = 0; course < 2; course++)
                            Detail(end * (span / 2 - postWidth * .65f),
                                panel.Bottom + (course + .5f) * panel.Height / 2, .005f,
                                postWidth * 1.3f, panel.Height / 2 - .018f, .04f,
                                HouseAppearance.SillColor, ResidenceModuleKind.Wall);
                }
                if (boarded)
                    Detail(0, panel.Bottom + panel.Height * .72f, .025f,
                        span, .035f, .065f, HouseAppearance.TimberColor, ResidenceModuleKind.Frame);
            }

            // A continuous shadow rail and sparse paired corbels support the projecting eaves.
            Detail(0, block.Height - .018f, .019f, span, .036f, .065f, frame, ResidenceModuleKind.Frame);
            foreach (int end in new[] { -1, 1 })
                Detail(end * (span / 2 - postWidth * 1.5f), block.Height - .065f, .022f,
                    postWidth * .65f, .06f, .08f, frame, ResidenceModuleKind.Frame);
        }

        Face(true, -1); Face(true, 1); Face(false, -1); Face(false, 1);

        for (int step = 0; step < block.RoofSteps; step++)
        {
            var course = block.RoofCourse(step);
            float run = (block.CrosswiseRoof ? course.Size.Z : course.Size.X) * RoofReliefScale;
            float pitch = (block.CrosswiseRoof ? course.Size.X : course.Size.Z) * RoofReliefScale;
            float bottom = course.Center.Y - course.Size.Y / 2;
            bool ridge = step == block.RoofSteps - 1;
            const float verge = .025f;
            void Roof(float along, float across, float y, float length, float breadth, float height, int color)
            {
                var center = block.CrosswiseRoof ? new Vector3(across, y, along) : new Vector3(along, y, across);
                var size = block.CrosswiseRoof ? new Vector3(breadth, height, length) : new Vector3(length, height, breadth);
                Add(center, size, color, ResidenceModuleKind.Roof);
            }
            // Disjoint slabs exactly fill each canonical picking/collision course.
            // End-grain verges and a darker underside supply depth without a cube per texture patch.
            foreach (int end in new[] { -1, 1 })
                Roof(end * (run - verge) / 2, 0, course.Center.Y, verge, pitch,
                    course.Size.Y, ridge ? appearance.RoofCapColor : HouseAppearance.TimberColor);
            float innerRun = run - verge * 2;
            float band = ridge ? .025f : step == 0 ? .018f : .012f;
            Roof(0, 0, bottom + band / 2, innerRun, pitch, band,
                step == 0 ? HouseAppearance.FrameColor : appearance.RoofBlockShadeColor);
            Roof(0, 0, bottom + (band + course.Size.Y) / 2, innerRun, pitch, course.Size.Y - band,
                ridge ? appearance.RoofCapColor : appearance.RoofBlockColor);
        }
        return modules;
    }
}
