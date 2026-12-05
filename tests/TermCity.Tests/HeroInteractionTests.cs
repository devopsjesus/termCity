using System.Numerics;
using System.Text.Json.Nodes;
using TermCity.Core.Buildings;
using TermCity.Core.Persistence;
using TermCity.Core.Rendering;
using TermCity.Core.Simulation;
using TermCity.Core.World;

namespace TermCity.Tests;

public class HeroInteractionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AimedHallLeavesCloseAndReopenWithIndependentActualCollision(int rotation)
    {
        var game = HeroPrototypeTests.Founded();
        var area = game.Map.BuildingFootprints.Values.Single(area => game.Map.BuildingAt(area.X, area.Y)!.Name == "Motte and Bailey");
        int owner = game.Map.Index(area.X, area.Y);
        game.Map.BuildingRotations[owner] = rotation;
        var door = EntranceInteractionLayout.Building(game.Map, area, game.Map.BuildingAt(area.X, area.Y)!)[0];
        float yaw = Aim(game, door);
        var original = HallPacket(game, area);
        game.HeroCollision = original;
        Assert.Equal("[E] Close door", game.AimedHeroEntrance(yaw, 0)!.Prompt);
        Assert.True(game.InteractHeroEntrance(yaw, 0).Success);
        Assert.False(game.Map.DoorOpen(owner, 0, true));
        Assert.True(game.Map.DoorOpen(owner, 1, true));
        var closed = HallPacket(game, area);
        Assert.True(original.Contains(door.Threshold, HeroState.Radius, HeroState.Height));
        Assert.False(closed.Contains(door.Threshold, HeroState.Radius, HeroState.Height));
        game.HeroCollision = closed;
        Assert.Equal("[E] Open door", game.AimedHeroEntrance(yaw, 0)!.Prompt);
        Assert.True(game.InteractHeroEntrance(yaw, 0).Success);
        Assert.True(HallPacket(game, area).Contains(door.Threshold, HeroState.Radius, HeroState.Height));
        Assert.False(closed.Contains(door.Threshold, HeroState.Radius, HeroState.Height));
    }

    [Fact]
    public void DistantOccludedAndSolidFacadeTargetsAreNotInteractions()
    {
        var game = HeroPrototypeTests.Founded();
        var area = game.Map.BuildingFootprints.Values.Single(area => game.Map.BuildingAt(area.X, area.Y)!.Name == "Motte and Bailey");
        var door = EntranceInteractionLayout.Building(game.Map, area, game.Map.BuildingAt(area.X, area.Y)!)[0];
        float yaw = Aim(game, door, EntranceInteractionLayout.Reach + .1f);
        game.HeroCollision = HeroMovementTests.Floor();
        Assert.Null(game.AimedHeroEntrance(yaw, 0));
        yaw = Aim(game, door);
        var blocker = game.Hero!.Position + Vector3.UnitY * HeroState.Height * .5f +
            new Vector3(-door.Outward.X, 0, -door.Outward.Y) * .5f;
        game.HeroCollision = new(HeroMovementTests.Floor().Bounds,
            boxes: [new(blocker, new(.25f, 3, .25f), Quaternion.Identity)]);
        Assert.Null(game.AimedHeroEntrance(yaw, 0));
        Assert.False(game.InteractHeroEntrance(yaw, 0).Success);
        var cottage = game.Map.Content.Buildings.Get("Cottage");
        Assert.Empty(EntranceInteractionLayout.Building(game.Map, cottage.FootprintAt(5, 5), cottage));
    }

    [Fact]
    public void ClosingThroughTheFounderIsDeniedWithoutChangingState()
    {
        var game = HeroPrototypeTests.Founded();
        var gate = game.Settlement!.Walls.Single(wall => wall.IsGate);
        gate.GateOpen = true;
        var door = EntranceInteractionLayout.Gate(game.Map, gate);
        float yaw = Aim(game, door, .25f);
        game.HeroCollision = HeroMovementTests.Floor();
        var result = game.InteractHeroEntrance(yaw, 0);
        Assert.False(result.Success);
        Assert.Contains("someone", result.Message);
        Assert.True(gate.GateOpen);
    }

    [Fact]
    public void ManagedGateUsesPhysicalPassageButRetainsEnclosureAndCivilianEligibility()
    {
        var game = HeroPrototypeTests.Founded();
        var settlement = game.Settlement!;
        var gate = settlement.Walls.Single(wall => wall.IsGate);
        var door = EntranceInteractionLayout.Gate(game.Map, gate);
        float yaw = Aim(game, door);
        game.HeroCollision = HeroMovementTests.Floor();
        Assert.Null(gate.GateOpen);
        Assert.False(settlement.GroundBlocked(gate.Center));
        int eligible = settlement.EligibleArea(game);
        Assert.True(game.InteractHeroEntrance(yaw, 0).Success);
        Assert.True(gate.GateOpen);
        Assert.True(gate.BlocksEnclosure);
        Assert.Equal(eligible, settlement.EligibleArea(game));
        Assert.False(settlement.GroundBlocked(gate.Center, allowGates: false));
        var normal = new Vector2(-gate.Tangent.Y, gate.Tangent.X);
        Assert.True(settlement.CanWalk(gate.Center + normal, gate.Center - normal));
        Assert.True(game.InteractHeroEntrance(yaw, 0).Success);
        Assert.False(gate.GateOpen);
        Assert.True(settlement.GroundBlocked(gate.Center));
        Assert.False(settlement.CanWalk(gate.Center + normal, gate.Center - normal));
        Assert.Contains(WallDamageLayout.Fragments(gate), part => part.Kind == WallFragmentKind.Door && part.Center.Z == 0);
    }

    [Fact]
    public void ApproachingEnemyCrossesAnOpenedManagedGateWithoutAttackingItOrLosingEnclosure()
    {
        var game = HeroPrototypeTests.Founded();
        var settlement = game.Settlement!;
        var gate = settlement.Walls.Single(wall => wall.IsGate);
        var door = EntranceInteractionLayout.Gate(game.Map, gate);
        var outward = door.Outward;
        int eligible = settlement.EligibleArea(game);
        Assert.True(eligible > 0);
        var interior = settlement.Bounds.Cells().Where(settlement.ContainsInterior).ToArray();
        Assert.NotEmpty(interior);
        gate.GateOpen = false;
        settlement.InvalidateWallTopology(structureChanged: false);
        game.HighestPopulation = 100;
        game.HighestMilestone = 100;
        settlement.WaveNumber = 1;
        settlement.NextWaveSeconds = 120;
        settlement.DefenderList.Clear();
        foreach (var tower in settlement.Walls) tower.ArrowCooldown = 60;
        double health = SiegeEnemies.Goblin.MaxHealth(1, 1);
        var enemy = new SiegeEnemy
        {
            Id = settlement.NextEnemyId++, Kind = SiegeEnemyKind.Goblin, Tier = 1,
            X = gate.Center.X + outward.X * 1.3f, Y = gate.Center.Y + outward.Y * 1.3f,
            Health = health, MaxHealth = health, Route = [gate.Cell],
        };
        settlement.EnemyList.Add(enemy);
        game.Hero!.SetPosition(new(2, 0, 2));
        game.HeroCollision = HeroMovementTests.Floor();
        double closedHealth = gate.Health;
        settlement.Advance(game, 1);
        Assert.True(gate.Health < closedHealth);
        Assert.True(Vector2.Dot(new Vector2((float)enemy.X, (float)enemy.Y) - gate.Center, outward) > 0);
        Assert.Equal(0, settlement.EligibleArea(game));
        Assert.Equal(interior, settlement.Bounds.Cells().Where(settlement.ContainsInterior).ToArray());
        float yaw = Aim(game, door, 2);
        Assert.True(game.InteractHeroEntrance(yaw, 0).Success);
        game.Hero.SetPosition(new(2, 0, 2));
        double openedHealth = gate.Health;
        settlement.Advance(game, 12);
        Assert.True(Vector2.Dot(new Vector2((float)enemy.X, (float)enemy.Y) - gate.Center, outward) < -.5f);
        Assert.True(settlement.ContainsInterior(new((int)enemy.X, (int)enemy.Y)));
        Assert.Equal(openedHealth, gate.Health);
        Assert.True(gate.BlocksEnclosure);
        Assert.Equal(interior, settlement.Bounds.Cells().Where(settlement.ContainsInterior).ToArray());
        Assert.Equal(eligible, settlement.EligibleArea(game));
        foreach (var wall in settlement.Walls) wall.ArrowCooldown = 0;
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.True(loaded.Settlement!.Walls.Single(wall => wall.IsGate).GateOpen);
        Assert.True(loaded.Settlement.ContainsInterior(new((int)loaded.Settlement.Enemies.Single().X,
            (int)loaded.Settlement.Enemies.Single().Y)));
    }

    [Fact]
    public void PopulatedOuterGateClosesWithoutLosingResidentServicesOrStructuralInterior()
    {
        var game = HeroPrototypeTests.Founded();
        var settlement = game.Settlement!;
        var cottage = game.Map.Content.Buildings.Get("Cottage");
        for (int remaining = 100; remaining > 0;)
        {
            var home = settlement.ResidentReachableLand(game.Map).Select(cell => cottage.FootprintAt(cell.X, cell.Y))
                .First(area => area.Cells().All(cell => settlement.Bounds.Contains(cell) &&
                    !settlement.FortificationReserved(cell) && game.Map.BuildingAt(cell.X, cell.Y) is null) &&
                    game.Map.BuildingFootprints.Values.All(existing =>
                        area.Right + 2 < existing.X || area.X > existing.Right + 2 ||
                        area.Bottom + 2 < existing.Y || area.Y > existing.Bottom + 2));
            int people = Math.Min(remaining, cottage.Capacity), adults = Math.Min(4, people);
            TestCity.Stamp(game, "Cottage", new(home.X, home.Y), new((byte)adults, (byte)(people - adults), 0));
            remaining -= people;
        }
        game.Touch();
        Assert.Equal(100, game.Stats.Population);
        var gate = settlement.Walls.Single(wall => wall.IsGate);
        float yaw = Aim(game, EntranceInteractionLayout.Gate(game.Map, gate));
        game.HeroCollision = HeroMovementTests.Floor();
        Assert.True(game.InteractHeroEntrance(yaw, 0).Success);
        var interior = settlement.Bounds.Cells().Where(settlement.ContainsInterior).ToArray();
        var before = settlement.ResidentReachableLand(game.Map);
        var occupied = game.Map.BuildingFootprints.Values.Where(area => game.Map.HouseholdAt(area.X, area.Y).Total > 0).ToArray();
        Assert.All(occupied, area => Assert.Contains(BuildingEntranceLayout.Accesses(game.Map, area),
            access => before.Contains(game.Map.PosOf(access.Start))));
        Assert.All(occupied, area =>
        {
            Assert.True(double.IsFinite(game.Services.ResponseDays(ServiceKind.Water, game.Map.Index(area.X, area.Y))));
            Assert.True(double.IsFinite(game.Services.ResponseDays(ServiceKind.Power, game.Map.Index(area.X, area.Y))));
        });
        var result = game.InteractHeroEntrance(yaw, 0);
        Assert.True(result.Success, result.Message);
        Assert.False(gate.GateOpen);
        Assert.True(gate.BlocksEnclosure);
        Assert.Equal(interior, settlement.Bounds.Cells().Where(settlement.ContainsInterior).ToArray());
        Assert.Equal(0, settlement.EligibleArea(game));
        var after = settlement.ResidentReachableLand(game.Map);
        Assert.All(occupied, area => Assert.Contains(BuildingEntranceLayout.Accesses(game.Map, area),
            access => after.Contains(game.Map.PosOf(access.Start))));
        Assert.All(occupied, area =>
        {
            Assert.True(double.IsFinite(game.Services.ResponseDays(ServiceKind.Water, game.Map.Index(area.X, area.Y))));
            Assert.True(double.IsFinite(game.Services.ResponseDays(ServiceKind.Power, game.Map.Index(area.X, area.Y))));
        });
        Assert.Equal(100, game.Stats.Population);
    }

    [Fact]
    public void ClosingSoleInternalGateToAnOccupiedExtensionIsDeniedWithoutMutatingLiveState()
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 128, MapHeight = 128, HeroPrototype = true, StartingMoney = 2_000_000,
        }, rules: CityRules.Full);
        foreach (int road in game.Map.RoadCells.ToArray()) game.Map.SetRoad(road % game.Map.Width, road / game.Map.Width, false);
        Assert.True(game.FoundSettlement(new(15, 25, 64, 64)).Success);
        foreach (var (a, b) in new (Vector2, Vector2)[]
        {
            (new(78.5f, 25.5f), new(110.5f, 25.5f)),
            (new(110.5f, 25.5f), new(110.5f, 88.5f)),
            (new(110.5f, 88.5f), new(78.5f, 88.5f)),
        })
            Assert.True(game.BuildWallRun(a, b).Success);
        var home = TestCity.Stamp(game, "Cottage", new(85, 45), new(2, 2, 0));
        game.Touch();
        var gate = game.Settlement!.Walls.Single(wall => wall.IsGate);
        float yaw = Aim(game, EntranceInteractionLayout.Gate(game.Map, gate));
        game.HeroCollision = HeroMovementTests.Floor();
        Assert.True(game.InteractHeroEntrance(yaw, 0).Success);
        Assert.Contains(BuildingEntranceLayout.Accesses(game.Map, home),
            access => game.Settlement.ResidentReachableLand(game.Map).Contains(game.Map.PosOf(access.Start)));
        string original = SaveGameStore.Serialize(game);
        var result = game.InteractHeroEntrance(yaw, 0);
        Assert.False(result.Success);
        Assert.Contains("civilians", result.Message);
        Assert.True(gate.GateOpen);
        Assert.Equal(original, SaveGameStore.Serialize(game));
    }

    [Fact]
    public void ImportedHomePreservesClosedDefaultAccessAndRejectsTrappingItsHousehold()
    {
        var game = TestCity.Flat(config: new GameConfig
        {
            MapWidth = 128, MapHeight = 128, HeroPrototype = true, StandardHousingPilot = true,
        }, rules: CityRules.Full);
        foreach (int road in game.Map.RoadCells.ToArray()) game.Map.SetRoad(road % game.Map.Width, road / game.Map.Width, false);
        game.Touch();
        Assert.True(game.FoundSettlement(new(15, 25, 64, 64)).Success);
        var type = game.Map.Content.Buildings.Get("Stone Home");
        var area = game.Settlement!.ReachableLand(game).Select(cell => type.FootprintAt(cell.X, cell.Y))
            .First(area => area.Cells().All(cell => game.Settlement.Bounds.Contains(cell) &&
                !game.Settlement.FortificationReserved(cell) && game.Map.BuildingAt(cell.X, cell.Y) is null));
        TestCity.Stamp(game, "Stone Home", new(area.X, area.Y), new(2, 2, 0));
        int owner = game.Map.Index(area.X, area.Y);
        Assert.Same(type, game.Map.BuildingAt(area.X, area.Y));
        Assert.True(type.StandardHousePilot);
        var door = EntranceInteractionLayout.Building(game.Map, area, type)[0];
        Assert.False(door.Open);
        Assert.NotEmpty(BuildingEntranceLayout.Accesses(game.Map, area));
        float yaw = Aim(game, door);
        game.HeroCollision = HeroMovementTests.Floor();
        Assert.Equal(owner, game.AimedHeroEntrance(yaw, 0)?.Owner);
        var opened = game.InteractHeroEntrance(yaw, 0);
        Assert.True(opened.Success, opened.Message);
        Assert.True(game.Map.DoorOpen(owner, 0, false));
        var denied = game.InteractHeroEntrance(yaw, 0);
        Assert.False(denied.Success);
        Assert.Contains("civilian", denied.Message);
        game.Map.SetHousehold(area.X, area.Y, default);
        var closed = game.InteractHeroEntrance(yaw, 0);
        Assert.True(closed.Success, closed.Message);
        Assert.Empty(BuildingEntranceLayout.Accesses(game.Map, area));
        var saved = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.True(saved.Map.DoorExplicitlyClosed(owner, 0));
        Assert.Empty(BuildingEntranceLayout.Accesses(saved.Map, area));
    }

    [Fact]
    public void DoorAndGateOverridesRoundTripAndForkWithoutMigratingAbsentFields()
    {
        var game = HeroPrototypeTests.Founded();
        var hall = game.Map.BuildingFootprints.Values.Single(area => game.Map.BuildingAt(area.X, area.Y)!.Name == "Motte and Bailey");
        int owner = game.Map.Index(hall.X, hall.Y);
        game.Map.SetDoorOpen(owner, 0, false);
        game.Settlement!.Walls.Single(wall => wall.IsGate).GateOpen = true;
        var snapshot = game.CreateSimulationSnapshot();
        snapshot.Map.SetDoorOpen(owner, 0, true);
        snapshot.Settlement!.Walls.Single(wall => wall.IsGate).GateOpen = false;
        Assert.False(game.Map.DoorOpen(owner, 0, true));
        Assert.True(game.Settlement.Walls.Single(wall => wall.IsGate).GateOpen);
        var loaded = SaveGameStore.Deserialize(SaveGameStore.Serialize(game));
        Assert.False(loaded.Map.DoorOpen(owner, 0, true));
        Assert.True(loaded.Settlement!.Walls.Single(wall => wall.IsGate).GateOpen);
        var json = JsonNode.Parse(SaveGameStore.Serialize(game))!.AsObject();
        json.Remove("DoorStates");
        foreach (var wall in json["Settlement"]!["Walls"]!.AsArray()) wall!.AsObject().Remove("GateOpen");
        var old = SaveGameStore.Deserialize(json.ToJsonString());
        Assert.True(old.Map.DoorOpen(owner, 0, true));
        Assert.Null(old.Settlement!.Walls.Single(wall => wall.IsGate).GateOpen);
        Assert.False(old.Settlement.GroundBlocked(old.Settlement.Walls.Single(wall => wall.IsGate).Center));
        json["DoorStates"] = new JsonObject { [owner.ToString()] = 3 };
        Assert.Throws<InvalidDataException>(() => SaveGameStore.Deserialize(json.ToJsonString()));
    }

    internal static float Aim(CityGame game, EntranceInteraction door, float distance = 1.3f)
    {
        game.Paused = false;
        game.Hero!.DirectControl = true;
        game.Hero.SetPosition(door.Threshold + new Vector3(door.Outward.X, 0, door.Outward.Y) * distance);
        float yaw = MathF.Atan2(door.Outward.X, door.Outward.Y);
        game.Hero.Yaw = yaw;
        return yaw;
    }

    private static HeroCollisionWorld HallPacket(CityGame game, TermCity.Core.Util.CellRect area)
    {
        var map = game.Map;
        int owner = map.Index(area.X, area.Y), rotation = map.BuildingRotations.GetValueOrDefault(owner);
        var type = map.BuildingAt(area.X, area.Y)!;
        float scale = BuildingEntranceLayout.ModelScale(type, area, rotation);
        int w = Math.Max(1, (int)((rotation % 2 == 0 ? area.Width : area.Height) / scale));
        int d = Math.Max(1, (int)((rotation % 2 == 0 ? area.Height : area.Width) / scale));
        var body = BuildingEntranceLayout.Body(w, d, type.Level);
        var hall = HallArtwork.Layout(body.Width, body.Depth, scale);
        var center = BuildingEntranceLayout.Center(map, area, type);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -rotation * MathF.PI / 2);
        return new(HeroMovementTests.Floor().Bounds, boxes: HallArtwork.Parts(hall,
            map.DoorOpen(owner, 0, true), map.DoorOpen(owner, 1, true))
            .Select(part => new HeroCollisionBox(center + Vector3.Transform(part.Center * scale, turn),
                part.Size * scale, turn)));
    }
}
