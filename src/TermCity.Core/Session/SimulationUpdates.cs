using TermCity.Core.Simulation;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Session;

public sealed class BackgroundSimulationException(Exception error)
    : InvalidOperationException("Background simulation update failed; the game has been paused.", error);

public sealed partial class GameSession
{
    private readonly record struct SimulationEpoch(int Analysis, int Navigation, int Paths, int Terrain, ulong Random,
        int Week, int Day, double Progress, int Money, int Yards, int Siege, long HeroTick, bool HeroDirect);
    private sealed record SimulationWork(CityGame Source, SimulationEpoch Epoch, Task<SimulationResult> Task);
    private readonly Queue<SimulationSlice> _simulationSlices = [];
    private SimulationWork? _simulationWork;
    private SimulationWorker? _simulationWorker;
    private CityGame? _responsiveGame;
    private SimulationEpoch? _publishedEpoch;
    private bool _simulationFailure;
    private bool _stoppingForQuit;
    private (GameMap Map, RoadMeshLayout Roads, CellRect View, int Navigation, int Terrain)? _presentationKey;
    private PathSceneRequest? _capturedPresentation;
    private readonly List<string> _simulationResetReasons = [];
    private string? _pendingResetReason;

    public bool BackgroundSimulationPending => _simulationWork is not null;
    public bool SimulationPreparationReady => ReferenceEquals(_responsiveGame, Game) &&
        _simulationWork is null && _publishedEpoch == Epoch(Game);
    public double PendingSimulationSeconds { get; private set; }
    public double LastBackgroundSimulationMilliseconds { get; private set; }
    public int RetriedSimulationUpdates { get; private set; }
    public int ReusedStaleSimulationPreparations { get; private set; }
    public int SimulationStateCaptures { get; private set; }
    public string? LastSimulationResetReason { get; private set; }
    public IReadOnlyList<string> SimulationResetReasons => _simulationResetReasons.AsReadOnly();
    public int CombatOnlyPublications { get; private set; }
    public int SimulationPathPreparations { get; private set; }
    public double SimulationPublicationMilliseconds { get; private set; }
    public double SimulationCaptureMilliseconds { get; private set; }
    public bool SimulationMapPublished { get; private set; }
    public bool SimulationCompleted { get; private set; }
    public SimulationTimings LastSimulationTimings { get; private set; }

    public void UpdateResponsive(double elapsedSeconds, PathSceneRequest? presentation = null)
    {
        ValidateUpdateSeconds(elapsedSeconds);
        _heroPresentationUpdateStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_stoppingForQuit) return;
        SimulationPublicationMilliseconds = SimulationCaptureMilliseconds = 0;
        SimulationMapPublished = SimulationCompleted = false;
        PollSimulationPresentation();
        if (!ReferenceEquals(_responsiveGame, Game))
        {
            _simulationSlices.Clear();
            PendingSimulationSeconds = 0;
            _responsiveGame = Game;
            _publishedEpoch = null;
            _presentationKey = null;
            _capturedPresentation = null;
            _simulationFailure = false;
            _pendingResetReason = "world binding";
        }
        if (_simulationFailure && Game.Paused)
        {
            FinishUpdate(elapsedSeconds);
            return;
        }
        _simulationFailure = false;
        if (!ClockSuspended && elapsedSeconds > 0)
        {
            double seconds = Math.Min(elapsedSeconds, CityGame.MaxSecondsPerUpdate);
            _simulationSlices.Enqueue(Game.Hero is not null ? HeroSlice(seconds) : new(seconds, Game.Speed));
            PendingSimulationSeconds += seconds;
        }
        if (_simulationWork is { Task.IsCompleted: true } work)
        {
            _simulationWork = null;
            if (work.Task.IsFaulted)
            {
                _simulationFailure = true;
                _publishedEpoch = null;
                _simulationWorker = null;
                Game.Paused = true;
                throw new BackgroundSimulationException(work.Task.Exception!);
            }
            var result = work.Task.GetAwaiter().GetResult();
            SimulationCompleted = true;
            LastBackgroundSimulationMilliseconds = result.Milliseconds;
            LastSimulationTimings = result.Timings;
            if (ReferenceEquals(work.Source, Game))
            {
                if (work.Epoch == Epoch(Game))
                {
                    bool paused = Game.Paused;
                    var speed = Game.Speed;
                    for (int i = 0; i < result.Processed; i++)
                        PendingSimulationSeconds = Math.Max(0, PendingSimulationSeconds - _simulationSlices.Dequeue().Seconds);
                    if (_simulationSlices.Count == 0) PendingSimulationSeconds = 0;
                    if (result.Processed == 0)
                    {
                        long started = Game.ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                        Game.PublishPreparedAnalysis(result.State);
                        if (Game.ProfileUpdates)
                            SimulationPublicationMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    }
                    else
                    {
                        long started = Game.ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                        int construction = Game.ConstructionRevision;
                        Game.PublishSimulationSnapshot(result.State, result.Events, result.WaveStarted, result.SiegeChanged,
                            copyMap: result.MapChanged, paused: paused, speed: result.WaveStarted ? null : speed,
                            preparedPaths: null);
                        if (Game.Hero is not null && (result.MapChanged || result.SiegeChanged ||
                            construction != Game.ConstructionRevision))
                            HeroGeometryChanged?.Invoke();
                        if (Game.Hero is not null) ObserveHeroAcknowledgement();
                        if (Game.ProfileUpdates)
                            SimulationPublicationMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                        SimulationMapPublished = result.MapChanged;
                        if (!result.MapChanged) CombatOnlyPublications++;
                    }
                    if (result.Presentation is { } input) QueueSimulationPresentation(Game, input);
                    _publishedEpoch = Epoch(Game);
                }
                else
                {
                    RetriedSimulationUpdates++;
                    _pendingResetReason = "discarded result: " + DescribeEpochChanges(work.Epoch, Epoch(Game));
                    if (result.Processed == 0 && Game.Settlement is { } current &&
                        result.State.Settlement is { } prepared && current.CopyPreparedGarrisonNavigation(Game, prepared))
                    {
                        ReusedStaleSimulationPreparations++;
                        _pendingResetReason += " navigation-preserved";
                    }
                    _publishedEpoch = null;
                }
            }
        }
        if (_simulationWork is null && Game.CanSnapshotSimulation &&
            (_simulationSlices.Count > 0 || _publishedEpoch != Epoch(Game)))
        {
            var epoch = Epoch(Game);
            CityGame? reset = null;
            if (_publishedEpoch != epoch)
            {
                LastSimulationResetReason = $"capture={SimulationStateCaptures + 1} " +
                    (_publishedEpoch is { } previous ? DescribeEpochChanges(previous, epoch) :
                        _pendingResetReason ?? "worker reset");
                _pendingResetReason = null;
                if (_simulationResetReasons.Count == 8) _simulationResetReasons.RemoveAt(0);
                _simulationResetReasons.Add(LastSimulationResetReason);
                if (Game.ProfileUpdates) Console.WriteLine("TERMCITY_SIMULATION_RESET " + LastSimulationResetReason);
                long started = Game.ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                reset = Game.CreateSimulationSnapshot();
                if (Game.ProfileUpdates)
                    SimulationCaptureMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                SimulationStateCaptures++;
            }
            _simulationWorker ??= new();
            // Preserve every Update boundary and speed; batch delivery, never simulation time.
            var slices = _simulationSlices.Take(16).ToArray();
            var request = CapturePresentationRequest(presentation);
            _simulationWork = new(Game, epoch, _simulationWorker.Advance(reset, slices, request));
        }
        FinishUpdate(elapsedSeconds);
    }

    private PathSceneRequest? CapturePresentationRequest(PathSceneRequest? presentation)
    {
        if (presentation is null) return null;
        var key = (Game.Map, presentation.Roads, presentation.View, Game.Map.NavigationVersion, Game.Map.TerrainVersion);
        if (_presentationKey != key)
        {
            _capturedPresentation = new(presentation.View, presentation.Roads.ForkForMap(Game.Map));
            _presentationKey = key;
        }
        return _capturedPresentation;
    }

    private static SimulationEpoch Epoch(CityGame game) => new(game.AnalysisVersion,
        game.Map.NavigationVersion, game.Map.FootpathVersion, game.Map.TerrainVersion, game.Rng.State,
        game.Week, game.Day, game.DayProgressSeconds, game.Money, game.Map.HouseYardCells.Count,
        game.Settlement?.Revision ?? -1, game.Hero?.Tick ?? -1, game.Hero?.DirectControl ?? false);

    private static string DescribeEpochChanges(SimulationEpoch previous, SimulationEpoch current)
    {
        var changed = new List<string>();
        void Field<T>(string name, T before, T after)
        {
            if (!EqualityComparer<T>.Default.Equals(before, after)) changed.Add($"{name}:{before}->{after}");
        }
        Field("Analysis", previous.Analysis, current.Analysis);
        Field("Navigation", previous.Navigation, current.Navigation);
        Field("Paths", previous.Paths, current.Paths);
        Field("Terrain", previous.Terrain, current.Terrain);
        Field("Random", previous.Random, current.Random);
        Field("Week", previous.Week, current.Week);
        Field("Day", previous.Day, current.Day);
        Field("Progress", previous.Progress, current.Progress);
        Field("Money", previous.Money, current.Money);
        Field("Yards", previous.Yards, current.Yards);
        Field("Siege", previous.Siege, current.Siege);
        Field("HeroTick", previous.HeroTick, current.HeroTick);
        Field("HeroDirect", previous.HeroDirect, current.HeroDirect);
        return string.Join(" ", changed);
    }

    private void SynchronizePendingWaveSpeed()
    {
        if (_simulationSlices.Count == 0) return;
        var pending = _simulationSlices.ToArray();
        _simulationSlices.Clear();
        foreach (var slice in pending) _simulationSlices.Enqueue(slice with { Speed = Game.Speed });
    }

    public async ValueTask StopSimulationAsync()
    {
        _publishedEpoch = null;
        if (_simulationWorker is { } worker)
        {
            _simulationWorker = null;
            await worker.DisposeAsync().ConfigureAwait(false);
        }
    }

    public void RequestSimulationStop() => _simulationWorker?.Complete();

    public async ValueTask StopForQuitAsync()
    {
        _stoppingForQuit = true;
        Game.Paused = true;
        var worker = _simulationWorker;
        var work = _simulationWork;
        _simulationWorker = null;
        _simulationWork = null;
        _simulationSlices.Clear();
        PendingSimulationSeconds = 0;
        _publishedEpoch = null;
        worker?.StopAfterCurrentSlice();
        try
        {
            await WaitForAutosaveAsync();
            if (worker is not null) await worker.DisposeAsync();
            if (work is not null)
            {
                try { await work.Task; }
                catch (Exception error) { throw new BackgroundSimulationException(error); }
            }
            await StopPresentationForQuitAsync();
        }
        finally { _stoppingForQuit = false; }
    }

    private void SynchronizeSimulation()
    {
        if (!Game.CanSnapshotSimulation)
            throw new InvalidOperationException("Simulation cannot be synchronized during a wall transaction.");
        bool paused = Game.Paused;
        Game.Paused = true;
        try
        {
            while (BackgroundSimulationPending || PendingSimulationSeconds > 0)
            {
                if (_simulationWork is { } work) Task.WaitAny(work.Task);
                UpdateResponsive(0);
            }
        }
        finally
        {
            if (!_simulationFailure) Game.Paused = paused;
        }
    }
}
