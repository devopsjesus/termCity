using Godot;
using TermCity.Core.Buildings;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private const string QuaterniusAssetPath = "res://Assets/quaternius/medieval-village-trial/";
    internal bool QuaterniusHouseTrial { get; init; }
    internal QuaterniusHouseMode QuaterniusHouseMode { get; init; }
    private bool _quaterniusLoaded;
    private sealed class ImportedHouse
    {
        internal ObjectBatchKey[] Batches = [];
        internal ObjectBatchKey[] DoorBatches = [];
        internal Vector3[] Faces = [];
        internal Vector3[] OpenFaces = [];
        internal Aabb Bounds;
        internal Aabb OpenBounds;
        internal Node3D? Modules;
        internal readonly List<(Node3D Node, Transform3D Closed)> DoorNodes = [];
    }
    private readonly List<ImportedHouse> _quaterniusHouses = [];
    private readonly Dictionary<int, ImportedHouse> _standardHouseStages = [];
    private Node3D? _quaterniusModules;
    private readonly Dictionary<int, StandardMaterial3D> _quaterniusModelMaterials = [];
    private readonly List<StandardMaterial3D> _quaterniusOwnedMaterials = [];
    private readonly Dictionary<StringName, StandardMaterial3D> _quaterniusSourceMaterials = [];
    private readonly List<(int House, int Floor, HouseFacade Style, StringName Material)> _referenceWallMaterials = [];
    private readonly List<float> _referenceStoneCornerTops = [];
    internal IReadOnlyList<float> ReferenceStoneCornerTops => _referenceStoneCornerTops;
    internal bool ReferenceFacadeZonesCoherent => _referenceWallMaterials.Count > 0 &&
        _referenceWallMaterials.All(w => w.Style == (w.House == 1 || w.House == 2 && w.Floor == 0 ? HouseFacade.Stone : HouseFacade.Timber) &&
            (w.Style != HouseFacade.Timber || w.Material.ToString() is not ("MI_Brick" or "MI_RockTrim" or "MI_UnevenBrick")));
    private long _quaterniusMeshBytes, _quaterniusTextureBytes, _quaterniusTextureUpperBytes, _referenceTextureBytes;
    internal readonly record struct QuaterniusTextureInfo(string Path, int Width, int Height,
        Image.Format Format, int Mipmaps, long StorageBytes);
    private readonly List<QuaterniusTextureInfo> _quaterniusTextures = [];
    internal IReadOnlyList<QuaterniusTextureInfo> QuaterniusTextures => _quaterniusTextures;
    internal long QuaterniusTextureStorageBytes => _quaterniusTextureBytes;
    internal long ReferenceTextureStorageBytes => _referenceTextureBytes;
    private int _quaterniusSourceModules, _quaterniusSourceSurfaces;
    private int _quaterniusModuleMeshNodes;
    private int QuaterniusRenderNodes => _quaterniusModules is null ? 0 : _quaterniusModuleMeshNodes;
    internal double QuaterniusPrepareMilliseconds { get; private set; }
    internal IReadOnlyList<Vector3> QuaterniusLocalFaces => QuaterniusFaces(0);
    internal IReadOnlyList<Vector3> QuaterniusFaces(int variant) => _quaterniusHouses[variant].Faces;
    internal IReadOnlyList<Vector3> QuaterniusOpenFaces(int variant) => _quaterniusHouses[variant].OpenFaces;
    internal Aabb QuaterniusLocalBounds => _quaterniusHouses[0].Bounds;
    internal Aabb QuaterniusBounds(int variant) => _quaterniusHouses[variant].Bounds;
    internal IReadOnlyList<StandardMaterial3D> QuaterniusRoofMaterials =>
        _quaterniusOwnedMaterials.Where(material => material.ResourceName == "MI_RoundTiles").ToArray();

    private enum HouseFacade { None, Timber, Stone }
    private readonly record struct HouseModule(string Asset, Vector3 Position, int Rotation = 0, float Thickness = 1,
        HouseFacade Facade = HouseFacade.None, float Height = 1);

    private static Basis ModuleBasis(int rotation) => new(Vector3.Up, rotation * Mathf.Pi / 2);

    internal Transform3D QuaterniusPlacement(GameMap map, CellRect area, int rotation)
        => QuaterniusPlacement(map, area, rotation, QuaterniusVariant(new(area.X, area.Y)));

    private Transform3D QuaterniusPlacement(GameMap map, CellRect area, int rotation, int variant,
        BuildingType? previewType = null)
    {
        var type = previewType ?? map.BuildingAt(area.X, area.Y) ??
            throw new InvalidOperationException("House placement requires its actual building type.");
        var center = BuildingEntranceLayout.Center(map, area, type);
        float width = variant == 0 ? 16 : variant == 1 ? 12 : 8, depth = variant == 2 ? 14 : 8;
        if ((rotation & 1) != 0) (width, depth) = (depth, width);
        float scale = Math.Min(5f / 6f, Math.Min(area.Width / width, area.Height / depth));
        var basis = ModuleBasis(-rotation).Scaled(Vector3.One * scale);
        return new(basis, new(center.X, center.Y, center.Z));
    }

    private static int QuaterniusVariant(Pos anchor)
    {
        for (int i = 0; i < HeroPlayground.QuaterniusHousePlots.Count; i++)
        {
            var plot = HeroPlayground.QuaterniusHousePlots[i];
            if (anchor == new Pos(plot.X, plot.Y)) return i;
        }
        return -1;
    }

    private bool TryQuaterniusHouse(GameMap map, CellRect area, BuildingType type, int? previewRotation)
    {
        bool pilot = type.StandardHousePilot;
        if (!pilot && (_drawingPreview || QuaterniusHouseMode == QuaterniusHouseMode.Current)) return false;
        int variant = pilot ? 1 : QuaterniusHouseTrial && _constructionGame?.Config.HeroPracticeCourse == true &&
            type.Name == "Cottage" ? QuaterniusVariant(new(area.X, area.Y)) : -1;
        if (variant < 0) return false;
        var anchor = new Pos(area.X, area.Y);
        var site = _drawingPreview ? null : _constructionGame?.ConstructionAt(anchor);
        if (!pilot && site is not null) return false;
        EnsureQuaterniusHouse();
        var house = pilot && site is not null
            ? _standardHouseStages[StandardHouseLayout.ConstructionPhase(site.Step)] : _quaterniusHouses[variant];
        int rotation = previewRotation ?? map.BuildingRotations.GetValueOrDefault(map.Index(area.X, area.Y));
        var world = QuaterniusPlacement(map, area, rotation, variant, type);
        bool doorOpen = !_drawingPreview && map.DoorOpen(map.Index(area.X, area.Y), 0, false);
        var doorPose = doorOpen ? ImportedDoorPose(variant) : Transform3D.Identity;
        var faces = doorOpen ? house.OpenFaces : house.Faces;
        if (pilot) StandardHouseFoundation(map, area, world, anchor);
        if (_drawingPreview)
        {
            foreach (var batch in house.Batches.Concat(house.DoorBatches))
                _indicators.AddChild(new MeshInstance3D
                {
                    Name = "PackStoneHomePreview",
                    Mesh = _buildingMeshes[batch.Model], Transform = world,
                    MaterialOverride = _quaterniusModelMaterials[batch.Model],
                });
            DrawEntranceApproaches(map, area, type, anchor, previewRotation);
            return true;
        }
        var bounds = TransformBounds(world, doorOpen ? house.OpenBounds : house.Bounds);
        _boxes.Add((bounds, anchor, HouseAppearance.StoneColor));
        if (_objectCapture is { AllowBuildingMeshes: true } render)
        {
            if (pilot || QuaterniusHouseMode == QuaterniusHouseMode.Merged)
                foreach (var batch in house.Batches)
                {
                    if (!render.Models.TryGetValue(batch, out var transforms)) render.Models.Add(batch, transforms = []);
                    transforms.Add(world);
                }
            if (pilot || QuaterniusHouseMode == QuaterniusHouseMode.Merged)
                foreach (var batch in house.DoorBatches)
                {
                    if (!render.Models.TryGetValue(batch, out var transforms)) render.Models.Add(batch, transforms = []);
                    transforms.Add(world * doorPose);
                }
            else if (house.Modules is { } modules)
            {
                modules.Transform = world;
                modules.Visible = true;
                _quaterniusModules!.Visible = true;
                foreach (var leaf in house.DoorNodes) leaf.Node.Transform = doorPose * leaf.Closed;
            }
        }
        else if (_objectCapture is null && (pilot || QuaterniusHouseMode == QuaterniusHouseMode.Merged))
            foreach (var batch in house.Batches.Concat(house.DoorBatches))
                _world.AddChild(new MeshInstance3D
                {
                    Mesh = _buildingMeshes[batch.Model],
                    MaterialOverride = _quaterniusModelMaterials[batch.Model],
                    Transform = world * (house.DoorBatches.Contains(batch) ? doorPose : Transform3D.Identity),
                });
        List<SurfaceVertex>? collision = null;
        if (_objectCapture is { AllowBuildingMeshes: false } capture)
        {
            if (!capture.Roofs.TryGetValue(0, out collision)) capture.Roofs.Add(0, collision = []);
        }
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = world * faces[i];
            var b = world * faces[i + 1];
            var c = world * faces[i + 2];
            _roofFaces.Add((a, b, c, anchor));
            if (collision is null) continue;
            collision.Add(new(0, a, Vector3.Up, Vector2.Zero));
            collision.Add(new(0, b, Vector3.Up, Vector2.Zero));
            collision.Add(new(0, c, Vector3.Up, Vector2.Zero));
        }
        if (pilot && site is null) DrawEntranceApproaches(map, area, type, anchor, previewRotation);
        return true;
    }

    private static IEnumerable<(MeshInstance3D Node, Transform3D Transform)> ImportedMeshes(Node node, Transform3D parent)
    {
        var transform = node is Node3D spatial ? parent * spatial.Transform : parent;
        if (node is MeshInstance3D mesh) yield return (mesh, transform);
        foreach (var child in node.GetChildren())
            foreach (var imported in ImportedMeshes(child, transform)) yield return imported;
    }

    private readonly record struct ImportedMaterialKey(StringName Name, Color Color, string? Albedo, string? Normal,
        string? Roughness, float RoughnessValue, float Metallic, BaseMaterial3D.TransparencyEnum Transparency);

    private static Transform3D ImportedDoorPose(int variant)
    {
        var hinge = StandardHouseLayout.DoorHinge;
        if (variant == 2) hinge.Z += 2;
        var pivot = new Vector3(hinge.X, hinge.Y, hinge.Z);
        var basis = new Basis(Vector3.Up, Mathf.Pi / 2);
        return new(basis, pivot - basis * pivot);
    }

    private void EnsureQuaterniusHouse()
    {
        if (_quaterniusLoaded) return;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var groups = new Dictionary<(int Variant, int Stage, bool Door, ImportedMaterialKey Material), (StandardMaterial3D Material, SurfaceTool Surface)>();
        var materials = new Dictionary<ImportedMaterialKey, StandardMaterial3D>();
        var textures = new HashSet<ulong>();
        var sourceMeshes = new HashSet<ulong>();
        var scenes = new Dictionary<string, PackedScene>();
        bool merged = !QuaterniusHouseTrial || QuaterniusHouseMode == QuaterniusHouseMode.Merged;
        if (!merged)
        {
            _quaterniusModules = new Node3D { Name = "QuaterniusImportedModules", Visible = false };
            _viewport.AddChild(_quaterniusModules);
        }
        try
        {
            int[] variants = QuaterniusHouseTrial ? [0, 1, 2] : [1];
            int[] stages = QuaterniusHouseTrial ? [10] : [0, 2, 4, 5, 6, 8, 10];
            PreparePackRoofs(scenes, variants);
            for (int variant = 0; variant < 3; variant++) _quaterniusHouses.Add(new());
            foreach (int variant in variants)
            {
                var house = _quaterniusHouses[variant];
                var stagedFaces = stages.ToDictionary(stage => stage, _ => new List<Vector3>());
                var stagedOpenFaces = stages.ToDictionary(stage => stage, _ => new List<Vector3>());
                if (_quaterniusModules is not null)
                {
                    house.Modules = new Node3D { Name = $"House{variant}", Visible = false };
                    _quaterniusModules.AddChild(house.Modules);
                }
                foreach (var part in QuaterniusAssembly(variant))
                {
                    bool doorLeaf = part.Asset is "Door_1_Round" or "Door_1_Flat";
                    Node3D instance;
                    if (part.Asset == "@PackRoof")
                        instance = new MeshInstance3D { Mesh = _packRoofs[variant] };
                    else if (part.Asset.StartsWith('@'))
                        instance = new MeshInstance3D { Mesh = ReferenceHousePart(part.Asset, variant) };
                    else
                    {
                        instance = HouseScene(scenes, part.Asset).Instantiate<Node3D>();
                    }
                    var local = new Transform3D(ModuleBasis(part.Rotation) *
                        Basis.Identity.Scaled(new(1, part.Height, part.Thickness)), part.Position);
                    bool retained = false;
                    try
                    {
                        _quaterniusSourceModules++;
                        foreach (var (node, transform) in ImportedMeshes(instance, local))
                        {
                            if (_quaterniusModules is not null) _quaterniusModuleMeshNodes++;
                            var mesh = node.Mesh ?? throw new InvalidOperationException("Imported module has no mesh.");
                            if (part.Asset == "Corner_Exterior_Brick")
                                _referenceStoneCornerTops.Add(mesh.GetFaces().Max(p => (transform * p).Y));
                            if (QuaterniusHouseMode == QuaterniusHouseMode.Modules && sourceMeshes.Add(mesh.GetInstanceId()))
                                for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                                    _quaterniusMeshBytes += ImportedMeshBytes(mesh, surface);
                            for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                            {
                                if (mesh.SurfaceGetMaterial(surface) is not StandardMaterial3D material)
                                    throw new InvalidOperationException("The Standard pack trial requires glTF standard materials.");
                                _quaterniusSourceMaterials.TryAdd(material.ResourceName, material);
                                bool timberBase = part.Facade == HouseFacade.Timber &&
                                    material.ResourceName.ToString() is "MI_Brick" or "MI_RockTrim" or "MI_UnevenBrick";
                                if (timberBase)
                                    material = _quaterniusOwnedMaterials.FirstOrDefault(m => m.ResourceName == "MI_Plaster") ??
                                        throw new InvalidOperationException("A timber wall needs the loaded pack plaster material.");
                                if (part.Facade != HouseFacade.None)
                                    _referenceWallMaterials.Add((variant, (int)part.Position.Y / 3, part.Facade, material.ResourceName));
                                var color = timberBase ? material.AlbedoColor :
                                    material.AlbedoColor * ReferenceHouseTint(variant, material.ResourceName);
                                var key = new ImportedMaterialKey(material.ResourceName, color,
                                    material.AlbedoTexture?.ResourcePath, material.NormalTexture?.ResourcePath,
                                    material.RoughnessTexture?.ResourcePath, material.Roughness, material.Metallic, material.Transparency);
                                var surfaceFaces = ImportedSurfaceFaces(mesh, surface, transform);
                                int firstStage = StandardHouseConstructionStage(part, material.ResourceName);
                                _quaterniusSourceSurfaces++;
                                foreach (int stage in stages)
                                {
                                    if (stage < firstStage) continue;
                                    stagedFaces[stage].AddRange(surfaceFaces);
                                    stagedOpenFaces[stage].AddRange(doorLeaf
                                        ? surfaceFaces.Select(point => ImportedDoorPose(variant) * point) : surfaceFaces);
                                    if (!groups.TryGetValue((variant, stage, doorLeaf, key), out var group))
                                    {
                                        if (!materials.TryGetValue(key, out var shared))
                                        {
                                            if (material.Duplicate() is not StandardMaterial3D duplicate)
                                                throw new InvalidOperationException("Could not retain the imported material.");
                                            shared = duplicate;
                                            shared.AlbedoColor = color;
                                            shared.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                                            _quaterniusOwnedMaterials.Add(shared);
                                            materials.Add(key, shared);
                                        }
                                        var tool = new SurfaceTool();
                                        tool.Begin(Mesh.PrimitiveType.Triangles);
                                        groups.Add((variant, stage, doorLeaf, key), group = (shared, tool));
                                        foreach (var texture in new[] { shared.AlbedoTexture, shared.NormalTexture,
                                    shared.RoughnessTexture, shared.MetallicTexture, shared.AOTexture })
                                            if (texture is not null && textures.Add(texture.GetInstanceId()))
                                            {
                                                using var image = texture.GetImage();
                                                if (image is null || !image.HasMipmaps())
                                                    throw new InvalidOperationException($"Trial texture {texture.ResourcePath} requires mipmaps; reimport the assets.");
                                                long bytes = image.GetDataSize();
                                                _quaterniusTextureBytes += bytes;
                                                _quaterniusTextureUpperBytes += (long)texture.GetWidth() * texture.GetHeight() * 4 * 4 / 3;
                                                if (string.IsNullOrEmpty(texture.ResourcePath))
                                                {
                                                    _referenceTextureBytes += bytes;
                                                    continue;
                                                }
                                                var info = new QuaterniusTextureInfo(texture.ResourcePath,
                                                    texture.GetWidth(), texture.GetHeight(), image.GetFormat(), image.GetMipmapCount(), bytes);
                                                _quaterniusTextures.Add(info);
                                                GD.Print($"TERMCITY_QUATERNIUS_TEXTURE path={info.Path} size={info.Width}x{info.Height} " +
                                                    $"format={info.Format} mips={info.Mipmaps} storage-bytes={info.StorageBytes}");
                                            }
                                    }
                                    if (merged)
                                        group.Surface.AppendFrom(mesh, surface, transform);
                                    else node.SetSurfaceOverrideMaterial(surface, group.Material);
                                }
                            }
                        }
                        if (house.Modules is not null)
                        {
                            instance.Transform = local * instance.Transform;
                            house.Modules.AddChild(instance);
                            if (doorLeaf) house.DoorNodes.Add((instance, instance.Transform));
                            retained = true;
                        }
                    }
                    finally
                    {
                        if (!retained) instance.Free();
                    }
                }
                foreach (int stage in stages)
                {
                    var faces = stagedFaces[stage];
                    var template = stage == 10 ? house : new ImportedHouse();
                    var batches = new List<ObjectBatchKey>();
                    var doorBatches = new List<ObjectBatchKey>();
                    if (faces.Count == 0) throw new InvalidOperationException("The imported house stage has no triangle geometry.");
                    foreach (var entry in groups.Where(pair => pair.Key.Variant == variant && pair.Key.Stage == stage))
                    {
                        var group = entry.Value;
                        if (!merged) continue;
                        group.Surface.SetMaterial(group.Material);
                        var mesh = group.Surface.Commit() ?? throw new InvalidOperationException("Imported house surface is empty.");
                        int model = _buildingMeshes.Count + 1;
                        _buildingMeshes.Add(model, mesh);
                        _quaterniusModelMaterials.Add(model, group.Material);
                        (entry.Key.Door ? doorBatches : batches).Add(new(0, model));
                        _quaterniusMeshBytes += ImportedMeshBytes(mesh, 0);
                    }
                    template.Faces = faces.ToArray();
                    template.OpenFaces = stagedOpenFaces[stage].ToArray();
                    if (merged &&
                        batches.Concat(doorBatches).Sum(batch => _buildingMeshes[batch.Model].GetFaces().Length) != template.Faces.Length)
                        throw new InvalidOperationException("Merged pack rendering dropped geometry from the authoritative triangle packet.");
                    template.Bounds = new(template.Faces[0], Vector3.Zero);
                    foreach (var point in template.Faces) template.Bounds = template.Bounds.Expand(point);
                    template.OpenBounds = new(template.OpenFaces[0], Vector3.Zero);
                    foreach (var point in template.OpenFaces) template.OpenBounds = template.OpenBounds.Expand(point);
                    template.Batches = batches.ToArray();
                    template.DoorBatches = doorBatches.ToArray();
                    if (!QuaterniusHouseTrial) _standardHouseStages.Add(stage, template);
                    GD.Print($"TERMCITY_QUATERNIUS_LAYOUT variant={variant} stage={stage} triangles={template.Faces.Length / 3} bounds={template.Bounds}");
                }
            }
            if (!QuaterniusHouseTrial) PrepareStandardHouseFoundation();
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            DisposeQuaterniusHouse();
            throw;
        }
        finally
        {
            foreach (var group in groups.Values) group.Surface.Dispose();
            foreach (var scene in scenes.Values) scene.Dispose();
            _quaterniusSourceMaterials.Clear();
        }
        if (merged)
        {
            foreach (var mesh in _referenceSourceMeshes) mesh.Dispose();
            _referenceSourceMeshes.Clear();
            _packRoofs.Clear();
        }
        _quaterniusLoaded = true;
        QuaterniusPrepareMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        GD.Print($"TERMCITY_QUATERNIUS_ASSET mode={QuaterniusHouseMode} source-modules={_quaterniusSourceModules} " +
            $"source-surfaces={_quaterniusSourceSurfaces} shared-materials={materials.Count} " +
            $"variants={_quaterniusHouses.Count(house => house.Faces.Length > 0)} triangles={_quaterniusHouses.Sum(house => house.Faces.Length) / 3} model-bytes={_quaterniusMeshBytes} " +
            $"unique-textures={textures.Count} source-textures={_quaterniusTextures.Count} " +
            $"texture-storage-bytes={_quaterniusTextureBytes} original-palette-bytes={_referenceTextureBytes} " +
            $"texture-rgba-upper-estimate={_quaterniusTextureUpperBytes} source-license=CC0 original-reference-geometry=True");
    }

    private static long ImportedMeshBytes(Mesh mesh, int surface)
    {
        using var arrays = mesh.SurfaceGetArrays(surface);
        return arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().LongLength * 48 +
            arrays[(int)Mesh.ArrayType.Index].AsInt32Array().LongLength * sizeof(int);
    }

    private void DisposeQuaterniusHouse()
    {
        _quaterniusModules?.Free();
        _quaterniusModules = null;
        foreach (var mesh in _referenceSourceMeshes) mesh.Dispose();
        _referenceSourceMeshes.Clear();
        _packRoofs.Clear();
        _packRoofFaces.Clear();
        _packRoofPeaks.Clear();
        foreach (int model in _quaterniusModelMaterials.Keys)
            if (_buildingMeshes.Remove(model, out var mesh)) mesh.Dispose();
        foreach (var material in _quaterniusOwnedMaterials) material.Dispose();
        _quaterniusOwnedMaterials.Clear();
        _quaterniusSourceMaterials.Clear();
        _referenceWallMaterials.Clear();
        _referenceStoneCornerTops.Clear();
        _quaterniusModelMaterials.Clear();
        _quaterniusHouses.Clear();
        _standardHouseStages.Clear();
        _standardHouseFoundation = default;
        _quaterniusMeshBytes = _quaterniusTextureBytes = _quaterniusTextureUpperBytes = 0;
        _referenceTextureBytes = 0;
        _quaterniusTextures.Clear();
        _quaterniusSourceModules = _quaterniusSourceSurfaces = _quaterniusModuleMeshNodes = 0;
        _quaterniusLoaded = false;
    }
}
