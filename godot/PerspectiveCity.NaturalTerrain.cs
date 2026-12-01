using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private GameMap? _naturalQueryMap;
    private int _naturalQueryNavigation = -1;
    private int _naturalQueryTerrain = -1;
    private int _naturalQueryTerrainStyle = -1;
    private int _naturalQueryDepthStyle = -1;
    private bool _naturalQueryRoads;
    private RoadSurfaceMeshes? _naturalQuerySurfaces;

    private Vector3[] NaturalGroundFaces(GameMap map, int x, int z, bool land)
    {
        if (_roadSurfaces is { } surfaces) return surfaces.GroundFaces(map, x, z, land);
        if (_naturalQuerySurfaces is null || !ReferenceEquals(_naturalQueryMap, map) ||
            _naturalQueryNavigation != map.NavigationVersion || _naturalQueryTerrain != map.TerrainVersion ||
            _naturalQueryRoads != RoadRenderingEnabled || _naturalQueryTerrainStyle != (int)TerrainTreatment ||
            _naturalQueryDepthStyle != (int)DepthTreatment)
        {
            var roads = new RoadMeshLayout(map, RoadRenderingEnabled
                ? RoadCurves.Extract(map, (_, _) => false) : []);
            _naturalQuerySurfaces = new(roads, DepthStudyArtwork.UsesLighting(DepthTreatment),
                TerrainStudyFixture.LitInfrastructure(TerrainTreatment), TerrainStudyFixture.EdgeRelief(TerrainTreatment));
            _naturalQueryMap = map;
            _naturalQueryNavigation = map.NavigationVersion;
            _naturalQueryTerrain = map.TerrainVersion;
            _naturalQueryRoads = RoadRenderingEnabled;
            _naturalQueryTerrainStyle = (int)TerrainTreatment;
            _naturalQueryDepthStyle = (int)DepthTreatment;
        }
        return _naturalQuerySurfaces.GroundFaces(map, x, z, land);
    }

    private float NaturalRenderedGroundHeight(GameMap map, float x, float z)
    {
        x = Math.Clamp(x, 0, map.Width - .0001f);
        z = Math.Clamp(z, 0, map.Height - .0001f);
        int cx = Math.Clamp((int)MathF.Floor(x), 0, map.Width - 1);
        int cz = Math.Clamp((int)MathF.Floor(z), 0, map.Height - 1);
        var faces = NaturalGroundFaces(map, cx, cz, land: false);
        float top = TerrainSprite.MaximumHillFor(map) + 2;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < faces.Length; i += 3)
            nearest = Math.Min(nearest, RayTriangleDistance(new(x, top, z), Vector3.Down,
                faces[i], faces[i + 1], faces[i + 2]));
        if (float.IsPositiveInfinity(nearest))
            throw new InvalidOperationException($"Prepared ground has no support triangle at {x},{z}.");
        return top - nearest;
    }

    private void ClearNaturalTerrainQueries()
    {
        _naturalQueryMap = null;
        _naturalQuerySurfaces = null;
        _naturalGroundCollisionDependency = null;
    }

    private float NaturalFoundationMinimum(GameMap map, CellRect area)
    {
        if (_drawingPreview && TryNaturalFoundationPreviewMinimum(map, area, out float proposed)) return proposed;
        float minimum = TerrainSprite.CaptureNaturalSurface(map).HeightRange(area).Min;
        foreach (var cell in area.Cells())
            foreach (var point in GroundFaces(map, cell.X, cell.Y, land: false) ??
                NaturalGroundFaces(map, cell.X, cell.Y, land: false))
                minimum = Math.Min(minimum, point.Y);
        return minimum;
    }

    private float NaturalActorGround(Vector3 point, bool committed = false) =>
        _map is { } map && map.InBounds((int)point.X, (int)point.Z)
            ? map.Footbridges.FirstOrDefault(bridge => bridge.Complete &&
                bridge.Cells().Contains(new((int)point.X, (int)point.Z)))?.DeckHeight(map) ??
                    (committed ? TerrainSprite.Elevation(map, (int)point.X, (int)point.Z) :
                        RenderedGroundHeight(map, point.X, point.Z)) : 0;

    private Vector3 NaturalDefenderPosition(SettlementDefender unit, double fraction)
    {
        float x = (float)(unit.PreviousX + (unit.X - unit.PreviousX) * fraction);
        float z = (float)(unit.PreviousY + (unit.Y - unit.PreviousY) * fraction);
        if (unit.Elevation == 0 && unit.PreviousElevation == 0)
            return new(x, NaturalActorGround(new(x, 0, z)), z);
        float previous = NaturalActorGround(new((float)unit.PreviousX, 0, (float)unit.PreviousY), committed: true);
        float current = NaturalActorGround(new((float)unit.X, 0, (float)unit.Y), committed: true);
        return new(x, Mathf.Lerp(previous + unit.PreviousElevation, current + unit.Elevation, (float)fraction), z);
    }

    private static ulong NaturalGroundStamp(GameMap map, int chunkX, int chunkZ)
    {
        const int span = TerrainSprite.ChunkCells;
        int x = chunkX * span, z = chunkZ * span;
        return TerrainSprite.CaptureNaturalSurface(map).DependencyStamp(new CellRect(x, z,
            Math.Min(span, map.Width - x), Math.Min(span, map.Height - z)));
    }
}
