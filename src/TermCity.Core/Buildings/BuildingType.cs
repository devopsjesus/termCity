using TermCity.Core.Registry;
using TermCity.Core.Util;
using TermCity.Core.World;
using TermCity.Core.Simulation;

namespace TermCity.Core.Buildings;

/// <summary>
/// A structure on the building layer. Growth buildings appear automatically in a zone and come in density
/// <see cref="Level"/>s (cottage, burgage house, tenement); <see cref="PlayerPlaceable"/> civic buildings (fuel, water, Fire Watch,
/// sheriff, apothecary, schools, commons) are placed by the player, cost gold to build and a little every week to run.
/// </summary>
public sealed class BuildingType : RegisteredType
{
    public required IReadOnlyList<string> Glyphs { get; init; }

    public required Rgb Foreground { get; init; }

    /// <summary>Zone this building grows in, or <see cref="ZoneType.None"/> for stand-alone buildings.</summary>
    public ZoneType Zone { get; init; } = ZoneType.None;

    /// <summary>Density level of a growth building (1 = smallest). Higher levels hold more people or jobs.</summary>
    public int Level { get; init; } = 1;

    /// <summary>
    /// Residential: residents the building holds. Commercial/industrial: jobs. Fuel/water: units of supply.
    /// Other services: unused.
    /// </summary>
    public int Capacity { get; init; }

    /// <summary>What a filled cell of this building is worth in tax, relative to the smallest building of its zone.</summary>
    public double ValueMultiplier { get; init; } = 1;

    /// <summary>Cost per complete building when placed by the player.</summary>
    public int Cost { get; init; }

    private int _width = WorldScale.ArchitectureScale, _height = WorldScale.ArchitectureScale;
    public int Width { get => _width; init => _width = value; }
    public int Height { get => _height; init => _height = value; }
    public int ModelScale { get; private set; } = WorldScale.ArchitectureScale;
    public int ModelWidth => Math.Max(1, Width / ModelScale);
    public int ModelDepth => Math.Max(1, Height / ModelScale);

    internal void RetainLegacyLayout()
    {
        _width /= ModelScale;
        _height /= ModelScale;
        ModelScale = 1;
    }

    internal BuildingType WithModelScale(int scale)
    {
        if (Width % ModelScale != 0 || Height % ModelScale != 0)
            throw new InvalidDataException($"Building '{Name}' requires its original world layout.");
        var copy = (BuildingType)MemberwiseClone();
        copy._width = ModelWidth * scale;
        copy._height = ModelDepth * scale;
        copy.ModelScale = scale;
        return copy;
    }

    public CellRect FootprintAt(int x, int y, int rotation = 0)
    {
        if (rotation is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(rotation));
        return rotation % 2 == 0 ? new(x, y, Width, Height) : new(x, y, Height, Width);
    }

    /// <summary>ASCII art at two columns and two rows per occupied map cell.</summary>
    public IReadOnlyList<string> FootprintArt { get; init; } = [];

    public bool PlayerPlaceable { get; init; }
    public bool IsMonument { get; init; }
    public bool DebugOnly { get; init; }
    public bool SettlementOnly { get; init; }
    private bool _standardHousePilot;
    public bool StandardHousePilot { get => _standardHousePilot; init => _standardHousePilot = value; }
    internal BuildingType WithStandardHousePilot(bool enabled)
    {
        if (Name != "Stone Home") throw new InvalidOperationException("Only Stone Homes use the Standard housing pilot layout.");
        var copy = (BuildingType)MemberwiseClone();
        copy._standardHousePilot = enabled;
        copy._width = copy._height = enabled ? Rendering.StandardHouseLayout.PlotSize : ModelScale;
        return copy;
    }
    public string CatalogName => IsMonument ? Name.Replace(" Monument", "", StringComparison.Ordinal) : Name;

    /// <summary>Souls the town needs before the player may raise this (great works are not built for a hamlet).</summary>
    public int MinPopulation { get; init; }

    /// <summary>
    /// Rank of a castle, 0 for everything else: 1 motte and bailey, 2 stone keep, 3 castle. The highest working rank is the
    /// town's seat of power (see <see cref="TermCity.Core.Simulation.CityServices.SeatRank"/>).
    /// </summary>
    public int SeatRank { get; init; }

    /// <summary>Pilgrims this holy place draws to each feast (the quarter days); 0 for buildings that draw none.</summary>
    public int Pilgrims { get; init; }

    public string Description { get; init; } = string.Empty;

    public ServiceKind Service { get; init; } = ServiceKind.None;

    /// <summary>Walking-distance benchmark for timely service, not a coverage cutoff.</summary>
    public int Radius { get; init; }

    /// <summary>Maximum timely service quality (0-100), reduced by funding, long journeys and overload.</summary>
    public int Strength { get; init; } = 100;

    /// <summary>Weekly running cost at full funding.</summary>
    public int WeeklyUpkeep { get; init; }

    /// <summary>Smoke emitted (cells of reach scale with it). Forges and charcoal burners foul the air; village greens clean it.</summary>
    public int Pollution { get; init; }

    /// <summary>Aqueducts must be placed next to open water.</summary>
    public bool RequiresWaterNearby { get; init; }

    /// <summary>Fuel units (firewood, charcoal) a working building draws each week.</summary>
    public int PowerUse { get; init; }

    /// <summary>Water units a working building draws each week.</summary>
    public int WaterUse { get; init; }

    public bool IsService => Service != ServiceKind.None;
    public int StaffingCapacity => Radius > 0 ? Math.Max(300, Radius * Radius * 6) : 0;
    public double ResponseTargetDays => Radius * 6 / Simulation.TravelRoutes.UnitsPerDay;

    public string GlyphAt(int x, int y) => Glyphs[CellHash.Pick(x, y, Glyphs.Count)];

    public string FootprintGlyphAt(CellRect footprint, int x, int y)
    {
        if (footprint.Area == 1 || FootprintArt.Count == 0) return GlyphAt(x, y);
        int column = (x - footprint.X) * 2 / ModelScale;
        int row = (y - footprint.Y) * 2 / ModelScale;
        column = Math.Min(column, FootprintArt[0].Length - 2);
        row = Math.Min(row, FootprintArt.Count - 2);
        return FootprintArt[row].Substring(column, 2) + "\n" + FootprintArt[row + 1].Substring(column, 2);
    }
}

public sealed class BuildingRegistry : TypeRegistry<BuildingType>
{
    /// <summary>Id 0 is reserved for "no building".</summary>
    public BuildingRegistry() : base(1)
    {
    }

    /// <summary>The smallest growth building of a zone.</summary>
    public BuildingType? ForZone(ZoneType zone) => ForZone(zone, 1);

    public BuildingType? ForZone(ZoneType zone, int level) =>
        this.FirstOrDefault(b => b.Zone == zone && b.Level == level);

    /// <summary>The next denser building of the same zone, or null when this one is already the densest.</summary>
    public BuildingType? Upgrade(BuildingType building) =>
        building.Zone == ZoneType.None ? null : ForZone(building.Zone, building.Level + 1);

    public int MaxLevel(ZoneType zone) => this.Where(b => b.Zone == zone).Select(b => b.Level).DefaultIfEmpty(1).Max();

    public IEnumerable<BuildingType> ServiceBuildings(ServiceKind kind) => this.Where(b => b.Service == kind);

    public static BuildingRegistry CreateDefault(bool retainLegacyLayout = false, bool standardHousingPilot = false)
    {
        var registry = new BuildingRegistry();
        registry.Register(new BuildingType
        {
            Name = "Cottage",
            PowerUse = 2,
            WaterUse = 2,
            Glyphs = ["⌂", "⌂", "⌂", "▟"],
            Foreground = Rgb.Hex(0x9dff9d),
            Zone = ZoneType.Residential,
            Capacity = 6,
            Description = "A thatched family cottage",
        });
        registry.Register(new BuildingType
        {
            Name = "Market Stall",
            PowerUse = 3,
            WaterUse = 2,
            Glyphs = ["▣", "▦", "▣"],
            Foreground = Rgb.Hex(0x9fd0ff),
            Zone = ZoneType.Commercial,
            Capacity = 14,
            Description = "A trader's stall and storeroom",
        });
        registry.Register(new BuildingType
        {
            Name = "Workshop",
            PowerUse = 6,
            WaterUse = 4,
            Glyphs = ["▤", "▩", "▤"],
            Foreground = Rgb.Hex(0xffe08a),
            Zone = ZoneType.Industrial,
            Capacity = 14,
            Pollution = 2,
            Description = "Smiths, tanners, weavers and coopers",
        });

        registry.Register(new BuildingType
        {
            Name = "Burgage House",
            Height = 10,
            PowerUse = 6,
            WaterUse = 6,
            Glyphs = ["▥", "▥", "▧"],
            Foreground = Rgb.Hex(0x7df59a),
            Zone = ZoneType.Residential,
            Level = 2,
            Capacity = 18,
            ValueMultiplier = 2.5,
            Description = "A timber-framed townhouse on a narrow burgage plot",
        });
        registry.Register(new BuildingType
        {
            Name = "Merchant House",
            Width = 10,
            PowerUse = 9,
            WaterUse = 5,
            Glyphs = ["▥", "▧", "▥"],
            Foreground = Rgb.Hex(0x7fbcff),
            Zone = ZoneType.Commercial,
            Level = 2,
            Capacity = 40,
            ValueMultiplier = 2.6,
            Description = "A merchant's shop, counting room and warehouse",
        });
        registry.Register(new BuildingType
        {
            Name = "Mill",
            Width = 10, Height = 10,
            PowerUse = 14,
            WaterUse = 10,
            Glyphs = ["▥", "▨", "▥"],
            Foreground = Rgb.Hex(0xffd060),
            Zone = ZoneType.Industrial,
            Level = 2,
            Capacity = 40,
            ValueMultiplier = 2.6,
            Pollution = 4,
            Description = "A watermill, fulling mill or brewery",
        });

        registry.Register(new BuildingType
        {
            Name = "Tenement",
            Width = 10, Height = 10,
            PowerUse = 14,
            WaterUse = 14,
            Glyphs = ["█", "▐", "█"],
            Foreground = Rgb.Hex(0xb8ffc8),
            Zone = ZoneType.Residential,
            Level = 3,
            Capacity = 48,
            ValueMultiplier = 5.5,
            Description = "A tall jettied tenement packed with families",
        });
        registry.Register(new BuildingType
        {
            Name = "Market Hall",
            Width = 10, Height = 10,
            PowerUse = 28,
            WaterUse = 12,
            Glyphs = ["█", "▐", "▌"],
            Foreground = Rgb.Hex(0xc4e2ff),
            Zone = ZoneType.Commercial,
            Level = 3,
            Capacity = 110,
            ValueMultiplier = 6.0,
            Description = "A great market hall with chambers above",
        });
        registry.Register(new BuildingType
        {
            Name = "Great Forge",
            Width = 10, Height = 10,
            PowerUse = 30,
            WaterUse = 20,
            Glyphs = ["▓", "▒", "▓"],
            Foreground = Rgb.Hex(0xffe9a0),
            Zone = ZoneType.Industrial,
            Level = 3,
            Capacity = 80,
            ValueMultiplier = 6.0,
            Pollution = 6,
            Description = "Foundry, kilns and forges; smoky and dear",
        });

        RegisterServices(registry);
        registry.Register(new BuildingType
        {
            Name = "Bewildered Duck Monument",
            Glyphs = ["♙"],
            Foreground = Rgb.Hex(0xe3be48),
            Width = 40, Height = 30,
            IsMonument = true, DebugOnly = true, PlayerPlaceable = true,
            MinPopulation = 100_000,
            Cost = 0,
            Description = "An original colossal golden-yellow stone duck, clasping its helmet in bewilderment; a debug-only monument.",
        });
        RegisterSettlementBuildings(registry, standardHousingPilot);
        registry.Register(Civic("Archer Barracks", ServiceKind.Defence, "A", 0x8fc7d4,
            cost: 900, upkeep: 12, radius: 9, minPopulation: 100,
            text: "Recruits four archers who walk to wall positions and defend nearby approaches; click defenders to command them"));
        registry.Register(Civic("Guard Post", ServiceKind.Defence, "G", 0xa4a599,
            cost: 650, upkeep: 10, radius: 2, minPopulation: 100,
            text: "Recruits four soldiers who guard the gate and engage approaching Orcs; casualties replenish through upkeep"));
        if (retainLegacyLayout)
            foreach (var building in registry) building.RetainLegacyLayout();
        registry.Register(Civic("Quarry", ServiceKind.None, "Q", 0xaaa79e, cost: 5_000, upkeep: 0,
            text: "Staffed stone extraction from designated hills"));
        return registry;
    }

    private static void RegisterSettlementBuildings(BuildingRegistry registry, bool standardHousingPilot)
    {
        Add("Timber Home", ZoneType.Residential, 6, 1, 1, "A modest timber-framed family home");
        Add("Stone Home", ZoneType.Residential, 8, standardHousingPilot ? 2 : 1, standardHousingPilot ? 2 : 1,
            "A comfortable stone croft");
        Add("Courtyard House", ZoneType.Residential, 12, 2, 2, "A prosperous household with broad wings and a private courtyard", value: 3);
        Add("Shanty Tower", ZoneType.Residential, 24, 1, 1, "Stacked wooden rooms on a crowded low-value site", value: 0.7);
        Add("Wall House", ZoneType.Residential, 18, 1, 1, "Timber rooms attached to the inner wall face; defenses remain intact", value: 0.8);
        Add("Blacksmith", ZoneType.Industrial, 14, 1, 1, "A hearth, anvil and smith's working yard", pollution: 2);
        Add("Woodsmith", ZoneType.Industrial, 14, 1, 1, "A carpenter's shop with benches and stacked timber");
        Add("Armory", ZoneType.Industrial, 14, 1, 1, "An arms workshop and racks of shields near the defenses", pollution: 1);
        Add("Supply Shop", ZoneType.Commercial, 14, 1, 1, "Crates, barrels and everyday supplies beside the bailey's foot traffic");
        Add("Market", ZoneType.Commercial, 14, 2, 1, "A small open market of awnings and trading stalls");

        void Add(string name, ZoneType zone, int capacity, int width, int height, string description,
            double value = 1, int pollution = 0)
        {
            var basis = registry.ForZone(zone)!;
            registry.Register(new BuildingType
            {
                Name = name, Zone = zone, Capacity = capacity,
                Width = width * WorldScale.ArchitectureScale, Height = height * WorldScale.ArchitectureScale,
                Glyphs = basis.Glyphs, Foreground = basis.Foreground, Description = description,
                PowerUse = basis.PowerUse, WaterUse = basis.WaterUse, ValueMultiplier = value,
                Pollution = pollution, SettlementOnly = true,
                StandardHousePilot = standardHousingPilot && name == "Stone Home",
            });
        }
    }

    private static void RegisterServices(BuildingRegistry registry)
    {
        registry.Register(Civic("Charcoal Burners", ServiceKind.Power, "Ψ", 0xff8c5a, cost: 34_000, upkeep: 100,
            capacity: 1_200, pollution: 8, text: "Plentiful fuel for hearths and forges; strong smoke stays within six cells, fading out by eight"));
        registry.Register(Civic("Woodlot", ServiceKind.Power, "☼", 0xffe066, cost: 8_000, upkeep: 40,
            capacity: 300, text: "A fenced yard of stacked firewood: clean fuel, but each lot supplies far less"));
        registry.Register(Civic("Aqueduct", ServiceKind.Water, "◍", 0x66c7ff, cost: 14_000, upkeep: 60,
            capacity: 900, water: true, text: "Channels water from a river, mere or the sea; must stand on the shore"));
        registry.Register(Civic("Town Well", ServiceKind.Water, "◎", 0x8fd8ff, cost: 4_000, upkeep: 20,
            capacity: 260, text: "A stone well and trough; works anywhere, supplies little"));

        registry.Register(Civic("Fire Watch", ServiceKind.Fire, "♨", 0xff6b4a, cost: 9_000, upkeep: 160,
            radius: 27, minPopulation: CityProgression.CareUnlockPopulation, text: "A bucket brigade and watchman: quick arrivals contain fires; roads speed the brigade"));
        registry.Register(Civic("Watch House", ServiceKind.Police, "⚑", 0x8fa8ff, cost: 3_500, upkeep: 60,
            radius: 15, strength: 60, minPopulation: CityProgression.CareUnlockPopulation, text: "A constable and the night watch: a cheap deterrent for a small quarter"));
        registry.Register(Civic("Sheriff's Hall", ServiceKind.Police, "★", 0x6d8dff, cost: 9_000, upkeep: 160,
            radius: 24, minPopulation: CityProgression.CareUnlockPopulation, text: "The sheriff, his men and a lock-up: timely patrols deter crime; roads speed response"));
        registry.Register(Civic("Gaol", ServiceKind.Police, "▦", 0x4f6bd8, cost: 26_000, upkeep: 180,
            radius: 36, minPopulation: 900, text: "Cells, stocks and a gallows: a wide reach against crime, for a large town"));
        registry.Register(Civic("Apothecary", ServiceKind.Health, "✚", 0xff7aa8, cost: 8_000, upkeep: 130,
            radius: 18, strength: 70, minPopulation: CityProgression.CareUnlockPopulation, text: "Herbs and leeches: lowers mortality and the risk of plague"));
        registry.Register(Civic("Infirmary", ServiceKind.Health, "⊕", 0xff4d8d, cost: 40_000, upkeep: 520,
            radius: 36, minPopulation: 1_000, text: "A monastic infirmary with wide, strong care; expensive to run"));
        registry.Register(Civic("Hospice", ServiceKind.Health, "♡", 0xff93b8, cost: 16_000, upkeep: 210,
            radius: 23, strength: 85, minPopulation: 500, text: "Almshouse beds run by a brotherhood: a middling reach and a gentle price"));
        registry.Register(Civic("Chantry School", ServiceKind.Education, "✎", 0xc59bff, cost: 8_000, upkeep: 120,
            radius: 18, strength: 70, minPopulation: CityProgression.CareUnlockPopulation, text: "A priest teaches letters and sums; lettered workers earn and build more"));
        registry.Register(Civic("Monastery", ServiceKind.Education, "⌘", 0xa56cff, cost: 45_000, upkeep: 560,
            radius: 42, minPopulation: 1_000, pilgrims: 60, text: "A scriptorium and cloister: learning with a wide reach, and a shrine for pilgrims"));
        registry.Register(Civic("Village Green", ServiceKind.Recreation, "♣", 0x4ddf6b, cost: 2_500, upkeep: 25,
            radius: 12, strength: 80, pollution: -2, minPopulation: 500, text: "Common land and a maypole: land value, happiness, less crime and smoke"));
        registry.Register(Civic("Tavern", ServiceKind.Recreation, "◒", 0xffb347, cost: 6_000, upkeep: 35,
            radius: 17, strength: 90, minPopulation: 1_000, text: "Ale, songs and gossip: cheers a wide quarter"));

        // The lord's seat: a castle anchors a settlement. It garrisons the surrounding land (defence), lifts land value and
        // the tithe, draws settlers, and a town cannot grow tall without one.
        registry.Register(Civic("Motte and Bailey", ServiceKind.Defence, "♙", 0xd9b48f, cost: 14_000, upkeep: 150,
            radius: 30, strength: 70, seat: 1, text: "Found a bailey by drawing its enclosure: automatic towers, a right-facing gate and naturally settling homes and workplaces"));
        registry.Register(Civic("Stone Keep", ServiceKind.Defence, "♜", 0xc8c8d0, cost: 38_000, upkeep: 200,
            radius: 42, strength: 85, seat: 2, minPopulation: 400, text: "A tower of stone and a walled bailey: burghers dare to build taller and richer"));
        registry.Register(Civic("Castle", ServiceKind.Defence, "♚", 0xf2f2f8, cost: 85_000, upkeep: 280,
            radius: 57, strength: 100, seat: 3, minPopulation: 2_500, text: "Curtain walls, towers and a great hall: a royal seat that anchors a whole town"));

        registry.Register(Civic("Chapel", ServiceKind.Faith, "†", 0xfff2b3, cost: 5_000, upkeep: 70,
            radius: 15, strength: 70, pilgrims: 12, text: "A priest and a bell: solace for the faithful and a gentler temper"));
        registry.Register(Civic("Parish Church", ServiceKind.Faith, "‡", 0xffe680, cost: 26_000, upkeep: 130,
            radius: 27, strength: 90, minPopulation: 300, pilgrims: 80, text: "A stone church with a tower: a wide reach for the faith, tithes and holy days"));
        registry.Register(Civic("Cathedral", ServiceKind.Faith, "✙", 0xfff7d6, cost: 110_000, upkeep: 280,
            radius: 51, strength: 100, minPopulation: 4_000, pilgrims: 700, text: "A soaring cathedral that draws pilgrims and wonder; a work of generations"));

        registry.Register(Civic("Market Cross", ServiceKind.Trade, "¤", 0xffd27f, cost: 6_000, upkeep: 60,
            radius: 27, strength: 80, minPopulation: CityProgression.GrainUnlockPopulation,
            text: "A market place and a toll: traders and shoppers raise land value and market tolls"));
        registry.Register(Civic("Guildhall", ServiceKind.Trade, "§", 0xe0a55c, cost: 28_000, upkeep: 160,
            radius: 50, minPopulation: 800, text: "The guilds' hall: master craftsmen, fair weights and a rich trade across the town"));

        registry.Register(Civic("Granary", ServiceKind.Granary, "▨", 0xe6c97a, cost: 10_000, upkeep: 80,
            capacity: 4_000, minPopulation: CityProgression.GrainUnlockPopulation,
            text: "A raised store for grain: a reserve against a bad harvest or a long winter"));
    }

    private static BuildingType Civic(
        string name, ServiceKind kind, string glyph, int color, int cost, int upkeep, int radius = 0, int capacity = 0,
        int strength = 100, int pollution = 0, bool water = false, string text = "", int minPopulation = 0, int seat = 0, int pilgrims = 0) => new()
    {
        MinPopulation = minPopulation,
        SeatRank = seat,
        Pilgrims = pilgrims,
        Width = WorldScale.ArchitectureScale * (name switch
        {
            "Castle" => 4,
            "Archer Barracks" or "Guard Post" => 2,
            "Stone Keep" or "Cathedral" or "Monastery" or "Infirmary" => 3,
            "Charcoal Burners" or "Woodlot" or "Aqueduct" or "Fire Watch" or "Sheriff's Hall" or
                "Gaol" or "Hospice" or "Chantry School" or "Village Green" or "Motte and Bailey" or
                "Parish Church" or "Guildhall" or "Granary" or "Watch House" or "Apothecary" or
                "Chapel" or "Tavern" => 2,
            _ => 1,
        }),
        Height = WorldScale.ArchitectureScale * (name switch
        {
            "Castle" or "Cathedral" or "Monastery" => 3,
            "Archer Barracks" => 2,
            "Stone Keep" or "Infirmary" or "Woodlot" or "Gaol" or "Village Green" or "Parish Church" => 2,
            _ => 1,
        }),
        Name = name,
        Glyphs = [glyph],
        FootprintArt = name switch
        {
            "Charcoal Burners" => ["~^^~", "[##]"],
            "Woodlot" => ["/\\/\\", "||||", "/\\/\\", "||||"],
            "Aqueduct" => ["====", "()()"],
            "Fire Watch" => ["/^^\\", "[F|]"],
            "Watch House" => ["/^^\\", "[W|]"],
            "Sheriff's Hall" => ["/^^\\", "[S#]"],
            "Apothecary" => ["/++\\", "[A|]"],
            "Gaol" => ["+--+", "|##|", "|##|", "+--+"],
            "Infirmary" => [" /++\\ ", "/____\\", "|+[]+|", "|__A_|"],
            "Hospice" => ["/++\\", "[H|]"],
            "Chantry School" => ["/^^\\", "[=A]"],
            "Monastery" => ["  /\\  ", " /++\\ ", "/____\\", "|[][]|", "|_AA_|", "======"],
            "Village Green" => ["T..T", ".++.", ".++.", "T..T"],
            "Motte and Bailey" => ["/^^\\", "[||]"],
            "Stone Keep" => ["[][][]", "|####|", "|#[]#|", "|_AA_|"],
            "Castle" => ["[] [] []", "|######|", "|#[] []|", "|# /\\ #|", "[##||##]", "========"],
            "Parish Church" => [" /+\\", "/__\\", "|[]|", "|_A|"],
            "Chapel" => ["/+^\\", "[C|]"],
            "Tavern" => ["/^^\\", "[T|]"],
            "Cathedral" => [" /++\\ ", "/|++|\\", "||[]||", "||AA||", "|/AA\\|", "======"],
            "Guildhall" => ["/^^\\", "[G|]"],
            "Granary" => ["/^^\\", "[==]"],
            _ => [],
        },
        Foreground = Rgb.Hex(color),
        Cost = cost,
        PlayerPlaceable = true,
        Service = kind,
        Radius = radius,
        Capacity = capacity,
        Strength = strength,
        WeeklyUpkeep = upkeep,
        Pollution = pollution,
        RequiresWaterNearby = water,
        Description = text,
    };
}
