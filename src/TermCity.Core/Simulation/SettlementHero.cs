using System.Numerics;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed partial class SettlementState
{
    public Vector2? EnemyLadderFacing(SiegeEnemy enemy)
    {
        if (!enemy.IsClimbing || _defenderGame is not { } game) return null;
        var link = HeroLadders(game).FirstOrDefault(l => l.WallId == enemy.LadderWallId && l.Slot == enemy.LadderSlot);
        return link.WallId == 0 ? null : new Vector2(link.Facing.X, link.Facing.Z);
    }

    internal bool HeroChasePositionClear(CityGame game, SiegeEnemy enemy) =>
        EnemyGroundClear(game, enemy.X, enemy.Y, enemy.CollisionRadius, approachingWall: true) &&
        !GroundBlocked(new((float)enemy.X, (float)enemy.Y), enemy.CollisionRadius);

    /// <summary>The intended target for siege-facing and attack presentation; never authorizes damage.</summary>
    public Vector2? HeroAttackTarget(SiegeEnemy enemy)
    {
        if (_defenderGame?.Hero is not { Incapacitated: false } || !enemy.PursuingHero) return null;
        return enemy.HeroTarget;
    }

    private static bool TryHeroEnemyTarget(CityGame game, SiegeEnemy enemy, out HeroState hero,
        out Vector3 feet, out float height, out float distance)
    {
        hero = game.Hero!;
        feet = default;
        height = distance = 0;
        if (game.Hero is not { Incapacitated: false } liveHero || game.HeroCollision is not { } collision) return false;
        hero = liveHero;
        Vector2 point = new((float)enemy.X, (float)enemy.Y);
        height = WorldScale.Feet((float)enemy.HeightFeet);
        feet = enemy.WorldFeet(game.Map);
        distance = Vector2.Distance(new(hero.X, hero.Z), point);
        if (distance > (enemy.PursuingHero ? 12 : 8)) return false;
        return collision.Contains(feet, (float)enemy.CollisionRadius, height) &&
            (enemy.PursuingHero && enemy.OrcAttacking || enemy.IsClimbing || enemy.Elevation > .01f ||
            !collision.Obstructed(feet + Vector3.UnitY * (height * .6f),
            hero.Position + Vector3.UnitY * HeroCombatGeometry.BladeHeight) ||
            hero.Y > feet.Y + height);
    }

    private bool AdvanceHeroEnemy(CityGame game, SiegeEnemy enemy)
    {
        enemy.PreviousElevation = enemy.Elevation;
        if (!TryHeroEnemyTarget(game, enemy, out var hero, out var feet, out float height, out float distance))
        {
            if (enemy.PursuingHero) OrcCombatAnimation.Stop(enemy);
            enemy.PursuingHero = false;
            return AdvanceEnemyTraversal(game, enemy, null);
        }
        bool committed = enemy.PursuingHero && enemy.OrcAttacking;
        enemy.PursuingHero = true;
        enemy.HeroTarget = new(hero.X, hero.Z);
        if (enemy.IsClimbing || enemy.Elevation > .01f ||
            hero.Grounded && hero.Y - feet.Y > .3f || hero.IsClimbing)
        {
            if (!committed || enemy.IsClimbing)
                return AdvanceEnemyTraversal(game, enemy, hero);
        }
        var collision = game.HeroCollision!;
        float ground = feet.Y;
        Vector2 delta = new(hero.X - feet.X, hero.Z - feet.Z);
        Vector3 enemyChest = feet + Vector3.UnitY * (height * .6f);

        double reach = MeleeDistance(enemy);
        double standOff = enemy.Kind == SiegeEnemyKind.Orc
            ? EnemyContactGeometry.OrcHeroStandOff
            : Math.Max(enemy.CollisionRadius + HeroState.Radius, reach - .1);
        if (committed)
        {
            double phase = enemy.OrcAttackSeconds;
            AdvanceHeroOrcContact(game, enemy, hero, enemyChest);
            if (enemy.OrcAttackSeconds < phase && (distance > reach ||
                hero.Grounded && Math.Abs(hero.Y - feet.Y) > .3f ||
                collision.Obstructed(enemyChest, hero.Position + Vector3.UnitY * HeroCombatGeometry.BladeHeight)))
                OrcCombatAnimation.Stop(enemy);
            return true;
        }
        if (hero.Y > feet.Y + height + HeroState.Radius ||
            hero.Y + HeroState.Height < feet.Y) return false;
        if (distance > reach)
        {
            // Only divert along a body-clear local approach; retain the siege route for resuming it later.
            Vector2 direction = delta / distance;
            Vector3 destination = hero.Position - new Vector3(direction.X, 0, direction.Y) * (float)standOff;
            destination.Y = ground;
            var approach = collision.Move(feet, destination - feet, (float)enemy.CollisionRadius, height);
            if (Vector2.Distance(new(approach.Feet.X, approach.Feet.Z), new(destination.X, destination.Z)) > .05f ||
                Math.Abs(approach.Feet.Y - ground) > .3f) return false;
            int samples = Math.Max(1, (int)Math.Ceiling(Vector3.Distance(feet, destination) / .25f));
            for (int i = 1; i <= samples; i++)
            {
                var sample = Vector3.Lerp(feet, destination, i / (float)samples);
                if (!EnemyGroundClear(game, sample.X, sample.Z, enemy.CollisionRadius, approachingWall: true) ||
                    Math.Abs(Ground(game, new(sample.X, sample.Z)) - ground) > .3f) return false;
            }
            OrcCombatAnimation.Stop(enemy);
            float travel = Math.Min(distance - (float)standOff,
                (float)(enemy.Definition.MovementSpeed(enemy.Tier) * StepSeconds));
            MoveHeroEnemy(game, enemy, feet, new Vector3(direction.X, 0, direction.Y) * travel, height);
            return true;
        }
        if (enemy.Kind == SiegeEnemyKind.Orc)
        {
            if (distance + 1e-6 < standOff)
            {
                OrcCombatAnimation.Stop(enemy);
                Vector2 away = distance > 1e-5f ? -delta / distance : Vector2.UnitX;
                float travel = Math.Min((float)(standOff - distance + .01),
                    (float)(enemy.Definition.MovementSpeed(enemy.Tier) * StepSeconds));
                MoveHeroEnemy(game, enemy, feet, new Vector3(away.X, 0, away.Y) * travel, height);
                return true;
            }
            if (distance > standOff + .03)
            {
                OrcCombatAnimation.Stop(enemy);
                Vector2 direction = delta / distance;
                float travel = Math.Min(distance - (float)standOff,
                    (float)(enemy.Definition.MovementSpeed(enemy.Tier) * StepSeconds));
                MoveHeroEnemy(game, enemy, feet, new Vector3(direction.X, 0, direction.Y) * travel, height);
                return true;
            }
            // At valid stand-off this preserves the approved spacing check without editing the saved route.
            if (!MakeOrcAttackSpace(game, enemy, new(hero.X, hero.Z), standOff)) return true;
            AdvanceHeroOrcContact(game, enemy, hero, enemyChest);
        }
        else
        {
            enemy.AttackCooldown = Math.Max(0, enemy.AttackCooldown - StepSeconds);
            if (enemy.AttackCooldown <= 1e-8)
            {
                float weaponY = enemyChest.Y;
                if (weaponY >= hero.Y && weaponY <= hero.Y + HeroState.Height &&
                    !collision.Obstructed(enemyChest, new(hero.X, weaponY, hero.Z)))
                    game.HurtHero(enemy.Definition.AttackDamage(enemy.Tier), enemyChest);
                enemy.AttackCooldown = enemy.Definition.AttackIntervalSeconds;
            }
        }
        return true;
    }

    private static void AdvanceHeroOrcContact(CityGame game, SiegeEnemy enemy, HeroState hero, Vector3 source)
    {
        double start = enemy.OrcAttacking ? enemy.OrcAttackSeconds : 0;
        double damage = OrcCombatAnimation.Advance(enemy, StepSeconds);
        if (damage <= 0) return;
        double end = start + StepSeconds * OrcCombatAnimation.PlaybackRate;
        for (int i = 0; i < OrcCombatAnimation.ImpactSeconds.Count; i++)
        {
            double contact = OrcCombatAnimation.ImpactSeconds[i];
            if (contact <= start) contact += OrcCombatAnimation.Duration;
            if (contact > end + 1e-8 || !EnemyContactGeometry.OrcHits(game, enemy, hero, i)) continue;
            game.HurtHero(damage, source);
        }
    }

    private void MoveHeroEnemy(CityGame game, SiegeEnemy enemy, Vector3 feet, Vector3 displacement, float height)
    {
        var moved = game.HeroCollision!.Move(feet, displacement, (float)enemy.CollisionRadius, height);
        Vector2 goal = new(moved.Feet.X, moved.Feet.Z);
        if (Math.Abs(moved.Feet.Y - feet.Y) > .3f ||
            Vector2.Distance(goal, new(game.Hero!.X, game.Hero.Z)) < enemy.CollisionRadius + HeroState.Radius ||
            !CrowdStepIsFree(enemy, goal.X, goal.Y) ||
            !CrowdGroundStepClear(game, enemy, goal.X, goal.Y, retreating: true)) return;
        double beforeX = enemy.X, beforeY = enemy.Y;
        enemy.X = goal.X;
        enemy.Y = goal.Y;
        enemy.WalkDistance += Math.Sqrt(Math.Pow(enemy.X - beforeX, 2) + Math.Pow(enemy.Y - beforeY, 2));
    }
}
