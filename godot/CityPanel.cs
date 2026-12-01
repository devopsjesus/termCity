using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;

namespace TermCity.GodotApp;

public partial class CityPanel : Control
{
    public GameSession Session { get; set; } = null!;
    public Action<int> ZoomBy { get; set; } = null!;
    public Action TiltMap { get; set; } = null!;
    public Action RotateMap { get; set; } = null!;
    public Func<(float Azimuth, float Elevation)?> CameraOrientation { get; set; } = () => null;
    public Func<Vector2[]?> CameraFootprint { get; set; } = () => null;
    public Func<Vector2[]?> PendingCameraFootprint { get; set; } = () => null;
    public Func<float> HeroLookYaw { get; set; } = () => 0;
    public Action<Pos>? JumpFromMinimap { get; set; }
    public CityMinimap Minimap { get; private set; } = null!;
    private readonly List<Label> _cityCells = [];
    private GridContainer _cityTable = null!;
    private VBoxContainer _selectedBuilding = null!;
    private Label _selectedBuildingName = null!;
    private GridContainer _buildingTable = null!;
    private readonly List<Label> _buildingCells = [];
    private Label _zoom = null!;
    private Control _cameraControls = null!, _zoomFrame = null!;
    private ScrollContainer _scroll = null!;
    private bool _heroChartVisible;
    private VBoxContainer _nextWave = null!;
    private Label _nextWaveHeading = null!;
    private Label _nextWaveCountdown = null!;
    private ProgressBar _nextWaveProgress = null!;
    private readonly StyleBoxFlat _nextWaveFill = new();
    private VBoxContainer _content = null!;
    private GridContainer _top = null!;
    private readonly List<Label> _headings = [];
    private readonly List<Button> _zoomButtons = [];
    private readonly List<VBoxContainer> _groups = [];
    private bool _fitting;
    private float _fittedHeight = -1;
    private float _fittedWidth = -1;
    private int _fittedCells = -1;
    private static readonly Color HeadingColor = new("#70b7ff");
    private const int CityFontSize = 22;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(CitySplit.MinimumSidebar - TerminalFrame.Inset * 2, 0);
        _content = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _content.AddThemeConstantOverride("separation", 4);
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        _scroll = scroll;
        scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(scroll);
        scroll.AddChild(_content);
        _top = new GridContainer { Columns = 1, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _top.AddThemeConstantOverride("h_separation", 4);
        _top.AddThemeConstantOverride("v_separation", 4);
        _content.AddChild(_top);
        var overview = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        Minimap = new CityMinimap { Session = Session, CameraOrientation = CameraOrientation,
            CameraFootprint = CameraFootprint, PendingCameraFootprint = PendingCameraFootprint,
            JumpRequested = JumpFromMinimap, HeroLookYaw = HeroLookYaw };
        Minimap.SetHeight(120);
        var cameraControls = new HBoxContainer
        {
            Name = "MinimapCameraControls",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        _cameraControls = cameraControls;
        var tilt = new Button
        {
            Name = "MinimapTilt",
            Text = "TILT",
            FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Cycle map tilt: 20° / 35° / 50°"
        };
        var rotate = new Button
        {
            Name = "MinimapRotate",
            Text = "ROTATE",
            FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Rotate map 90° clockwise; Shift+[ / Shift+] rotate the map during building placement"
        };
        tilt.Pressed += () => { if (Session.MapNavigationAllowed) TiltMap(); };
        rotate.Pressed += () => { if (Session.MapNavigationAllowed) RotateMap(); };
        cameraControls.AddChild(tilt);
        cameraControls.AddChild(rotate);
        foreach (var button in new[] { tilt, rotate })
        {
            button.AddThemeFontSizeOverride("font_size", 22);
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            {
                var style = new StyleBoxFlat { BgColor = Colors.Black, BorderColor = Colors.White };
                style.SetBorderWidthAll(1);
                style.SetContentMarginAll(4);
                button.AddThemeStyleboxOverride(state, style);
            }
        }
        overview.AddChild(cameraControls);
        var zoomControls = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        var zoomOut = new Button { Name = "MinimapZoomOut", Text = "[-]", FocusMode = FocusModeEnum.None };
        zoomOut.Pressed += () => { if (Session.MapNavigationAllowed) ZoomBy(-1); };
        _zoom = new Label
        {
            Name = "ZoomIndicator",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _zoom.AddThemeFontSizeOverride("font_size", 24);
        var zoomIn = new Button { Name = "MinimapZoomIn", Text = "[+]", FocusMode = FocusModeEnum.None };
        zoomIn.Pressed += () => { if (Session.MapNavigationAllowed) ZoomBy(1); };
        zoomControls.AddChild(zoomOut);
        zoomControls.AddChild(_zoom);
        zoomControls.AddChild(zoomIn);
        _zoomButtons.AddRange([zoomOut, zoomIn]);
        foreach (var button in _zoomButtons)
        {
            button.Alignment = HorizontalAlignment.Center;
            button.AddThemeFontSizeOverride("font_size", 24);
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            {
                var style = (StyleBox)button.GetThemeStylebox(state).Duplicate();
                style.SetContentMarginAll(2);
                button.AddThemeStyleboxOverride(state, style);
            }
        }
        var zoomFrame = new PanelContainer { Name = "MinimapZoomFrame" };
        _zoomFrame = zoomFrame;
        var zoomStyle = new StyleBoxFlat { BgColor = Colors.Black, BorderColor = Colors.White };
        zoomStyle.SetBorderWidthAll(1);
        zoomStyle.SetContentMarginAll(1);
        zoomFrame.AddThemeStyleboxOverride("panel", zoomStyle);
        zoomFrame.AddChild(zoomControls);
        overview.AddChild(zoomFrame);
        overview.AddChild(Minimap);
        _top.AddChild(overview);
        _nextWave = new VBoxContainer
        {
            Name = "NextWaveSection", Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _nextWave.AddChild(Heading("NEXT WAVE"));
        _nextWaveHeading = _headings[^1];
        _nextWaveCountdown = new Label
        {
            Name = "NextWaveCountdown", CustomMinimumSize = new Vector2(0, 28),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _nextWaveCountdown.AddThemeFontSizeOverride("font_size", 22);
        _nextWaveCountdown.ClipText = true;
        _nextWaveCountdown.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _nextWave.AddChild(_nextWaveCountdown);
        _nextWaveProgress = new ProgressBar
        {
            Name = "NextWaveProgress", MinValue = 0, MaxValue = 1, Step = 0.001,
            ShowPercentage = false, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, ResourceGauge.BarHeight),
            MouseFilter = MouseFilterEnum.Stop,
        };
        var waveTrack = new StyleBoxFlat { BgColor = Colors.Black, BorderColor = Colors.White };
        waveTrack.SetBorderWidthAll(1);
        _nextWaveProgress.AddThemeStyleboxOverride("background", waveTrack);
        _nextWaveProgress.AddThemeStyleboxOverride("fill", _nextWaveFill);
        _nextWave.AddChild(_nextWaveProgress);
        _top.AddChild(_nextWave);
        _cityTable = CreateTable("CityTable", 2);
        var city = new VBoxContainer();
        city.AddChild(Heading("CITY"));
        city.AddChild(_cityTable);
        _content.AddChild(city);
        _selectedBuilding = new VBoxContainer
        {
            Name = "SelectedBuildingSection", Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        var buildingHeading = Heading("SELECTED BUILDING");
        buildingHeading.Name = "SelectedBuildingHeader";
        _selectedBuildingName = _headings[^1];
        _selectedBuildingName.Name = "SelectedBuildingName";
        _selectedBuildingName.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _selectedBuildingName.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _selectedBuilding.AddChild(buildingHeading);
        _buildingTable = CreateTable("SelectedBuildingTable", 2);
        _selectedBuilding.AddChild(_buildingTable);
        _content.AddChild(_selectedBuilding);
        _selectedBuilding.MinimumSizeChanged += () => { _fittedHeight = -1; FitContents(); };
        _groups.AddRange([overview, _nextWave, city, _selectedBuilding]);
        Resized += FitContents;
        Refresh();
        FitContents();
    }

    private bool Blocked => Session.Prompt is not null || Session.Preview is not null;
    private PanelContainer Heading(string text)
    {
        var label = new Label { Name = text[0] + text[1..].ToLowerInvariant() + "Heading", Text = text };
        label.AddThemeFontSizeOverride("font_size", 24);
        label.AddThemeColorOverride("font_color", HeadingColor);
        var cell = Main.Frame(label);
        var style = cell.GetThemeStylebox("panel");
        style.ContentMarginTop = style.ContentMarginBottom = 5;
        cell.Name = text + "HeaderCell";
        _headings.Add(label);
        return cell;
    }

    internal static GridContainer CreateTable(string name, int columns)
    {
        var table = new GridContainer { Name = name, Columns = columns, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        table.AddThemeConstantOverride("h_separation", 0);
        table.AddThemeConstantOverride("v_separation", 0);
        return table;
    }

    internal static PanelContainer CellStyle(int index, int columns)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var style = new StyleBoxFlat
        {
            BgColor = index / columns % 2 != 0 ? new Color("#101010") : Colors.Black,
            BorderColor = Colors.White,
            ContentMarginLeft = 4,
            ContentMarginRight = 4,
            ContentMarginTop = 2,
            ContentMarginBottom = 2,
        };
        style.SetBorderWidthAll(1);
        style.BorderWidthLeft = index % columns == 0 ? 1 : 0;
        style.BorderWidthTop = index < columns ? 1 : 0;
        panel.AddThemeStyleboxOverride("panel", style);
        return panel;
    }

    private void RefreshTable(GridContainer table, IReadOnlyList<SidebarCell[]> rows, List<Label> cells,
        bool interactive = true)
    {
        int count = (rows.Count * 2 + table.Columns - 1) / table.Columns * table.Columns;
        if (cells.Count != count)
        {
            foreach (var child in table.GetChildren())
            {
                table.RemoveChild(child);
                child.QueueFree();
            }
            cells.Clear();
            for (int index = 0; index < count; index++)
                cells.Add(AddCell(index));
        }
        for (int row = 0; row < rows.Count; row++)
            for (int column = 0; column < 2; column++)
            {
                var value = rows[row][column];
                var label = cells[row * 2 + column];
                label.Text = value.Text;
                label.TooltipText = value.Text;
                label.AddThemeColorOverride("font_color", ToColor(value.Color));
                string metric = rows[row][0].Text;
                bool showGauge = column == 1 && (metric is "Fuel" or "Water" || metric == "Grain" && Session.Game.GrainRequired);
                if (label.GetChildren().OfType<ResourceGauge>().SingleOrDefault() is { } existingGauge)
                    existingGauge.Visible = showGauge;
                if (showGauge)
                {
                    var gauge = label.GetChildren().OfType<ResourceGauge>().SingleOrDefault();
                    if (gauge is null)
                    {
                        gauge = new ResourceGauge { Name = metric + "Gauge" };
                        gauge.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                        label.AddChild(gauge);
                    }
                    var supply = metric == "Fuel" ? Session.Game.Services.Power : Session.Game.Services.Water;
                    gauge.SetLevel(metric == "Grain" ? SidebarReport.GrainLevel(Session.Game) : SidebarReport.SupplyLevel(supply));
                    label.TooltipText = metric == "Grain"
                        ? $"Grain: {value.Text}\nReserve target: {SidebarReport.GrainReserveTargetWeeks} weeks ({SidebarReport.GrainLevel(Session.Game):P0})\nHunger: {Session.Game.Hunger:P0} unmet food need"
                        : $"{metric}: {supply.Supply:N0} supplied / {supply.Demand:N0} needed ({SidebarReport.SupplyLevel(supply):P0})";
                    label.Text = "";
                    label.GetParent<Control>().TooltipText = label.TooltipText;
                    FitGauge(label);
                }
            }
        if (!interactive) AlignBuildingKeyColumn();

        Label AddCell(int index)
        {
            int column = index % 2;
            float minimumWidth = interactive ? (column == 0 ? 106 : 174) : (column == 0 ? 0 : 120);
            var label = new Label
            {
                ClipText = interactive,
                TextOverrunBehavior = interactive ? TextServer.OverrunBehavior.TrimEllipsis : TextServer.OverrunBehavior.NoTrimming,
                AutowrapMode = !interactive ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
                HorizontalAlignment = column == 0 || !interactive ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                CustomMinimumSize = new Vector2(minimumWidth, 0),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Stop,
            };
            label.AddThemeFontSizeOverride("font_size", interactive ? CityFontSize : 20);
            label.Resized += () => FitGauge(label);
            var cell = CellStyle(index, table.Columns);
            if (!interactive && column == 0) cell.SizeFlagsHorizontal = SizeFlags.Fill;
            if (interactive && index == 0) cell.Resized += AlignBuildingKeyColumn;
            cell.AddChild(label);
            table.AddChild(cell);
            if (!interactive)
            {
                label.VerticalAlignment = VerticalAlignment.Top;
                return label;
            }
            void OpenReport(Control control, InputEvent input)
            {
                if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } ||
                    Blocked || index / 2 >= rows.Count) return;
                Session.ShowReport(SidebarReport.ReportTabFor(cells[index - index % 2].Text));
                control.AcceptEvent();
            }
            label.MouseDefaultCursorShape = cell.MouseDefaultCursorShape = CursorShape.PointingHand;
            cell.MouseFilter = MouseFilterEnum.Stop;
            label.GuiInput += input => OpenReport(label, input);
            cell.GuiInput += input => OpenReport(cell, input);
            return label;
        }
    }

    private void AlignBuildingKeyColumn()
    {
        if (_cityCells.Count == 0 || _buildingCells.Count == 0) return;
        float width = _cityCells[0].GetParent<Control>().Size.X;
        if (width <= 0) return;
        for (int index = 0; index < _buildingCells.Count; index += 2)
            _buildingCells[index].GetParent<Control>().CustomMinimumSize = new Vector2(width, 0);
    }

    private static void FitGauge(Label label)
    {
        var gauge = label.GetChildren().OfType<ResourceGauge>().SingleOrDefault();
        if (gauge is null) return;
        gauge.OffsetRight = label.Text.Length == 0 ? 0 : -label.GetThemeFont("font").GetStringSize(label.Text,
            fontSize: label.GetThemeFontSize("font_size")).X - 6;
    }

    private static Color ToColor(Rgb color) => new(color.R / 255f, color.G / 255f, color.B / 255f);

    private void FitContents()
    {
        if (_content is null || Minimap is null || Size.Y <= 0 || _fitting) return;
        if (Math.Abs(_fittedHeight - Size.Y) < 0.01 && Math.Abs(_fittedWidth - Size.X) < 0.01 &&
            _fittedCells == _cityCells.Count)
            return;
        _fitting = true;
        try
        {
            float mapHeight = Size.X;
            _top.Columns = 1;
            int columns = 2;
            if (_cityTable.Columns != columns)
            {
                _cityTable.Columns = columns;
                _cityCells.Clear();
                RefreshTable(_cityTable, SidebarReport.CityRows(Session.Game), _cityCells);
            }
            for (int index = 0; index < _cityCells.Count; index++)
            {
                _cityCells[index].CustomMinimumSize = new Vector2(index % 2 == 0 ? 106 : 174, 0);
                var cellStyle = _cityCells[index].GetParent<Control>().GetThemeStylebox("panel");
                cellStyle.ContentMarginTop = cellStyle.ContentMarginBottom = 2;
            }
            foreach (var label in _cityCells) FitGauge(label);
            foreach (var group in _groups) group.AddThemeConstantOverride("separation", 4);
            float fixedHeight = _content.GetCombinedMinimumSize().Y - Minimap.CustomMinimumSize.Y;
            if (_selectedBuilding.Visible)
                fixedHeight -= _selectedBuilding.GetCombinedMinimumSize().Y + _content.GetThemeConstant("separation");
            float scrollSafeMapHeight = mapHeight - _scroll.GetVScrollBar().GetCombinedMinimumSize().X;
            Minimap.SetHeight(_heroChartVisible ? mapHeight : Math.Min(scrollSafeMapHeight, Math.Max(80, Size.Y - fixedHeight)));
            _fittedHeight = Size.Y;
            _fittedWidth = Size.X;
            _fittedCells = _cityCells.Count;
        }
        finally { _fitting = false; }

    }

    public void Refresh()
    {
        if (_cityTable is null) return;
        var game = Session.Game;
        bool waveVisibilityChanged = _nextWave.Visible != (game.Settlement is not null);
        _nextWave.Visible = game.Settlement is not null;
        if (game.Settlement is { } siege)
        {
            var status = SidebarReport.NextWaveStatus(game);
            string heading = game.Config.CaveScouting ? "CAVE ACTIVITY" : "NEXT WAVE";
            waveVisibilityChanged |= _nextWaveHeading.Text != heading;
            _nextWaveHeading.Text = heading;
            _nextWaveCountdown.Text = status.Text;
            _nextWaveCountdown.Modulate = _nextWaveFill.BgColor = ToColor(status.Color);
            bool showProgress = !game.Config.CaveScouting || siege.WaveNumber > 0;
            waveVisibilityChanged |= _nextWaveProgress.Visible != showProgress;
            _nextWaveProgress.Visible = showProgress;
            _nextWaveProgress.Value = siege.NextWaveFraction;
            string tooltip = status.Text + (game.Config.CaveScouting
                ? "\n\nScouts must see the settlement and return home before their cave prepares a raid. " +
                    "Pending scouts await launch or replacement. " +
                    "Reports remain known; raids also require the permanent 100-soul milestone. " +
                    "The bar appears after the first raid and tracks the next raid countdown. " +
                    "An expired countdown can still wait for a clear cave exit or a reachable approach. "
                : "\n\nThe bar empties as the siege countdown runs. ") +
                "It follows game speed and stops while the simulation is paused. " +
                "The next wave waits for the current attackers to be defeated." +
                (Session.ClockSuspended ? "\nCountdown paused." : "");
            _nextWaveCountdown.TooltipText = _nextWaveProgress.TooltipText = tooltip;
        }
        int previousCells = _cityCells.Count;
        string? selectedBuilding = SidebarReport.SelectedBuilding(Session);
        var buildingRows = SidebarReport.SelectedBuildingRows(Session);
        bool selectionChanged = _selectedBuilding.Visible != (selectedBuilding is not null) ||
            _selectedBuildingName.Text != (selectedBuilding ?? "") ||
            !buildingRows.SelectMany(row => row).Select(cell => (cell.Text, ToColor(cell.Color)))
                .SequenceEqual(_buildingCells.Select(label => (label.Text, label.GetThemeColor("font_color"))));
        _selectedBuilding.Visible = selectedBuilding is not null;
        _selectedBuildingName.Text = _selectedBuildingName.TooltipText = selectedBuilding ?? "";
        if (selectionChanged) RefreshTable(_buildingTable, buildingRows, _buildingCells, interactive: false);
        if (!ReferenceEquals(_cityRowsGame, game) || _cityRowsVersion != game.AnalysisVersion)
        {
            RefreshTable(_cityTable, SidebarReport.CityRows(game), _cityCells);
            _cityRowsGame = game;
            _cityRowsVersion = game.AnalysisVersion;
        }
        RefreshCamera();
        if (waveVisibilityChanged || selectionChanged) _fittedHeight = -1;
        if (waveVisibilityChanged || selectionChanged || previousCells != _cityCells.Count) FitContents();
    }

    public void RefreshCamera()
    {
        _zoom.Text = Session.ZoomLabel;
        Minimap.QueueRedraw();
    }

    internal void RefreshHeroChart()
    {
        bool visible = Minimap.HeroChartActive;
        if (visible != _heroChartVisible)
        {
            _heroChartVisible = visible;
            _scroll.VerticalScrollMode = visible ? ScrollContainer.ScrollMode.ShowNever : ScrollContainer.ScrollMode.Auto;
            _cameraControls.Visible = _zoomFrame.Visible = !visible;
            Minimap.StopDrag();
            Minimap.MouseFilter = visible ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
            Minimap.ClipContents = visible;
            _fittedHeight = -1;
            FitContents();
            Minimap.QueueRedraw();
        }
        if (visible && Minimap.Size.X > 0) Minimap.SetHeight(Minimap.Size.X);
        Minimap.RefreshHeroChart();
    }

    private CityGame? _cityRowsGame;
    private int _cityRowsVersion = -1;
}
