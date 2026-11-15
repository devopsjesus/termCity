using Godot;
using TermCity.Core.Session;
using TermCity.Core.Simulation;
using TermCity.Core.Util;
using TermCity.Core.Rendering;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    public float HeroLookYaw { get; set; }
    public float HeroLookPitch { get; set; }
    internal float HeroDrawDistance { get; set; } = 56;
    private bool _heroCamera;
    internal bool HeroCameraActive => _heroCamera;
    private Node3D? _heroBody, _heroHands, _heroSwordPivot, _heroWorldSword;
    private Node3D? _heroPractice;
    private Node3D? _heroUpperArm, _heroForearm, _heroHand;
    private Node3D? _heroLeftUpperArm, _heroLeftForearm, _heroLeftHand, _heroBodyShield;
    private Node3D? _heroLeftThigh, _heroLeftShin, _heroLeftFoot, _heroRightThigh, _heroRightShin, _heroRightFoot;
    private Node3D? _heroFirstLeftHand, _heroFirstRightHand;
    private Node3D? _heroFirstLeftUpper, _heroFirstLeftForearm, _heroFirstRightUpper, _heroFirstRightForearm;
    private Node3D? _heroShieldView;
    private readonly List<StandardMaterial3D> _heroMaterials = [];

    private Node3D HeroPart(Node3D parent, Vector3 position, Vector3 size, Color color)
    {
        var material = new StandardMaterial3D { AlbedoColor = color, Roughness = 1 };
        _heroMaterials.Add(material);
        var part = new MeshInstance3D
        {
            Mesh = _cube, Position = position, Scale = size,
            MaterialOverride = material,
        };
        parent.AddChild(part);
        return part;
    }

    private void CreateHeroModel()
    {
        if (_heroBody is not null) return;
        _heroBody = new Node3D();
        _viewport.AddChild(_heroBody);
        _heroLeftThigh = HeroArtworkPart(_heroBody, HeroVisual.Trousers, Vector3.Zero, Vector3.One);
        _heroLeftShin = HeroArtworkPart(_heroBody, HeroVisual.BootLeg, Vector3.Zero, Vector3.One);
        _heroLeftFoot = HeroArtworkPart(_heroBody, HeroVisual.Boot, Vector3.Zero, new(.2f, .08f, .26f));
        _heroRightThigh = HeroArtworkPart(_heroBody, HeroVisual.Trousers, Vector3.Zero, Vector3.One);
        _heroRightShin = HeroArtworkPart(_heroBody, HeroVisual.BootLeg, Vector3.Zero, Vector3.One);
        _heroRightFoot = HeroArtworkPart(_heroBody, HeroVisual.Boot, Vector3.Zero, new(.2f, .08f, .26f));
        HeroArtworkPart(_heroBody, HeroVisual.Tunic, new(0, .84f, 0), new(.44f, .46f, .26f));
        HeroArtworkPart(_heroBody, HeroVisual.Head, new(0, 1.21f, 0), new(.27f, .28f, .25f));
        _heroLeftUpperArm = HeroArtworkPart(_heroBody, HeroVisual.Sleeve, Vector3.Zero, Vector3.One);
        _heroLeftForearm = HeroArtworkPart(_heroBody, HeroVisual.Bracer, Vector3.Zero, Vector3.One);
        _heroLeftHand = HeroArtworkPart(_heroBody, HeroVisual.LeftHand, Vector3.Zero, new(.12f, .12f, .13f));
        _heroUpperArm = HeroArtworkPart(_heroBody, HeroVisual.Sleeve, Vector3.Zero, Vector3.One);
        _heroForearm = HeroArtworkPart(_heroBody, HeroVisual.Bracer, Vector3.Zero, Vector3.One);
        _heroHand = HeroArtworkPart(_heroBody, HeroVisual.Hand, Vector3.Zero, new(.12f, .12f, .13f));
        _heroBodyShield = HeroArtworkPart(_heroBody, HeroVisual.Shield, new(-.33f, .85f, -.23f), new(.38f, .52f, .08f));
        _heroWorldSword = new Node3D { Name = "HeroWorldSword", Position = new(0, HeroCombatGeometry.BladeHeight, 0) };
        _heroBody.AddChild(_heroWorldSword);
        HeroArtworkPart(_heroWorldSword, HeroVisual.Sword, Vector3.Zero, Vector3.One);
        _heroHands = new Node3D();
        _camera.AddChild(_heroHands);
        _heroFirstLeftHand = HeroArtworkPart(_heroHands, HeroVisual.LeftHand, Vector3.Zero, new(.12f, .12f, .13f));
        _heroFirstRightHand = HeroArtworkPart(_heroHands, HeroVisual.Hand, Vector3.Zero, new(.12f, .12f, .13f));
        _heroFirstLeftUpper = HeroArtworkPart(_heroHands, HeroVisual.Sleeve, Vector3.Zero, Vector3.One);
        _heroFirstLeftForearm = HeroArtworkPart(_heroHands, HeroVisual.Bracer, Vector3.Zero, Vector3.One);
        _heroFirstRightUpper = HeroArtworkPart(_heroHands, HeroVisual.Sleeve, Vector3.Zero, Vector3.One);
        _heroFirstRightForearm = HeroArtworkPart(_heroHands, HeroVisual.Bracer, Vector3.Zero, Vector3.One);
        _heroFirstRightUpper.Name = "HeroViewRightUpper";
        _heroFirstRightForearm.Name = "HeroViewRightForearm";
        _heroShieldView = new Node3D { Name = "HeroViewShield" };
        _heroHands.AddChild(_heroShieldView);
        HeroArtworkPart(_heroShieldView, HeroVisual.Shield, new(-.34f, -.28f, -.5f), new(.32f, .43f, .075f));
        var shieldGrip = new Vector3(-.33f, -.30f, -.40f);
        HeroArtworkPart(_heroShieldView, HeroVisual.LeftHand, shieldGrip, new(.12f, .12f, .13f));
        var shieldShoulder = new Vector3(-.28f, -.48f, -.10f);
        var shieldElbow = GodotVector(ClimbingPose.Elbow(Num(shieldShoulder), Num(shieldGrip), .31f, .31f, new(-1, -.2f, .2f)));
        var shieldUpper = HeroArtworkPart(_heroShieldView, HeroVisual.Sleeve, Vector3.Zero, Vector3.One);
        var shieldForearm = HeroArtworkPart(_heroShieldView, HeroVisual.Bracer, Vector3.Zero, Vector3.One);
        HeroLimb(shieldUpper, shieldShoulder, shieldElbow);
        HeroLimb(shieldForearm, shieldElbow, shieldGrip);
        _heroSwordPivot = new Node3D { Name = "HeroViewSword", Position = new(0, HeroCombatGeometry.BladeHeight - HeroState.Height * .9f, 0) };
        _heroHands.AddChild(_heroSwordPivot);
        HeroArtworkPart(_heroSwordPivot, HeroVisual.Hand, new(0, 0, -HeroSwordGrip), new(.12f, .12f, .13f));
        HeroArtworkPart(_heroSwordPivot, HeroVisual.Sword, Vector3.Zero, Vector3.One);
    }

    private void SetHeroCamera(GameSession session, Vector3? presentation = null)
    {
        var hero = session.Game.Hero!;
        _camera.Projection = Camera3D.ProjectionType.Perspective;
        _camera.Near = .045f;
        _camera.Far = HeroDrawDistance;
        _camera.Fov = 75;
        var position = presentation ?? GodotVector(session.HeroPresentationPosition);
        _camera.Position = position + Vector3.Up * HeroState.Height * .9f;
        _camera.Rotation = new(HeroLookPitch, HeroLookYaw, 0);
        UpdateHeroClouds();
    }

    private CellRect HeroVisibleView(GameSession session)
    {
        var hero = session.Game.Hero!;
        int centerX = (int)MathF.Floor(hero.X / 8) * 8;
        int centerZ = (int)MathF.Floor(hero.Z / 8) * 8;
        float halfHeight = Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2));
        float aspect = _viewport.Size.X / (float)_viewport.Size.Y;
        // Cover far-plane corners at every look angle without streaming on each mouse movement.
        int reach = (int)MathF.Ceiling(HeroDrawDistance *
            MathF.Sqrt(1 + halfHeight * halfHeight * (1 + aspect * aspect)));
        int left = Math.Max(0, centerX - reach), top = Math.Max(0, centerZ - reach);
        int right = Math.Min(session.Game.Map.Width - 1, centerX + reach + 8);
        int bottom = Math.Min(session.Game.Map.Height - 1, centerZ + reach + 8);
        return new(left, top, right - left + 1, bottom - top + 1);
    }

    public void SyncHero(GameSession session)
    {
        if (session.Game.Hero is not { } hero)
        {
            if (_heroBody is not null) _heroBody.Visible = false;
            if (_heroHands is not null) _heroHands.Visible = false;
            if (_heroPractice is not null) _heroPractice.Visible = false;
            foreach (var rig in _heroShotPool) rig.Root.Visible = false;
            HeroProjectilesDrawn = 0;
            return;
        }
        CreateHeroModel();
        var presentation = session.HeroControlled ? GodotVector(session.HeroPresentationPosition) :
            new Vector3(hero.X, hero.Y, hero.Z);
        _heroBody!.Visible = !session.HeroControlled && !hero.Incapacitated;
        _heroBody.Position = new(hero.X, hero.Y, hero.Z);
        bool climbing = hero.IsClimbing && TryRenderLadder(hero.LadderWallId, hero.LadderSlot, out _);
        float bodyYaw = hero.Yaw;
        if (climbing && TryRenderLadder(hero.LadderWallId, hero.LadderSlot, out var bodyLadder))
            bodyYaw = MathF.Atan2(bodyLadder.Outward.X, bodyLadder.Outward.Z);
        _heroBody.Rotation = new(0, bodyYaw, 0);
        _heroHands!.Visible = session.HeroControlled && !hero.Incapacitated;
        if (session.Game.Config.HeroPracticeCourse && _heroPractice is null)
        {
            _heroPractice = new Node3D();
            _viewport.AddChild(_heroPractice);
            foreach (var (center, size) in HeroPlayground.PracticeSteps)
                HeroPart(_heroPractice, new(center.X, center.Y, center.Z), new(size.X, size.Y, size.Z),
                    new Color("#73624a"));
        }
        if (_heroPractice is not null) _heroPractice.Visible = session.Game.Config.HeroPracticeCourse;
        float swing = hero.AttackSeconds < 0 ? -.45f : HeroCombatGeometry.SwingAngle(hero.AttackSeconds);
        _heroSwordPivot!.Transform = new(new Basis(Vector3.Up, swing),
            new(0, HeroCombatGeometry.BladeHeight - HeroState.Height * .9f, 0));
        _heroWorldSword!.Rotation = new(0, swing + hero.Yaw - bodyYaw, 0);
        bool sword = hero.Weapon == HeroWeapon.SwordShield || hero.AttackSeconds >= 0;
        _heroWorldSword.Visible = sword && (!climbing || hero.AttackSeconds >= 0);
        _heroSwordPivot.Visible = sword && (!climbing || hero.AttackSeconds >= 0);
        _heroBodyShield!.Position = climbing || !sword ? new(0, .84f, .18f) : new(-.33f, .85f, -.23f);
        PoseHeroArm(swing + hero.Yaw - bodyYaw);
        PoseHeroLeftArm(new(-.33f, .85f, -.13f));
        PoseHeroLeg(false, new(-.13f, .04f, 0), false);
        PoseHeroLeg(true, new(.13f, .04f, 0), false);
        if (session.HeroControlled) SetHeroCamera(session, presentation);
        _heroHands.GlobalTransform = new(!climbing && !sword ? _camera.GlobalBasis : new Basis(Vector3.Up, hero.Yaw),
            presentation + Vector3.Up * HeroState.Height * .9f);
        _heroFirstLeftHand!.Visible = _heroFirstRightHand!.Visible = false;
        _heroFirstLeftUpper!.Visible = _heroFirstLeftForearm!.Visible =
            _heroFirstRightUpper!.Visible = _heroFirstRightForearm!.Visible = false;
        _heroShieldView!.Visible = !climbing && sword;
        var shieldOffset = hero.Blocking ? new Vector3(.12f, .1f, -.06f) : Vector3.Zero;
        _heroShieldView!.Transform = new(Basis.Identity, shieldOffset);
        if (session.HeroControlled && !climbing && sword)
        {
            var shieldBasis = new Basis(Vector3.Up, HeroLookYaw);
            _heroShieldView.GlobalTransform = new(shieldBasis,
                _heroHands.GlobalPosition + shieldBasis * shieldOffset);
        }
        if (climbing && TryRenderLadder(hero.LadderWallId, hero.LadderSlot, out var ladder))
            PoseHeroClimbing(hero, ladder);
        else if (session.HeroControlled && sword)
        {
            var viewBody = new Transform3D(new Basis(Vector3.Up, HeroLookYaw), presentation);
            _heroSwordPivot.GlobalTransform = new(new Basis(Vector3.Up, HeroLookYaw + swing),
                presentation + Vector3.Up * HeroCombatGeometry.BladeHeight);
            _heroFirstRightUpper!.Visible = _heroFirstRightForearm!.Visible = true;
            _heroFirstRightUpper.GlobalTransform = viewBody * _heroUpperArm!.Transform;
            _heroFirstRightForearm.GlobalTransform = viewBody * _heroForearm!.Transform;
        }
        SyncHeroRanged(hero, session.HeroControlled, climbing);
        RequestRender();
    }

    private void PoseHeroArm(float swing)
    {
        var shoulder = new Vector3(.22f, 1.02f, 0);
        var grip = new Vector3(-MathF.Sin(swing) * HeroSwordGrip,
            HeroCombatGeometry.BladeHeight, -MathF.Cos(swing) * HeroSwordGrip);
        var direction = (grip - shoulder).Normalized();
        float distance = shoulder.DistanceTo(grip);
        var bend = (Vector3.Down - direction * Vector3.Down.Dot(direction)).Normalized();
        var elbow = (shoulder + grip) / 2 + bend * MathF.Sqrt(Math.Max(0, .31f * .31f - distance * distance / 4));
        HeroLimb(_heroUpperArm!, shoulder, elbow);
        HeroLimb(_heroForearm!, elbow, grip);
        _heroHand!.Position = grip;
        _heroHand.Rotation = new(0, swing, 0);
    }

    private void PoseHeroLeftArm(Vector3 grip)
    {
        var shoulder = new Vector3(-.22f, 1.02f, 0);
        var elbow = GodotVector(ClimbingPose.Elbow(Num(shoulder), Num(grip), .31f, .31f, new(-1, -.2f, .2f)));
        HeroLimb(_heroLeftUpperArm!, shoulder, elbow);
        HeroLimb(_heroLeftForearm!, elbow, grip);
        _heroLeftHand!.Position = grip;
    }

    private void PoseHeroLeg(bool right, Vector3 foot, bool climbing)
    {
        var hip = new Vector3(right ? .13f : -.13f, .65f, 0);
        var knee = GodotVector(ClimbingPose.Elbow(Num(hip), Num(foot), .32f, .32f,
            new(right ? .15f : -.15f, 0, climbing ? -1 : .1f)));
        HeroLimb(right ? _heroRightThigh! : _heroLeftThigh!, hip, knee);
        HeroLimb(right ? _heroRightShin! : _heroLeftShin!, knee, foot);
        (right ? _heroRightFoot! : _heroLeftFoot!).Position = foot;
    }

    private void PoseHeroClimbing(HeroState hero, LadderLink ladder)
    {
        float gripOffset = WallDamageLayout.LadderClimberOffset +
            Math.Max(0, System.Numerics.Vector3.Dot(hero.Position - ladder.Bottom, ladder.Outward));
        var grips = ClimbingPose.Hands(hero.Position, ladder.Bottom, ladder.Outward, .22f,
            gripOffset, 1, hero.AttackSeconds);
        float exit = ClimbExitBlend(hero.Y, ladder.Top.Y);
        float mount = hero.LadderLandingDirection < 0
            ? Mathf.SmoothStep(0, 1, hero.LadderLandingProgress) : 1;
        float attached = mount * (1 - exit);
        var inverse = _heroBody!.GlobalTransform.AffineInverse();
        var left = grips.Left;
        left.Y = Math.Min(left.Y, ladder.Top.Y - WallDamageLayout.LadderRungSpacing);
        var leftLocal = new Vector3(-.32f, .85f, -.23f).Lerp(inverse * GodotVector(left), attached);
        PoseHeroLeftArm(leftLocal);
        _heroFirstLeftHand!.Visible = true;
        _heroFirstLeftHand.GlobalPosition = _heroBody.GlobalTransform * leftLocal;
        _heroFirstLeftHand.GlobalBasis = _heroBody.GlobalBasis.Scaled(new(.12f, .12f, .13f));
        if (hero.AttackSeconds < 0)
        {
            var right = grips.Right;
            right.Y = Math.Min(right.Y, ladder.Top.Y - WallDamageLayout.LadderRungSpacing);
            var grip = new Vector3(.22f, .85f, -.23f).Lerp(inverse * GodotVector(right), attached);
            var shoulder = new Vector3(.22f, 1.02f, 0);
            var elbow = GodotVector(ClimbingPose.Elbow(Num(shoulder), Num(grip), .31f, .31f, new(1, -.2f, .2f)));
            HeroLimb(_heroUpperArm!, shoulder, elbow); HeroLimb(_heroForearm!, elbow, grip);
            _heroHand!.Position = grip;
            _heroHand.Rotation = Vector3.Zero;
            _heroFirstRightHand!.Visible = true;
            _heroFirstRightHand.GlobalPosition = _heroBody.GlobalTransform * grip;
            _heroFirstRightHand.GlobalBasis = _heroBody.GlobalBasis.Scaled(new(.12f, .12f, .13f));
        }
        foreach (bool right in new[] { false, true })
        {
            var hand = right ? grips.Right : grips.Left;
            var position = hero.Position - ladder.Outward * (gripOffset - .12f) +
                new System.Numerics.Vector3(_heroBody.Basis.X.X, 0, _heroBody.Basis.X.Z) * (right ? .13f : -.13f);
            position.Y = Math.Min(hand.Y - .6f + .04f, ladder.Top.Y + .04f);
            var foot = new Vector3(right ? .13f : -.13f, .04f, 0).Lerp(inverse * GodotVector(position), attached);
            PoseHeroLeg(right, foot, true);
        }
        CopyFirstPersonLimb(_heroFirstLeftUpper!, _heroLeftUpperArm!);
        CopyFirstPersonLimb(_heroFirstLeftForearm!, _heroLeftForearm!);
        CopyFirstPersonLimb(_heroFirstRightUpper!, _heroUpperArm!);
        CopyFirstPersonLimb(_heroFirstRightForearm!, _heroForearm!);
    }

    private static void CopyFirstPersonLimb(Node3D destination, Node3D source)
    {
        destination.Visible = true;
        destination.GlobalTransform = source.GlobalTransform;
    }

    private static void HeroLimb(Node3D limb, Vector3 start, Vector3 end)
    {
        var direction = end - start;
        var y = direction.Normalized();
        var x = y.Cross(Vector3.Forward).Normalized();
        limb.Transform = new(new Basis(x * .13f, y * direction.Length(), x.Cross(y) * .14f), (start + end) / 2);
    }

    public bool PickHero(GameSession session, Vector2 pointer)
    {
        if (session.Game.Hero is not { Incapacitated: false } hero) return false;
        var pixel = ViewportPoint(pointer);
        var origin = _camera.ProjectRayOrigin(pixel);
        var ray = _camera.ProjectRayNormal(pixel);
        if (_heroBody is null) return false;
        float distance = float.PositiveInfinity;
        foreach (var mesh in HeroMeshes(_heroBody))
        {
            if (!mesh.IsVisibleInTree()) continue;
            var inverse = mesh.GlobalTransform.AffineInverse();
            if (RayBox(mesh.GetAabb(), inverse * origin, inverse.Basis * ray, out float hit))
                distance = Math.Min(distance, hit);
        }
        if (!float.IsFinite(distance) || distance > origin.DistanceTo(GroundHit(pointer).Point) + .01f) return false;
        if (NaturalHit(origin, ray, out _, out float natural) && natural < distance - .001f) return false;
        foreach (var actor in _siegeActorPickBoxes)
        {
            float hit = RayBoxDistance(origin, ray, actor.Transform);
            if (hit >= 0 && hit < distance - .001f) return false;
        }
        for (int i = 0; i < _siegePickBoxes.Count; i++)
        {
            var box = _siegePickBoxes[i];
            var transform = _siegePickTransforms.GetValueOrDefault(i,
                new Transform3D(Basis.Identity.Scaled(box.Bounds.Size), box.Bounds.GetCenter()));
            float hit = RayBoxDistance(origin, ray, transform);
            if (hit >= 0 && hit < distance - .001f) return false;
        }
        if (SceneRoofFaces.Any(face => RayTriangleDistance(origin, ray, face.A, face.B, face.C) < distance - .001f))
            return false;
        return !StructureCandidates(origin, ray).Any(candidate =>
            RayBox(candidate.Bounds, origin, ray, out float hit) && hit < distance);
    }

    private static IEnumerable<MeshInstance3D> HeroMeshes(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            if (child is MeshInstance3D mesh) yield return mesh;
            foreach (var descendant in HeroMeshes(child)) yield return descendant;
        }
    }
}
