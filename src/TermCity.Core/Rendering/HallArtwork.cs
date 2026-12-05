using System.Numerics;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Rendering;

public readonly record struct HallLayout(float Width, float Depth, float Eaves, float DoorWidth, float DoorHeight);

public static class HallArtwork
{
    public const float Floor = .065f;
    public const float WallThickness = .06f;
    public const int InfillColor = 0x9d947f;

    public static float GateWidth(float scale) => Math.Max(.40f, .8f / scale);

    public static HallLayout Layout(float width, float depth, float scale)
    {
        if (!float.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        if (!float.IsFinite(width) || width < .55f) throw new ArgumentOutOfRangeException(nameof(width));
        if (!float.IsFinite(depth) || depth < .55f) throw new ArgumentOutOfRangeException(nameof(depth));
        return new(width * .7f, Math.Max(depth * .6f, .8f / scale + .12f), Math.Max(.7f, Floor + (WorldScale.HumanHeight + .3f) / scale),
            Math.Max(.32f, .8f / scale), Math.Max(.44f, (WorldScale.HumanHeight + .15f) / scale));
    }

    public static IReadOnlyList<HouseModelPart> Parts(HallLayout hall, bool frontOpen = true, bool rearOpen = true)
    {
        var parts = new List<HouseModelPart>();
        float w = hall.Depth, d = hall.Width, h = hall.Eaves;
        const float skin = WallThickness, post = .055f;
        void Add(float x, float y, float z, float sx, float sy, float sz, int color) =>
            parts.Add(new(new(z, y, x), new(sz, sy, sx), color, false));
        Add(0, .025f, 0, w, .05f, d, HouseAppearance.StoneColor);
        int boards = Math.Max(1, (int)MathF.Ceiling((w - .02f) / .055f));
        float boardWidth = (w - .02f) / boards;
        for (int board = 0; board < boards; board++)
            Add(-w / 2 + .01f + (board + .5f) * boardWidth, (.05f + Floor) / 2, 0,
                boardWidth - .003f, Floor - .05f, d - .02f,
                board % 3 == 0 ? PalisadeArtwork.WeatheredColor : PalisadeArtwork.CutShadeColor);
        float wallHeight = h - Floor;
        void Rubble(float across, float span, int side, bool end, bool inner = false)
        {
            int count = Math.Max(1, (int)MathF.Ceiling(span / .15f));
            float pitch = span / count;
            for (int course = 0; course < 3; course++)
                for (int stone = -1; stone < count; stone++)
                {
                    float left = Math.Max(-span / 2, -span / 2 + (stone + course % 2 * .5f) * pitch);
                    float right = Math.Min(span / 2, -span / 2 + (stone + 1 + course % 2 * .5f) * pitch);
                    if (right - left <= .006f) continue;
                    float along = across + (left + right) / 2;
                    float y = Floor + (course + .5f) * .055f;
                    float thickness = .02f + CellHash.Pick(stone + side * 13, course, 5) * .004f;
                    int color = CellHash.Pick(stone + side * 7, course, 3) switch
                    {
                        0 => HouseAppearance.StoneColor, 1 => 0x89877b, _ => 0x969d8f,
                    };
                    float surface = (end ? d : w) / 2 + (inner ? -skin - .002f : .005f);
                    if (end) Add(along, y, side * surface, right - left - .006f, .049f, thickness, color);
                    else Add(side * surface, y, along, thickness, .049f, right - left - .006f, color);
                }
        }
        foreach (int side in new[] { -1, 1 })
        {
            Add(side * (w - skin) / 2, Floor + wallHeight / 2, 0, skin, wallHeight, d,
                InfillColor);
            Rubble(0, d, side, end: false);
            Rubble(0, d, side, end: false, inner: true);
            foreach (float z in BuildingDetailLayout.Centers(d - post, post, .38f))
            {
                Add(side * (w / 2 + .018f), Floor + wallHeight / 2, z, post, wallHeight, post,
                    PalisadeArtwork.BarkShadeColor);
                Add(side * (w / 2 - skin - .006f), Floor + wallHeight / 2, z, .025f, wallHeight, post,
                    PalisadeArtwork.BarkShadeColor);
                foreach (float y in new[] { Floor + .20f, h - .11f })
                    Add(side * (w / 2 + .048f), y, z, .012f, .028f, post + .014f,
                        PalisadeArtwork.BraceColor);
            }
            foreach (float y in new[] { Floor + post / 2, h - post / 2 })
                Add(side * (w / 2 + .01f), y, 0, post, post, d, PalisadeArtwork.BarkShadeColor);
            foreach (int end in new[] { -1, 1 })
            {
                float pier = (w - hall.DoorWidth) / 2;
                Add(side * (hall.DoorWidth + pier) / 2, Floor + wallHeight / 2, end * (d - skin) / 2,
                    pier, wallHeight, skin, InfillColor);
                Rubble(side * (hall.DoorWidth + pier) / 2, pier, end, end: true);
                Add(side * (hall.DoorWidth + post) / 2, Floor + wallHeight / 2, end * d / 2,
                    post, wallHeight, post * 1.5f, PalisadeArtwork.BarkShadeColor);
                bool open = end > 0 ? frontOpen : rearOpen;
                Add(side * (open ? hall.DoorWidth / 2 + pier / 2 : hall.DoorWidth / 4),
                    Floor + hall.DoorHeight / 2, end * (d / 2 + .035f),
                    open ? Math.Min(pier - .02f, hall.DoorWidth / 2) : hall.DoorWidth / 2,
                    hall.DoorHeight, .035f, PalisadeArtwork.BarkColor);
            }
        }
        float lintel = h - Floor - hall.DoorHeight;
        foreach (int end in new[] { -1, 1 })
        {
            Add(0, h - lintel / 2, end * (d - skin) / 2, hall.DoorWidth, lintel, skin, InfillColor);
            Add(0, Floor + hall.DoorHeight + post / 2, end * d / 2, hall.DoorWidth + post * 2, post, post * 1.5f,
                PalisadeArtwork.BarkShadeColor);
        }
        foreach (float z in BuildingDetailLayout.Centers(d - .12f, .055f, .4f))
            Add(0, h - post / 2, z, w, post, post, PalisadeArtwork.BarkShadeColor);
        return parts;
    }
}
