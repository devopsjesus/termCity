using Godot;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    internal bool QuaterniusBowTrial { get; set; }
    internal bool QuaterniusBowRoomierView { get; set; }
    private Vector3 QuaterniusBowViewOrigin => QuaterniusBowRoomierView ?
        new(-.05f, -.15f, -1f) : new(-.12f, -.20f, -.80f);
    internal int QuaterniusBowMeshBuilds { get; private set; }
    internal const float QuaterniusBowScale = 1.25f / 5.436604f;
    internal const float QuaterniusBowArrowScale = 1.4f;
    private static readonly Vector3 QuaterniusSourceGrip = new(.008458667f, 0, .000000667f);
    private static readonly Basis QuaterniusBowBasis = new(Vector3.Up, -Mathf.Pi / 2);
    internal static readonly Transform3D QuaterniusBowTransform = new(
        QuaterniusBowBasis.Scaled(Vector3.One * QuaterniusBowScale),
        -(QuaterniusBowBasis * QuaterniusSourceGrip) * QuaterniusBowScale);
    internal static readonly Vector3 QuaterniusBowUpperTip =
        QuaterniusBowTransform * new Vector3(1.042723f, 2.548703f, .000910f);
    internal static readonly Vector3 QuaterniusBowLowerTip =
        QuaterniusBowTransform * new Vector3(1.042723f, -2.548703f, .000910f);
    internal static readonly Vector3 QuaterniusBowRestNock =
        (QuaterniusBowUpperTip + QuaterniusBowLowerTip) / 2;
    private ArrayMesh? _quaterniusBowSource, _quaterniusBowWood, _quaterniusBowUpperString, _quaterniusBowLowerString;

    private static Vector3 HeroBowNock(float draw) => QuaterniusBowRestNock + Vector3.Back * (.4f * draw);

    private static Transform3D QuaterniusBowBodyPose(float pitch)
    {
        var chest = new Vector3(0, 1.02f, 0);
        var basis = new Basis(Vector3.Right, pitch);
        // Both shoulders lie on this pitch axis, keeping every grip's reach invariant.
        return new(basis, chest + basis * new Vector3(-.16f, 0, -.32f));
    }

    private HeroBow CreateQuaterniusBow(Node3D parent)
    {
        CacheQuaterniusBowArtwork();
        var root = new Node3D { Name = "QuaterniusHeroBow" };
        parent.AddChild(root);
        root.AddChild(new MeshInstance3D
        {
            Name = "QuaterniusBowWood", Mesh = _quaterniusBowWood, Transform = QuaterniusBowTransform,
        });
        var upper = new MeshInstance3D { Name = "QuaterniusBowUpperString", Mesh = _quaterniusBowUpperString };
        var lower = new MeshInstance3D { Name = "QuaterniusBowLowerString", Mesh = _quaterniusBowLowerString };
        root.AddChild(upper);
        root.AddChild(lower);
        var arrow = HeroArrow(root);
        arrow.Scale = Vector3.One * QuaterniusBowArrowScale;
        return new(root, upper, lower, arrow);
    }

    private void CacheQuaterniusBowArtwork()
    {
        if (_quaterniusBowWood is not null) return;
        _quaterniusBowSource = GD.Load<ArrayMesh>("res://Assets/quaternius/medieval-weapons-bow-trial/Bow_Wooden2.obj") ??
            throw new InvalidOperationException("The approved wooden bow needs its imported OBJ and adjacent original MTL.");
        if (_quaterniusBowSource.GetSurfaceCount() != 3)
            throw new InvalidOperationException("The imported wooden bow must retain its three original materials.");
        var wood = new ArrayMesh();
        var upper = new ArrayMesh();
        var lower = new ArrayMesh();
        for (int surface = 0; surface < _quaterniusBowSource.GetSurfaceCount(); surface++)
        {
            var material = _quaterniusBowSource.SurfaceGetMaterial(surface) ??
                throw new InvalidOperationException("The imported wooden bow is missing an authored material.");
            string name = material.ResourceName.ToString();
            using var arrays = _quaterniusBowSource.SurfaceGetArrays(surface);
            if (name is "DarkWood" or "LightWood")
            {
                wood.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                wood.SurfaceSetMaterial(wood.GetSurfaceCount() - 1, material);
                continue;
            }
            if (name != "White") throw new InvalidOperationException($"Unexpected wooden bow material: {name}.");
            var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil ? [] :
                arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ?
                Enumerable.Range(0, vertices.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (normals.Length != vertices.Length || indices.Length % 3 != 0 ||
                uvs.Length != 0 && uvs.Length != vertices.Length)
                throw new InvalidOperationException("The imported bowstring needs complete original normals and triangles.");
            BuildString(upper, positive: true);
            BuildString(lower, positive: false);

            void BuildString(ArrayMesh mesh, bool positive)
            {
                using var tool = new SurfaceTool();
                tool.Begin(Mesh.PrimitiveType.Triangles);
                var center = (QuaterniusBowRestNock + (positive ? QuaterniusBowUpperTip : QuaterniusBowLowerTip)) / 2;
                float length = QuaterniusBowUpperTip.Y;
                int triangles = 0;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    if (Enumerable.Range(0, 3).Any(j => vertices[indices[i + j]].Y > .00001f) &&
                        Enumerable.Range(0, 3).Any(j => vertices[indices[i + j]].Y < -.00001f))
                        throw new InvalidOperationException("The authored string triangle crosses its center ring.");
                    float y = (vertices[indices[i]].Y + vertices[indices[i + 1]].Y + vertices[indices[i + 2]].Y) / 3;
                    if ((y > 0) != positive) continue;
                    for (int j = 0; j < 3; j++)
                    {
                        int index = indices[i + j];
                        var point = QuaterniusBowTransform * vertices[index] - center;
                        point.Y /= length;
                        tool.SetNormal(QuaterniusBowBasis * normals[index]);
                        if (uvs.Length > 0) tool.SetUV(uvs[index]);
                        tool.AddVertex(point);
                    }
                    triangles++;
                }
                if (triangles == 0) throw new InvalidOperationException("An authored bowstring half has no triangles.");
                tool.Commit(mesh);
                mesh.SurfaceSetMaterial(0, material);
            }
        }
        if (wood.GetSurfaceCount() != 2 || upper.GetSurfaceCount() != 1 || lower.GetSurfaceCount() != 1)
            throw new InvalidOperationException("The wooden bow must retain wood, grip and two original string halves.");
        _quaterniusBowWood = wood;
        _quaterniusBowUpperString = upper;
        _quaterniusBowLowerString = lower;
        QuaterniusBowMeshBuilds++;
    }

    private static void PoseQuaterniusBow(HeroBow bow, float draw)
    {
        var nock = HeroBowNock(draw);
        PoseString(bow.UpperString, nock, QuaterniusBowUpperTip);
        PoseString(bow.LowerString, QuaterniusBowLowerTip, nock);
        bow.Arrow.Position = nock - Vector3.Back * (.57f * QuaterniusBowArrowScale);

        static void PoseString(Node3D part, Vector3 start, Vector3 end)
        {
            var delta = end - start;
            var y = delta.Normalized();
            part.Transform = new(new Basis(Vector3.Right, delta, Vector3.Right.Cross(y)), (start + end) / 2);
        }
    }

    private void DisposeQuaterniusBowArtwork()
    {
        _quaterniusBowWood?.Dispose();
        _quaterniusBowUpperString?.Dispose();
        _quaterniusBowLowerString?.Dispose();
        _quaterniusBowSource?.Dispose();
    }
}
