using Godot;
using TermCity.Core.Session;
using TermCity.Core.Simulation;

namespace TermCity.GodotApp;

public partial class Main
{
    private readonly HashSet<Key> _heroKeys = [];
    private HeroButtons _heroActions;
    private bool _heroSword, _heroShield, _heroWasControlled, _heroWasPaused;
    private float _heroYaw, _heroPitch;
    private HeroWeapon? _heroWeaponChoice;
    private CityGame? _heroViewGame;
    private bool _heroPreparing, _heroEntryPaused;
    private HeroState? _heroContactOwner;
    private Task? _heroContactPreparation;
    private bool _heroPreparationFrameDrawn;
    internal bool HeroPreparing => _heroPreparing;
    internal string HeroPreparationStatus => $"simulation={Session.SimulationPreparationReady} " +
        $"contacts={_heroContactPreparation?.Status} frame={_heroPreparationFrameDrawn} " +
        $"camera={Map.Perspective?.HeroCameraActive} {Map.Perspective?.PreparationPendingDescription}";
    internal string HeroDiagnosticStatus => $"focused={_focused}/{GetWindow().HasFocus()} " +
        $"paused={Session.Game.Paused} suspended={Session.ClockSuspended} prompt={Session.Prompt is not null} " +
        $"controlled={Session.HeroControlled} preparing={_heroPreparing} entry-paused={_heroEntryPaused} " +
        $"keys={string.Join(',', _heroKeys)} actions={_heroActions} look={_heroYaw}/{_heroPitch} " +
        $"render-look={Map.Perspective?.HeroLookYaw}/{Map.Perspective?.HeroLookPitch} " +
        $"tick={Session.Game.Hero?.Tick} {HeroPreparationStatus}";
    private long _heroLookSubmitted;
    internal List<double> HeroLookSamples { get; } = [];
    internal double HeroCollisionPreparationWorstMilliseconds { get; private set; }
    private Label _heroCrosshair = null!;

    private void CreateHeroHud(Font font)
    {
        CreateHeroAttributeHud(font);
        CreateHeroInteractionHud(font);
        _heroCrosshair = new Label { Text = "+", MouseFilter = MouseFilterEnum.Ignore };
        _heroCrosshair.AddThemeFontOverride("font", font);
        _heroCrosshair.AddThemeFontSizeOverride("font_size", 20);
        Map.AddChild(_heroCrosshair);
        RenderingServer.FramePostDraw += SampleHeroRenderedInput;
    }

    private void SampleHeroRenderedInput()
    {
        if (!_started || !Session.HeroControlled) return;
        if (_heroPreparing)
        {
            if (HeroScenePrepared()) _heroPreparationFrameDrawn = true;
            return;
        }
        Session.ObserveHeroRenderedFrame();
        if (_heroLookSubmitted == 0) return;
        HeroLookSamples.Add(System.Diagnostics.Stopwatch.GetElapsedTime(_heroLookSubmitted).TotalMilliseconds);
        if (HeroLookSamples.Count > 4096) HeroLookSamples.RemoveRange(0, 1024);
        _heroLookSubmitted = 0;
    }

    private void ClearHeroInput()
    {
        _heroKeys.Clear();
        _heroActions = HeroButtons.None;
        _heroSword = _heroShield = false;
        _heroLookSubmitted = 0;
        if (_started) Session.SetHeroInput(0, 0, _heroYaw, HeroButtons.None);
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void PrepareHeroFrame()
    {
        if (!ReferenceEquals(_heroViewGame, Session.Game))
        {
            _heroViewGame = Session.Game;
            ClearHeroInput();
            _heroWasControlled = false;
            _heroPreparing = false;
            _heroWeaponChoice = null;
            HeroLookSamples.Clear();
        }
        if (Session.Game.Hero is not { } hero || Map.Perspective is not { } view) return;
        if (!ReferenceEquals(_heroContactOwner, hero))
        {
            _heroContactOwner = hero;
            _heroContactPreparation = HeroCombatGeometry.PrepareContactsAsync();
        }
        RefreshHeroCollision();
        if (Session.HeroControlled && Session.Prompt is not null)
            Session.LeaveHeroControl();
        if (!Session.HeroControlled) return;
        if (!_heroWasControlled && !_heroPreparing)
        {
            _heroPreparing = true;
            _heroPreparationFrameDrawn = false;
            _heroEntryPaused = Session.Game.Paused;
            Session.Game.Paused = true;
        }
        bool paused = Session.Game.Paused || !_focused || Session.Prompt is not null;
        if (paused && !_heroWasPaused) ClearHeroInput();
        _heroWasPaused = paused;
        Input.MouseMode = paused ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        float forward = paused ? 0 : (_heroKeys.Contains(Key.W) ? 1 : 0) - (_heroKeys.Contains(Key.S) ? 1 : 0);
        float strafe = paused ? 0 : (_heroKeys.Contains(Key.D) ? 1 : 0) - (_heroKeys.Contains(Key.A) ? 1 : 0);
        var buttons = paused ? HeroButtons.None : _heroActions |
            (_heroKeys.Contains(Key.Shift) ? HeroButtons.Sprint : HeroButtons.None) |
            (_heroShield ? HeroButtons.Block : HeroButtons.None) |
            (_heroSword && (_heroWeaponChoice ?? hero.Weapon) == HeroWeapon.Bow ? HeroButtons.DrawBow : HeroButtons.None);
        if (hero.IsClimbing)
        {
            _heroShield = false;
            buttons &= ~(HeroButtons.Block | HeroButtons.Sprint | HeroButtons.Roll);
        }
        Session.SetHeroInput(forward, strafe, _heroYaw, buttons, _heroPitch, _heroWeaponChoice);
        _heroActions = HeroButtons.None;
        view.HeroLookYaw = _heroYaw;
        view.HeroLookPitch = _heroPitch;
    }

    private void RefreshHeroCollision()
    {
        if (Session.Game.Hero is not { } hero || Map.Perspective is not { } view) return;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var collisionFocus = hero.Incapacitated && hero.Projectiles.Length == 0 ? hero.RecoveryCollisionFocus :
            hero.WaterRescuePending ? hero.WaterRescueCollisionFocus : hero.Position;
        Session.SetHeroCollision(view.CaptureHeroCollision(Session, collisionFocus));
        if (Session.HeroControlled && !_heroPreparing && !Session.ClockSuspended)
            HeroCollisionPreparationWorstMilliseconds = Math.Max(HeroCollisionPreparationWorstMilliseconds,
                System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    private void FinishHeroFrame(double delta)
    {
        var hero = Session.Game.Hero;
        if (hero?.Incapacitated == true && Session.HeroControlled) Session.LeaveHeroControl();
        ObserveHeroFeedback(delta);
        bool controlled = Session.HeroControlled;
        if (_heroPreparing && _heroContactPreparation is { IsFaulted: true } failed)
        {
            Session.LeaveHeroControl();
            controlled = false;
            _heroPreparing = false;
            Session.Game.Paused = true;
            GD.PushError($"Hero contact preparation failed: {failed.Exception!.GetBaseException()}");
            Session.SetMessage("Hero combat resources could not be prepared; the game is paused.", MessageKind.Error);
        }
        if (_heroPreparing && (!controlled || HeroScenePrepared() &&
            (_heroPreparationFrameDrawn || DisplayServer.GetName() == "headless")))
        {
            _heroPreparing = false;
            Session.Game.Paused = _heroEntryPaused;
        }
        if (controlled != _heroWasControlled)
        {
            if (controlled)
            {
                _heroYaw = hero!.Yaw;
                _heroPitch = 0;
                Map.SetPerspective(true);
                if (Map.Perspective is { } view)
                {
                    view.HeroLookYaw = _heroYaw;
                    view.HeroLookPitch = _heroPitch;
                }
            }
            else ClearHeroInput();
            _heroWasControlled = controlled;
            Map.Invalidate(false);
        }
        UpdateHeroAttributeHud(hero, controlled);
        UpdateHeroInteractionHud();
        _panel.RefreshHeroChart();
        _heroCrosshair.Visible = controlled && !Session.Game.Paused;
        _heroCrosshair.Position = Map.Size / 2 - new Vector2(6, 14);
        if (hero is null) return;
        Map.Perspective?.SyncHero(Session);
        if (controlled || hero.RouteIndex < hero.Route.Length || hero.AttackSeconds >= 0)
            Map.QueueRedraw();
    }

    private bool HeroScenePrepared() => Session.SimulationPreparationReady &&
        _heroContactPreparation is { IsCompletedSuccessfully: true } && Map.Perspective is
        { HeroCameraActive: true, VisibleTerrainReady: true, ObjectStreamingPending: false, PathPresentationReady: true };

    private void SelectHeroWeapon(HeroWeapon weapon)
    {
        _heroWeaponChoice = weapon;
        _heroSword = _heroShield = false;
        _heroActions &= ~(HeroButtons.Attack | HeroButtons.ReleaseBow);
        if (Session.Game.Hero?.AttackSeconds >= 0) ShowHeroNotice("SWITCHING AFTER SWING");
        if (weapon == HeroWeapon.Bow && Session.Game.Hero?.IsClimbing == true)
            ShowHeroNotice("BOW NEEDS BOTH HANDS - UNAVAILABLE ON LADDER");
    }

    private bool HandleHeroInput(InputEvent input)
    {
        bool textEntry = _editingName || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;
        if (input is InputEventKey key)
        {
            var code = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
            if (!textEntry && Session.Prompt is null && key.Pressed && !key.Echo && code is Key.F2 or Key.F4)
            {
                StopPointerGesture();
                if (code == Key.F2) Session.SelectHero();
                else Session.ToggleHeroControl();
                GetViewport().SetInputAsHandled();
                return true;
            }
            if (!Session.HeroControlled) return false;
            if (key.Pressed && !key.Echo)
            {
                if (code == Key.Escape) Session.LeaveHeroControl();
                else if (code == Key.P)
                {
                    ClearHeroInput();
                    if (_heroPreparing) _heroEntryPaused = !_heroEntryPaused;
                    else Session.TogglePause();
                }
                else if (code == Key.F5) Session.QuickSave();
                else if (!Session.Game.Paused)
                {
                    if (code == Key.E && !textEntry && Session.Prompt is null) OperateHeroEntrance();
                    if (code is Key.Key1 or Key.Key2 or Key.Key3)
                        SelectHeroWeapon(code == Key.Key1 ? HeroWeapon.SwordShield :
                            code == Key.Key2 ? HeroWeapon.Bow : HeroWeapon.FireBolt);
                    _heroKeys.Add(code);
                    if (code == Key.Space) _heroActions |= HeroButtons.Jump;
                    if (code == Key.Ctrl)
                    {
                        if (Session.Game.Hero?.IsClimbing == true) ShowHeroNotice("ROLL UNAVAILABLE ON LADDER");
                        else _heroActions |= HeroButtons.Roll;
                    }
                    if (code == Key.Shift && Session.Game.Hero?.IsClimbing == true)
                        ShowHeroNotice("SPRINT UNAVAILABLE ON LADDER");
                }

            }
            else if (!key.Pressed) _heroKeys.Remove(code);
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (Session.HeroControlled)
        {
            if (input is InputEventMouseMotion motion && !Session.Game.Paused && _focused)
            {
                if (_heroLookSubmitted == 0) _heroLookSubmitted = System.Diagnostics.Stopwatch.GetTimestamp();
                _heroYaw -= motion.Relative.X * .0025f;
                _heroPitch = Math.Clamp(_heroPitch - motion.Relative.Y * .0025f, -1.45f, 1.45f);
            }
            if (input is InputEventMouseButton mouse)
            {
                var weapon = _heroWeaponChoice ?? Session.Game.Hero!.Weapon;
                if (mouse.Pressed && !Session.Game.Paused &&
                    mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                    SelectHeroWeapon((HeroWeapon)(((int)weapon + (mouse.ButtonIndex == MouseButton.WheelUp ? 2 : 1)) % 3));
                if (mouse.ButtonIndex == MouseButton.Left)
                {
                    if (mouse.Pressed && !_heroSword && !Session.Game.Paused)
                    {
                        if (weapon != HeroWeapon.Bow) _heroActions |= HeroButtons.Attack;
                        if (weapon == HeroWeapon.Bow && Session.Game.Hero?.IsClimbing == true)
                            ShowHeroNotice("BOW NEEDS BOTH HANDS - UNAVAILABLE ON LADDER");
                        if (weapon == HeroWeapon.FireBolt && Session.Game.Hero!.Mana < HeroRangedCombat.FireManaCost)
                            ShowHeroNotice("NOT ENOUGH MANA");
                        else if (weapon == HeroWeapon.FireBolt && Session.Game.Hero!.RangedCooldown > 0)
                            ShowHeroNotice("FIRE BOLT RECHARGING");
                    }
                    if (!mouse.Pressed && _heroSword && !Session.Game.Paused && weapon == HeroWeapon.Bow)
                        _heroActions |= HeroButtons.ReleaseBow;
                    _heroSword = mouse.Pressed;
                }
                if (mouse.ButtonIndex == MouseButton.Right)
                {
                    if (mouse.Pressed && Session.Game.Hero?.IsClimbing == true)
                    {
                        _heroShield = false;
                        ShowHeroNotice("SHIELD STOWED WHILE CLIMBING");
                    }
                    else if (weapon == HeroWeapon.SwordShield) _heroShield = mouse.Pressed;
                    else if (mouse.Pressed) ShowHeroNotice("SHIELD AVAILABLE WITH SWORD ONLY");
                }
            }
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (input is InputEventMouseButton { Pressed: true } click && Session.Prompt is null &&
            Session.Preview is null && Map.GetGlobalRect().HasPoint(click.Position))
        {
            var local = click.Position - Map.GlobalPosition;
            if (click.ButtonIndex == MouseButton.Left && Map.Perspective?.PickHero(Session, local) == true)
            {
                Session.SelectHero(center: false);
                GetViewport().SetInputAsHandled();
                return true;
            }
            if (click.ButtonIndex == MouseButton.Right && Session.HeroSelected && Map.TryMapPosition(local, out var destination))
            {
                Session.MoveHeroTo(destination);
                GetViewport().SetInputAsHandled();
                return true;
            }
            if (click.ButtonIndex == MouseButton.Left) Session.DeselectHero();
        }
        return false;
    }
}
