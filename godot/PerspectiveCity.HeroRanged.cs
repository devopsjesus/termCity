using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private sealed record HeroBow(Node3D Root, Node3D UpperString, Node3D LowerString, Node3D Arrow);
    private HeroBow? _heroViewBow, _heroBodyBow;
    private Node3D? _heroViewFlame, _heroBodyFlame;
    private readonly List<(Node3D Root, Node3D Arrow, Node3D Bolt)> _heroShotPool = [];
    internal int HeroProjectilesDrawn { get; private set; }
    internal float HeroRangedBoneError => new[]
    {
        _heroUpperArm, _heroForearm, _heroLeftUpperArm, _heroLeftForearm,
        _heroFirstLeftUpper, _heroFirstLeftForearm, _heroFirstRightUpper, _heroFirstRightForearm,
    }.Where(limb => limb is not null).Max(limb => Math.Abs(limb!.Transform.Basis.Y.Length() - .31f));

    private Node3D HeroArrow(Node3D parent)
        => HeroArtworkPart(parent, HeroVisual.Arrow, Vector3.Zero, Vector3.One);

    private Node3D HeroFlame(Node3D parent, bool projectile = false)
        => HeroArtworkPart(parent, projectile ? HeroVisual.Bolt : HeroVisual.Ember, Vector3.Zero, Vector3.One);

    private void SyncHeroRanged(HeroState hero, bool controlled, bool climbing)
    {
        _heroViewBow ??= CreateQuaterniusBow(_heroHands!);
        _heroBodyBow ??= CreateQuaterniusBow(_heroBody!);
        _heroViewFlame ??= HeroFlame(_heroHands!);
        _heroBodyFlame ??= HeroFlame(_heroBody!);
        bool bow = hero.Weapon == HeroWeapon.Bow && !climbing && hero.AttackSeconds < 0;
        bool fire = hero.Weapon == HeroWeapon.FireBolt && hero.AttackSeconds < 0;
        _heroViewBow.Root.Visible = _heroBodyBow.Root.Visible = bow;
        _heroViewFlame.Visible = _heroBodyFlame.Visible = fire;
        float draw = (float)hero.BowDrawSeconds;
        if (bow)
        {
            _heroViewBow.Root.Position = QuaterniusBowViewOrigin;
            _heroBodyBow.Root.Transform = QuaterniusBowBodyPose(hero.Pitch);
            PoseQuaterniusBow(_heroViewBow, draw); PoseQuaterniusBow(_heroBodyBow, draw);
            _heroViewBow.Arrow.Visible = _heroBodyBow.Arrow.Visible = hero.RangedCooldown <= 0;
            var nock = HeroBowNock(draw);
            PoseHeroLeftArm(_heroBodyBow.Root.Position);
            PoseHeroRangedRightArm(_heroBodyBow.Root.Transform * nock);
            if (controlled)
            {
                float shoulderZ = QuaterniusBowRoomierView ? -.55f : -.45f;
                PoseHeroViewArm(false, _heroViewBow.Root.Position, shoulderZ);
                PoseHeroViewArm(true, _heroViewBow.Root.Position + nock, shoulderZ);
            }
        }
        if (fire)
        {
            float cast = (float)(hero.CastSeconds / .35);
            _heroViewFlame.GlobalTransform = new(_camera.GlobalBasis.Scaled(Vector3.One * (.65f + cast * .25f)),
                _camera.GlobalTransform * new Vector3(.22f, -.20f, -.55f));
            var aimed = GodotVector(HeroRangedCombat.Aim(hero.Yaw, hero.Pitch));
            var right = new Vector3(MathF.Cos(hero.Yaw), 0, -MathF.Sin(hero.Yaw));
            var grip = _heroBody!.GlobalTransform.AffineInverse() *
                (GodotVector(hero.Position) + Vector3.Up + aimed * .35f + right * .15f);
            _heroBodyFlame.Position = grip;
            PoseHeroRangedRightArm(grip);
            if (controlled && !climbing) PoseHeroViewArm(true, new(.22f, -.24f, -.45f));
            if (controlled && climbing)
            {
                _heroFirstRightHand!.Visible = true;
                _heroFirstRightHand.GlobalTransform = _heroHand!.GlobalTransform;
                CopyFirstPersonLimb(_heroFirstRightUpper!, _heroUpperArm!);
                CopyFirstPersonLimb(_heroFirstRightForearm!, _heroForearm!);
            }
        }
        SyncHeroProjectiles(hero);
    }

    private void PoseHeroRangedRightArm(Vector3 grip)
    {
        var shoulder = new Vector3(.22f, 1.02f, 0);
        var elbow = GodotVector(ClimbingPose.Elbow(Num(shoulder), Num(grip), .31f, .31f, new(1, -.2f, .2f)));
        HeroLimb(_heroUpperArm!, shoulder, elbow);
        HeroLimb(_heroForearm!, elbow, grip);
        _heroHand!.Position = grip;
        _heroHand.Rotation = Vector3.Zero;
    }

    private void PoseHeroViewArm(bool right, Vector3 grip, float shoulderZ = -.45f)
    {
        var shoulder = new Vector3(right ? .30f : -.30f, -.45f, shoulderZ);
        var elbow = GodotVector(ClimbingPose.Elbow(Num(shoulder), Num(grip), .31f, .31f,
            new(right ? 1 : -1, -.3f, 0)));
        var hand = right ? _heroFirstRightHand! : _heroFirstLeftHand!;
        hand.Visible = true;
        hand.Transform = new(Basis.Identity.Scaled(new(.12f, .12f, .13f)), grip);
        var upper = right ? _heroFirstRightUpper! : _heroFirstLeftUpper!;
        var forearm = right ? _heroFirstRightForearm! : _heroFirstLeftForearm!;
        upper.Visible = forearm.Visible = true;
        HeroLimb(upper, shoulder, elbow); HeroLimb(forearm, elbow, grip);
    }

    private void SyncHeroProjectiles(HeroState hero)
    {
        HeroProjectilesDrawn = hero.Projectiles.Length;
        while (_heroShotPool.Count < hero.Projectiles.Length)
        {
            var root = new Node3D();
            _viewport.AddChild(root);
            _heroShotPool.Add((root, HeroArrow(root), HeroFlame(root, projectile: true)));
        }
        for (int i = 0; i < _heroShotPool.Count; i++)
        {
            var rig = _heroShotPool[i];
            rig.Root.Visible = i < hero.Projectiles.Length;
            if (!rig.Root.Visible) continue;
            var shot = hero.Projectiles[i];
            var direction = GodotVector(shot.Velocity).Normalized();
            rig.Root.Transform = new(Basis.LookingAt(direction, Vector3.Up), GodotVector(shot.Position));
            rig.Arrow.Visible = shot.Kind == HeroWeapon.Bow;
            rig.Bolt.Visible = shot.Kind == HeroWeapon.FireBolt;
            rig.Bolt.Rotation = SiegeAnimationEnabled ? new(0, 0, (float)shot.Age * 8) : Vector3.Zero;
            rig.Bolt.Scale = new(1, 1, .35f + .65f * Math.Min(1, (float)shot.Age / .12f));
        }
    }
}
