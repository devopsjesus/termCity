using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;

namespace TermCity.Core.World;

public sealed partial class GameMap
{
    internal readonly List<SettlementCave> CaveList = [];
    public IReadOnlyList<SettlementCave> Caves => CaveList;
    public const int CaveFoundingClearance = 28;
    public bool CaveReserved(CellRect area) => CaveList.Any(cave =>
        area.X <= cave.Reservation.Right && area.Right >= cave.Reservation.X &&
        area.Y <= cave.Reservation.Bottom && area.Bottom >= cave.Reservation.Y);

    public string? CaveFoundingPlacementError(CellRect bounds) => CaveList.Any(cave =>
        bounds.X <= cave.Reservation.Right + CaveFoundingClearance &&
        bounds.Right >= cave.Reservation.X - CaveFoundingClearance &&
        bounds.Y <= cave.Reservation.Bottom + CaveFoundingClearance &&
        bounds.Bottom >= cave.Reservation.Y - CaveFoundingClearance)
        ? "Found the bailey farther from the cave mouth and its rocky outcrop." : null;

    internal void SeedCaves(int seed)
    {
        if (CaveList.Count != 0) throw new InvalidOperationException("Caves are seeded only once, before founding.");
        var random = GameRandom.ForStage(seed, "enemy-cave-sites");
        int area = checked(Width * Height);
        int target = Math.Max(1, (int)Math.Floor(area / 85_000d));
        if (target > 1) target += random.Next(2);
        for (int attempt = 0; attempt < target * 1600 && CaveList.Count < target; attempt++)
        {
            if (Width < 34 || Height < 34) break;
            var mouth = new Pos(random.Next(16, Width - 16), random.Next(16, Height - 16));
            var cave = new SettlementCave(mouth, (BaileyGateSide)random.Next(4),
                TerrainSprite.Elevation(this, mouth.X, mouth.Y), CaveList.Count + 1)
                { GeometryVersion = CaveArtwork.LatestGeometryVersion };
            if (CaveList.Any(other => Math.Abs(other.Mouth.X - mouth.X) + Math.Abs(other.Mouth.Y - mouth.Y) < 90))
                continue;
            if (!cave.Reservation.Cells().All(p => InBounds(p) && TerrainAt(p.X, p.Y).Buildable &&
                BuildingAt(p.X, p.Y) is null && !HasRoad(p.X, p.Y) &&
                Math.Abs(TerrainSprite.Elevation(this, p.X, p.Y) - cave.GroundHeight) < .01f)) continue;
            CaveList.Add(cave);
            foreach (var cell in cave.Reservation.Cells()) SetFeature(cell.X, cell.Y, null);
        }
    }

    internal void RestoreCaves(IEnumerable<SettlementCave> caves)
    {
        var ids = new HashSet<int>();
        foreach (var cave in caves)
        {
            if (cave is null || cave.Id <= 0 || !ids.Add(cave.Id) || !Enum.IsDefined(cave.Facing) ||
                cave.GeometryVersion is < 0 or > CaveArtwork.LatestGeometryVersion ||
                !float.IsFinite(cave.GroundHeight) || cave.GroundHeight is < 0 or > 20 ||
                !cave.Reservation.Cells().All(p => InBounds(p) && TerrainAt(p.X, p.Y).Buildable &&
                    Math.Abs(TerrainSprite.Elevation(this, p.X, p.Y) - cave.GroundHeight) < .01f) ||
                CaveList.Any(other => cave.Reservation.Cells().Any(other.Reservation.Contains)))
                throw new InvalidDataException("Invalid generated cave site.");
            CaveList.Add(cave);
        }
    }
}
