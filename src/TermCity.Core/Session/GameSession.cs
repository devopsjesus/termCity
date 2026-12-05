using System.Globalization;
using TermCity.Core.Buildings;
using TermCity.Core.Roads;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Session;

public enum MessageKind
{
    Info,
    Success,
    Error,
    Warning,
}

/// <summary>
/// Everything about the player's view of the game that is not simulation state: the cursor, the selected area,
/// the scrolled camera and the status message. Pure logic with no UI dependency so it is fully testable.
/// </summary>
public sealed partial class GameSession : IAsyncDisposable
{
    private const int ScrollMargin = 1;

    public const int MinZoom = -2;
    public const int MaxZoom = 1;
    public const double ThreeQuarterZoom = -.5;
    private static readonly double[] ZoomLevels = [MinZoom, -1, ThreeQuarterZoom, 0, MaxZoom];

    private bool _anchorFromShift;
    private Pos? _selectionOrigin;
    private Pos? _initialCameraTarget;
    private readonly bool _hasCustomStartupFocus;

    public GameSession(CityGame game, string? savePath = null, bool showGuide = false, Pos? initialCameraTarget = null,
        bool debugSiegeMode = false)
    {
        if (debugSiegeMode && !CityGame.DebugToolsAvailable)
            throw new InvalidOperationException("Debug siege mode requires a Debug build.");
        DebugSiegeMode = debugSiegeMode;
        SavePath = savePath ?? SaveGameStore.DefaultPath;
        Game = game;
        Game.Changed += OnGameChanged;
        Game.SiegeWaveStarted += ForwardSiegeWaveStarted;
        _hasCustomStartupFocus = initialCameraTarget.HasValue;
        Cursor = Clamp(initialCameraTarget ?? StartingPosition());
        ViewWidth = 80;
        ViewHeight = 24;
        CenterOn(Cursor);
        _initialCameraTarget = initialCameraTarget ?? (Game.Config.Scenario == CityScenario.Random
            ? HighwayGenerator.StartingSpur(Game.Map) : null);
        InitializeFeedback();
        if (showGuide)
        {
            Game.Paused = true;
            GuideVisible = Game.Config.Scenario == CityScenario.Random && !Game.GuideDismissed;
        }
        ShowHallDefeatIfNeeded();
    }

    public CityGame Game { get; private set; }
    public bool DebugSiegeMode { get; }
    public event Action? SiegeWaveStarted;

    private void ForwardSiegeWaveStarted()
    {
        SiegeWaveStarted?.Invoke();
        SynchronizePendingWaveSpeed();
    }

    public string SavePath { get; }

    public string SaveDisplayPath => DisplayPath(SavePath);

    public Pos Cursor { get; private set; }

    /// <summary>The cursor stays hidden until the player targets a cell or starts a placement.</summary>
    public bool HasCursor { get; private set; }

    /// <summary>The highlighted area, if any. Actions apply to this, or to the cursor cell when there is none.</summary>
    public CellRect? Selection { get; private set; }

    /// <summary>Set while a selection is being extended (mouse drag, Shift+arrows or Space mode).</summary>
    public Pos? Anchor { get; private set; }

    public int CameraX { get; private set; }

    public int CameraY { get; private set; }

    public int ViewWidth { get; private set; }

    public int ViewHeight { get; private set; }

    public string Message { get; private set; } = string.Empty;

    public MessageKind MessageKind { get; private set; } = MessageKind.Info;

    public event Action? Changed;

    /// <summary>Raised after a zone, road, building or demolition succeeds (used for the placement click sound).</summary>
    public event Action? Placed;

    /// <summary>Raised when only the camera moved (scrolling, panning, zooming), so just the map and minimap need redrawing.</summary>
    public event Action? CameraChanged;

    /// <summary>
    /// Raised when only the cursor or the selection changed. The side panels do not depend on either, so just the map
    /// and the status line need redrawing, which is much cheaper than a full redraw and makes clicks feel immediate.
    /// </summary>
    public event Action? SelectionChanged;

    public CellRect ActiveArea => Selection ?? BlockAt(Cursor);

    /// <summary>The part of the map currently on screen, in map cells.</summary>
    public CellRect ViewRect => new(CameraX, CameraY, VisibleCellsX, VisibleCellsY);

    // ---- Zoom -------------------------------------------------------------------------------------------------
    // Whole negative levels sample square blocks; the fractional step retains individual cells.

    public double ZoomLevel { get; private set; }
    public static bool IsValidZoom(double level) => Array.IndexOf(ZoomLevels, level) >= 0;

    /// <summary>Map cells (per side) summarised by one character when zoomed out; 1 otherwise.</summary>
    public int Stride => ZoomLevel <= -1 ? 1 << -(int)ZoomLevel : 1;

    public int VisibleCellsX => ViewWidth * Stride;

    public int VisibleCellsY => ZoomLevel < 0 ? ViewHeight * Stride : ViewHeight;

    /// <summary>The map magnification label; 0.75x retains individual-cell selection.</summary>
    public string ZoomLabel => ZoomLevel switch
    {
        ThreeQuarterZoom => "0.75x",
        < 0 => (1.0 / Stride).ToString("0.###", CultureInfo.InvariantCulture) + "x",
        > 0 => "2x",
        _ => "1x",
    };

    /// <summary>
    /// Zooms in (positive) or out (negative). The map cell under the view position (default: the centre) stays put.
    /// </summary>
    public void ZoomBy(int delta, int? viewX = null, int? viewY = null)
    {
        int index = Array.IndexOf(ZoomLevels, ZoomLevel);
        double level = ZoomLevels[(int)Math.Clamp((long)index + delta, 0, ZoomLevels.Length - 1)];
        if (level == ZoomLevel)
        {
            SetMessage(delta > 0 ? "Already zoomed in as far as it goes." : "Already zoomed out as far as it goes.");
            return;
        }

        SetZoom(level, viewX, viewY);
    }

    public void SetZoom(double level, int? viewX = null, int? viewY = null)
    {
        if (!double.IsFinite(level)) throw new ArgumentOutOfRangeException(nameof(level));
        bool singleBlock = Selection is { } selected && selected == BlockAt(Cursor);
        level = Math.Clamp(level, MinZoom, MaxZoom);
        if (!IsValidZoom(level)) throw new ArgumentOutOfRangeException(nameof(level), "Unsupported map zoom level.");
        int fx = viewX ?? ViewWidth / 2, fy = viewY ?? ViewHeight / 2;
        var focus = ScreenToMap(fx, fy);
        ZoomLevel = level;
        if (singleBlock) Selection = BlockAt(Cursor);
        CameraX = focus.X - ViewOffsetX(fx);
        CameraY = focus.Y - ViewOffsetY(fy);
        ClampCamera();
        Changed?.Invoke();
    }

    private int ViewOffsetX(int viewX) => viewX * Stride;

    private int ViewOffsetY(int viewY) => ZoomLevel < 0 ? viewY * Stride : viewY;

    /// <summary>The square of cells that one character covers when zoomed out (just the one cell otherwise).</summary>
    public CellRect BlockAt(Pos p)
    {
        int s = Stride;
        if (s == 1)
        {
            return CellRect.Single(p);
        }

        int x = p.X / s * s, y = p.Y / s * s;
        return new CellRect(x, y, Math.Min(s, Game.Map.Width - x), Math.Min(s, Game.Map.Height - y));
    }

    /// <summary>The area between two cells. Zoomed out it snaps outward to whole blocks.</summary>
    private CellRect MakeSelection(Pos a, Pos b)
    {
        if (Stride == 1)
        {
            return CellRect.FromCorners(a, b);
        }

        var first = BlockAt(a);
        var second = BlockAt(b);
        int left = Math.Min(first.X, second.X), top = Math.Min(first.Y, second.Y);
        int right = Math.Max(first.Right, second.Right), bottom = Math.Max(first.Bottom, second.Bottom);
        return new CellRect(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>Input diagnostics shown in the status bar (F12).</summary>
    public bool InputDebug { get; private set; }

    /// <summary>Milliseconds between the last two ticks of the application loop (about 20 when it is keeping up).</summary>
    public long LoopGapMs { get; private set; }

    /// <summary>The longest such gap since input debugging was switched on: a long one means the loop was stalled.</summary>
    public long LoopWorstGapMs { get; private set; }

    public void RecordLoopGap(long gapMs)
    {
        LoopGapMs = gapMs;
        LoopWorstGapMs = Math.Max(LoopWorstGapMs, gapMs);
    }

    public void ToggleInputDebug()
    {
        InputDebug = !InputDebug;
        LoopWorstGapMs = 0;
        SetMessage(InputDebug ? "Input debug on: the last mouse and key events are shown here." : "Input debug off.");
    }

    private void OnGameChanged()
    {
        _revision++;
        ShowHallDefeatIfNeeded();
        UpdateFeedback();
        if (_executingAction) _actionGameChanged = true;
        else Changed?.Invoke();
    }

    /// <summary>How long a message stays in the status line before it gives way to details of the cell under the cursor.</summary>
    public const int MessageDurationMs = 5000;

    private long _messageAt = Environment.TickCount64;

    public void SetMessage(string message, MessageKind kind = MessageKind.Info)
    {
        Message = message;
        MessageKind = kind;
        _messageAt = Environment.TickCount64;
        Changed?.Invoke();
    }

    /// <summary>Whether there is a recent message to show (otherwise the status line shows the cell under the cursor).</summary>
    public bool MessageVisible => Message.Length > 0 && Environment.TickCount64 - _messageAt < MessageDurationMs;

    // ---- Camera -----------------------------------------------------------------------------------------------

    public void SetViewport(int width, int height)
    {
        if (width <= 0 || height <= 0 || (width == ViewWidth && height == ViewHeight))
        {
            return;
        }

        ViewWidth = width;
        ViewHeight = height;
        if (_initialCameraTarget is { } target && !HasCursor)
        {
            CenterOn(target);
            if (_hasCustomStartupFocus) _initialCameraTarget = target;
            return;
        }
        if (_hasCustomStartupFocus && !HasCursor) ClampCamera();
        else FollowCursor();
    }

    /// <summary>Scrolls by whole map cells.</summary>
    public void ScrollCamera(int dx, int dy)
    {
        _initialCameraTarget = null;
        int x = CameraX, y = CameraY;
        CameraX += dx;
        CameraY += dy;
        ClampCamera();
        if (x != CameraX || y != CameraY)
        {
            CameraChanged?.Invoke();
        }
    }

    /// <summary>Scrolls by a number of visible cells at the current zoom.</summary>
    public void ScrollChars(int dx, int dy) => ScrollCamera(dx * Stride, dy * Stride);

    /// <summary>
    /// When on, resting the mouse pointer close to the edge of the map view scrolls the map. Off by default: it is easy
    /// to scroll by accident. (Dragging a selection to the edge always scrolls.)
    /// </summary>
    public bool EdgeScrollEnabled { get; private set; }

    public void ToggleEdgeScroll()
    {
        EdgeScrollEnabled = !EdgeScrollEnabled;
        SetMessage(EdgeScrollEnabled ? "Edge scrolling on." : "Edge scrolling off.");
    }

    /// <summary>
    /// Drags the map: moves the camera so that the map cell <paramref name="anchor"/> stays under the
    /// view position (viewX, viewY), like grabbing the map with a hand.
    /// </summary>
    public void PanCamera(Pos anchor, int viewX, int viewY)
    {
        _initialCameraTarget = null;
        int x = CameraX, y = CameraY;
        CameraX = anchor.X - ViewOffsetX(viewX);
        CameraY = anchor.Y - ViewOffsetY(viewY);
        ClampCamera();
        if (x != CameraX || y != CameraY)
        {
            CameraChanged?.Invoke();
        }
    }

    /// <summary>Moves the highlight cursor to a cell without selecting anything and without scrolling.</summary>
    public void PlaceCursor(Pos p)
    {
        ClearEnemySelection();
        HasCursor = true;
        Cursor = Clamp(p);
        Anchor = null;
        Selection = null;
        _selectionOrigin = null;
        SelectionChanged?.Invoke();
    }

    public void CenterOn(Pos p)
    {
        _initialCameraTarget = null;
        CameraX = p.X - VisibleCellsX / 2;
        CameraY = p.Y - VisibleCellsY / 2;
        ClampCamera();
        CameraChanged?.Invoke();
    }

    /// <summary>The map cell at a position in the map view (the top-left cell of the block when zoomed out).</summary>
    public Pos ScreenToMap(int viewX, int viewY) => new(CameraX + ViewOffsetX(viewX), CameraY + ViewOffsetY(viewY));

    private void ClampCamera()
    {
        int paddingX = CameraEdgePadding ? VisibleCellsX / 2 : 0;
        int paddingY = CameraEdgePadding ? VisibleCellsY / 2 : 0;
        CameraX = Math.Clamp(CameraX, -paddingX, Math.Max(-paddingX, Game.Map.Width - VisibleCellsX + paddingX));
        CameraY = Math.Clamp(CameraY, -paddingY, Math.Max(-paddingY, Game.Map.Height - VisibleCellsY + paddingY));

        // Zoomed out, blocks line up with multiples of the stride so they do not shift as the camera moves.
        CameraX -= CameraX % Stride;
        CameraY -= CameraY % Stride;
    }

    /// <summary>Allows map edges to reach the viewport center instead of stopping at its perimeter.</summary>
    public bool CameraEdgePadding { get; private set; }

    public void SetCameraEdgePadding(bool enabled)
    {
        if (CameraEdgePadding == enabled) return;
        CameraEdgePadding = enabled;
        ClampCamera();
        CameraChanged?.Invoke();
    }

    private void FollowCursor()
    {
        int cameraX = CameraX, cameraY = CameraY;
        int visibleX = VisibleCellsX, visibleY = VisibleCellsY;
        int marginX = Math.Min(ScrollMargin * Stride, Math.Max(0, (visibleX - 1) / 2));
        int marginY = Math.Min(ScrollMargin * Stride, Math.Max(0, (visibleY - 1) / 2));

        if (Cursor.X < CameraX + marginX)
        {
            CameraX = Cursor.X - marginX;
        }
        else if (Cursor.X > CameraX + visibleX - 1 - marginX)
        {
            CameraX = Cursor.X - (visibleX - 1 - marginX);
        }

        if (Cursor.Y < CameraY + marginY)
        {
            CameraY = Cursor.Y - marginY;
        }
        else if (Cursor.Y > CameraY + visibleY - 1 - marginY)
        {
            CameraY = Cursor.Y - (visibleY - 1 - marginY);
        }

        ClampCamera();
        if (cameraX != CameraX || cameraY != CameraY)
        {
            CameraChanged?.Invoke();
        }

        SelectionChanged?.Invoke();
    }

    // ---- Cursor and selection ---------------------------------------------------------------------------------

    private Pos Clamp(Pos p) => new(Math.Clamp(p.X, 0, Game.Map.Width - 1), Math.Clamp(p.Y, 0, Game.Map.Height - 1));

    /// <summary>Moves the highlight cursor. With <paramref name="extend"/> (Shift) the selection grows from where the cursor was.</summary>
    public void MoveCursor(int dx, int dy, bool extend = false) => MoveCursorCells(dx * Stride, dy * Stride, extend);

    private void MoveCursorCells(int dx, int dy, bool extend)
    {
        ClearEnemySelection();
        HasCursor = true;
        if (RoadToolActive)
        {
            Cursor = Clamp(Cursor.Offset(dx, dy));
            RefreshRoadLine();
            FollowCursor();
            return;
        }

        if (FixedPlacementToolActive)
        {
            MoveFixedPlacement(Cursor.Offset(dx, dy));
            return;
        }

        if (extend && Anchor is null)
        {
            Anchor = Cursor;
            _selectionOrigin = Cursor;
            _anchorFromShift = true;
        }
        else if (!extend && Anchor is not null && _anchorFromShift)
        {
            // Shift was let go: a plain move starts over.
            Anchor = null;
            Selection = null;
        }
        else if (!extend && Anchor is null)
        {
            Selection = null;
        }
        if (Selection is null && Anchor is null) _selectionOrigin = null;

        Cursor = Clamp(Cursor.Offset(dx, dy));
        if (Anchor is { } anchor)
        {
            Selection = MakeSelection(anchor, Cursor);
        }

        FollowCursor();
    }

    /// <summary>Moves the cursor a full screen length for the platform's jump-arrow shortcut.</summary>
    public void JumpCursor(int dirX, int dirY, bool extend = false) =>
        MoveCursorCells(dirX * Math.Max(1, VisibleCellsX - 1), dirY * Math.Max(1, VisibleCellsY - 1), extend);

    /// <summary>Single click: selects exactly one cell.</summary>
    public void SelectCell(Pos p)
    {
        ClearEnemySelection();
        HasCursor = true;
        Cursor = Clamp(p);
        Anchor = null;
        Selection = BlockAt(Cursor);
        _selectionOrigin = Cursor;
        FollowCursor();
    }

    /// <summary>
    /// Starts a drag selection. Shift-click replaces the endpoint relative to the original anchor,
    /// allowing the selected rectangle to shrink or extend in a different direction.
    /// </summary>
    public void BeginDrag(Pos p, bool extend = false)
    {
        ClearEnemySelection();
        HasCursor = true;
        if (RoadToolActive)
        {
            Cursor = RoadToolCell(p);
            _roadAnchor = Cursor;
            RefreshRoadLine();
            return;
        }

        var origin = extend ? _selectionOrigin ?? Cursor : Clamp(p);
        Cursor = Clamp(p);
        Anchor = origin;
        _selectionOrigin = origin;
        _anchorFromShift = false;
        Selection = MakeSelection(origin, Cursor);
        SelectionChanged?.Invoke();
    }

    public void UpdateDrag(Pos p)
    {
        if (RoadToolActive)
        {
            Cursor = RoadToolCell(p);
            RefreshRoadLine();
            return;
        }

        if (Anchor is not { } anchor)
        {
            return;
        }

        Cursor = Clamp(p);
        Selection = MakeSelection(anchor, Cursor);
        SelectionChanged?.Invoke();
    }

    /// <summary>Ends a drag or keyboard selection; the selected area stays highlighted.</summary>
    public void EndSelection()
    {
        Anchor = null;
        SelectionChanged?.Invoke();
    }

    /// <summary>S: starts keyboard selection at the cursor, or finishes it if already started.</summary>
    public void ToggleSelectionMode()
    {
        HasCursor = true;
        if (Anchor is null)
        {
            Anchor = Cursor;
            _selectionOrigin = Cursor;
            _anchorFromShift = false;
            Selection = BlockAt(Cursor);
            SetMessage("Selecting: move with the arrow keys, S to finish, Enter for the menu.");
        }
        else
        {
            Anchor = null;
            SetMessage(Selection is { } s ? $"Selected {s.Width}x{s.Height} ({s.Area} cells)." : string.Empty);
        }

        Changed?.Invoke();
    }

    public void ClearSelection()
    {
        HeroSelected = false;
        ClearEnemySelection();
        ClearPreview();
        Anchor = null;
        Selection = null;
        _selectionOrigin = null;
        SelectionChanged?.Invoke();
    }

    /// <summary>Makes sure a right-click at <paramref name="p"/> acts on a sensible area.</summary>
    public void PrepareContextMenuAt(Pos p)
    {
        if (Selection is { } sel && sel.Contains(p))
        {
            Cursor = Clamp(p);
            Anchor = null;
            SelectionChanged?.Invoke();
        }
        else
        {
            SelectCell(p);
        }
    }

    // ---- Actions ----------------------------------------------------------------------------------------------

    public ActionResult Zone(ZoneType zone)
    {
        HasCursor = true;
        var area = ActiveArea;
        if (zone != ZoneType.None && area.Area == 1 && Game.Map.Content.Buildings.ForZone(zone) is not null)
        {
            var size = Game.MinimumGrowthSize(zone);
            area = new(Math.Min(area.X, Game.Map.Width - size.Width),
                Math.Min(area.Y, Game.Map.Height - size.Height), size.Width, size.Height);
        }
        return Execute(() =>
        {
            var result = Game.Designate(area, zone);
            if (!result.Success || zone == ZoneType.None) return result;
            var diagnostic = GrowthDiagnostics.ForZone(Game, zone);
            return diagnostic.Status == GrowthStatus.NeedsSpace
                ? result with { Message = result.Message + " " + diagnostic.Message }
                : result;
        });
    }

    public ActionResult Dezone()
    {
        HasCursor = true;
        return Execute(() => Game.Dezone(ActiveArea));
    }

    public ActionResult BuildRoad(RoadType? type = null) => Execute(() =>
        SelectedWaterCrossing() is { } stroke ? Game.BuildRoad(stroke, type) : Game.BuildRoad(ActiveArea, type));

    public ActionResult Demolish() => Execute(() => Game.Demolish(ActiveArea));

    public ActionResult PlaceBuilding(BuildingType type) => Execute(() => Game.PlaceBuilding(type, ActiveArea),
        Game.PlanBuildings(type, ActiveArea).Select(area => Game.BuildingPlacementWarning(type, area))
            .FirstOrDefault(warning => warning is not null));

    public double LastActionSnapshotMilliseconds { get; private set; }
    private bool _executingAction, _actionGameChanged;

    private ActionResult Execute(Func<ActionResult> action, string? warning = null)
    {
        if (Game.Settlement?.HallDestroyed == true)
            return Complete(ActionResult.Fail("The settlement is lost. Load, restart, or start a new city."));
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        string snapshot = SaveGameStore.Serialize(Game);
        LastActionSnapshotMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        ActionResult result;
        _executingAction = WallToolActive;
        try { result = action(); }
        finally
        {
            _executingAction = false;
            if (_actionGameChanged)
            {
                _actionGameChanged = false;
                Changed?.Invoke();
            }
        }
        if (result.Success)
        {
            if (_undoHistory.Count == UndoLimit) _undoHistory.RemoveAt(0);
            _undoHistory.Add(snapshot);
        }

        return Complete(result, warning);
    }

    private ActionResult Complete(ActionResult result, string? warning = null)
    {
        if (result.Success)
        {
            Anchor = null;
            Selection = null;
            _selectionOrigin = null;
            Placed?.Invoke();
        }

        if (result.Success && warning is not null)
        {
            result = result with { Message = result.Message + " Warning: " + warning };
        }
        if (Prompt?.Title != MilestoneReport.Title || !result.Success)
            SetMessage(result.Message, !result.Success ? MessageKind.Error :
                warning is not null ? MessageKind.Warning : MessageKind.Success);
        return result;
    }

    public void TogglePause()
    {
        if (Game.Settlement?.HallDestroyed == true) return;
        Game.Paused = !ClockSuspended;
        _resumeWhileInteracting = !Game.Paused;
        SetMessage(Game.Paused ? "Paused." : "Resumed.");
        Game.NotifyStateChanged();
    }

    public void SetSpeed(GameSpeed speed)
    {
        if (HeroControlled)
        {
            SetMessage("Return to command view before changing time speed.", MessageKind.Warning);
            return;
        }
        Game.Speed = speed;
        Game.Paused = false;
        SetMessage($"Speed: {speed}.");
        Game.NotifyStateChanged();
    }

    // ---- Games ------------------------------------------------------------------------------------------------

    public bool QuickSave()
    {
        try
        {
            SynchronizeSimulation();
            SaveGameStore.Save(Game, SavePath, new SavedView(CameraX, CameraY, ZoomLevel)
                { CameraEdgePadding = CameraEdgePadding });
            _savedRevision = _revision;
            _savedAt = Game.ElapsedDays;
            SetMessage($"Game saved to {SavePath}", MessageKind.Success);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetMessage("Save failed: " + ex.Message, MessageKind.Error);
            return false;
        }
        catch (BackgroundSimulationException ex)
        {
            SetMessage("Save failed: " + ex.Message, MessageKind.Error);
            return false;
        }
    }

    public bool QuickLoad() => LoadFrom(SavePath);

    public bool LoadFrom(string path)
    {
        try
        {
            var loaded = SaveGameStore.Load(path, out var view, Game.Map.Content);
            ReplaceGame(loaded);
            if (view is not null)
            {
                CameraEdgePadding = view.CameraEdgePadding;
                ZoomLevel = view.ZoomLevel;
                CameraX = view.CameraX;
                CameraY = view.CameraY;
                ClampCamera();
                CameraChanged?.Invoke();
            }
            Game.Paused = true;
            _savedRevision = _revision;
            _savedAt = Game.ElapsedDays;
            SetMessage($"Loaded {path}. The game is paused; press P to resume.", MessageKind.Success);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            SetMessage("Load failed: " + ex.Message, MessageKind.Error);
            return false;
        }
    }

    public bool StartAtCurrentWeek { get; init; }

    public void NewGame(GameConfig config)
    {
        ReplaceGame(CityGame.New(config, startingDate: StartAtCurrentWeek ? DateTime.Now : null));
        Cursor = StartingPosition();
        SetZoom(1);
        CenterOn(Cursor);
        _initialCameraTarget = Game.Config.Scenario == CityScenario.Random
            ? HighwayGenerator.StartingSpur(Game.Map) : null;
        Game.Paused = true;
        GuideVisible = Game.Config.Scenario == CityScenario.Random;
        if (Game.Config.HallMaterialEconomy && !Game.GuideDismissed) ShowHallTutorial();
    }

    private void ReplaceGame(CityGame game, bool clearUndo = true)
    {
        _initialCameraTarget = null;
        ClearPreview();
        Prompt = null;
        _promptHistory.Clear();
        if (clearUndo) _undoHistory.Clear();
        Game.Changed -= OnGameChanged;
        Game.SiegeWaveStarted -= ForwardSiegeWaveStarted;
        Game = game;
        _resumeWhileInteracting = false;
        Game.Changed += OnGameChanged;
        Game.SiegeWaveStarted += ForwardSiegeWaveStarted;
        InitializeFeedback();
        GuideVisible = game.Config.Scenario == CityScenario.Random && !game.GuideDismissed;
        _autosaveElapsed = 0;
        Anchor = null;
        Selection = null;
        _selectionOrigin = null;
        HasCursor = false;
        Cursor = new Pos(Math.Min(Cursor.X, game.Map.Width - 1), Math.Min(Cursor.Y, game.Map.Height - 1));
        ClampCamera();
        FollowCursor();
        Game.Touch();
        if (Game.Config.CaveScouting) Game.Settlement?.RebindCaveNavigation(Game);
    }

    private Pos StartingPosition() => Game.Config.Scenario == CityScenario.Random
        ? HighwayGenerator.StartingSpur(Game.Map) ?? new Pos(Game.Map.Width / 2, Game.Map.Height / 2)
        : new Pos(Game.Map.Width / 2, Game.Map.Height / 2);
}
