using System.Numerics;
using System.Text.Json.Serialization;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

[Flags]
public enum HeroButtons { None = 0, Sprint = 1, Block = 2, Jump = 4, Roll = 8, Attack = 16, DrawBow = 32, ReleaseBow = 64 }

public enum HeroWeapon { SwordShield, Bow, FireBolt }
public enum HeroWaterContact { Dry, Shallow, Deep }

public readonly record struct HeroInput(long Sequence, float Forward, float Strafe, float Yaw, HeroButtons Buttons,
    float Pitch = 0, HeroWeapon? Weapon = null)
{
    [JsonIgnore] public Vector3 WalkingDirection
    {
        get
        {
            var forward = new Vector3(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
            var right = new Vector3(MathF.Cos(Yaw), 0, -MathF.Sin(Yaw));
            var direction = forward * Forward + right * Strafe;
            return direction.LengthSquared() > 1 ? Vector3.Normalize(direction) : direction;
        }
    }

    public void Validate()
    {
        if (Sequence < 0 || !float.IsFinite(Forward) || !float.IsFinite(Strafe) ||
            !float.IsFinite(Yaw) || !float.IsFinite(Pitch) || Math.Abs(Pitch) > 1.45f ||
            Weapon is { } weapon && !Enum.IsDefined(weapon) || Math.Abs(Forward) > 1 || Math.Abs(Strafe) > 1 ||
            (Buttons & ~(HeroButtons.Sprint | HeroButtons.Block | HeroButtons.Jump | HeroButtons.Roll |
                HeroButtons.Attack | HeroButtons.DrawBow | HeroButtons.ReleaseBow)) != 0)
            throw new ArgumentOutOfRangeException(nameof(HeroInput), "Hero input must be finite and normalized.");
    }
}

public sealed class HeroState
{
    public const float WalkSpeed = 3.2f;
    public const float SprintSpeed = 5.2f;
    public const float WadingSpeedFactor = .55f;
    public const float Radius = WorldScale.HumanRadius;
    public const float Height = WorldScale.HumanHeight;
    public const double MaximumHealth = 160;
    public const double MaximumStamina = 100;
    public const double AttackDuration = .75;
    public const double AttackContact = .3;
    public const float SwordReach = 1.65f;
    [JsonInclude] public int Id { get; internal set; } = 1;
    [JsonInclude] public float X { get; internal set; }
    [JsonInclude] public float Y { get; internal set; }
    [JsonInclude] public float Z { get; internal set; }
    [JsonInclude] public float VelocityY { get; internal set; }
    [JsonInclude] public float Yaw { get; internal set; }
    [JsonInclude] public float Pitch { get; internal set; }
    [JsonInclude] public HeroWeapon Weapon { get; internal set; }
    [JsonInclude] public double Mana { get; internal set; } = 100;
    [JsonInclude] public double BowDrawSeconds { get; internal set; }
    [JsonInclude] public double RangedCooldown { get; internal set; }
    [JsonInclude] public double CastSeconds { get; internal set; }
    [JsonInclude] public long ShotSequence { get; internal set; }
    [JsonInclude] public HeroWeapon LastShotWeapon { get; internal set; }
    [JsonInclude] public long NextProjectileId { get; internal set; } = 1;
    [JsonInclude] public HeroProjectile[] Projectiles { get; internal set; } = [];
    [JsonInclude] public bool Grounded { get; internal set; }
    [JsonInclude] public bool IsClimbing { get; internal set; }
    [JsonInclude] public int? LadderWallId { get; internal set; }
    [JsonInclude] public int LadderSlot { get; internal set; }
    [JsonInclude] public float LadderProgress { get; internal set; }
    [JsonInclude] public double LadderGrabCooldown { get; internal set; }
    [JsonInclude] public bool LadderExitBlocked { get; internal set; }
    [JsonInclude] public float LadderLandingProgress { get; internal set; }
    [JsonInclude] public int LadderLandingDirection { get; internal set; }
    [JsonIgnore] public bool LadderForwardDescent { get; internal set; }
    [JsonInclude] public int? DescentWallId { get; internal set; }
    [JsonInclude] public int DescentSlot { get; internal set; }
    [JsonInclude] public long HitSequence { get; internal set; }
    [JsonInclude] public long BlockSequence { get; internal set; }
    [JsonInclude] public long DamageSequence { get; internal set; }
    [JsonInclude] public long GuardBreakSequence { get; internal set; }
    [JsonInclude] public double Health { get; internal set; } = MaximumHealth;
    [JsonInclude] public double Stamina { get; internal set; } = MaximumStamina;
    [JsonInclude] public double AttackSeconds { get; internal set; } = -1;
    [JsonInclude] public int[] HitEnemyIds { get; internal set; } = [];
    [JsonInclude] public double RollSeconds { get; internal set; }
    [JsonInclude] public float RollX { get; internal set; }
    [JsonInclude] public float RollZ { get; internal set; }
    [JsonInclude] public bool Blocking { get; internal set; }
    [JsonInclude] public double RecoverySeconds { get; internal set; }
    [JsonInclude] public Pos? RecoveryProbe { get; internal set; }
    [JsonInclude] public float RecoveryProbeHeight { get; internal set; }
    [JsonInclude] public int RecoverySearchIndex { get; internal set; }
    [JsonInclude] public float RallyX { get; internal set; }
    [JsonInclude] public float RallyZ { get; internal set; }
    [JsonInclude] public float RallyY { get; internal set; }
    [JsonInclude] public bool RallyOnHallSteps { get; internal set; }
    [JsonInclude] public bool RecoveryProbeAtRally { get; internal set; }
    [JsonInclude] public bool IsWading { get; internal set; }
    [JsonInclude] public bool HasSafeBank { get; internal set; }
    [JsonInclude] public float SafeBankX { get; internal set; }
    [JsonInclude] public float SafeBankY { get; internal set; }
    [JsonInclude] public float SafeBankZ { get; internal set; }
    [JsonInclude] public bool WaterRescuePending { get; internal set; }
    [JsonInclude] public bool WaterRescueBlocked { get; internal set; }
    [JsonInclude] public long WaterRescueSequence { get; internal set; }
    [JsonInclude] public double Accumulator { get; internal set; }
    [JsonInclude] public long Tick { get; internal set; }
    [JsonInclude] public long AcknowledgedInput { get; internal set; }
    [JsonInclude] public Pos[] Route { get; internal set; } = [];
    [JsonInclude] public int RouteIndex { get; internal set; }
    [JsonInclude] public double BlockedSeconds { get; internal set; }
    [JsonInclude] public bool RouteBridgeBlocked { get; internal set; }
    [JsonInclude] public GameSpeed? CommandSpeedBeforePossession { get; internal set; }
    [JsonIgnore] public bool DirectControl { get; internal set; }
    [JsonIgnore] public bool Incapacitated => Health <= 0;
    [JsonIgnore] public Vector3 Position => new(X, Y, Z);
    [JsonIgnore] public Vector3 RecoveryCollisionFocus => RecoveryProbe is { } probe
        ? RecoveryProbeAtRally ? new(RallyX, RecoveryProbeHeight, RallyZ) :
            new(probe.X + .5f, RecoveryProbeHeight, probe.Y + .5f) : new(RallyX, RallyY, RallyZ);
    [JsonIgnore] public Vector3 WaterRescueCollisionFocus => HasSafeBank
        ? new(SafeBankX, SafeBankY + .05f, SafeBankZ) : new(RallyX, RallyY + .05f, RallyZ);
    [JsonIgnore] public string Equipment => Weapon switch
    {
        HeroWeapon.Bow => "Bow", HeroWeapon.FireBolt => "Fire bolt", _ => "Sword and shield",
    };
    [JsonIgnore] public bool CollisionReady { get; internal set; }
    [JsonIgnore] public bool GeometryBlocked { get; internal set; }
    [JsonIgnore] internal HeroInput Input;
    [JsonInclude] public HeroButtons PendingButtons { get; internal set; }

    internal HeroState Copy()
    {
        var copy = (HeroState)MemberwiseClone();
        copy.HitEnemyIds = (int[])HitEnemyIds.Clone();
        copy.Route = (Pos[])Route.Clone();
        copy.Projectiles = Projectiles.Select(projectile => projectile with { }).ToArray();
        return copy;
    }

    internal void CopyFrom(HeroState source)
    {
        Id = source.Id; X = source.X; Y = source.Y; Z = source.Z;
        VelocityY = source.VelocityY; Yaw = source.Yaw; Grounded = source.Grounded;
        Pitch = source.Pitch; Weapon = source.Weapon; Mana = source.Mana; BowDrawSeconds = source.BowDrawSeconds;
        RangedCooldown = source.RangedCooldown; CastSeconds = source.CastSeconds;
        ShotSequence = source.ShotSequence; LastShotWeapon = source.LastShotWeapon;
        NextProjectileId = source.NextProjectileId;
        Projectiles = source.Projectiles.Select(projectile => projectile with { }).ToArray();
        IsClimbing = source.IsClimbing; LadderWallId = source.LadderWallId; LadderSlot = source.LadderSlot;
        LadderProgress = source.LadderProgress; LadderGrabCooldown = source.LadderGrabCooldown;
        LadderExitBlocked = source.LadderExitBlocked; DescentWallId = source.DescentWallId; DescentSlot = source.DescentSlot;
        LadderLandingProgress = source.LadderLandingProgress; LadderLandingDirection = source.LadderLandingDirection;
        LadderForwardDescent = source.LadderForwardDescent;
        HitSequence = source.HitSequence; BlockSequence = source.BlockSequence;
        DamageSequence = source.DamageSequence; GuardBreakSequence = source.GuardBreakSequence;
        Health = source.Health; Stamina = source.Stamina;
        AttackSeconds = source.AttackSeconds; HitEnemyIds = (int[])source.HitEnemyIds.Clone();
        RollSeconds = source.RollSeconds; RollX = source.RollX; RollZ = source.RollZ;
        Blocking = source.Blocking; RecoverySeconds = source.RecoverySeconds;
        RecoveryProbe = source.RecoveryProbe; RecoveryProbeHeight = source.RecoveryProbeHeight;
        RecoverySearchIndex = source.RecoverySearchIndex;
        RallyY = source.RallyY; RallyOnHallSteps = source.RallyOnHallSteps;
        RecoveryProbeAtRally = source.RecoveryProbeAtRally;
        IsWading = source.IsWading; HasSafeBank = source.HasSafeBank;
        SafeBankX = source.SafeBankX; SafeBankY = source.SafeBankY; SafeBankZ = source.SafeBankZ;
        WaterRescuePending = source.WaterRescuePending; WaterRescueSequence = source.WaterRescueSequence;
        WaterRescueBlocked = source.WaterRescueBlocked;
        RallyX = source.RallyX; RallyZ = source.RallyZ; Accumulator = source.Accumulator;
        Tick = source.Tick; AcknowledgedInput = source.AcknowledgedInput;
        Route = (Pos[])source.Route.Clone(); RouteIndex = source.RouteIndex;
        BlockedSeconds = source.BlockedSeconds;
        RouteBridgeBlocked = source.RouteBridgeBlocked;
        CommandSpeedBeforePossession = source.CommandSpeedBeforePossession;
        DirectControl = source.DirectControl; CollisionReady = source.CollisionReady;
        GeometryBlocked = source.GeometryBlocked;
        Input = source.Input; PendingButtons = source.PendingButtons;
    }

    internal void SetPosition(Vector3 position) { X = position.X; Y = position.Y; Z = position.Z; }

    internal void Validate(int width, int height)
    {
        if (Id != 1 || !float.IsFinite(X) || !float.IsFinite(Y) || !float.IsFinite(Z) ||
            !float.IsFinite(VelocityY) || !float.IsFinite(Yaw) || !float.IsFinite(RallyX) || !float.IsFinite(RallyZ) ||
            X < Radius || Z < Radius || X > width - Radius || Z > height - Radius || Y < -64 || Y > 4096 ||
            Math.Abs(VelocityY) > 1024 ||
            !float.IsFinite(Pitch) || Math.Abs(Pitch) > 1.45f || !Enum.IsDefined(Weapon) || !Enum.IsDefined(LastShotWeapon) ||
            !double.IsFinite(Mana) || Mana < 0 || Mana > HeroRangedCombat.MaximumMana ||
            !double.IsFinite(BowDrawSeconds) || BowDrawSeconds < 0 || BowDrawSeconds > HeroRangedCombat.FullDrawSeconds ||
            !double.IsFinite(RangedCooldown) || RangedCooldown < 0 || RangedCooldown > HeroRangedCombat.FireCooldown ||
            !double.IsFinite(CastSeconds) || CastSeconds < 0 || CastSeconds > .35 ||
            ShotSequence < 0 || NextProjectileId <= 0 || Projectiles is null || Projectiles.Length > 64 ||
            Projectiles.Any(projectile => projectile is null || !projectile.Valid(NextProjectileId) ||
                projectile.X < 0 || projectile.Z < 0 || projectile.X >= width || projectile.Z >= height) ||
            Projectiles.Select(projectile => projectile.Id).Distinct().Count() != Projectiles.Length ||
            !float.IsFinite(LadderProgress) || LadderProgress < 0 || LadderProgress > 1 ||
            !double.IsFinite(LadderGrabCooldown) || LadderGrabCooldown < 0 || LadderGrabCooldown > 1 ||
            !float.IsFinite(LadderLandingProgress) || LadderLandingProgress < 0 || LadderLandingProgress > 1 ||
            LadderLandingDirection is < -1 or > 1 ||
            (LadderLandingProgress > 0 || LadderLandingDirection != 0) && (!IsClimbing || LadderProgress != 1) ||
            LadderSlot < 0 || LadderWallId is <= 0 || IsClimbing != LadderWallId.HasValue ||
            DescentWallId is <= 0 || DescentSlot < 0 || IsClimbing && (Grounded || RollSeconds > 0) ||
            HitSequence < 0 || BlockSequence < 0 || DamageSequence < 0 || GuardBreakSequence < 0 ||
            RallyX < Radius || RallyZ < Radius || RallyX > width - Radius || RallyZ > height - Radius ||
            !float.IsFinite(RallyY) || RallyY < -64 || RallyY > 4096 ||
            !float.IsFinite(SafeBankX) || !float.IsFinite(SafeBankY) || !float.IsFinite(SafeBankZ) ||
            HasSafeBank && (SafeBankX < Radius || SafeBankZ < Radius || SafeBankX > width - Radius ||
                SafeBankZ > height - Radius || SafeBankY < -64 || SafeBankY > 4096) ||
            WaterRescueSequence < 0 || WaterRescuePending && (IsClimbing || RollSeconds > 0 || IsWading) ||
            WaterRescueBlocked && !WaterRescuePending ||
            RecoveryProbeAtRally && RecoveryProbe is null ||
            !double.IsFinite(Health) || Health < 0 || Health > MaximumHealth ||
            !double.IsFinite(Stamina) || Stamina < 0 || Stamina > MaximumStamina ||
            !double.IsFinite(Accumulator) || Accumulator < 0 || Accumulator >= 1.0 / 60 + 1e-8 ||
            !double.IsFinite(AttackSeconds) || AttackSeconds != -1 && (AttackSeconds < 0 || AttackSeconds > AttackDuration) ||
            !double.IsFinite(RollSeconds) || RollSeconds < 0 || RollSeconds > .45 ||
            !float.IsFinite(RollX) || !float.IsFinite(RollZ) ||
            !double.IsFinite(RecoverySeconds) || RecoverySeconds < 0 || RecoverySeconds > 15 ||
            !float.IsFinite(RecoveryProbeHeight) || RecoveryProbeHeight < -64 || RecoveryProbeHeight > 4096 ||
            RecoverySearchIndex < 0 || RecoverySearchIndex > width * height + 1 ||
            RecoveryProbe is { } probe && (probe.X < 0 || probe.Y < 0 || probe.X >= width || probe.Y >= height) ||
            !double.IsFinite(BlockedSeconds) || BlockedSeconds < 0 || BlockedSeconds > 30 ||
            CommandSpeedBeforePossession is { } savedSpeed && !Enum.IsDefined(savedSpeed) ||
            Tick < 0 || AcknowledgedInput < 0 || HitEnemyIds is null || Route is null ||
            (PendingButtons & ~(HeroButtons.Jump | HeroButtons.Roll | HeroButtons.Attack | HeroButtons.ReleaseBow)) != 0 ||
            RouteIndex < 0 || RouteIndex > Route.Length || HitEnemyIds.Length > SettlementState.MaximumEnemySwarm ||
            HitEnemyIds.Any(id => id <= 0) || HitEnemyIds.Distinct().Count() != HitEnemyIds.Length ||
            Route.Any(p => p.X < 0 || p.Y < 0 || p.X >= width || p.Y >= height))
            throw new InvalidDataException("Saved hero state is invalid.");
        DirectControl = false;
        LadderForwardDescent = false;
        Blocking = false;
        BowDrawSeconds = 0;
        Input = default;
    }
}
