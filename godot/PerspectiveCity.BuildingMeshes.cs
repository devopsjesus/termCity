using Godot;
using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Util;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private readonly record struct ObjectBatchKey(int Material, int Model = 0);
    private readonly record struct BuildingMeshKey(HouseAppearance Appearance, int Width, int Depth, int Level,
        DepthTreatment Treatment, TimberDetailMode Details, int DetailVariant);
    private sealed record BuildingMeshTemplate(ObjectGeometry Geometry, ObjectBatchKey[] Batches, long Bytes);
    private readonly Dictionary<BuildingMeshKey, BuildingMeshTemplate> _buildingMeshTemplates = [];
    private readonly Dictionary<int, ArrayMesh> _buildingMeshes = [];
    internal bool BakedBuildingMeshes { get; init; }
    internal int BakedBuildingsDrawn { get; private set; }
    internal int BuildingMeshesBaked => _buildingMeshTemplates.Count + _timberDetailTemplates.Count;
    internal double BuildingMeshBakeMilliseconds { get; private set; }
    internal long BuildingMeshBytes => BuildingMeshTemplates.Sum(template => template.Bytes) + _quaterniusMeshBytes;
    private long BuildingMeshManagedBytes => _quaterniusHouses.Sum(house => house.Faces.LongLength * 12) +
        _standardHouseStages.Where(pair => pair.Key != 10).Sum(pair => pair.Value.Faces.LongLength * 12) +
        _packRoofFaces.Values.Sum(faces => faces.LongLength * 12) + BuildingMeshTemplates.Sum(template =>
        512L + template.Geometry.Instances.Values.Sum(parts => 32L + parts.Capacity * 48L) +
        (template.Geometry.Boxes.Capacity + template.Geometry.Picks.Capacity) * 36L +
        template.Geometry.Highlights.Capacity * 56L + template.Geometry.Faces.Capacity * 44L);

    private bool TryBakedHouse(CellRect area, BuildingType type, Pos anchor, Vector3 center)
    {
        if (!BakedBuildingMeshes || _objectCapture is not { AllowBuildingMeshes: true } target ||
            _drawingPreview || UseOverviewLod || type.Name != "Timber Home")
            return false;
        var key = new BuildingMeshKey(HouseAppearance.At(type, anchor.X, anchor.Y),
            area.Width, area.Height, type.Level, DepthTreatment, TimberDetails,
            TimberDetails == TimberDetailMode.Off ? 0 : TimberHomeArtwork.VariantAt(anchor));
        if (!_buildingMeshTemplates.TryGetValue(key, out var template))
        {
            var geometry = new ObjectGeometry();
            var previous = _buildingTransform;
            _objectCapture = geometry;
            _buildingTransform = Transform3D.Identity;
            try { House(area, type, anchor, Vector3.Zero); }
            finally { _objectCapture = target; _buildingTransform = previous; }
            template = BakeBuildingGeometry(geometry);
            _buildingMeshTemplates.Add(key, template);
        }
        var world = _buildingTransform * new Transform3D(Basis.Identity, center);
        PlaceBuildingTemplate(template, world, anchor, target);
        BakedBuildingsDrawn++;
        return true;
    }

    private BuildingMeshTemplate BakeBuildingGeometry(ObjectGeometry geometry)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        if (geometry.Roofs.Count != 0)
            throw new InvalidOperationException("The building mesh baker expects authored cuboids.");
        var batches = new List<ObjectBatchKey>();
        long bytes = 0;
        using var cube = _cube.GetMeshArrays();
        var points = cube[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = cube[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uvs = cube[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var indices = cube[(int)Mesh.ArrayType.Index].AsInt32Array();
        foreach (var group in geometry.Instances.GroupBy(pair =>
            {
                var material = Material(pair.Key, solid: true);
                return material.AlbedoTexture is not null ? pair.Key :
                    material.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded ? -1 : -2;
            }))
        {
            int count = group.Sum(pair => pair.Value.Count);
            var vertices = new Vector3[count * points.Length];
            var vertexNormals = new Vector3[vertices.Length];
            var vertexUvs = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            var triangles = new int[count * indices.Length];
            int part = 0;
            foreach (var (color, transforms) in group)
            {
                var tint = group.Key < 0
                    ? Color.Color8((byte)(color >> 16), (byte)(color >> 8), (byte)color)
                    : Colors.White;
                foreach (var transform in transforms)
                {
                    int start = part * points.Length;
                    var normalBasis = transform.Basis.Inverse().Transposed();
                    for (int i = 0; i < points.Length; i++)
                    {
                        vertices[start + i] = transform * points[i];
                        vertexNormals[start + i] = (normalBasis * normals[i]).Normalized();
                        vertexUvs[start + i] = uvs[i];
                        colors[start + i] = tint;
                    }
                    for (int i = 0; i < indices.Length; i++)
                        triangles[part * indices.Length + i] = start + indices[i];
                    part++;
                }
            }
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.Normal] = vertexNormals;
            arrays[(int)Mesh.ArrayType.TexUV] = vertexUvs;
            arrays[(int)Mesh.ArrayType.Color] = colors;
            arrays[(int)Mesh.ArrayType.Index] = triangles;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            int model = _buildingMeshes.Count + 1;
            _buildingMeshes.Add(model, mesh);
            batches.Add(new(group.Key, model));
            bytes += vertices.LongLength * 48 + triangles.LongLength * sizeof(int);
        }
        BuildingMeshBakeMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return new(geometry, batches.ToArray(), bytes);
    }

    private static void PlaceBuildingTemplate(BuildingMeshTemplate template, Transform3D world, Pos anchor, ObjectGeometry target)
    {
        foreach (var batch in template.Batches)
        {
            if (!target.Models.TryGetValue(batch, out var transforms)) target.Models.Add(batch, transforms = []);
            transforms.Add(world);
        }
        foreach (var box in template.Geometry.Boxes)
            target.Boxes.Add((TransformBounds(world, box.Bounds), anchor, box.Color));
        foreach (var box in template.Geometry.Picks)
            target.Picks.Add((TransformBounds(world, box.Bounds), anchor, box.Color));
        foreach (var box in template.Geometry.Highlights)
            target.Highlights.Add((world * box.Transform, anchor));
        foreach (var face in template.Geometry.Faces)
            target.Faces.Add((world * face.A, world * face.B, world * face.C, anchor));
    }

    private static Aabb TransformBounds(Transform3D transform, Aabb bounds)
    {
        var size = transform.Basis.X.Abs() * bounds.Size.X +
            transform.Basis.Y.Abs() * bounds.Size.Y + transform.Basis.Z.Abs() * bounds.Size.Z;
        return new(transform * bounds.GetCenter() - size / 2, size);
    }

    internal void PrintBuildingMeshProfile(string label)
    {
        GD.Print($"TERMCITY_BUILDING_MESH phase={label} enabled={BakedBuildingMeshes} " +
            $"detail-mode={TimberDetails} detail-instances={TimberDetailsInstanced} " +
            $"emitted={BakedBuildingsDrawn} templates={BuildingMeshesBaked} mesh-bytes={BuildingMeshBytes} " +
            $"bake={BuildingMeshBakeMilliseconds:0.0}ms template-managed-bytes={BuildingMeshManagedBytes} " +
            $"draw-calls={_viewport.GetRenderInfo(Viewport.RenderInfoType.Visible, Viewport.RenderInfo.DrawCallsInFrame)} " +
            $"primitives={_viewport.GetRenderInfo(Viewport.RenderInfoType.Visible, Viewport.RenderInfo.PrimitivesInFrame)} " +
            $"nodes={SceneObjectCount} cpu-cache={CpuCacheBytes} instance-resident={ObjectResidentBufferBytes} " +
            $"instance-uploads={ObjectUploadBytes} driver-video={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed)}");
    }

    internal void ValidateBuildingMeshGeometry(GameSession session)
    {
        int checkedBuildings = 0;
        var actual = SceneBoxes.ToArray();
        var highlights = SceneHighlights.ToArray();
        int buildings = BuildingsDrawn, dirt = DoorApproachTrianglesDrawn;
        var previousTransform = _buildingTransform;
        float previousScale = _buildingModelScale;
        try
        {
            foreach (var owner in actual.Select(box => box.Anchor).Distinct())
            {
                var map = session.Game.Map;
                if (map.BuildingAt(owner.X, owner.Y) is not { Name: "Timber Home" } type) continue;
                var expected = new ObjectGeometry();
                _objectCapture = expected;
                BuildBuilding(map, map.BuildingFootprintAt(owner.X, owner.Y), type);
                _objectCapture = null;
                var boxes = actual.Where(box => box.Anchor == owner).ToArray();
                var picks = ScenePickingBoxes.Where(box => box.Anchor == owner).ToArray();
                var outline = highlights.Where(box => box.Anchor == owner).ToArray();
                if (boxes.Length != expected.Boxes.Count || outline.Length != expected.Highlights.Count ||
                    picks.Length != expected.Picks.Count)
                    throw new InvalidOperationException("Baked building payload counts differ from canonical emission.");
                for (int i = 0; i < boxes.Length; i++)
                    if (boxes[i].Color != expected.Boxes[i].Color || !Same(boxes[i].Bounds, expected.Boxes[i].Bounds))
                        throw new InvalidOperationException("Baked building exterior bounds differ from canonical emission.");
                for (int i = 0; i < picks.Length; i++)
                    if (!Same(picks[i].Bounds, expected.Picks[i].Bounds))
                        throw new InvalidOperationException("Baked building picking differs from canonical emission.");
                for (int i = 0; i < outline.Length; i++)
                    if (!outline[i].Transform.IsEqualApprox(expected.Highlights[i].Transform))
                        throw new InvalidOperationException("Baked building selection differs from canonical emission.");
                checkedBuildings++;
            }
        }
        finally
        {
            _objectCapture = null;
            _buildingTransform = previousTransform;
            _buildingModelScale = previousScale;
            BuildingsDrawn = buildings;
            DoorApproachTrianglesDrawn = dirt;
        }
        if (checkedBuildings == 0) throw new InvalidOperationException("Mesh validation requires visible Timber Homes.");
        foreach (var template in BuildingMeshTemplates)
        {
            using var cube = _cube.GetMeshArrays();
            var source = cube[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            foreach (var batch in template.Batches)
            {
                using var arrays = _buildingMeshes[batch.Model].SurfaceGetArrays(0);
                var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                int index = 0;
                foreach (var (color, transforms) in template.Geometry.Instances)
                {
                    var material = Material(color, solid: true);
                    int group = material.AlbedoTexture is not null ? color :
                        material.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded ? -1 : -2;
                    if (group != batch.Material) continue;
                    foreach (var transform in transforms)
                        foreach (var point in source)
                            if (index >= points.Length || !points[index++].IsEqualApprox(transform * point))
                                throw new InvalidOperationException("Uploaded baked vertices differ from original cuboid geometry.");
                }
                if (index != points.Length) throw new InvalidOperationException("Baked mesh has unexpected vertices.");
            }
        }
        GD.Print($"TERMCITY_BUILDING_MESH_GEOMETRY_OK buildings={checkedBuildings} " +
            $"templates={BuildingMeshesBaked} bounds=canonical picking=canonical highlights=canonical vertices=canonical");

        static bool Same(Aabb a, Aabb b) =>
            a.Position.DistanceTo(b.Position) < .0002f && a.Size.DistanceTo(b.Size) < .0002f;
    }

    private void DisposeBuildingMeshes()
    {
        foreach (var mesh in _buildingMeshes.Values) mesh.Dispose();
        _buildingMeshes.Clear();
        DisposeNaturalArtwork();
        _buildingMeshTemplates.Clear();
        _timberDetailTemplates.Clear();
        DisposeQuaterniusHouse();
        ResetCaveArtworkGeometry();
    }
}
