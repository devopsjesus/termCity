using Godot;
using TermCity.Core.Rendering;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    internal TerrainStudyTreatment TerrainTreatment { get; init; } = TerrainStudyTreatment.Balanced;

    private void ConfigureTerrainStudy()
    {
        if (!TerrainStudyFixture.LitInfrastructure(TerrainTreatment)) return;
        foreach (var material in new[] { _roadMaterial, _cliffMaterial })
        {
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel;
            material.Roughness = 1;
            material.MetallicSpecular = 0;
        }
    }

    internal bool TerrainStudyNormalsCorrect => TerrainStudyNormalError is null;

    internal string? TerrainStudyNormalError
    {
        get
        {
            foreach (var (key, chunk) in _roadChunks)
                foreach (var (name, mesh) in new[]
                {
                    ("ground", chunk.Ground),
                    ("road", chunk.Roads),
                    ("bank", chunk.Banks),
                })
                {
                    if (mesh is null || mesh.GetSurfaceCount() == 0) continue;
                    for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                    {
                        string surfaceName = name;
                        if (name == "ground" && mesh.SurfaceGetMaterial(surface) != _groundMaterials[key].Material)
                            surfaceName = surface == chunk.RoadSurface ? "road" : "bank";
                        using var arrays = mesh.SurfaceGetArrays(surface);
                        if (arrays[(int)Mesh.ArrayType.Normal].VariantType != Variant.Type.PackedVector3Array)
                            return $"{key} {surfaceName} surface {surface} has no packed normals.";
                        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                        if (vertices.Length != normals.Length)
                            return $"{key} {surfaceName} surface {surface} has {vertices.Length} vertices and {normals.Length} normals.";
                        var indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
                            ? Enumerable.Range(0, vertices.Length).ToArray()
                            : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                        for (int i = 0; i < indices.Length; i += 3)
                        {
                            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                            var cross = (vertices[b] - vertices[a]).Cross(vertices[c] - vertices[a]);
                            if (cross.LengthSquared() < 1e-10f) continue;
                            bool invalidNormal = !normals[a].IsFinite() || normals[a].LengthSquared() < .99f;
                            bool verticalFace = cross.Y * cross.Y <= cross.LengthSquared() * 1e-6f;
                            bool invalidWinding = surfaceName == "ground"
                                ? verticalFace
                                    ? cross.Dot(normals[a]) > .000001f
                                    : cross.Y > .000001f || normals[a].Y <= 0
                                : cross.Dot(normals[a]) > .000001f;
                            if (invalidNormal || invalidWinding)
                                return $"{key} {surfaceName} surface {surface} triangle {i / 3} vertices={vertices[a]},{vertices[b]},{vertices[c]} normal={normals[a]} cross={cross}.";
                        }
                    }
                }
            return null;
        }
    }
}
