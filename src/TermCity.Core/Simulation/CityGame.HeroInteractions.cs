using System.Numerics;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

public sealed partial class CityGame
{
    public EntranceInteraction? AimedHeroEntrance(float yaw, float pitch)
    {
        if (!float.IsFinite(yaw) || !float.IsFinite(pitch))
            throw new ArgumentOutOfRangeException(nameof(yaw));
        if (Hero is not { Incapacitated: false } hero || HeroCollision is not { Ready: true } collision) return null;
        var eye = hero.Position + Vector3.UnitY * HeroState.Height * .9f;
        var look = EntranceInteractionLayout.Look(yaw, pitch);
        EntranceInteraction? nearest = null;
        float best = EntranceInteractionLayout.Reach;
        foreach (var area in Map.BuildingFootprints.Values)
        {
            if (hero.X < area.X - best || hero.X > area.Right + 1 + best ||
                hero.Z < area.Y - best || hero.Z > area.Bottom + 1 + best ||
                ConstructionAt(new(area.X, area.Y)) is not null) continue;
            foreach (var door in EntranceInteractionLayout.Building(Map, area, Map.BuildingAt(area.X, area.Y)!))
                Consider(door);
        }
        if (Settlement is { } settlement)
            foreach (var wall in settlement.Walls)
                if (wall.IsGate && wall.Health > wall.MaxHealth * .5 &&
                    Vector2.DistanceSquared(wall.Center, new(hero.X, hero.Z)) <
                    MathF.Pow(EntranceInteractionLayout.Reach + WallDamageLayout.Width(wall), 2))
                    Consider(EntranceInteractionLayout.Gate(Map, wall));
        return nearest;

        void Consider(EntranceInteraction door)
        {
            if (!EntranceInteractionLayout.Aim(door, eye, look, out float distance) || distance >= best) return;
            // Stop at the near face of the authored leaf, not behind the closed door itself.
            float leafDepth = door.Open ? 0 : door.WallId is { } gateId ?
                WallDamageLayout.Fragments(Settlement!.Walls.Single(wall => wall.Id == gateId))
                    .Where(part => part.Kind is WallFragmentKind.Door or WallFragmentKind.DoorBrace or WallFragmentKind.DoorStud)
                    .Max(part => Math.Abs(part.Center.Z) + part.Size.Z / 2) :
                Map.BuildingAt(door.Owner % Map.Width, door.Owner / Map.Width)!.StandardHousePilot ? .06f :
                .0175f * BuildingEntranceLayout.ModelScale(
                    Map.BuildingAt(door.Owner % Map.Width, door.Owner / Map.Width)!,
                    Map.BuildingFootprints[door.Owner], Map.BuildingRotations.GetValueOrDefault(door.Owner));
            float normal = Math.Abs(Vector3.Dot(look, new Vector3(door.Outward.X, 0, door.Outward.Y)));
            if (collision.Obstructed(eye, eye + look * Math.Max(.01f, distance - (leafDepth + .01f) / normal))) return;
            nearest = door;
            best = distance;
        }
    }

    public ActionResult InteractHeroEntrance(float yaw, float pitch)
    {
        if (Paused || Hero is not { DirectControl: true, Incapacitated: false } hero)
            return ActionResult.Fail("Door interaction requires active founder control.");
        if (hero.IsClimbing || hero.WaterRescuePending || hero.AttackSeconds >= 0 || hero.RollSeconds > 0)
            return ActionResult.Fail("Finish the current action before operating a door.");
        var door = AimedHeroEntrance(yaw, pitch);
        if (door is null) return ActionResult.Fail("Aim at a reachable door or gate.");
        if (door.Open && DoorBodyBlocked(door))
            return ActionResult.Fail("Cannot close: someone occupies the doorway or gate swing area.");
        if (door.WallId is { } id)
        {
            var gate = Settlement!.Walls.Single(wall => wall.Id == id);
            if (!door.Open && GateSwingOccupied(gate))
                return ActionResult.Fail("Cannot open: someone occupies the gate swing area.");
            if (door.Open && GateClosureTrapsResidents(gate))
                return ActionResult.Fail("Cannot close gate: civilians would lose their settlement access.");
            gate.GateOpen = !door.Open;
            Settlement.InvalidateAttackGeometry();
            Settlement.InvalidateWallTopology(structureChanged: false);
            Settlement.Revision++;
        }
        else
        {
            if (DoorSwingOccupied(door))
                return ActionResult.Fail("Cannot operate door: someone occupies its swing area.");
            if (door.Open && Map.HouseholdAt(door.Owner % Map.Width, door.Owner / Map.Width).Total > 0)
                return ActionResult.Fail("Cannot close door: this occupied home needs civilian access.");
            Map.SetDoorOpen(door.Owner, door.Door, !door.Open);
        }
        Notify(roadsChanged: false, servicesChanged: true);
        return ActionResult.Ok($"{(door.WallId.HasValue ? "Gate" : "Door")} {(door.Open ? "closed" : "opened")}.");
    }

    private IEnumerable<(Vector3 Feet, float Radius, float Height)> DoorBodies()
    {
        if (Hero is { } hero) yield return (hero.Position, HeroState.Radius, HeroState.Height);
        if (Settlement is not { } settlement) yield break;
        foreach (var enemy in settlement.Enemies.Where(enemy => enemy.Health > 0))
            yield return (enemy.WorldFeet(Map), (float)enemy.CollisionRadius, WorldScale.Feet((float)enemy.HeightFeet));
        foreach (var unit in settlement.Defenders.Where(unit => unit.Health > 0))
            yield return (new((float)unit.X, TerrainSprite.Elevation(Map, (int)unit.X, (int)unit.Y) + unit.Elevation, (float)unit.Y),
                WorldScale.HumanRadius, WorldScale.HumanHeight);
    }

    private bool DoorBodyBlocked(EntranceInteraction door) =>
        DoorSwingOccupied(door) ||
        door.WallId is { } id && GateSwingOccupied(Settlement!.Walls.Single(wall => wall.Id == id));

    private bool DoorSwingOccupied(EntranceInteraction door)
    {
        bool imported = door.WallId is null &&
            Map.BuildingAt(door.Owner % Map.Width, door.Owner / Map.Width)!.StandardHousePilot;
        return DoorBodies().Any(body =>
        {
            if (EntranceInteractionLayout.BodyInOpening(door, body.Feet, body.Radius, body.Height)) return true;
            if (!imported) return false;
            var delta = body.Feet - door.Threshold;
            float along = delta.X * door.Outward.Y - delta.Z * door.Outward.X + door.Width / 2;
            float inward = -delta.X * door.Outward.X - delta.Z * door.Outward.Y;
            return delta.Y < door.Height && delta.Y + body.Height > 0 &&
                along >= -body.Radius - .05f && inward >= -body.Radius - .05f &&
                along * along + inward * inward < MathF.Pow(door.Width * 1.15f + body.Radius, 2);
        });
    }

    private bool GateSwingOccupied(WallComponent gate)
    {
        float width = WallDamageLayout.Width(gate) - .75f;
        var normal = new Vector2(-gate.Tangent.Y, gate.Tangent.X);
        float exterior = WallDamageLayout.ExteriorSide(gate);
        return DoorBodies().Any(body =>
        {
            var delta = new Vector2(body.Feet.X, body.Feet.Z) - gate.Center;
            float along = Vector2.Dot(delta, gate.Tangent) + width / 2;
            float inward = -exterior * Vector2.Dot(delta, normal);
            float ground = WallDamageLayout.GroundHeight(gate, Map);
            return body.Feet.Y < ground + WorldScale.HumanHeight * 2 &&
                body.Feet.Y + body.Height > ground &&
                along >= -body.Radius - .25f && inward >= -body.Radius - .25f &&
                along * along + inward * inward < MathF.Pow(width + body.Radius + .25f, 2);
        });
    }

    private bool GateClosureTrapsResidents(WallComponent gate)
    {
        var occupied = Map.BuildingFootprints.Values.Where(area => Map.HouseholdAt(area.X, area.Y).Total > 0).ToArray();
        if (occupied.Length == 0) return false;
        var before = Settlement!.ResidentReachableLand(Map);
        var snapshot = CreateSimulationSnapshot();
        snapshot.Settlement!.Walls.Single(wall => wall.Id == gate.Id).GateOpen = false;
        snapshot.Settlement.InvalidateWallTopology(structureChanged: false);
        var after = snapshot.Settlement.ResidentReachableLand(snapshot.Map);
        return occupied.Any(area =>
            BuildingEntranceLayout.Accesses(Map, area).Any(access => before.Contains(Map.PosOf(access.Start))) &&
            !BuildingEntranceLayout.Accesses(snapshot.Map, area).Any(access => after.Contains(snapshot.Map.PosOf(access.Start))));
    }
}
