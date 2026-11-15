using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed record ResidentialConstruction(Pos Anchor, CellRect Area, byte BuildingId,
    double Seconds, double Duration, bool Blocked = false)
{
    public double Progress => Math.Clamp(Seconds / Duration, 0, 1);
    public int Step => Math.Min(9, (int)(Progress * 10));
    public string Stage => Step switch
    {
        < 2 => "Foundation", < 4 => "Timber frame", < 6 => "Raising walls",
        < 8 => "Roof framing", _ => "Roof covering and finishing",
    };
}

public sealed partial class CityGame
{
    private readonly Dictionary<Pos, ResidentialConstruction> _residentialConstruction = [];
    public IReadOnlyDictionary<Pos, ResidentialConstruction> ResidentialConstruction => _residentialConstruction;
    public int ConstructionRevision { get; private set; }

    public ResidentialConstruction? ConstructionAt(Pos cell)
    {
        if (!Map.InBounds(cell)) return null;
        var anchor = Map.PosOf(Map.BuildingAnchor(Map.Index(cell.X, cell.Y)));
        return _residentialConstruction.GetValueOrDefault(anchor);
    }

    internal void BeginResidentialConstruction(CellRect area)
    {
        var anchor = new Pos(area.X, area.Y);
        var type = Map.BuildingAt(area.X, area.Y) ??
            throw new InvalidOperationException("Construction requires a reserved building footprint.");
        if (type.Zone != ZoneType.Residential || !Map.HouseholdAt(area.X, area.Y).IsEmpty)
            throw new InvalidOperationException("Only an unoccupied residence can start construction.");
        double duration = 30 + Math.Max(0, type.Level - 1) * 10 +
            (type.Name == "Courtyard House" ? 15 : 0) +
            (area.Width > type.Width || area.Height > type.Height ? 10 : 0);
        _residentialConstruction.Add(anchor, new(anchor, area, type.Id, 0, duration));
        ConstructionRevision++;
        Notify(roadsChanged: false, servicesChanged: true);
    }

    internal void RestoreResidentialConstruction(IEnumerable<ResidentialConstruction> sites)
    {
        foreach (var site in sites)
        {
            if (site is null || !Map.InBounds(site.Anchor) || site.Anchor != new Pos(site.Area.X, site.Area.Y) ||
                Map.BuildingFootprintAt(site.Anchor.X, site.Anchor.Y) != site.Area ||
                Map.BuildingAt(site.Anchor.X, site.Anchor.Y) is not { Zone: ZoneType.Residential } type ||
                type.Id != site.BuildingId || !Map.HouseholdAt(site.Anchor.X, site.Anchor.Y).IsEmpty ||
                !double.IsFinite(site.Seconds) || !double.IsFinite(site.Duration) ||
                site.Duration < 30 || site.Duration > 120 || site.Seconds < 0 || site.Seconds >= site.Duration ||
                !_residentialConstruction.TryAdd(site.Anchor, site))
                throw new InvalidDataException("Invalid or overlapping residential construction site.");
        }
    }

    private void CopyResidentialConstruction(CityGame source)
    {
        _residentialConstruction.Clear();
        foreach (var pair in source._residentialConstruction) _residentialConstruction.Add(pair.Key, pair.Value);
        ConstructionRevision = source.ConstructionRevision;
    }

    private void AdvanceResidentialConstruction(double seconds)
    {
        if (_residentialConstruction.Count == 0) return;
        bool changed = false, mapChanged = false;
        foreach (var (anchor, site) in _residentialConstruction.ToArray())
        {
            if (Map.BuildingAt(anchor.X, anchor.Y)?.Id != site.BuildingId ||
                Map.BuildingFootprintAt(anchor.X, anchor.Y) != site.Area ||
                site.Area.Cells().Any(p => Map.ZoneAt(p.X, p.Y) != ZoneType.Residential))
            {
                if (Map.BuildingAt(anchor.X, anchor.Y)?.Id == site.BuildingId)
                    Map.SetBuilding(anchor.X, anchor.Y, null);
                _residentialConstruction.Remove(anchor);
                changed = mapChanged = true;
                continue;
            }
            double elapsed = Math.Min(site.Duration, site.Seconds + seconds);
            int nextStep = Math.Min(9, (int)(elapsed / site.Duration * 10));
            bool blocked = (nextStep != site.Step || elapsed >= site.Duration) && HeroOccupies(site.Area);
            if (blocked) elapsed = site.Seconds;
            var next = site with { Seconds = elapsed, Blocked = blocked };
            if (elapsed >= site.Duration)
            {
                _residentialConstruction.Remove(anchor);
                if (Map.BuildingIsServed(Map.Index(anchor.X, anchor.Y), Network.IsServed) &&
                    (Settlement is null || site.Area.Cells().All(p => Settlement.AcceptsArrivals(this, p))))
                {
                    var family = Config.FullRules ? Household.Migrant(Rng) : Household.Random(Rng);
                    int capacity = Map.BuildingAt(anchor.X, anchor.Y)!.Capacity;
                    if (family.Total > capacity) family = family.Scaled((double)capacity / family.Total);
                    Map.SetHousehold(anchor.X, anchor.Y, family);
                    Tally.MovedIn += family.Total;
                    _weekHomes++;
                }
                changed = mapChanged = true;
            }
            else
            {
                _residentialConstruction[anchor] = next;
                changed |= next.Step != site.Step || next.Blocked != site.Blocked;
            }
        }
        if (changed)
        {
            ConstructionRevision++;
            if (mapChanged) Notify(roadsChanged: false, servicesChanged: true);
            else Changed?.Invoke();
        }
    }
}
