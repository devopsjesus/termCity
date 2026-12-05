using Godot;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private enum EnvironmentSurface { Bark, Foliage, Rock }

    private sealed record EnvironmentMaps(ImageTexture AlbedoRoughness, ImageTexture Normal) : IDisposable
    {
        public void Dispose()
        {
            AlbedoRoughness.Dispose();
            Normal.Dispose();
        }
    }

    private readonly Dictionary<EnvironmentSurfaceArtwork.Surface, EnvironmentMaps> _environmentMaps = [];
    private readonly Dictionary<(EnvironmentSurface Surface, int Variant), StandardMaterial3D> _environmentMaterials = [];

    private EnvironmentMaps EnvironmentTextures(EnvironmentSurfaceArtwork.Surface surface)
    {
        if (_environmentMaps.TryGetValue(surface, out var cached)) return cached;
        var artwork = EnvironmentSurfaceArtwork.Create(surface);
        var albedo = PixelTexture(EnvironmentSurfaceArtwork.Size, EnvironmentSurfaceArtwork.Size, artwork.AlbedoRoughness);
        ImageTexture normal;
        try
        {
            normal = PixelTexture(EnvironmentSurfaceArtwork.Size, EnvironmentSurfaceArtwork.Size, artwork.Normal);
        }
        catch
        {
            albedo.Dispose();
            throw;
        }
        var maps = new EnvironmentMaps(albedo, normal);
        _environmentMaps.Add(surface, maps);
        return maps;
    }

    // Bark: U 0..1 around the trunk, V in world units along it; one V repeat is 3m.
    // Foliage/rock: local-space triplanar mapping; no mesh UVs or tangents required.
    private StandardMaterial3D EnvironmentMaterial(EnvironmentSurface surface, int variant = 0)
    {
        if ((uint)variant > 3) throw new ArgumentOutOfRangeException(nameof(variant), "Environment variants are 0 through 3.");
        if (!Enum.IsDefined(surface)) throw new ArgumentOutOfRangeException(nameof(surface));
        if (_environmentMaterials.TryGetValue((surface, variant), out var cached)) return cached;
        var material = new StandardMaterial3D
        {
            ResourceName = $"TermCityEnvironment{surface}{variant}",
            AlbedoColor = new Color(1 - variant * .025f, 1 - variant * .018f, 1 - variant * .03f),
            Roughness = 1,
            Metallic = 0,
            NormalEnabled = true,
            NormalScale = .65f,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            TextureRepeat = true,
            Uv1Triplanar = surface != EnvironmentSurface.Bark,
            Uv1WorldTriplanar = false,
            Uv1Scale = surface == EnvironmentSurface.Foliage ? Vector3.One / 1.6f
                : surface == EnvironmentSurface.Bark ? new Vector3(1, 1f / 3, 1) : Vector3.One,
        };
        try
        {
            if (surface == EnvironmentSurface.Rock)
            {
                // Borrow the cave owner's current maps, never its material or texture ownership.
                PrepareCaveStoneMaterial();
                var stone = _caveStoneMaterial ?? throw new InvalidOperationException("The shared cave stone maps were not prepared.");
                material.AlbedoTexture = stone.AlbedoTexture;
                material.NormalTexture = stone.NormalTexture;
                material.RoughnessTexture = stone.RoughnessTexture;
                material.RoughnessTextureChannel = stone.RoughnessTextureChannel;
                material.Uv1Scale = stone.Uv1Scale;
                material.NormalScale = stone.NormalScale;
            }
            else
            {
                var maps = EnvironmentTextures(surface == EnvironmentSurface.Bark
                    ? EnvironmentSurfaceArtwork.Surface.Bark : EnvironmentSurfaceArtwork.Surface.Foliage);
                material.AlbedoTexture = maps.AlbedoRoughness;
                material.NormalTexture = maps.Normal;
                material.RoughnessTexture = maps.AlbedoRoughness;
                material.RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Alpha;
            }
            _environmentMaterials.Add((surface, variant), material);
        }
        catch
        {
            material.Dispose();
            throw;
        }
        return material;
    }

    private void ConfigureEnvironmentGroundMaterial(ShaderMaterial material)
    {
        var grass = EnvironmentTextures(EnvironmentSurfaceArtwork.Surface.Grass);
        var earth = EnvironmentTextures(EnvironmentSurfaceArtwork.Surface.Earth);
        var mud = EnvironmentTextures(EnvironmentSurfaceArtwork.Surface.Mud);
        var water = EnvironmentTextures(EnvironmentSurfaceArtwork.Surface.Water);
        material.SetShaderParameter("environment_grass", grass.AlbedoRoughness);
        material.SetShaderParameter("environment_grass_render_scale", (float)RenderScale);
        material.SetShaderParameter("environment_earth", earth.AlbedoRoughness);
        material.SetShaderParameter("environment_earth_normal", earth.Normal);
        material.SetShaderParameter("environment_mud", mud.AlbedoRoughness);
        material.SetShaderParameter("environment_mud_normal", mud.Normal);
        material.SetShaderParameter("environment_water", water.AlbedoRoughness);
        material.SetShaderParameter("environment_water_normal", water.Normal);
    }

    private void DisposeEnvironmentMaterials()
    {
        foreach (var material in _environmentMaterials.Values) material.Dispose();
        _environmentMaterials.Clear();
        foreach (var maps in _environmentMaps.Values) maps.Dispose();
        _environmentMaps.Clear();
    }

    private const string EnvironmentGrassNoiseFunctions = """
        vec4 environment_grass_hash(vec2 anchor) {
            vec4 seed = fract(anchor.xyxy * vec4(0.1031, 0.1030, 0.0973, 0.1099));
            seed += dot(seed, seed.wzxy + 33.33);
            return fract((seed.xxyz + seed.yzzw) * seed.zywx);
        }

        vec2 environment_grass_noise_sample(vec2 position, float edge_softness, out vec2 slope) {
            vec2 cell = floor(position);
            vec2 blend = fract(position);
            vec2 edge = blend * (1.0 - blend);
            // Widen fine-detail transitions while preserving value and normal continuity at cell edges.
            vec2 derivative = edge * edge * (30.0 - edge_softness * 16.0 * (7.0 * edge - 1.5));
            blend = blend * blend * blend * (blend * (blend * 6.0 - 15.0) + 10.0)
                - edge_softness * 16.0 * edge * edge * edge * (blend - 0.5);
            vec2 first = environment_grass_hash(cell).xy;
            vec2 second = environment_grass_hash(cell + vec2(1.0, 0.0)).xy;
            vec2 third = environment_grass_hash(cell + vec2(0.0, 1.0)).xy;
            vec2 fourth = environment_grass_hash(cell + vec2(1.0)).xy;
            slope = vec2(mix(second.x - first.x, fourth.x - third.x, blend.y),
                mix(third.x - first.x, fourth.x - second.x, blend.x)) * derivative;
            return mix(mix(first, second, blend.x), mix(third, fourth, blend.x), blend.y);
        }

        vec2 environment_grass_noise(vec2 position) {
            vec2 slope;
            return environment_grass_noise_sample(position, 0.0, slope);
        }

        float environment_grass_edge(vec2 world_xz, float cover) {
            float edge = 4.0 * cover * (1.0 - cover);
            if (edge <= 0.0) return cover;
            float variation = environment_grass_noise(world_xz / 1.4 + vec2(19.8, -47.6)).x - 0.5;
            return clamp(cover + variation * 0.25 * edge, 0.0, 1.0);
        }

        vec3 environment_grass_terrain_tint(float height, float up) {
            float slope = 1.0 - smoothstep(0.72, 0.96, up);
            float upland = smoothstep(0.5, 8.0, height);
            return mix(vec3(1.0), vec3(1.04, 0.99, 0.95), slope * 0.75 + upland * 0.25);
        }
        """;

    private const string EnvironmentGrassShaderFunctions = """
        uniform sampler2D environment_grass : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform float environment_grass_render_scale = 1.0;
        """ + EnvironmentGrassNoiseFunctions + """

        vec3 environment_grass_meadow(vec2 world_xz, vec3 base_color) {
            vec2 warp = environment_grass_noise(world_xz / 17.0 + vec2(23.7, -11.3)) - 0.5;
            vec2 broad = environment_grass_noise(world_xz / 6.0 + warp * 1.6);
            vec2 rotated = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * world_xz;
            vec2 medium = environment_grass_noise(rotated / 0.95 + warp * 0.9 + vec2(-7.1, 19.4));
            vec2 variation = broad * 0.55 + medium * 0.45;
            float hue = (variation.y - 0.5) * 0.04;
            return base_color * mix(0.94, 1.06, variation.x) * vec3(1.0 + hue, 1.0, 1.0 - hue);
        }

        void environment_sample_grass(vec2 world_xz, float footprint,
                out vec4 color_roughness, out vec3 detail_normal) {
            float last_mip = log2(float(textureSize(environment_grass, 0).x));
            color_roughness = textureLod(environment_grass, vec2(0.5), last_mip);
            color_roughness.rgb = environment_grass_meadow(world_xz, color_roughness.rgb);
            vec2 slope = vec2(0.0);
            float clump_weight = 1.0 - smoothstep(0.04, 0.09, footprint);
            if (clump_weight > 0.0) {
                vec2 warp_slope;
                vec2 warp = environment_grass_noise_sample(world_xz / 0.9 + vec2(8.7, -31.4), 1.0, warp_slope);
                mat2 clump_axes = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
                vec2 clump_size = vec2(0.26, 0.38);
                vec2 bend = vec2(0.75, -0.55);
                vec2 position = clump_axes * world_xz / clump_size + bend * (warp.x - 0.5);
                vec2 clump_slope;
                vec2 clump = environment_grass_noise_sample(position + vec2(41.3, -27.1), 1.0, clump_slope);
                color_roughness.rgb *= 1.0 + (clump.x - 0.5) * 0.10 * clump_weight;
                color_roughness.a += (clump.x - 0.5) * 0.05 * clump_weight;
                // Include the bend's Jacobian so lighting follows the warped clumps, not their old grid.
                vec2 world_slope = transpose(clump_axes) * (clump_slope / clump_size)
                    + warp_slope * (dot(clump_slope, bend) / 0.9);
                slope += world_slope * 0.0032 * clump_weight;
            }
            float fine_weight = 1.0 - smoothstep(0.018, 0.038, footprint);
            if (fine_weight > 0.0) {
                vec2 fine_slope;
                vec2 rotated = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * world_xz;
                vec2 fine = environment_grass_noise_sample(rotated / 0.10 + vec2(-13.7, 37.9), 1.0, fine_slope);
                color_roughness.rgb *= 1.0 + (fine.x - 0.5) * 0.05 * fine_weight;
                slope += vec2(0.8 * fine_slope.x + 0.6 * fine_slope.y,
                    -0.6 * fine_slope.x + 0.8 * fine_slope.y) * (0.0009 / 0.10) * fine_weight;
            }
            detail_normal = normalize(vec3(-slope, 1.0));
        }
        """;

    private const string EnvironmentTerrainShaderBody = """
        uniform sampler2D terrain_atlas : filter_nearest, repeat_disable;
        uniform sampler2D terrain_data : filter_nearest, repeat_disable;
        uniform sampler2D terrain_variation : filter_linear, repeat_disable;
        uniform sampler2D flow_image : filter_nearest, repeat_disable;
        uniform sampler2D shore_image : filter_linear, repeat_disable;
        uniform sampler2D environment_earth : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D environment_earth_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D environment_mud : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D environment_mud_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D environment_water : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D environment_water_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D natural_foundation_mask : filter_nearest, repeat_disable;
        uniform vec4 natural_foundation_mask_bounds = vec4(0.0, 0.0, 1.0, 1.0);
        uniform bool natural_foundation_mask_enabled = false;
        uniform float flow_clock = 0.0;
        uniform bool terrain_balanced = false;
        varying vec4 terrain_tint;
        varying vec3 terrain_world;
        """ + EnvironmentGrassShaderFunctions + """
        void vertex() {
            terrain_tint = COLOR;
            terrain_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        void fragment() {
            vec2 ground_dx = dFdx(terrain_world.xz);
            vec2 ground_dy = dFdy(terrain_world.xz);
            float grass_footprint = max(length(ground_dx), length(ground_dy)) * environment_grass_render_scale;
            vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
            if (natural_foundation_mask_enabled) {
                vec2 mask_uv = (terrain_world.xz - natural_foundation_mask_bounds.xy)
                    / natural_foundation_mask_bounds.zw;
                if (all(greaterThanEqual(mask_uv, vec2(0.0))) && all(lessThan(mask_uv, vec2(1.0)))
                    && texture(natural_foundation_mask, mask_uv).r > 0.5) discard;
            }
            vec4 category = texture(terrain_data, UV);
            float kind = round(category.a * 255.0);
            bool water_surface = terrain_tint.a < 0.5;
            vec2 surface_uv = terrain_world.xz / 4.0;
            vec4 earth = texture(environment_earth, surface_uv);
            vec3 earth_normal = texture(environment_earth_normal, surface_uv).rgb * 2.0 - 1.0;
            vec4 surface = earth;
            vec3 detail_normal = earth_normal;
            float grass_grouping = 1.0;
            float ground_wetness = 0.0;
            if (!water_surface && (kind == 1.0 || kind == 2.0)) {
                environment_sample_grass(terrain_world.xz, grass_footprint, surface, detail_normal);
                surface.rgb *= environment_grass_terrain_tint(terrain_world.y, world_normal.y);
                grass_grouping = 0.0;
            } else if (kind != 1.0 && kind != 2.0) {
                surface.rgb *= category.rgb / vec3(0.43, 0.36, 0.25);
            }

            if (water_surface) {
                surface = texture(environment_water, surface_uv);
                detail_normal = texture(environment_water_normal, surface_uv).rgb * 2.0 - 1.0;
                vec4 flow = texture(flow_image, UV);
                vec2 encoded = round(flow.rg * 8.0);
                vec2 direction = floor(encoded / 3.0) - 1.0;
                vec2 incoming = mod(encoded, 3.0) - 1.0;
                if (flow.b > 0.5) {
                    float travel = flow_clock * 0.75 + flow.a;
                    float wave = floor(travel / 8.0);
                    float seed = mod(wave, 251.0);
                    seed = mod((seed + 19.0) * (seed + 73.0), 251.0);
                    seed = mod(seed * (seed + 47.0) + 31.0, 251.0);
                    float phase = mod(travel, 8.0) - (0.25 + seed / 251.0 * 2.5);
                    if (phase >= 0.0 && phase < 1.0) {
                        vec2 center = -incoming * 0.5 * (1.0 - phase) * (1.0 - phase)
                            + direction * 0.5 * phase * phase;
                        vec2 offset = fract(terrain_world.xz) - 0.5 - center;
                        vec2 tangent = mix(incoming, direction, phase);
                        float tangent_length = length(tangent);
                        tangent = tangent_length > 0.001 ? tangent / tangent_length
                            : (length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0));
                        float across = dot(offset, vec2(-tangent.y, tangent.x));
                        float along = dot(offset, tangent);
                        float variation = mod(wave * 47.0 + floor(terrain_world.x) * 13.0
                            + floor(terrain_world.z) * 29.0, 101.0) / 100.0;
                        float width = mix(0.18, 0.29, variation);
                        float extent = mix(0.12, 0.19, mod(wave * 31.0 + 7.0, 97.0) / 96.0);
                        float lens = exp(-2.0 * (across * across / (width * width)
                            + along * along / (extent * extent)));
                        float fade = smoothstep(0.0, 0.18, phase) * (1.0 - smoothstep(0.78, 1.0, phase));
                        surface.rgb = mix(surface.rgb, vec3(0.20, 0.53, 0.56), lens * fade * 0.32);
                        detail_normal.xy += (vec2(-tangent.y, tangent.x) * across / width
                            + tangent * along / extent) * lens * fade * 0.12;
                    }
                }
            } else {
                vec4 shore = texture(shore_image, (UV * 16.0 + 1.0) / 18.0);
                float bank_height = shore.a * (1.0 - smoothstep(0.05, 0.25, terrain_world.y));
                float sand = (1.0 - smoothstep(3.25, 3.5, shore.g)) * smoothstep(0.6, 0.7, shore.b);
                sand = environment_grass_edge(terrain_world.xz, sand);
                sand *= 1.0 - step(0.76, terrain_tint.a);
                if ((shore.r > 0.005 && bank_height > 0.0) || sand > 0.0) {
                    vec2 bank_field = environment_grass_noise(terrain_world.xz / 0.65 + vec2(37.1, -8.4));
                    float fine_weight = 1.0 - smoothstep(0.025, 0.08, grass_footprint);
                    float fine = 0.0;
                    if (fine_weight > 0.0)
                        fine = (environment_grass_noise(terrain_world.xz / 0.14 + vec2(-17.3, 29.6)).x - 0.5)
                            * fine_weight;
                    float bank_start = 0.065 + (bank_field.x - 0.5) * 0.035;
                    float bank = smoothstep(bank_start, bank_start + 0.07, shore.r - fine * 0.008) * bank_height;
                    float soil_cover = max(bank, sand);
                    float wet = smoothstep(0.16, 0.39, shore.r + (bank_field.y - 0.5) * 0.07);
                    vec2 mud_uv = terrain_world.xz / 2.5;
                    vec4 mud = textureGrad(environment_mud, mud_uv, ground_dx / 2.5, ground_dy / 2.5);
                    vec3 mud_normal = textureGrad(environment_mud_normal, mud_uv,
                        ground_dx / 2.5, ground_dy / 2.5).rgb * 2.0 - 1.0;
                    mud_normal = normalize(vec3(mud_normal.xy * mix(0.65, 0.35, wet), mud_normal.z));
                    vec4 bank_surface = vec4(mud.rgb * mix(vec3(1.0), vec3(0.62, 0.65, 0.68), wet),
                        mix(mud.a, 0.63, wet));
                    vec4 sand_surface = vec4(mud.rgb * vec3(1.90, 1.95, 1.90) * mix(1.0, 0.68, wet),
                        mix(0.98, 0.73, wet));
                    surface = mix(surface, bank_surface, bank);
                    surface = mix(surface, sand_surface, sand);
                    detail_normal = mix(detail_normal, mud_normal, soil_cover);
                    grass_grouping *= 1.0 - soil_cover;
                    ground_wetness = wet * soil_cover;
                }
            }

            // World-space grouping stays continuous even at categorical packet edges.
            float grouping = sin(dot(terrain_world.xz, vec2(0.17, 0.11)))
                * sin(dot(terrain_world.xz, vec2(-0.09, 0.19)));
            surface.rgb *= 1.0 + grouping * 0.045 * grass_grouping;
            if (terrain_balanced && !water_surface) surface.rgb *= 0.98;
            ALBEDO = surface.rgb * terrain_tint.rgb;
            ROUGHNESS = surface.a;
            SPECULAR = water_surface ? 0.38 : mix(0.16, 0.28, ground_wetness);
            vec3 axis = abs(world_normal.x) < 0.95 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 0.0, 1.0);
            vec3 across = normalize(axis - world_normal * dot(axis, world_normal));
            vec3 along = cross(across, world_normal);
            detail_normal = normalize(vec3(detail_normal.xy * (water_surface ? 0.4 : 0.65), detail_normal.z));
            NORMAL = normalize((VIEW_MATRIX * vec4(across * detail_normal.x
                + along * detail_normal.y + world_normal * detail_normal.z, 0.0)).xyz);
        }
        """;
}
