using Godot;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private const string HeroSkyColor = "#7f909b";
    private Godot.Environment? _heroSkyEnvironment;
    private Sky? _heroSky;
    private ShaderMaterial? _heroSkyMaterial;
    private Shader? _heroSkyShader;
    private readonly MeshInstance3D _heroClouds = new()
    {
        Name = "HeroClouds", Visible = false,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };
    private ArrayMesh? _heroCloudMesh;
    private Shader? _heroCloudShader;
    private ShaderMaterial? _heroCloudMaterial;
    private Vector3? _heroCloudCamera;
    private float _heroCloudDrawDistance;
    private Vector2I _heroCloudViewport;
    private float _heroCloudRadius;

    private void InitializeHeroSky(Godot.Environment source)
    {
        _heroSkyShader = new Shader
        {
            Code = """
                shader_type sky;
                uniform vec4 sky_color : source_color;
                uniform vec4 horizon_color : source_color;
                void sky() {
                    float horizon = 1.0 - smoothstep(0.0, 0.15, EYEDIR.y);
                    COLOR = mix(sky_color.rgb, horizon_color.rgb, horizon);
                }
                """,
        };
        _heroSkyMaterial = new ShaderMaterial { Shader = _heroSkyShader };
        _heroSkyMaterial.SetShaderParameter("sky_color", new Color(HeroSkyColor));
        _heroSkyMaterial.SetShaderParameter("horizon_color", new Color("#a3adb3"));
        _heroSky = new Sky
        {
            SkyMaterial = _heroSkyMaterial,
            RadianceSize = Sky.RadianceSizeEnum.Size32,
            ProcessMode = Sky.ProcessModeEnum.Quality,
        };
        // A camera override keeps the RTS environment and its lighting untouched.
        _heroSkyEnvironment = (Godot.Environment)source.Duplicate();
        _heroSkyEnvironment.BackgroundMode = Godot.Environment.BGMode.Sky;
        _heroSkyEnvironment.Sky = _heroSky;
        InitializeHeroClouds();
    }

    private void InitializeHeroClouds()
    {
        _heroCloudShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_back;
                uniform vec3 camera_position;
                uniform float cloud_scale = 1.0;
                uniform float view_distance = 56.0;
                uniform float wrap_extent = 110.0;
                uniform vec4 sky_color : source_color;
                varying float distance_haze;
                void vertex() {
                    float edge = wrap_extent;
                    vec2 center = mod(UV2 - camera_position.xz * UV.x / cloud_scale + vec2(edge),
                        vec2(edge * 2.0)) - vec2(edge);
                    VERTEX.xz += center - UV2;
                    float distance = length(vec3(center.x, VERTEX.y, center.y)) * cloud_scale;
                    distance_haze = smoothstep(view_distance * 0.65, view_distance * 0.94, distance);
                }
                void fragment() {
                    vec3 cloud_color = mix(COLOR.rgb, sky_color.rgb, 0.25);
                    ALBEDO = mix(cloud_color, sky_color.rgb, distance_haze * 0.8);
                }
                """,
        };
        _heroCloudMaterial = new ShaderMaterial { Shader = _heroCloudShader };
        _heroCloudMaterial.SetShaderParameter("sky_color", new Color(HeroSkyColor));
        using var cube = _cube.GetMeshArrays();
        var points = cube[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = cube[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var indices = cube[(int)Mesh.ArrayType.Index].AsInt32Array();
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (center, width, depth, parallax) in new (Vector3, float, float, float)[]
        {
            (new(-12, 10, -16), 6, 3.4f, .25f),
            (new(17, 11, 7), 5, 3, .25f),
            (new(-9, 12, 16), 7, 4, .25f),
            (new(-28, 16, -14), 8, 4, .12f),
            (new(10, 15, -32), 7, 4, .12f),
            (new(27, 16, 24), 8, 4.5f, .12f),
            (new(-39, 18, 19), 7, 3.8f, .04f),
            (new(-4, 19, 44), 8, 4, .04f),
            (new(40, 18, -20), 6, 3.5f, .04f),
        })
        {
            Part(center, new(width, .65f, depth), center, parallax);
            Part(center + new Vector3(-width * .35f, .15f, -depth * .1f),
                new(width * .7f, .9f, depth * .7f), center, parallax);
            Part(center + new Vector3(width * .12f, .3f, -depth * .35f),
                new(width * .55f, 1.1f, depth * .7f), center, parallax);
            Part(center + new Vector3(width * .4f, -.08f, depth * .15f),
                new(width * .45f, .45f, depth * .65f), center, parallax);
        }
        _heroCloudMesh = surface.Commit();
        _heroClouds.Mesh = _heroCloudMesh;
        _heroClouds.MaterialOverride = _heroCloudMaterial;
        _viewport.AddChild(_heroClouds);

        void Part(Vector3 center, Vector3 size, Vector3 cluster, float parallax)
        {
            foreach (int index in indices)
            {
                var normal = normals[index];
                var color = normal.Y > .5f ? new Color("#e5e3d6") :
                    normal.Y < -.5f ? new Color("#afc1cb") :
                    normal.Z < -.5f ? new Color("#dfe0d5") :
                    normal.X > .5f ? new Color("#d2d7d2") : new Color("#c5ced0");
                var point = center + points[index] * size;
                _heroCloudRadius = Math.Max(_heroCloudRadius, point.Length());
                surface.SetNormal(normal);
                surface.SetColor(color);
                surface.SetUV(new(parallax, 0));
                surface.SetUV2(new(cluster.X, cluster.Z));
                surface.AddVertex(point);
            }
        }
    }

    private void UpdateHeroClouds()
    {
        float scale = Math.Min(1, HeroDrawDistance * .95f / _heroCloudRadius);
        _heroClouds.Position = _camera.Position;
        if (_heroCloudDrawDistance != HeroDrawDistance || _heroCloudViewport != _viewport.Size)
        {
            _heroCloudDrawDistance = HeroDrawDistance;
            _heroCloudViewport = _viewport.Size;
            _heroClouds.Scale = Vector3.One * scale;
            _heroCloudMaterial!.SetShaderParameter("cloud_scale", scale);
            _heroCloudMaterial.SetShaderParameter("view_distance", HeroDrawDistance);
            float halfHeight = Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2));
            float aspect = _viewport.Size.X / (float)_viewport.Size.Y;
            float edge = HeroDrawDistance / scale * MathF.Sqrt(1 + halfHeight * halfHeight * (1 + aspect * aspect)) + 16;
            _heroCloudMaterial.SetShaderParameter("wrap_extent", edge);
            _heroClouds.CustomAabb = new(new(-edge, 0, -edge), new(edge * 2, 24, edge * 2));
        }
        if (_heroCloudCamera != _camera.Position)
        {
            _heroCloudCamera = _camera.Position;
            _heroCloudMaterial!.SetShaderParameter("camera_position", _camera.Position);
        }
    }

    private void DisposeHeroSky()
    {
        _camera.Environment = null;
        _heroClouds.Mesh = null;
        _heroClouds.MaterialOverride = null;
        _heroCloudMesh?.Dispose();
        _heroCloudMaterial?.Dispose();
        _heroCloudShader?.Dispose();
        _heroSkyEnvironment?.Dispose();
        _heroSky?.Dispose();
        _heroSkyMaterial?.Dispose();
        _heroSkyShader?.Dispose();
        _heroSkyEnvironment = null;
        _heroSky = null;
        _heroSkyMaterial = null;
        _heroSkyShader = null;
        _heroCloudMesh = null;
        _heroCloudMaterial = null;
        _heroCloudShader = null;
    }
}
