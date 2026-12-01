using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private ObjectBatchKey _standardHouseFoundation;
    internal int StandardHouseStageCount => _standardHouseStages.Count;
    internal int StandardHouseStageTriangles(int phase) => _standardHouseStages[phase].Faces.Length / 3;
    internal int StandardHouseStageMeshTriangles(int phase) => _standardHouseStages[phase].Batches
        .Concat(_standardHouseStages[phase].DoorBatches).Sum(batch => _buildingMeshes[batch.Model].GetFaces().Length / 3);
    internal int StandardHousePreviewTriangles => _indicators.GetChildren().OfType<MeshInstance3D>()
        .Where(node => _standardHouseStages[10].Batches.Concat(_standardHouseStages[10].DoorBatches)
            .Any(batch => node.Mesh == _buildingMeshes[batch.Model]))
        .Sum(node => node.Mesh!.GetFaces().Length / 3);
    internal bool StandardHouseStageUsesPackMaterials(int phase) => _standardHouseStages[phase].Batches
        .Concat(_standardHouseStages[phase].DoorBatches).All(batch =>
        {
            var material = _quaterniusModelMaterials[batch.Model];
            return new[] { material.AlbedoTexture, material.NormalTexture, material.RoughnessTexture }
                .All(texture => texture is null || texture.ResourcePath.StartsWith(QuaterniusAssetPath, StringComparison.Ordinal)) &&
                _buildingMeshes[batch.Model].SurfaceGetMaterial(0) == material;
        });

    private static int StandardHouseConstructionStage(HouseModule part, StringName material)
    {
        string asset = part.Asset;
        if (asset.StartsWith("Floor_", StringComparison.Ordinal) || asset.EndsWith("FireFloor", StringComparison.Ordinal)) return 0;
        if (asset.StartsWith("Wall_", StringComparison.Ordinal) || asset.StartsWith("Corner_", StringComparison.Ordinal))
            return part.Position.Z < 0 ? 2 : Math.Abs(part.Position.X) >= 4.9f ? 4 : 5;
        if (asset.EndsWith("Flue", StringComparison.Ordinal)) return 5;
        if (asset == "@PackRoof") return material.ToString() == "MI_WoodTrim" ? 6 : 8;
        if (asset.StartsWith("Roof_Front_", StringComparison.Ordinal)) return 6;
        if (asset.EndsWith("Flashing", StringComparison.Ordinal)) return 8;
        return 10;
    }

    private static Vector3[] ImportedSurfaceFaces(Mesh mesh, int surface, Transform3D transform)
    {
        using var arrays = mesh.SurfaceGetArrays(surface);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        return indices.Length == 0 ? points.Select(p => transform * p).ToArray() :
            indices.Select(index => transform * points[index]).ToArray();
    }

    private void PrepareStandardHouseFoundation()
    {
        var material = _quaterniusSourceMaterials["MI_UnevenBrick"].Duplicate() as StandardMaterial3D ??
            throw new InvalidOperationException("The house foundation requires the loaded pack stone material.");
        material.Uv1Triplanar = true;
        material.Uv1WorldTriplanar = true;
        material.Uv1Scale = Vector3.One * .35f;
        material.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
        _quaterniusOwnedMaterials.Add(material);
        using var cube = new BoxMesh { Size = Vector3.One };
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.AppendFrom(cube, 0, Transform3D.Identity);
        tool.SetMaterial(material);
        var mesh = tool.Commit() ?? throw new InvalidOperationException("The pack-stone foundation mesh is empty.");
        int model = _buildingMeshes.Count + 1;
        _buildingMeshes.Add(model, mesh);
        _quaterniusModelMaterials.Add(model, material);
        _quaterniusMeshBytes += ImportedMeshBytes(mesh, 0);
        _standardHouseFoundation = new(0, model);
    }

    private void StandardHouseFoundation(GameMap map, CellRect area, Transform3D placement, Pos anchor)
    {
        var shell = _standardHouseStages[5].Bounds;
        var body = TransformBounds(placement, new(new(shell.Position.X, 0, shell.Position.Z),
            new(shell.Size.X, 0, shell.Size.Z)));
        float top = placement.Origin.Y - .01f * StandardHouseLayout.Scale;
        foreach (var cell in area.Cells())
        {
            float left = Math.Max(cell.X, body.Position.X), right = Math.Min(cell.X + 1, body.End.X);
            float back = Math.Max(cell.Y, body.Position.Z), front = Math.Min(cell.Y + 1, body.End.Z);
            if (right <= left || front <= back) continue;
            float lower = NaturalFoundationMinimum(map, new(cell.X, cell.Y, 1, 1));
            foreach (float x in new[] { left + .002f, right - .002f })
                foreach (float z in new[] { back + .002f, front - .002f })
                    lower = Math.Min(lower, RenderedGroundHeight(map, x, z));
            if (top - lower < .015f) continue;
            var size = new Vector3(right - left, top - lower + .02f, front - back);
            var center = new Vector3((left + right) / 2, (top + lower - .02f) / 2, (back + front) / 2);
            var transform = new Transform3D(Basis.Identity.Scaled(size), center);
            if (_drawingPreview)
            {
                _indicators.AddChild(new MeshInstance3D
                {
                    Name = "PackStoneFoundationPreview", Mesh = _buildingMeshes[_standardHouseFoundation.Model],
                    MaterialOverride = _quaterniusModelMaterials[_standardHouseFoundation.Model], Transform = transform,
                });
                continue;
            }
            if (_objectCapture is { AllowBuildingMeshes: true } render)
            {
                if (!render.Models.TryGetValue(_standardHouseFoundation, out var instances))
                    render.Models.Add(_standardHouseFoundation, instances = []);
                instances.Add(transform);
            }
            else if (_objectCapture is null)
                _world.AddChild(new MeshInstance3D
                {
                    Mesh = _buildingMeshes[_standardHouseFoundation.Model],
                    MaterialOverride = _quaterniusModelMaterials[_standardHouseFoundation.Model], Transform = transform,
                });
            var bounds = new Aabb(center - size / 2, size);
            _boxes.Add((bounds, anchor, HouseAppearance.StoneColor));
            _pickBoxes.Add((bounds, anchor, HouseAppearance.StoneColor));
            _foundations.Add((bounds, anchor));
            _structureHighlightBoxes.Add((transform, anchor));
        }
    }
}
