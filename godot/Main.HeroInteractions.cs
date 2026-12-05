using Godot;

namespace TermCity.GodotApp;

public partial class Main
{
    private TerminalFrame _heroInteractionFrame = null!;
    private Label _heroInteractionLabel = null!;
    internal string HeroInteractionText => _heroInteractionLabel.Text;
    internal TerminalFrame HeroInteractionFrame => _heroInteractionFrame;

    private void CreateHeroInteractionHud(Font font)
    {
        _heroInteractionFrame = new TerminalFrame
        {
            Name = "HeroInteraction", JoinAdjacent = false, Visible = false,
            MouseFilter = MouseFilterEnum.Ignore, FocusMode = Control.FocusModeEnum.None,
        };
        _heroInteractionLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        _heroInteractionLabel.AddThemeFontOverride("font", font);
        _heroInteractionLabel.AddThemeFontSizeOverride("font_size", 12);
        _heroInteractionLabel.AddThemeColorOverride("font_color", new Color("#e5d49a"));
        _heroInteractionFrame.AddChild(_heroInteractionLabel);
        Map.AddChild(_heroInteractionFrame);
    }

    internal void UpdateHeroInteractionHud()
    {
        var target = !_heroPreparing && _focused ? Session.HeroEntrancePrompt(_heroYaw, _heroPitch) : null;
        if (target is { WallId: null } && Map.Perspective?.QuaterniusHouseMode == QuaterniusHouseMode.Current &&
            Session.Game.Map.BuildingAt(target.Owner % Session.Game.Map.Width, target.Owner / Session.Game.Map.Width)?.StandardHousePilot == true)
            target = null;
        _heroInteractionFrame.Visible = target is not null;
        if (target is null) return;
        if (_heroInteractionLabel.Text != target.Prompt) _heroInteractionLabel.Text = target.Prompt;
        _heroInteractionFrame.Size = _heroInteractionFrame.GetCombinedMinimumSize();
        _heroInteractionFrame.Position = new((Map.Size.X - _heroInteractionFrame.Size.X) / 2, Map.Size.Y / 2 + 30);
    }

    private void OperateHeroEntrance()
    {
        if (_heroPreparing || !_focused) return;
        UpdateHeroInteractionHud();
        if (!_heroInteractionFrame.Visible)
        {
            Session.SetMessage("Aim at a reachable physical door or gate.", TermCity.Core.Session.MessageKind.Warning);
            ShowHeroNotice("Aim at a reachable physical door or gate.");
            return;
        }
        var result = Session.InteractHeroEntrance(_heroYaw, _heroPitch);
        ShowHeroNotice(result.Message);
        UpdateHeroInteractionHud();
    }
}
