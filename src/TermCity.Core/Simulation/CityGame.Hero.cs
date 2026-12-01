using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.Util;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed partial class CityGame
{
    public HeroState? Hero { get; internal set; }
    internal HeroCollisionWorld? HeroCollision { get; set; }
    private const double HeroStep = 1.0 / 60;
    private HeroCollisionWorld? _heroRouteCollision;
    private readonly Dictionary<Pos, Vector3?> _heroRouteSupports = [];
    private readonly Dictionary<(Pos From, Pos To), bool> _heroRouteEdges = [];

    private bool HeroOccupies(CellRect footprint) => Hero is { Incapacitated: false } hero &&
        hero.X + HeroState.Radius > footprint.X && hero.X - HeroState.Radius < footprint.Right + 1 &&
        hero.Z + HeroState.Radius > footprint.Y && hero.Z - HeroState.Radius < footprint.Bottom + 1;

    private void CreateFounder()
    {
        if (!Config.HeroPrototype || Settlement is null) return;
        var entrance = FounderHallEntrance() ??
            throw new InvalidOperationException("The founded settlement has no hall entrance for its founder.");
        if (!HeroHallSpawnClear(entrance))
            throw new InvalidOperationException("The founded settlement's hall steps have no clear founder standing area.");
        Hero = new HeroState
        {
            X = entrance.Feet.X, Z = entrance.Feet.Z, Y = entrance.Feet.Y,
            RallyX = entrance.Feet.X, RallyZ = entrance.Feet.Z, RallyY = entrance.Feet.Y,
            RallyOnHallSteps = true, Grounded = true,
            Yaw = MathF.Atan2(-entrance.Outward.X, -entrance.Outward.Y),
        };
    }

    private HallEntrance? FounderHallEntrance()
    {
        if (Settlement is not { } settlement) return null;
        foreach (var area in Map.BuildingFootprints.Values)
            if (settlement.Bounds.Contains(new(area.X, area.Y)) &&
                Map.BuildingAt(area.X, area.Y) is { Name: "Motte and Bailey" } hall)
                return HallEntranceLayout.ForBuilding(Map, area, hall);
        return null;
    }

    private bool HeroHallSpawnClear(HallEntrance entrance) =>
        entrance.Clearance.Cells().All(cell => Map.InBounds(cell) && Map.TerrainAt(cell.X, cell.Y).Buildable &&
            (Map.BuildingAt(cell.X, cell.Y) is null or { Name: "Motte and Bailey" }) &&
            Map.FeatureAt(cell.X, cell.Y) is null) &&
        Settlement is { } settlement && !settlement.GroundBlocked(new(entrance.Feet.X, entrance.Feet.Z), HeroState.Radius);

    private bool HeroSpawnClear(Pos cell) => Map.InBounds(cell) && Map.TerrainAt(cell.X, cell.Y).Buildable &&
        Map.BuildingAt(cell.X, cell.Y) is null && Map.FeatureAt(cell.X, cell.Y) is null &&
        Settlement is { } settlement && !settlement.GroundBlocked(new(cell.X + .5f, cell.Y + .5f), HeroState.Radius);

    private bool HeroRouteClear(Pos cell) => Map.InBounds(cell) && TravelRoutes.Walkable(Map, Map.Index(cell.X, cell.Y)) &&
        Map.BuildingAt(cell.X, cell.Y) is null && Settlement is { } settlement &&
        !settlement.GroundBlocked(new(cell.X + .5f, cell.Y + .5f), HeroState.Radius) &&
        HeroWaypointSupported(cell);

    private bool HeroRoutePhysicsCell(Pos cell)
    {
        if (Map.TerrainAt(cell.X, cell.Y).Name == Terrain.DefaultTerrains.WaterName) return true;
        for (int z = cell.Y - 1; z <= cell.Y + 1; z++)
            for (int x = cell.X - 1; x <= cell.X + 1; x++)
                if (Map.InBounds(x, z) && Map.HasRoad(x, z)) return true;
        return Map.Footbridges.Any(bridge => bridge.Cells().Contains(cell));
    }

    private bool HeroRoutePrepared(Pos cell)
    {
        if (HeroCollision is not { Ready: true } collision) return false;
        float x = cell.X + .5f, z = cell.Y + .5f;
        return x - HeroState.Radius >= collision.Bounds.Min.X && x + HeroState.Radius <= collision.Bounds.Max.X &&
            z - HeroState.Radius >= collision.Bounds.Min.Z && z + HeroState.Radius <= collision.Bounds.Max.Z;
    }

    private bool HeroWaypointSupported(Pos cell) =>
        !HeroRoutePrepared(cell) || !HeroRoutePhysicsCell(cell) || HeroRouteSupport(cell, out _);

    private bool HeroRouteSupport(Pos cell, out Vector3 feet)
    {
        var collision = HeroCollision!;
        if (!ReferenceEquals(_heroRouteCollision, collision))
        {
            _heroRouteCollision = collision;
            _heroRouteSupports.Clear();
            _heroRouteEdges.Clear();
        }
        if (_heroRouteSupports.TryGetValue(cell, out var cached))
        {
            feet = cached ?? default;
            return cached.HasValue;
        }
        bool wet = Map.TerrainAt(cell.X, cell.Y).Name == Terrain.DefaultTerrains.WaterName;
        float terrain = wet ? TerrainSprite.Elevation(Map, cell.X, cell.Y) :
            TerrainSprite.GroundElevation(Map, cell.X + .5f, cell.Y + .5f);
        var point = new Vector2(cell.X + .5f, cell.Y + .5f);
        float expected = terrain;
        if (!wet && Map.RoadCount > 0)
        {
            var roads = Map.JunctionRoadLayout ??= new RoadMeshLayout(Map,
                Map.TravelRoadPaths ??= RoadCurves.Extract(Map, (_, _) => false));
            if (roads.TryHeightAt(point, out float grade)) expected = grade;
        }
        // Dry routes use terrain/road layers, not a nearby building's roof.
        float top = Math.Min(collision.Bounds.Max.Y - HeroState.Height - .001f, expected + .5f);
        if (wet) top = collision.Bounds.Max.Y - HeroState.Height - .001f;
        float bottom = wet ? terrain + .015f : Math.Max(collision.Bounds.Min.Y, Math.Min(terrain, expected) - .5f);
        feet = default;
        if (top > bottom && collision.TryGround(new(point.X, top, point.Y), top - bottom,
            out var ground, out var normal) && normal.Y >= HeroCollisionWorld.MinimumSupportNormalY)
        {
            // A center ray lies below the standing body on slopes; seat the whole volume.
            foreach (float lift in new[] { .001f, .02f, .04f, .08f, .16f, .32f })
            {
                var raised = ground + Vector3.UnitY * lift;
                if (!collision.Contains(raised, HeroState.Radius, HeroState.Height)) continue;
                var standing = collision.Move(raised, -Vector3.UnitY * (lift + .02f), HeroState.Radius, HeroState.Height);
                if (!standing.Grounded || wet && standing.Feet.Y <= bottom) continue;
                bool supported = true;
                float marginDrop = .2f + 2 * HeroState.Radius *
                    new Vector2(normal.X, normal.Z).Length() / normal.Y;
                foreach (var offset in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
                    if (!collision.TryGround(standing.Feet + offset * HeroState.Radius + Vector3.UnitY * .03f,
                        marginDrop, out _, out var edgeNormal) || edgeNormal.Y < HeroCollisionWorld.MinimumSupportNormalY)
                    {
                        supported = false;
                        break;
                    }
                if (!supported) break;
                feet = standing.Feet;
                _heroRouteSupports[cell] = feet;
                return true;
            }
        }
        _heroRouteSupports[cell] = null;
        return false;
    }

    private bool HeroRouteEdgeClear(Pos from, Pos to)
    {
        if (from == to || !HeroRoutePrepared(from) || !HeroRoutePrepared(to) ||
            !HeroRoutePhysicsCell(from) && !HeroRoutePhysicsCell(to)) return true;
        if (!HeroRouteSupport(from, out var start) || !HeroRouteSupport(to, out var end)) return false;
        if (_heroRouteEdges.TryGetValue((from, to), out bool cached)) return cached;
        var feet = start;
        var horizontal = (end - start) with { Y = 0 };
        // Match controller motion; an interpolated upward sweep could fake a ramp through a high side.
        for (int i = 0; i < 4; i++)
        {
            var displacement = horizontal / 4;
            displacement.Y = Math.Min(0, end.Y - start.Y) / 4 - .02f;
            feet = HeroCollision!.Move(feet, displacement, HeroState.Radius, HeroState.Height).Feet;
        }
        bool clear = Vector2.DistanceSquared(new(feet.X, feet.Z), new(end.X, end.Z)) < .0064f &&
            Math.Abs(feet.Y - end.Y) < .15f;
        return _heroRouteEdges[(from, to)] = clear;
    }

    internal void ApplyHeroInput(HeroInput input, bool directControl, HeroCollisionWorld? collision)
    {
        input.Validate();
        if (Hero is not { } hero) return;
        HeroCollision = collision;
        hero.CollisionReady = collision?.Ready == true;
        hero.DirectControl = directControl && !hero.Incapacitated;
        if (input.Sequence <= hero.AcknowledgedInput) return;
        if (!hero.DirectControl || input.Forward <= .1f) hero.LadderForwardDescent = false;
        hero.Input = input;
        hero.PendingButtons |= input.Buttons & (HeroButtons.Jump | HeroButtons.Roll | HeroButtons.Attack | HeroButtons.ReleaseBow);
        hero.AcknowledgedInput = input.Sequence;
    }

    private void AdvanceHeroWorld(double seconds)
    {
        var hero = Hero!;
        double remaining = seconds;
        while (remaining > 1e-10)
        {
            double scale = Config.SecondsPerWeek(GameSpeed.Slow) / Config.SecondsPerWeek(Speed);
            double consumed = Math.Min(remaining, (HeroStep - hero.Accumulator) / scale);
            hero.Accumulator += consumed * scale;
            remaining = Math.Max(0, remaining - consumed);
            if (hero.Accumulator + 1e-9 < HeroStep) break;
            hero.Accumulator = Math.Max(0, hero.Accumulator - HeroStep);
            long controllerStarted = ProfileUpdates ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            AdvanceHero(HeroStep);
            AdvanceHeroProjectiles(HeroStep);
            if (ProfileUpdates)
                LastHeroControllerMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(controllerStarted).TotalMilliseconds;
            AdvanceSiege(HeroStep * Config.MediumSecondsPerWeek / Config.SecondsPerWeek(GameSpeed.Slow));
            hero.Tick++;
        }
    }

    private void AdvanceHero(double seconds)
    {
        var hero = Hero!;
        hero.CollisionReady = HeroCollision?.Ready == true;
        if (hero.Incapacitated)
        {
            hero.DirectControl = false;
            hero.RecoverySeconds = Math.Max(0, hero.RecoverySeconds - seconds);
            if (hero.RecoverySeconds <= 0 && hero.Tick % 60 == 0) RecoverHero();
            return;
        }
        if (HeroCollision is not { Ready: true } collision)
        {
            hero.CollisionReady = false;
            hero.GeometryBlocked = false;
            return;
        }
        hero.CollisionReady = true;
        hero.GeometryBlocked = false;
        if (hero.WaterRescuePending)
        {
            TryRescueHeroFromWater(collision);
            return;
        }
        if (!collision.Contains(hero.Position, HeroState.Radius, HeroState.Height))
        {
            hero.VelocityY = 0;
            if (!collision.TryResolvePenetration(hero.Position, HeroState.Radius, HeroState.Height, out var clear))
            {
                hero.GeometryBlocked = true;
                hero.Blocking = false;
                return;
            }
            hero.SetPosition(clear);
            hero.Grounded = collision.Move(clear, Vector3.Zero, HeroState.Radius, HeroState.Height).Grounded;
            if (hero.IsClimbing) ReleaseHeroLadder();
        }
        hero.LadderGrabCooldown = Math.Max(0, hero.LadderGrabCooldown - seconds);
        var input = hero.DirectControl ? hero.Input : default;
        if (hero.DirectControl)
        {
            hero.Pitch = input.Pitch;
            if (input.Weapon is { } weapon && weapon != hero.Weapon && hero.AttackSeconds < 0)
            {
                hero.Weapon = weapon;
                hero.BowDrawSeconds = 0;
                hero.Blocking = false;
            }
        }
        var actions = hero.PendingButtons;
        hero.PendingButtons = HeroButtons.None;
        if (hero.DirectControl) hero.Yaw = input.Yaw;
        var forward = new Vector3(-MathF.Sin(hero.Yaw), 0, -MathF.Cos(hero.Yaw));
        var direction = input.WalkingDirection;
        if (!hero.DirectControl && hero.DescentWallId is { } descentWall &&
            Settlement!.HeroLadders(this).FirstOrDefault(l => l.WallId == descentWall && l.Slot == hero.DescentSlot) is var descent &&
            descent.WallId != 0 && !hero.IsClimbing)
        {
            direction = descent.TopLanding - hero.Position;
            direction.Y = 0;
            if (direction.LengthSquared() > 1) direction = Vector3.Normalize(direction);
        }
        else if (!hero.DirectControl && hero.RouteIndex < hero.Route.Length && !hero.IsClimbing)
        {
            var goal = hero.Route[hero.RouteIndex];
            if (!HeroWaypointSupported(goal) || !HeroRouteEdgeClear(new((int)hero.X, (int)hero.Z), goal))
            {
                var replan = CommandHero(hero.Route[^1]);
                if (!replan.Success)
                {
                    hero.Route = []; hero.RouteIndex = 0;
                    hero.RouteBridgeBlocked = true; hero.BlockedSeconds = 30;
                }
                else if (hero.RouteIndex < hero.Route.Length) goal = hero.Route[hero.RouteIndex];
            }
            direction = hero.RouteIndex < hero.Route.Length
                ? new(goal.X + .5f - hero.X, 0, goal.Y + .5f - hero.Z) : Vector3.Zero;
            if (hero.RouteIndex < hero.Route.Length && direction.Length() < .08f)
            {
                hero.RouteIndex++; direction = Vector3.Zero;
            }
            else if (direction.LengthSquared() > .000001f)
            {
                direction = Vector3.Normalize(direction);
                hero.Yaw = MathF.Atan2(-direction.X, -direction.Z);
            }
        }
        if (AdvanceHeroLadder(seconds, input, actions, direction, collision))
        {
            if (!hero.Incapacitated) AdvanceHeroCombat(seconds, actions);
            return;
        }
        hero.IsWading = HeroWaterContactAt(hero.Position) == HeroWaterContact.Shallow;
        if (hero.IsWading) hero.RollSeconds = 0;
        hero.Blocking = hero.Weapon == HeroWeapon.SwordShield && (input.Buttons & HeroButtons.Block) != 0 && hero.Stamina > 0 &&
            hero.AttackSeconds < 0 && hero.RollSeconds <= 0;
        bool sprint = !hero.IsWading && (input.Buttons & HeroButtons.Sprint) != 0 && hero.Stamina > 0 &&
            !hero.Blocking && hero.AttackSeconds < 0 && hero.RollSeconds <= 0 && direction.LengthSquared() > .01f;
        if (!hero.IsWading && hero.Grounded && hero.RollSeconds <= 0 && hero.AttackSeconds < 0 &&
            (actions & HeroButtons.Roll) != 0 && hero.Stamina >= 25)
        {
            var roll = direction.LengthSquared() > .01f ? direction : forward;
            hero.RollX = roll.X; hero.RollZ = roll.Z;
            hero.RollSeconds = .45;
            hero.Stamina -= 25;
            hero.Blocking = false;
        }
        if (hero.Grounded && hero.RollSeconds <= 0 && (actions & HeroButtons.Jump) != 0 && hero.Stamina >= 12)
        {
            hero.VelocityY = 5.2f;
            hero.Grounded = false;
            hero.Stamina -= 12;
        }
        if (hero.Weapon == HeroWeapon.SwordShield && hero.RollSeconds <= 0 && hero.AttackSeconds < 0 && !hero.Blocking &&
            (actions & HeroButtons.Attack) != 0 && hero.Stamina >= 10)
        {
            hero.AttackSeconds = 0;
            hero.HitEnemyIds = [];
            hero.Stamina -= 10;
        }
        float speed = sprint ? HeroState.SprintSpeed : hero.Blocking ? 1.2f : hero.AttackSeconds >= 0 ? 1.7f : HeroState.WalkSpeed;
        if (hero.RollSeconds > 0)
        {
            direction = new(hero.RollX, 0, hero.RollZ);
            speed = 5.6f;
            hero.RollSeconds = Math.Max(0, hero.RollSeconds - seconds);
        }
        if (hero.IsWading) speed = Math.Min(speed, HeroState.WalkSpeed * HeroState.WadingSpeedFactor);
        if (sprint) hero.Stamina = Math.Max(0, hero.Stamina - 18 * seconds);
        else if (!hero.Blocking && hero.RollSeconds <= 0 && hero.AttackSeconds < 0)
            hero.Stamina = Math.Min(HeroState.MaximumStamina, hero.Stamina + 22 * seconds);
        hero.VelocityY -= 9.8f * (float)seconds;
        var displacement = HeroBodyDisplacement(direction * speed * (float)seconds);
        displacement.Y = hero.VelocityY * (float)seconds;
        var result = collision.Move(hero.Position, displacement,
            HeroState.Radius, HeroState.Height);
        float moved = new Vector2(result.Feet.X - hero.X, result.Feet.Z - hero.Z).Length();
        hero.BlockedSeconds = hero.RouteBridgeBlocked ? 30 : !hero.DirectControl && hero.RouteIndex < hero.Route.Length &&
            direction.LengthSquared() > .01f && moved < .001f
            ? Math.Min(30, hero.BlockedSeconds + seconds) : 0;
        if (!hero.DirectControl && hero.RouteIndex < hero.Route.Length && hero.BlockedSeconds > .25 &&
            moved < .001f && new Vector2(displacement.X, displacement.Z).LengthSquared() > .0001f)
        {
            var cell = new Pos((int)hero.X, (int)hero.Z);
            var goal = hero.Route[hero.RouteIndex];
            if (HeroRoutePrepared(cell) && HeroRoutePrepared(goal) &&
                (HeroRoutePhysicsCell(cell) || HeroRoutePhysicsCell(goal)))
                _heroRouteEdges[(cell, goal)] = false;
        }
        float impact = hero.VelocityY;
        hero.SetPosition(result.Feet);
        hero.Grounded = result.Grounded;
        if (result.HitCeiling && hero.VelocityY > 0 || result.Grounded)
            hero.VelocityY = 0;
        var waterContact = HeroWaterContactAt(hero.Position);
        if (result.Grounded && impact < -7 && waterContact != HeroWaterContact.Deep)
            HurtHero((-impact - 7) * 22, hero.Position);
        hero.IsWading = waterContact == HeroWaterContact.Shallow;
        if (hero.IsWading) hero.RollSeconds = 0;
        if (!hero.Incapacitated && waterContact == HeroWaterContact.Deep)
        {
            BeginHeroWaterRescue(collision);
            return;
        }
        if (hero.Grounded && waterContact == HeroWaterContact.Dry && HeroSafeBankClear(hero.Position, collision))
        {
            hero.HasSafeBank = true;
            hero.SafeBankX = hero.X; hero.SafeBankY = hero.Y; hero.SafeBankZ = hero.Z;
        }
        if (!hero.Incapacitated) AdvanceHeroCombat(seconds, actions);
    }

    public HeroWaterContact HeroWaterContactAt(Vector3 feet)
    {
        int x = (int)MathF.Floor(feet.X), z = (int)MathF.Floor(feet.Z);
        // Elevated bridge decks stay dry; the shoreline band is a hero rule, not physical water depth.
        if (!Map.InBounds(x, z) || Map.TerrainAt(x, z).Name != Terrain.DefaultTerrains.WaterName ||
            feet.Y > TerrainSprite.Elevation(Map, x, z) + .015f)
            return HeroWaterContact.Dry;
        foreach (var (dx, dz) in RoadNetwork.Neighbors)
            if (Map.InBounds(x + dx, z + dz) && Map.TerrainAt(x + dx, z + dz).Buildable)
                return HeroWaterContact.Shallow;
        return HeroWaterContact.Deep;
    }

    private bool HeroSafeBankClear(Vector3 feet, HeroCollisionWorld collision)
    {
        var cell = new Pos((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z));
        if (!HeroSpawnClear(cell) || Settlement!.GroundBlocked(new(feet.X, feet.Z), HeroState.Radius) ||
            Math.Abs(feet.Y - TerrainSprite.GroundElevation(Map, feet.X, feet.Z)) > .3f ||
            !collision.Contains(feet, HeroState.Radius, HeroState.Height)) return false;
        foreach (var offset in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
        {
            var edge = feet + offset * HeroState.Radius;
            int x = (int)MathF.Floor(edge.X), z = (int)MathF.Floor(edge.Z);
            if (!Map.InBounds(x, z) || !Map.TerrainAt(x, z).Buildable ||
                !collision.TryGround(edge + Vector3.UnitY * .05f, .15f, out _, out var normal) ||
                normal.Y < HeroCollisionWorld.MinimumSupportNormalY) return false;
        }
        return HeroRecoveryActorsClear(feet);
    }

    private bool HeroRecoveryActorsClear(Vector3 feet) => Settlement is { } settlement &&
        !settlement.Enemies.Any(e => e.Health > 0 &&
            Vector2.DistanceSquared(new((float)e.X, (float)e.Y), new(feet.X, feet.Z)) < 16) &&
        !settlement.Defenders.Any(d => d.Health > 0 &&
            Math.Abs(TerrainSprite.ActorGroundElevation(Map, (float)d.X, (float)d.Y, d.Elevation) + d.Elevation - feet.Y) < HeroState.Height &&
            Vector2.DistanceSquared(new((float)d.X, (float)d.Y), new(feet.X, feet.Z)) <
                MathF.Pow(HeroState.Radius + WorldScale.HumanRadius, 2));

    private void BeginHeroWaterRescue(HeroCollisionWorld collision)
    {
        var hero = Hero!;
        double healthPenalty = Math.Min(20, Math.Max(0, hero.Health - 1));
        double staminaPenalty = Math.Min(25, hero.Stamina);
        hero.Health -= healthPenalty; hero.Stamina -= staminaPenalty;
        if (healthPenalty > 0) hero.DamageSequence = checked(hero.DamageSequence + 1);
        hero.WaterRescueSequence = checked(hero.WaterRescueSequence + 1);
        hero.WaterRescuePending = true; hero.WaterRescueBlocked = false; hero.IsWading = false;
        hero.RollSeconds = 0; hero.AttackSeconds = -1; hero.HitEnemyIds = [];
        hero.Blocking = false; hero.BowDrawSeconds = 0; hero.CastSeconds = 0;
        hero.VelocityY = 0; hero.Grounded = false;
        hero.Route = []; hero.RouteIndex = 0; hero.DescentWallId = null;
        hero.Input = default; hero.PendingButtons = HeroButtons.None;
        ReleaseHeroLadder();
        Report(new(Week, EventKind.Flood,
            $"Deep water! Founder rescue requested: {healthPenalty:0.#} health and {staminaPenalty:0.#} stamina lost; awaiting a safe bank.",
            [Map.Index((int)hero.X, (int)hero.Z)]));
        TryRescueHeroFromWater(collision);
    }

    private void TryRescueHeroFromWater(HeroCollisionWorld collision)
    {
        var hero = Hero!;
        var focus = hero.WaterRescueCollisionFocus;
        if (focus.X - HeroState.Radius < collision.Bounds.Min.X || focus.X + HeroState.Radius > collision.Bounds.Max.X ||
            focus.Z - HeroState.Radius < collision.Bounds.Min.Z || focus.Z + HeroState.Radius > collision.Bounds.Max.Z)
            return;
        var center = new Pos((int)focus.X, (int)focus.Z);
        var candidates = new CellRect(Math.Max(0, center.X - 8), Math.Max(0, center.Y - 8),
            Math.Min(Map.Width - 1, center.X + 8) - Math.Max(0, center.X - 8) + 1,
            Math.Min(Map.Height - 1, center.Y + 8) - Math.Max(0, center.Y - 8) + 1).Cells()
            .OrderBy(p => Vector2.DistanceSquared(new(p.X + .5f, p.Y + .5f), new(focus.X, focus.Z)));
        foreach (var candidate in new[] { focus }.Concat(candidates.Select(p =>
            new Vector3(p.X + .5f, TerrainSprite.GroundElevation(Map, p.X + .5f, p.Y + .5f) + .05f, p.Y + .5f))))
        {
            if (!collision.TryGround(candidate, .2f, out var ground, out var normal) ||
                normal.Y < HeroCollisionWorld.MinimumSupportNormalY || !HeroSafeBankClear(ground, collision)) continue;
            hero.SetPosition(ground); hero.Grounded = true; hero.VelocityY = 0;
            hero.WaterRescuePending = false; hero.GeometryBlocked = false;
            hero.WaterRescueBlocked = false;
            hero.Input = default; hero.PendingButtons = HeroButtons.None;
            hero.HasSafeBank = true; hero.SafeBankX = hero.X; hero.SafeBankY = hero.Y; hero.SafeBankZ = hero.Z;
            Report(new(Week, EventKind.Flood, "Founder rescued to safe dry ground. Shallow banks allow wading; deep water requires a bridge.",
                [Map.Index((int)hero.X, (int)hero.Z)], Bad: false));
            return;
        }
        hero.GeometryBlocked = true;
        if (!hero.WaterRescueBlocked)
        {
            hero.WaterRescueBlocked = true;
            Report(new(Week, EventKind.Flood,
                "Founder rescue blocked: no unoccupied, supported dry bank is clear in the prepared area. Awaiting safe recovery ground.",
                [Map.Index((int)hero.X, (int)hero.Z)]));
        }
    }

    private Vector3 HeroBodyDisplacement(Vector3 displacement)
    {
        var hero = Hero!;
        if (Settlement is not { } settlement) return displacement;
        var start = new Vector2(hero.X, hero.Z);
        var movement = new Vector2(displacement.X, displacement.Z);
        float lengthSquared = movement.LengthSquared();
        if (lengthSquared < 1e-12f) return displacement;
        float fraction = 1;
        foreach (var actor in settlement.Enemies.Where(e => e.Health > 0).Select(e =>
            (Point: new Vector2((float)e.X, (float)e.Y), Radius: (float)e.CollisionRadius,
             Height: (float)e.BodyScale * 1.6f, Elevation: e.Elevation, CommittedPose: e.IsClimbing))
            .Concat(settlement.Defenders.Where(d => d.Health > 0).Select(d =>
                (Point: new Vector2((float)d.X, (float)d.Y), Radius: WorldScale.HumanRadius,
                 Height: WorldScale.HumanHeight, Elevation: d.Elevation, CommittedPose: false))))
        {
            float ground = TerrainSprite.ActorGroundElevation(Map, actor.Point.X, actor.Point.Y,
                actor.Elevation, actor.CommittedPose) + actor.Elevation;
            if (hero.Y >= ground + actor.Height || hero.Y + HeroState.Height <= ground) continue;
            var delta = start - actor.Point;
            float radius = HeroState.Radius + actor.Radius;
            float b = Vector2.Dot(delta, movement);
            if (b >= 0) continue;
            float c = delta.LengthSquared() - radius * radius;
            if (c < 0) { fraction = 0; continue; }
            float discriminant = b * b - lengthSquared * c;
            if (discriminant < 0) continue;
            float contact = (-b - MathF.Sqrt(discriminant)) / lengthSquared;
            if (contact is >= 0 and <= 1) fraction = Math.Min(fraction, Math.Max(0, contact - .001f));
        }
        return displacement * fraction;
    }

    private void RecoverHero()
    {
        var hero = Hero!;
        if (Settlement is not { } settlement) return;
        var entrance = FounderHallEntrance();
        if (entrance is { } hallEntrance)
        {
            hero.RallyX = hallEntrance.Feet.X; hero.RallyY = hallEntrance.Feet.Y; hero.RallyZ = hallEntrance.Feet.Z;
            hero.RallyOnHallSteps = true;
        }
        var rally = new Pos((int)hero.RallyX, (int)hero.RallyZ);
        var bounds = settlement.Bounds;
        int area = bounds.Width * bounds.Height;
        var fallback = bounds.Cells().OrderBy(p => entrance is { } hall &&
            Vector2.Dot(new(p.X + .5f - hero.RallyX, p.Y + .5f - hero.RallyZ), hall.Outward) < 0 ? 1 : 0)
            .ThenBy(p => Vector2.DistanceSquared(new(p.X + .5f, p.Y + .5f), new(hero.RallyX, hero.RallyZ))).ToArray();
        for (int attempt = 0; attempt < 256; attempt++)
        {
            if (hero.RecoveryProbe is null)
            {
                if (hero.RecoverySearchIndex > area)
                {
                    hero.RecoverySearchIndex = 0;
                    return;
                }
                int index = hero.RecoverySearchIndex++;
                hero.RecoveryProbeAtRally = index == 0;
                hero.RecoveryProbe = index == 0 ? rally : fallback[index - 1];
            }
            var cell = hero.RecoveryProbe.Value;
            bool steps = hero.RecoveryProbeAtRally && hero.RallyOnHallSteps && entrance is not null;
            bool clear = steps ? HeroHallSpawnClear(entrance!.Value) : HeroSpawnClear(cell);
            var horizontal = hero.RecoveryProbeAtRally ? new Vector2(hero.RallyX, hero.RallyZ) :
                new Vector2(cell.X + .5f, cell.Y + .5f);
            if (!clear || settlement.Enemies.Any(e => e.Health > 0 &&
                Vector2.DistanceSquared(new((float)e.X, (float)e.Y), horizontal) < 16))
            {
                hero.RecoveryProbe = null;
                hero.RecoveryProbeAtRally = false;
                continue;
            }
            hero.RecoveryProbeHeight = (steps ? hero.RallyY :
                TerrainSprite.GroundElevation(Map, horizontal.X, horizontal.Y)) + .05f;
            var point = hero.RecoveryCollisionFocus;
            if (HeroCollision is not { Ready: true } collision ||
                point.X - HeroState.Radius < collision.Bounds.Min.X ||
                point.X + HeroState.Radius > collision.Bounds.Max.X ||
                point.Z - HeroState.Radius < collision.Bounds.Min.Z ||
                point.Z + HeroState.Radius > collision.Bounds.Max.Z ||
                point.Y - .2f < collision.Bounds.Min.Y || point.Y + HeroState.Height > collision.Bounds.Max.Y)
                return;
            if (!collision.TryGround(point, .2f, out var ground, out var normal) ||
                normal.Y < HeroCollisionWorld.MinimumSupportNormalY ||
                steps && Math.Abs(ground.Y - hero.RallyY) > .02f ||
                !collision.Contains(ground, HeroState.Radius, HeroState.Height) ||
                settlement.Defenders.Any(d => d.Health > 0 &&
                    Math.Abs(TerrainSprite.ActorGroundElevation(Map, (float)d.X, (float)d.Y, d.Elevation) + d.Elevation - ground.Y) < HeroState.Height &&
                    Vector2.DistanceSquared(new((float)d.X, (float)d.Y), new(ground.X, ground.Z)) <
                        MathF.Pow(HeroState.Radius + WorldScale.HumanRadius, 2)))
            {
                hero.RecoveryProbe = null;
                hero.RecoveryProbeAtRally = false;
                continue;
            }
            hero.SetPosition(ground);
            hero.Health = HeroState.MaximumHealth;
            hero.Stamina = HeroState.MaximumStamina;
            hero.Mana = HeroRangedCombat.MaximumMana;
            hero.RangedCooldown = hero.CastSeconds = 0;
            hero.VelocityY = 0; hero.Grounded = true;
            ReleaseHeroLadder();
            hero.DescentWallId = null;
            hero.RecoveryProbe = null; hero.RecoveryProbeHeight = 0; hero.RecoverySearchIndex = 0;
            hero.RecoveryProbeAtRally = false;
            hero.IsWading = false; hero.WaterRescuePending = false; hero.WaterRescueBlocked = false;
            if (entrance is { } facing)
                hero.Yaw = MathF.Atan2(-facing.Outward.X, -facing.Outward.Y);
            hero.Route = []; hero.RouteIndex = 0;
            hero.RouteBridgeBlocked = false;
            return;
        }
    }

    public ActionResult CommandHero(Pos destination)
    {
        if (Hero is not { Incapacitated: false, DirectControl: false } hero || Settlement is not { } settlement)
            return ActionResult.Fail("Choose a living founder in command view.");
        if (!HeroRouteClear(destination))
            return ActionResult.Fail("Choose open ground or a supported bridge deck for the founder.");
        float terrain = TerrainSprite.GroundElevation(Map, hero.X, hero.Z);
        LadderLink? descent = null;
        if (hero.IsClimbing)
        {
            descent = settlement.HeroLadders(this).Where(l => l.WallId == hero.LadderWallId && l.Slot == hero.LadderSlot)
                .Select(l => (LadderLink?)l).FirstOrDefault();
            if (descent is { LowerWallId: not null } sideLink)
                descent = settlement.HeroLadders(this).Where(l => l.WallId == sideLink.WallId && l.Slot == 0)
                    .Select(l => (LadderLink?)l).FirstOrDefault();
        }
        else if (Math.Abs(hero.Y - terrain) > .3f && !Map.HasRoad((int)hero.X, (int)hero.Z) &&
            !Map.Footbridges.Any(bridge => bridge.Cells().Contains(new Pos((int)hero.X, (int)hero.Z))))
        {
            // Only a direct, body-clear supported approach is authorized here, not a roof pathfinder.
            descent = settlement.HeroLadders(this).Where(l => l.LowerWallId is null &&
                Math.Abs(l.TopLanding.Y - hero.Y) < .15f && HeroCollision is { } world &&
                HeroLadderSweep(world, hero.Position, l.TopLanding))
                .OrderBy(l => Vector3.DistanceSquared(l.TopLanding, hero.Position))
                .Select(l => (LadderLink?)l).FirstOrDefault();
            if (descent is null) return ActionResult.Fail("No clear ladder descent leads from this elevated position.");
        }
        if (hero.IsClimbing && descent is null)
            return ActionResult.Fail("No supported access ladder leads to the ground.");
        var start = descent is { } link ? new Pos((int)link.BottomLanding.X, (int)link.BottomLanding.Z) :
            new Pos((int)hero.X, (int)hero.Z);
        var previous = new Dictionary<Pos, Pos>();
        var seen = new HashSet<Pos> { start };
        var queue = new Queue<Pos>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var current) && seen.Count <= 65_536)
        {
            if (current == destination)
            {
                var route = new List<Pos>();
                while (current != start) { route.Add(current); current = previous[current]; }
                route.Reverse();
                hero.Route = route.ToArray(); hero.RouteIndex = 0; hero.BlockedSeconds = 0;
                hero.RouteBridgeBlocked = false;
                hero.DescentWallId = descent?.WallId; hero.DescentSlot = descent?.Slot ?? 0;
                NotifyStateChanged();
                return ActionResult.Ok("Founder moving; self-defense remains active.");
            }
            foreach (var next in SettlementState.Neighbors(current))
            {
                if (seen.Contains(next) || !HeroRouteClear(next) ||
                    !settlement.CanWalk(new(current.X + .5f, current.Y + .5f), new(next.X + .5f, next.Y + .5f)) ||
                    !HeroRouteEdgeClear(current, next)) continue;
                seen.Add(next); previous[next] = current; queue.Enqueue(next);
            }
        }
        return ActionResult.Fail("The founder cannot reach that destination on foot.");
    }

    private bool AdvanceHeroLadder(double seconds, HeroInput input, HeroButtons actions, Vector3 direction,
        HeroCollisionWorld collision)
    {
        var hero = Hero!;
        if (Settlement is not { } settlement) return false;
        if (!hero.IsClimbing) hero.LadderExitBlocked = false;
        if (!hero.DirectControl || input.Forward <= .1f) hero.LadderForwardDescent = false;
        bool mountIntent = hero.LadderGrabCooldown <= 0 && hero.RollSeconds <= 0 &&
            (hero.DirectControl && direction.LengthSquared() > .04f || hero.DescentWallId.HasValue);
        if (!hero.IsClimbing && !mountIntent) return false;
        bool justMounted = false;
        var links = settlement.HeroLadders(this);
        LadderLink? attached = hero.IsClimbing ? links.Where(l => l.WallId == hero.LadderWallId &&
            l.Slot == hero.LadderSlot).Select(l => (LadderLink?)l).FirstOrDefault() : null;
        if (hero.IsClimbing && (attached is null ||
            Vector3.Distance(hero.Position, Vector3.Lerp(attached.Value.At(hero.LadderProgress),
                attached.Value.TopLanding, hero.LadderLandingProgress)) > .2f))
        {
            ReleaseHeroLadder();
            hero.Grounded = false;
            hero.DescentWallId = null;
            return false;
        }
        if (!hero.IsClimbing && mountIntent)
        {
            foreach (var link in links.OrderBy(l => Vector3.DistanceSquared(hero.Position, l.At(
                (hero.Y - l.Bottom.Y) / (l.Top.Y - l.Bottom.Y)))))
            {
                if (!link.SupportsBody(HeroState.Radius, HeroState.Height)) continue;
                bool fromTop = Math.Abs(hero.Y - link.Top.Y) < .18f &&
                    Vector3.Distance(hero.Position, link.TopLanding) < .48f;
                float progress = Math.Clamp((hero.Y - link.Bottom.Y) / (link.Top.Y - link.Bottom.Y), 0, 1);
                var landingAxis = link.TopLanding - link.Top;
                float landingProgress = fromTop ? Math.Clamp(Vector3.Dot(hero.Position - link.Top, landingAxis) /
                    landingAxis.LengthSquared(), 0, 1) : 0;
                var mount = fromTop ? Vector3.Lerp(link.Top, link.TopLanding, landingProgress) : link.At(progress);
                var approach = link.At(fromTop ? 1 : progress);
                var toward = approach - hero.Position;
                toward.Y = 0;
                bool commanded = hero.DescentWallId == link.WallId && hero.DescentSlot == link.Slot;
                bool intentional = toward.LengthSquared() < .008f
                    ? Vector3.Dot(direction, link.Facing) > .4f
                    : Vector3.Dot(Vector3.Normalize(toward), direction) > .4f;
                if (!commanded && !intentional || hero.Y < link.Bottom.Y - .15f ||
                    hero.Y > link.Top.Y + .18f || !fromTop && toward.Length() > .42f)
                    continue;
                if (fromTop && (actions & HeroButtons.Jump) != 0) return false;
                bool clear = HeroLadderSweep(collision, hero.Position, mount) &&
                    settlement.LadderLaneClear(this, link, mount, HeroState.Radius, HeroState.Height, ignoreHero: true);
                if (fromTop)
                {
                    if (!clear)
                    {
                        hero.LadderExitBlocked = true;
                        hero.VelocityY = 0;
                        return true;
                    }
                    var alignment = mount - hero.Position;
                    float distance = alignment.Length();
                    if (distance > .005f)
                    {
                        var next = hero.Position + alignment * (Math.Min(distance, 2.5f * (float)seconds) / distance);
                        hero.SetPosition(next);
                        hero.VelocityY = 0;
                        return true;
                    }
                }
                else if (!clear) continue;
                hero.SetPosition(mount);
                hero.IsClimbing = true; hero.LadderWallId = link.WallId; hero.LadderSlot = link.Slot;
                hero.LadderProgress = fromTop ? 1 : progress;
                hero.LadderLandingProgress = landingProgress;
                hero.LadderLandingDirection = fromTop ? -1 : 0;
                hero.LadderForwardDescent = fromTop && hero.DirectControl && input.Forward > .1f &&
                    Vector3.Dot(direction, link.Outward) > .4f;
                hero.Grounded = false; hero.VelocityY = 0; hero.Blocking = false;
                attached = link;
                justMounted = true;
                break;
            }
        }
        if (!hero.IsClimbing || attached is not { } ladder) return false;
        hero.Blocking = false; hero.RollSeconds = 0;
        if (!justMounted && (actions & HeroButtons.Jump) != 0 && hero.AttackSeconds < 0 && hero.Stamina >= 12)
        {
            ReleaseHeroLadder();
            hero.DescentWallId = null;
            hero.VelocityY = 5.2f; hero.Stamina -= 12;
            var jump = collision.Move(hero.Position, ladder.Outward * .12f, HeroState.Radius, HeroState.Height);
            hero.SetPosition(jump.Feet);
            return true;
        }
        if (hero.Weapon == HeroWeapon.SwordShield &&
            (actions & HeroButtons.Attack) != 0 && hero.AttackSeconds < 0 && hero.Stamina >= 10)
        {
            hero.AttackSeconds = 0; hero.HitEnemyIds = []; hero.Stamina -= 10;
        }
        if (hero.AttackSeconds >= 0 || hero.CastSeconds > 0) return true;
        hero.Stamina = Math.Min(HeroState.MaximumStamina, hero.Stamina + 22 * seconds);
        if (justMounted) return true;
        if (hero.LadderLandingDirection != 0)
        {
            if (hero.LadderLandingDirection > 0 && hero.DirectControl && input.Forward < -.1f)
                hero.LadderLandingDirection = -1;
            float distance = Vector3.Distance(ladder.Top, ladder.TopLanding);
            float next = Math.Clamp(hero.LadderLandingProgress +
                hero.LadderLandingDirection * 2 * (float)seconds / distance, 0, 1);
            var landingTarget = Vector3.Lerp(ladder.Top, ladder.TopLanding, next);
            hero.LadderExitBlocked = !HeroLadderSweep(collision, hero.Position, landingTarget) ||
                !settlement.LadderLaneClear(this, ladder, landingTarget, HeroState.Radius, HeroState.Height, ignoreHero: true);
            if (hero.LadderExitBlocked) return true;
            hero.SetPosition(landingTarget); hero.LadderLandingProgress = next;
            if (next == 0) hero.LadderLandingDirection = 0;
            else if (next == 1)
            {
                if (!collision.TryGround(landingTarget + Vector3.UnitY * .08f, .16f, out var support, out var supportNormal) ||
                    supportNormal.Y < HeroCollisionWorld.MinimumSupportNormalY)
                    hero.LadderExitBlocked = true;
                else
                {
                    hero.SetPosition(support); ReleaseHeroLadder(); hero.Grounded = true;
                }
            }
            return true;
        }
        float climb = hero.DirectControl ? hero.LadderForwardDescent ? -input.Forward : input.Forward : hero.DescentWallId.HasValue
            ? hero.DescentWallId == ladder.WallId && hero.DescentSlot == ladder.Slot ? -1 : 1 : 0;
        if (Math.Abs(climb) < .1f) return true;
        float progressNext = Math.Clamp(hero.LadderProgress +
            climb * 1.5f * (float)seconds / (ladder.Top.Y - ladder.Bottom.Y), 0, 1);
        var target = ladder.At(progressNext);
        hero.LadderExitBlocked = false;
        if (!HeroLadderSweep(collision, hero.Position, target) ||
            !settlement.LadderLaneClear(this, ladder, target, HeroState.Radius, HeroState.Height, ignoreHero: true))
        {
            hero.LadderExitBlocked = true;
            return true;
        }
        hero.SetPosition(target); hero.LadderProgress = progressNext; hero.VelocityY = 0;
        if (progressNext == 1 && climb > 0 || progressNext == 0 && climb < 0)
        {
            var landing = progressNext == 1 ? ladder.TopLanding : ladder.BottomLanding;
            if (!collision.TryGround(landing + Vector3.UnitY * .08f, .16f, out var ground, out var normal) ||
                normal.Y < HeroCollisionWorld.MinimumSupportNormalY ||
                !HeroLadderSweep(collision, target, ground) ||
                !settlement.LadderLaneClear(this, ladder, ground, HeroState.Radius, HeroState.Height, ignoreHero: true))
                hero.LadderExitBlocked = true;
            else
            {
                if (progressNext == 1)
                    hero.LadderLandingDirection = 1;
                else
                {
                    hero.SetPosition(ground);
                    ReleaseHeroLadder();
                    hero.Grounded = true;
                    hero.DescentWallId = null;
                }
            }
        }
        return true;
    }

    private static bool HeroLadderSweep(HeroCollisionWorld collision, Vector3 start, Vector3 end) =>
        collision.Contains(end, HeroState.Radius, HeroState.Height) &&
        Vector3.DistanceSquared(collision.Move(start, end - start, HeroState.Radius, HeroState.Height).Feet, end) < .000025f;

    private void ReleaseHeroLadder()
    {
        var hero = Hero!;
        hero.IsClimbing = false; hero.LadderWallId = null; hero.LadderSlot = 0;
        hero.LadderProgress = 0; hero.LadderExitBlocked = false; hero.LadderGrabCooldown = .6;
        hero.LadderLandingProgress = 0; hero.LadderLandingDirection = 0;
        hero.LadderForwardDescent = false;
    }
}
