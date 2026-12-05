using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;

namespace TermCity.GodotApp;

public partial class CityMinimap
{
    private readonly HeroChartBackground _chartBackground = new();
    private ImageTexture? _chartTexture;
    private readonly List<HeroChartContact> _chartContacts = [];
    internal bool HeroChartActive => Session.HeroControlled && Session.Game.Hero is not null;
    internal int ChartBackgroundBuilds => _chartBackground.Builds;
    internal IReadOnlyList<HeroChartContact> ChartContacts => _chartContacts;
    internal Rect2 ChartPicture => Picture;
    internal HeroChartProjection ChartProjection => new(
        new(Session.Game.Hero!.X, Session.Game.Hero.Z), HeroLookYaw());

    internal Vector2 ChartScreenPoint(System.Numerics.Vector2 point)
    {
        var fraction = ChartProjection.Fraction(point);
        return ChartPicture.Position + new Vector2(fraction.X, fraction.Y) * ChartPicture.Size;
    }

    internal void RefreshHeroChart()
    {
        if (!HeroChartActive) _chartContacts.Clear();
        if (HeroChartActive) QueueRedraw();
    }

    private void DrawHeroChart()
    {
        var hero = Session.Game.Hero!;
        var map = Session.Game.Map;
        var projection = ChartProjection;
        var picture = ChartPicture;
        if (picture.Size.X <= 0) return;
        DrawRect(Picture, Colors.Black);
        if (_chartBackground.Update(map, projection.Center))
        {
            using var image = Image.CreateFromData(_chartBackground.Size, _chartBackground.Size,
                false, Image.Format.Rgb8, _chartBackground.Pixels);
            if (_chartTexture is null) _chartTexture = ImageTexture.CreateFromImage(image);
            else _chartTexture.Update(image);
        }
        var corners = new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down };
        var points = new Vector2[4];
        var uvs = new Vector2[4];
        for (int i = 0; i < corners.Length; i++)
        {
            points[i] = picture.Position + corners[i] * picture.Size;
            var world = projection.MapPoint(new(corners[i].X, corners[i].Y));
            var uv = _chartBackground.TexturePoint(world);
            uvs[i] = new(uv.X, uv.Y);
        }
        DrawPolygon(points, new[] { Colors.White }, uvs, _chartTexture);
        var center = picture.GetCenter();
        float radius = picture.Size.X / 2;
        var ink = new Color("#9caa9b");
        DrawArc(center, radius, 0, Mathf.Tau, 96, ink, 1, true);
        DrawArc(center, radius / 2, 0, Mathf.Tau, 64, new Color("#6a7769"), 1, true);
        var font = GetThemeDefaultFont();
        int fontSize = Math.Clamp(GetThemeDefaultFontSize() - 6, 12, 18);
        foreach (var (text, direction) in new (string, System.Numerics.Vector2)[]
            { ("N", new(0, -1)), ("E", new(1, 0)), ("S", new(0, 1)), ("W", new(-1, 0)) })
        {
            var fraction = projection.Fraction(projection.Center + direction * HeroChartProjection.Radius);
            var point = center + (new Vector2(fraction.X, fraction.Y) - Vector2.One * .5f) * (picture.Size.X - 24);
            var size = font.GetStringSize(text, fontSize: fontSize);
            DrawString(font, point + new Vector2(-size.X / 2, font.GetAscent(fontSize) / 2),
                text, fontSize: fontSize, modulate: Colors.White);
        }
        DrawColoredPolygon([center + new Vector2(0, -6), center + new Vector2(4, 4),
            center + new Vector2(-4, 4)], Colors.White);
        _chartContacts.Clear();
        if (Session.PresentedSiege is not { } siege) return;
        if (siege.Cave is { } cave &&
            System.Numerics.Vector2.Distance(projection.Center, new(cave.Mouth.X + .5f, cave.Mouth.Y + .5f)) <= HeroChartProjection.Radius)
        {
            var point = ChartScreenPoint(new(cave.Mouth.X + .5f, cave.Mouth.Y + .5f));
            DrawCircle(point, 4, Colors.Black);
            DrawArc(point, 4, Mathf.Pi, Mathf.Tau, 12, new Color("#d2bea0"), 2);
            CaveMarkerPoint = point;
        }
        foreach (var enemy in siege.Enemies)
        {
            if (!projection.TryContact(map, hero, siege, enemy, out var contact)) continue;
            _chartContacts.Add(contact);
            var point = ChartScreenPoint(contact.Position);
            bool troll = enemy.Definition.IsTroll;
            var color = troll ? new Color("#c59bff") :
                enemy.Kind == SiegeEnemyKind.Orc ? new Color("#ffb347") : new Color("#ef7777");
            DrawCircle(point, 5, Colors.Black);
            if (troll)
                DrawColoredPolygon([point + new Vector2(0, -4), point + new Vector2(4, 3),
                    point + new Vector2(-4, 3)], color);
            else if (enemy.Kind == SiegeEnemyKind.Orc)
                DrawRect(new(point - Vector2.One * 3, Vector2.One * 6), color);
            else
                DrawColoredPolygon([point + Vector2.Up * 4, point + Vector2.Right * 4,
                    point + Vector2.Down * 4, point + Vector2.Left * 4], color);
            if (contact.Height != 0)
            {
                string text = contact.Height > 0 ? "^" : "v";
                var label = point + new Vector2(point.X > center.X ? -15 : 6, 4);
                DrawString(font, label, text, fontSize: fontSize, modulate: color);
            }
        }
        DrawPolyline(new[] { center + new Vector2(0, -6), center + new Vector2(4, 4),
            center + new Vector2(-4, 4), center + new Vector2(0, -6) }, Colors.White, 1, true);
    }
}
