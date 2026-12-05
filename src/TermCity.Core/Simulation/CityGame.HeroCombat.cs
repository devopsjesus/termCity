using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public readonly record struct HeroContactPreparation(double BakeMilliseconds, double StanceMilliseconds, double TotalMilliseconds);

/// <summary>Shared world-space blade geometry for authoritative contacts and hero rendering.</summary>
public static class HeroCombatGeometry
{
    public const double SwingStart = .18;
    public const double SwingEnd = .42;
    public const float HalfArcRadians = 1.15f;
    public const float BladeInnerRadius = .35f;
    public const float BladeHeight = HeroState.Height * .60f;
    public const float BladeHalfThickness = .08f;
    public const double SwordDamage = 65;

    /// <summary>Prepares immutable attack geometry off-thread before enabling hero control; shared across worlds.</summary>
    public static Task<HeroContactPreparation> PrepareContactsAsync() => EnemyContactGeometry.PrepareAsync();

    public static float SwingAngle(double attackSeconds) =>
        (float)(Math.Clamp((attackSeconds - SwingStart) / (SwingEnd - SwingStart), 0, 1) * 2 - 1) * HalfArcRadians;

    public static Vector3 SwordDirection(float yaw, double attackSeconds)
    {
        float angle = yaw + SwingAngle(attackSeconds);
        return new(-MathF.Sin(angle), 0, -MathF.Cos(angle));
    }

    public static Vector3 SwordBase(HeroState hero) => hero.Position + Vector3.UnitY * BladeHeight +
        SwordDirection(hero.Yaw, hero.AttackSeconds) * BladeInnerRadius;

    public static Vector3 SwordTip(HeroState hero) => hero.Position + Vector3.UnitY * BladeHeight +
        SwordDirection(hero.Yaw, hero.AttackSeconds) * HeroState.SwordReach;
}

public sealed partial class CityGame
{
    internal void AdvanceHeroCombat(double seconds, HeroButtons actions = HeroButtons.None)
    {
        if (Hero is not { Incapacitated: false } hero || HeroCollision is null || Settlement is null) return;
        AdvanceHeroRanged(seconds, actions);
        if (!hero.DirectControl && hero.AttackSeconds < 0 && hero.RollSeconds <= 0 && !hero.Blocking && hero.Stamina >= 10)
        {
            var nearest = Settlement.Enemies.Where(enemy => enemy.Health > 0 &&
                HeroSwordTarget(hero, enemy, -HeroCombatGeometry.HalfArcRadians,
                    HeroCombatGeometry.HalfArcRadians, faceTarget: true))
                .OrderBy(enemy => Math.Pow(enemy.X - hero.X, 2) + Math.Pow(enemy.Y - hero.Z, 2))
                .ThenBy(enemy => enemy.Id).FirstOrDefault();
            if (nearest is not null)
            {
                hero.Yaw = MathF.Atan2(hero.X - (float)nearest.X, hero.Z - (float)nearest.Y);
                hero.AttackSeconds = 0;
                hero.HitEnemyIds = [];
                hero.Stamina -= 10;
            }
        }
        if (hero.AttackSeconds < 0) return;
        double start = hero.AttackSeconds, end = Math.Min(HeroState.AttackDuration, start + seconds);
        bool combatChanged = false;
        if (hero.RollSeconds <= 0 && !hero.Blocking &&
            end >= HeroCombatGeometry.SwingStart && start <= HeroCombatGeometry.SwingEnd)
        {
            float low = HeroCombatGeometry.SwingAngle(Math.Max(start, HeroCombatGeometry.SwingStart));
            float high = HeroCombatGeometry.SwingAngle(Math.Min(end, HeroCombatGeometry.SwingEnd));
            foreach (var enemy in Settlement.Enemies)
            {
                if (enemy.Health <= 0 || hero.HitEnemyIds.Contains(enemy.Id) ||
                    !HeroSwordTarget(hero, enemy, low, high)) continue;
                Settlement.DamageEnemy(enemy, HeroCombatGeometry.SwordDamage, SiegeDeathCause.Blade, new(hero.X, hero.Z));
                combatChanged = true;
                hero.HitSequence = checked(hero.HitSequence + 1);
                hero.HitEnemyIds = [.. hero.HitEnemyIds, enemy.Id];
            }
        }
        hero.AttackSeconds = end >= HeroState.AttackDuration - 1e-9 ? -1 : end;
        if (combatChanged)
        {
            Settlement.Revision++;
            SiegeChanged?.Invoke();
        }
    }

    private bool HeroSwordTarget(HeroState hero, SiegeEnemy enemy, float low, float high, bool faceTarget = false)
    {
        float ground = enemy.WorldFeet(Map).Y;
        float bladeY = hero.Y + HeroCombatGeometry.BladeHeight;
        if (bladeY + HeroCombatGeometry.BladeHalfThickness < ground ||
            bladeY - HeroCombatGeometry.BladeHalfThickness > ground + WorldScale.Feet((float)enemy.HeightFeet))
            return false;
        float dx = (float)enemy.X - hero.X, dz = (float)enemy.Y - hero.Z;
        float distance = MathF.Sqrt(dx * dx + dz * dz), radius = (float)enemy.CollisionRadius;
        if (distance - radius > HeroState.SwordReach || distance + radius < HeroCombatGeometry.BladeInnerRadius) return false;
        float facing = faceTarget ? MathF.Atan2(-dx, -dz) : hero.Yaw;
        float angle = MathF.IEEERemainder(MathF.Atan2(-dx, -dz) - facing, MathF.Tau);
        float sweptAngle = Math.Clamp(angle, low, high);
        float bladeAngle = facing + sweptAngle;
        Vector3 direction = new(-MathF.Sin(bladeAngle), 0, -MathF.Cos(bladeAngle));
        Vector3 origin = hero.Position + Vector3.UnitY * HeroCombatGeometry.BladeHeight;
        Vector3 center = new((float)enemy.X, bladeY, (float)enemy.Y);
        float along = Math.Clamp(Vector3.Dot(center - origin, direction),
            HeroCombatGeometry.BladeInnerRadius, HeroState.SwordReach);
        Vector3 contact = origin + direction * along;
        if (Vector3.DistanceSquared(contact, center) > radius * radius) return false;
        return HeroCollision is not null && !HeroCollision.Obstructed(origin, contact);
    }

    internal void HurtHero(double damage, Vector3 source)
    {
        if (Hero is not { Incapacitated: false } hero || !double.IsFinite(damage) || damage <= 0) return;
        Vector2 incoming = new(source.X - hero.X, source.Z - hero.Z);
        Vector2 forward = new(-MathF.Sin(hero.Yaw), -MathF.Cos(hero.Yaw));
        if (hero.Weapon == HeroWeapon.SwordShield && hero.Blocking && !hero.IsClimbing &&
            hero.RollSeconds <= 0 && hero.AttackSeconds < 0 && hero.Stamina > 0 &&
            incoming.LengthSquared() > 1e-8f && Vector2.Dot(Vector2.Normalize(incoming), forward) >= .5f)
        {
            double cost = damage * .75;
            double absorbed = Math.Min(hero.Stamina, cost);
            if (absorbed > 0) hero.BlockSequence = checked(hero.BlockSequence + 1);
            hero.Stamina = Math.Max(0, hero.Stamina - cost);
            damage *= 1 - absorbed / cost;
            if (hero.Stamina <= 0)
            {
                hero.Blocking = false;
                hero.GuardBreakSequence = checked(hero.GuardBreakSequence + 1);
            }
        }
        double previousHealth = hero.Health;
        hero.Health = Math.Max(0, hero.Health - damage);
        if (hero.Health < previousHealth) hero.DamageSequence = checked(hero.DamageSequence + 1);
        if (hero.Health > 0) return;
        hero.RecoverySeconds = 15;
        hero.AttackSeconds = -1;
        hero.HitEnemyIds = [];
        hero.Blocking = false;
        hero.RollSeconds = 0;
        hero.BowDrawSeconds = 0;
        hero.CastSeconds = 0;
        hero.Input = default;
        hero.PendingButtons = HeroButtons.None;
    }
}
