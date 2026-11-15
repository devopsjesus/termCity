using Godot;
using TermCity.Core.Rendering;
using static TermCity.GodotApp.SettlementSmoke;

namespace TermCity.GodotApp;

internal static class HeroChartSmoke
{
    internal static void Verify(Main host)
    {
        var minimap = host.Minimap;
        bool controlled = host.Session.HeroControlled && host.Session.Game.Hero is not null;
        Require(minimap.HeroChartActive == controlled, "The field chart must follow possession, not founder selection.");
        var panel = Descendants(host).OfType<CityPanel>().Single();
        foreach (string name in new[] { "MinimapCameraControls", "MinimapZoomFrame" })
            Require(Descendants(panel).OfType<Control>().Single(node => node.Name == name).Visible == !controlled,
                "Only RTS may show minimap navigation controls.");
        Require(!Descendants(panel).OfType<Label>().Any(label => label.Name.ToString() is "HeroChartTitle" or "HeroChartKey"),
            "The field chart must not reserve space for a title, range text or legend.");
        var scroll = Descendants(panel).OfType<ScrollContainer>().Single();
        Require(scroll.VerticalScrollMode == (controlled ? ScrollContainer.ScrollMode.ShowNever : ScrollContainer.ScrollMode.Auto),
            "Possession must retain scrolling without a one-sided scrollbar gutter; RTS restores its normal scrollbar.");
        if (!controlled)
        {
            Require(minimap.ChartContacts.Count == 0, "Leaving possession must clear chart contacts.");
            return;
        }
        var hero = host.Session.Game.Hero!;
        Require(minimap.ChartScreenPoint(new(hero.X, hero.Z)).DistanceTo(minimap.ChartPicture.GetCenter()) < .001f,
            "The founder must remain exactly centered.");
        Require(minimap.ChartPicture.Size.X == minimap.ChartPicture.Size.Y && minimap.ChartPicture.Size.X >= 160 &&
            minimap.GetRect().Position.Y >= 0, "The chart must retain a readable, square content area.");
        Require(minimap.ChartPicture.Position.IsEqualApprox(Vector2.Zero) &&
            minimap.ChartPicture.Size.IsEqualApprox(minimap.Size) &&
            Math.Abs(minimap.Size.X - minimap.GetParent<Control>().Size.X) < 1 && minimap.ClipContents,
            $"The chart must fill its available inner area: chart={minimap.ChartPicture} control={minimap.Size} " +
            $"available={minimap.GetParent<Control>().Size} clipping={minimap.ClipContents}.");
        var frame = panel.GetParent<TerminalFrame>();
        var inside = frame.InnerBorderBounds;
        var chart = minimap.GetGlobalRect();
        float left = chart.Position.X - (frame.GlobalPosition.X + inside.Position.X);
        float right = frame.GlobalPosition.X + inside.End.X - chart.End.X;
        Require(Math.Abs(left - right) < 1,
            $"Chart padding must match inside the sidebar border: left={left:0.##} right={right:0.##}.");
        var expected = new HeroChartProjection(new(hero.X, hero.Z), host.Map.Perspective!.HeroLookYaw);
        var probe = new System.Numerics.Vector2(hero.X + 3, hero.Z - 2);
        Require(System.Numerics.Vector2.Distance(expected.Fraction(probe), minimap.ChartProjection.Fraction(probe)) < .00001f,
            "The chart must follow immediate camera look, including while authoritative yaw waits.");
        var camera = (host.Session.CameraX, host.Session.CameraY, host.Session.ZoomLevel);
        var point = minimap.Size / 2;
        minimap.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton
            { ButtonIndex = MouseButton.Left, Pressed = true, Position = point });
        minimap.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseMotion { Position = point + new Vector2(30, 20) });
        minimap.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton
            { ButtonIndex = MouseButton.Left, Pressed = false, Position = point });
        minimap.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton
            { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = point });
        Require(camera == (host.Session.CameraX, host.Session.CameraY, host.Session.ZoomLevel) &&
            !host.Map.MinimapJumpPending, "The field chart must never navigate the RTS camera.");
    }

    internal static async Task Run(Main host, string? capture)
    {
        var game = host.Session.Game;
        var view = host.Map.Perspective!;
        bool paused = game.Paused;
        game.Paused = true;
        var drain = System.Diagnostics.Stopwatch.StartNew();
        while (host.Session.BackgroundSimulationPending || host.Session.PendingSimulationSeconds > 0)
        {
            Require(drain.Elapsed.TotalSeconds < 15, "Chart validation could not drain simulation.");
            host.Session.UpdateResponsive(0);
            await Frames(host);
        }
        var originalSize = host.GetWindow().Size;
        int originalFont = host.FontSize;
        float yaw = view.HeroLookYaw, pitch = view.HeroLookPitch;
        int builds = host.Minimap.ChartBackgroundBuilds;
        int textures = host.Minimap.TextureBuilds;
        var originalContacts = host.Minimap.ChartContacts.ToArray();
        try
        {
            for (int i = 0; i < 8; i++)
            {
                game.Paused = false;
                host._Input(new InputEventMouseMotion
                    { Relative = new((view.HeroLookYaw - i * Mathf.Pi / 4) / .0025f, 0) });
                game.Paused = true;
                await Frames(host);
                Verify(host);
                Require(host.Minimap.ChartContacts.SequenceEqual(originalContacts),
                    "Looking around while paused must not move or refilter stationary world contacts.");
                if (i is 0 or 1)
                    await Capture(host, capture is null ? null : Path.ChangeExtension(capture, $".chart-heading-{i}.png"));
            }
            Require(host.Minimap.ChartBackgroundBuilds == builds && host.Minimap.TextureBuilds == textures,
                "Look-only chart updates must reuse both local and RTS background textures.");
            var position = game.Hero!.Position;
            host.GetWindow().EmitSignal(Window.SignalName.FocusExited);
            game.Paused = false;
            await Frames(host);
            Verify(host);
            Require(game.Hero.Position == position && host.Minimap.ChartContacts.SequenceEqual(originalContacts),
                "Focus loss must freeze chart positions without hiding awareness.");
            long tick = game.Hero.Tick;
            host.GetWindow().EmitSignal(Window.SignalName.FocusEntered);
            var resumed = System.Diagnostics.Stopwatch.StartNew();
            while (game.Hero.Tick == tick)
            {
                Require(resumed.Elapsed.TotalSeconds < 5, "Focus restoration must resume authoritative input.");
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            game.Paused = true;
            foreach (var (size, font) in new[] { (new Vector2I(800, 800), Main.MinFontSize),
                (new Vector2I(1400, 1400), Main.MaxFontSize) })
            {
                host.GetWindow().Size = size;
                host.SetFontSize(font);
                await Frames(host);
                Verify(host);
                HeroSmoke.VerifyAttributeHud(host);
                var scroll = Descendants(host).OfType<CityPanel>().Single().GetChild<ScrollContainer>(0);
                var bar = scroll.GetVScrollBar();
                if (bar.MaxValue > bar.Page)
                {
                    scroll.ScrollVertical = 32;
                    await Frames(host);
                    Require(scroll.ScrollVertical > 0, "Hidden hero-mode scrollbar must still allow sidebar scrolling.");
                    scroll.ScrollVertical = 0;
                    await Frames(host);
                }
                await Capture(host, capture is null ? null : Path.ChangeExtension(capture, $".chart-{font}.png"));
            }
        }
        finally
        {
            host.GetWindow().EmitSignal(Window.SignalName.FocusEntered);
            host.SetFontSize(originalFont);
            host.GetWindow().Size = originalSize;
            game.Paused = false;
            host._Input(new InputEventMouseMotion
                { Relative = new((view.HeroLookYaw - yaw) / .0025f, (view.HeroLookPitch - pitch) / .0025f) });
            game.Paused = paused;
            await Frames(host);
            await FocusWindow(host);
        }
        GD.Print($"TERMCITY_HERO_CHART_OK headings=8 read-only=true background-builds={host.Minimap.ChartBackgroundBuilds - builds}");
    }
}
