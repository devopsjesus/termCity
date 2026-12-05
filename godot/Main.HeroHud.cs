using Godot;
using TermCity.Core.Simulation;

namespace TermCity.GodotApp;

public partial class Main
{
    private sealed record HeroAttributeBar(VBoxContainer Root, Label Label, ProgressBar Bar);
    private TerminalFrame _heroHud = null!, _heroManaHud = null!, _heroEquipmentHud = null!,
        _heroStatusHud = null!, _heroCommandHud = null!;
    private HeroAttributeBar _heroHealth = null!, _heroStamina = null!, _heroMana = null!, _heroAction = null!;
    private Label _heroEquipmentLabel = null!, _heroSelectionLabel = null!, _heroStatusLabel = null!,
        _heroCommandLabel = null!;
    private Font _heroHudFont = null!;
    private TerminalFrame[] _heroBottomFrames = [];
    internal ProgressBar HeroHealthBar => _heroHealth.Bar;
    internal ProgressBar HeroStaminaBar => _heroStamina.Bar;
    internal ProgressBar HeroManaBar => _heroMana.Bar;
    internal ProgressBar HeroActionBar => _heroAction.Bar;
    internal string HeroActionText => _heroAction.Label.Text;
    internal string HeroStatusText => _heroStatusLabel.Text;
    internal bool HeroManaVisible => _heroManaHud.Visible;
    internal bool HeroCompactVisible => _heroCommandHud.Visible;

    private void CreateHeroAttributeHud(Font font)
    {
        _heroHudFont = font;
        var vitals = HeroHudGroup("FounderHud", out _heroHud);
        _heroHealth = CreateHeroAttribute(vitals, "HeroHealth", HeroState.MaximumHealth, new("#d87575"));
        _heroStamina = CreateHeroAttribute(vitals, "HeroStamina", HeroState.MaximumStamina, new("#b8c67b"));
        var mana = HeroHudGroup("FounderMana", out _heroManaHud);
        _heroMana = CreateHeroAttribute(mana, "HeroMana", HeroRangedCombat.MaximumMana, new("#79afd9"));
        var equipment = HeroHudGroup("FounderEquipment", out _heroEquipmentHud);
        _heroEquipmentLabel = HeroHudLabel("HeroEquipment", new("#e5d49a"));
        _heroSelectionLabel = HeroHudLabel("HeroSelection", new("#b4b4b4"));
        equipment.AddChild(_heroEquipmentLabel);
        equipment.AddChild(_heroSelectionLabel);
        _heroAction = CreateHeroAttribute(equipment, "HeroAction", 1, new("#d7a65d"));
        var status = HeroHudGroup("FounderStatus", out _heroStatusHud);
        _heroStatusLabel = HeroHudLabel("HeroStatus", new("#e5d49a"));
        status.AddChild(_heroStatusLabel);
        var command = HeroHudGroup("FounderCommand", out _heroCommandHud);
        _heroCommandLabel = HeroHudLabel("HeroSummary", new("#e5d49a"));
        command.AddChild(_heroCommandLabel);
        _heroBottomFrames = [_heroHud, _heroManaHud, _heroEquipmentHud];
    }

    private VBoxContainer HeroHudGroup(string name, out TerminalFrame frame)
    {
        frame = new TerminalFrame { Name = name, JoinAdjacent = false, Visible = false,
            MouseFilter = MouseFilterEnum.Ignore, FocusMode = Control.FocusModeEnum.None };
        var content = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", 6);
        frame.AddChild(content);
        Map.AddChild(frame);
        return content;
    }

    private Label HeroHudLabel(string name, Color color)
    {
        var label = new Label { Name = name, MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontOverride("font", _heroHudFont);
        label.AddThemeFontSizeOverride("font_size", 12);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private HeroAttributeBar CreateHeroAttribute(VBoxContainer parent, string name, double maximum, Color color)
    {
        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        root.AddThemeConstantOverride("separation", 2);
        var label = HeroHudLabel(name + "Label", color);
        var bar = new ProgressBar
        {
            Name = name, MinValue = 0, MaxValue = maximum, Step = 0,
            ShowPercentage = false, CustomMinimumSize = new(0, 12),
            MouseFilter = MouseFilterEnum.Ignore, FocusMode = Control.FocusModeEnum.None,
        };
        var track = new StyleBoxFlat { BgColor = new("#151515"), BorderColor = Colors.White };
        track.SetBorderWidthAll(1);
        bar.AddThemeStyleboxOverride("background", track);
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = color });
        root.AddChild(label); root.AddChild(bar); parent.AddChild(root);
        return new(root, label, bar);
    }

    private static void SetHeroHudText(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    private static void SetHeroHudVisible(Control control, bool visible)
    {
        if (control.Visible != visible) control.Visible = visible;
    }

    private static void SetHeroHudBar(HeroAttributeBar control, double value, double maximum, string text)
    {
        if (control.Bar.MaxValue != maximum) control.Bar.MaxValue = maximum;
        if (control.Bar.Value != value) control.Bar.Value = value;
        SetHeroHudText(control.Label, text);
    }

    private void UpdateHeroAttributeHud(HeroState? hero, bool controlled)
    {
        SetHeroHudVisible(_heroHud, hero is not null && controlled);
        SetHeroHudVisible(_heroEquipmentHud, hero is not null && controlled);
        SetHeroHudVisible(_heroManaHud, hero is not null && controlled && hero.Weapon == HeroWeapon.FireBolt);
        SetHeroHudVisible(_heroCommandHud, hero is not null && !controlled);
        string notice = Session.FixedPlacementToolActive ? Session.FixedPlacementError ?? "" : "";
        if (notice.Length == 0 && Session.MessageVisible &&
            Session.MessageKind is TermCity.Core.Session.MessageKind.Error or TermCity.Core.Session.MessageKind.Warning)
            notice = Session.Message;
        if (hero is null)
        {
            SetHeroHudText(_heroStatusLabel, notice);
            SetHeroHudVisible(_heroStatusHud, notice.Length > 0);
            LayoutHeroAttributeHud();
            return;
        }
        SetHeroHudBar(_heroHealth, hero.Health, HeroState.MaximumHealth,
            $"HEALTH {hero.Health:0.#}/{HeroState.MaximumHealth:0}" +
            (hero.Incapacitated ? "  INCAPACITATED" : hero.Health < HeroState.MaximumHealth * .25 ? "  LOW" : ""));
        SetHeroHudBar(_heroStamina, hero.Stamina, HeroState.MaximumStamina,
            $"STAMINA {hero.Stamina:0.#}/{HeroState.MaximumStamina:0}" + (hero.Stamina < 25 ? "  LOW - ROLL" : ""));
        SetHeroHudBar(_heroMana, hero.Mana, HeroRangedCombat.MaximumMana,
            $"MANA {hero.Mana:0.#}/{HeroRangedCombat.MaximumMana:0}" +
            (hero.Mana < HeroRangedCombat.FireManaCost ? "  LOW - BOLT" : ""));
        SetHeroHudText(_heroEquipmentLabel, hero.Equipment.ToUpperInvariant());
        SetHeroHudText(_heroSelectionLabel, _heroWeaponChoice is { } choice && choice != hero.Weapon
            ? "SWITCH AFTER SWING" : "1 Sword | 2 Bow | 3 Bolt | Wheel");
        SetHeroHudVisible(_heroAction.Root, hero.Weapon != HeroWeapon.SwordShield);
        if (hero.Weapon == HeroWeapon.Bow)
        {
            string action = hero.IsClimbing ? "UNAVAILABLE - NEEDS BOTH HANDS" :
                hero.RangedCooldown > 0 ? $"NOCKING {hero.RangedCooldown:0.0}s" :
                hero.BowDrawSeconds < HeroRangedCombat.MinimumDrawSeconds
                    ? hero.BowDrawSeconds > 0 ? "DRAWING - NOT READY" : "HOLD LEFT TO DRAW"
                    : "RELEASE LEFT TO FIRE";
            SetHeroHudBar(_heroAction, hero.BowDrawSeconds, HeroRangedCombat.FullDrawSeconds,
                $"{action}\nDRAW {hero.BowDrawSeconds:0.00}/{HeroRangedCombat.FullDrawSeconds:0.00}s");
        }
        else if (hero.Weapon == HeroWeapon.FireBolt)
        {
            string action = hero.RangedCooldown > 0 ? "RECHARGING" :
                hero.Mana < HeroRangedCombat.FireManaCost ? "NOT ENOUGH MANA" :
                hero.AttackSeconds >= 0 || hero.RollSeconds > 0 ? "FINISHING ACTION" : "READY - LEFT CLICK";
            SetHeroHudBar(_heroAction, hero.RangedCooldown, HeroRangedCombat.FireCooldown,
                $"{action}\nCOOLDOWN {hero.RangedCooldown:0.00}/{HeroRangedCombat.FireCooldown:0.00}s");
        }
        string state = hero.Incapacitated ? hero.RecoverySeconds > 0
            ? $"INCAPACITATED - Recovering {Math.Ceiling(hero.RecoverySeconds)}s" : "Awaiting a clear safe rally point" :
            _heroPreparing ? "Preparing battlefield (brief pause)" :
            !hero.CollisionReady ? "Preparing nearby collision" :
            hero.GeometryBlocked ? "Blocked by world geometry - no safe nearby clearance" :
            hero.IsClimbing ? hero.LadderExitBlocked ? "CLIMBING - landing blocked" :
                hero.LadderForwardDescent ? "CLIMBING DOWN - hold W; release for W-up/S-down" : "CLIMBING - shield stowed" :
            hero.LadderExitBlocked ? "LADDER ENTRY BLOCKED - waiting for clearance" :
            hero.RouteBridgeBlocked || hero.BlockedSeconds > 1 ? "Route blocked; choose another destination" : "";
        if (notice.Length > 0) state = state.Length == 0 ? notice : state + "\n" + notice;
        if (_heroCueSeconds > 0) state = state.Length == 0 ? _heroCue : state + "\n" + _heroCue;
        SetHeroHudText(_heroStatusLabel, state);
        SetHeroHudVisible(_heroStatusHud, state.Length > 0);
        SetHeroHudText(_heroCommandLabel,
            $"FOUNDER  HP {hero.Health:0.#}/{HeroState.MaximumHealth:0}  ST {hero.Stamina:0.#}/{HeroState.MaximumStamina:0}\n" +
            hero.Equipment + (hero.Weapon == HeroWeapon.FireBolt ? $"  MP {hero.Mana:0.#}/{HeroRangedCombat.MaximumMana:0}" : "") +
            " | F4 possess");
        LayoutHeroAttributeHud();
    }

    private void LayoutHeroAttributeHud()
    {
        const float gap = TerminalFrame.Inset;
        float available = Math.Max(1, Map.Size.X - gap * 2);
        float vitalWidth = 250;
        float equipmentWidth = 300, manaWidth = 220;
        bool distributed = available >= vitalWidth * 2 + equipmentWidth + gap * 2;
        FitHeroHudFrame(_heroHud, distributed ? vitalWidth : Math.Min(available, 330));
        FitHeroHudFrame(_heroEquipmentHud, distributed ? equipmentWidth : Math.Min(available, 330));
        FitHeroHudFrame(_heroManaHud, distributed ? manaWidth : Math.Min(available, 330));
        FitHeroHudFrame(_heroStatusHud, Math.Min(available, 520));
        FitHeroHudFrame(_heroCommandHud, Math.Min(available, 400));
        if (distributed)
        {
            PositionHeroHudFrame(_heroHud, new(gap, Map.Size.Y - gap - _heroHud.Size.Y));
            PositionHeroHudFrame(_heroEquipmentHud, new((Map.Size.X - _heroEquipmentHud.Size.X) / 2,
                Map.Size.Y - gap - _heroEquipmentHud.Size.Y));
            PositionHeroHudFrame(_heroManaHud, new(Map.Size.X - gap - _heroManaHud.Size.X,
                Map.Size.Y - gap - _heroManaHud.Size.Y));
        }
        else
        {
            float bottom = Map.Size.Y - gap;
            foreach (var frame in _heroBottomFrames)
            {
                if (!frame.Visible) continue;
                bottom -= frame.Size.Y;
                PositionHeroHudFrame(frame, new(gap, bottom));
                bottom -= 6;
            }
        }
        PositionHeroHudFrame(_heroStatusHud, new((Map.Size.X - _heroStatusHud.Size.X) / 2, gap));
        PositionHeroHudFrame(_heroCommandHud, new(gap, Map.Size.Y - gap - _heroCommandHud.Size.Y));
    }

    private static void FitHeroHudFrame(TerminalFrame frame, float width)
    {
        var content = frame.GetChild<Control>(0);
        var minimum = new Vector2(Math.Max(1, width - TerminalFrame.Inset * 2), 0);
        if (content.CustomMinimumSize != minimum) content.CustomMinimumSize = minimum;
        var size = new Vector2(width, content.GetCombinedMinimumSize().Y + TerminalFrame.Inset * 2);
        if (frame.Size != size) frame.Size = size;
    }

    private static void PositionHeroHudFrame(TerminalFrame frame, Vector2 position)
    {
        if (frame.Position != position) frame.Position = position;
    }
}
