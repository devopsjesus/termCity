using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.Core.Session;

public sealed partial class GameSession
{
    private CityGame? _heroGame;
    private HeroInput _heroInput;
    private HeroInput _heroPresentationInput;
    private long _heroPresentationUpdateStarted;
    private HeroButtons _heroPendingButtons;
    private HeroCollisionWorld? _heroCollision;
    private GameSpeed _heroPreviousSpeed;
    private readonly Queue<(long Sequence, long Submitted)> _heroInputTimes = [];
    private readonly List<double> _heroAcknowledgementSamples = [];
    public IReadOnlyList<double> HeroAcknowledgementSamples => _heroAcknowledgementSamples;
    private readonly Queue<long> _heroRenderPending = [];
    private readonly List<double> _heroRenderedSamples = [];
    public IReadOnlyList<double> HeroRenderedSamples => _heroRenderedSamples;
    public double LastHeroAcknowledgementMilliseconds { get; private set; }
    public double WorstHeroAcknowledgementMilliseconds { get; private set; }
    public double WorstHeroAcknowledgementWorkerMilliseconds { get; private set; }
    public SimulationTimings WorstHeroAcknowledgementWork { get; private set; }
    public bool HeroControlled { get; private set; }
    public bool HeroSelected { get; private set; }
    public event Action? HeroGeometryChanged;

    public void ResetHeroPerformanceSamples()
    {
        _heroInputTimes.Clear();
        _heroAcknowledgementSamples.Clear();
        _heroRenderPending.Clear();
        _heroRenderedSamples.Clear();
        LastHeroAcknowledgementMilliseconds = 0;
        WorstHeroAcknowledgementMilliseconds = 0;
        WorstHeroAcknowledgementWorkerMilliseconds = 0;
        WorstHeroAcknowledgementWork = default;
    }

    public void SetHeroCollision(HeroCollisionWorld collision)
    {
        ArgumentNullException.ThrowIfNull(collision);
        EnsureHeroContext();
        if (!ReferenceEquals(_heroCollision, collision) && _simulationSlices.Count > 0)
        {
            var pending = _simulationSlices.ToArray();
            _simulationSlices.Clear();
            foreach (var slice in pending) _simulationSlices.Enqueue(slice with { Collision = collision });
        }
        _heroCollision = collision;
        Game.HeroCollision = collision;
        if (Game.Hero is { } hero)
            hero.CollisionReady = collision.Ready;
    }

    private void EnsureHeroContext()
    {
        if (ReferenceEquals(_heroGame, Game)) return;
        _heroGame = Game;
        HeroControlled = HeroSelected = false;
        _heroCollision = null;
        _heroInputTimes.Clear();
        _heroAcknowledgementSamples.Clear();
        _heroRenderPending.Clear();
        _heroRenderedSamples.Clear();
        WorstHeroAcknowledgementMilliseconds = WorstHeroAcknowledgementWorkerMilliseconds = 0;
        WorstHeroAcknowledgementWork = default;
        _heroPendingButtons = HeroButtons.None;
        _heroInput = new(Game.Hero?.AcknowledgedInput ?? 0, 0, 0, Game.Hero?.Yaw ?? 0, HeroButtons.None);
        _heroPresentationInput = _heroInput;
    }

    public void SetHeroInput(float forward, float strafe, float yaw, HeroButtons buttons,
        float pitch = 0, HeroWeapon? weapon = null)
    {
        EnsureHeroContext();
        var input = new HeroInput(checked(_heroInput.Sequence + 1), forward, strafe, yaw, buttons, pitch, weapon);
        input.Validate();
        _heroInput = input;
        _heroPresentationInput = input;
        if (HeroControlled && !ClockSuspended)
            _heroPendingButtons |= buttons & (HeroButtons.Jump | HeroButtons.Roll | HeroButtons.Attack | HeroButtons.ReleaseBow);
        else _heroPendingButtons = HeroButtons.None;
        if (HeroControlled && !ClockSuspended)
            _heroInputTimes.Enqueue((input.Sequence, System.Diagnostics.Stopwatch.GetTimestamp()));
    }

    private void ObserveHeroAcknowledgement()
    {
        long acknowledged = Game.Hero?.AcknowledgedInput ?? -1;
        while (_heroInputTimes.TryPeek(out var sample) && sample.Sequence <= acknowledged)
        {
            _heroInputTimes.Dequeue();
            LastHeroAcknowledgementMilliseconds =
                System.Diagnostics.Stopwatch.GetElapsedTime(sample.Submitted).TotalMilliseconds;
            if (LastHeroAcknowledgementMilliseconds > WorstHeroAcknowledgementMilliseconds)
            {
                WorstHeroAcknowledgementMilliseconds = LastHeroAcknowledgementMilliseconds;
                WorstHeroAcknowledgementWorkerMilliseconds = LastBackgroundSimulationMilliseconds;
                WorstHeroAcknowledgementWork = LastSimulationTimings;
            }
            _heroAcknowledgementSamples.Add(LastHeroAcknowledgementMilliseconds);
            _heroRenderPending.Enqueue(sample.Submitted);
            if (_heroRenderPending.Count > 4096) _heroRenderPending.Dequeue();
            if (_heroAcknowledgementSamples.Count > 4096) _heroAcknowledgementSamples.RemoveRange(0, 1024);
        }
    }

    public void ObserveHeroRenderedFrame()
    {
        while (_heroRenderPending.TryDequeue(out long submitted))
        {
            if (!HeroControlled) continue;
            _heroRenderedSamples.Add(System.Diagnostics.Stopwatch.GetElapsedTime(submitted).TotalMilliseconds);
            if (_heroRenderedSamples.Count > 4096) _heroRenderedSamples.RemoveRange(0, 1024);
        }
    }

    private SimulationSlice HeroSlice(double seconds)
    {
        EnsureHeroContext();
        var buttons = (_heroInput.Buttons & (HeroButtons.Sprint | HeroButtons.Block | HeroButtons.DrawBow)) | _heroPendingButtons;
        var slice = new SimulationSlice(seconds, Game.Speed, _heroInput with { Buttons = buttons }, HeroControlled, _heroCollision);
        _heroPendingButtons = HeroButtons.None;
        _heroInput = _heroInput with { Buttons = _heroInput.Buttons & (HeroButtons.Sprint | HeroButtons.Block | HeroButtons.DrawBow) };
        return slice;
    }

    public bool ToggleHeroControl()
    {
        EnsureHeroContext();
        if (HeroControlled) { LeaveHeroControl(); return false; }
        if (Game.Hero is not { Incapacitated: false } hero)
        {
            SetMessage(Game.Hero is null ? "This settlement has no founder prototype. Opt in before founding a new settlement." :
                "The founder is incapacitated and awaiting safe recovery.", MessageKind.Warning);
            return false;
        }
        if (Prompt is not null || Preview is not null)
        {
            SetMessage("Finish or cancel the current dialog or placement before possessing the founder.", MessageKind.Warning);
            return false;
        }
        if (_heroCollision is null)
        {
            SetMessage("Founder collision geometry is preparing. Try again shortly.", MessageKind.Warning);
            return false;
        }
        SynchronizeSimulation();
        ClearSelection();
        _heroPreviousSpeed = Game.Speed;
        HeroControlled = true;
        hero = Game.Hero!;
        hero.DirectControl = true;
        hero.LadderForwardDescent = false;
        hero.CommandSpeedBeforePossession = _heroPreviousSpeed;
        hero.Route = []; hero.RouteIndex = 0;
        hero.RouteBridgeBlocked = false; hero.BlockedSeconds = 0;
        Game.Speed = GameSpeed.Slow;
        _heroInput = new(checked(_heroInput.Sequence + 1), 0, 0, hero.Yaw, HeroButtons.None);
        _heroPendingButtons = HeroButtons.None;
        SetMessage("Founder: WASD move, Shift sprint, Space jump, Ctrl roll; 1/2/3 or wheel equips sword/bow/fire bolt; F4 command, P pause.");
        return true;
    }

    public void LeaveHeroControl()
    {
        EnsureHeroContext();
        if (!HeroControlled) return;
        SynchronizeSimulation();
        HeroControlled = false;
        if (Game.Hero is { } hero)
        {
            hero.DirectControl = false; hero.Blocking = false;
            hero.Input = default; hero.PendingButtons = HeroButtons.None;
            hero.BowDrawSeconds = 0;
            hero.LadderForwardDescent = false;
            hero.CommandSpeedBeforePossession = null;
        }
        Game.Speed = _heroPreviousSpeed;
        SetHeroInput(0, 0, Game.Hero?.Yaw ?? 0, HeroButtons.None);
        SetMessage(Game.Hero?.Incapacitated == true
            ? "The founder has fallen. Recovery awaits a clear, safe settlement rally point."
            : "Command view restored. Select the founder with F2; right-click to issue a move order.");
    }

    public void DeselectHero() => HeroSelected = false;

    public void SelectHero(bool center = true)
    {
        EnsureHeroContext();
        if (Game.Hero is not { } hero)
        {
            SetMessage("There is no founder in this settlement.", MessageKind.Warning);
            return;
        }
        ClearSelection();
        HeroSelected = true;
        if (center) CenterOn(new((int)hero.X, (int)hero.Z));
        SetMessage("Founder selected. Right-click open ground to move; F4 to possess.");
    }

    public void MoveHeroTo(TermCity.Core.Util.Pos destination)
    {
        SynchronizeSimulation();
        var result = Game.CommandHero(destination);
        SetMessage(result.Message, result.Success ? MessageKind.Success : MessageKind.Error);
    }
}
