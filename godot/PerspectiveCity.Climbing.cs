using Godot;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.World;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    private OrcMotionTransform[]? _orcClimbRest, _orcClimbHands;
    private int _orcClimbShaft;
    private readonly int[] _orcClimbPalms = [-1, -1], _orcClimbThighs = [-1, -1], _orcClimbBoots = [-1, -1];
    internal int ClimbingOrcsDrawn { get; private set; }
    internal float ClimbingBoneError { get; private set; }

    private bool TryRenderLadder(int? wallId, int slot, out LadderLink link)
    {
        if (wallId is { } id && _cameraPathSession is { } session && session.Game.Settlement is { } settlement)
            foreach (var candidate in settlement.HeroLadders(session.Game))
                if (candidate.WallId == id && candidate.Slot == slot)
                {
                    link = candidate;
                    return true;
                }
        link = default;
        return false;
    }

    private void PoseClimbingOrc(SiegeEnemy enemy, Vector3 feet, Vector3 bottom, Vector3 top,
        Vector3 outward, Basis facing)
    {
        var library = OrcMotion.Value;
        if (_orcClimbRest is null)
        {
            _orcClimbRest = new OrcMotionTransform[library.Parts.Count];
            _orcClimbHands = new OrcMotionTransform[library.Parts.Count];
            library.Clips[0].Sample(0, _orcClimbRest);
            library.Clips[1].Sample(2.5, _orcClimbHands);
            _orcClimbShaft = -1;
            for (int i = 0; i < library.Parts.Count; i++)
            {
                var part = library.Parts[i];
                if (part.Owner == "weapon" && part.Tag == "shaft") _orcClimbShaft = i;
                int arm = part.Owner == "arm-1" ? 0 : part.Owner == "arm--1" ? 1 : -1;
                int leg = part.Owner == "leg-1" ? 0 : part.Owner == "leg--1" ? 1 : -1;
                if (arm >= 0 && _orcClimbPalms[arm] < 0 && part.Tag.StartsWith("palm", StringComparison.Ordinal))
                    _orcClimbPalms[arm] = i;
                if (leg >= 0 && _orcClimbThighs[leg] < 0 && part.Tag.StartsWith("thigh", StringComparison.Ordinal))
                    _orcClimbThighs[leg] = i;
                if (leg >= 0 && _orcClimbBoots[leg] < 0 && part.Tag == "boot") _orcClimbBoots[leg] = i;
            }
            if (_orcClimbShaft < 0 || _orcClimbPalms.Any(i => i < 0) ||
                _orcClimbThighs.Any(i => i < 0) || _orcClimbBoots.Any(i => i < 0))
                throw new InvalidDataException("The original orc rig is missing required climbing anatomy.");
        }
        float size = WorldScale.Feet((float)enemy.HeightFeet) / 2.25f;
        float gripOffset = WallDamageLayout.LadderClimberOffset + Math.Max(0, (feet - bottom).Dot(outward));
        var grips = ClimbingPose.Hands(Num(feet), Num(bottom), Num(outward), .22f, gripOffset, 1);
        var across = Vector3.Up.Cross(outward).Normalized();
        float exit = ClimbExitBlend(feet.Y, top.Y);
        float entry = Mathf.SmoothStep(0, 1, Math.Clamp((feet.Y - bottom.Y) / .4f, 0, 1));
        int shaft = _orcClimbShaft;
        var oldShaft = _orcClimbRest[shaft];
        var stowRotation = NQuaternion.Conjugate(oldShaft.Rotation);
        float stowed = exit > 0 ? 1 - Mathf.SmoothStep(0, 1, Math.Clamp((exit - .55f) / .45f, 0, 1))
            : Mathf.SmoothStep(0, 1, Math.Clamp(entry / .6f, 0, 1));
        var weaponRotation = NQuaternion.Slerp(NQuaternion.Identity, stowRotation, stowed);
        float weaponSide = MathF.Sign(library.Clips[0].SampleArm(0, true).Shoulder.X);
        var weaponAnchor = NVector3.Lerp(oldShaft.Position, new(weaponSide * .75f, 1.65f, -.35f), stowed);
        var rungAxis = Num(facing.Inverse() * across);
        for (int side = 0; side < 2; side++)
        {
            bool right = side == 0;
            string owner = right ? "arm-1" : "arm--1";
            var oldArm = library.Clips[0].SampleArm(0, right);
            var handReference = library.Clips[1].SampleArm(2.5, right);
            var shoulderWorld = feet + facing * GodotVector(oldArm.Shoulder * size);
            bool positive = (shoulderWorld - feet).Dot(across) > 0;
            var grip = positive ? grips.Right : grips.Left;
            grip.Y = Math.Min(grip.Y, top.Y - WallDamageLayout.LadderRungSpacing);
            var rungWrist = Num(facing.Inverse() * (GodotVector(grip) - feet)) / size;
            float attached = right
                ? exit > 0 ? 1 - Mathf.SmoothStep(0, 1, Math.Clamp((exit - .1f) / .3f, 0, 1))
                    : Mathf.SmoothStep(0, 1, Math.Clamp((entry - .6f) / .4f, 0, 1))
                : Math.Min(Mathf.SmoothStep(0, 1, Math.Clamp(entry / .45f, 0, 1)), 1 - exit);
            var heldWrist = right
                ? weaponAnchor + NVector3.Transform(oldArm.Wrist - oldShaft.Position, weaponRotation)
                : oldArm.Wrist;
            var wrist = NVector3.Lerp(heldWrist, rungWrist, attached);
            if (NVector3.Distance(oldArm.Shoulder, wrist) > 1.121f)
                throw new InvalidOperationException($"Orc climb arm reach: right={right} feet={feet} " +
                    $"shoulder={oldArm.Shoulder} wrist={wrist} held={heldWrist} rung={rungWrist} " +
                    $"entry={entry} exit={exit} attached={attached} stowed={stowed} offset={gripOffset}.");
            var restBend = oldArm.Elbow - (oldArm.Shoulder + oldArm.Wrist) / 2;
            float ready = (1 - attached) * (right ? 1 - stowed : 1);
            var elbow = ClimbingPose.Elbow(oldArm.Shoulder, wrist, .56f, .56f,
                NVector3.Lerp(new(MathF.Sign(oldArm.Shoulder.X), -.15f, -.15f), restBend, ready));
            ClimbingBoneError = Math.Max(ClimbingBoneError, Math.Abs(NVector3.Distance(oldArm.Shoulder, elbow) - .56f));
            ClimbingBoneError = Math.Max(ClimbingBoneError, Math.Abs(NVector3.Distance(elbow, wrist) - .56f));
            var upperRotation = ClimbRotation(oldArm.Elbow - oldArm.Shoulder, elbow - oldArm.Shoulder);
            var lowerRotation = ClimbRotation(oldArm.Wrist - oldArm.Elbow, wrist - elbow);
            var gripAxis = right ? NVector3.Normalize(NVector3.Lerp(
                NVector3.Transform(NVector3.UnitY, weaponRotation * oldShaft.Rotation), rungAxis, attached)) : rungAxis;
            var handRotation = ClimbGripRotation(
                NVector3.Transform(NVector3.UnitY, _orcClimbHands![shaft].Rotation),
                handReference.PalmForward, gripAxis, wrist - elbow);
            int palm = _orcClimbPalms[side];
            var restHandRotation = _orcClimbRest[palm].Rotation * NQuaternion.Conjugate(_orcClimbHands[palm].Rotation);
            handRotation = NQuaternion.Slerp(restHandRotation, handRotation, right ? Math.Max(stowed, attached) : attached);
            for (int i = 0; i < library.Parts.Count; i++)
            {
                var definition = library.Parts[i];
                if (definition.Owner != owner) continue;
                var part = _orcClimbRest[i];
                if (definition.Tag.StartsWith("shoulder", StringComparison.Ordinal)) _orcPose![i] = part;
                else if (definition.Tag.StartsWith("upper-arm", StringComparison.Ordinal))
                    _orcPose![i] = RebaseClimbingPart(part, oldArm.Shoulder, oldArm.Shoulder, upperRotation);
                else if (definition.Tag.StartsWith("forearm", StringComparison.Ordinal) ||
                    definition.Tag.StartsWith("bracer", StringComparison.Ordinal))
                    _orcPose![i] = RebaseClimbingPart(part, oldArm.Elbow, elbow, lowerRotation);
                else _orcPose![i] = RebaseClimbingPart(_orcClimbHands![i], handReference.Wrist, wrist, handRotation);
            }
        }
        for (int i = 0; i < library.Parts.Count; i++)
            if (library.Parts[i].Owner == "weapon")
                _orcPose![i] = RebaseClimbingPart(_orcClimbRest[i], oldShaft.Position, weaponAnchor, weaponRotation);
        PoseClimbingOrcLegs(library, feet, bottom, top, outward, facing, size, Math.Min(entry, 1 - exit), grips, gripOffset);
        ClimbingOrcsDrawn++;
    }

    private void PoseClimbingOrcLegs(OrcMotionLibrary library, Vector3 feet, Vector3 bottom, Vector3 top,
        Vector3 outward, Basis facing, float size, float attached, ClimbingGrips grips, float gripOffset)
    {
        var across = Vector3.Up.Cross(outward).Normalized();
        for (int side = -1; side <= 1; side += 2)
        {
            string owner = "leg-" + side;
            int thighIndex = _orcClimbThighs[side > 0 ? 0 : 1];
            int bootIndex = _orcClimbBoots[side > 0 ? 0 : 1];
            var thigh = _orcClimbRest![thighIndex];
            var boot = _orcClimbRest[bootIndex];
            var hip = thigh.Position + NVector3.Transform(NVector3.UnitY * .19f, thigh.Rotation);
            var oldKnee = hip - NVector3.Transform(NVector3.UnitY * .38f, thigh.Rotation);
            var oldAnkle = boot.Position - NVector3.Transform(NVector3.UnitY * .02f, boot.Rotation);
            var hipWorld = feet + facing * GodotVector(hip * size);
            bool positive = (hipWorld - feet).Dot(across) > 0;
            var grip = positive ? grips.Right : grips.Left;
            var foot = Num(feet - outward * (gripOffset - .12f) +
                across * (positive ? .15f : -.15f));
            foot.Y = Math.Min(grip.Y - .6f + .13f * size, top.Y + .13f * size);
            var rest = Num(feet + facing * GodotVector(oldAnkle * size));
            foot = NVector3.Lerp(rest, foot, attached);
            var ankle = Num(facing.Inverse() * (GodotVector(foot) - feet)) / size;
            var restBend = oldKnee - (hip + oldAnkle) / 2;
            var knee = ClimbingPose.Elbow(hip, ankle, .38f, .37f, NVector3.Lerp(restBend, new(side * .3f, 0, 1), attached));
            var upperRotation = ClimbRotation(oldKnee - hip, knee - hip);
            var lowerRotation = ClimbRotation(oldAnkle - oldKnee, ankle - knee);
            var footRotation = NQuaternion.Conjugate(boot.Rotation);
            for (int i = 0; i < library.Parts.Count; i++)
            {
                var definition = library.Parts[i];
                if (definition.Owner != owner) continue;
                var part = _orcClimbRest[i];
                _orcPose![i] = definition.Tag.StartsWith("thigh", StringComparison.Ordinal)
                    ? RebaseClimbingPart(part, hip, hip, upperRotation)
                    : definition.Tag == "boot" ? RebaseClimbingPart(part, oldAnkle, ankle, footRotation)
                    : RebaseClimbingPart(part, oldKnee, knee, lowerRotation);
            }
        }
    }

    private static OrcMotionTransform RebaseClimbingPart(OrcMotionTransform part, NVector3 before, NVector3 after,
        NQuaternion rotation) => part with
        {
            Position = after + NVector3.Transform(part.Position - before, rotation),
            Rotation = NQuaternion.Normalize(rotation * part.Rotation),
        };

    private static NQuaternion ClimbRotation(NVector3 before, NVector3 after)
    {
        before = NVector3.Normalize(before); after = NVector3.Normalize(after);
        float dot = Math.Clamp(NVector3.Dot(before, after), -1, 1);
        if (dot > .99999f) return NQuaternion.Identity;
        var cross = NVector3.Cross(before, after);
        if (cross.LengthSquared() < 1e-8f)
            cross = NVector3.Cross(before, Math.Abs(before.X) < .8f ? NVector3.UnitX : NVector3.UnitZ);
        return NQuaternion.CreateFromAxisAngle(NVector3.Normalize(cross), MathF.Acos(dot));
    }

    private static NQuaternion ClimbGripRotation(NVector3 oldRung, NVector3 oldPalm, NVector3 rung, NVector3 forearm)
    {
        static Basis Frame(NVector3 x, NVector3 y)
        {
            x = NVector3.Normalize(x);
            y = NVector3.Normalize(y - x * NVector3.Dot(x, y));
            return new(GodotVector(x), GodotVector(y), GodotVector(NVector3.Cross(x, y)));
        }
        var rotation = (Frame(rung, forearm) * Frame(oldRung, oldPalm).Inverse()).GetRotationQuaternion();
        return new(rotation.X, rotation.Y, rotation.Z, rotation.W);
    }

    private static float ClimbExitBlend(float feet, float top) => Mathf.SmoothStep(0, 1, (feet - top + 1) / 1);
    private static NVector3 Num(Vector3 point) => new(point.X, point.Y, point.Z);
    private static Vector3 GodotVector(NVector3 point) => new(point.X, point.Y, point.Z);
}
