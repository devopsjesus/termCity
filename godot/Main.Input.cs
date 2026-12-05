using Godot;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.GodotApp;

public partial class Main
{
    private double _pinchZoom;

    private readonly EdgeScroller _scroller = new();

    private const int ScrollStep = 3;

    private double _trackpadX, _trackpadY, _trackpadZoom;

    private double _trackpadZoomLevel = double.NaN;

    private Vector2 _pointer;

    private bool _hover;

    private string _lastInput = "";

    private bool _selecting;
    private bool _defenderLasso;
    private readonly List<Vector2> _defenderLassoPoints = [];
    private bool _roadPointerPlacement, _roadPointerMoved;
    private Vector2 _roadPressPosition;

    private bool _panning;

    private Pos _panAnchor;
    private Vector3 _perspectivePanAnchor;

    public override void _Input(InputEvent input)
    {
        if (_started && _options.QuaterniusHouseTrial && !_options.SmokeTest && !_quaterniusPreviewMouseMoved &&
            input is InputEventMouseMotion trialMotion && trialMotion.Relative.LengthSquared() > 0)
        {
            _quaterniusPreviewMouseMoved = true;
            GD.Print("TERMCITY_QUATERNIUS_PREVIEW_MOUSE_MOVED");
        }
        if (!_started) return;
        if (HandleHeroInput(input)) return;
        if (_defenderLasso)
        {
            if (input is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                StopPointerGesture();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (input is InputEventMouseMotion lassoMotion)
            {
                if (Session.MapNavigationAllowed && !_editingName)
                    UpdateDefenderLasso(lassoMotion.Position - Map.GlobalPosition);
                else StopPointerGesture();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left })
            {
                StopPointerGesture(confirmDefenders: true);
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (!_editingName && !DebugSiegeControlHasFocus && Session.Prompt is null && _viewsBar.Visible &&
            input is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            _viewsBar.Visible = false;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (input is InputEventKey pauseKey && HandlePauseKey(pauseKey))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (DebugSiegeControlHasFocus && Session.Prompt is null && input is InputEventKey debugKey)
        {
            if (debugKey.Pressed && debugKey.Keycode == Key.Escape)
            {
                ClearDebugSiegeFocus();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (input is InputEventKey dialogKey && Session.Prompt is not null && HandleDialogKey(dialogKey))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (input is InputEventMagnifyGesture magnify)
        {
            if (Session.Prompt is null && !_editingName)
            {
                var pointer = magnify.Position - Map.GlobalPosition;
                if (!new Rect2(Vector2.Zero, Map.Size).HasPoint(pointer)) pointer = Map.Size / 2;
                ApplyPinchZoom(magnify.Factor, pointer);
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_editingName)
        {
            if (input is InputEventKey { Pressed: true } nameKey)
            {
                if (nameKey.Keycode == Key.A && (nameKey.CtrlPressed || nameKey.MetaPressed))
                {
                    _nameEditor.SelectAll();
                    GetViewport().SetInputAsHandled();
                }
                else if (nameKey.Keycode is Key.Enter or Key.KpEnter or Key.Escape)
                {
                    FinishRename(nameKey.Keycode != Key.Escape);
                    GetViewport().SetInputAsHandled();
                }
                else if (OS.HasFeature("macos") && nameKey.Keycode == Key.Delete)
                {
                    int end = _nameEditor.HasSelection() ? _nameEditor.GetSelectionToColumn() : _nameEditor.CaretColumn;
                    int start = _nameEditor.HasSelection() ? _nameEditor.GetSelectionFromColumn() : Math.Max(0, end - 1);
                    _nameEditor.DeleteText(start, end);
                    _nameEditor.CaretColumn = start;
                    GetViewport().SetInputAsHandled();
                }
                return;
            }
            if (input is InputEventMouseButton { Pressed: true } mouse &&
                !_nameEditor.GetGlobalRect().HasPoint(mouse.Position) && !FinishRename(true))
            {
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left or MouseButton.Middle } released)
        {
            StopPointerGesture(confirmRoad: released.ButtonIndex == MouseButton.Left &&
                Map.GetGlobalRect().HasPoint(released.Position));
        }
        if (input is InputEventKey { Pressed: true } && Session.Prompt is null)
        {
            if (Session.Preview is not null && input is InputEventKey previewKey)
            {
                var focus = GetViewport().GuiGetFocusOwner();
                bool viewFocused = _viewsBar.Visible && focus is not null && _viewsBar.IsAncestorOf(focus);
                bool previewControlFocused = focus is Button &&
                    (_modal.IsAncestorOf(focus) || _linePreview.IsAncestorOf(focus) || viewFocused);
                if (previewControlFocused && previewKey.Keycode is Key.Enter or Key.KpEnter)
                {
                    focus!.EmitSignal(Button.SignalName.Pressed);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (previewKey.Keycode == Key.Tab ||
                    ((!Session.RoadToolActive && !Session.FixedPlacementToolActive) || viewFocused) &&
                    previewKey.Keycode is Key.Left or Key.Right or Key.Up or Key.Down)
                {
                    return;
                }
            }
            _UnhandledInput(input);
        }
        else if (input is InputEventKey { Pressed: true, Keycode: Key.Escape } && Session.Prompt is not null)
        {
            _helpVisible = false;
            Session.CancelPrompt();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (_started && Session.HeroControlled) return;
        if (_started && input is InputEventKey pauseKey && HandlePauseKey(pauseKey)) return;
        if (!_started || _editingName || DebugSiegeControlHasFocus || input is not InputEventKey { Pressed: true } key)
        {
            return;
        }
        var focus = GetViewport().GuiGetFocusOwner();
        var code = key.Keycode == Key.None ? key.PhysicalKeycode : key.Keycode;
        if (Session.Preview is not null && _viewsBar.Visible && focus is not null &&
            _viewsBar.IsAncestorOf(focus) && code is Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down)
            return;

        if (HandleKey(key))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    private bool HandlePauseKey(InputEventKey key)
    {
        var code = key.Keycode == Key.None ? key.PhysicalKeycode : key.Keycode;
        bool textEntry = _editingName || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;
        bool command = OS.HasFeature("macos") ? key.MetaPressed : key.CtrlPressed;
        bool modified = key.CtrlPressed || key.MetaPressed || key.AltPressed || key.ShiftPressed;
        bool shortcut = code == Key.P && command && !key.AltPressed && !key.ShiftPressed ||
            !textEntry && !modified && (code == Key.Space || code == Key.P && Session.Prompt is null);
        if (!shortcut) return false;
        if (key.Pressed && !key.Echo)
        {
            Session.TogglePause();
            if (_editingName) _pausedBeforeRename = Session.Game.Paused;
        }
        return true;
    }

    private bool HandleKey(InputEventKey key)
    {
        var code = key.Keycode == Key.None ? key.PhysicalKeycode : key.Keycode;
        if (key.ShiftPressed && key.Unicode is '{' or '}')
            code = key.Unicode == '{' ? Key.Bracketleft : Key.Bracketright;
        _hover = false;
        ResetTrackpadScroll();
        _lastInput = $"Key {code}";
        if (Session.Prompt is not null)
        {
            HandleDialogKey(key);
            return true;
        }
        if (code == Key.Escape && Session.SelectedEnemy is not null && Session.Preview is null)
        {
            Session.ClearSelection();
            return true;
        }
        if (code == Key.Escape && Session.SelectedDefenderIds.Count > 0 && Session.Preview is null)
        {
            Session.ClearDefenderSelection();
            return true;
        }
        bool undo = (OS.HasFeature("macos") ? key.MetaPressed : key.CtrlPressed) &&
            !key.ShiftPressed && !key.AltPressed && code == Key.Z;
        if (undo && (Session.Preview is null || Session.RoadToolActive || Session.WallToolActive || Session.Preview.Template is not null))
        {
            Session.RequestUndo();
            return true;
        }
        if (Session.MapNavigationAllowed && HandleMapNavigationKey(key, code)) return true;
        if (Map.MinimapJumpPending && code is Key.Enter or Key.M or Key.S or Key.Y or Key.C or Key.R or Key.I or
            Key.U or Key.D or Key.Delete or Key.Left or Key.Right or Key.Up or Key.Down or
            Key.Pageup or Key.Pagedown or Key.Home or Key.End)
        {
            Session.SetMessage(PerspectiveCity.JumpLoadingMessage);
            return true;
        }
        if (Session.Preview is not null)
        {
            if (Session.WallDefenseToolActive && code == Key.R)
                Session.FlipWallDefenseFacing();
            else if (Session.Preview.Kind == PlacementKind.Gate && code is Key.Bracketleft or Key.Bracketright or Key.R)
                Session.RotateGatePlacement(code == Key.Bracketleft ? -1 : 1);
            else if (Session.BuildingToolActive && !key.ShiftPressed && code is Key.Bracketleft or Key.Bracketright)
            {
                Session.RotateBuildingPlacement(code == Key.Bracketleft ? -1 : 1);
            }
            else if (Session.FixedPlacementToolActive && code is Key.Left or Key.Right or Key.Up or Key.Down)
            {
                int buildingDx = code == Key.Left ? -1 : code == Key.Right ? 1 : 0;
                int buildingDy = code == Key.Up ? -1 : code == Key.Down ? 1 : 0;
                if (key.CtrlPressed) Session.JumpCursor(buildingDx, buildingDy);
                else Session.MoveCursor(buildingDx, buildingDy);
            }
            else if ((Session.FixedPlacementToolActive || Session.RoadToolActive) &&
                code is Key.Pageup or Key.Pagedown or Key.Home or Key.End)
            {
                Session.JumpCursor(code == Key.Home ? -1 : code == Key.End ? 1 : 0,
                    code == Key.Pageup ? -1 : code == Key.Pagedown ? 1 : 0);
            }
            else if (!key.CtrlPressed && !key.MetaPressed && !key.AltPressed && code is Key.Enter or Key.Y or Key.C)
            {
                UpdateSettlementGateFacing();
                Session.ConfirmPreview();
            }
            else if (code is Key.Escape or Key.N or Key.A)
            {
                if (code == Key.Escape) StopPointerGesture();
                if (code != Key.Escape || !Session.ResetSettlementPlacementCorner())
                    Session.CancelPreview();
            }
            else if (Session.RoadToolActive && code is Key.Left or Key.Right or Key.Up or Key.Down)
            {
                int lineDx = code == Key.Left ? -1 : code == Key.Right ? 1 : 0;
                int lineDy = code == Key.Up ? -1 : code == Key.Down ? 1 : 0;
                if (key.CtrlPressed) Session.JumpCursor(lineDx, lineDy);
                else Session.MoveCursor(lineDx, lineDy);
            }
            return true;
        }
        int dx = code == Key.Left ? -1 : code == Key.Right ? 1 : 0;
        int dy = code == Key.Up ? -1 : code == Key.Down ? 1 : 0;
        if (code is Key.Pageup or Key.Pagedown or Key.Home or Key.End)
        {
            Session.JumpCursor(code == Key.Home ? -1 : code == Key.End ? 1 : 0,
                code == Key.Pageup ? -1 : code == Key.Pagedown ? 1 : 0, key.ShiftPressed);
            return true;
        }
        if (dx != 0 || dy != 0)
        {
            if (key.CtrlPressed)
            {
                Session.JumpCursor(dx, dy, key.ShiftPressed);
            }
            else
            {
                Session.MoveCursor(dx, dy, key.ShiftPressed);
            }
            return true;
        }
        if (key.Echo)
        {
            return true;
        }
        if (key.CtrlPressed || key.MetaPressed || key.AltPressed)
        {
            if (code == Key.Q && (key.CtrlPressed || key.MetaPressed)) Session.RequestQuit();
            else return false;
            return true;
        }
        if (key.Unicode == '?')
        {
            ShowHelp();
            return true;
        }
        switch (code)
        {
            case Key.P or Key.Space: Session.TogglePause(); break;
            case Key.Key1: Session.SetSpeed(GameSpeed.Slow); break;
            case Key.Key2: Session.SetSpeed(GameSpeed.Medium); break;
            case Key.Key3: Session.SetSpeed(GameSpeed.Fast); break;
            case Key.R when !Session.Game.Config.HallMaterialEconomy: Session.Zone(ZoneType.Residential); break;
            case Key.C: Session.Zone(ZoneType.Commercial); break;
            case Key.I: Session.Zone(ZoneType.Industrial); break;
            case Key.B: Session.PreviewRoad(); break;
            case Key.T: Session.BeginRoadLine(); break;
            case Key.G: Session.ShowGarrisonMenu(); break;
            case Key.U: Session.Dezone(); break;
            case Key.D or Key.Delete: Session.PreviewDemolish(); break;
            case Key.S: Session.ToggleSelectionMode(); break;
            case Key.Enter or Key.M: Session.ShowAreaMenu(); break;
            case Key.F1 or Key.Question: ShowHelp(); break;
            case Key.F3: ShowFontDialog(); break;
            case Key.F5: Session.QuickSave(); break;
            case Key.F6: Session.ShowGuide(); break;
            case Key.F7: Session.ShowReport(); break;
            case Key.F8: Session.ShowGrowthReport(); break;
            case Key.F9: Session.RequestLoad(Session.SavePath); break;
            case Key.F10: if (!key.Echo) ToggleMusic(); break;
            case Key.Escape: ShowGameMenu(); break;
            case Key.Q: Session.RequestQuit(); break;
            default: return false;
        }
        return true;
    }

    private void UpdateSettlementGateFacing()
    {
        if (!Session.SettlementToolActive) return;
        float angle = Mathf.DegToRad(Map.PerspectiveEnabled ? Map.Perspective!.Azimuth : 90);
        float x = Mathf.Sin(angle), y = Mathf.Cos(angle);
        Session.SettlementGateSide = x > 0.25f ? BaileyGateSide.Right :
            Math.Abs(y) >= Math.Abs(x) ? y >= 0 ? BaileyGateSide.Bottom : BaileyGateSide.Top
            : BaileyGateSide.Left;
    }

    private bool HandleMapNavigationKey(InputEventKey key, Key code)
    {
        if (key.Echo) return false;
        if (key.Unicode is '+' or '=' || code is Key.Plus or Key.Equal or Key.KpAdd)
        {
            Map.ZoomBy(1);
            return true;
        }

        if (key.Unicode is '-' or '_' || code is Key.Minus or Key.KpSubtract)
        {
            Map.ZoomBy(-1);
            return true;
        }
        if (code == Key.Key0 || key.Unicode == '0')
        {
            Map.SetZoom(0);
            return true;
        }
        if (key.CtrlPressed || key.MetaPressed || key.AltPressed) return false;
        switch (code)
        {
            case Key.Bracketleft or Key.Bracketright when !Session.BuildingToolActive || key.ShiftPressed:
                Map.RotateMap(code == Key.Bracketleft ? -90 : 90);
                break;
            case Key.O:
                if (key.ShiftPressed) Session.ToggleOverlay();
                else Session.CycleOverlay();
                break;
            case Key.E: Session.ToggleEdgeScroll(); break;
            case Key.V: CycleEffects(); break;
            case Key.F12: Session.ToggleInputDebug(); break;
            default: return false;
        }
        return true;
    }

    private void ApplyPinchZoom(float factor, Vector2 pointer)
    {
        if (_editingName || !Session.MapNavigationAllowed) return;
        if (!float.IsFinite(factor) || factor <= 0)
        {
            GD.PushWarning("Ignored invalid pinch magnification factor.");
            return;
        }
        if (_trackpadZoomLevel != Session.ZoomLevel) ResetTrackpadScroll();
        _pinchZoom += Math.Log(factor) / Math.Log(1.2);
        int steps = (int)Math.Truncate(_pinchZoom);
        _pinchZoom -= steps;
        if (steps != 0)
        {
            Map.ZoomBy(steps, pointer);
            _trackpadZoomLevel = Session.ZoomLevel;
        }
        _lastInput = $"Pinch {factor:F3}";
    }

    private void OnMapInput(InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right or MouseButton.Middle })
            ClearDebugSiegeFocus();
        Map.RefreshCells();
        if (_editingName || !Session.MapNavigationAllowed)
        {
            StopPointerGesture();
            return;
        }
        if (Map.MinimapJumpPending)
        {
            StopPointerGesture();
            Map.AcceptEvent();
            return;
        }
        if (input is InputEventMagnifyGesture magnify)
        {
            ApplyPinchZoom(magnify.Factor, magnify.Position);
            Map.AcceptEvent();
        }
        else if (input is InputEventPanGesture pan)
        {
            if (!Map.Grid.TryCell(pan.Position.X, pan.Position.Y, out var cell))
            {
                return;
            }
            if (_trackpadZoomLevel != Session.ZoomLevel)
            {
                ResetTrackpadScroll();
            }
            if (pan.CtrlPressed || pan.MetaPressed)
            {
                _trackpadX = _trackpadY = 0;
                _trackpadZoom -= pan.Delta.Y;
                int zoom = (int)Math.Truncate(_trackpadZoom);
                _trackpadZoom -= zoom;
                if (zoom != 0)
                {
                    Map.ZoomBy(zoom, pan.Position);
                    _trackpadZoomLevel = Session.ZoomLevel;
                }
            }
            else
            {
                _trackpadZoom = 0;
                bool horizontal = pan.ShiftPressed || pan.AltPressed;
                if (Map.PerspectiveEnabled)
                {
                    Map.ScrollPerspective(new Vector2(
                        pan.Delta.X + (horizontal ? pan.Delta.Y : 0), horizontal ? 0 : pan.Delta.Y) *
                        new Vector2(Map.Grid.PixelWidth, Map.Grid.PixelHeight) * ScrollStep);
                }
                else
                {
                    _trackpadX += (pan.Delta.X + (horizontal ? pan.Delta.Y : 0)) * ScrollStep;
                    _trackpadY += (horizontal ? 0 : pan.Delta.Y) * ScrollStep;
                    int columns = (int)Math.Truncate(_trackpadX);
                    int rows = (int)Math.Truncate(_trackpadY);
                    _trackpadX -= columns;
                    _trackpadY -= rows;
                    Session.ScrollCamera(columns * Session.Stride, rows * Session.Stride);
                }
            }
            _lastInput = $"Trackpad {pan.Delta} {cell}";
            Map.AcceptEvent();
        }
        else if (input is InputEventMouseButton button)
        {
            if (!button.Pressed)
            {
                if (button.ButtonIndex is MouseButton.Left or MouseButton.Middle)
                {
                    StopPointerGesture(confirmRoad: button.ButtonIndex == MouseButton.Left,
                        confirmDefenders: button.ButtonIndex == MouseButton.Left);
                }
                return;
            }
            if (!Map.Grid.TryCell(button.Position.X, button.Position.Y, out var cell))
            {
                return;
            }
            Map.TryMapPosition(button.Position, out var gridPosition);
            var position = gridPosition;
            if (Session.Preview is null && button.ButtonIndex is MouseButton.Left or MouseButton.Right)
            {
                bool actor = Map.TryPickSiegeActor(button.Position, out bool friendly, out int actorId);
                if (button.ButtonIndex == MouseButton.Left && button.ShiftPressed &&
                    !button.CtrlPressed && !button.AltPressed && !button.MetaPressed &&
                    Session.Game.Settlement?.Defenders.Any(unit => unit.Health > 0) == true)
                {
                    StopPointerGesture();
                    _defenderLasso = true;
                    _defenderLassoPoints.Add(button.Position);
                    Map.DefenderSelectionPath = _defenderLassoPoints;
                    if (actor && friendly) Session.SelectDefender(actorId, additive: true);
                    Map.QueueRedraw();
                    Map.AcceptEvent();
                    return;
                }
                if (button.ButtonIndex == MouseButton.Left && actor && (friendly || !button.ShiftPressed))
                {
                    if (friendly) Session.SelectDefender(actorId, button.ShiftPressed);
                    else Session.SelectEnemy(actorId);
                    Map.AcceptEvent();
                    return;
                }
                if (button.ButtonIndex == MouseButton.Right && actor && !friendly)
                {
                    Session.CommandSelectedDefenders(enemyId: actorId);
                    Map.AcceptEvent();
                    return;
                }
                if (button.ButtonIndex == MouseButton.Right && Session.SelectedDefenderIds.Count > 0)
                {
                    if (Map.TryMapPosition(button.Position, out var target)) Session.CommandSelectedDefenders(target);
                    else Session.SetMessage("Choose reachable ground or a visible enemy.", MessageKind.Error);
                    Map.AcceptEvent();
                    return;
                }
                if (button.ButtonIndex == MouseButton.Left && !button.ShiftPressed && Session.SelectedDefenderIds.Count > 0)
                    Session.ClearDefenderSelection();
            }
            Session.RememberWallPick(null);
            if (Session.Preview?.Kind == PlacementKind.WallRun &&
                Map.TryPickBuilding(button.Position, out _) &&
                Session.Game.Settlement?.Walls.FirstOrDefault(wall => wall.Id == Map.PickedWallId) is { IsTower: true } tower)
            {
                position = tower.Cell;
                Session.RememberWallPick(tower.Id);
            }
            else if ((!Session.FixedPlacementToolActive || Session.WallDefenseToolActive ||
                Session.Preview?.Kind is PlacementKind.RemoveWall or PlacementKind.Gate) && !Session.RoadToolActive &&
                button.ButtonIndex is MouseButton.Left or MouseButton.Right &&
                !button.ShiftPressed && !button.CtrlPressed && !button.AltPressed && !button.MetaPressed &&
                Map.TryPickBuilding(button.Position, out var buildingAnchor))
            {
                position = buildingAnchor;
                Session.RememberWallPick(Map.PickedWallId);
            }
            else if (Session.Preview is null && !Session.FixedPlacementToolActive && !Session.RoadToolActive &&
                button.ButtonIndex is MouseButton.Left or MouseButton.Right &&
                !button.ShiftPressed && !button.CtrlPressed && !button.AltPressed && !button.MetaPressed &&
                Map.TryPickFeature(button.Position, out var feature))
            {
                position = feature;
            }
            if (!Session.Game.Map.InBounds(position) &&
                button.ButtonIndex is MouseButton.Left or MouseButton.Middle or MouseButton.Right)
            {
                return;
            }
            bool pendingObject = Map.PerspectiveEnabled && Map.Perspective is { } objectView &&
                !objectView.IsMapObjectPresented(position);
            bool harvestTile = Session.Preview is null && button.ButtonIndex == MouseButton.Right &&
                (Session.Game.CanHarvest(position, false) || Session.Game.CanHarvest(position, true));
            if (pendingObject && !harvestTile && button.ButtonIndex is MouseButton.Left or MouseButton.Right &&
                !(button.ButtonIndex == MouseButton.Right && Session.FixedPlacementToolActive) &&
                (Session.Preview is not null || button.ButtonIndex == MouseButton.Right))
            {
                if (button.ButtonIndex != MouseButton.Right)
                    Session.SetMessage("This plot's objects are updating; try again when the view is ready.", MessageKind.Info);
                Map.AcceptEvent();
                return;
            }
            switch (button.ButtonIndex)
            {
                case MouseButton.Left:
                    if (Session.RoadToolActive)
                    {
                        Session.UpdateDrag(position);
                        var preview = Session.Preview!;
                        if (preview.Quote.Cells == 0 && preview.RoadStroke?.Count == 1 &&
                            Session.Game.Map.RoadTypeAt(Session.Cursor.X, Session.Cursor.Y)?.Rank >= preview.Road?.Rank)
                        {
                            Session.BeginDrag(position);
                            Session.SetMessage("Road start set. Click an endpoint to build; Esc finishes.");
                        }
                        else Session.ConfirmPreview();
                        _pointer = button.Position;
                        _selecting = true;
                        _panning = false;
                        _roadPointerPlacement = true;
                        _roadPointerMoved = false;
                        _roadPressPosition = button.Position;
                        break;
                    }
                    if (Session.FixedPlacementToolActive)
                    {
                        UpdateSettlementGateFacing();
                        Session.MoveFixedPlacement(position);
                        Session.ConfirmPreview();
                        break;
                    }
                    _pointer = button.Position;
                    _selecting = Session.RoadToolActive || button.ShiftPressed || button.CtrlPressed || button.AltPressed || button.MetaPressed;
                    _panning = !_selecting;
                    if (_selecting) Session.BeginDrag(position, extend: button.ShiftPressed && !button.CtrlPressed && !button.AltPressed && !button.MetaPressed);
                    else
                    {
                        if (Map.PerspectiveEnabled && Map.Perspective is { } perspective)
                        {
                            perspective.RememberSelectionSurface(position);
                        }
                        if (!pendingObject) Session.SelectCell(position);
                        else Session.SetMessage("This area's objects are updating; dragging remains available.", MessageKind.Info);
                        _panAnchor = gridPosition;
                        if (Map.PerspectiveEnabled) _perspectivePanAnchor = Map.BeginPerspectivePan(button.Position);
                    }
                    break;
                case MouseButton.Middle:
                    _panning = true;
                    _panAnchor = position;
                    if (Map.PerspectiveEnabled) _perspectivePanAnchor = Map.BeginPerspectivePan(button.Position);
                    break;
                case MouseButton.Right:
                    if (Session.RoadToolActive)
                    {
                        Session.BeginDrag(position);
                        break;
                    }
                    if (Session.FixedPlacementToolActive)
                    {
                        Session.CancelPreview();
                        break;
                    }
                    bool wallContext = Session.WallStatus(position) is not null;
                    if (wallContext || Session.Game.Map.BuildingAt(position.X, position.Y) is not null)
                    {
                        Session.PrepareContextMenuAt(position);
                        _constructionContextCell = position;
                        _constructionContextGame = Session.Game;
                        if (wallContext) Session.ShowWallStatus(position);
                        else Session.ShowBuildingStatus(position);
                    }
                    else Session.TryShowHarvestContext(position);
                    break;
                case MouseButton.WheelUp:
                case MouseButton.WheelDown:
                    int direction = button.ButtonIndex == MouseButton.WheelUp ? -1 : 1;
                    if ((button.ShiftPressed || button.AltPressed) && !button.CtrlPressed && !button.MetaPressed)
                        Session.ScrollChars(direction * ScrollStep, 0);
                    else
                        Map.ZoomBy(-direction, button.Position);
                    break;
                case MouseButton.WheelLeft: Session.ScrollChars(-ScrollStep, 0); break;
                case MouseButton.WheelRight: Session.ScrollChars(ScrollStep, 0); break;
            }
            _lastInput = $"Mouse {button.ButtonIndex} {cell}";
            Map.AcceptEvent();
        }
        else if (input is InputEventMouseMotion motion)
        {
            if (_defenderLasso)
            {
                UpdateDefenderLasso(motion.Position);
                Map.AcceptEvent();
                return;
            }
            _pointer = motion.Position;
            _hover = new Rect2(Vector2.Zero, Map.Size).HasPoint(motion.Position);
            if (_panning)
            {
                if (Map.PerspectiveEnabled) Map.PanPerspective(_perspectivePanAnchor, motion.Position);
                else
                {
                    var cell = PointerCell(motion.Position);
                    Session.PanCamera(_panAnchor, cell.X, cell.Y);
                }
            }
            else if (Session.FixedPlacementToolActive)
            {
                if (Session.WallPlacementStartTower is { } startTower && Map.PerspectiveEnabled &&
                    Map.Perspective is { } view && Map.TryPickBuilding(motion.Position, out _) &&
                    Map.PickedWallId == startTower.Id)
                {
                    var point = view.GroundPlanePoint(motion.Position, view.WallTop(startTower).Y);
                    Session.RememberWallPick(startTower.Id);
                    Session.MoveFixedPlacement(new((int)Math.Floor(point.X), (int)Math.Floor(point.Z)));
                }
                else if ((Session.WallDefenseToolActive || Session.Preview?.Kind is PlacementKind.RemoveWall or PlacementKind.Gate) &&
                    Map.TryPickBuilding(motion.Position, out var wall))
                {
                    Session.RememberWallPick(Map.PickedWallId);
                    Session.MoveFixedPlacement(wall);
                }
                else if (Map.TryMapPosition(motion.Position, out var world))
                {
                    Session.RememberWallPick(null);
                    Session.MoveFixedPlacement(world);
                }
            }
            else if (_selecting)
            {
                if (_roadPointerPlacement)
                    _roadPointerMoved |= motion.Position.DistanceSquaredTo(_roadPressPosition) >= 16;
                if (Map.TryMapPosition(motion.Position, out var world)) Session.UpdateDrag(world);
            }
            else if (Session.RoadToolActive && Map.TryMapPosition(motion.Position, out var roadEndpoint))
                Session.UpdateDrag(roadEndpoint);
            Map.AcceptEvent();
        }
    }

    private void UpdateDefenderLasso(Vector2 point)
    {
        if (_defenderLassoPoints.Count == 0 || _defenderLassoPoints[^1].DistanceSquaredTo(point) >= 9)
            _defenderLassoPoints.Add(point);
        Map.QueueRedraw();
    }

    private void StopPointerGesture(bool confirmRoad = false, bool confirmDefenders = false)
    {
        if (_defenderLasso)
        {
            if (confirmDefenders && Session.Prompt is null && Session.Preview is null && _defenderLassoPoints.Count >= 3)
            {
                var polygon = _defenderLassoPoints.ToArray();
                var ids = Session.Game.Settlement?.Defenders.Where(unit => unit.Health > 0 &&
                    Map.DefenderSelectionPoint(unit) is { } point &&
                    new Rect2(Vector2.Zero, Map.Size).HasPoint(point) &&
                    Geometry2D.IsPointInPolygon(point, polygon)).Select(unit => unit.Id).ToArray() ?? [];
                if (ids.Length > 0) Session.SelectDefenders(ids, additive: true);
                else Session.SetMessage("No defenders inside the selection circle.", MessageKind.Info);
            }
            _defenderLasso = false;
            _defenderLassoPoints.Clear();
            Map.DefenderSelectionPath = [];
            Map.QueueRedraw();
        }
        bool selecting = _selecting;
        bool commitRoad = confirmRoad && selecting && Session.RoadToolActive &&
            (!_roadPointerPlacement || _roadPointerMoved);
        _selecting = false;
        _roadPointerPlacement = false;
        _roadPointerMoved = false;
        _panning = false;
        _scroller.Reset();
        ResetTrackpadScroll();
        if (selecting)
        {
            Session.EndSelection();
            if (commitRoad) Session.ConfirmPreview();
        }
    }

    private void ResetTrackpadScroll()
    {
        _trackpadX = _trackpadY = _trackpadZoom = 0;
        _pinchZoom = 0;
        _trackpadZoomLevel = Session.ZoomLevel;
    }

    private Pos PointerCell(Vector2 pointer) => new(
        Math.Clamp((int)(pointer.X / Map.Grid.PixelWidth), 0, Map.Grid.Columns - 1),
        Math.Clamp((int)(pointer.Y / Map.Grid.PixelHeight), 0, Map.Grid.Rows - 1));

    internal void EdgeScroll(double delta)
    {
        Session.RecordLoopGap((long)(delta * 1000));
        if (Map.MinimapJumpPending || !Session.MapNavigationAllowed ||
            _panning || _defenderLasso || !_selecting && (!Session.EdgeScrollEnabled || !_hover))
        {
            _scroller.Reset();
            return;
        }
        var cell = PointerCell(_pointer);
        var (dx, dy) = _scroller.Step(cell.X, cell.Y, Map.Grid.Columns, Map.Grid.Rows, Math.Min(delta, 0.25));
        if (dx == 0 && dy == 0) return;
        Session.ScrollChars(dx, dy);
        if (Map.TryMapPosition(_pointer, out var world))
        {
            if (Session.FixedPlacementToolActive) Session.MoveFixedPlacement(world);
            else if (_selecting) Session.UpdateDrag(world);
        }
    }
}
