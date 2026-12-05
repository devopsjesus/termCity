using TermCity.Core.Util;
using System.Numerics;
using System.Collections.Concurrent;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed class SiegeEnemy
{
    public SiegeEnemyKind Kind { get; internal set; }
    public SiegeEnemyDefinition Definition => SiegeEnemies.Get(Kind);
    public int Id { get; internal set; }
    public double X { get; internal set; }
    public double Y { get; internal set; }
    public float Elevation { get; internal set; }
    public float PreviousElevation { get; internal set; }
    public int? LadderWallId { get; internal set; }
    public int LadderSlot { get; internal set; }
    public float LadderProgress { get; internal set; }
    public bool IsClimbing => LadderWallId.HasValue;
    public bool PursuingHero { get; internal set; }
    public Vector2 HeroTarget { get; internal set; }
    internal bool LadderDescending;
    internal bool LadderMounting;
    internal float FallVelocity;
    internal List<EnemyTraversalStep>? TraversalPlan;
    internal EnemyTraversalSearch? TraversalSearch;
    // Geometry-only memoization may be shared by worker forks; geometry changes detach the cache.
    internal ConcurrentDictionary<(Vector3 From, Vector3 To), bool> TraversalConnections = new();
    internal Vector3 TraversalTarget;
    internal Vector3? TraversalApproach;
    internal Vector3 TraversalApproachHero;
    internal int TraversalApproachTopology = -1;
    internal int TraversalTopology = -1;
    internal int TraversalLadderSignature;
    internal int TraversalMapVersion = -1;
    internal long TraversalCollisionVersion = -1;
    internal HeroCollisionWorld? TraversalCollisionWorld;
    internal double TraversalRetry;
    public Vector3 WorldFeet(GameMap map) => new((float)X,
        TerrainSprite.ActorGroundElevation(map, (float)X, (float)Y, Elevation, IsClimbing) + Elevation, (float)Y);
    public double Health { get; internal set; }
    public double MaxHealth { get; internal set; }
    public int Tier { get; internal set; }
    public int AppearanceSeed { get; internal set; }
    public double SizeVariation => Definition.IsTroll ? 1 + (AppearanceSeed % 301) / 800d : 1;
    public double HeightFeet => Definition.IsTroll ? 8 * SizeVariation : Kind == SiegeEnemyKind.Orc ? 6 : 4.5;
    public double BodyScale => Definition.BodyScale(Tier) * SizeVariation;
    public double CollisionRadius => Definition.CollisionRadius(Tier) * SizeVariation;
    internal double PreviousX, PreviousY, WalkDistance, PreviousWalkDistance;
    internal bool MotionInitialized;
    internal List<Pos> Route = [];
    internal int RouteIndex;
    internal double AttackCooldown, BlockedSeconds;
    public bool OrcAttacking { get; internal set; }
    public double OrcAttackSeconds { get; internal set; }
    internal double PreviousOrcAttackSeconds;
    internal int? OrcDefenderTargetId;

    internal SiegeEnemy SnapshotCopy()
    {
        var copy = (SiegeEnemy)MemberwiseClone();
        copy.Route = new(Route);
        copy.TraversalPlan = TraversalPlan is null ? null : new(TraversalPlan);
        copy.TraversalSearch = TraversalSearch?.SnapshotCopy();
        return copy;
    }

    internal void CopySnapshot(SiegeEnemy source)
    {
        Kind = source.Kind;
        Id = source.Id;
        X = source.X; Y = source.Y;
        Elevation = source.Elevation; PreviousElevation = source.PreviousElevation;
        LadderWallId = source.LadderWallId; LadderSlot = source.LadderSlot;
        LadderProgress = source.LadderProgress; LadderDescending = source.LadderDescending;
        LadderMounting = source.LadderMounting;
        FallVelocity = source.FallVelocity;
        PursuingHero = source.PursuingHero; HeroTarget = source.HeroTarget;
        TraversalPlan = source.TraversalPlan is null ? null : new(source.TraversalPlan);
        TraversalSearch = source.TraversalSearch?.SnapshotCopy();
        TraversalConnections = source.TraversalConnections;
        TraversalTarget = source.TraversalTarget;
        TraversalApproach = source.TraversalApproach; TraversalApproachHero = source.TraversalApproachHero;
        TraversalApproachTopology = source.TraversalApproachTopology;
        TraversalTopology = source.TraversalTopology; TraversalRetry = source.TraversalRetry;
        TraversalLadderSignature = source.TraversalLadderSignature;
        TraversalMapVersion = source.TraversalMapVersion; TraversalCollisionVersion = source.TraversalCollisionVersion;
        TraversalCollisionWorld = source.TraversalCollisionWorld;
        Health = source.Health; MaxHealth = source.MaxHealth;
        Tier = source.Tier; AppearanceSeed = source.AppearanceSeed;
        PreviousX = source.PreviousX; PreviousY = source.PreviousY;
        WalkDistance = source.WalkDistance; PreviousWalkDistance = source.PreviousWalkDistance;
        MotionInitialized = source.MotionInitialized;
        Route = new(source.Route);
        RouteIndex = source.RouteIndex;
        AttackCooldown = source.AttackCooldown; BlockedSeconds = source.BlockedSeconds;
        OrcAttacking = source.OrcAttacking;
        OrcAttackSeconds = source.OrcAttackSeconds;
        PreviousOrcAttackSeconds = source.PreviousOrcAttackSeconds;
        OrcDefenderTargetId = source.OrcDefenderTargetId;
    }
}
