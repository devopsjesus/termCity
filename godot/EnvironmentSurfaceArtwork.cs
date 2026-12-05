using Godot;
using TermCity.Core.Util;

namespace TermCity.GodotApp;

/// <summary>Original TermCity surface artwork, not imported Quaternius textures.</summary>
internal static class EnvironmentSurfaceArtwork
{
    internal enum Surface { Grass, Earth, Water, Bark, Foliage, Mud }
    internal const int Size = 512;
    internal sealed record Maps(byte[] AlbedoRoughness, byte[] Normal);

    internal static Maps Create(Surface surface)
    {
        if (!Enum.IsDefined(surface)) throw new ArgumentOutOfRangeException(nameof(surface));
        var heights = new float[Size * Size];
        var pigment = new float[heights.Length];
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, System.Environment.ProcessorCount) };
        Parallel.For(0, Size, parallel, y =>
        {
            for (int x = 0; x < Size; x++)
            {
                int at = y * Size + x;
                float u = (float)x / Size, v = (float)y / Size;
                float broad = Field(u, v, 4, 4, 17);
                float body = Field(u, v, 11, 11, 39);
                float grain = surface == Surface.Mud ? Field(u, v, 47, 47, 97) : 0;
                pigment[at] = surface == Surface.Mud ? broad * .4f + body * .25f + grain * .35f :
                    broad * .7f + body * .3f;
                heights[at] = surface switch
                {
                    Surface.Grass => .12f + broad * .12f + body * .07f,
                    Surface.Earth => Clods(u, v, 12, 12, 73) * .6f + broad * .17f,
                    Surface.Mud => .12f + broad * .20f + body * .15f + grain * .18f,
                    Surface.Bark => Clods(u, v, 13, 3, 113) * .65f + Field(u, v, 22, 4, 51) * .13f,
                    Surface.Foliage => .1f + broad * .18f,
                    Surface.Water => .5f + MathF.Sin(MathF.Tau * (u * 3 + v * 2)) * .12f
                        + MathF.Cos(MathF.Tau * (u * 2 - v * 3)) * .08f
                        + MathF.Sin(MathF.Tau * (u * 5 + v)) * .04f,
                    _ => throw new ArgumentOutOfRangeException(nameof(surface)),
                };
            }
        });

        if (surface == Surface.Grass) LayerGrass(heights, pigment);
        else if (surface == Surface.Foliage) LayerLeaves(heights, pigment, false);

        var albedo = new byte[Size * Size * 4];
        var normals = new byte[albedo.Length];
        var (low, high) = surface switch
        {
            Surface.Grass => (new Vector3(.25f, .34f, .14f), new Vector3(.43f, .49f, .24f)),
            Surface.Earth => (new Vector3(.34f, .27f, .18f), new Vector3(.53f, .44f, .31f)),
            Surface.Mud => (new Vector3(.25f, .215f, .17f), new Vector3(.40f, .35f, .28f)),
            Surface.Water => (new Vector3(.12f, .28f, .32f), new Vector3(.19f, .39f, .42f)),
            Surface.Bark => (new Vector3(.24f, .18f, .12f), new Vector3(.43f, .33f, .22f)),
            Surface.Foliage => (new Vector3(.17f, .27f, .10f), new Vector3(.34f, .44f, .17f)),
            _ => throw new ArgumentOutOfRangeException(nameof(surface)),
        };
        Parallel.For(0, Size, parallel, y =>
        {
            for (int x = 0; x < Size; x++)
            {
                int at = y * Size + x, pixel = at * 4;
                float height = heights[at];
                float tint = Math.Clamp(pigment[at] * .7f + height * .3f, 0, 1);
                var color = low.Lerp(high, tint);
                float roughness = surface switch
                {
                    Surface.Water => .35f + height * .12f,
                    Surface.Grass or Surface.Foliage => .83f + (1 - height) * .12f,
                    _ => .87f + (1 - height) * .11f,
                };
                Write(albedo, pixel, color, roughness);
                float Sample(int sx, int sy) => heights[Wrap(sy, Size) * Size + Wrap(sx, Size)];
                float relief = surface == Surface.Water ? 8 : surface == Surface.Mud ? 16 : 5;
                var normal = new Vector3((Sample(x - 1, y) - Sample(x + 1, y)) * relief,
                    (Sample(x, y - 1) - Sample(x, y + 1)) * relief, 1).Normalized();
                Write(normals, pixel, normal * .5f + Vector3.One * .5f, 1);
            }
        });
        return new(albedo, normals);
    }

    private static void LayerGrass(float[] heights, float[] pigment)
    {
        // Aperiodic tuft centers avoid both a planting grid and identical radial fans.
        for (int tuft = 0; tuft < 220; tuft++)
        {
            float u = (.5f + (tuft + 1) * .754877666f) % 1;
            float v = (.5f + (tuft + 1) * .569840296f) % 1;
            float density = Field(u, v, 3, 5, 291);
            if (density < .27f) continue;
            float heading = Field(u, v, 3, 3, 321) * MathF.Tau + (Hash(tuft, 1, 341) - .5f) * .9f;
            float scale = .55f + density * .6f + Hash(tuft, 2, 361) * .2f;
            int blades = 2 + (int)(density * 6);
            for (int blade = 0; blade < blades; blade++)
            {
                float angle = heading + (Hash(tuft, blade, 381) - .5f) * 2.4f;
                float length = (10 + Hash(tuft, blade, 401) * 13) * scale;
                float width = (2.8f + Hash(tuft, blade, 421) * 2.4f) * scale;
                float along = (Hash(tuft, blade, 441) - .5f) * length * .8f;
                float across = (Hash(tuft, blade, 461) - .5f) * width * 3;
                float cx = u * Size + MathF.Cos(heading) * along - MathF.Sin(heading) * across;
                float cy = v * Size + MathF.Sin(heading) * along + MathF.Cos(heading) * across;
                float tint = .36f + density * .10f + (Hash(tuft, blade, 481) - .5f) * .08f;
                StampLeaf(heights, pigment, cx, cy, angle, length, width, tint);
            }
        }
    }

    private static void LayerLeaves(float[] heights, float[] pigment, bool grass)
    {
        int groups = grass ? 9 : 6;
        for (int row = 0; row < groups; row++)
            for (int column = 0; column < groups; column++)
            {
                float centerX = (column + .2f + Hash(column, row, 31) * .6f) * Size / groups;
                float centerY = (row + .2f + Hash(column, row, 71) * .6f) * Size / groups;
                float heading = Hash(column, row, 91) * MathF.Tau;
                int count = grass ? 7 : 9;
                for (int leaf = 0; leaf < count; leaf++)
                {
                    float angle = heading + (grass ? (leaf - 3) * .30f : leaf * MathF.Tau / count);
                    float length = grass ? 23 + Hash(column + leaf, row, 151) * 15 : 29 + Hash(column + leaf, row, 151) * 18;
                    float width = grass ? 5 + Hash(column, row + leaf, 171) * 3 : 11 + Hash(column, row + leaf, 171) * 6;
                    float offset = grass ? length * .35f : length * .65f;
                    float cx = centerX + MathF.Cos(angle) * offset;
                    float cy = centerY + MathF.Sin(angle) * offset;
                    float tint = .34f + Hash(column + leaf, row, 211) * .38f;
                    StampLeaf(heights, pigment, cx, cy, angle, length, width, tint);
                }
            }
    }

    private static void StampLeaf(float[] heights, float[] pigment, float cx, float cy,
        float angle, float length, float width, float tint)
    {
        int radius = (int)MathF.Ceiling(length + width);
        float cosine = MathF.Cos(angle), sine = MathF.Sin(angle);
        for (int y = (int)cy - radius; y <= (int)cy + radius; y++)
            for (int x = (int)cx - radius; x <= (int)cx + radius; x++)
            {
                float dx = x - cx, dy = y - cy;
                float along = (dx * cosine + dy * sine) / length;
                if (MathF.Abs(along) >= 1) continue;
                float across = (-dx * sine + dy * cosine) / width;
                across -= along * along * .28f;
                float edge = 1 - MathF.Abs(across) / MathF.Max(.02f, 1 - along * along);
                if (edge <= 0) continue;
                float cover = Smooth(Math.Clamp(edge * 3, 0, 1)) * Smooth(Math.Clamp((1 - MathF.Abs(along)) * 6, 0, 1));
                float crown = .26f + .27f * (1 - MathF.Abs(across)) * (1 - along * along);
                int at = Wrap(y, Size) * Size + Wrap(x, Size);
                heights[at] = Mathf.Lerp(heights[at], crown, cover * .85f);
                pigment[at] = Mathf.Lerp(pigment[at], tint + edge * .12f, cover * .8f);
            }
    }

    private static float Clods(float u, float v, int columns, int rows, int salt)
    {
        float x = u * columns, y = v * rows;
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float nearest = float.MaxValue, next = float.MaxValue;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int sx = ix + dx, sy = iy + dy;
                int wx = Wrap(sx, columns), wy = Wrap(sy, rows);
                float px = sx + .22f + Hash(wx, wy, salt) * .56f;
                float py = sy + .22f + Hash(wx, wy, salt + 19) * .56f;
                float distance = (x - px) * (x - px) + (y - py) * (y - py);
                if (distance < nearest) { next = nearest; nearest = distance; }
                else if (distance < next) next = distance;
            }
        float shoulder = Smooth(Math.Clamp((next - nearest) * 3.5f, 0, 1));
        return shoulder * (.78f + .22f * MathF.Exp(-nearest * 2));
    }

    private static float Field(float u, float v, int columns, int rows, int salt)
    {
        float x = u * columns, y = v * rows;
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float tx = Smooth(x - ix), ty = Smooth(y - iy);
        float At(int dx, int dy) => Hash(Wrap(ix + dx, columns), Wrap(iy + dy, rows), salt);
        return Mathf.Lerp(Mathf.Lerp(At(0, 0), At(1, 0), tx), Mathf.Lerp(At(0, 1), At(1, 1), tx), ty);
    }

    private static float Hash(int x, int y, int salt) => CellHash.Pick(x + salt * 31, y + salt * 17, 4096) / 4095f;
    private static int Wrap(int value, int period) => (value % period + period) % period;
    private static float Smooth(float value) => value * value * (3 - 2 * value);

    private static void Write(byte[] pixels, int at, Vector3 rgb, float alpha)
    {
        pixels[at] = Byte(rgb.X);
        pixels[at + 1] = Byte(rgb.Y);
        pixels[at + 2] = Byte(rgb.Z);
        pixels[at + 3] = Byte(alpha);
    }

    private static byte Byte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255), 0, 255);
}
