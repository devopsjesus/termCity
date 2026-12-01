using Godot;
using TermCity.Core.Simulation;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private enum HeroVisual { Tunic, Head, Sleeve, Bracer, Hand, LeftHand, Trousers, BootLeg, Boot, Shield, Sword, Arrow, BowLimb, BowGrip, Ember, Bolt }
    private readonly Dictionary<HeroVisual, ArrayMesh> _heroArtwork = [];
    private StandardMaterial3D? _heroArtworkMaterial, _heroEmberMaterial;
    private const float HeroSwordGrip = HeroCombatGeometry.BladeInnerRadius - .12f;

    private Node3D HeroArtworkPart(Node3D parent, HeroVisual visual, Vector3 position, Vector3 size)
    {
        var mesh = HeroArtworkMesh(visual);
        bool fire = visual is HeroVisual.Ember or HeroVisual.Bolt;
        var material = fire ? _heroEmberMaterial : _heroArtworkMaterial;
        if (material is null)
        {
            material = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1,
                ShadingMode = fire ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
            };
            if (fire) _heroEmberMaterial = material;
            else _heroArtworkMaterial = material;
            _heroMaterials.Add(material);
        }
        var part = new MeshInstance3D
        {
            Name = "HeroArt" + visual, Mesh = mesh, MaterialOverride = material,
            Position = position, Scale = size,
            CastShadow = fire ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
        };
        parent.AddChild(part);
        return part;
    }

    private ArrayMesh HeroArtworkMesh(HeroVisual visual)
    {
        if (_heroArtwork.TryGetValue(visual, out var cached)) return cached;
        const int green = 0x526c46, greenDark = 0x374b32, greenLight = 0x6a8157;
        const int leather = 0x795638, leatherDark = 0x49392a, leatherLight = 0x956f49;
        const int steel = 0xa9b1ae, steelDark = 0x687672, steelEdge = 0xd0d5c9;
        const int skin = 0xc49b78, skinDark = 0xab7e5d;
        using var arrays = _cube.GetMeshArrays();
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        switch (visual)
        {
            case HeroVisual.Tunic:
                Box(new(0, .04f, 0), new(.96f, .9f, .92f), green);
                Box(new(0, -.45f, 0), new(1, .30f, .95f), greenDark);
                Box(new(0, -.40f, -.49f), new(.84f, .20f, .05f), green);
                Box(new(0, -.22f, 0), new(1.02f, .13f, 1.02f), leatherDark);
                Box(new(.04f, -.22f, -.54f), new(.16f, .12f, .07f), steelDark);
                Box(new(.04f, -.22f, -.59f), new(.09f, .06f, .04f), leather);
                Box(new(-.20f, .12f, -.49f), new(.13f, .68f, .06f), leather);
                Box(new(.27f, -.32f, -.52f), new(.25f, .26f, .20f), leather);
                Box(new(.27f, -.20f, -.55f), new(.28f, .07f, .23f), leatherDark);
                Box(new(0, .41f, -.37f), new(.34f, .15f, .25f), greenDark);
                Box(new(.24f, .13f, -.48f), new(.22f, .30f, .035f), greenLight);
                break;
            case HeroVisual.Head:
                Box(new(0, -.01f, -.08f), new(.86f, .89f, .80f), skin);
                Box(new(0, -.31f, -.12f), new(.72f, .20f, .70f), skinDark);
                Box(new(0, .45f, .02f), new(1.10f, .20f, 1.05f), greenDark);
                Box(new(0, .35f, .34f), new(1.02f, .38f, .43f), green);
                foreach (int side in new[] { -1, 1 })
                {
                    Box(new(side * .46f, .04f, .04f), new(.18f, .80f, .95f), green);
                    Box(new(side * .22f, .14f, -.49f), new(.14f, .09f, .04f), leatherDark);
                    Box(new(side * .22f, .23f, -.49f), new(.21f, .05f, .05f), leather);
                }
                Box(new(0, -.02f, -.53f), new(.16f, .20f, .16f), skinDark);
                Box(new(0, -.23f, -.49f), new(.23f, .045f, .035f), leather);
                break;
            case HeroVisual.Sleeve:
                Box(Vector3.Zero, new(.96f, 1, .94f), green);
                Box(new(0, .39f, 0), new(1.06f, .18f, 1.02f), greenDark);
                Box(new(0, -.42f, 0), new(1.03f, .14f, 1.02f), leatherDark);
                Box(new(-.18f, .05f, -.49f), new(.30f, .32f, .045f), greenLight);
                break;
            case HeroVisual.Bracer:
                Box(Vector3.Zero, new(.87f, 1, .88f), leather);
                foreach (float y in new[] { -.38f, .26f })
                    Box(new(0, y, 0), new(1.02f, .16f, 1.02f), leatherDark);
                Box(new(0, -.04f, -.47f), new(.52f, .44f, .08f), leatherLight);
                Box(new(.28f, .25f, -.54f), new(.23f, .12f, .06f), steelDark);
                break;
            case HeroVisual.Hand:
            case HeroVisual.LeftHand:
                Box(Vector3.Zero, new(.86f, .76f, .90f), leather);
                Box(new(0, -.39f, .05f), new(1, .23f, 1), leatherDark);
                Box(new(visual == HeroVisual.LeftHand ? .42f : -.42f, -.04f, -.14f), new(.24f, .42f, .46f), leatherLight);
                for (int finger = 0; finger < 3; finger++)
                    Box(new((finger - 1) * .27f, .24f, -.34f), new(.24f, .22f, .34f), skin);
                Box(new(0, -.01f, .45f), new(.60f, .27f, .06f), leatherLight);
                break;
            case HeroVisual.Trousers:
                Box(Vector3.Zero, new(.91f, 1, .95f), leatherDark);
                Box(new(0, -.18f, -.48f), new(.74f, .40f, .08f), leather);
                Box(new(-.35f, .07f, -.46f), new(.13f, .70f, .05f), leatherLight);
                break;
            case HeroVisual.BootLeg:
                Box(Vector3.Zero, new(.92f, 1, .95f), leather);
                Box(new(0, .37f, 0), new(1.05f, .20f, 1.04f), leatherDark);
                Box(new(0, -.33f, 0), new(1, .15f, 1), leatherDark);
                Box(new(0, .02f, -.50f), new(.55f, .53f, .08f), leatherLight);
                break;
            case HeroVisual.Boot:
                Box(new(0, .05f, -.06f), new(.94f, .80f, 1.10f), leather);
                Box(new(0, -.40f, -.06f), new(1, .18f, 1.14f), leatherDark);
                Box(new(0, .35f, .17f), new(.83f, .30f, .54f), leatherDark);
                break;
            case HeroVisual.Shield:
                Vector2[] outline = [new(-.49f, .49f), new(.49f, .49f), new(.47f, -.12f), new(0, -.56f), new(-.47f, -.12f)];
                Prism(outline, -.5f, .5f, steelDark);
                Prism(outline.Select(point => point * .88f).ToArray(), -.56f, -.43f, green);
                Prism(outline.Select(point => point * .87f).ToArray(), .43f, .56f, leather);
                Box(new(0, .04f, -.59f), new(.12f, .68f, .06f), greenLight);
                foreach (float x in new[] { -.25f, .25f })
                    Box(new(x, .05f, .60f), new(.11f, .58f, .10f), leatherDark);
                Box(new(0, -.03f, .91f), new(.18f, .30f, .20f), leatherDark);
                foreach (float y in new[] { -.22f, .22f })
                    Box(new(0, y, .73f), new(.18f, .15f, .40f), leatherDark);
                foreach (float x in new[] { -.34f, .34f })
                    Box(new(x, .36f, -.54f), new(.06f, .06f, .08f), steelEdge);
                break;
            case HeroVisual.Sword:
                float inner = HeroCombatGeometry.BladeInnerRadius, tip = HeroState.SwordReach;
                Box(new(0, 0, -(inner + tip) / 2 + .05f), new(.052f, .037f, tip - inner - .1f), steel);
                Box(new(0, -.020f, -(inner + tip) / 2 + .05f), new(.018f, .006f, tip - inner - .12f), steelDark);
                Prism([new(-.026f, -tip + .10f), new(.026f, -tip + .10f), new(0, -tip)], -.0185f, .0185f,
                    steelEdge, new Basis(Vector3.Right, Mathf.Pi / 2));
                Box(new(0, 0, -inner), new(.24f, .045f, .06f), steelDark);
                Box(new(0, 0, -HeroSwordGrip), new(.045f, .05f, .18f), leatherDark);
                foreach (float z in new[] { -.29f, -.25f, -.21f, -.17f })
                    Box(new(0, 0, z), new(.052f, .055f, .014f), leather);
                Box(new(0, 0, -.125f), new(.072f, .065f, .05f), steelDark);
                break;
            case HeroVisual.Arrow:
                Box(new(0, 0, .29f), new(.020f, .020f, .56f), leatherLight);
                Prism([new(-.028f, .035f), new(.028f, .035f), new(0, -.065f)], -.014f, .014f, steel,
                    new Basis(Vector3.Right, Mathf.Pi / 2));
                Box(new(0, 0, .50f), new(.095f, .015f, .12f), 0xc4bc9b);
                Box(new(0, 0, .50f), new(.015f, .095f, .12f), greenDark);
                break;
            case HeroVisual.BowLimb:
                Box(Vector3.Zero, new(.92f, 1, .92f), leatherLight);
                Box(new(0, 0, .46f), new(.68f, .94f, .10f), 0xb28b58);
                Box(new(0, .42f, 0), new(1, .12f, 1), leatherDark);
                break;
            case HeroVisual.BowGrip:
                Box(Vector3.Zero, new(.90f, 1, .90f), leatherDark);
                foreach (float y in new[] { -.36f, -.12f, .12f, .36f })
                    Box(new(0, y, 0), new(1, .14f, 1), leather);
                break;
            case HeroVisual.Ember:
            case HeroVisual.Bolt:
                Box(Vector3.Zero, new(.14f, .14f, .18f), 0xc3441c);
                Box(new(-.035f, .055f, -.025f), new(.09f, .15f, .13f), 0xf17a27);
                Box(new(.025f, .015f, -.065f), new(.065f, .08f, .10f), 0xffd77a);
                Box(new(-.025f, .14f, .005f), new(.045f, .075f, .07f), 0xeea039);
                if (visual == HeroVisual.Bolt)
                {
                    Box(new(.01f, 0, .16f), new(.10f, .10f, .16f), 0xe56b20);
                    Box(new(-.015f, -.01f, .29f), new(.075f, .065f, .15f), 0xb6491c);
                    Box(new(.02f, .015f, .41f), new(.04f, .045f, .12f), 0x84381e);
                }
                break;
        }
        var result = surface.Commit();
        _heroArtwork.Add(visual, result);
        return result;

        void Box(Vector3 center, Vector3 size, int color)
        {
            foreach (int index in indices)
            {
                surface.SetNormal(normals[index]);
                surface.SetColor(HeroArtColor(color));
                surface.AddVertex(center + vertices[index] * size);
            }
        }
        void Triangle(Vector3 a, Vector3 b, Vector3 c, int color)
        {
            var normal = (b - a).Cross(c - a).Normalized();
            surface.SetNormal(normal);
            surface.SetColor(HeroArtColor(color));
            // Godot front faces wind clockwise; retain the outward lighting normal.
            surface.AddVertex(a); surface.AddVertex(c); surface.AddVertex(b);
        }
        void Prism(Vector2[] outline, float front, float back, int color, Basis? orientation = null)
        {
            var basis = orientation ?? Basis.Identity;
            Vector3 At(int index, float z) => basis * new Vector3(outline[index].X, outline[index].Y, z);
            for (int i = 1; i < outline.Length - 1; i++)
            {
                Triangle(At(0, front), At(i, front), At(i + 1, front), color);
                Triangle(At(0, back), At(i + 1, back), At(i, back), color);
            }
            for (int i = 0; i < outline.Length; i++)
            {
                int next = (i + 1) % outline.Length;
                Triangle(At(i, front), At(i, back), At(next, front), color);
                Triangle(At(next, front), At(i, back), At(next, back), color);
            }
        }
    }

    private static Color HeroArtColor(int color) =>
        new(((color >> 16) & 255) / 255f, ((color >> 8) & 255) / 255f, (color & 255) / 255f);

    private void DisposeHeroArtwork()
    {
        DisposeQuaterniusBowArtwork();
        foreach (var mesh in _heroArtwork.Values) mesh.Dispose();
        _heroArtwork.Clear();
    }
}
