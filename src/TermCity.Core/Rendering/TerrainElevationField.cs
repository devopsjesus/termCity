namespace TermCity.Core.Rendering;

public sealed class TerrainElevationField
{
    private readonly float[] _values;
    private readonly bool[] _land;
    private readonly Dictionary<(int X, int Z), float> _beaches;
    public int Width { get; }
    public int Height { get; }

    internal TerrainElevationField(int width, int height, float[] values, bool[] land,
        Dictionary<(int X, int Z), float> beaches)
    {
        Width = width;
        Height = height;
        _values = values;
        _land = land;
        _beaches = beaches;
    }

    internal float BeachVertexHeight(int x, int z) => _beaches.GetValueOrDefault((x, z));

    public float this[int x, int y]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(x);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
            ArgumentOutOfRangeException.ThrowIfNegative(y);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
            return _values[y * Width + x];
        }
    }

    public bool IsLand(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return _land[y * Width + x];
    }
}
