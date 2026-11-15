using System.Numerics;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Rendering;

public sealed class HeroChartBackground
{
    private const int Cells = 96, PixelsPerCell = 2;
    private static readonly float Reach = HeroChartProjection.Radius * MathF.Sqrt(2);
    private GameMap? _map;
    private int _terrain = -1, _navigation = -1;
    public CellRect Bounds { get; private set; }
    public int Size => Cells * PixelsPerCell;
    public byte[] Pixels { get; } = new byte[Cells * Cells * PixelsPerCell * PixelsPerCell * 3];
    public int Builds { get; private set; }

    public Vector2 TexturePoint(Vector2 point) => (point - new Vector2(Bounds.X, Bounds.Y)) / Cells;

    public bool Update(GameMap map, Vector2 center)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y))
            throw new ArgumentOutOfRangeException(nameof(center));
        if (ReferenceEquals(map, _map) && _terrain == map.TerrainVersion && _navigation == map.NavigationVersion &&
            center.X - Reach >= Bounds.X && center.Y - Reach >= Bounds.Y &&
            center.X + Reach <= Bounds.X + Cells && center.Y + Reach <= Bounds.Y + Cells)
            return false;

        Bounds = new((int)MathF.Floor(center.X / 8) * 8 - Cells / 2,
            (int)MathF.Floor(center.Y / 8) * 8 - Cells / 2, Cells, Cells);
        Array.Clear(Pixels);
        var buildings = new HashSet<CellRect>();
        for (int y = Math.Max(0, Bounds.Y); y <= Math.Min(map.Height - 1, Bounds.Bottom); y++)
            for (int x = Math.Max(0, Bounds.X); x <= Math.Min(map.Width - 1, Bounds.Right); x++)
            {
                var terrain = map.TerrainAt(x, y);
                var color = !terrain.Buildable ? Rgb.Hex(0x294e6c) :
                    terrain.BuildCostModifier > 1 ? Rgb.Hex(0x414637) : Rgb.Hex(0x263e2c);
                if (map.HasRoad(x, y)) color = Rgb.Hex(0x787468);
                Fill(new(x, y, 1, 1), color, outline: false);
                if (map.BuildingAt(x, y) is not null) buildings.Add(map.BuildingFootprintAt(x, y));
            }
        foreach (var building in buildings)
            Fill(building, Rgb.Hex(0x716757), outline: true);
        _map = map;
        _terrain = map.TerrainVersion;
        _navigation = map.NavigationVersion;
        Builds++;
        return true;
    }

    private void Fill(CellRect area, Rgb color, bool outline)
    {
        int left = (area.X - Bounds.X) * PixelsPerCell, top = (area.Y - Bounds.Y) * PixelsPerCell;
        int right = left + area.Width * PixelsPerCell, bottom = top + area.Height * PixelsPerCell;
        for (int y = Math.Max(0, top); y < Math.Min(Size, bottom); y++)
            for (int x = Math.Max(0, left); x < Math.Min(Size, right); x++)
            {
                var pixel = outline && x != left && x != right - 1 && y != top && y != bottom - 1
                    ? color.Scale(.55) : color;
                int index = (y * Size + x) * 3;
                Pixels[index] = pixel.R;
                Pixels[index + 1] = pixel.G;
                Pixels[index + 2] = pixel.B;
            }
    }
}
