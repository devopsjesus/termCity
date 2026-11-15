using Godot;
using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.Simulation;
using TermCity.Core.Session;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    internal TimberDetailMode TimberDetails { get; init; } = TimberDetailMode.Mesh;
    private readonly Dictionary<(TimberHomeDetail Detail, int Variant), BuildingMeshTemplate> _timberDetailTemplates = [];
    internal int TimberDetailsInstanced { get; private set; }
    private IEnumerable<BuildingMeshTemplate> BuildingMeshTemplates =>
        _buildingMeshTemplates.Values.Concat(_timberDetailTemplates.Values);

    private bool DrawTimberHomeDetails(BuildingType type, HouseBlock block, bool entrance, Pos anchor, Vector3 origin)
    {
        if (type.Name != "Timber Home" || TimberDetails == TimberDetailMode.Off) return false;
        int variant = TimberHomeArtwork.VariantAt(anchor);
        foreach (var attachment in TimberHomeArtwork.Attachments(block, entrance, variant))
        {
            var basis = attachment.Rotation switch
            {
                1 => new Basis(Vector3.Forward, Vector3.Up, Vector3.Right),
                3 => new Basis(Vector3.Back, Vector3.Up, Vector3.Left),
                _ => Basis.Identity,
            };
            var at = attachment.Position;
            var local = new Transform3D(basis, origin + new Vector3(at.X, at.Y, at.Z));
            var parts = TimberHomeArtwork.Parts(attachment.Detail, attachment.Variant);
            if (TimberDetails == TimberDetailMode.Mesh && !_drawingPreview &&
                _objectCapture is { AllowBuildingMeshes: true } target)
            {
                var key = (attachment.Detail, attachment.Variant);
                if (!_timberDetailTemplates.TryGetValue(key, out var template))
                {
                    var geometry = new ObjectGeometry();
                    var previous = _buildingTransform;
                    _objectCapture = geometry;
                    _buildingTransform = Transform3D.Identity;
                    try { Emit(); }
                    finally { _objectCapture = target; _buildingTransform = previous; }
                    template = BakeBuildingGeometry(geometry);
                    _timberDetailTemplates.Add(key, template);
                }
                PlaceBuildingTemplate(template, _buildingTransform * local, anchor, target);
                TimberDetailsInstanced++;
            }
            else
            {
                var previous = _buildingTransform;
                _buildingTransform *= local;
                try { Emit(); }
                finally { _buildingTransform = previous; }
            }

            void Emit()
            {
                foreach (var part in parts)
                    Box(new(part.Center.X, part.Center.Y, part.Center.Z),
                        new(part.Size.X, part.Size.Y, part.Size.Z), part.Color, anchor);
            }
        }
        return true;
    }

    internal void ValidateTimberDetailConstruction(GameSession session)
    {
        var type = session.Game.Map.Content.Buildings.Get("Timber Home");
        var area = new CellRect(0, 0, 1, 1);
        var previousTransform = _buildingTransform;
        if (_objectCapture is not null) throw new InvalidOperationException("Construction validation requires idle emission.");
        try
        {
            _buildingTransform = Transform3D.Identity;
            foreach (int stage in new[] { 8, 9 })
            {
                var geometry = new ObjectGeometry();
                _objectCapture = geometry;
                ConstructionHouse(area, type, new(0, 0), Vector3.Zero, new(new(0, 0), area, type.Id, stage * 10, 100));
                bool flowers = geometry.Boxes.Any(part => part.Color is HouseAppearance.FlowerRoseColor or
                    HouseAppearance.FlowerGoldColor or HouseAppearance.FlowerCreamColor);
                if (flowers != (TimberDetails != TimberDetailMode.Off && stage == 9))
                    throw new InvalidOperationException("Planters and flowers must appear only in the final construction stage.");
            }
        }
        finally { _objectCapture = null; _buildingTransform = previousTransform; }
        GD.Print("TERMCITY_TIMBER_DETAIL_STAGES_OK early=absent final=canonical collision=detailed");
    }
}
