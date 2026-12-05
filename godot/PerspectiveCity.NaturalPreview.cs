using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private readonly record struct NaturalFoundationContext(GroundEpoch Ground, int Navigation, RoadMeshLayout? Layout);
    private sealed record NaturalFoundationChunk(ulong Stamp, ArrayMesh Mesh, GroundMaterial Ground, MeshInstance3D Node)
        : IDisposable
    {
        public void Dispose()
        {
            Node.GetParent()?.RemoveChild(Node);
            Node.Free();
            Mesh.Dispose();
            Ground.Dispose();
        }
    }

    private sealed record NaturalFoundationInfrastructure(Shader Shader, ShaderMaterial Committed, ShaderMaterial Proposed)
        : IDisposable
    {
        public void Dispose()
        {
            Committed.Dispose();
            Proposed.Dispose();
            Shader.Dispose();
        }
    }

    private NaturalFoundationContext? _naturalFoundationContext;
    private RoadSurfaceMeshes? _naturalFoundationBaseSurfaces;
    private RoadSurfaceMeshes? _naturalFoundationSurfaces;
    private NaturalHillSurface? _naturalFoundationSurface;
    private CellRect[] _naturalFoundationPlans = [];
    private Node3D? _naturalFoundationRoot;
    private readonly Dictionary<(int X, int Y), NaturalFoundationChunk> _naturalFoundationChunks = [];
    private readonly Dictionary<StandardMaterial3D, NaturalFoundationInfrastructure> _naturalFoundationInfrastructure = [];
    private readonly HashSet<(int X, int Y)> _naturalFoundationMaskedChunks = [];
    private ImageTexture? _naturalFoundationMask;
    private Vector4 _naturalFoundationMaskBounds = new(0, 0, 1, 1);

    private void UpdateNaturalFoundationPreview(GameSession session)
    {
        if (session.HeroControlled || session.Preview is not { Kind: PlacementKind.Building, Building: { } building } preview)
        {
            ResetNaturalFoundationPreview();
            return;
        }
        var plans = session.Game.PlanBuildings(building, preview.Area, preview.Rotation).ToArray();
        if (plans.Length == 0)
        {
            ResetNaturalFoundationPreview();
            return;
        }

        var map = session.Game.Map;
        var context = new NaturalFoundationContext(GroundVersion(session), map.NavigationVersion, _roadLayout);
        try
        {
            if (_naturalFoundationContext != context)
            {
                ResetNaturalFoundationPreview();
                _naturalFoundationContext = context;
                _naturalFoundationBaseSurfaces = _roadSurfaces ?? new RoadSurfaceMeshes(_roadLayout ??
                    new RoadMeshLayout(map, RoadRenderingEnabled ? _roads.Paths : []),
                    litGround: DepthStudyArtwork.UsesLighting(DepthTreatment),
                    litInfrastructure: TerrainStudyFixture.LitInfrastructure(TerrainTreatment),
                    edgeRelief: TerrainStudyFixture.EdgeRelief(TerrainTreatment));
            }
            if (!_naturalFoundationPlans.SequenceEqual(plans))
            {
                _naturalFoundationSurface = context.Ground.Natural.WithFoundations(plans);
                var baseline = _naturalFoundationBaseSurfaces ??
                    throw new InvalidOperationException("The committed foundation road surfaces were not prepared.");
                _naturalFoundationSurfaces = baseline.WithNaturalSurface(_naturalFoundationSurface);
                _naturalFoundationPlans = plans;
            }
            var surface = _naturalFoundationSurface ??
                throw new InvalidOperationException("The proposed foundation surface was not prepared.");
            var surfaces = _naturalFoundationSurfaces ??
                throw new InvalidOperationException("The proposed foundation road surfaces were not prepared.");
            var requested = NaturalFoundationChunks(map, plans);
            foreach (var key in _naturalFoundationChunks.Keys.Where(key => !requested.Contains(key)).ToArray())
            {
                _naturalFoundationChunks[key].Dispose();
                _naturalFoundationChunks.Remove(key);
            }
            foreach (var key in requested.OrderBy(key => key.Y).ThenBy(key => key.X))
            {
                const int span = TerrainSprite.ChunkCells;
                var area = new CellRect(key.X * span, key.Y * span,
                    Math.Min(span, map.Width - key.X * span), Math.Min(span, map.Height - key.Y * span));
                ulong stamp = surface.DependencyStamp(area);
                if (_naturalFoundationChunks.TryGetValue(key, out var retained) && retained.Stamp == stamp) continue;
                var packet = surfaces.Prepare(session, key.X, key.Y);
                var replacement = CreateNaturalFoundationChunk(map, key, stamp, packet);
                retained?.Dispose();
                _naturalFoundationChunks[key] = replacement;
            }
            PublishNaturalFoundationMask(map, requested);
            UpdateNaturalFoundationPreviewClock();
            RequestRender();
        }
        catch
        {
            ResetNaturalFoundationPreview();
            throw;
        }
    }

    private HashSet<(int X, int Y)> NaturalFoundationChunks(GameMap map, IReadOnlyList<CellRect> plans)
    {
        const int span = TerrainSprite.ChunkCells;
        const int reach = NaturalHillSurface.FoundationInfluenceCells;
        var result = new HashSet<(int X, int Y)>();
        foreach (var area in plans)
        {
            int left = Math.Max(0, Math.Max(_view.X, area.X - reach));
            int top = Math.Max(0, Math.Max(_view.Y, area.Y - reach));
            int right = Math.Min(map.Width - 1, Math.Min(_view.Right, area.Right + reach));
            int bottom = Math.Min(map.Height - 1, Math.Min(_view.Bottom, area.Bottom + reach));
            if (left > right || top > bottom) continue;
            for (int cy = top / span; cy <= bottom / span; cy++)
                for (int cx = left / span; cx <= right / span; cx++)
                    result.Add((cx, cy));
        }
        return result;
    }

    private NaturalFoundationChunk CreateNaturalFoundationChunk(GameMap map, (int X, int Y) key, ulong stamp,
        RoadSurfaceMeshes.PreparedChunk packet)
    {
        var ground = CreateNaturalFoundationGroundMaterial(GroundTexturePacket.Prepare(map, key.X, key.Y));
        var mesh = new ArrayMesh();
        MeshInstance3D? node = null;
        try
        {
            Append(packet.Ground, ground.Material);
            Append(packet.Roads, NaturalFoundationInfrastructureMaterial(_roadMaterial, proposed: true));
            Append(packet.Banks, NaturalFoundationInfrastructureMaterial(_cliffMaterial, proposed: true));
            node = new MeshInstance3D { Mesh = mesh };
            if (_naturalFoundationRoot is null)
            {
                _naturalFoundationRoot = new Node3D();
                _viewport.AddChild(_naturalFoundationRoot);
            }
            _naturalFoundationRoot.AddChild(node);
            return new(stamp, mesh, ground, node);
        }
        catch
        {
            if (node is not null)
            {
                node.GetParent()?.RemoveChild(node);
                node.Free();
            }
            mesh.Dispose();
            ground.Dispose();
            throw;
        }

        void Append(RoadSurfaceMeshes.MeshData? data, Material material)
        {
            if (data is not { Points.Length: > 0 }) return;
            int index = mesh.GetSurfaceCount();
            data.AppendTo(mesh);
            mesh.SurfaceSetMaterial(index, material);
        }
    }

    private GroundMaterial CreateNaturalFoundationGroundMaterial(GroundTexturePacket pixels)
    {
        const int span = TerrainSprite.ChunkCells;
        var textures = new List<ImageTexture>(4);
        var material = new ShaderMaterial { Shader = _terrainShader };
        try
        {
            ImageTexture Texture(int width, int height, Image.Format format, byte[] bytes)
            {
                using var image = Image.CreateFromData(width, height, false, format, bytes);
                var texture = ImageTexture.CreateFromImage(image);
                textures.Add(texture);
                return texture;
            }
            var ground = new GroundMaterial(
                Texture(pixels.Width, pixels.Height, Image.Format.Rgba8, pixels.Terrain),
                Texture(WorldTerrainTexture.VariationPixels, WorldTerrainTexture.VariationPixels, Image.Format.L8, pixels.Variations),
                Texture(span, span, Image.Format.Rgbaf, pixels.Flow),
                Texture(span + 2, span + 2, Image.Format.Rgbaf, pixels.Shore), material, pixels.RiverFlow);
            ConfigureEnvironmentGroundMaterial(material);
            material.SetShaderParameter("terrain_atlas", _terrainAtlas is { } atlas ? Variant.From(atlas) : default);
            material.SetShaderParameter("terrain_data", ground.Texture);
            material.SetShaderParameter("terrain_variation", ground.Variation);
            material.SetShaderParameter("flow_image", ground.Flow);
            material.SetShaderParameter("shore_image", ground.Shore);
            material.SetShaderParameter("terrain_balanced", TerrainStudyFixture.EdgeRelief(TerrainTreatment));
            material.SetShaderParameter("natural_foundation_mask_enabled", false);
            return ground;
        }
        catch
        {
            material.Dispose();
            foreach (var texture in textures) texture.Dispose();
            throw;
        }
    }

    private void ConfigureNaturalFoundationGroundMaterial(ShaderMaterial material, int chunkX, int chunkY)
    {
        bool enabled = _naturalFoundationMask is not null && _naturalFoundationMaskedChunks.Contains((chunkX, chunkY));
        SetNaturalFoundationMask(material, enabled);
    }

    private void PublishNaturalFoundationMask(GameMap map, HashSet<(int X, int Y)> requested)
    {
        if (_naturalFoundationMaskedChunks.SetEquals(requested)) return;
        if (requested.Count == 0)
        {
            ClearNaturalFoundationMask();
            return;
        }
        const int span = TerrainSprite.ChunkCells;
        int left = requested.Min(key => key.X) * span, top = requested.Min(key => key.Y) * span;
        int width = Math.Min(map.Width, (requested.Max(key => key.X) + 1) * span) - left;
        int height = Math.Min(map.Height, (requested.Max(key => key.Y) + 1) * span) - top;
        var pixels = new byte[width * height];
        foreach (var (cx, cy) in requested)
            for (int y = cy * span; y < Math.Min(map.Height, (cy + 1) * span); y++)
                Array.Fill(pixels, byte.MaxValue, (y - top) * width + cx * span - left,
                    Math.Min(span, map.Width - cx * span));
        using var image = Image.CreateFromData(width, height, false, Image.Format.L8, pixels);
        if (_naturalFoundationMask is null) _naturalFoundationMask = ImageTexture.CreateFromImage(image);
        else if (_naturalFoundationMask.GetWidth() == width && _naturalFoundationMask.GetHeight() == height)
            _naturalFoundationMask.Update(image);
        else _naturalFoundationMask.SetImage(image);
        _naturalFoundationMaskBounds = new(left, top, width, height);
        var changed = _naturalFoundationMaskedChunks.Union(requested).ToArray();
        _naturalFoundationMaskedChunks.Clear();
        _naturalFoundationMaskedChunks.UnionWith(requested);
        foreach (var key in changed)
            if (_groundMaterials.TryGetValue(key, out var ground))
                ConfigureNaturalFoundationGroundMaterial(ground.Material, key.X, key.Y);
        foreach (var infrastructure in _naturalFoundationInfrastructure.Values)
            SetNaturalFoundationMask(infrastructure.Committed, true);
        RequestRender();
    }

    private void SetNaturalFoundationMask(ShaderMaterial material, bool enabled)
    {
        material.SetShaderParameter("natural_foundation_mask_enabled", enabled);
        material.SetShaderParameter("natural_foundation_mask_bounds", _naturalFoundationMaskBounds);
        if (enabled) material.SetShaderParameter("natural_foundation_mask",
            _naturalFoundationMask ?? throw new InvalidOperationException("An active foundation preview requires its mask."));
        else material.SetShaderParameter("natural_foundation_mask", default);
    }

    private ShaderMaterial NaturalFoundationInfrastructureMaterial(StandardMaterial3D source, bool proposed = false)
    {
        if (source != _roadMaterial && source != _cliffMaterial)
            throw new ArgumentException("Foundation previews wrap only the canonical road and bank materials.", nameof(source));
        string cull = source.CullMode switch
        {
            BaseMaterial3D.CullModeEnum.Back => "cull_back",
            BaseMaterial3D.CullModeEnum.Front => "cull_front",
            _ => "cull_disabled",
        };
        string code = "shader_type spatial;\nrender_mode " +
            (source.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded ? "unshaded, " : "") +
            cull + ";\n" + NaturalFoundationInfrastructureShaderBody;
        if (!_naturalFoundationInfrastructure.TryGetValue(source, out var cached))
        {
            var shader = new Shader { Code = code };
            cached = new(shader, new ShaderMaterial { Shader = shader }, new ShaderMaterial { Shader = shader });
            _naturalFoundationInfrastructure.Add(source, cached);
        }
        else if (cached.Shader.Code != code) cached.Shader.Code = code;
        var mud = source == _cliffMaterial ? EnvironmentTextures(EnvironmentSurfaceArtwork.Surface.Mud) : null;
        foreach (var material in new[] { cached.Committed, cached.Proposed })
        {
            material.SetShaderParameter("infrastructure_albedo", source.AlbedoColor);
            material.SetShaderParameter("infrastructure_roughness", source.Roughness);
            material.SetShaderParameter("infrastructure_specular", source.MetallicSpecular);
            material.SetShaderParameter("infrastructure_has_texture", source.AlbedoTexture is not null);
            material.SetShaderParameter("infrastructure_texture",
                source.AlbedoTexture is { } texture ? Variant.From(texture) : default);
            material.SetShaderParameter("infrastructure_shore_mud", mud is not null);
            if (mud is not null) material.SetShaderParameter("infrastructure_mud", mud.AlbedoRoughness);
        }
        SetNaturalFoundationMask(cached.Committed, _naturalFoundationMask is not null);
        cached.Proposed.SetShaderParameter("natural_foundation_mask_enabled", false);
        return proposed ? cached.Proposed : cached.Committed;
    }

    private void UpdateNaturalFoundationPreviewClock()
    {
        foreach (var chunk in _naturalFoundationChunks.Values)
            chunk.Ground.Material.SetShaderParameter("flow_clock", (float)WaterFlowRenderClock);
    }

    private bool TryNaturalFoundationPreviewMinimum(GameMap map, CellRect area, out float minimum)
    {
        minimum = 0;
        if (_naturalFoundationContext is not { } context || !ReferenceEquals(context.Ground.Map, map) ||
            _naturalFoundationSurface is not { } surface || _naturalFoundationSurfaces is not { } surfaces)
            return false;
        minimum = surface.HeightRange(area).Min;
        foreach (var cell in area.Cells())
            foreach (var point in surfaces.GroundFaces(map, cell.X, cell.Y, land: false))
                minimum = Math.Min(minimum, point.Y);
        return true;
    }

    private void ClearNaturalFoundationMask()
    {
        foreach (var key in _naturalFoundationMaskedChunks)
            if (_groundMaterials.TryGetValue(key, out var ground)) SetNaturalFoundationMask(ground.Material, false);
        foreach (var infrastructure in _naturalFoundationInfrastructure.Values)
            SetNaturalFoundationMask(infrastructure.Committed, false);
        _naturalFoundationMaskedChunks.Clear();
        _naturalFoundationMask?.Dispose();
        _naturalFoundationMask = null;
        _naturalFoundationMaskBounds = new(0, 0, 1, 1);
    }

    private void ResetNaturalFoundationPreview()
    {
        bool changed = _naturalFoundationChunks.Count > 0 || _naturalFoundationMask is not null;
        ClearNaturalFoundationMask();
        foreach (var chunk in _naturalFoundationChunks.Values) chunk.Dispose();
        _naturalFoundationChunks.Clear();
        if (_naturalFoundationRoot is { } root)
        {
            root.GetParent()?.RemoveChild(root);
            root.Free();
        }
        _naturalFoundationRoot = null;
        _naturalFoundationPlans = [];
        _naturalFoundationSurface = null;
        _naturalFoundationSurfaces = null;
        _naturalFoundationBaseSurfaces = null;
        _naturalFoundationContext = null;
        if (changed) RequestRender();
    }

    private void DisposeNaturalFoundationPreview()
    {
        ResetNaturalFoundationPreview();
        foreach (var infrastructure in _naturalFoundationInfrastructure.Values) infrastructure.Dispose();
        _naturalFoundationInfrastructure.Clear();
    }

    private const string NaturalFoundationInfrastructureShaderBody = """
        uniform sampler2D natural_foundation_mask : filter_nearest, repeat_disable;
        uniform vec4 natural_foundation_mask_bounds = vec4(0.0, 0.0, 1.0, 1.0);
        uniform bool natural_foundation_mask_enabled = false;
        uniform sampler2D infrastructure_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec4 infrastructure_albedo = vec4(1.0);
        uniform float infrastructure_roughness = 1.0;
        uniform float infrastructure_specular = 0.0;
        uniform bool infrastructure_has_texture = false;
        uniform bool infrastructure_shore_mud = false;
        uniform sampler2D infrastructure_mud : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec4 infrastructure_tint;
        varying vec3 infrastructure_world;
        void vertex() {
            infrastructure_tint = COLOR;
            infrastructure_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }
        void fragment() {
            if (natural_foundation_mask_enabled) {
                // Both canonical infrastructure streams retain emitting-cell centers in UV2.
                vec2 owner = UV2;
                vec2 mask_uv = (owner - natural_foundation_mask_bounds.xy) / natural_foundation_mask_bounds.zw;
                if (all(greaterThanEqual(mask_uv, vec2(0.0))) && all(lessThan(mask_uv, vec2(1.0)))
                    && texture(natural_foundation_mask, mask_uv).r > 0.5) discard;
            }
            vec3 color = infrastructure_albedo.rgb * infrastructure_tint.rgb;
            if (infrastructure_has_texture) color *= texture(infrastructure_texture, UV).rgb;
            ALBEDO = color;
            ROUGHNESS = infrastructure_roughness;
            SPECULAR = infrastructure_specular;
            // Shore markers change material only; the closing faces stay opaque and pickable.
            if (infrastructure_shore_mud && infrastructure_tint.a < 0.5) {
                vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
                vec2 uv = abs(world_normal.x) > abs(world_normal.z)
                    ? infrastructure_world.zy : infrastructure_world.xy;
                vec4 mud = texture(infrastructure_mud, uv / 2.5);
                float wet = 1.0 - smoothstep(0.0, 0.25, infrastructure_world.y);
                ALBEDO = mud.rgb * mix(vec3(1.0), vec3(0.62, 0.65, 0.68), wet);
                ROUGHNESS = mix(mud.a, 0.63, wet);
                SPECULAR = mix(0.16, 0.28, wet);
            }
        }
        """;
}
