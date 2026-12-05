using Godot;

namespace TermCity.GodotApp;

internal sealed partial class StartupScreen : Control
{
    private readonly Label _status;

    internal StartupScreen(Font font)
    {
        Name = "StartupScreen";
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 100;
        var background = new ColorRect { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(background);
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var frame = new TerminalFrame { JoinAdjacent = false, Theme = new Theme { DefaultFont = font, DefaultFontSize = 18 } };
        center.AddChild(frame);
        var content = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", 10);
        frame.AddChild(content);
        var title = new Label { Text = "TERMCITY", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeColorOverride("font_color", new Color("#ffe066"));
        title.AddThemeFontSizeOverride("font_size", 26);
        content.AddChild(title);
        content.AddChild(new StartupGoblin());
        _status = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        content.AddChild(_status);
    }

    internal void SetStatus(string status) => _status.Text = status;
}

internal sealed partial class StartupGoblin : Control
{
    private static readonly Color Ink = new("#182217");
    private static readonly Color Skin = new("#8eac60");
    private static readonly Color DarkSkin = new("#597440");
    private static readonly Color Leather = new("#79604a");
    private static readonly Color Boot = new("#40362e");
    private static readonly Vector2 RockCenter = new(326, 239);
    private static readonly Vector2[] Rock = [new(286, 241), new(298, 222), new(324, 213), new(351, 221),
        new(366, 238), new(355, 252), new(310, 256)];
    private static readonly Vector2[] RockLight = [new(286, 241), new(298, 222), new(324, 213),
        new(342, 221), new(324, 229), new(310, 244)];
    private static readonly Vector2[] RockShade = [new(310, 244), new(337, 234), new(366, 238),
        new(355, 252), new(310, 256), new(286, 241)];
    private readonly Texture2D _cave = LoadCave();
    private double _elapsed;

    internal StartupGoblin()
    {
        CustomMinimumSize = new(480, 225);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    private static Texture2D LoadCave()
    {
        const string path = "res://Assets/StartupCave.svg";
        if (Godot.FileAccess.FileExists(path))
        {
            var image = Image.LoadFromFile(path);
            if (image is not null && !image.IsEmpty()) return ImageTexture.CreateFromImage(image);
        }
        return ResourceLoader.Load<Texture2D>(path) ?? throw new IOException($"Could not load {path}.");
    }

    public override void _Process(double delta)
    {
        _elapsed = (_elapsed + delta) % 4;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var scale = Size / new Vector2(640, 300);
        DrawTextureRect(_cave, new Rect2(Vector2.Zero, Size), false);
        float lap = (float)(_elapsed * Math.Tau / 4);
        float stride = lap * 8;
        float depth = Mathf.Sin(lap);
        var ground = RockCenter + new Vector2(Mathf.Cos(lap) * 112, depth * 33);
        DrawSetTransform(ground * scale, 0, scale * (1 + depth * .08f));
        DrawCircle(Vector2.Zero, 12, new Color("#302f27"));
        DrawRunner(-Mathf.Sin(lap), stride, depth);
        if (depth < 0)
        {
            DrawSetTransform(Vector2.Zero, 0, scale);
            DrawColoredPolygon(Rock, new Color("#77715b"));
            DrawColoredPolygon(RockLight, new Color("#97917a"));
            DrawColoredPolygon(RockShade, new Color("#514e41"));
        }
    }

    private void DrawRunner(float facing, float stride, float depth)
    {
        float swing = Mathf.Sin(stride);
        float bob = Mathf.Abs(Mathf.Cos(stride)) * 4;
        var hip = new Vector2(0, -17 - bob);
        var shoulder = hip + new Vector2(facing * 6, -12);
        var head = shoulder + new Vector2(facing * 3, -9);
        void Limb(Vector2 joint, float phase, bool arm, Color color, float side)
        {
            float travel = Mathf.Sin(phase);
            var start = joint + new Vector2(side, 0);
            var middle = start + new Vector2(facing * (travel * 5 + (arm ? -3 : 3)), arm ? 5 : 8);
            var tip = start + new Vector2(facing * travel * (arm ? 9 : 12),
                arm ? 9 : 16 - Mathf.Max(0, Mathf.Cos(phase)) * 8);
            DrawLine(start, middle, Ink, 7, true);
            DrawLine(middle, tip, Ink, 7, true);
            DrawLine(start, middle, color, 4, true);
            DrawLine(middle, tip, arm ? color : Boot, 4, true);
            DrawCircle(tip, arm ? 2.5f : 3.5f, arm ? color : Boot, antialiased: true);
        }
        Limb(hip, stride + Mathf.Pi, false, Leather, -3);
        Limb(shoulder, stride, true, DarkSkin, -3);
        DrawLine(hip, shoulder, Ink, 16, true);
        DrawLine(hip, shoulder, Leather, 12, true);
        DrawLine(hip + new Vector2(-5, 1), hip + new Vector2(5, 1), Boot, 3, true);
        Limb(hip, stride, false, Leather, 3);
        Limb(shoulder, stride + Mathf.Pi, true, Skin, 3);
        DrawColoredPolygon([head + new Vector2(-5, 2), head + new Vector2(-17, -8 + swing),
            head + new Vector2(-9, -9), head + new Vector2(9, -9),
            head + new Vector2(17, -8 - swing), head + new Vector2(5, 2)], DarkSkin);
        DrawCircle(head, 9.5f, Ink, antialiased: true);
        DrawCircle(head, 8, Skin, antialiased: true);
        if (depth < .35f)
        {
            var nose = head + new Vector2(facing * 6, 2);
            DrawCircle(nose, 3, DarkSkin, antialiased: true);
            DrawCircle(nose + new Vector2(-facing * 2, -4), 1.5f, Ink, antialiased: true);
        }
    }
}
