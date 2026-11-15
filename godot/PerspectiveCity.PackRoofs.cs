using Godot;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private readonly Dictionary<int, ArrayMesh> _packRoofs = [];
    private readonly Dictionary<int, Vector3[]> _packRoofFaces = [];
    private readonly Dictionary<int, float> _packRoofPeaks = [];

    private static PackedScene HouseScene(Dictionary<string, PackedScene> scenes, string asset)
    {
        if (scenes.TryGetValue(asset, out var retained)) return retained;
        var scene = GD.Load<PackedScene>(QuaterniusAssetPath + asset + ".gltf") ??
            throw new IOException($"Could not load pack module {asset}; import the trial assets first.");
        scenes.Add(asset, scene);
        return scene;
    }

    private void PreparePackRoofs(Dictionary<string, PackedScene> scenes, IEnumerable<int> variants)
    {
        foreach (int variant in variants)
        {
            string asset = variant == 0 ? "Roof_RoundTiles_6x14" :
                variant == 1 ? "Roof_RoundTiles_6x10" : "Roof_RoundTiles_6x12";
            var pose = new Transform3D(ModuleBasis(variant == 2 ? 0 : 1), Vector3.Up * (variant == 1 ? 3 : 6));
            var instance = HouseScene(scenes, asset).Instantiate<Node3D>();
            var original = new List<Vector3>();
            var surfaces = new List<(Mesh Mesh, int Surface, Transform3D Transform)>();
            try
            {
                foreach (var (node, transform) in ImportedMeshes(instance, pose))
                {
                    var mesh = node.Mesh ?? throw new InvalidOperationException("Pack roof has no mesh.");
                    original.AddRange(mesh.GetFaces().Select(p => transform * p));
                    for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                        surfaces.Add((mesh, surface, transform));
                }
                _packRoofFaces.Add(variant, original.ToArray());
                _packRoofPeaks.Add(variant, original.Max(p => p.Y));
                var edited = new ArrayMesh();
                _referenceSourceMeshes.Add(edited);
                foreach (var source in surfaces)
                    AppendPackRoofSurface(edited, source.Mesh, source.Surface, source.Transform, variant);
                _packRoofs.Add(variant, edited);
                GD.Print($"TERMCITY_PACK_ROOF variant={variant} asset={asset} source-triangles={original.Count / 3} " +
                    $"retained-triangles={edited.GetFaces().Length / 3} uv=source normals=source cutouts=architectural");
            }
            finally { instance.Free(); }
        }
    }

    private void AppendPackRoofSurface(ArrayMesh destination, Mesh source, int surface,
        Transform3D transform, int variant)
    {
        using var arrays = source.SurfaceGetArrays(surface);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var uv2 = arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
        var tangents = arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var points = vertices.Select(p => transform * p).ToArray();
        var normalBasis = transform.Basis.Inverse().Transposed();
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        int emitted = 0;
        for (int i = 0; i < (indices.Length == 0 ? vertices.Length : indices.Length); i += 3)
        {
            int a = indices.Length == 0 ? i : indices[i];
            int b = indices.Length == 0 ? i + 1 : indices[i + 1];
            int c = indices.Length == 0 ? i + 2 : indices[i + 2];
            var ab = points[b] - points[a]; var ac = points[c] - points[a];
            static double Dot(Vector3 x, Vector3 y) => (double)x.X * y.X + (double)x.Y * y.Y + (double)x.Z * y.Z;
            double aa = Dot(ab, ab), bb = Dot(ab, ac), cc = Dot(ac, ac), denominator = aa * cc - bb * bb;
            if (denominator <= 0)
                throw new InvalidOperationException("A pack roof contains a degenerate source triangle.");
            void Vertex(Vector3 point)
            {
                var relative = point - points[a];
                double d = Dot(relative, ab), e = Dot(relative, ac);
                float wb = (float)((cc * d - bb * e) / denominator), wc = (float)((aa * e - bb * d) / denominator);
                float wa = 1 - wb - wc;
                tool.SetNormal((normalBasis * (normals[a] * wa + normals[b] * wb + normals[c] * wc)).Normalized());
                tool.SetUV(uv[a] * wa + uv[b] * wb + uv[c] * wc);
                if (uv2.Length > 0) tool.SetUV2(uv2[a] * wa + uv2[b] * wb + uv2[c] * wc);
                if (tangents.Length > 0)
                {
                    Vector3 Tangent(int index) => new(tangents[index * 4], tangents[index * 4 + 1], tangents[index * 4 + 2]);
                    var tangent = (transform.Basis * (Tangent(a) * wa + Tangent(b) * wb + Tangent(c) * wc)).Normalized();
                    tool.SetTangent(new(tangent, tangents[a * 4 + 3]));
                }
                tool.AddVertex(point);
                emitted++;
            }
            RoofWithoutFlue([points[a], points[b], points[c]], variant, (p, q, r) =>
            {
                Vertex(p); Vertex(q); Vertex(r);
            });
        }
        if (emitted == 0) throw new InvalidOperationException("Architectural trimming removed a complete pack roof surface.");
        if (tangents.Length == 0) tool.GenerateTangents();
        tool.Index();
        tool.SetMaterial(source.SurfaceGetMaterial(surface));
        tool.Commit(destination);
    }

    private float PackRoofHeight(int variant, Vector3 point, bool underside = false)
    {
        var faces = _packRoofFaces[variant];
        float? highest = null;
        var p = new Vector2(point.X, point.Z);
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = new Vector2(faces[i].X, faces[i].Z);
            var b = new Vector2(faces[i + 1].X, faces[i + 1].Z);
            var c = new Vector2(faces[i + 2].X, faces[i + 2].Z);
            var ab = b - a; var ac = c - a; var ap = p - a;
            float cross = ab.Cross(ac);
            if (Math.Abs(cross) < 1e-7f) continue;
            float wb = ap.Cross(ac) / cross, wc = ab.Cross(ap) / cross, wa = 1 - wb - wc;
            if (Math.Min(wa, Math.Min(wb, wc)) < -.0001f) continue;
            float y = faces[i].Y * wa + faces[i + 1].Y * wb + faces[i + 2].Y * wc;
            highest = highest is { } old ? (underside ? Math.Min(old, y) : Math.Max(old, y)) : y;
        }
        return highest ?? throw new InvalidOperationException($"Pack roof {variant} does not cover architectural point {point}.");
    }
}
