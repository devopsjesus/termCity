using Godot;
using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private CityGame? _constructionGame;
    private int _constructionRevision = -1;
    private Node3D? _constructionCrewRoot;
    private readonly Dictionary<int, MultiMeshInstance3D> _constructionCrewInstances = [];
    private readonly Dictionary<int, List<Transform3D>> _constructionCrewBatches = [];
    private (CityGame Game, int Revision, int MapVersion, double Seconds, Vector3 Camera)? _constructionCrewState;
    internal int ConstructionWorkersDrawn { get; private set; }

    private void ConstructionHouse(CellRect area, BuildingType type, Pos anchor, Vector3 center,
        ResidentialConstruction site)
    {
        var appearance = HouseAppearance.At(type, anchor.X, anchor.Y);
        foreach (var part in appearance.BaseParts(area.Width, area.Height, type.Level))
            Part(part);
        if (site.Step < 8)
        {
            var dimensions = appearance.OnPlot(area.Width, area.Height, type.Level);
            for (int layer = 0; layer < 3; layer++)
                Box(center + new Vector3(-dimensions.Width * .3f, .09f + layer * .065f, dimensions.Depth / 2 + .035f),
                    new(.32f, .06f, .07f), HouseAppearance.TimberColor, anchor);
        }
        if (site.Step < 2) return;
        var blocks = appearance.BlocksOnPlot(area.Width, area.Height, type.Level);
        for (int index = 0; index < blocks.Count; index++)
        {
            var block = blocks[index];
            var origin = new Vector3(block.X, 0, block.Z);
            foreach (var module in ResidenceArtwork.Modules(appearance, block, entrance: index == 0))
            {
                var part = module.Part;
                if (part.Roof)
                {
                    if (site.Step < 8) continue;
                    if (site.Step == 8 && part.Center.Y > block.Height + block.RoofRise * .55f) continue;
                }
                else if (site.Step < 4)
                {
                    if (module.Kind != ResidenceModuleKind.Frame) continue;
                    if (site.Step == 2 && part.Center.Y > block.Height * .55f) continue;
                }
                else if (site.Step < 8 && module.Kind == ResidenceModuleKind.Finish) continue;
                else if (site.Step == 4 && module.Kind == ResidenceModuleKind.Wall &&
                    part.Center.Y - part.Size.Y / 2 >= block.Height * .5f) continue;
                var placed = part with { Center = part.Center + new System.Numerics.Vector3(origin.X, origin.Y, origin.Z) };
                if (site.Step == 4 && module.Kind == ResidenceModuleKind.Wall)
                {
                    float bottom = part.Center.Y - part.Size.Y / 2;
                    float height = Math.Min(part.Size.Y, block.Height * .5f - bottom);
                    placed = placed with
                    {
                        Center = new(placed.Center.X, bottom + height / 2, placed.Center.Z),
                        Size = new(part.Size.X, height, part.Size.Z),
                    };
                }
                Part(placed);
            }
            if (site.Step is >= 6 and <= 8)
            {
                float across = block.CrosswiseRoof ? block.Width : block.Depth;
                float along = block.CrosswiseRoof ? block.Depth : block.Width;
                foreach (float position in BuildingDetailLayout.Centers(along, .06f, .35f)
                    .Where((_, rafter) => site.Step > 6 || rafter % 2 == 0))
                    foreach (int side in new[] { -1, 1 })
                    {
                        var a = origin + new Vector3(side * across * .49f, block.Height + .02f, position);
                        var b = origin + new Vector3(0, block.Height + block.RoofRise * .92f, position);
                        if (!block.CrosswiseRoof)
                        {
                            a = origin + new Vector3(position, block.Height + .02f, side * across * .49f);
                            b = origin + new Vector3(position, block.Height + block.RoofRise * .92f, 0);
                        }
                        var delta = b - a;
                        var transform = new Transform3D(Basis.LookingAt(delta, Vector3.Up).Scaled(new(.045f, .045f, delta.Length())),
                            center + (a + b) / 2);
                        // Box uses the same building transform and records physical/picking geometry.
                        var previous = _buildingTransform;
                        _buildingTransform = previous * new Transform3D(transform.Basis.Orthonormalized(), transform.Origin -
                            transform.Basis.Orthonormalized() * transform.Origin);
                        try { Box(transform.Origin, new(.045f, .045f, delta.Length()), HouseAppearance.TimberColor, anchor); }
                        finally { _buildingTransform = previous; }
                    }
            }
        }

        if (site.Step >= 9)
            for (int index = 0; index < blocks.Count; index++)
                DrawTimberHomeDetails(type, blocks[index], index == 0, anchor,
                    center + new Vector3(blocks[index].X, 0, blocks[index].Z));

        void Part(HouseModelPart part)
        {
            if (part.Size.X <= 0 || part.Size.Y <= 0 || part.Size.Z <= 0) return;
            Box(center + new Vector3(part.Center.X, part.Center.Y, part.Center.Z),
                new(part.Size.X, part.Size.Y, part.Size.Z), part.Color, anchor);
        }
    }

    private void SyncConstructionCrews(GameSession session)
    {
        var game = session.Game;
        if (game.ResidentialConstruction.Count == 0 && _constructionCrewRoot is null) return;
        var camera = _heroCamera ? _camera.Position :
            new Vector3(session.CameraX + _cameraOffset.X + session.ViewWidth * session.Stride / 2f, 0,
                session.CameraY + _cameraOffset.Y + session.ViewHeight * session.Stride / 2f);
        double seconds = game.ResidentialConstruction.Values.Sum(site => site.Seconds);
        var state = (game, game.ConstructionRevision, game.MapVersion, seconds, camera);
        if (_constructionCrewState == state) return;
        _constructionCrewState = state;
        foreach (var batch in _constructionCrewBatches.Values) batch.Clear();
        ConstructionWorkersDrawn = 0;
        foreach (var site in game.ResidentialConstruction.Values
            .OrderBy(site => camera.DistanceSquaredTo(new(site.Area.X + site.Area.Width / 2f, camera.Y, site.Area.Y + site.Area.Height / 2f))))
        {
            if (ConstructionWorkersDrawn >= 8) break;
            if (site.Area.Width < 3 || site.Area.Height < 3) continue;
            // Removed or replaced plots await construction cleanup on the next simulation update.
            if (game.Map.BuildingAt(site.Anchor.X, site.Anchor.Y) is not { } type ||
                type.Id != site.BuildingId || game.Map.BuildingFootprintAt(site.Anchor.X, site.Anchor.Y) != site.Area)
                continue;
            var center = BuildingEntranceLayout.Center(game.Map, site.Area, type);
            if (new Vector2(camera.X, camera.Z).DistanceTo(new(center.X, center.Z)) > 32 ||
                !new Rect2(Vector2.Zero, DisplaySize).Grow(100).HasPoint(ScreenPoint(new(center.X, center.Y, center.Z))))
                continue;
            for (int worker = 0; worker < 2; worker++)
            {
                float phase = (float)site.Seconds * 2 + worker * 2.4f;
                bool carrying = site.Step < 4 || site.Step is 6 or 7;
                float travel = carrying ? (MathF.Sin(phase * .3f) + 1) * .10f : 0;
                float x = center.X + (worker == 0 ? -.47f : .47f) * site.Area.Width;
                float z = site.Area.Y + site.Area.Height * (.88f - travel);
                if (!game.Map.InBounds((int)x, (int)z) || !game.Map.TerrainAt((int)x, (int)z).Buildable) continue;
                float y = RenderedGroundHeight(game.Map, x, z);
                Worker(new(x, y, z), phase, carrying, worker);
                ConstructionWorkersDrawn++;
            }
        }
        if (_constructionCrewRoot is null)
        {
            _constructionCrewRoot = new Node3D();
            _viewport.AddChild(_constructionCrewRoot);
        }
        SyncSiegeBatches(_constructionCrewRoot, _constructionCrewInstances, _constructionCrewBatches, buffered: true);
        RequestRender();
    }

    private void Worker(Vector3 feet, float phase, bool carrying, int variation)
    {
        float scale = WorldScale.HumanHeight / 1.35f;
        float bend = carrying ? 0 : (MathF.Sin(phase) + 1) * .17f;
        void BoxPart(Vector3 at, Vector3 size, int color) => CrewBox(feet + at * scale, size * scale, color);
        BoxPart(new(0, .78f, -bend * .3f), new(.32f, .43f, .22f), variation == 0 ? 0x79634b : 0x68503b);
        BoxPart(new(0, 1.16f, -bend * .6f), new(.23f, .25f, .23f), 0xb3a58a);
        float armLift = carrying ? .85f : .35f + (MathF.Sin(phase) + 1) * .55f;
        Vector3 rightHand = default;
        foreach (int side in new[] { -1, 1 })
        {
            float stride = carrying ? side * MathF.Cos(phase * .3f) * MathF.Sin(phase) * .1f : 0;
            var hip = new Vector3(side * .10f, .57f, 0);
            var ankle = new Vector3(side * .10f, .04f, stride);
            float kneeBend = MathF.Sqrt(.275f * .275f - hip.DistanceSquaredTo(ankle) / 4);
            var knee = (hip + ankle) / 2 + Vector3.Forward * kneeBend;
            Segment(feet + hip * scale, feet + knee * scale, .13f * scale, 0x514637);
            Segment(feet + knee * scale, feet + ankle * scale, .11f * scale, 0x514637);
            BoxPart(ankle, new(.14f, .08f, .19f), 0x514637);
            var shoulder = new Vector3(side * .21f, .94f, -.02f);
            float lift = carrying || side > 0 ? armLift : .15f;
            var elbow = shoulder + new Vector3(0, -MathF.Cos(lift), -MathF.Sin(lift)) * .24f;
            var hand = elbow + new Vector3(0, -MathF.Cos(lift + .9f), -MathF.Sin(lift + .9f)) * .23f;
            if (side > 0) rightHand = hand;
            Segment(feet + shoulder * scale, feet + elbow * scale, .105f * scale, 0x79634b);
            Segment(feet + elbow * scale, feet + hand * scale, .085f * scale, 0xb3a58a);
        }
        if (carrying) BoxPart(new(0, rightHand.Y, rightHand.Z), new(.7f, .08f, .10f), HouseAppearance.TimberColor);
        else
        {
            var grip = feet + rightHand * scale;
            var shaft = new Vector3(0, MathF.Cos(armLift * .45f), -MathF.Sin(armLift * .45f));
            Segment(grip - shaft * .1f, grip + shaft * .22f, .035f, HouseAppearance.TimberColor);
            CrewBox(grip + shaft * .22f, new(.15f, .075f, .075f), HouseAppearance.StoneColor);
        }
    }

    private void Segment(Vector3 a, Vector3 b, float width, int color)
    {
        var delta = b - a;
        var direction = delta.Normalized();
        var up = Math.Abs(direction.Y) > .98f ? Vector3.Right : Vector3.Up;
        var transform = new Transform3D(Basis.LookingAt(direction, up).Scaled(new(width, width, delta.Length())), (a + b) / 2);
        if (!_constructionCrewBatches.TryGetValue(color, out var batch)) _constructionCrewBatches[color] = batch = [];
        batch.Add(transform);
    }

    private void CrewBox(Vector3 position, Vector3 size, int color)
    {
        if (!_constructionCrewBatches.TryGetValue(color, out var batch)) _constructionCrewBatches[color] = batch = [];
        batch.Add(new(Basis.Identity.Scaled(size), position));
    }
}
