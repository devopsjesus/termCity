using System.Numerics;
using System.Text.Json.Serialization;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public static class HeroRangedCombat
{
    public const double MaximumMana = 100, ManaPerSecond = 12, FireManaCost = 25, FireCooldown = .65;
    public const double FullDrawSeconds = 1, MinimumDrawSeconds = .15;
    public const float MaximumRange = 18, MaximumLifetime = 2, CollisionMargin = MaximumRange + 14;

    public static Vector3 Aim(float yaw, float pitch) =>
        new(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));
}

public sealed record HeroProjectile
{
    [JsonInclude] public long Id { get; internal set; }
    [JsonInclude] public HeroWeapon Kind { get; internal set; }
    [JsonInclude] public float X { get; internal set; }
    [JsonInclude] public float Y { get; internal set; }
    [JsonInclude] public float Z { get; internal set; }
    [JsonInclude] public float VelocityX { get; internal set; }
    [JsonInclude] public float VelocityY { get; internal set; }
    [JsonInclude] public float VelocityZ { get; internal set; }
    [JsonInclude] public double Damage { get; internal set; }
    [JsonInclude] public double Age { get; internal set; }
    [JsonInclude] public float Distance { get; internal set; }
    [JsonIgnore] public Vector3 Position => new(X, Y, Z);
    [JsonIgnore] public Vector3 Velocity => new(VelocityX, VelocityY, VelocityZ);
    [JsonIgnore] public float Radius => Kind == HeroWeapon.Bow ? .025f : .10f;

    internal bool Valid(long nextId) => Id > 0 && Id < nextId &&
        Kind is HeroWeapon.Bow or HeroWeapon.FireBolt &&
        float.IsFinite(X + Y + Z) && float.IsFinite(VelocityX + VelocityY + VelocityZ) &&
        Math.Abs(X) < 10000 && Math.Abs(Y) < 10000 && Math.Abs(Z) < 10000 &&
        Velocity.LengthSquared() is > .000001f and < 10000 && double.IsFinite(Damage) && Damage is > 0 and <= 75 &&
        double.IsFinite(Age) && Age >= 0 && Age <= HeroRangedCombat.MaximumLifetime &&
        float.IsFinite(Distance) && Distance >= 0 && Distance <= HeroRangedCombat.MaximumRange + .001f;
}

public sealed partial class CityGame
{
    private void AdvanceHeroRanged(double seconds, HeroButtons actions)
    {
        var hero = Hero!;
        hero.Mana = Math.Min(HeroRangedCombat.MaximumMana, hero.Mana + HeroRangedCombat.ManaPerSecond * seconds);
        hero.RangedCooldown = Math.Max(0, hero.RangedCooldown - seconds);
        hero.CastSeconds = Math.Max(0, hero.CastSeconds - seconds);
        bool available = hero.DirectControl && hero.AttackSeconds < 0 && hero.RollSeconds <= 0 &&
            hero.Projectiles.Length < 64;
        if (hero.Weapon == HeroWeapon.Bow && available && !hero.IsClimbing)
        {
            if ((actions & HeroButtons.ReleaseBow) != 0)
            {
                if (hero.BowDrawSeconds >= HeroRangedCombat.MinimumDrawSeconds && hero.RangedCooldown <= 0)
                    LaunchHeroProjectile(HeroWeapon.Bow, (float)hero.BowDrawSeconds);
                hero.BowDrawSeconds = 0;
            }
            else if ((hero.Input.Buttons & HeroButtons.DrawBow) != 0 && hero.RangedCooldown <= 0)
                hero.BowDrawSeconds = Math.Min(HeroRangedCombat.FullDrawSeconds, hero.BowDrawSeconds + seconds);
            else hero.BowDrawSeconds = 0;
        }
        else
        {
            hero.BowDrawSeconds = 0;
            if (hero.Weapon == HeroWeapon.FireBolt && available &&
                (actions & HeroButtons.Attack) != 0 && hero.RangedCooldown <= 0 &&
                hero.Mana >= HeroRangedCombat.FireManaCost)
                LaunchHeroProjectile(HeroWeapon.FireBolt, 1);
        }
    }

    private void LaunchHeroProjectile(HeroWeapon kind, float draw)
    {
        var hero = Hero!;
        var aim = HeroRangedCombat.Aim(hero.Yaw, hero.Pitch);
        var origin = hero.Position + Vector3.UnitY * (HeroState.Height * .9f);
        var velocity = aim * (kind == HeroWeapon.Bow ? 14 + 18 * draw : 22);
        long id = hero.NextProjectileId;
        hero.NextProjectileId = checked(id + 1);
        hero.Projectiles = [.. hero.Projectiles, new HeroProjectile
        {
            Id = id, Kind = kind, X = origin.X, Y = origin.Y, Z = origin.Z,
            VelocityX = velocity.X, VelocityY = velocity.Y, VelocityZ = velocity.Z,
            Damage = kind == HeroWeapon.Bow ? 55 * (.4 + .6 * draw) : 75,
        }];
        hero.RangedCooldown = kind == HeroWeapon.Bow ? .25 : HeroRangedCombat.FireCooldown;
        if (kind == HeroWeapon.FireBolt)
        {
            hero.Mana -= HeroRangedCombat.FireManaCost;
            hero.CastSeconds = .35;
        }
        hero.LastShotWeapon = kind;
        hero.ShotSequence = checked(hero.ShotSequence + 1);
    }

    internal void AdvanceHeroProjectiles(double seconds)
    {
        if (Hero is not { Projectiles.Length: > 0 } hero ||
            HeroCollision is not { Ready: true } collision || Settlement is null) return;
        bool changed = false;
        var alive = new List<HeroProjectile>(hero.Projectiles.Length);
        foreach (var projectile in hero.Projectiles)
        {
            var start = projectile.Position;
            var gravity = projectile.Kind == HeroWeapon.Bow ? new Vector3(0, -9.8f, 0) : Vector3.Zero;
            var delta = projectile.Velocity * (float)seconds + gravity * (float)(seconds * seconds / 2);
            float distance = delta.Length();
            float fraction = distance > 0 ? Math.Min(1, (HeroRangedCombat.MaximumRange - projectile.Distance) / distance) : 1;
            bool hit = collision.SweepProjectile(start, start + delta, projectile.Radius, out float wall) && wall <= fraction;
            float nearest = hit ? wall : fraction;
            SiegeEnemy? target = null;
            foreach (var enemy in Settlement.Enemies)
            {
                if (enemy.Health <= 0) continue;
                var feet = enemy.WorldFeet(Map);
                float radius = (float)enemy.CollisionRadius + projectile.Radius;
                var at = SettlementState.RayBox(start, start + delta,
                    feet - new Vector3(radius, projectile.Radius, radius),
                    feet + new Vector3(radius, WorldScale.Feet((float)enemy.HeightFeet) + projectile.Radius, radius));
                if (at is null || at > nearest ||
                    at == nearest && (target is null && hit || target is not null && target.Id <= enemy.Id)) continue;
                nearest = at.Value;
                target = enemy;
                hit = true;
            }
            foreach (var defender in Settlement.Defenders)
            {
                if (defender.Health <= 0) continue;
                var feet = new Vector3((float)defender.X,
                    TerrainSprite.Elevation(Map, (int)defender.X, (int)defender.Y) + defender.Elevation, (float)defender.Y);
                float radius = WorldScale.HumanRadius + projectile.Radius;
                var at = SettlementState.RayBox(start, start + delta,
                    feet - new Vector3(radius, projectile.Radius, radius),
                    feet + new Vector3(radius, WorldScale.HumanHeight + projectile.Radius, radius));
                if (at is null || at > nearest) continue;
                nearest = at.Value; target = null; hit = true;
            }
            if (hit && target is not null)
            {
                Settlement.DamageEnemy(target, projectile.Damage,
                    projectile.Kind == HeroWeapon.Bow ? SiegeDeathCause.Arrow : SiegeDeathCause.Fire, new(start.X, start.Z));
                hero.HitSequence = checked(hero.HitSequence + 1);
                changed = true;
            }
            var end = start + delta * nearest;
            projectile.X = end.X; projectile.Y = end.Y; projectile.Z = end.Z;
            var velocity = projectile.Velocity + gravity * (float)seconds;
            projectile.VelocityX = velocity.X; projectile.VelocityY = velocity.Y; projectile.VelocityZ = velocity.Z;
            projectile.Distance += distance * nearest;
            projectile.Age += seconds;
            if (!hit && fraction >= 1 && projectile.Distance < HeroRangedCombat.MaximumRange &&
                projectile.Age < HeroRangedCombat.MaximumLifetime) alive.Add(projectile);
        }
        hero.Projectiles = alive.ToArray();
        if (changed) { Settlement.Revision++; SiegeChanged?.Invoke(); }
    }
}
