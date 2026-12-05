using System.Diagnostics;
using Godot;
using TermCity.Core.Simulation;
using TermCity.Core.Persistence;
using System.Text.Json.Nodes;
using static TermCity.GodotApp.SettlementSmoke;

namespace TermCity.GodotApp;

internal static class HeroRangedSmoke
{
    public static async Task Run(Main host, string? capture)
    {
        var session = host.Session;
        var game = session.Game;
        var hero = game.Hero!;
        host.Map.SetPerspective(true);
        session.ClosePrompt();
        session.SelectHero();
        await Frames(host);
        long preparingTick = hero.Tick;
        host.GetWindow().EmitSignal(Window.SignalName.FocusExited);
        Require(session.ToggleHeroControl(), "Ranged playground hero must be possessable.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, 30, "Ranged scene preparation stalled.");
        Require(hero.Tick == preparingTick, "Unfocused preparation must not advance the hero.");
        host.GetWindow().EmitSignal(Window.SignalName.FocusEntered);
        game.Paused = false;
        KeyEvent(Key.Key2);
        await Until(() => hero.Weapon == HeroWeapon.Bow, 5, "Number2 did not select the bow.");
        float boundary = (MathF.Floor(hero.X / TermCity.Core.Rendering.TerrainSprite.ChunkCells) + 1) *
            TermCity.Core.Rendering.TerrainSprite.ChunkCells;
        var approach = hero.Position with { X = boundary - 2 };
        var prepared = host.Map.Perspective!.CaptureHeroCollision(session, approach);
        Require(ReferenceEquals(prepared, host.Map.Perspective.CaptureHeroCollision(session,
            approach with { X = boundary + .01f })),
            "The larger ranged collision neighborhood must not thrash at a chunk boundary.");
        Mouse(true);
        await Until(() => hero.BowDrawSeconds >= .4, 8, "Held bow input did not produce a committed draw.");
        Require(hero.BowDrawSeconds >= .3 && hero.ShotSequence == 0,
            $"Holding left mouse must draw rather than fire: draw={hero.BowDrawSeconds} shots={hero.ShotSequence} " +
            $"weapon={hero.Weapon} controlled={session.HeroControlled} direct={hero.DirectControl} attack={hero.AttackSeconds} " +
            $"paused={game.Paused} preparing={host.HeroPreparing} collision={hero.CollisionReady}.");
        HeroSmoke.VerifyAttributeHud(host);
        HeroSmoke.VerifyShieldPresentation(host);
        HeroSmoke.VerifyHeroArtwork(host);
        Require(host.HeroActionBar.Value == hero.BowDrawSeconds &&
            host.HeroActionBar.MaxValue == HeroRangedCombat.FullDrawSeconds &&
            host.HeroActionText.Contains("RELEASE LEFT TO FIRE"),
            "The draw HUD must show committed charge and releasable readiness.");
        Require(host.Map.Perspective!.HeroRangedBoneError < .001f,
            "Rendered bow arms must retain fixed bone lengths after local-axis scaling.");
        await Picture("bow-drawn");
        game.Paused = true;
        await Frames(host);
        KeyEvent(Key.F5);
        Require(session.LoadFrom(session.SavePath), "Frontend mid-draw load must succeed: " + session.Message);
        game = session.Game;
        hero = game.Hero!;
        Require(hero.Weapon == HeroWeapon.Bow && hero.BowDrawSeconds == 0 && hero.ShotSequence == 0 &&
            hero.Mana == HeroRangedCombat.MaximumMana, "Load must preserve the loadout/mana without releasing a stale draw.");
        await Frames(host);
        Require(session.ToggleHeroControl(), "Loaded ranged hero must re-enter possession.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, 30, "Loaded ranged scene preparation stalled.");
        game.Paused = false;
        var enemy = game.Settlement!.Enemies.Single(e => e.Kind == SiegeEnemyKind.Orc);
        Aim(enemy);
        Mouse(true);
        await Until(() => hero.BowDrawSeconds >= .7, 8, "Reloaded held bow input did not produce a committed draw.");
        Require(hero.BowDrawSeconds >= HeroRangedCombat.MinimumDrawSeconds,
            $"The reloaded hero must have a committed draw before release: draw={hero.BowDrawSeconds} " +
            $"controlled={session.HeroControlled} direct={hero.DirectControl} attack={hero.AttackSeconds} " +
            $"roll={hero.RollSeconds} paused={game.Paused} cooldown={hero.RangedCooldown}.");
        Aim(enemy);
        long hits = hero.HitSequence;
        Mouse(false);
        await Until(() => hero.ShotSequence == 1, 5, "Releasing the bow did not launch an arrow.");
        await Until(() => hero.HitSequence > hits, 5, "The aimed arrow did not physically hit the Orc.");
        Require(!hero.Blocking, "The two-handed bow must not grant shield blocking.");
        host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true });
        await Until(() => hero.Weapon == HeroWeapon.FireBolt, 5, "Mouse wheel did not cycle bow to fire bolt.");
        await Until(() => hero.RangedCooldown <= 0, 3, "The bow release cooldown did not finish before casting.");
        Aim(enemy);
        double mana = hero.Mana;
        long shots = hero.ShotSequence;
        hits = hero.HitSequence;
        Mouse(true); Mouse(false);
        await Until(() => hero.ShotSequence > shots, 5, "Fire bolt click did not cast.");
        Require(hero.Mana < mana - 20, "Fire bolt must spend committed mana.");
        HeroSmoke.VerifyAttributeHud(host);
        HeroSmoke.VerifyShieldPresentation(host);
        Require(host.HeroActionBar.Value == hero.RangedCooldown &&
            host.HeroActionText.Contains("RECHARGING"), "Spell HUD must show time remaining while recharging.");
        await Picture("fire-bolt");
        await Until(() => hero.HitSequence > hits, 5, "The aimed fire bolt did not hit the Orc.");
        double afterCast = hero.Mana;
        await Ticks(36);
        Require(hero.Mana > afterCast, "Mana must regenerate through ordinary simulation ticks.");
        game.Paused = true;
        await Frames(host);
        KeyEvent(Key.F5);
        double savedMana = hero.Mana;
        Require(session.LoadFrom(session.SavePath), "Fire loadout save/load must succeed.");
        game = session.Game; hero = game.Hero!;
        Require(hero.Weapon == HeroWeapon.FireBolt && Math.Abs(hero.Mana - savedMana) < .001,
            "Spell selection and committed mana must persist.");
        await Frames(host);
        Require(session.ToggleHeroControl(), "Restored spell loadout must remain possessable.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, 30, "Restored spell scene preparation stalled.");
        game.Paused = false;
        KeyEvent(Key.Key1);
        await Until(() => hero.Weapon == HeroWeapon.SwordShield, 5, "Number1 did not restore sword/shield.");
        HeroSmoke.VerifyShieldPresentation(host);
        KeyEvent(Key.Key3);
        await Until(() => hero.Weapon == HeroWeapon.FireBolt, 5, "Number3 did not restore fire bolt.");
        var oldSize = host.GetWindow().Size;
        game.Paused = true;
        host.GetWindow().Size = new(800, 800);
        await Frames(host);
        HeroSmoke.VerifyAttributeHud(host);
        await Picture("hud-narrow-fire");
        double frozenMana = host.HeroManaBar.Value;
        await Frames(host);
        Require(host.HeroManaBar.Value == frozenMana && host.HeroStatusText.Contains("PAUSED"),
            "Paused HUD values must remain stable and show pause state.");
        int oldFont = host.FontSize;
        var split = Descendants(host).OfType<CitySplit>().Single();
        float oldSidebar = split.SidebarWidth;
        host.SetFontSize(Main.MaxFontSize);
        float fontScale = Main.MaxFontSize / 16f;
        host.GetWindow().Size = new((int)Math.Ceiling(800 * fontScale), (int)Math.Ceiling(800 * fontScale));
        split.SetSidebarWidth(CitySplit.MaximumSidebar);
        await Frames(host);
        HeroSmoke.VerifyAttributeHud(host);
        await Picture("hud-narrow-wide-sidebar");
        split.SetSidebarWidth(oldSidebar);
        host.SetFontSize(oldFont);
        host.GetWindow().Size = oldSize;
        await Frames(host);
        game.Paused = false;
        host._Input(new InputEventMouseMotion { Relative = new(0, -400) });
        for (int cast = 0; cast < 6 && hero.Mana >= HeroRangedCombat.FireManaCost; cast++)
        {
            await Until(() => hero.RangedCooldown <= 0, 3, "Cooldown did not complete during low-mana HUD check.");
            shots = hero.ShotSequence;
            Mouse(true); Mouse(false);
            await Until(() => hero.ShotSequence > shots, 3, "Low-mana workload did not commit a cast.");
        }
        await Until(() => hero.RangedCooldown <= 0, 3, "Low-mana cooldown did not finish.");
        Require(hero.Mana < HeroRangedCombat.FireManaCost && host.HeroActionText.Contains("NOT ENOUGH MANA"),
            "A completed cooldown must not report READY when mana prevents firing.");
        HeroSmoke.VerifyAttributeHud(host);
        await Picture("hud-low-mana");
        game.Paused = true;
        session.LeaveHeroControl();
        await Frames(host);
        HeroSmoke.VerifyAttributeHud(host);
        GD.Print($"TERMCITY_HERO_RANGED shots={hero.ShotSequence} hits={hero.HitSequence} mana={hero.Mana:0.0} " +
            $"weapon={hero.Weapon} input=real save-load=frontend allies=covered-by-core");
        var resources = JsonNode.Parse(SaveGameStore.Serialize(game))!;
        resources["Hero"]!["Health"] = HeroState.MaximumHealth * .125;
        resources["Hero"]!["Stamina"] = 5.5;
        resources["Hero"]!["Mana"] = 0;
        SaveGameStore.Save(SaveGameStore.Deserialize(resources.ToJsonString()), session.SavePath);
        Require(session.LoadFrom(session.SavePath), "The saved low-resource HUD fixture must load.");
        await Frames(host);
        Require(session.ToggleHeroControl(), "The low-resource HUD fixture must remain possessable.");
        await Frames(host);
        await Until(() => !host.HeroPreparing, 30, "Low-resource scene preparation stalled.");
        HeroSmoke.VerifyAttributeHud(host);
        Require(host.HeroHealthBar.Value == 20 && host.HeroStaminaBar.Value == 5.5 && host.HeroManaBar.Value == 0 &&
            host.HeroActionText.Contains("NOT ENOUGH MANA"),
            "The HUD must retain low, fractional and empty saved resources without a ready-to-cast fallback.");
        await Picture("hud-critical-resources");
        session.LeaveHeroControl();
        resources["Hero"]!["Health"] = 0;
        resources["Hero"]!["RecoverySeconds"] = 15;
        SaveGameStore.Save(SaveGameStore.Deserialize(resources.ToJsonString()), session.SavePath);
        Require(session.LoadFrom(session.SavePath), "The incapacitated HUD fixture must load.");
        await Frames(host);
        HeroSmoke.VerifyAttributeHud(host);
        Require(host.HeroStatusText.Contains("INCAPACITATED") && host.HeroStatusText.Contains("15s"),
            "Recovery must remain visible after incapacitation returns to command view.");
        var noHero = CityGame.New(new GameConfig { Seed = 42, MapWidth = 128, MapHeight = 128 });
        noHero.Paused = true;
        SaveGameStore.Save(noHero, session.SavePath);
        Require(session.LoadFrom(session.SavePath), "The hero-free HUD lifecycle fixture must load.");
        await Frames(host);
        HeroSmoke.VerifyAttributeHud(host);

        void KeyEvent(Key key) => host._Input(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        void Mouse(bool pressed) => host._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed });
        void Aim(SiegeEnemy target)
        {
            var eye = hero.Position + System.Numerics.Vector3.UnitY * (HeroState.Height * .9f);
            var delta = target.WorldFeet(game.Map) + System.Numerics.Vector3.UnitY *
                (TermCity.Core.World.WorldScale.Feet((float)target.HeightFeet) * .55f) - eye;
            float yaw = MathF.Atan2(-delta.X, -delta.Z);
            float pitch = MathF.Atan2(delta.Y, new System.Numerics.Vector2(delta.X, delta.Z).Length());
            host._Input(new InputEventMouseMotion
            {
                Relative = new(MathF.IEEERemainder(hero.Yaw - yaw, MathF.Tau) / .0025f, (hero.Pitch - pitch) / .0025f),
            });
        }
        async Task Until(Func<bool> ready, double seconds, string message)
        {
            var timeout = Stopwatch.StartNew();
            while (!ready())
            {
                Require(timeout.Elapsed.TotalSeconds < seconds,
                    $"{message} weapon={hero.Weapon} draw={hero.BowDrawSeconds:0.000} shots={hero.ShotSequence} " +
                    $"hits={hero.HitSequence} mana={hero.Mana:0.0} status={session.Message} {host.HeroPreparationStatus}");
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        async Task Ticks(int count)
        {
            long tick = hero.Tick + count;
            await Until(() => hero.Tick >= tick, 10, "Ranged ticks stopped.");
        }
        async Task Picture(string suffix)
        {
            if (capture is null) return;
            await Capture(host, Path.Combine(Path.GetDirectoryName(capture)!,
                Path.GetFileNameWithoutExtension(capture) + "." + suffix + ".png"));
        }
    }
}
