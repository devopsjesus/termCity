using Godot;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private static IEnumerable<HouseModule> ReferenceWall(Vector3 position, int rotation = 0,
        bool stone = false, bool window = false, bool door = false)
    {
        string stem = stone ? "Wall_UnevenBrick" : "Wall_Plaster";
        string panel = door ? (stone ? "_Door_Round" : "_Door_Flat") :
            window ? (!stone ? "_Window_Wide_Flat2" : "_Window_Wide_Flat") : "_Straight";
        yield return new(stem + panel, position, rotation, stone ? 2 : 1,
            stone ? HouseFacade.Stone : HouseFacade.Timber);
        var basis = ModuleBasis(rotation);
        if (window)
            yield return new("Window_Wide_Flat1", position + basis * new Vector3(0, 0, .012f), rotation);
        if (!door) yield break;
        yield return new(stone ? "DoorFrame_Round_Brick" : "DoorFrame_Flat_WoodDark",
            position + basis * new Vector3(0, 0, .015f), rotation);
        yield return new(stone ? "Door_1_Round" : "Door_1_Flat",
            position + basis * new Vector3(-.5f, 0, -.01f), rotation);
    }

    private static IEnumerable<HouseModule> ReferenceCorners(float halfWidth, float halfDepth, int stories, bool stoneBase = false)
    {
        foreach (int side in new[] { -1, 1 })
            foreach (int end in new[] { -1, 1 })
                for (int floor = 0; floor < stories; floor++)
                {
                    int rotation = end == 1 ? (side == -1 ? 0 : 1) : side == 1 ? 2 : 3;
                    yield return new(stoneBase && floor == 0 ? "Corner_Exterior_Brick" : "Corner_Exterior_Wood",
                        new(side * halfWidth, floor * 3, end * halfDepth), rotation,
                        Height: stoneBase && floor == 0 ? .95f : 1);
                }
    }

    private static IEnumerable<HouseModule> QuaterniusAssembly(int variant)
    {
        if (variant == 0)
        {
            for (int x = -6; x <= 6; x += 2)
            {
                foreach (var part in ReferenceWall(new(x, 0, 3), window: x is -6 or 2 or 6, door: x == -2))
                    yield return part;
                bool end = Math.Abs(x) >= 4;
                foreach (var part in ReferenceWall(new(x, 3, 3),
                    window: x is -6 or 2 or 6)) yield return part;
                foreach (int y in new[] { 0, 3 })
                    foreach (var part in ReferenceWall(new(x, y, -3), 2, window: x is -4 or 4))
                        yield return part;
                foreach (int z in new[] { -2, 0, 2 })
                {
                    yield return new("Floor_WoodDark", new(x, 0, z));
                    if (end) yield return new("Floor_WoodDark", new(x, 3, z));
                }
            }
            foreach (int side in new[] { -1, 1 })
                foreach (int y in new[] { 0, 3 })
                    foreach (int z in new[] { -2, 0, 2 })
                        foreach (var part in ReferenceWall(new(side * 7, y, z), side == 1 ? 1 : 3,
                            window: z == 0)) yield return part;
            yield return new("@PackRoof", Vector3.Zero);
            yield return new("Roof_Front_Brick6", new(7, 6, 0), 1);
            yield return new("Roof_Front_Brick6", new(-7, 6, 0), 3);
            foreach (var part in ReferenceCorners(7, 3, 2)) yield return part;
        }
        else if (variant == 1)
        {
            foreach (int x in new[] { -4, -2, 0, 2, 4 })
            {
                foreach (var part in ReferenceWall(new(x, 0, 3), stone: true, window: x is -4 or 0, door: x == -2))
                    yield return part;
                foreach (var part in ReferenceWall(new(x, 0, -3), 2, stone: true, window: x is -2 or 0))
                    yield return part;
                foreach (int z in new[] { -2, 0, 2 })
                    if (x != 4 || z != 0) yield return new("Floor_WoodDark", new(x, 0, z));
            }
            foreach (int side in new[] { -1, 1 })
                foreach (int z in new[] { -2, 0, 2 })
                    foreach (var part in ReferenceWall(new(side * 5, 0, z), side == 1 ? 1 : 3,
                        stone: true, window: side == -1 && z == 0)) yield return part;
            yield return new("@PackRoof", Vector3.Zero);
            yield return new("Roof_Front_Brick6", new(5, 3, 0), 1);
            yield return new("Roof_Front_Brick6", new(-5, 3, 0), 3);
            yield return new("@MuchelneyFlue", Vector3.Zero);
            yield return new("@MuchelneyFireFloor", Vector3.Zero);
            yield return new("@MuchelneyFlashing", Vector3.Zero);
            foreach (var part in ReferenceCorners(5, 3, 1, stoneBase: true)) yield return part;
        }
        else
        {
            foreach (int x in new[] { -2, 0, 2 })
            {
                foreach (var part in ReferenceWall(new(x, 0, 5), stone: true, window: x >= 0, door: x == -2))
                    yield return part;
                foreach (var part in ReferenceWall(new(x, 3, 6), window: true)) yield return part;
                foreach (int y in new[] { 0, 3 })
                    foreach (var part in ReferenceWall(new(x, y, y == 0 ? -5 : -6), 2, stone: y == 0, window: x != 0))
                        yield return part;
                for (int z = -4; z <= 4; z += 2)
                    if (x != 0 || z != -4) yield return new("Floor_WoodDark", new(x, 0, z));
                for (int z = -5; z <= 5; z += 2)
                    if (x != 0 || z is not (-5 or -3)) yield return new("Floor_WoodDark", new(x, 3, z));
            }
            foreach (int side in new[] { -1, 1 })
            {
                for (int z = -4; z <= 4; z += 2)
                    foreach (var part in ReferenceWall(new(side * 3, 0, z), side == 1 ? 1 : 3,
                        stone: true, window: z is -2 or 2)) yield return part;
                for (int z = -5; z <= 5; z += 2)
                    foreach (var part in ReferenceWall(new(side * 3, 3, z), side == 1 ? 1 : 3,
                        window: z is -1 or 3)) yield return part;
            }
            yield return new("@PackRoof", Vector3.Zero);
            yield return new("Roof_Front_Brick6", new(0, 6, 6));
            yield return new("Roof_Front_Brick6", new(0, 6, -6), 2);
            yield return new("Roof_Dormer_RoundTile", new(1.6f, 6.65f, 1));
            yield return new("@MerchantShop", Vector3.Zero);
            yield return new("Roof_Wooden_2x1", new(2, 2, 5.1f));
            foreach (var part in ReferenceCorners(3, 5, 1, stoneBase: true)) yield return part;
            foreach (var part in ReferenceCorners(3, 6, 1)) yield return part with { Position = part.Position + Vector3.Up * 3 };
            yield return new("@MerchantJoists", Vector3.Zero);
            yield return new("@MerchantFlue", Vector3.Zero);
            yield return new("@MerchantFireFloor", Vector3.Zero);
            yield return new("@MerchantFlashing", Vector3.Zero);
        }
    }

    private static Color ReferenceHouseTint(int variant, StringName material) => material.ToString() switch
    {
        "MI_WoodTrim" or "MI_WoodTrim_Wear" => variant == 0 ? new(.58f, .56f, .49f) : new(.52f, .48f, .41f),
        "MI_Plaster" => new(.95f, .96f, .91f),
        "MI_WindowGlass" => new(.28f, .31f, .28f),
        "MI_RoundTiles" => variant == 0 ? new(.34f, .43f, .50f) :
            variant == 1 ? new(.42f, .50f, .55f) : new(.30f, .38f, .44f),
        _ => Colors.White
    };

    private readonly List<ArrayMesh> _referenceSourceMeshes = [];

    private ArrayMesh ReferenceHousePart(string name, int variant)
    {
        string sourceName = name switch
        {
            "@MuchelneyFlue" or "@MerchantFlue" => "MI_UnevenBrick",
            "@MuchelneyFlashing" or "@MerchantFlashing" => "MI_RockTrim",
            _ => "MI_WoodTrim"
        };
        var sourceMaterial = _quaterniusSourceMaterials.GetValueOrDefault(sourceName) ??
            throw new InvalidOperationException($"Architectural detail {name} needs its house's loaded pack material {sourceName}.");
        using var material = sourceMaterial.Duplicate() as StandardMaterial3D ??
            throw new InvalidOperationException("Could not retain reference-house material.");
        material.ResourceName = "ReferenceInfill" + name;
        material.AlbedoColor *= ReferenceHouseTint(variant, sourceMaterial.ResourceName);
        if (name.EndsWith("Flashing", StringComparison.Ordinal)) material.AlbedoColor *= new Color(.22f, .22f, .22f);
        material.Uv1Triplanar = true;
        material.Uv1WorldTriplanar = true;
        material.Uv1Scale = Vector3.One * .35f;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            var normal = (c - a).Cross(b - a).Normalized();
            foreach (var point in new[] { a, b, c })
            {
                tool.SetNormal(normal);
                tool.SetUV(new(point.X * .3f, point.Z * .3f + point.Y * .3f));
                tool.AddVertex(point);
            }
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Triangle(a, b, c); Triangle(a, c, d);
        }
        void OutwardQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            if ((c - a).Cross(b - a).Dot(outward) < 0) Quad(d, c, b, a);
            else Quad(a, b, c, d);
        }
        void Box(Vector3 center, Vector3 size, int rotation = 0)
        {
            using var cube = new BoxMesh { Size = size };
            // Keep boxes and the manually emitted roof skin in the same unindexed format.
            var faces = cube.GetFaces();
            for (int i = 0; i < faces.Length; i += 3)
                Triangle(ModuleBasis(rotation) * faces[i] + center, ModuleBasis(rotation) * faces[i + 1] + center,
                    ModuleBasis(rotation) * faces[i + 2] + center);
        }
        void Beam(Vector3 a, Vector3 b, float width)
        {
            using var cube = new BoxMesh { Size = new(width, width, a.DistanceTo(b)) };
            var transform = new Transform3D(Basis.LookingAt((b - a).Normalized(), Vector3.Up), (a + b) / 2);
            var faces = cube.GetFaces();
            for (int i = 0; i < faces.Length; i += 3)
                Triangle(transform * faces[i], transform * faces[i + 1], transform * faces[i + 2]);
        }
        if (name == "@MerchantShop")
        {
            Box(new(2, .95f, 5.23f), new(1.7f, .18f, .5f));
        }
        else if (name == "@MerchantJoists")
        {
            foreach (int side in new[] { -1, 1 })
            {
                Box(new(0, 2.9f, side * 5.95f), new(6.1f, .25f, .25f));
                Box(new(side * 2.95f, 2.9f, 0), new(.25f, .25f, 12));
            }
            foreach (int x in new[] { -2, 2 })
                Box(new(x, 2.9f, 0), new(.22f, .2f, 12));
            Box(new(0, 2.9f, -5.4f), new(.22f, .2f, 1.2f));
            Box(new(0, 2.9f, 1.4f), new(.22f, .2f, 9.2f));
            foreach (float z in new[] { -4.9f, -3.1f })
                Box(new(0, 2.9f, z), new(4.2f, .2f, .22f));
            foreach (int side in new[] { -1, 1 })
                foreach (int x in new[] { -2, 2 })
                    Beam(new(x, 2, side * 4.9f), new(x, 2.9f, side * 5.9f), .18f);
        }
        else if (name is "@MuchelneyFlue" or "@MerchantFlue")
        {
            var flue = HouseFlue(name == "@MuchelneyFlue" ? 1 : 2);
            var basis = ModuleBasis(flue.Rotation);
            void Masonry(Vector3 center, Vector3 size) => Box(flue.Base + basis * center, size, flue.Rotation);
            Masonry(new(0, 0, 0), new(1.7f, .4f, 1.7f));
            foreach (int side in new[] { -1, 1 })
                Masonry(new(side * .48f, 1.05f, 0), new(.34f, 1.7f, 1.3f));
            Masonry(new(0, 1.05f, -.48f), new(.65f, 1.7f, .34f));
            Masonry(new(0, 1.97f, .48f), new(1.3f, .25f, .34f));
            float height = flue.Top - 1.9f;
            foreach (int side in new[] { -1, 1 })
            {
                Masonry(new(side * .48f, 1.9f + height / 2, 0), new(.34f, height, 1.3f));
                Masonry(new(0, 1.9f + height / 2, side * .48f), new(.65f, height, .34f));
            }
        }
        else if (name.EndsWith("FireFloor", StringComparison.Ordinal))
        {
            int floorVariant = name == "@MuchelneyFireFloor" ? 1 : 2;
            var center = HouseFlue(floorVariant).Base;
            foreach (int floor in floorVariant == 2 ? new[] { 0, 3 } : new[] { 0 })
            {
                float halfDepth = floorVariant == 2 && floor == 3 ? 2 : 1;
                foreach (int side in new[] { -1, 1 })
                {
                    Box(center + new Vector3(side * .9f, floor + .04f, 0), new(.2f, .08f, halfDepth * 2));
                    Box(center + new Vector3(0, floor + .04f, side * (halfDepth + .8f) / 2),
                        new(1.6f, .08f, halfDepth - .8f));
                }
            }
        }
        else if (name.EndsWith("Flashing", StringComparison.Ordinal))
        {
            int roofVariant = name == "@MuchelneyFlashing" ? 1 : 2;
            var center = HouseFlue(roofVariant).Base;
            Vector3 At(float x, float z)
            {
                var p = center + new Vector3(x, 0, z);
                return p with { Y = PackRoofHeight(roofVariant, p) + .045f };
            }
            var xs = new List<float> { -.87f, -.62f, -.4f, -.2f, 0, .2f, .4f, .62f, .87f };
            var zs = new List<float>(xs);
            var xx = xs.Distinct().Order().ToArray(); var zz = zs.Distinct().Order().ToArray();
            for (int x = 0; x < xx.Length - 1; x++)
                for (int z = 0; z < zz.Length - 1; z++)
                {
                    if (Math.Abs((xx[x] + xx[x + 1]) / 2) < .62f &&
                        Math.Abs((zz[z] + zz[z + 1]) / 2) < .62f) continue;
                    OutwardQuad(At(xx[x], zz[z]), At(xx[x + 1], zz[z]),
                        At(xx[x + 1], zz[z + 1]), At(xx[x], zz[z + 1]), Vector3.Up);
                }
        }
        else throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown reference-house geometry.");
        tool.SetMaterial(material);
        var mesh = tool.Commit() ?? throw new InvalidOperationException($"Reference geometry {name} is empty.");
        _referenceSourceMeshes.Add(mesh);
        return mesh;
    }
}
