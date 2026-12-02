using Godot;
using System.Runtime.CompilerServices;
using TermCity.Core.Rendering;
using TermCity.Core.Util;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private readonly record struct NaturalModelKey(bool Rock, int Variant, bool Foliage, bool Overview);
    private sealed record NaturalModel(ObjectBatchKey Batch, NaturalMeshArtwork Geometry, Aabb Bounds);
    private readonly Dictionary<NaturalModelKey, NaturalModel> _naturalModels = [];
    private readonly Dictionary<int, StandardMaterial3D> _naturalModelMaterials = [];
    private readonly Dictionary<ObjectBatchKey, List<Transform3D>> _naturalSceneModels = [];
    private readonly ConditionalWeakTable<CachedBuilding, Dictionary<ObjectBatchKey, List<Transform3D>>> _naturalBuildingModels = new();

    private void NaturalTree(Vector3 at, Pos? anchor = null)
    {
        var appearance = anchor is null ? TreeAppearance.AmbientAt((int)(at.X * 5), (int)(at.Z * 5)) :
            TreeAppearance.At((int)(at.X * 5), (int)(at.Z * 5));
        TreeShapesDrawn.Add(appearance.Shape);
        _capturingBuilding?.TreeShapes.Add(appearance.Shape);
        _objectCapture?.Trees.Add(appearance.Shape);
        bool overview = UseOverviewLod && anchor is null;
        if (overview) OverviewTreesDrawn++;
        // Garden trees already sit inside the architectural transform: undo only its model scale.
        float localScale = 1 / _buildingModelScale;
        var size = new Vector3(appearance.WidthScale,
            appearance.HeightScale * (1 + (appearance.WidthScale - 1) * .01f), appearance.WidthScale) * localScale;
        var world = _buildingTransform * new Transform3D(Basis.Identity.Scaled(size), at);
        PlaceNaturalModel(new(false, (int)appearance.Shape, false, overview), world, anchor, appearance.Palette);
        PlaceNaturalModel(new(false, (int)appearance.Shape, true, overview), world, anchor, appearance.Palette);
    }

    private void NaturalRock(Vector3 at, int variant, float scale, int turn)
    {
        var world = new Transform3D(new Basis(Vector3.Up, turn * Mathf.Pi / 2).Scaled(Vector3.One * scale), at);
        PlaceNaturalModel(new(true, variant, false, UseOverviewLod), world, null, variant % 4);
    }

    private NaturalModel NaturalModelFor(NaturalModelKey key)
    {
        if (_naturalModels.TryGetValue(key, out var retained)) return retained;
        var geometry = key.Rock ? NaturalMeshArtwork.Rock(key.Variant, key.Overview) :
            NaturalMeshArtwork.Tree((TreeShape)key.Variant, key.Foliage, key.Overview);
        var points = new Vector3[geometry.Vertices.Count];
        var normals = new Vector3[points.Length];
        var uvs = new Vector2[points.Length];
        var bounds = new Aabb();
        for (int i = 0; i < points.Length; i++)
        {
            var vertex = geometry.Vertices[i];
            points[i] = new(vertex.Position.X, vertex.Position.Y, vertex.Position.Z);
            normals[i] = new(vertex.Normal.X, vertex.Normal.Y, vertex.Normal.Z);
            uvs[i] = new(vertex.Uv.X, vertex.Uv.Y);
            bounds = i == 0 ? new(points[i], Vector3.Zero) : bounds.Expand(points[i]);
        }
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < points.Length; i++)
        {
            tool.SetNormal(normals[i]);
            tool.SetUV(uvs[i]);
            tool.AddVertex(points[i]);
        }
        tool.Index();
        if (!key.Rock && !key.Foliage) tool.GenerateTangents();
        var mesh = tool.Commit() ?? throw new InvalidOperationException("Natural artwork has no mesh surfaces.");
        int model = _buildingMeshes.Count + 1;
        _buildingMeshes.Add(model, mesh);
        var result = new NaturalModel(new(0, model), geometry, bounds);
        _naturalModels.Add(key, result);
        return result;
    }

    private void PlaceNaturalModel(NaturalModelKey key, Transform3D world, Pos? anchor, int palette)
    {
        var model = NaturalModelFor(key);
        var surface = key.Rock ? EnvironmentSurface.Rock : key.Foliage ? EnvironmentSurface.Foliage : EnvironmentSurface.Bark;
        var material = _drawingPreview
            ? Material(PreviewColor(TreeAppearance.TrunkColor), solid: true)
            : EnvironmentMaterial(surface, palette);
        // Geometry is shared across palettes; material is a separate part of the pool key.
        int materialKey = 0x1000000 + (int)surface * 16 + palette + (_drawingPreview ? 128 : 0);
        var batch = model.Batch with { Material = materialKey };
        _naturalModelMaterials[materialKey] = material;
        if (_objectCapture is not { AllowBuildingMeshes: false })
        {
            var batches = _objectCapture?.Models ?? _naturalSceneModels;
            if (!batches.TryGetValue(batch, out var transforms)) batches.Add(batch, transforms = []);
            transforms.Add(world);
            if (_capturingBuilding is { } building)
            {
                var cached = _naturalBuildingModels.GetOrCreateValue(building);
                if (!cached.TryGetValue(batch, out var captured)) cached.Add(batch, captured = []);
                captured.Add(world);
            }
        }

        var bounds = TransformBounds(world, model.Bounds);
        Pos owner = anchor ?? new((int)MathF.Floor(world.Origin.X), (int)MathF.Floor(world.Origin.Z));
        PickGroup? pick = null;
        if (anchor is null)
        {
            RecordPickBox(_naturalPickGroups, owner, bounds);
            pick = _naturalPickGroups[owner];
        }
        List<SurfaceVertex>? collision = null;
        if (_objectCapture is { AllowBuildingMeshes: false } capture &&
            !capture.Roofs.TryGetValue(0, out collision))
            capture.Roofs.Add(0, collision = []);
        var vertices = model.Geometry.Vertices;
        for (int i = 0; i < vertices.Count; i += 3)
        {
            var a = Point(vertices[i]); var b = Point(vertices[i + 1]); var c = Point(vertices[i + 2]);
            pick?.Triangles.Add((a, b, c));
            if (anchor is { } building && !_drawingPreview)
                _roofFaces.Add((a, b, c, building));
            if (collision is null) continue;
            collision.Add(new(0, a, Vector3.Up, Vector2.Zero));
            collision.Add(new(0, b, Vector3.Up, Vector2.Zero));
            collision.Add(new(0, c, Vector3.Up, Vector2.Zero));
        }

        Vector3 Point(NaturalMeshVertex vertex) =>
            world * new Vector3(vertex.Position.X, vertex.Position.Y, vertex.Position.Z);
    }

    private bool TryNaturalMaterial(int materialKey, out StandardMaterial3D material) =>
        _naturalModelMaterials.TryGetValue(materialKey, out material!);

    private void ReplayNaturalBuilding(CachedBuilding building)
    {
        if (!_naturalBuildingModels.TryGetValue(building, out var cached)) return;
        var batches = _objectCapture?.Models ?? _naturalSceneModels;
        foreach (var (batch, poses) in cached)
        {
            if (!batches.TryGetValue(batch, out var transforms)) batches.Add(batch, transforms = []);
            transforms.AddRange(poses);
        }
    }

    // Call inside FlushSolidBatches after its used-set reset and before PruneStaticBatches.
    private void FlushNaturalArtwork(Node3D root)
    {
        foreach (var (batch, transforms) in _naturalSceneModels)
        {
            int key = 0x2000000 + batch.Model * 256 + batch.Material - 0x1000000;
            var buffer = EncodeInstanceBuffer(batch.Material, transforms, colors: false, spans: null);
            var mesh = UploadSolidInstances(root, key, buffer, transforms.Count, colors: false,
                material: _naturalModelMaterials[batch.Material]);
            if (mesh.Mesh != _buildingMeshes[batch.Model]) mesh.Mesh = _buildingMeshes[batch.Model];
            if (!ReferenceEquals(root, _world)) mesh.Dispose();
        }
        _naturalSceneModels.Clear();
    }

    internal void ValidateNaturalArtwork()
    {
        var models = _naturalModels.ToDictionary(pair => pair.Value.Batch.Model);
        foreach (var (id, entry) in models)
        {
            if (!_buildingMeshes.TryGetValue(id, out var mesh) || mesh.GetSurfaceCount() != 1)
                throw new InvalidOperationException("Natural artwork must retain one actual shared mesh surface per model.");
            // GetFaces uses Godot's snapped TriangleMesh, not the exact render vertices.
            using var arrays = mesh.SurfaceGetArrays(0);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (indices.Length != entry.Value.Geometry.Vertices.Count)
                throw new InvalidOperationException("Native natural face counts differ from the render/collision descriptor.");
            for (int i = 0; i < indices.Length; i++)
            {
                var point = entry.Value.Geometry.Vertices[i].Position;
                var native = points[indices[i]];
                if (!native.IsFinite() || native.DistanceSquaredTo(new(point.X, point.Y, point.Z)) > 1e-10f)
                    throw new InvalidOperationException($"Native natural faces differ from their shared picking/collision geometry: " +
                        $"{entry.Key}, vertex={i}, native={native}, descriptor={point}.");
            }
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            if (normals.Length != points.Length || normals.Any(normal =>
                !normal.IsFinite() || normal.LengthSquared() < .99f || normal.LengthSquared() > 1.01f))
                throw new InvalidOperationException("Native natural meshes need finite unit normals at every vertex.");
            if (!entry.Key.Rock && !entry.Key.Foliage)
            {
                var tangents = arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array();
                if (tangents.Length != points.Length * 4 || tangents.Any(value => !float.IsFinite(value)))
                    throw new InvalidOperationException("Native bark meshes need finite tangent bases.");
            }
        }

        var surfaces = new HashSet<EnvironmentSurface>();
        int batches = 0;
        foreach (var (key, pool) in _objectPools.ToArray())
        {
            if (!models.TryGetValue(key.Model, out var entry))
            {
                if (_naturalModelMaterials.ContainsKey(key.Material))
                    throw new InvalidOperationException("Natural material batches must not use legacy boxes or unregistered models.");
                continue;
            }
            if (pool.Node is not { Visible: true } original || !original.IsVisibleInTree() ||
                !pool.HasInstances || pool.Mesh.VisibleInstanceCount == 0) continue;
            var surface = entry.Key.Rock ? EnvironmentSurface.Rock :
                entry.Key.Foliage ? EnvironmentSurface.Foliage : EnvironmentSurface.Bark;
            if (!_naturalModelMaterials.TryGetValue(key.Material, out var material) ||
                !ReferenceEquals(original.MaterialOverride, material) ||
                !ReferenceEquals(original.Multimesh, pool.Mesh) ||
                !ReferenceEquals(pool.Mesh.Mesh, _buildingMeshes[key.Model]) ||
                ReferenceEquals(pool.Mesh.Mesh, _cube))
                throw new InvalidOperationException("Active natural pools must bind their actual shared natural mesh and material.");
            if (!_environmentMaterials.Any(pair => pair.Key.Surface == surface && ReferenceEquals(pair.Value, material)) ||
                !material.NormalEnabled || material.CullMode != BaseMaterial3D.CullModeEnum.Back ||
                material.TextureFilter != BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic ||
                material.Uv1Triplanar != (surface != EnvironmentSurface.Bark))
                throw new InvalidOperationException("Active natural materials must use their assigned textured, back-culled surface treatment.");
            var textures = new[] { material.AlbedoTexture, material.NormalTexture, material.RoughnessTexture };
            foreach (var texture in textures)
            {
                if (texture is null)
                    throw new InvalidOperationException("Active natural materials require albedo, normal and roughness textures.");
                using var image = texture.GetImage();
                if (image is null || !image.HasMipmaps())
                    throw new InvalidOperationException("Active natural material textures require actual mipmap chains.");
            }
            var textureRids = textures.Select(texture => texture!.GetRid()).ToArray();
            var mesh = pool.Mesh;
            var model = mesh.Mesh ?? throw new InvalidOperationException("The live natural pool lost its mesh.");
            var modelRid = model.GetRid();
            var materialRid = material.GetRid();
            var buffer = pool.Data;
            var uploads = (ObjectUploadBytes, ObjectRoofUploadBytes, ObjectInstancesUploaded, ObjectPoolGrowths,
                ObjectPoolCompactions, ObjectWholeBufferWrites, ObjectInstanceWrites);
            // Same release/remount path as ValidateObjectPoolNodeReuse, restricted to live natural pools.
            ReleaseObjectPoolNode(pool);
            var remounted = MountObjectPoolNode(key, pool);
            if (ReferenceEquals(original, remounted) || !ReferenceEquals(remounted.Multimesh, mesh) ||
                !ReferenceEquals(remounted.Multimesh.Mesh, model) || model.GetRid() != modelRid ||
                !ReferenceEquals(remounted.MaterialOverride, material) || material.GetRid() != materialRid ||
                !ReferenceEquals(pool.Data, buffer) || !remounted.IsVisibleInTree() ||
                !textureRids.SequenceEqual(new[] { material.AlbedoTexture, material.NormalTexture, material.RoughnessTexture }
                    .Select(texture => texture!.GetRid())) ||
                uploads != (ObjectUploadBytes, ObjectRoofUploadBytes, ObjectInstancesUploaded, ObjectPoolGrowths,
                    ObjectPoolCompactions, ObjectWholeBufferWrites, ObjectInstanceWrites))
                throw new InvalidOperationException("Natural pool remount must preserve mesh/material/texture identities and instance buffers without uploads.");
            surfaces.Add(surface);
            batches++;
        }
        if (!surfaces.SetEquals(Enum.GetValues<EnvironmentSurface>()))
            throw new InvalidOperationException("Natural validation requires live bark, foliage and rock object pools.");
        GD.Print($"TERMCITY_NATURAL_ARTWORK_OK models={models.Count} live-batches={batches} " +
            "native-faces=descriptor normals=finite textures=mipmapped culling=back " +
            "remount=identity-retained instance-uploads=0 geometry-texture-upload-counters=unavailable");
    }

    // Mesh disposal belongs to the shared _buildingMeshes registry; materials belong to their peer.
    private void DisposeNaturalArtwork()
    {
        _naturalModels.Clear();
        _naturalModelMaterials.Clear();
        _naturalSceneModels.Clear();
        _naturalBuildingModels.Clear();
    }
}
