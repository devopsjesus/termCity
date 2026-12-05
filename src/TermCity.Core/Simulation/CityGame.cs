using TermCity.Core.Buildings;
using System.Text;
using TermCity.Core.Rendering;
using TermCity.Core.Roads;
using TermCity.Core.Terrain;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed record ActionResult(bool Success, string Message, int Cost = 0, int Cells = 0)
{
    public static ActionResult Ok(string message, int cost = 0, int cells = 0) => new(true, message, cost, cells);

    public static ActionResult Fail(string message) => new(false, message);
}

/// <summary>What a placement would do: how many cells it affects, what it costs, and how many were skipped as invalid.</summary>
public sealed record Quote(int Cells, int Cost, int Skipped)
{
    public Materials MaterialCost { get; init; }
}

public sealed record WeekReport(
    int Week,
    int Income,
    int NewHouseholds,
    int NewCommercial,
    int NewIndustrial,
    int Expenses = 0,
    int Population = 0,
    int Births = 0,
    int Deaths = 0,
    int MovedIn = 0,
    int MovedOut = 0,
    int Events = 0);

/// <summary>What the treasury expects each week: tax in, and what services, roads and the loan cost.</summary>
public sealed record WeeklyFinance(int Income, int ServiceUpkeep, int RoadUpkeep, int Interest, int Administration = 0)
{
    public int Expenses => ServiceUpkeep + RoadUpkeep + Interest + Administration;

    public int Net => Income - Expenses;
}

public sealed record GrowthState(bool Planned, int Homes, int Shops, int Factories, int WeekHomes, int WeekShops, int WeekFactories);

public sealed record PendingHomePressure(Pos Anchor, int Capacity, double Progress, double RemainingSeconds, bool Blocked);
public sealed record ResidentialHousingPressure(int Residents, int CompletedHomes, int CompletedCapacity,
    int CompletedSpareCapacity, int UsableSpareCapacity, int PendingHomes, int PendingCapacity,
    int BlockedPendingHomes, int PlannedFamiliesThisWeek, double ExpectedFamiliesPerWeek,
    IReadOnlyList<PendingHomePressure> Pending);

public sealed class TaxRates
{
    public double Residential { get; set; } = 0.05;

    public double Commercial { get; set; } = 0.05;

    public double Industrial { get; set; } = 0.05;

    public double Get(ZoneType zone) => zone switch
    {
        ZoneType.Residential => Residential,
        ZoneType.Commercial => Commercial,
        ZoneType.Industrial => Industrial,
        _ => 0,
    };

    public void Set(ZoneType zone, double rate)
    {
        switch (zone)
        {
            case ZoneType.Residential: Residential = rate; break;
            case ZoneType.Commercial: Commercial = rate; break;
            case ZoneType.Industrial: Industrial = rate; break;
        }
    }
}

/// <summary>
/// The whole simulation: money, calendar, player actions and weekly growth. Has no knowledge of any user interface.
/// Drive it with <see cref="Update"/> (real time) or <see cref="AdvanceWeek"/> (deterministic tests).
/// </summary>
public sealed partial class CityGame
{
#if DEBUG
    public static bool DebugToolsAvailable => true;
#else
    public static bool DebugToolsAvailable => false;
#endif
    // Real time is never allowed to jump the simulation forward by more than this in one update, so a stall (the
    // window in the background, a slow frame) does not fast-forward the game when it comes back.
    internal const double MaxSecondsPerUpdate = 0.5;

    private double _dayProgress;
    private bool _planned;
    private int _planHomes, _planShops, _planFactories;
    private int _weekHomes, _weekShops, _weekFactories;
    private int _version;
    private int _roadVersion;
    private int _networkVersion = -1;
    private int _statsVersion = -1;
    private RoadNetwork? _network;
    private CityStats? _stats;
    private int _serviceVersion;
    private int _servicesKey = -1;
    private bool _servicesInsolvent;
    private CityServices? _services;
    private int _indicatorsVersion = -1;
    private CityIndicators? _indicators;
    private int _financeVersion = -1;
    private WeeklyFinance? _finance;
    private CityProfile? _profile;
    private readonly List<CityEvent> _events = [];

    internal CityGame(GameConfig config, GameMap map, GameRandom rng)
    {
        Config = config;
        Map = map;
        Rng = rng;
        Money = config.HallMaterialEconomy ? 0 : config.StartingMoney;
        Stockpile = config.HallMaterialEconomy ? new(450, 180) : default;
        Taxes = new TaxRates
        {
            Residential = config.DefaultTaxRate,
            Commercial = config.DefaultTaxRate,
            Industrial = config.DefaultTaxRate,
        };
    }

    public static CityGame New(GameConfig config, GameContent? content = null, DateTime? startingDate = null)
    {
        if (config.StandardHousingPilot && config.Scenario != CityScenario.Random)
            throw new ArgumentException("The Standard housing pilot requires a new random settlement.", nameof(config));
        config = config with { StartingYear = config.StartingYear ?? DateTime.Now.Year - 800 };
        if (config.Scenario == CityScenario.Top)
        {
            var top = TopSettlementScenario.Create(config, content, startingDate);
            top.RemoveStarterRoads();
            return top;
        }
        if (config.Scenario != CityScenario.Random)
        {
            if (config.ScenarioLayoutVersion is < 0 or > 1)
                throw new ArgumentOutOfRangeException(nameof(config), "Unsupported city scenario layout.");
            config = config with
            {
                MapWidth = MapSize.ScenarioWidth, MapHeight = MapSize.ScenarioHeight,
                ScenarioLayoutVersion = 1,
                RoadServiceReach = config.ScenarioLayoutVersion == 0
                    ? checked(config.RoadServiceReach * WorldScale.ArchitectureScale) : config.RoadServiceReach,
            };
        }
        content = GameContent.ForScenario(config.Scenario, content, config.ScenarioLayoutVersion, config.StandardHousingPilot);
        var map = config.Scenario != CityScenario.Random ? CityScenarioMap.Generate(config, content)
            : MapGenerator.Generate(config.MapWidth, config.MapHeight, config.Seed, content,
                config.GenerateRoads && !config.RoadsAtFinalMilestone, config.CaveScouting && config.PersistentEnemyCave,
                quarryOutcrops: config.HallMaterialEconomy);
        if (config.Scenario == CityScenario.Random) map.SetElevationProfile(TerrainElevationProfile.Triple);
        RoadSeparation.Apply(map);
        var names = GameRandom.ForStage(config.Seed, "city-name");
        string[] prefixes = ["Oak", "Cedar", "Maple", "Willow", "Pine", "Silver", "Clear", "River"];
        string[] suffixes = ["haven", " Falls", " Ridge", " Creek", "brook", "wood", "view", " Harbor"];
        var game = new CityGame(config, map, GameRandom.ForStage(config.Seed, "simulation"))
        {
            Week = startingDate is { } date ? Math.Min(config.WeeksPerYear - 1, (date.DayOfYear - 1) / 7) : 0,
            CityName = config.Scenario != CityScenario.Random ? CityScenarioMap.Name(config.Scenario)
                : prefixes[names.Next(prefixes.Length)] + suffixes[names.Next(suffixes.Length)],
        };
        if (config.Scenario != CityScenario.Random)
        {
            if (config.FullRules) ScenarioSeeder.Seed(game);
            else
            {
                CityScenarioMap.Populate(map, config);
                game.Touch();
            }
            game.RemoveStarterRoads();
        }

        return game;
    }

    private void RemoveStarterRoads()
    {
        if (!Config.RoadsAtFinalMilestone || Map.RoadCount == 0) return;
        foreach (int i in Map.RoadCells.ToArray())
        {
            var cell = Map.PosOf(i);
            Map.SetRoad(cell.X, cell.Y, false);
        }
        Notify(roadsChanged: true, servicesChanged: true);
    }

    public GameConfig Config { get; }

    public GameMap Map { get; }

    public GameRandom Rng { get; }

    public int Money { get; internal set; }
    public const int MaxCityNameLength = 16;
    public string CityName { get; internal set; } = "New City";

    public static bool IsValidCityName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        int length = 0;
        var remaining = name.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out int consumed) != System.Buffers.OperationStatus.Done ||
                Rune.IsControl(rune) || ++length > MaxCityNameLength) return false;
            remaining = remaining[consumed..];
        }
        return true;
    }

    public ActionResult RenameCity(string name)
    {
        if (!IsValidCityName(name))
            return ActionResult.Fail("City name must contain 1-16 characters without control characters.");
        name = name.Trim();
        if (CityName != name)
        {
            CityName = name;
            Notify(roadsChanged: false, mapChanged: false);
        }
        return ActionResult.Ok($"City named {CityName}.");
    }

    /// <summary>Weeks elapsed since the game began.</summary>
    public int Week { get; internal set; }

    public GameSpeed Speed { get; set; } = GameSpeed.Medium;

    public bool Paused { get; set; }
    public bool ProfileUpdates { get; set; }
    public double LastSiegeUpdateMilliseconds { get; private set; }
    public double LastHeroControllerMilliseconds { get; internal set; }
    public double LastGarrisonUpdateMilliseconds { get; internal set; }
    public double LastDefenderTargetingMilliseconds { get; internal set; }
    public double LastMountedAttackMilliseconds { get; internal set; }
    public double LastCommittedAttackMilliseconds { get; internal set; }
    public double LastEnemyMovementMilliseconds { get; internal set; }
    public double LastSiegeRepairMilliseconds { get; internal set; }
    public double LastDayUpdateMilliseconds { get; private set; }
    public double LastPatrolAssignmentMilliseconds { get; internal set; }
    public double LastPathWearMilliseconds { get; private set; }
    public double LastPopulationWeekMilliseconds { get; private set; }
    public double LastWeekFinishMilliseconds { get; private set; }

    public TaxRates Taxes { get; }

    public WeekReport? LastReport { get; internal set; }

    public int HighestMilestone { get; internal set; }
    public int HighestPopulation { get; internal set; }

    public bool GuideDismissed { get; internal set; }

    internal GrowthState GrowthState
    {
        get => new(_planned, _planHomes, _planShops, _planFactories, _weekHomes, _weekShops, _weekFactories);
        set
        {
            _planned = value.Planned;
            _planHomes = value.Homes;
            _planShops = value.Shops;
            _planFactories = value.Factories;
            _weekHomes = value.WeekHomes;
            _weekShops = value.WeekShops;
            _weekFactories = value.WeekFactories;
            SimulationStarted |= value.Planned || value.Homes > 0 || value.Shops > 0 || value.Factories > 0 ||
                value.WeekHomes > 0 || value.WeekShops > 0 || value.WeekFactories > 0;
        }
    }

    /// <summary>The day of the current week, counting from 0.</summary>
    public int Day { get; internal set; }

    /// <summary>Real seconds elapsed in the current day.</summary>
    internal double DayProgressSeconds
    {
        get => _dayProgress;
        set => _dayProgress = value;
    }

    private double SecondsPerDay => Config.SecondsPerWeek(Speed) / Config.DaysPerWeek;

    public double ElapsedDays => (long)Week * Config.DaysPerWeek + Day + Math.Clamp(_dayProgress / SecondsPerDay, 0, 1);

    public int SupportedCells(ZoneType zone)
        => Demand.SupportedBuildings(Stats, Config, zone);

    private double WeeklyArrivalRate(ZoneType zone) => Demand.ExpectedArrivals(Stats, Config, zone,
        Config.FullRules ? Indicators.Attraction : 1,
        Config.FullRules ? Indicators.BusinessClimate : 1, Seasons.Travel(Season));

    public double ExpectedGrowthArrivals(ZoneType zone) => zone == ZoneType.Residential
        ? WeeklyArrivalRate(zone)
        : Math.Min(WeeklyArrivalRate(zone), Math.Max(0, SupportedCells(zone) - Stats.For(zone).Occupied));

    public ResidentialHousingPressure HousingPressure()
    {
        int residents = 0, homes = 0, capacity = 0, spare = 0, usable = 0;
        foreach (int cell in Map.ZoneCells(ZoneType.Residential).Where(Map.IsBuildingAnchor))
        {
            var point = Map.PosOf(cell);
            if (Map.BuildingAt(point.X, point.Y) is not { } type) continue;
            int population = Map.HouseholdLayer[cell].Total;
            residents += population;
            if (ConstructionAt(point) is not null) continue;
            homes++; capacity += type.Capacity;
            int room = Math.Max(0, type.Capacity - population);
            spare += room;
            if (room >= 3 && CityAnalysis.Operating(this, cell) &&
                (Settlement is null || Map.BuildingFootprintAt(point.X, point.Y).Cells()
                    .All(p => Settlement.AcceptsArrivals(this, p))))
                usable += room;
        }
        var pending = ResidentialConstruction.Values.Select(site => new PendingHomePressure(site.Anchor,
            Map.Content.Buildings[site.BuildingId].Capacity, site.Progress,
            Math.Max(0, site.Duration - site.Seconds), site.Blocked)).OrderBy(site => site.Anchor.Y)
            .ThenBy(site => site.Anchor.X).ToArray();
        return new(residents, homes, capacity, spare, usable, pending.Length, pending.Sum(site => site.Capacity),
            pending.Count(site => site.Blocked), _planned ? _planHomes : 0,
            ExpectedGrowthArrivals(ZoneType.Residential), Array.AsReadOnly(pending));
    }

    /// <summary>Fraction (0-1) of the current week that has elapsed.</summary>
    public double WeekProgress => Math.Clamp((Day + Math.Clamp(_dayProgress / SecondsPerDay, 0, 1)) / Config.DaysPerWeek, 0, 1);

    public int Year => Week / Config.WeeksPerYear +
        (Config.StartingYear ?? throw new InvalidOperationException("A running city must have a starting year."));

    public int WeekOfYear => Week % Config.WeeksPerYear + 1;

    /// <summary>Raised whenever anything the UI displays may have changed.</summary>
    public event Action? Changed;

    public RoadNetwork Network
    {
        get
        {
            // Connectivity only depends on roads and terrain, so weekly growth never recomputes it.
            if (_network is null || _networkVersion != _roadVersion)
            {
                _network = RoadNetwork.Compute(Map, Config.RoadServiceReach);
                _networkVersion = _roadVersion;
            }

            return _network;
        }
    }

    public CityStats Stats
    {
        get
        {
            if (_stats is null || _statsVersion != _version)
            {
                _stats = ComputeStats();
                _statsVersion = _version;
            }

            return _stats;
        }
    }

    public Demand Demand => Demand.Compute(Stats, Config,
        Config.FullRules ? Indicators.Attraction : 1,
        Config.FullRules ? Indicators.BusinessClimate : 1, Seasons.Travel(Season));

    public Budget Budget { get; } = new();

    public CityProfile Profile => _profile ??= CityProfile.For(Config.Scenario);

    /// <summary>True once the treasury is overdrawn: services run at half strength and nothing can be built.</summary>
    public bool Insolvent => Config.FullRules && Money < 0;

    /// <summary>Weeks left of a disease outbreak (0 when there is none).</summary>
    public int OutbreakWeeksLeft { get; internal set; }

    /// <summary>The season of the farming year (the year starts in midwinter).</summary>
    public Season Season => Seasons.Of(WeekOfYear, Config.WeeksPerYear);

    /// <summary>Weeks of the town's grain in store: the cushion between a poor harvest and starvation.</summary>
    public double GrainWeeks { get; internal set; } = 8;

    /// <summary>This year's crop against an ordinary one (1): below about 0.8 is a poor harvest.</summary>
    public double HarvestQuality { get; internal set; } = 1;

    /// <summary>Share of the town's grain need that went unmet last week, 0-1: above 0 people are going hungry.</summary>
    public double Hunger
    {
        get => GrainRequired ? _hunger : 0;
        internal set => _hunger = value;
    }
    private double _hunger;
    public bool GrainRequired => Config.FullRules && (Config.HallMaterialEconomy
        ? HallTier >= TierForPopulationGate(CityProgression.GrainUnlockPopulation)
        : Math.Max(HighestMilestone, Stats.Population) >= CityProgression.GrainUnlockPopulation);

    internal bool BuyingGrain { get; set; }

    /// <summary>The highest <see cref="TownRank"/> the town has held, so each promotion is announced once (-1 until first assessed).</summary>
    public int HighestRank { get; internal set; } = -1;

    /// <summary>Tribute left unpaid in earlier years, added to the next demand.</summary>
    public int TributeArrears { get; internal set; }

    /// <summary>The town's standing in the realm: see <see cref="Settlement"/>.</summary>
    public TownRank Rank => Config.FullRules ? Simulation.Settlement.RankOf(this) : TownRank.Hamlet;

    internal WeekTally Tally { get; } = new();

    /// <summary>Coverage of every area service, smog, and power and water supply. Recomputed when the city layout or budget changes.</summary>
    public CityServices Services
    {
        get
        {
            bool insolvent = Insolvent;
            if (_services is null || _servicesKey != _serviceVersion || _servicesInsolvent != insolvent)
            {
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                _services = CityServices.Compute(Map, Network, Config, k => Budget.Effective(k, insolvent),
                    Profile.WaterSupply, Profile.PowerDemand, ElapsedDays, _services, _residentialConstruction);
                ServiceComputeMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                _servicesKey = _serviceVersion;
                _servicesInsolvent = insolvent;
            }

            return _services;
        }
    }

    public double ServiceComputeMilliseconds { get; private set; }
    private int _serviceUnlockDefinitionCount = -1;
    private readonly int?[] _serviceUnlocks = new int?[ServiceKinds.Count];

    internal int? ServiceUnlockGate(ServiceKind kind)
    {
        var definitions = Map.Content.Buildings;
        if (_serviceUnlockDefinitionCount != definitions.Count)
        {
            Array.Clear(_serviceUnlocks);
            foreach (var building in definitions)
                if (building.PlayerPlaceable)
                {
                    int slot = (int)building.Service, population = CityProgression.RequiredPopulation(building);
                    _serviceUnlocks[slot] = Math.Min(_serviceUnlocks[slot] ?? int.MaxValue, population);
                }
            _serviceUnlockDefinitionCount = definitions.Count;
        }
        return _serviceUnlocks[(int)kind];
    }

    /// <summary>How the city is doing: happiness, jobs, crime, traffic and what is driving people in or out.</summary>
    public CityIndicators Indicators
    {
        get
        {
            if (_indicators is null || _indicatorsVersion != _version)
            {
                _indicators = CityAnalysis.Assess(this);
                _indicatorsVersion = _version;
            }

            return _indicators;
        }
    }

    public WeeklyFinance Finance
    {
        get
        {
            if (_finance is null || _financeVersion != _version)
            {
                _finance = ComputeFinance();
                _financeVersion = _version;
            }

            return _finance;
        }
    }

    /// <summary>The most recent things that happened to the city, oldest first.</summary>
    public IReadOnlyList<CityEvent> Events => _events;

    public event Action<CityEvent>? EventOccurred;

    internal void Report(CityEvent cityEvent)
    {
        _events.Add(cityEvent);
        if (_events.Count > 60)
        {
            _events.RemoveAt(0);
        }

        Tally.Events++;
        EventOccurred?.Invoke(cityEvent);
    }

    private WeeklyFinance ComputeFinance()
    {
        if (Config.HallMaterialEconomy) return new(0, 0, 0, 0);
        var stats = Stats;
        if (!Config.FullRules)
        {
            return new WeeklyFinance(stats.WeeklyIncome, 0, 0, 0);
        }

        var ind = Indicators;
        double education = 1 + 0.3 * ind.Education / 100;
        double staffing = 0.5 + 0.5 * ind.JobsFilled;
        double income = stats.ResidentialIncome * (0.5 + 0.5 * (1 - ind.Unemployment)) +
            (stats.CommercialIncome + stats.IndustrialIncome) * staffing * education * Simulation.Settlement.CharterDues(Rank);

        double services = 0;
        foreach (int i in Map.ServiceCells)
        {
            var type = Map.Content.Buildings[Map.BuildingLayer[i]];
            services += type.WeeklyUpkeep * Budget.Funding(type.Service);
        }

        double roads = 0;
        foreach (int i in Map.RoadCells)
        {
            if (Map.PlayerRoadLayer[i])
            {
                roads += Map.Content.Roads[Map.RoadTypeLayer[i]].WeeklyUpkeep;
            }
        }

        double bureaucracy = Config.AdministrationShare *
            Math.Clamp((stats.Population - 2_000) / (double)(Config.AdministrationFullAt - 2_000), 0, 1);
        return new WeeklyFinance(
            (int)Math.Round(income), (int)Math.Round(services), (int)Math.Round(roads * Budget.Roads),
            (int)Math.Round(Budget.Loan * Budget.LoanInterestPerWeek), (int)Math.Round(income * bureaucracy));
    }

    public void SetTax(ZoneType zone, double rate)
    {
        if (Config.HallMaterialEconomy) return;
        Taxes.Set(zone, Math.Clamp(double.IsFinite(rate) ? rate : 0.09, 0, 0.3));
        NotifyStateChanged();
    }

    /// <summary>Sets how much of its full cost a service is funded (0-1). Lower funding saves money and weakens the service.</summary>
    public void SetFunding(ServiceKind kind, double level)
    {
        if (Config.HallMaterialEconomy) return;
        if (kind.IsUtility())
        {
            return;
        }

        if (kind == ServiceKind.None)
        {
            Budget.Roads = level;
        }
        else
        {
            Budget.SetFunding(kind, level);
        }

        Notify(roadsChanged: false, mapChanged: false, servicesChanged: true);
    }

    public int MaxLoan => Math.Max(0, Config.FullRules ? Budget.LoanWeeksOfIncome * Finance.Income : 0);

    public ActionResult TakeLoan(int amount)
    {
        if (Config.HallMaterialEconomy) return ActionResult.Fail("There are no loans in the hall economy.");
        if (!Config.FullRules)
        {
            return ActionResult.Fail("Loans are not available in this game.");
        }

        int room = MaxLoan - Budget.Loan;
        if (amount <= 0 || amount > room)
        {
            return ActionResult.Fail(room <= 0
                ? "The bank will lend no more until the city earns more."
                : $"The bank will lend at most {Fmt.Money(room)} more.");
        }

        Budget.Loan += amount;
        Money += amount;
        Notify(roadsChanged: false, mapChanged: false);
        return ActionResult.Ok($"Borrowed {Fmt.Money(amount)}. Interest is {Budget.LoanInterestPerWeek:P1} a week.", amount);
    }

    public ActionResult RepayLoan(int amount)
    {
        amount = Math.Min(amount, Math.Min(Budget.Loan, Math.Max(0, Money)));
        if (amount <= 0)
        {
            return ActionResult.Fail(Budget.Loan == 0 ? "There is no loan to repay." : "There is no spare gold to repay with.");
        }

        Budget.Loan -= amount;
        Money -= amount;
        Notify(roadsChanged: false, mapChanged: false);
        return ActionResult.Ok($"Repaid {Fmt.Money(amount)}.", amount);
    }

    /// <summary>Increases whenever what the map looks like may have changed (not on every clock tick).</summary>
    public int MapVersion { get; private set; }
    public int AnalysisVersion => _version;

    /// <summary>
    /// Invalidates every cache and notifies listeners. Call this after changing the map directly;
    /// the player actions below use <see cref="Notify"/> to invalidate only what they affect.
    /// </summary>
    public void Touch()
    {
        Map.InvalidateTravel();
        Notify(roadsChanged: true);
    }

    internal void NotifyStateChanged() => Notify(roadsChanged: false, mapChanged: false);

    private void Notify(bool roadsChanged, bool mapChanged = true, bool servicesChanged = false)
    {
        _version++;
        if (roadsChanged)
        {
            _roadVersion++;
        }

        if (roadsChanged || servicesChanged)
        {
            _serviceVersion++;
        }

        if (mapChanged)
        {
            MapVersion++;
        }

        UpdateMilestones();
        Settlement?.EnsureFirstWave(this);
        Changed?.Invoke();
    }

    private void UpdateMilestones()
    {
        if (Config.HallMaterialEconomy) return;
        int population = Map.ZoneCells(ZoneType.Residential)
            .Where(i => Map.BuildingLayer[i] != 0).Sum(i => Map.HouseholdLayer[i].Total) +
            Map.ZoneRemovals.Where(r => r.Value.Zone == ZoneType.Residential).Sum(r => Map.HouseholdLayer[r.Key].Total);
        HighestPopulation = Math.Max(HighestPopulation, population);
        var reached = CityProgression.Milestones
            .Where(m => m.Population > HighestMilestone && m.Population <= population).ToArray();
        if (reached.Length > 0)
        {
            long grant = reached.Sum(milestone => (long)CityProgression.GoldBonus(this, milestone));
            Money = checked((int)Math.Min(int.MaxValue, Money + grant));
            HighestMilestone = reached[^1].Population;
            Report(new CityEvent(Week, EventKind.Milestone, CityProgression.Announcement(this, reached), [], Bad: false));
        }
    }

    // ---- Time -------------------------------------------------------------------------------------------------

    /// <summary>Advances real time. Days complete according to the current speed; does nothing while paused.</summary>
    public void Update(double elapsedSeconds)
    {
        if (Paused || Settlement?.HallDestroyed == true || !double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0)
        {
            return;
        }

        double seconds = Math.Min(elapsedSeconds, MaxSecondsPerUpdate);
        SimulationStarted = true;
        AdvanceResidentialConstruction(seconds * Config.SlowSecondsPerWeek / Config.SecondsPerWeek(Speed));
        long started = ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        if (ProfileUpdates)
        {
            LastPatrolAssignmentMilliseconds = LastDayUpdateMilliseconds = LastPathWearMilliseconds =
                LastPopulationWeekMilliseconds = LastWeekFinishMilliseconds = 0;
            LastHeroControllerMilliseconds = LastGarrisonUpdateMilliseconds = LastDefenderTargetingMilliseconds =
                LastMountedAttackMilliseconds = LastCommittedAttackMilliseconds = LastEnemyMovementMilliseconds =
                LastSiegeRepairMilliseconds = 0;
        }
        if (Hero is not null) AdvanceHeroWorld(seconds);
        else AdvanceSiege(seconds * Config.MediumSecondsPerWeek / Config.SecondsPerWeek(Speed));
        if (ProfileUpdates)
            LastSiegeUpdateMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if (Settlement?.HallDestroyed == true) return;
        _dayProgress += seconds;
        double length = SecondsPerDay;
        while (_dayProgress >= length)
        {
            _dayProgress -= length;
            started = ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            AdvanceDayCore();
            if (ProfileUpdates)
                LastDayUpdateMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            length = SecondsPerDay;
        }

        if (RemoveDezonedBuildings(ElapsedDays) > 0)
        {
            Notify(roadsChanged: false);
        }
    }

    /// <summary>Runs the rest of the current week (all seven days, from a fresh week): people move in, then taxes are collected.</summary>
    public WeekReport AdvanceWeek()
    {
        do
        {
            AdvanceDay();
        }
        while (Day != 0 && Settlement?.HallDestroyed != true);

        return LastReport!;
    }

    /// <summary>
    /// Runs one day. The week's growth is decided on its first day and spread over its days, so the city fills in a
    /// little at a time; on the last day taxes are collected and the week counter moves on.
    /// </summary>
    public void AdvanceDay()
    {
        if (Settlement?.HallDestroyed == true) return;
        AdvanceResidentialConstruction(Config.SlowSecondsPerWeek / Config.DaysPerWeek);
        AdvanceSiege(Config.MediumSecondsPerWeek / Config.DaysPerWeek);
        if (Settlement?.HallDestroyed != true) AdvanceDayCore();
    }

    private void AdvanceDayCore()
    {
        int navigation = Map.NavigationVersion;
        SimulationStarted = true;
        ClearSettlementReservations();
        if (!_planned)
        {
            PlanWeek();
        }

        int day = Day;
        if (Config.HallMaterialEconomy) AdvanceHallEconomy();
        int homes = Config.HallMaterialEconomy ? 0 : MoveIn(Share(_planHomes, day));
        if (homes > 0) Invalidate();

        int allowedC = SupportedCells(ZoneType.Commercial);
        int shops = Grow(ZoneType.Commercial, Share(_planShops, day), allowedC - Stats.Commercial.Occupied);
        if (shops > 0) Invalidate();

        int allowedI = SupportedCells(ZoneType.Industrial);
        int factories = Grow(ZoneType.Industrial, Share(_planFactories, day), allowedI - Stats.Industrial.Occupied);
        if (factories > 0) Invalidate();

        _weekHomes += homes;
        _weekShops += shops;
        _weekFactories += factories;
        long pathsStarted = ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        _ = TravelRoutes.AdvancePathWear(Map, out bool pathsChanged);
        if (ProfileUpdates)
            LastPathWearMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(pathsStarted).TotalMilliseconds;
        Invalidate(servicesChanged: true);
        Day++;
        int removed = RemoveDezonedBuildings((long)Week * Config.DaysPerWeek + Day);
        UpdateMilestones();

        if (Day < Config.DaysPerWeek)
        {
            // A day on which nothing moved in changes nothing anyone can see, so it does not wake the user interface
            // (the week bar has its own, cheaper, redraw).
            if (homes + shops + factories + removed > 0 || pathsChanged || Map.ServiceCells.Count > 0)
            {
                Notify(roadsChanged: false, mapChanged: Map.NavigationVersion != navigation || pathsChanged);
            }

            return;
        }

        if (Config.FullRules)
        {
            long populationStarted = ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            if (!Config.HallMaterialEconomy) PopulationEngine.RunWeek(this, Tally);
            else Harvest.RunWeek(this, Tally);
            if (ProfileUpdates)
                LastPopulationWeekMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(populationStarted).TotalMilliseconds;
            Invalidate(servicesChanged: true);
            if (!Config.HallMaterialEconomy) Simulation.Settlement.RunWeek(this);
        }

        long weekFinishStarted = ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        var finance = Finance;
        int income = finance.Income;
        bool wasInsolvent = Insolvent;
        Money += income - finance.Expenses;
        if (Insolvent && !wasInsolvent)
        {
            Report(new CityEvent(Week, EventKind.Finance,
                "The treasury is overdrawn. Services run at half strength and nothing can be built until you are back in credit.", []));
        }

        Week++;
        Day = 0;
        _planned = false;
        LastReport = new WeekReport(
            Week, income, _weekHomes, _weekShops, _weekFactories, finance.Expenses, Stats.Population,
            Tally.Births, Tally.Deaths, Tally.MovedIn, Tally.MovedOut, Tally.Events);
        _weekHomes = _weekShops = _weekFactories = 0;
        Tally.Reset();
        Notify(roadsChanged: false, mapChanged: Map.NavigationVersion != navigation || pathsChanged,
            servicesChanged: Config.FullRules);
        if (ProfileUpdates)
            LastWeekFinishMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(weekFinishStarted).TotalMilliseconds;
    }

    private int RemoveDezonedBuildings(double elapsedDays)
    {
        List<int>? due = null;
        foreach (var (index, removal) in Map.ZoneRemovals)
        {
            if (removal.RemoveAtDay <= elapsedDays)
            {
                (due ??= []).Add(index);
            }
        }

        if (due is null)
        {
            return 0;
        }

        foreach (int i in due)
        {
            var p = Map.PosOf(i);
            Map.SetBuilding(p.X, p.Y, null);
            Map.SetHousehold(p.X, p.Y, default);
        }

        Invalidate(servicesChanged: true);
        return due.Count;
    }

    /// <summary>Decides how many cells may fill this week, from the size of the city as the week begins.</summary>
    private void PlanWeek()
    {
        int Planned(ZoneType zone) => Config.FullRules
            ? StochasticRound(WeeklyArrivalRate(zone)) : (int)WeeklyArrivalRate(zone);
        _planHomes = Planned(ZoneType.Residential);
        _planShops = Planned(ZoneType.Commercial);
        _planFactories = Planned(ZoneType.Industrial);
        _planned = true;
    }

    internal int StochasticRound(double value)
    {
        int whole = (int)Math.Floor(Math.Max(0, value));
        return whole + (Rng.Chance(Math.Max(0, value) - whole) ? 1 : 0);
    }

    /// <summary>
    /// Full rules: families move in, first into homes with room (the more desirable the lane, the likelier) and then
    /// into newly built homes. Returns the number of families that arrived.
    /// </summary>
    private int MoveIn(int families)
    {
        if (families <= 0)
        {
            return 0;
        }

        var vacancies = new List<int>();
        foreach (int i in Map.ZoneCells(ZoneType.Residential))
        {
            byte id = Map.BuildingLayer[i];
            if (id != 0 && Map.IsBuildingAnchor(i) &&
                (Config.FullRules || Map.HouseholdLayer[i].IsEmpty) &&
                (Settlement is null || Map.BuildingFootprintAt(i % Map.Width, i / Map.Width).Cells()
                    .All(p => Settlement.AcceptsArrivals(this, p))) &&
                Map.Content.Buildings[id].Capacity - Map.HouseholdLayer[i].Total >= 3 && CityAnalysis.Operating(this, i))
            {
                vacancies.Add(i);
            }
        }

        vacancies.Sort();
        var roadRoutes = Map.RoadCount > 0 && vacancies.Count > 0 ? TravelRoutes.NearestRoad(Map) : null;
        var pools = SettlementPools(vacancies, roadRoutes is { } routes
            ? cell => TravelRoutes.RoadDistance(Map, Map.BuildingFootprintAt(cell % Map.Width, cell / Map.Width), routes)
            : null);
        int moved = 0;
        foreach (var pool in pools)
        {
            while (moved < families && pool.Count > 0)
            {
                int a = Rng.Next(pool.Count), b = Rng.Next(pool.Count);
                int pick = CityAnalysis.LandValue(this, pool[a]) >= CityAnalysis.LandValue(this, pool[b]) ? a : b;
                int cell = pool[pick];
                pool[pick] = pool[^1];
                pool.RemoveAt(pool.Count - 1);

                var home = Map.HouseholdLayer[cell];
                int room = Map.Content.Buildings[Map.BuildingLayer[cell]].Capacity - home.Total;
                var family = Config.FullRules ? Household.Migrant(Rng) : Household.Random(Rng);
                if (family.Total > room)
                {
                    family = family.Scaled((double)room / family.Total);
                }

                if (family.IsEmpty)
                {
                    continue;
                }

                Map.HouseholdLayer[cell] = home.Plus(family);
                Tally.MovedIn += family.Total;
                moved++;
            }
        }

        if (moved < families)
        {
            moved += Grow(ZoneType.Residential, families - moved, int.MaxValue);
        }

        return moved;
    }

    /// <summary>The part of a week''s total that falls on one day: the shares of all the days add up to the total.</summary>
    private int Share(int total, int day)
    {
        int days = Config.DaysPerWeek;
        return (int)((long)total * (day + 1) / days - (long)total * day / days);
    }

    /// <summary>The most cells that may fill this week: the base cap plus a share of what is already there.</summary>
    internal int WeeklyCap(int baseCap, int existing) =>
        baseCap + (int)Math.Ceiling(Math.Max(0, existing) * Math.Max(0, Config.GrowthRatePerWeek));

    private void Invalidate(bool servicesChanged = false)
    {
        _version++;
        if (servicesChanged) _serviceVersion++;
    }

    private static IReadOnlyList<List<int>> SettlementPools(List<int> candidates, Func<int, double>? distance) =>
        distance is null ? [candidates] :
            candidates.GroupBy(distance).OrderBy(group => group.Key).Select(group => group.ToList()).ToArray();

    /// <summary>Fills up to <paramref name="limit"/> (and <paramref name="room"/>) served, empty cells of a zone type.</summary>
    private int Grow(ZoneType zone, int limit, int room)
    {
        int count = Math.Min(limit, room);
        if (Settlement is not null) return GrowSettlement(zone, count);
        var building = GrowthBuildingType(zone);
        if (count <= 0 || building is null)
        {
            return 0;
        }

        var network = Network;
        var candidates = new List<int>();
        foreach (int i in Map.ZoneCells(zone))
        {
            if (Map.BuildingLayer[i] == 0 && network.IsServed(i) && !network.RoadOverlapsCell(i))
            {
                candidates.Add(i);
            }
        }

        // The zone index has no meaningful order; sorting keeps results identical for a given seed,
        // including after a save is loaded and the index is rebuilt.
        candidates.Sort();
        var roadRoutes = zone == ZoneType.Residential && Map.RoadCount > 0 && candidates.Count > 0
            ? TravelRoutes.NearestRoad(Map) : null;
        var pools = SettlementPools(candidates, roadRoutes is { } routes
            ? cell => TryPlot(Map.PosOf(cell), out var plot)
                ? TravelRoutes.RoadDistance(Map, plot, routes) : double.PositiveInfinity
            : null);

        int filled = 0;
        foreach (var pool in pools)
        {
            while (filled < count && pool.Count > 0)
            {
                int pick = Rng.Next(pool.Count);
                var p = Map.PosOf(pool[pick]);
                pool[pick] = pool[^1];
                pool.RemoveAt(pool.Count - 1);

                if (!TryPlot(p, out var footprint)) continue;
                // Roads accelerate settlement; a remote plot remains a valid place to live.
                if (!footprint.Cells().Any(cell => network.AccessRank(Map.Index(cell.X, cell.Y)) > 0) &&
                    !Rng.Chance(0.35)) continue;
                Map.SetBuildingFootprint(building, footprint);
                if (zone == ZoneType.Residential)
                {
                    BeginResidentialConstruction(footprint);
                }

                filled++;
            }
        }

        if (filled > 0) _serviceVersion++;
        return zone == ZoneType.Residential ? 0 : filled;

        bool TryPlot(Pos p, out CellRect footprint)
        {
            int variation = CellHash.Pick(p.X + 17, p.Y + 29, 100);
            int width = (variation >= 88 ? 2 : 1) * building.ModelScale;
            int height = (variation is >= 80 and < 88 or >= 96 ? 2 : 1) * building.ModelScale;
            footprint = new(p.X, p.Y, Math.Max(building.Width, width), Math.Max(building.Height, height));
            if (Available(footprint)) return true;
            footprint = new(p.X, p.Y, building.Width, building.Height);
            return Available(footprint);
        }

        bool Available(CellRect area) => area.Cells().All(cell => Map.InBounds(cell) &&
            Map.ZoneAt(cell.X, cell.Y) == zone && Map.BuildingAt(cell.X, cell.Y) is null &&
            Map.TerrainAt(cell.X, cell.Y).Buildable && !Map.HasRoad(cell.X, cell.Y) &&
            !network.RoadOverlapsCell(Map.Index(cell.X, cell.Y)));
    }

    // ---- Player actions ---------------------------------------------------------------------------------------

    /// <summary>The road type used when none is specified (the smallest and cheapest).</summary>
    public RoadType DefaultRoad => Map.Content.Roads.Default;

    /// <summary>
    /// What it costs to lay a road of the given type on a cell. Upgrading an existing smaller road costs only the
    /// difference between the two types.
    /// </summary>
    public int RoadCostAt(int x, int y, RoadType? type = null)
    {
        type ??= DefaultRoad;
        double terrain = Map.TerrainAt(x, y).BuildCostModifier;
        double existing = Map.RoadTypeAt(x, y)?.CostMultiplier ?? 0;
        return (int)Math.Round(Config.RoadCostPerCell * Math.Max(0, type.CostMultiplier - existing) * terrain);
    }

    public int BuildingCostAt(BuildingType type, int x, int y, int rotation = 0) =>
        Config.HallMaterialEconomy && IsSupplyBuilding(type.Name) ? type.Cost :
        (int)Math.Round(type.Cost * type.FootprintAt(x, y, rotation).Cells()
            .Average(p => Map.TerrainAt(p.X, p.Y).BuildCostModifier));

    public bool CanBuildOn(int x, int y) =>
        Map.InBounds(x, y) && !IsSettlementWall(x, y) && Map.TerrainAt(x, y).Buildable &&
        !Map.CaveReserved(CellRect.Single(new(x, y))) && Settlement?.CaveReserved(CellRect.Single(new(x, y))) != true &&
        !Map.Footbridges.Any(bridge => bridge.Cells().Contains(new Pos(x, y))) && !Map.HasRoad(x, y) &&
        Map.ZoneAt(x, y) == ZoneType.None && Map.BuildingAt(x, y) is null &&
        !Network.RoadOverlapsCell(Map.Index(x, y));

    public IReadOnlyList<CellRect> VacantPlots(ZoneType zone)
    {
        var type = GrowthBuildingType(zone);
        if (type is null) return [];
        if (Settlement is { } settlement) return SettlementSites(settlement.GrowthBounds(this), type);
        var claimed = new HashSet<int>();
        var plots = new List<CellRect>();
        var size = MinimumGrowthSize(zone);
        foreach (int index in Map.ZoneCells(zone).Order())
        {
            var area = new CellRect(index % Map.Width, index / Map.Width, size.Width, size.Height);
            if (!area.Cells().All(p => Map.InBounds(p) && Map.ZoneAt(p.X, p.Y) == zone &&
                Map.BuildingAt(p.X, p.Y) is null && !Map.HasRoad(p.X, p.Y) && Map.TerrainAt(p.X, p.Y).Buildable &&
                !Network.RoadOverlapsCell(Map.Index(p.X, p.Y)) && !claimed.Contains(Map.Index(p.X, p.Y))))
                continue;
            plots.Add(area);
            foreach (var p in area.Cells()) claimed.Add(Map.Index(p.X, p.Y));
        }
        return plots;
    }

    internal (int Width, int Height) MinimumGrowthSize(ZoneType zone)
    {
        var type = GrowthBuildingType(zone);
        return (type?.Width ?? 1, type?.Height ?? 1);
    }

    private BuildingType? GrowthBuildingType(ZoneType zone) =>
        zone == ZoneType.Residential && Config.StandardHousingPilot
            ? Map.Content.Buildings.Single(type => type.StandardHousePilot)
            : Map.Content.Buildings.ForZone(zone);

    /// <summary>A road can go on open, unbuilt ground, or replace a smaller road type (an upgrade); see <see cref="RoadRules"/>.</summary>
    public bool CanPlaceRoad(int x, int y, RoadType? type = null) => PlanRoad([new Pos(x, y)], type).Count == 1;

    public string? RoadUnlockError => !Config.RoadsAtFinalMilestone ? null : Config.HallMaterialEconomy
        ? HallTier < FinalHallTier ? $"Roads unlock at hall tier {FinalHallTier}." : null
        : HighestMilestone < CityProgression.Milestones[^1].Population
            ? $"Roads unlock at {CityProgression.Milestones[^1].Name} ({CityProgression.Milestones[^1].Population:N0} souls)."
            : null;

    /// <summary>The cells of a road stroke that can actually be laid, in order, under the rules of <see cref="RoadRules"/>.</summary>
    public List<Pos> PlanRoad(IEnumerable<Pos> cells, RoadType? type = null)
        => PlanRoad(cells, type, out _);

    public List<Pos> PlanRoad(IEnumerable<Pos> cells, RoadType? type, out string? error)
    {
        error = RoadUnlockError;
        if (error is not null) return [];
        type ??= DefaultRoad;
        var stroke = cells as IReadOnlyList<Pos> ?? cells.ToList();
        var plan = RoadRules.Plan(Map, stroke, type.Rank,
            (x, y) => (Map.TerrainAt(x, y).Buildable || Map.TerrainAt(x, y).Name == DefaultTerrains.WaterName) &&
                !RoadWallBlocked(x, y) && Map.ZoneAt(x, y) == ZoneType.None && Map.BuildingAt(x, y) is null);
        if (plan.Count == 0) return plan;
        if (stroke.Count > 1)
        {
            var direction = new System.Numerics.Vector2(stroke[^1].X - stroke[0].X, stroke[^1].Y - stroke[0].Y);
            if (direction.LengthSquared() > 0.000001f)
            {
                var normal = new System.Numerics.Vector2(-direction.Y, direction.X);
                float side = Math.Abs(direction.X) >= Math.Abs(direction.Y) ? Math.Sign(direction.X) : -Math.Sign(direction.Y);
                var offset = type.WidthCells % 2 == 0 ? System.Numerics.Vector2.Normalize(normal) * (side * 0.5f) :
                    System.Numerics.Vector2.Zero;
                if (stroke.Where(p => Map.InBounds(p) && !Map.HasRoad(p.X, p.Y)).Any(p =>
                    Network.HasParallelRoad(new System.Numerics.Vector2(p.X + 0.5f, p.Y + 0.5f) + offset,
                        direction, type.WidthCells)))
                {
                    error = "Roads cannot overlap or run alongside another road. Continue it, cross it, or join at an angle.";
                    return [];
                }
            }
        }
        if (stroke.Any(p => Map.InBounds(p) && !Map.TerrainAt(p.X, p.Y).Buildable))
        {
            var plannedCells = plan.ToHashSet();
            if (stroke.Any(p => !Map.InBounds(p) || !plannedCells.Contains(p) && !Map.HasRoad(p.X, p.Y)))
                return [];
        }

        var obstacles = new HashSet<Pos>();
        int reach = (int)Math.Ceiling(type.WidthCells / 2 + type.BendRadiusCells +
            RoadCurves.StraightenTolerance / RoadCurves.CellWidth + 1);
        foreach (var p in plan)
            for (int y = Math.Max(0, p.Y - reach); y <= Math.Min(Map.Height - 1, p.Y + reach); y++)
                for (int x = Math.Max(0, p.X - reach); x <= Math.Min(Map.Width - 1, p.X + reach); x++)
                    if (IsSettlementWall(x, y) || Map.BuildingAt(x, y) is not null || Map.ZoneAt(x, y) != ZoneType.None)
                        obstacles.Add(new(x, y));
        var planned = plan.ToDictionary(p => Map.Index(p.X, p.Y), _ => type);
        var bounds = plan.Aggregate(CellRect.Single(plan[0]),
            (area, p) => area.Union(CellRect.Single(p)));
        int left = Math.Max(0, bounds.X - reach), top = Math.Max(0, bounds.Y - reach);
        int right = Math.Min(Map.Width, bounds.X + bounds.Width + reach);
        int bottom = Math.Min(Map.Height, bounds.Y + bounds.Height + reach);
        bool checkGrade = new CellRect(left, top, right - left, bottom - top).Cells().Any(p =>
            !Map.TerrainAt(p.X, p.Y).Buildable || TerrainSprite.Elevation(Map, p.X, p.Y) != 0);
        if (!checkGrade && obstacles.Count == 0) return plan;
        var paths = RoadCurves.Extract(Map, (_, _) => false, planned)
            .Where(path => RoadCurves.Intersects(path, bounds, reach)).ToArray();
        if (checkGrade)
        {
            var surface = new RoadMeshLayout(Map, paths);
            foreach (var segment in plan.SelectMany(p => surface.AtCell(p.X, p.Y)).Distinct())
            {
                float length = System.Numerics.Vector2.Distance(segment.A, segment.B);
                int steps = Math.Max(1, (int)Math.Ceiling(length / .25f));
                var previous = segment.A;
                float previousHeight = surface.HeightAt(previous);
                for (int step = 1; step <= steps; step++)
                {
                    var point = System.Numerics.Vector2.Lerp(segment.A, segment.B, step / (float)steps);
                    float height = surface.HeightAt(point);
                    if (Math.Abs(height - previousHeight) >
                        RoadRules.MaximumGrade * System.Numerics.Vector2.Distance(previous, point) + .00001f)
                    {
                        float grade = Math.Abs(height - previousHeight) /
                            System.Numerics.Vector2.Distance(previous, point);
                        error = $"Road grade exceeds {RoadRules.MaximumGrade * 100:0}% " +
                            $"({grade * 100:0}% near {point.X:0.#},{point.Y:0.#}). Choose a gentler route.";
                        return [];
                    }
                    previous = point;
                    previousHeight = height;
                }
            }
        }
        if (obstacles.Count == 0) return plan;
        var geometry = new RoadGeometry(Map, paths);
        // Do not disturb legacy overlaps, but a new road or widening must not consume an occupied plot.
        return obstacles.Any(p => geometry.OverlapsCell(p.X, p.Y) &&
            !Network.RoadOverlapsCell(Map.Index(p.X, p.Y))) ? [] : plan;
    }

    public Quote QuoteRoad(CellRect area, RoadType? type = null) => QuoteRoad(area.Cells(), type);

    public Quote QuoteRoad(IEnumerable<Pos> cells, RoadType? type = null)
    {
        var area = cells as IReadOnlyCollection<Pos> ?? cells.ToList();
        var plan = PlanRoad(area, type);
        return QuotePlannedRoad(area, plan, type);
    }

    internal Quote QuotePlannedRoad(IReadOnlyCollection<Pos> area, IReadOnlyCollection<Pos> plan, RoadType? type)
    {
        int total = 0;
        foreach (var p in plan)
        {
            total += RoadCostAt(p.X, p.Y, type);
        }

        int inBounds = area.Count(Map.InBounds);
        return PricePlacement(plan.Count, total, inBounds - plan.Count, stoneHeavy: type is { Rank: > 1 });
    }

    /// <summary>Open ground, and for a pump, the shore.</summary>
    public bool CanPlaceBuilding(BuildingType type, int x, int y, int rotation = 0)
    {
        var footprint = type.FootprintAt(x, y, rotation);
        return (!Config.HallMaterialEconomy || type.Zone != ZoneType.Residential) &&
            (!Config.HallMaterialEconomy || type.Name != "Quarry" || QuarrySiteValid(footprint)) &&
            CityProgression.IsUnlocked(this, type) &&
            !HeroOccupies(footprint) && !HallStepsReserved(footprint) &&
            (SettlementState.RosterCapacity(type) == 0 || Settlement?.GarrisonPlacementError(this, type, footprint) is null && Settlement is not null) &&
            footprint.Cells().All(p => CanBuildOn(p.X, p.Y)) &&
            (!type.RequiresWaterNearby || footprint.Cells().Any(p => Map.NearWater(p.X, p.Y, 1)));
    }

    public string? BuildingPlacementError(BuildingType type, int x, int y, int rotation = 0)
    {
        if (!type.PlayerPlaceable)
        {
            return $"{type.Name} cannot be placed by the player.";
        }
        if (type.DebugOnly && !DebugToolsAvailable) return $"{type.Name} is available only in Debug builds.";
        if (Config.HallMaterialEconomy && type.Zone == ZoneType.Residential)
            return "The hall supports the workforce; homes cannot be built.";
        if (!CityProgression.IsUnlocked(this, type))
        {
            return $"{type.Name}: {CityProgression.BuildingLock(this, type)}";
        }

        var footprint = type.FootprintAt(x, y, rotation);
        if (HeroOccupies(footprint)) return "Move the founder clear of this building plot first.";
        if (HallStepsReserved(footprint)) return "Keep the hall steps and founder's rally approach clear.";
        if (Map.CaveReserved(footprint) || Settlement?.CaveReserved(footprint) == true)
            return "Keep the cave mouth and its approach corridor clear of buildings.";
        if (footprint.Cells().Any(p => !Map.InBounds(p)))
        {
            return $"Move the {type.Name} fully inside the map.";
        }
        if (SettlementState.RosterCapacity(type) > 0)
        {
            if (Settlement is null) return "Found a bailey before placing a garrison.";
            if (Settlement.GarrisonPlacementError(this, type, footprint) is { } garrisonError) return garrisonError;
        }
        if (footprint.Cells().Any(p => !Map.TerrainAt(p.X, p.Y).Buildable))
        {
            return $"{type.Name} needs buildable ground.";
        }
        if (footprint.Cells().Any(p => Map.HasRoad(p.X, p.Y)))
        {
            return $"A road blocks the {type.Name}; choose open ground.";
        }
        if (footprint.Cells().Any(p => Network.RoadOverlapsCell(Map.Index(p.X, p.Y))))
        {
            return $"An angled road crosses part of the {type.Name}'s footprint; choose whole, clear cells.";
        }
        if (footprint.Cells().Any(p => Map.ZoneAt(p.X, p.Y) != ZoneType.None))
        {
            return $"A zone blocks the {type.Name}; dezone it or choose open ground.";
        }
        if (footprint.Cells().Any(p => Map.BuildingAt(p.X, p.Y) is not null))
        {
            return $"Another building blocks the {type.Name}; choose open ground.";
        }
        if (type.RequiresWaterNearby && !footprint.Cells().Any(p => Map.NearWater(p.X, p.Y, 1)))
        {
            return $"{type.Name} must be placed beside water.";
        }
        if (Config.HallMaterialEconomy && type.Name == "Quarry" && !QuarrySiteValid(footprint))
            return "A Quarry needs mineable hills within 24 cells.";
        if (Config.HallMaterialEconomy)
            return CheckSpend(QuoteBuilding(type, footprint, rotation), type.Name)?.Message;
        if (Money <= 0)
        {
            return Config.FullRules
                ? "You are out of gold: borrow from the moneylenders or wait for the tithes before building."
                : "You are out of gold: no more buildings can be placed.";
        }

        int cost = BuildingCostAt(type, x, y, rotation);
        return cost > Money
            ? $"Not enough gold: {type.Name} costs {Fmt.Money(cost)} but you have {Fmt.Money(Money)}."
            : null;
    }

    public string? BuildingPlacementWarning(BuildingType type, CellRect area)
    {
        if (!Config.FullRules || type.Service == ServiceKind.None ||
            area.Cells().Any(p => Map.InBounds(p) && Network.IsServed(Map.Index(p.X, p.Y))))
        {
            return null;
        }

        return $"{type.Name} cannot be reached over land; water crossings need a bridge.";
    }

    public CellRect BuildingPlacementArea(BuildingType type, CellRect area, int rotation = 0)
    {
        var footprint = type.FootprintAt(area.X, area.Y, rotation);
        return new(area.X, area.Y, Math.Max(area.Width, footprint.Width), Math.Max(area.Height, footprint.Height));
    }

    public IReadOnlyList<CellRect> PlanBuildings(BuildingType type, CellRect area, int rotation = 0)
    {
        area = BuildingPlacementArea(type, area, rotation);
        var footprint = type.FootprintAt(area.X, area.Y, rotation);
        var plan = new List<CellRect>();
        for (int y = area.Y; y + footprint.Height - 1 <= area.Bottom; y += footprint.Height)
            for (int x = area.X; x + footprint.Width - 1 <= area.Right; x += footprint.Width)
                if (CanPlaceBuilding(type, x, y, rotation)) plan.Add(type.FootprintAt(x, y, rotation));
        return plan;
    }

    public Quote QuoteBuilding(BuildingType type, CellRect area, int rotation = 0)
    {
        var plan = PlanBuildings(type, area, rotation);
        int cells = plan.Sum(p => p.Area);
        return PricePlacement(cells, plan.Sum(p => BuildingCostAt(type, p.X, p.Y, rotation)),
            BuildingPlacementArea(type, area, rotation).Cells().Count(Map.InBounds) - cells);
    }

    private Quote QuoteCells(CellRect area, Func<int, int, bool> valid, Func<int, int, int> cost) =>
        QuoteCells(area.Cells(), valid, cost);

    private Quote QuoteCells(IEnumerable<Pos> area, Func<int, int, bool> valid, Func<int, int, int> cost)
    {
        int cells = 0, total = 0, skipped = 0;
        foreach (var p in area)
        {
            if (!Map.InBounds(p))
            {
                continue;
            }

            if (valid(p.X, p.Y))
            {
                cells++;
                total += cost(p.X, p.Y);
            }
            else
            {
                skipped++;
            }
        }

        return new Quote(cells, total, skipped);
    }

    public ActionResult BuildRoad(CellRect area, RoadType? type = null) => BuildRoad(area.Cells(), type);

    public string? RoadTemplatePlacementError(RoadTemplate template, Pos origin)
    {
        if (RoadUnlockError is { } locked) return locked;
        var area = new CellRect(origin.X, origin.Y, template.Width, template.Height);
        if (area.Cells().Any(p => !Map.InBounds(p)))
            return $"{template.Name} needs a complete {template.Width}x{template.Height} plot inside the map.";
        if (area.Cells().Any(p => !Map.TerrainAt(p.X, p.Y).Buildable))
            return $"{template.Name} needs dry land, including its grassy center.";
        if (area.Cells().Any(p => Map.BuildingAt(p.X, p.Y) is not null || Map.ZoneAt(p.X, p.Y) != ZoneType.None))
            return $"Clear buildings and zoning from the {template.Width}x{template.Height} traffic-circle plot first.";
        if (Enumerable.Range(1, template.Width - 2).Any(dx => Enumerable.Range(1, template.Height - 2)
            .Any(dy => Map.HasRoad(origin.X + dx, origin.Y + dy))))
            return $"{template.Name} needs an open grassy center; remove roads inside the ring first.";
        PlanRoad(template.Cells(origin), Map.Content.Roads.Get(template.RoadName), out var gradeError);
        return gradeError;
    }

    public Quote QuoteRoadTemplate(RoadTemplate template, Pos origin) =>
        RoadTemplatePlacementError(template, origin) is null
            ? QuoteRoad(template.Cells(origin), Map.Content.Roads.Get(template.RoadName))
            : new(0, 0, template.Offsets.Count);

    public ActionResult BuildRoadTemplate(RoadTemplate template, Pos origin)
    {
        if (RoadTemplatePlacementError(template, origin) is { } error) return ActionResult.Fail(error);
        var road = Map.Content.Roads.Get(template.RoadName);
        var cells = template.Cells(origin);
        var quote = QuoteRoad(cells, road);
        if (CheckSpend(quote, template.Name.ToLowerInvariant()) is { } failure) return failure;
        foreach (var p in PlanRoad(cells, road))
        {
            Map.SetFeature(p.X, p.Y, null);
            Map.SetRoad(p.X, p.Y, road, playerBuilt: true);
        }
        for (int dy = 1; dy < template.Height - 1; dy++)
            for (int dx = 1; dx < template.Width - 1; dx++) Map.SetFeature(origin.X + dx, origin.Y + dy, null);
        SpendPlacement(quote);
        Notify(roadsChanged: true);
        return ActionResult.Ok($"Built {template.Name} for {PlacementPrice(quote)}.", quote.Cost, quote.Cells);
    }

    /// <summary>Builds a road over any set of cells, such as a line at an angle.</summary>
    public ActionResult BuildRoad(IEnumerable<Pos> cells, RoadType? type = null)
    {
        var area = cells.ToList();
        type ??= DefaultRoad;
        if (!type.PlayerPlaceable)
        {
            return ActionResult.Fail($"{type.Name} cannot be built by the player.");
        }

        var plan = PlanRoad(area, type, out var error);
        if (error is not null) return ActionResult.Fail(error);
        if (area.Any(p => Map.InBounds(p) && !Map.TerrainAt(p.X, p.Y).Buildable))
        {
            var planned = plan.ToHashSet();
            foreach (var p in area)
                if (!Map.InBounds(p) || !planned.Contains(p) && !Map.HasRoad(p.X, p.Y))
                    return ActionResult.Fail($"Bridge crossing blocked at ({p.X},{p.Y}); choose a clear continuous route between the banks.");
        }
        var quote = QuotePlannedRoad(area, plan, type);
        var check = CheckSpend(quote, type.Name.ToLowerInvariant());
        if (check is not null)
        {
            return check;
        }

        foreach (var p in plan)
        {
            Map.SetFeature(p.X, p.Y, null);
            Map.SetRoad(p.X, p.Y, type, playerBuilt: true);
        }

        SpendPlacement(quote);
        Notify(roadsChanged: true);
        return ActionResult.Ok($"Built {quote.Cells} {type.Name.ToLowerInvariant()} cell(s) for {PlacementPrice(quote)}." + SkippedNote(quote), quote.Cost, quote.Cells);
    }

    public ActionResult PlaceBuilding(BuildingType type, CellRect area, int rotation = 0)
    {
        if (Config.HallMaterialEconomy && type.Zone == ZoneType.Residential)
            return ActionResult.Fail("The hall supports the workforce; homes cannot be built.");
        if (Config.HallMaterialEconomy && type.Name == "Motte and Bailey")
            return ActionResult.Fail("Use the founding tool to establish the hall and enclosure.");
        if (!type.PlayerPlaceable)
        {
            return ActionResult.Fail($"{type.Name} cannot be placed by the player.");
        }
        if (type.DebugOnly && !DebugToolsAvailable)
            return ActionResult.Fail($"{type.Name} is available only in Debug builds.");

        if (!CityProgression.IsUnlocked(this, type))
        {
            return ActionResult.Fail($"{type.Name}: {CityProgression.BuildingLock(this, type)}");
        }
        if (Config.HallMaterialEconomy && type.Name == "Quarry" && !QuarrySiteValid(type.FootprintAt(area.X, area.Y, rotation)))
            return ActionResult.Fail("A Quarry needs mineable hills within 24 cells.");

        var quote = QuoteBuilding(type, area, rotation);
        var check = CheckSpend(quote, type.Name.ToLowerInvariant());
        if (check is not null)
        {
            return check;
        }

        var plan = PlanBuildings(type, area, rotation);
        foreach (var footprint in plan)
        {
            Map.SetBuildingFootprint(type, footprint);
            if (rotation != 0) Map.BuildingRotations[Map.Index(footprint.X, footprint.Y)] = rotation;
            if (type.IsService)
                Map.BuildingEstablishedDays[Map.Index(footprint.X, footprint.Y)] = ElapsedDays;
        }

        SpendPlacement(quote);
        Notify(roadsChanged: false, servicesChanged: true);
        return ActionResult.Ok($"Built {plan.Count} {type.Name}(s), occupying {quote.Cells} cells, for {PlacementPrice(quote)}." + SkippedNote(quote), quote.Cost, quote.Cells);
    }

    private ActionResult? CheckSpend(Quote quote, string what)
    {
        if (Config.HallMaterialEconomy)
        {
            if (quote.Cells == 0) return ActionResult.Fail($"Nothing to build: no valid cells for {what}.");
            if (Config.ManualStarterUtilities && HallTier == 0 && what != "Founding")
                return ActionResult.Fail("Found the hall before spending the starting stockpile.");
            bool reserve = Settlement is not null || what == "Founding";
            return (reserve ? AvailableForConstruction(quote.MaterialCost, what) : Stockpile.Covers(quote.MaterialCost))
                ? null
                : ActionResult.Fail($"{what} requires {quote.MaterialCost}; stockpile has {Stockpile}." +
                    (reserve ? $" Starter buildings reserve {StarterReserve(what)}." : ""));
        }
        if (Money <= 0)
        {
            return ActionResult.Fail(Config.FullRules ? "You are out of gold: borrow from the moneylenders or wait for the tithes before building." : "You are out of gold: no more roads or buildings can be placed.");
        }

        if (quote.Cells == 0)
        {
            return ActionResult.Fail($"Nothing to build: no valid cells for a {what} in the selection (water, roads, zones and buildings are skipped).");
        }

        if (quote.Cost > Money)
        {
            return ActionResult.Fail($"Not enough gold: {quote.Cells} {what} cell(s) cost {Fmt.Money(quote.Cost)} but you have {Fmt.Money(Money)}.");
        }

        return null;
    }

    private static string SkippedNote(Quote quote) => quote.Skipped > 0 ? $" ({quote.Skipped} blocked cell(s) skipped.)" : string.Empty;

    /// <summary>Designates cells for a zone type. Free. Occupied cells of a different zone type must be demolished first.</summary>
    public ActionResult Designate(CellRect area, ZoneType zone)
    {
        if (Config.HallMaterialEconomy && zone == ZoneType.Residential)
            return ActionResult.Fail("The hall supports the workforce; residential zoning is disabled.");
        if (zone == ZoneType.None)
        {
            return Dezone(area);
        }

        var info = Zones.Get(zone);
        int changed = 0, skipped = 0;
        var targets = new HashSet<Pos>(area.Cells());
        foreach (var p in area.Cells().Where(Map.InBounds))
            if (Map.ZoneRemovalAt(p.X, p.Y) is { } pending && pending.Zone == zone)
                targets.UnionWith(Map.BuildingFootprintAt(p.X, p.Y).Cells());
        foreach (var p in targets)
        {
            if (!Map.InBounds(p))
            {
                continue;
            }

            if (Map.ZoneAt(p.X, p.Y) == zone)
            {
                continue;
            }

            bool restoring = Map.ZoneRemovalAt(p.X, p.Y) is { } removal && removal.Zone == zone;
            bool allowed = !IsSettlementWall(p.X, p.Y) && (Settlement is null || Settlement.ContainsInterior(p)) &&
                Map.TerrainAt(p.X, p.Y).Buildable && !Map.HasRoad(p.X, p.Y) &&
                (Map.BuildingAt(p.X, p.Y) is null || restoring);
            if (!allowed)
            {
                skipped++;
            }
            else
            {
                Map.SetFeature(p.X, p.Y, null);
                Map.SetZone(p.X, p.Y, zone);
                changed++;
            }
        }

        if (changed == 0)
        {
            return ActionResult.Fail($"No cells could be designated {info.Name}: water, roads and buildings are skipped.");
        }

        Notify(roadsChanged: false, servicesChanged: true);
        string note = skipped > 0 ? $" ({skipped} blocked cell(s) skipped.)" : string.Empty;
        return ActionResult.Ok($"Designated {changed} {info.Name} cell(s).{note}", 0, changed);
    }

    /// <summary>Removes zone designations immediately; occupied buildings remain for two to three game weeks.</summary>
    public ActionResult Dezone(CellRect area)
    {
        int changed = 0, scheduled = 0;
        var dates = new Dictionary<int, double>();
        foreach (var p in DemolitionCells(area.Cells()).OrderBy(p => Map.Index(p.X, p.Y)))
        {
            if (!Map.InBounds(p) || Map.ZoneAt(p.X, p.Y) == ZoneType.None)
            {
                continue;
            }

            var zone = Map.ZoneAt(p.X, p.Y);
            Map.SetZone(p.X, p.Y, ZoneType.None);
            if (Map.BuildingAt(p.X, p.Y) is not null)
            {
                int anchor = Map.BuildingAnchor(Map.Index(p.X, p.Y));
                if (!dates.TryGetValue(anchor, out double due))
                {
                    due = ElapsedDays + Rng.Next(2 * Config.DaysPerWeek, 3 * Config.DaysPerWeek + 1);
                    dates.Add(anchor, due);
                    scheduled++;
                }
                Map.ZoneRemovals[Map.Index(p.X, p.Y)] = new(zone, due);
            }

            changed++;
        }

        if (changed == 0)
        {
            return ActionResult.Fail("No zones to remove here.");
        }

        Notify(roadsChanged: false, servicesChanged: true);
        string note = scheduled > 0 ? $" {scheduled} building(s) will be removed in 2-3 game weeks unless their original zone is restored." : "";
        return ActionResult.Ok($"Dezoned {changed} cell(s).{note}", 0, changed);
    }

    /// <summary>Clears roads, zones, buildings and natural features. Free, no refunds.</summary>
    public IReadOnlySet<Pos> DemolitionCells(IEnumerable<Pos> cells)
    {
        var targets = new HashSet<Pos>();
        foreach (var p in cells.Where(p => Map.InBounds(p) && !IsSettlementWall(p.X, p.Y)))
            foreach (var cell in Map.BuildingFootprintAt(p.X, p.Y).Cells()) targets.Add(cell);
        return targets;
    }

    public ActionResult Demolish(CellRect area) => Demolish(area.Cells());

    public ActionResult Demolish(IEnumerable<Pos> cells)
    {
        var targets = DemolitionCells(cells);
        if (Config.HallMaterialEconomy)
        {
            if (targets.Any(p => Map.BuildingAt(p.X, p.Y)?.Name == "Motte and Bailey"))
                return ActionResult.Fail("The founding hall cannot be demolished.");
            var removing = targets.Select(p => Map.Index(p.X, p.Y)).ToHashSet();
            var reserve = StarterReserve();
            foreach (var building in Map.Content.Buildings.Where(b => IsSupplyBuilding(b.Name)))
            {
                var sites = SupplyBuildings(building.Name).ToArray();
                if (sites.Length == 0 || !sites.All(removing.Contains)) continue;
                var cost = PricePlacement(1, building.Cost, 0).MaterialCost;
                reserve = new(reserve.Wood + cost.Wood, reserve.Stone + cost.Stone);
            }
            if (!Stockpile.Covers(reserve) && targets.Any(p => Map.BuildingAt(p.X, p.Y) is { } b && IsSupplyBuilding(b.Name)))
                return ActionResult.Fail($"Keep enough materials to rebuild essential supply buildings ({reserve}).");
        }
        int changed = 0;
        bool roadsRemoved = false;
        // Count first: clearing any part of a service building removes its entire footprint.
        foreach (var p in targets)
        {
            bool hadRoad = Map.HasRoad(p.X, p.Y);
            bool something = hadRoad || Map.ZoneAt(p.X, p.Y) != ZoneType.None ||
                             Map.BuildingAt(p.X, p.Y) is not null || Map.FeatureAt(p.X, p.Y) is not null ||
                             Map.PathWearAt(p.X, p.Y) > 0;
            if (something)
            {
                roadsRemoved |= hadRoad;
                changed++;
            }
        }

        if (changed == 0)
        {
            return ActionResult.Fail("Nothing to demolish here.");
        }

        foreach (var p in targets) Map.ClearCell(p.X, p.Y);
        AdvanceResidentialConstruction(0);
        Notify(roadsChanged: roadsRemoved, servicesChanged: true);
        return ActionResult.Ok($"Demolished {changed} cell(s).", 0, changed);
    }

    // ---- Statistics -------------------------------------------------------------------------------------------

    /// <summary>
    /// What a lord and a market add to the tithe a cell pays: land under a castle's garrison pays up to a sixth more, and
    /// market stalls and workshops near a market cross or guildhall pay tolls and dues on a bigger trade.
    /// </summary>
    private double TitheFactor(CityServices services, ZoneType zone, int i)
    {
        if (!Config.FullRules)
        {
            return 1;
        }

        double factor = 1 + 0.15 * services.Coverage(ServiceKind.Defence, i) / 100.0;
        return zone == ZoneType.Residential ? factor : factor * (1 + 0.25 * services.Coverage(ServiceKind.Trade, i) / 100.0);
    }

    private CityStats ComputeStats()
    {
        var network = Network;
        var services = Services;
        int adults = 0, children = 0, seniors = 0, households = 0, vacant = 0;
        Span<int> zoned = stackalloc int[4];
        Span<int> filled = stackalloc int[4];
        Span<int> served = stackalloc int[4];
        Span<int> awaitingRemoval = stackalloc int[4];
        Span<double> value = stackalloc double[4];

        // Visit only zone indexes and the sparse removal queue, not the whole map.
        foreach (var zone in Zones.Placeable)
        {
            int z = (int)zone;
            foreach (int i in Map.ZoneCells(zone))
            {
                if (Map.BuildingLayer[i] != 0 && !Map.IsBuildingAnchor(i)) continue;
                zoned[z]++;
                if (network.IsServed(i))
                {
                    served[z]++;
                }

                byte id = Map.BuildingLayer[i];
                if (id != 0 && ConstructionAt(Map.PosOf(i)) is null)
                {
                    filled[z]++;
                    if (services.IsPowered(Map, i) && services.IsWatered(Map, i))
                    {
                        value[z] += Map.Content.Buildings[id].ValueMultiplier * TitheFactor(services, zone, i);
                    }

                    if (zone == ZoneType.Residential)
                    {
                        var h = Map.HouseholdLayer[i];
                        adults += h.Adults;
                        children += h.Children;
                        seniors += h.Seniors;
                        if (h.IsEmpty)
                        {
                            vacant++;
                        }
                        else
                        {
                            households++;
                        }
                    }
                }
            }
        }

        foreach (var (i, removal) in Map.ZoneRemovals)
        {
            if (!Map.IsBuildingAnchor(i)) continue;
            if (ConstructionAt(Map.PosOf(i)) is not null) continue;
            awaitingRemoval[(int)removal.Zone]++;
            value[(int)removal.Zone] += Map.Content.Buildings[Map.BuildingLayer[i]].ValueMultiplier;
            if (removal.Zone == ZoneType.Residential)
            {
                var h = Map.HouseholdLayer[i];
                adults += h.Adults;
                children += h.Children;
                seniors += h.Seniors;
                households++;
            }
        }

        Span<double> income = stackalloc double[4];
        double total = 0;
        foreach (var zone in Zones.Placeable)
        {
            income[(int)zone] = value[(int)zone] * Zones.Get(zone).WeeklyValue * Taxes.Get(zone);
            total += income[(int)zone];
        }

        if (Config.HallMaterialEconomy)
        {
            adults = Workers;
            total = 0;
            income.Clear();
        }
        return new CityStats(
            adults + children + seniors, adults, children, seniors, households,
            Count(ZoneType.Residential, zoned, filled, served, awaitingRemoval),
            Count(ZoneType.Commercial, zoned, filled, served, awaitingRemoval),
            Count(ZoneType.Industrial, zoned, filled, served, awaitingRemoval),
            Map.RoadCount, network.ConnectedRoadCount, (int)Math.Round(total, MidpointRounding.AwayFromZero),
            vacant, income[(int)ZoneType.Residential], income[(int)ZoneType.Commercial], income[(int)ZoneType.Industrial]);

        static ZoneCount Count(
            ZoneType zone,
            ReadOnlySpan<int> zoned,
            ReadOnlySpan<int> filled,
            ReadOnlySpan<int> served,
            ReadOnlySpan<int> awaitingRemoval)
        {
            int index = (int)zone;
            return new ZoneCount(zoned[index], filled[index], served[index], awaitingRemoval[index]);
        }

    }
}
