using Godot;
using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Util;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private void BaileyHall(Vector3 center, float width, float depth, CellRect area, Pos anchor)
    {
        float gate = HallArtwork.GateWidth(_buildingModelScale);
        foreach (var part in PalisadeArtwork.Parts(width, depth,
            CellHash.Pick(anchor.X, anchor.Y, 1_000_003), gate, sideGates: true))
            Box(center + new Vector3(part.Center.X, part.Center.Y, part.Center.Z),
                new(part.Size.X, part.Size.Y, part.Size.Z), part.Color, anchor);
        var hall = HallArtwork.Layout(width, depth, _buildingModelScale);
        var steps = HallEntranceLayout.Steps(hall, _buildingModelScale);
        float courtWidth = area.Width * .93f, courtDepth = area.Height * .93f;
        float sideWidth = (courtWidth - hall.Width) / 2, endDepth = (courtDepth - hall.Depth) / 2;
        foreach (int side in new[] { -1, 1 })
        {
            if (sideWidth > 0)
            {
                float x = side * (courtWidth + hall.Width) / 4;
                if (side < 0)
                    Box(center + new Vector3(x, .035f, 0),
                        new(sideWidth, .06f, courtDepth), 0x8c8b74, anchor);
                else
                {
                    float opening = steps[0].Size.Z + .04f;
                    float wing = (courtDepth - opening) / 2;
                    if (wing > 0)
                        foreach (int end in new[] { -1, 1 })
                            Box(center + new Vector3(x, .035f, end * (opening + wing) / 2),
                                new(sideWidth, .06f, wing), 0x8c8b74, anchor);
                }
            }
            if (endDepth > 0)
                Box(center + new Vector3(0, .035f, side * (courtDepth + hall.Depth) / 4),
                    new(Math.Min(courtWidth, hall.Width), .06f, endDepth), 0x8c8b74, anchor);
        }
        int owner = _constructionGame?.Map.Index(anchor.X, anchor.Y) ?? -1;
        foreach (var part in HallArtwork.Parts(hall,
            _constructionGame?.Map.DoorOpen(owner, 0, true) ?? true,
            _constructionGame?.Map.DoorOpen(owner, 1, true) ?? true))
            Box(center + new Vector3(part.Center.X, part.Center.Y, part.Center.Z),
                new(part.Size.X, part.Size.Y, part.Size.Z), part.Color, anchor);
        foreach (var part in steps)
            Box(center + new Vector3(part.Center.X, part.Center.Y, part.Center.Z),
                new(part.Size.X, part.Size.Y, part.Size.Z), part.Color, anchor);
        CivicRoof(center + Vector3.Up * hall.Eaves, hall.Width + .14f, hall.Depth + .14f,
            .35f, 0x956b50, HallArtwork.InfillColor, anchor);
        foreach (int side in new[] { -1, 1 })
        foreach (int end in new[] { -1, 1 })
        {
            var post = center + new Vector3(end * width / 2, 0, side * (gate / 2 + .055f));
            foreach (var part in PalisadeArtwork.Panel(.20f, .08f, .76f,
                CellHash.Pick(anchor.X + end, anchor.Y + side, 1_000_003), roughTop: false))
                Box(post + new Vector3(part.Center.X, part.Center.Y, part.Center.Z),
                    new(part.Size.X, part.Size.Y, part.Size.Z), part.Color, anchor);
            Box(center + new Vector3(end * width / 2, .78f, side * (gate / 2 + .055f)),
                new(.22f, .04f, .10f), PalisadeArtwork.CutColor, anchor);
        }
        var crest = center + new Vector3(0, hall.Eaves - .09f, hall.Depth / 2 + .05f);
        Box(crest, new(.16f, .13f, .025f), PalisadeArtwork.BarkShadeColor, anchor);
        Box(crest + Vector3.Back * .02f, new(.065f, .075f, .02f), 0xc6bf9c, anchor);
    }

    private void CivicRoof(Vector3 center, float width, float depth, float rise, int roof, int gable, Pos anchor)
    {
        Roof(center, width, depth, rise, roof, anchor, gable);
        foreach (int side in new[] { -1, 1 })
            Box(center + new Vector3(0, -.015f, side * (depth / 2 - .025f)),
                new(width, .045f, .05f), HouseAppearance.TimberColor, anchor);
        foreach (float x in BuildingDetailLayout.Centers(width - .02f, .18f, .20f))
            Box(center + new Vector3(x, rise + .012f, 0), new(.18f, .035f, .09f), roof, anchor);
    }

    private void TowerDetails(Vector3 center, int sx, int sz, Pos anchor)
    {
        float half = BuildingDetailLayout.TowerWidth / 2;
        foreach (float y in new[] { .22f, .92f })
            Box(center + Vector3.Up * y, new(BuildingDetailLayout.TowerWidth + .035f, .045f,
                BuildingDetailLayout.TowerWidth + .035f), 0xc6bf9c, anchor);
        foreach (bool alongX in new[] { false, true })
        {
            var at = center + new Vector3(alongX ? 0 : sx * (half + .004f), .65f,
                alongX ? sz * (half + .004f) : 0);
            Box(at, alongX ? new(.055f, .22f, .018f) : new(.018f, .22f, .055f), 0x35494b, anchor);
            Box(at - Vector3.Up * .13f, alongX ? new(.12f, .035f, .04f) : new(.04f, .035f, .12f),
                0xc6bf9c, anchor);
        }
    }

    private void WellDetails(Vector3 center, CellRect area, Pos anchor)
    {
        Box(center + new Vector3(0, 1.75f, 0), new(1.52f, .10f, .10f), HouseAppearance.TimberColor, anchor);
        Box(center + new Vector3(0, 1.25f, 0), new(.035f, .90f, .035f), 0xa69666, anchor);
        Box(center + new Vector3(.82f, 1.60f, 0), new(.08f, .30f, .08f), HouseAppearance.TimberColor, anchor);
        Box(center + new Vector3(.93f, 1.45f, 0), new(.24f, .08f, .08f), HouseAppearance.SillColor, anchor);
        var trough = center + new Vector3(-1.12f, .20f, .18f);
        Box(trough, new(.40f, .30f, .90f), 0xa4a599, anchor);
        Box(trough + Vector3.Up * .16f, new(.28f, .025f, .76f), 0x304b53, anchor);
        if (area.Width < 4 || area.Height < 4) return;
        foreach (int side in new[] { -1, 1 })
        {
            var bed = center + new Vector3(side * (area.Width / 2f - .55f), .035f, -.65f);
            Box(bed, new(.70f, .06f, 1.40f), 0x4d6241, anchor);
            foreach (float z in new[] { -.42f, 0, .42f })
            {
                var flower = bed + new Vector3(side * .10f, .13f, z);
                Box(flower, new(.045f, .22f, .045f), 0x536b42, anchor);
                Box(flower + Vector3.Up * .12f, new(.18f, .065f, .18f),
                    z == 0 ? 0xb5a570 : 0x9e8593, anchor);
            }
        }
    }

    private void CommonLandDetails(Vector3 center, float width, float depth, bool charcoal, Pos anchor)
    {
        if (charcoal)
        {
            var kiln = center + new Vector3(width * .18f, 0, depth * .12f);
            for (int tier = 0; tier < 3; tier++)
                Box(kiln + new Vector3(0, .07f + tier * .13f, 0),
                    new(width * (.6f - tier * .13f), .14f, depth * (.6f - tier * .13f)), 0x384446, anchor);
            Box(kiln + new Vector3(0, .46f, 0), new(.12f, .06f, .12f), 0x453526, anchor);
            foreach (int row in new[] { 0, 1 })
                for (int log = 0; log < 3 - row; log++)
                    Box(center + new Vector3(-width * .34f, .10f + row * .12f,
                        (log - (2 - row) / 2f) * .13f), new(.30f, .11f, .11f),
                        PalisadeArtwork.BarkColor, anchor);
            return;
        }
        Box(center + new Vector3(0, .52f, 0), new(.045f, 1.04f, .045f), HouseAppearance.TimberColor, anchor);
        Box(center + new Vector3(.1f, 1.0f, 0), new(.24f, .12f, .025f), 0x996454, anchor);
        foreach (int side in new[] { -1, 1 })
        {
            var bench = center + new Vector3(side * width * .32f, 0, depth * .30f);
            Box(bench + Vector3.Up * .16f, new(.12f, .035f, .32f), HouseAppearance.SillColor, anchor);
            foreach (int end in new[] { -1, 1 })
                Box(bench + new Vector3(0, .08f, end * .11f), new(.08f, .16f, .045f),
                    HouseAppearance.TimberColor, anchor);
        }
    }

    private void CivicDetails(Vector3 center, float width, float depth, float height, BuildingType type,
        bool church, Pos anchor)
    {
        if (church)
        {
            foreach (int side in new[] { -1, 1 })
                foreach (float z in BuildingDetailLayout.Centers(depth - .22f, .09f, .40f))
                {
                    Box(center + new Vector3(side * (width / 2 + .035f), height * .32f, z),
                        new(.12f, height * .64f, .10f), 0xa4a599, anchor);
                    Box(center + new Vector3(side * (width / 2 + .035f), height * .65f, z),
                        new(.14f, .045f, .12f), 0xc6bf9c, anchor);
                }
            return;
        }
        if (type.Name == "Granary")
        {
            foreach (int side in new[] { -1, 1 })
                foreach (float x in BuildingDetailLayout.Centers(width - .16f, .08f, .28f))
                {
                    var vent = center + new Vector3(x, height * .78f, side * (depth / 2 + .025f));
                    Box(vent, new(.10f, .11f, .025f), HouseAppearance.TimberColor, anchor);
                    foreach (float y in new[] { -.025f, .025f })
                        Box(vent + new Vector3(0, y, side * .02f), new(.08f, .015f, .02f),
                            HouseAppearance.SillColor, anchor);
                }
            return;
        }
        int sign = type.Service switch
        {
            ServiceKind.Health => 0x996454,
            ServiceKind.Education => 0xa69666,
            ServiceKind.Police => 0x59777d,
            ServiceKind.Fire => 0x996454,
            ServiceKind.Trade => 0xa69666,
            _ => 0x64808a,
        };
        if (type.Service == ServiceKind.Defence) return;
        float signX = width * .31f, zFront = depth / 2 + .08f;
        Box(center + new Vector3(signX, height * .75f, zFront), new(.20f, .15f, .045f),
            HouseAppearance.TimberColor, anchor);
        Box(center + new Vector3(signX, height * .75f, zFront + .03f), new(.14f, .09f, .02f), sign, anchor);
        if (type.Name is "Apothecary" or "Hospice" or "Infirmary")
            foreach (int side in new[] { -1, 1 })
            {
                var bed = center + new Vector3(side * width * .36f, .10f, depth / 2 + .12f);
                Box(bed, new(.20f, .12f, .16f), HouseAppearance.SillColor, anchor);
                Box(bed + Vector3.Up * .09f, new(.16f, .08f, .12f), 0x4e7646, anchor);
            }
        if (type.Name == "Fire Watch")
            foreach (int side in new[] { -1, 1 })
            {
                var bucket = center + new Vector3(side * width * .3f, .12f, depth / 2 + .12f);
                Box(bucket, new(.12f, .18f, .12f), HouseAppearance.SillColor, anchor);
                Box(bucket + Vector3.Up * .095f, new(.09f, .012f, .09f), 0x304b53, anchor);
            }
    }
}
