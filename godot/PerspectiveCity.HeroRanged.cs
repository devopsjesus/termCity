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

    private HeroBow CreateHeroBow(Node3D parent)
    {
        var root = new Node3D();
        parent.AddChild(root);
        Vector3[] curve = [new(-.12f, -.40f, 0), new(-.07f, -.27f, -.10f), new(0, -.10f, -.14f),
            new(0, .10f, -.14f), new(-.07f, .27f, -.10f), new(-.12f, .40f, 0)];
        for (int i = 1; i < curve.Length; i++)
        {
            var limb = HeroArtworkPart(root, HeroVisual.BowLimb, Vector3.Zero, Vector3.One);
            HeroLimb(limb, curve[i - 1], curve[i]);
            limb.Scale *= new Vector3(.35f, 1, .30f);
        }
        HeroArtworkPart(root, HeroVisual.BowGrip, new(0, 0, -.14f), new(.075f, .20f, .075f));
        var upper = HeroPart(root, Vector3.Zero, Vector3.One, new("#d5c9a0"));
        var lower = HeroPart(root, Vector3.Zero, Vector3.One, new("#d5c9a0"));
        return new(root, upper, lower, HeroArrow(root));
    }

    private static void PoseHeroBow(HeroBow bow, float draw)
    {
        var nock = new Vector3(0, 0, .40f * draw);
        HeroLimb(bow.UpperString, new(-.12f, .40f, 0), nock);
        HeroLimb(bow.LowerString, new(-.12f, -.40f, 0), nock);
        bow.UpperString.Scale *= new Vector3(.06f, 1, .06f);
        bow.LowerString.Scale *= new Vector3(.06f, 1, .06f);
        bow.Arrow.Position = nock + new Vector3(0, 0, -.55f);
    }

    private void SyncHeroRanged(HeroState hero, bool controlled, bool climbing)
    {
        _heroViewBow ??= CreateHeroBow(_heroHands!);
        _heroBodyBow ??= CreateHeroBow(_heroBody!);
        _heroViewFlame ??= HeroFlame(_heroHands!);
        _heroBodyFlame ??= HeroFlame(_heroBody!);
        bool bow = hero.Weapon == HeroWeapon.Bow && !climbing && hero.AttackSeconds < 0;
        bool fire = hero.Weapon == HeroWeapon.FireBolt && hero.AttackSeconds < 0;
        _heroViewBow.Root.Visible = _heroBodyBow.Root.Visible = bow;
        _heroViewFlame.Visible = _heroBodyFlame.Visible = fire;
        float draw = (float)hero.BowDrawSeconds;
        if (bow)
        {
            _heroViewBow.Root.Position = new(-.12f, -.20f, -.80f);
            _heroBodyBow.Root.Position = new(-.16f, 1.02f, -.32f);
            _heroBodyBow.Root.Rotation = new(hero.Pitch, 0, 0);
            PoseHeroBow(_heroViewBow, draw); PoseHeroBow(_heroBodyBow, draw);
            _heroViewBow.Arrow.Visible = _heroBodyBow.Arrow.Visible = hero.RangedCooldown <= 0;
            PoseHeroLeftArm(_heroBodyBow.Root.Transform * new Vector3(0, 0, -.14f));
            PoseHeroRangedRightArm(_heroBodyBow.Root.Transform * new Vector3(0, 0, .4f * draw));
            if (controlled)
            {
                PoseHeroViewArm(false, _heroViewBow.Root.Position + new Vector3(0, 0, -.14f));
                PoseHeroViewArm(true, _heroViewBow.Root.Position + new Vector3(0, 0, .4f * draw));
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

    private void PoseHeroViewArm(bool right, Vector3 grip)
    {
        var shoulder = new Vector3(right ? .30f : -.30f, -.45f, -.45f);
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
