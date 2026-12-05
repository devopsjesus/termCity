using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using TermCity.Core.Buildings;
using TermCity.Core.Registry;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Terrain;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Persistence;

public sealed record SavedView(int CameraX, int CameraY, double ZoomLevel)
{
    public bool CameraEdgePadding { get; init; }
}

/// <summary>
/// JSON save files. Layers are stored as deflate-compressed, base64-encoded byte arrays; terrain, feature and building
/// layers store names via a palette, independently of in-memory registry ordering.
/// </summary>
public static class SaveGameStore
{
    public const int CurrentVersion = 2;
    private const byte NoneMarker = 255;
    private const string Deflate = "deflate";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TermCity", "quicksave.json");

    public static void Save(CityGame game, string path, SavedView? view = null)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Write to a temp file first so a crash mid-save cannot corrupt the previous save.
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(game, view));
        File.Move(temp, path, overwrite: true);
    }

    public static CityGame Load(string path, GameContent? content = null) => Deserialize(File.ReadAllText(path), content);
    public static CityGame Load(string path, out SavedView? view, GameContent? content = null) =>
        Deserialize(File.ReadAllText(path), out view, content);

    public static string Serialize(CityGame game, SavedView? view = null)
    {
        var map = game.Map;
        var data = new SaveData
        {
            Version = CurrentVersion,
            View = view,
            Config = game.Config,
            Money = game.Money,
            Stockpile = game.Stockpile,
            HallTier = game.HallTier,
            Workers = game.Workers,
            ForestHarvest = [.. game.ForestHarvest.Order()],
            HillHarvest = [.. game.HillHarvest.Order()],
            CityName = game.CityName,
            Week = game.Week,
            Day = game.Day,
            DayProgressSeconds = game.DayProgressSeconds,
            RngState = game.Rng.State,
            Speed = game.Speed,
            Paused = game.Paused,
            Growth = game.GrowthState,
            Tally = game.Tally.State,
            LastReport = game.LastReport,
            HighestMilestone = game.HighestMilestone,
            HighestPopulation = game.HighestPopulation,
            GuideDismissed = game.GuideDismissed,
            SimulationStarted = game.SimulationStarted,
            Settlement = SavedSettlement.Capture(game.Settlement),
            Hero = game.Hero,
            ResidentialConstruction = game.ResidentialConstruction.Values.ToList(),
            ZoneRemovals = new(map.ZoneRemovals),
            BuildingFootprints = map.BuildingFootprints.Values.ToList(),
            BuildingRotations = new(map.BuildingRotations),
            DoorStates = new(map.DoorStates),
            Caves = map.Caves.ToList(),
            HouseYardCells = new(map.HouseYardCells),
            Paths = Pack(map.PathLayer),
            PathLinks = Pack(map.PathLinkLayer),
            Footbridges = map.Footbridges.ToList(),
            ElevationProfile = map.ElevationProfile == TerrainElevationProfile.Current ? null : map.ElevationProfile,
            Sea = Pack(EncodeFlags(map.SeaLayer)),
            Rivers = Pack(EncodeFlags(map.RiverLayer)),
            BuildingEstablishedDays = new(map.BuildingEstablishedDays),
            Compression = Deflate,
            Taxes = game.Taxes,
            Funding = game.Budget.Snapshot(),
            Loan = game.Budget.Loan,
            OutbreakWeeksLeft = game.OutbreakWeeksLeft,
            GrainWeeks = game.GrainWeeks,
            HarvestQuality = game.HarvestQuality,
            Hunger = game.Hunger,
            HighestRank = game.HighestRank,
            TributeArrears = game.TributeArrears,
            Terrain = EncodeLayer(map.TerrainLayer, map.Content.Terrains, noneValue: null),
            Features = EncodeLayer(map.FeatureLayer, map.Content.Features, noneValue: 0),
            Buildings = EncodeLayer(map.BuildingLayer, map.Content.Buildings, noneValue: 0),
            Roads = Pack(EncodeFlags(map.RoadLayer)),
            PlayerRoads = Pack(EncodeFlags(map.PlayerRoadLayer)),
            RoadTypes = EncodeLayer(map.RoadTypeLayer, map.Content.Roads, noneValue: 0),
            Zones = Pack(EncodeZones(map)),
            Households = Pack(EncodeHouseholds(map)),
        };
        return JsonSerializer.Serialize(data, Options);
    }

    public static CityGame Deserialize(string json, GameContent? content = null) =>
        Deserialize(json, out _, content);

    /// <summary>Restores an in-session undo snapshot without treating it as a user-loaded saved game.</summary>
    public static CityGame DeserializeSnapshot(string json, GameContent? content = null)
    {
        var game = Deserialize(json, content);
        game.LoadedFromSave = false;
        return game;
    }

    public static CityGame Deserialize(string json, out SavedView? view, GameContent? content = null)
    {
        SaveData data;
        try
        {
            data = JsonSerializer.Deserialize<SaveData>(json, Options) ?? throw new InvalidDataException("Save file is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Save file is not valid: " + ex.Message, ex);
        }

        if (data.Version != CurrentVersion)
        {
            throw new InvalidDataException($"Unsupported save version {data.Version} (expected {CurrentVersion}).");
        }

        if (data.Compression != Deflate)
            throw new InvalidDataException($"Unsupported save compression '{data.Compression}'.");

        var config = data.Config ?? throw new InvalidDataException("Save file has no configuration.");
        ValidateState(data, config);
        content = GameContent.ForScenario(config.Scenario, content, config.ScenarioLayoutVersion, config.StandardHousingPilot);
        var map = new GameMap(config.MapWidth, config.MapHeight, content);
        if (data.ElevationProfile is { } elevation)
        {
            if (!Enum.IsDefined(elevation)) throw new InvalidDataException("Save file has an invalid terrain elevation profile.");
            map.SetElevationProfile(elevation);
        }
        int count = map.Width * map.Height;

        DecodeLayer(data.Terrain, map.TerrainLayer, content.Terrains, "terrain", allowNone: false);
        DecodeLayer(data.Features, map.FeatureLayer, content.Features, "feature");
        DecodeLayer(data.Buildings, map.BuildingLayer, content.Buildings, "building");
        DecodeLayer(data.RoadTypes, map.RoadTypeLayer, content.Roads, "road type");

        byte[] roads = DecodeBytes(data.Roads, count, "roads");
        byte[] playerRoads = DecodeBytes(data.PlayerRoads, count, "player roads");
        byte[] zones = DecodeBytes(data.Zones, count, "zones");
        byte[] households = DecodeBytes(data.Households, count * 3, "households");
        byte[] paths = data.Paths is null ? new byte[count] : DecodeBytes(data.Paths, count, "paths");
        byte[] pathLinks = data.PathLinks is null ? new byte[count] : DecodeBytes(data.PathLinks, count, "path links");
        byte[] sea = data.Sea is null ? new byte[count] : DecodeBytes(data.Sea, count, "sea");
        byte[] rivers = data.Rivers is null ? new byte[count] : DecodeBytes(data.Rivers, count, "rivers");
        for (int i = 0; i < count; i++)
        {
            if (roads[i] > 1 || playerRoads[i] > 1 || paths[i] > 12 || !Enum.IsDefined((ZoneType)zones[i]) ||
                (roads[i] == 0 && (playerRoads[i] != 0 || map.RoadTypeLayer[i] != 0)) ||
                (roads[i] != 0 && map.RoadTypeLayer[i] == 0))
                throw new InvalidDataException("Invalid road or zone cell.");
            map.RoadLayer[i] = roads[i] != 0;
            map.PlayerRoadLayer[i] = playerRoads[i] != 0;
            map.ZoneLayer[i] = (ZoneType)zones[i];
            map.HouseholdLayer[i] = new Household(households[i * 3], households[i * 3 + 1], households[i * 3 + 2]);
            map.PathLayer[i] = paths[i];
            if (pathLinks[i] > 15) throw new InvalidDataException("Invalid path connection mask.");
            map.PathLinkLayer[i] = pathLinks[i];
            if (sea[i] > 1 || sea[i] == 1 && map.TerrainAt(i % map.Width, i / map.Width).Name != DefaultTerrains.WaterName)
                throw new InvalidDataException("Invalid sea classification.");
            map.SeaLayer[i] = sea[i] != 0;
            if (rivers[i] > 1 || rivers[i] == 1 && (sea[i] == 1 ||
                map.TerrainAt(i % map.Width, i / map.Width).Name != DefaultTerrains.WaterName))
                throw new InvalidDataException("Invalid river classification.");
            map.RiverLayer[i] = rivers[i] != 0;
        }

        for (int index = 0; index < count; index++)
        {
            if (map.PathLinkLayer[index] == 0) continue;
            var cell = map.PosOf(index);
            foreach (var (dx, dy) in RoadNetwork.Neighbors)
            {
                int mask = GameMap.PathDirection(dx, dy);
                if ((map.PathLinkLayer[index] & mask) == 0) continue;
                if (!map.InBounds(cell.X + dx, cell.Y + dy) ||
                    !map.HasPathLink(index, map.Index(cell.X + dx, cell.Y + dy)))
                    throw new InvalidDataException("Invalid or asymmetric saved path connection.");
            }
        }
        map.RebuildIndexes();
        if (data.Footbridges is { } footbridges)
        {
            if (footbridges.Count > count / 2) throw new InvalidDataException("Too many settlement footbridges.");
            var bridgeCells = new HashSet<Pos>();
            foreach (var bridge in footbridges)
            {
                if (bridge is null || !SettlementFootbridges.Valid(map, bridge, requireEnclosure: false) ||
                    bridge.Cells().Any(p => !bridgeCells.Add(p)))
                    throw new InvalidDataException("Invalid settlement footbridge geometry or construction progress.");
                map.FootbridgeList.Add(bridge);
            }
        }
        if (data.BuildingRotations.Values.Any(rotation => rotation is < 0 or > 3))
            throw new InvalidDataException("Invalid building rotation.");
        var occupied = new HashSet<int>();
        foreach (var area in data.BuildingFootprints)
        {
            if (area.Width <= 0 || area.Height <= 0 || !map.InBounds(area.X, area.Y) ||
                area.Width > map.Width - area.X || area.Height > map.Height - area.Y ||
                map.BuildingAt(area.X, area.Y) is not { } building ||
                (building.PlayerPlaceable &&
                    area != building.FootprintAt(area.X, area.Y, data.BuildingRotations.GetValueOrDefault(map.Index(area.X, area.Y))) &&
                    !(area.Width == 1 && area.Height == 1 && building.Width == 2 && building.Height == 1 &&
                        building.Name is "Watch House" or "Apothecary" or "Chapel" or "Tavern")) ||
                (!building.PlayerPlaceable && (area.Width < building.Width || area.Height < building.Height ||
                    area.Width > Math.Max(building.Width, 5 * building.ModelScale) ||
                    area.Height > Math.Max(building.Height,
                        (building.Zone == ZoneType.Residential ? 4 : 3) * building.ModelScale))))
                throw new InvalidDataException("Invalid building footprint.");
            if (building.DebugOnly && !CityGame.DebugToolsAvailable)
                throw new InvalidDataException($"Save contains debug-only building '{building.Name}'; load it with a Debug build.");
            foreach (var p in area.Cells())
            {
                int index = map.Index(p.X, p.Y);
                if (map.BuildingLayer[index] != building.Id || map.RoadLayer[index] ||
                    (building.PlayerPlaceable ? map.ZoneLayer[index] != ZoneType.None :
                        map.ZoneLayer[index] != building.Zone &&
                        !(map.ZoneLayer[index] == ZoneType.None && data.ZoneRemovals.ContainsKey(index))) ||
                    (index != map.Index(area.X, area.Y) && !map.HouseholdLayer[index].IsEmpty) ||
                    !occupied.Add(index))
                    throw new InvalidDataException("Invalid or overlapping building footprint.");
            }
            map.RegisterBuildingFootprint(area);
        }
        foreach (var (index, rotation) in data.BuildingRotations)
        {
            if (index < 0 || index >= count || !map.BuildingFootprints.ContainsKey(index) ||
                map.BuildingAt(index % map.Width, index / map.Width)?.PlayerPlaceable != true)
                throw new InvalidDataException("Invalid building rotation anchor.");
            if (rotation != 0) map.BuildingRotations.Add(index, rotation);
        }
        map.RestoreCaves(data.Caves ?? []);
        var assignedYards = new HashSet<int>();
        if (data.DoorStates is { } doorStates)
            foreach (var (owner, states) in doorStates)
            {
                if (!map.BuildingFootprints.TryGetValue(owner, out var area) ||
                    map.BuildingAt(area.X, area.Y) is not { } type ||
                    states <= 0 || states > 10 || (states & 3) == 3 || ((states >> 2) & 3) == 3 ||
                    (type.StandardHousePilot ? states > 2 : type.Name != "Motte and Bailey"))
                    throw new InvalidDataException("Invalid saved physical doorway state.");
                map.DoorStates.Add(owner, states);
            }
        foreach (var (owner, cell) in data.HouseYardCells)
        {
            if (owner < 0 || owner >= count || cell < 0 || cell >= count ||
                !map.BuildingFootprints.TryGetValue(owner, out var footprint) ||
                map.BuildingAt(owner % map.Width, owner / map.Width)?.Zone != ZoneType.Residential ||
                !assignedYards.Add(cell))
                throw new InvalidDataException("Invalid or overlapping house yard assignment.");
            var position = map.PosOf(cell);
            if (!HouseYardLayout.IsAdjoining(footprint, position) && !footprint.Cells().Contains(position))
                throw new InvalidDataException("A saved house yard must adjoin its house or be covered by its expanded footprint.");
            map.RegisterHouseYard(owner, cell);
        }
        foreach (int index in map.ServiceCells)
            if (!occupied.Contains(index))
                throw new InvalidDataException("Service building is missing its footprint.");
        foreach (var (index, established) in data.BuildingEstablishedDays)
        {
            if (!map.ServiceCells.Contains(index) || !double.IsFinite(established) || established < 0 ||
                established > (long)data.Week * config.DaysPerWeek + data.Day + 1)
                throw new InvalidDataException("Invalid building establishment date.");
            map.BuildingEstablishedDays.Add(index, established);
        }
        foreach (var (i, removal) in data.ZoneRemovals)
        {
            if (i < 0 || i >= count || removal is null || removal.Zone == ZoneType.None ||
                !Enum.IsDefined(removal.Zone) || !double.IsFinite(removal.RemoveAtDay) || removal.RemoveAtDay < 0 ||
                map.ZoneLayer[i] != ZoneType.None || map.BuildingLayer[i] == 0)
            {
                throw new InvalidDataException("Invalid pending zone removal.");
            }

            map.ZoneRemovals.Add(i, removal);
        }

        var game = new CityGame(config, map, new GameRandom(data.RngState))
        {
            Money = data.Money,
            Stockpile = data.Stockpile,
            HallTier = data.HallTier,
            Workers = data.Workers,
            CityName = data.CityName,
            Week = data.Week,
            Day = data.Day,
            DayProgressSeconds = data.DayProgressSeconds,
            Speed = data.Speed,
            Paused = data.Paused,
            LastReport = data.LastReport,
            HighestMilestone = data.HighestMilestone,
            HighestPopulation = Math.Max(data.HighestPopulation, data.HighestMilestone),
            GuideDismissed = data.GuideDismissed,
            LoadedFromSave = true,
            SimulationStarted = data.SimulationStarted,
        };

        if (config.HallMaterialEconomy)
        {
            if (data.Stockpile.Wood < 0 || data.Stockpile.Stone < 0 || data.Money != 0 ||
                data.HallTier is < 0 or > CityGame.FinalHallTier || data.Workers < 0 || data.Workers > game.WorkerCapacity ||
                (data.HallTier == 0) != (data.Settlement is null) || data.ForestHarvest is null || data.HillHarvest is null ||
                data.ForestHarvest.Concat(data.HillHarvest).Any(i => i < 0 || i >= map.Width * map.Height))
                throw new InvalidDataException("Invalid hall economy state.");
            game.ForestHarvest.UnionWith(data.ForestHarvest);
            game.HillHarvest.UnionWith(data.HillHarvest);
        }

        if (data.ResidentialConstruction is null)
            throw new InvalidDataException("Residential construction records cannot be null.");
        game.RestoreResidentialConstruction(data.ResidentialConstruction);
        game.GrowthState = data.Growth;
        game.Tally.State = data.Tally;
        game.Taxes.Residential = data.Taxes.Residential;
        game.Taxes.Commercial = data.Taxes.Commercial;
        game.Taxes.Industrial = data.Taxes.Industrial;

        game.Budget.Restore(data.Funding);
        game.Budget.Loan = data.Loan;
        game.OutbreakWeeksLeft = data.OutbreakWeeksLeft;
        game.GrainWeeks = data.GrainWeeks;
        game.HarvestQuality = data.HarvestQuality;
        game.Hunger = data.Hunger;
        game.HighestRank = data.HighestRank;
        game.TributeArrears = data.TributeArrears;
        if (data.Settlement is not null)
        {
            game.Settlement = data.Settlement.Restore(game);
            game.ClearSettlementReservations();
        }
        if (map.Footbridges.Count > 0 && game.Settlement is null)
            throw new InvalidDataException("Settlement footbridges require a settlement.");
        if (data.Hero is { } hero)
        {
            if (!config.HeroPrototype || game.Settlement is null)
                throw new InvalidDataException("A saved founder requires a hero-enabled settlement.");
            hero.Validate(map.Width, map.Height);
            if (hero.IsClimbing)
            {
                var link = game.Settlement.HeroLadders(game).FirstOrDefault(l =>
                    l.WallId == hero.LadderWallId && l.Slot == hero.LadderSlot);
                if (link.WallId == 0)
                {
                    hero.IsClimbing = false; hero.LadderWallId = null; hero.Grounded = false;
                    hero.LadderSlot = 0; hero.LadderProgress = 0; hero.LadderExitBlocked = false;
                    hero.LadderLandingProgress = 0; hero.LadderLandingDirection = 0;
                    hero.DescentWallId = null; hero.DescentSlot = 0;
                    hero.LadderGrabCooldown = .6;
                }
                else if (System.Numerics.Vector3.Distance(hero.Position, System.Numerics.Vector3.Lerp(
                    link.At(hero.LadderProgress), link.TopLanding, hero.LadderLandingProgress)) > .2f)
                    throw new InvalidDataException("Saved founder is not aligned with its ladder.");
            }
            if (hero.CommandSpeedBeforePossession is { } commandSpeed)
            {
                game.Speed = commandSpeed;
                hero.CommandSpeedBeforePossession = null;
            }
            game.Hero = hero;
        }
        else if (config.HeroPrototype && game.Settlement is not null)
            throw new InvalidDataException("The hero-enabled settlement is missing its founder.");
        game.Touch();
        if (config.CaveScouting) game.Settlement?.RebindCaveNavigation(game);
        if (data.View is { } savedView && (!GameSession.IsValidZoom(savedView.ZoomLevel) ||
            (!savedView.CameraEdgePadding && (savedView.CameraX < 0 || savedView.CameraY < 0)) ||
            savedView.CameraX >= map.Width || savedView.CameraY >= map.Height))
            throw new InvalidDataException("Saved camera position or zoom is invalid.");
        view = data.View;
        return game;
    }

    private static void ValidateState(SaveData data, GameConfig config)
    {
        if (config.MapWidth is < 8 or > MapSize.MaxWidth || config.MapHeight is < 8 or > MapSize.MaxHeight ||
            config.StartingYear is not > 0 || config.DaysPerWeek <= 0 || config.WeeksPerYear <= 0 ||
            config.ResidentialPerCommercial <= 0 || config.ResidentialPerIndustrial <= 0 ||
            config.AdministrationFullAt <= 2_000 ||
            !Positive(config.SlowSecondsPerWeek) || !Positive(config.MediumSecondsPerWeek) ||
            !Positive(config.FastSecondsPerWeek) || !Enum.IsDefined(config.Scenario) || !Enum.IsDefined(config.Rules) ||
            config.ScenarioLayoutVersion is < 0 or > 1)
            throw new InvalidDataException("Invalid save configuration.");
        if (!CityGame.IsValidCityName(data.CityName))
            throw new InvalidDataException("Invalid city name: expected 1-16 characters.");
        if (data.Week < 0 || data.Day < 0 || data.Day >= config.DaysPerWeek ||
            !double.IsFinite(data.DayProgressSeconds) || data.DayProgressSeconds < 0 || !Enum.IsDefined(data.Speed))
            throw new InvalidDataException("Invalid saved calendar or speed.");
        if (data.Growth is null || data.Tally is null || data.Taxes is null ||
            data.BuildingFootprints is null || data.ZoneRemovals is null || data.Funding is null ||
            data.BuildingEstablishedDays is null || data.BuildingRotations is null || data.HouseYardCells is null)
            throw new InvalidDataException("Save file has missing city state.");
        if (!data.SimulationStarted && (data.Day != 0 || data.DayProgressSeconds != 0 || data.Growth.Planned ||
            data.Growth.Homes != 0 || data.Growth.Shops != 0 || data.Growth.Factories != 0 ||
            data.Growth.WeekHomes != 0 || data.Growth.WeekShops != 0 || data.Growth.WeekFactories != 0))
            throw new InvalidDataException("An unstarted city cannot have elapsed time or planned growth.");
        if (!InRange(data.Taxes.Residential, 0, 0.3) || !InRange(data.Taxes.Commercial, 0, 0.3) ||
            !InRange(data.Taxes.Industrial, 0, 0.3) || data.Funding.Length != ServiceKinds.Count ||
            data.Funding.Any(level => !InRange(level, 0, 1)) || data.Loan < 0 || data.TributeArrears < 0 ||
            data.OutbreakWeeksLeft is < 0 or > 52 || data.HighestRank is < -1 or > 4 ||
            data.HighestMilestone < 0 || data.HighestPopulation < 0 || !InRange(data.GrainWeeks, 0, 200) ||
            !InRange(data.HarvestQuality, 0.1, 2) || !InRange(data.Hunger, 0, 1) ||
            data.Tally.Births < 0 || data.Tally.Deaths < 0 || data.Tally.MovedIn < 0 ||
            data.Tally.MovedOut < 0 || data.Tally.Events < 0 ||
            data.Growth.Homes < 0 || data.Growth.Shops < 0 || data.Growth.Factories < 0 ||
            data.Growth.WeekHomes < 0 || data.Growth.WeekShops < 0 || data.Growth.WeekFactories < 0)
            throw new InvalidDataException("Invalid saved city state.");

        static bool Positive(double value) => double.IsFinite(value) && value > 0;
        static bool InRange(double value, double min, double max) => double.IsFinite(value) && value >= min && value <= max;
    }

    private static LayerData EncodeLayer<T>(byte[] layer, TypeRegistry<T> registry, int? noneValue) where T : RegisteredType
    {
        var palette = new List<string>(registry.Count);
        Span<byte> paletteIndexes = stackalloc byte[256];
        foreach (var type in registry)
        {
            paletteIndexes[type.Id] = (byte)palette.Count;
            palette.Add(type.Name);
        }
        var bytes = new byte[layer.Length];
        for (int i = 0; i < layer.Length; i++)
        {
            if (noneValue is not null && layer[i] == noneValue)
            {
                bytes[i] = NoneMarker;
            }
            else
            {
                bytes[i] = paletteIndexes[registry[layer[i]].Id];
            }
        }

        return new LayerData { Palette = palette, Data = Pack(bytes) };
    }

    private static void DecodeLayer<T>(LayerData? layer, byte[] target, TypeRegistry<T> registry, string label, bool allowNone = true) where T : RegisteredType
    {
        if (layer is null)
        {
            throw new InvalidDataException($"Save file is missing the {label} layer.");
        }

        byte[] bytes = DecodeBytes(layer.Data, target.Length, label);

        // Resolve each palette name once rather than once per cell.
        if (layer.Palette is null || layer.Palette.Count > (allowNone ? 255 : 256))
            throw new InvalidDataException($"Invalid {label} palette.");
        var ids = new byte[layer.Palette.Count];
        for (int i = 0; i < ids.Length; i++)
        {
            string? name = layer.Palette[i];
            ids[i] = name is not null && registry.Find(name) is { } type
                ? type.Id : throw new InvalidDataException($"Unknown {label} type '{name}'.");
        }
        for (int i = 0; i < bytes.Length; i++)
        {
            if (allowNone && bytes[i] == NoneMarker)
            {
                target[i] = 0;
                continue;
            }

            if (bytes[i] >= ids.Length)
            {
                throw new InvalidDataException($"Corrupt {label} layer.");
            }

            target[i] = ids[bytes[i]];
        }
    }

    private static string Pack(byte[] bytes)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(bytes);
        }

        return Convert.ToBase64String(output.ToArray());
    }

    private static byte[] Unpack(string base64, int expectedLength)
    {
        byte[] raw = Convert.FromBase64String(base64);
        // Read at most one byte more than expected so a corrupt or malicious file cannot expand without bound.
        using var input = new DeflateStream(new MemoryStream(raw), CompressionMode.Decompress);
        var result = new byte[expectedLength + 1];
        int total = 0, read;
        while (total < result.Length && (read = input.Read(result, total, result.Length - total)) > 0)
        {
            total += read;
        }

        return result.AsSpan(0, total).ToArray();
    }

    private static byte[] EncodeFlags(bool[] flags)
    {
        var bytes = new byte[flags.Length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = flags[i] ? (byte)1 : (byte)0;
        }

        return bytes;
    }

    private static byte[] EncodeZones(GameMap map)
    {
        var bytes = new byte[map.ZoneLayer.Length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)map.ZoneLayer[i];
        }

        return bytes;
    }

    private static byte[] EncodeHouseholds(GameMap map)
    {
        var bytes = new byte[map.HouseholdLayer.Length * 3];
        for (int i = 0; i < map.HouseholdLayer.Length; i++)
        {
            var h = map.HouseholdLayer[i];
            bytes[i * 3] = h.Adults;
            bytes[i * 3 + 1] = h.Children;
            bytes[i * 3 + 2] = h.Seniors;
        }

        return bytes;
    }
    private static byte[] DecodeBytes(string? base64, int expectedLength, string label)
    {
        if (base64 is null)
        {
            throw new InvalidDataException($"Save file is missing the {label} layer.");
        }

        byte[] bytes;
        try
        {
            bytes = Unpack(base64, expectedLength);
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException)
        {
            throw new InvalidDataException($"Corrupt {label} layer.", ex);
        }

        if (bytes.Length != expectedLength)
        {
            throw new InvalidDataException($"The {label} layer has the wrong size.");
        }

        return bytes;
    }

    private sealed class SaveData
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SavedView? View { get; set; }

        public required int Version { get; set; }

        public required GameConfig Config { get; set; }

        public required int Money { get; set; }
        public Materials Stockpile { get; set; }
        public int HallTier { get; set; }
        public int Workers { get; set; }
        public int[] ForestHarvest { get; set; } = [];
        public int[] HillHarvest { get; set; } = [];
        public required string CityName { get; set; }

        public required int Week { get; set; }

        public required int Day { get; set; }

        public required double DayProgressSeconds { get; set; }

        public required ulong RngState { get; set; }

        public required GameSpeed Speed { get; set; }

        public required bool Paused { get; set; }

        public required GrowthState Growth { get; set; }

        public required WeekTallyState Tally { get; set; }

        public required WeekReport? LastReport { get; set; }

        public required int HighestMilestone { get; set; }
        public int HighestPopulation { get; set; }

        public required bool GuideDismissed { get; set; }
        public bool SimulationStarted { get; set; } = true;
        public SavedSettlement? Settlement { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public HeroState? Hero { get; set; }
        public List<ResidentialConstruction> ResidentialConstruction { get; set; } = [];

        public required Dictionary<int, ZoneRemoval> ZoneRemovals { get; set; }
        public required List<CellRect> BuildingFootprints { get; set; }
        public Dictionary<int, int> BuildingRotations { get; set; } = [];
        public Dictionary<int, int> HouseYardCells { get; set; } = [];
        public Dictionary<int, int>? DoorStates { get; set; }
        public List<SettlementCave>? Caves { get; set; }
        public string? Paths { get; set; }
        public string? PathLinks { get; set; }
        public List<SettlementFootbridge>? Footbridges { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public TerrainElevationProfile? ElevationProfile { get; set; }
        public string? Sea { get; set; }
        public string? Rivers { get; set; }
        public Dictionary<int, double> BuildingEstablishedDays { get; set; } = [];

        public required string Compression { get; set; }

        public required TaxRates Taxes { get; set; }

        public required double[] Funding { get; set; }

        public required int Loan { get; set; }

        public required int OutbreakWeeksLeft { get; set; }

        public required double GrainWeeks { get; set; }

        public required double HarvestQuality { get; set; }

        public required double Hunger { get; set; }

        public required int HighestRank { get; set; }

        public required int TributeArrears { get; set; }

        public required LayerData Terrain { get; set; }

        public required LayerData Features { get; set; }

        public required LayerData Buildings { get; set; }

        public required string Roads { get; set; }

        public required string PlayerRoads { get; set; }

        public required LayerData RoadTypes { get; set; }

        public required string Zones { get; set; }

        public required string Households { get; set; }
    }

    private sealed class LayerData
    {
        public required List<string> Palette { get; set; }

        public required string Data { get; set; }
    }
}
