using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    internal const string CaveStoneMaterialName = "TermCityNaturalRock";
    internal const string CaveEarthMaterialName = "TermCityCaveEarth";
    internal const string CaveTerrainMaterialName = "TermCityCaveTerrainBlend";
    private readonly Dictionary<int, ArrayMesh> _caveMeshes = [];
    private readonly Dictionary<int, ArrayMesh> _caveGroundMeshes = [];
    private readonly List<ImageTexture> _caveStoneTextures = [];
    private StandardMaterial3D? _caveStoneMaterial;
    private StandardMaterial3D? _caveEarthMaterial;
    private ImageTexture? _caveEarthTexture, _caveMudTexture, _caveMudNormal;
    private ShaderMaterial? _caveTerrainMaterial, _caveApronMaterial;
    private Shader? _caveTerrainShader, _caveApronShader;

    private void DrawCave(SettlementCave? cave)
    {
        if (cave is null) return;
        var forward = cave.Forward;
        var placement = new Transform3D(new Basis(new(-forward.Y, 0, forward.X), Vector3.Up,
            new(-forward.X, 0, -forward.Y)), new(cave.Mouth.X + .5f, cave.GroundHeight, cave.Mouth.Y + .5f));
        var triangles = CaveArtwork.Mesh(cave).Triangles;
        if (!_caveMeshes.TryGetValue(cave.GeometryVersion, out var mesh))
        {
            PrepareCaveStoneMaterial();
            if (cave.GeometryVersion >= 2) PrepareCaveTerrainMaterials();
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            var inverse = placement.AffineInverse();
            var normals = new Dictionary<Vector3, Vector3>();
            if (cave.GeometryVersion >= 1)
                foreach (var face in triangles)
                {
                    var a = inverse * new Vector3(face.A.X, face.A.Y, face.A.Z);
                    var b = inverse * new Vector3(face.B.X, face.B.Y, face.B.Z);
                    var c = inverse * new Vector3(face.C.X, face.C.Y, face.C.Z);
                    var normal = (b - a).Cross(c - a);
                    if (normal.Y < 0 && a.Y <= 0 && b.Y <= 0 && c.Y <= 0) continue;
                    foreach (var point in new[] { a, b, c })
                        normals[point] = normals.GetValueOrDefault(point) + normal;
                }
            for (int index = 0; index < triangles.Count; index++)
            {
                var face = triangles[index];
                var a = inverse * new Vector3(face.A.X, face.A.Y, face.A.Z);
                var b = inverse * new Vector3(face.B.X, face.B.Y, face.B.Z);
                var c = inverse * new Vector3(face.C.X, face.C.Y, face.C.Z);
                var normal = (b - a).Cross(c - a);
                if (normal.LengthSquared() < 1e-12f)
                    throw new InvalidOperationException("The cave cannot render a degenerate rock facet.");
                normal = normal.Normalized();
                bool underside = normal.Y < 0 && a.Y <= 0 && b.Y <= 0 && c.Y <= 0;
                var middle = (a + b + c) / 3;
                bool shoulder = cave.GeometryVersion >= 2 && Math.Abs(middle.X) > 6 &&
                    Math.Abs(middle.X) < 10.5f && middle.Z < 0 && middle.Y > 3 && normal.Z < -.25f;
                var across = (b - a).Normalized();
                var up = normal.Cross(across);
                foreach (var vertex in new[] { a, c, b })
                {
                    var shadingNormal = cave.GeometryVersion >= 1 && !underside
                        ? normals[vertex].Normalized() : normal;
                    if (shoulder)
                        shadingNormal = shadingNormal.Lerp(normal,
                            .3f * Math.Clamp((10.5f - Math.Abs(middle.X)) / 1.5f, 0, 1)).Normalized();
                    if (cave.GeometryVersion >= 2 && vertex.Y == 0 && shadingNormal.Y > .5f) shadingNormal = Vector3.Up;
                    tool.SetNormal(shadingNormal);
                    tool.SetColor(new(CaveGrassWeight(vertex, shadingNormal), 0, 0, 1));
                    tool.SetUV(new((vertex - a).Dot(across), (vertex - a).Dot(up)));
                    tool.AddVertex(vertex);
                }
            }
            tool.GenerateTangents();
            tool.SetMaterial(cave.GeometryVersion >= 2 ? _caveTerrainMaterial : _caveStoneMaterial);
            mesh = tool.Commit() ?? throw new InvalidOperationException("The shared cave shell has no triangles.");
            _caveMeshes.Add(cave.GeometryVersion, mesh);
        }
        _world.AddChild(new MeshInstance3D { Mesh = mesh, Transform = placement });
        DrawCaveGroundCover(cave, placement);
        var bounds = TransformBounds(placement, mesh.GetAabb());
        RecordPickBox(_naturalPickGroups, cave.Mouth, bounds);
        var group = _naturalPickGroups[cave.Mouth];
        foreach (var face in triangles)
            group.Triangles.Add((new(face.A.X, face.A.Y, face.A.Z), new(face.B.X, face.B.Y, face.B.Z),
                new(face.C.X, face.C.Y, face.C.Z)));
    }

    private void DrawCaveGroundCover(SettlementCave cave, Transform3D placement)
    {
        if (!_caveGroundMeshes.TryGetValue(cave.GeometryVersion, out var mesh))
        {
            if (cave.GeometryVersion >= 2) PrepareCaveTerrainMaterials();
            else PrepareCaveEarthMaterial();
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            var inverse = placement.AffineInverse();
            foreach (var face in CaveArtwork.GroundCover(cave))
                foreach (var point in new[] { face.A, face.C, face.B })
                {
                    var vertex = inverse * new Vector3(point.X, point.Y, point.Z);
                    tool.SetNormal(Vector3.Up);
                    tool.SetColor(new(1, 1, 1, CaveArtwork.GroundCoverOpacity(cave, point)));
                    tool.SetUV(new(vertex.X / 3.6f, vertex.Z / 3.6f));
                    tool.AddVertex(vertex);
                }
            tool.SetMaterial(cave.GeometryVersion >= 2 ? _caveApronMaterial : _caveEarthMaterial);
            mesh = tool.Commit() ?? throw new InvalidOperationException("The cave dirt clearing has no triangles.");
            _caveGroundMeshes.Add(cave.GeometryVersion, mesh);
        }
        _world.AddChild(new MeshInstance3D { Mesh = mesh, Transform = placement });
    }

    private static float CaveGrassWeight(Vector3 point, Vector3 normal)
    {
        static float Smooth(float a, float b, float value)
        {
            float t = Math.Clamp((value - a) / (b - a), 0, 1);
            return t * t * (3 - 2 * t);
        }
        float gentle = Smooth(.58f, .88f, normal.Y);
        float toe = 1 - Smooth(.25f, 2.2f, point.Y);
        float upland = Smooth(4, 9, point.Z);
        float patches = .83f + .17f * MathF.Sin(point.X * .43f + point.Z * .29f) *
            MathF.Sin(point.X * .21f - point.Z * .37f);
        return gentle * Math.Max(toe, upland * patches);
    }

    private void PrepareCaveTerrainMaterials()
    {
        if (_caveTerrainMaterial is not null) return;
        PrepareCaveStoneMaterial();
        var stone = _caveStoneMaterial ?? throw new InvalidOperationException("The cave's shared stone maps were not prepared.");
        var grass = EnvironmentTextures(EnvironmentSurfaceArtwork.Surface.Grass);
        var earth = EnvironmentTextures(EnvironmentSurfaceArtwork.Surface.Earth);
        _caveTerrainShader = new Shader { Code = CaveTerrainShaderCode };
        _caveApronShader = new Shader { Code = CaveApronShaderCode };
        _caveTerrainMaterial = new ShaderMaterial { ResourceName = CaveTerrainMaterialName, Shader = _caveTerrainShader };
        _caveTerrainMaterial.SetShaderParameter("rock_albedo", stone.AlbedoTexture);
        _caveTerrainMaterial.SetShaderParameter("rock_normal", stone.NormalTexture);
        _caveTerrainMaterial.SetShaderParameter("rock_roughness", stone.RoughnessTexture);
        _caveTerrainMaterial.SetShaderParameter("rock_scale", stone.Uv1Scale);
        _caveTerrainMaterial.SetShaderParameter("environment_grass", grass.AlbedoRoughness);
        _caveTerrainMaterial.SetShaderParameter("environment_grass_render_scale", (float)RenderScale);
        _caveTerrainMaterial.SetShaderParameter("environment_earth", earth.AlbedoRoughness);
        _caveTerrainMaterial.SetShaderParameter("environment_earth_normal", earth.Normal);
        _caveTerrainMaterial.SetShaderParameter("terrain_balanced", TerrainStudyFixture.EdgeRelief(TerrainTreatment));
        var (mudAlbedo, mudNormal) = PrepareCaveMudTextures();
        _caveApronMaterial = new ShaderMaterial { ResourceName = CaveEarthMaterialName, Shader = _caveApronShader };
        _caveApronMaterial.SetShaderParameter("mud_albedo", mudAlbedo);
        _caveApronMaterial.SetShaderParameter("mud_normal", mudNormal);
        _caveApronMaterial.SetShaderParameter("terrain_balanced", TerrainStudyFixture.EdgeRelief(TerrainTreatment));
    }

    private const string CaveLandShaderCommon = """
        uniform sampler2D environment_earth : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D environment_earth_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform bool terrain_balanced = false;
        varying vec3 cave_world;
        varying vec3 cave_local;
        varying vec3 cave_local_normal;
        void vertex() {
            cave_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            cave_local = VERTEX;
            cave_local_normal = NORMAL;
        }
        vec3 grouped(vec3 color, float detail_weight) {
            float grouping = sin(dot(cave_world.xz, vec2(0.17, 0.11)))
                * sin(dot(cave_world.xz, vec2(-0.09, 0.19)));
            return color * (1.0 + grouping * 0.045 * detail_weight) * (terrain_balanced ? 0.98 : 1.0);
        }
        vec3 perturbed_normal(vec3 base_normal, vec3 detail) {
            vec3 axis = abs(base_normal.x) < 0.95 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 0.0, 1.0);
            vec3 across = normalize(axis - base_normal * dot(axis, base_normal));
            vec3 along = cross(across, base_normal);
            detail = normalize(vec3(detail.xy * 0.65, detail.z));
            return normalize(across * detail.x + along * detail.y + base_normal * detail.z);
        }
        """;

    private const string CaveTerrainShaderCode = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2D rock_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D rock_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D rock_roughness : filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec3 rock_scale = vec3(0.2777778);
        """ + CaveLandShaderCommon + EnvironmentGrassShaderFunctions + """
        void fragment() {
            float grass_footprint = max(length(dFdx(cave_world.xz)), length(dFdy(cave_world.xz)))
                * environment_grass_render_scale;
            vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
            vec3 weights = pow(abs(normalize(cave_local_normal)), vec3(4.0));
            weights /= max(dot(weights, vec3(1.0)), 0.0001);
            vec3 uv = cave_local * rock_scale;
            vec3 rock = texture(rock_albedo, uv.zy).rgb * weights.x
                + texture(rock_albedo, uv.xz).rgb * weights.y + texture(rock_albedo, uv.xy).rgb * weights.z;
            vec3 rock_n = (texture(rock_normal, uv.zy).rgb * weights.x
                + texture(rock_normal, uv.xz).rgb * weights.y + texture(rock_normal, uv.xy).rgb * weights.z) * 2.0 - 1.0;
            float rough = texture(rock_roughness, uv.zy).r * weights.x
                + texture(rock_roughness, uv.xz).r * weights.y + texture(rock_roughness, uv.xy).r * weights.z;
            vec2 ground_uv = cave_world.xz / 4.0;
            vec4 earth = texture(environment_earth, ground_uv);
            vec3 earth_n = texture(environment_earth_normal, ground_uv).rgb * 2.0 - 1.0;
            float cover = environment_grass_edge(cave_world.xz, clamp(COLOR.r, 0.0, 1.0));
            vec4 grass = earth;
            vec3 grass_n = earth_n;
            if (cover > 0.0) environment_sample_grass(cave_world.xz, grass_footprint, grass, grass_n);
            grass.rgb *= environment_grass_terrain_tint(cave_world.y, world_normal.y);
            float soil = cover * (1.0 - cover) * 0.7;
            ALBEDO = mix(mix(rock, grouped(earth.rgb, 1.0), soil),
                grouped(grass.rgb, 0.0), cover);
            ROUGHNESS = mix(mix(rough, earth.a, soil), grass.a, cover);
            SPECULAR = 0.16;
            vec3 detail = normalize(mix(mix(rock_n, earth_n, soil), grass_n, cover));
            NORMAL = normalize((VIEW_MATRIX * vec4(perturbed_normal(world_normal, detail), 0.0)).xyz);
        }
        """;

    private const string CaveApronShaderCode = """
        shader_type spatial;
        render_mode depth_prepass_alpha;
        uniform sampler2D mud_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D mud_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        """ + CaveLandShaderCommon + EnvironmentGrassNoiseFunctions + """
        void fragment() {
            vec2 uv = cave_world.xz / 5.0;
            vec4 mud = texture(mud_albedo, uv);
            vec3 detail = texture(mud_normal, uv).rgb * 2.0 - 1.0;
            ALBEDO = grouped(mud.rgb, 1.0);
            ROUGHNESS = mud.a;
            SPECULAR = 0.3;
            ALPHA = environment_grass_edge(cave_world.xz, clamp(COLOR.a, 0.0, 1.0));
            vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
            NORMAL = normalize((VIEW_MATRIX * vec4(perturbed_normal(world_normal, detail), 0.0)).xyz);
        }
        """;

    private (ImageTexture Albedo, ImageTexture Normal) PrepareCaveMudTextures()
    {
        const int size = 256;
        var heights = new float[size * size];
        var colors = new byte[size * size * 4];
        var normals = new byte[colors.Length];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                heights[y * size + x] = .45f * CaveMaterialField(x, y, size, 4) +
                    .3f * CaveMaterialField(x, y, size, 11) + .25f * CaveMaterialField(x, y, size, 27);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int at = (y * size + x) * 4;
                float height = heights[y * size + x];
                colors[at] = (byte)(52 + 39 * height);
                colors[at + 1] = (byte)(44 + 34 * height);
                colors[at + 2] = (byte)(31 + 25 * height);
                colors[at + 3] = (byte)(175 + 35 * height);
                float Sample(int sx, int sy) => heights[((sy + size) % size) * size + (sx + size) % size];
                var normal = new Vector3((Sample(x - 1, y) - Sample(x + 1, y)) * 7,
                    (Sample(x, y - 1) - Sample(x, y + 1)) * 7, 1).Normalized();
                normals[at] = (byte)((normal.X * .5f + .5f) * 255);
                normals[at + 1] = (byte)((normal.Y * .5f + .5f) * 255);
                normals[at + 2] = (byte)((normal.Z * .5f + .5f) * 255);
                normals[at + 3] = 255;
            }
        var albedo = PixelTexture(size, size, colors);
        var detail = PixelTexture(size, size, normals);
        _caveMudTexture = albedo;
        _caveMudNormal = detail;
        return (albedo, detail);
    }

    private void PrepareCaveEarthMaterial()
    {
        if (_caveEarthMaterial is not null) return;
        const int size = 256;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float field = .7f * CaveMaterialField(x, y, size, 6) + .3f * CaveMaterialField(x, y, size, 12);
                float tone = .88f + MathF.Round(field * 8) * .03f;
                int at = (y * size + x) * 4;
                pixels[at] = (byte)Math.Clamp((int)(111 * tone), 0, 255);
                pixels[at + 1] = (byte)Math.Clamp((int)(84 * tone), 0, 255);
                pixels[at + 2] = (byte)Math.Clamp((int)(58 * tone), 0, 255);
                pixels[at + 3] = 255;
            }
        _caveEarthTexture = PixelTexture(size, size, pixels);
        _caveEarthMaterial = new StandardMaterial3D
        {
            ResourceName = CaveEarthMaterialName,
            AlbedoColor = Colors.White,
            AlbedoTexture = _caveEarthTexture,
            Roughness = 1,
            Metallic = 0,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            TextureRepeat = true,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
    }

    private void PrepareCaveStoneMaterial()
    {
        if (_caveStoneMaterial is not null) return;
        const int size = 256;
        var heights = new float[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                heights[y * size + x] = .72f * CaveMaterialField(x, y, size, 4) +
                    .28f * CaveMaterialField(x, y, size, 8);
        var albedo = new byte[size * size * 4];
        var normals = new byte[albedo.Length];
        var roughness = new byte[albedo.Length];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int pixel = (y * size + x) * 4;
                float height = heights[y * size + x];
                float shade = .34f + MathF.Round(height * 6) / 6 * .09f;
                Write(albedo, pixel, shade * .97f, shade, shade * 1.02f);
                float Sample(int sx, int sy) => heights[((sy + size) % size) * size + (sx + size) % size];
                var normal = new Vector3((Sample(x - 1, y) - Sample(x + 1, y)) * 4,
                    (Sample(x, y + 1) - Sample(x, y - 1)) * 4, 1).Normalized();
                Write(normals, pixel, normal.X * .5f + .5f, normal.Y * .5f + .5f, normal.Z * .5f + .5f);
                float rough = .86f + height * .12f;
                Write(roughness, pixel, rough, rough, rough);
            }
        try
        {
            foreach (var pixels in new[] { albedo, normals, roughness })
                _caveStoneTextures.Add(PixelTexture(size, size, pixels));
            _caveStoneMaterial = new StandardMaterial3D
            {
                ResourceName = CaveStoneMaterialName,
                AlbedoColor = Colors.White,
                AlbedoTexture = _caveStoneTextures[0],
                NormalEnabled = true,
                NormalTexture = _caveStoneTextures[1],
                Roughness = 1,
                RoughnessTexture = _caveStoneTextures[2],
                RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Red,
                Metallic = 0,
                Uv1Triplanar = true,
                Uv1WorldTriplanar = false,
                Uv1Scale = Vector3.One / 3.6f,
                TextureRepeat = true,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            };
        }
        catch
        {
            DisposeCaveArtwork();
            throw;
        }

        static void Write(byte[] pixels, int at, float red, float green, float blue)
        {
            pixels[at] = (byte)Math.Clamp((int)MathF.Round(red * 255), 0, 255);
            pixels[at + 1] = (byte)Math.Clamp((int)MathF.Round(green * 255), 0, 255);
            pixels[at + 2] = (byte)Math.Clamp((int)MathF.Round(blue * 255), 0, 255);
            pixels[at + 3] = 255;
        }
    }

    private static float CaveMaterialField(int x, int y, int size, int cells)
    {
        float sx = (float)x / size * cells, sy = (float)y / size * cells;
        int ix = (int)MathF.Floor(sx), iy = (int)MathF.Floor(sy);
        float tx = sx - ix, ty = sy - iy;
        tx = tx * tx * (3 - 2 * tx);
        ty = ty * ty * (3 - 2 * ty);
        float At(int a, int b) => CellHash.Pick(a % cells + cells * 19, b % cells + 71, 1024) / 1023f;
        return Mathf.Lerp(Mathf.Lerp(At(ix, iy), At(ix + 1, iy), tx),
            Mathf.Lerp(At(ix, iy + 1), At(ix + 1, iy + 1), tx), ty);
    }

    private void ResetCaveArtworkGeometry()
    {
        foreach (var mesh in _caveMeshes.Values) mesh.Dispose();
        _caveMeshes.Clear();
        foreach (var mesh in _caveGroundMeshes.Values) mesh.Dispose();
        _caveGroundMeshes.Clear();
    }

    private void DisposeCaveArtwork()
    {
        ResetCaveArtworkGeometry();
        DisposeCaveTerrainMaterials();
        _caveEarthMaterial?.Dispose();
        _caveEarthMaterial = null;
        _caveEarthTexture?.Dispose();
        _caveEarthTexture = null;
        _caveStoneMaterial?.Dispose();
        _caveStoneMaterial = null;
        foreach (var texture in _caveStoneTextures) texture.Dispose();
        _caveStoneTextures.Clear();
    }

    private void DisposeCaveTerrainMaterials()
    {
        _caveTerrainMaterial?.Dispose();
        _caveApronMaterial?.Dispose();
        _caveTerrainShader?.Dispose();
        _caveApronShader?.Dispose();
        _caveMudTexture?.Dispose();
        _caveMudNormal?.Dispose();
        _caveMudTexture = _caveMudNormal = null;
        _caveTerrainMaterial = _caveApronMaterial = null;
        _caveTerrainShader = _caveApronShader = null;
    }
}
