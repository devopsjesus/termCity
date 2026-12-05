using System.Numerics;
using System.Diagnostics;
using TermCity.Core.Rendering;
using TermCity.Core.World;

namespace TermCity.Core.Simulation;

internal static class EnemyContactGeometry
{
    private static readonly Lazy<OrcMotionTransform[][]> Contacts = new(BakeContacts);
    private static readonly Lazy<float> HeroStandOff = new(() =>
    {
        float result = (float)SiegeEnemies.Orc.CollisionRadius(2) + HeroState.Radius + .02f;
        for (float distance = result; distance < OrcCombatAnimation.WallStandOff + HeroState.Radius; distance += .005f)
            if (Enumerable.Range(0, 3).All(i => Touches(Vector3.Zero, Quaternion.Identity,
                WorldScale.Feet(6) / 2.25f, new(0, .001f, distance), i, out _))) result = distance;
        return result;
    });
    private static readonly Lazy<Task<HeroContactPreparation>> Preparation = new(() => Task.Run(() =>
    {
        long started = Stopwatch.GetTimestamp();
        _ = Contacts.Value;
        double bake = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        long stanceStarted = Stopwatch.GetTimestamp();
        _ = HeroStandOff.Value;
        return new HeroContactPreparation(bake, Stopwatch.GetElapsedTime(stanceStarted).TotalMilliseconds,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }));
    internal static float OrcHeroStandOff => HeroStandOff.Value;
    internal static Task<HeroContactPreparation> PrepareAsync() => Preparation.Value;

    private static OrcMotionTransform[][] BakeContacts()
    {
        using var stream = typeof(EnemyContactGeometry).Assembly.GetManifestResourceStream("TermCity.OrcMotion")!;
        var library = OrcMotionLibrary.Load(stream);
        var clip = library.Clips[1];
        var head = Enumerable.Range(0, library.Parts.Count)
            .Where(i => library.Parts[i].Tag == "weapon-head").ToArray();
        var buffer = new OrcMotionTransform[library.Parts.Count];
        return OrcCombatAnimation.ImpactSeconds.Select(contact =>
        {
            var parts = new List<OrcMotionTransform>();
            // Integrate the authored striking approach, not a widened gameplay reach.
            for (double t = contact - .2; t <= contact + 1e-8; t += 1d / 120)
            {
                clip.Sample(t, buffer);
                foreach (int i in head) parts.Add(buffer[i]);
            }
            return parts.ToArray();
        }).ToArray();
    }

    internal static bool OrcHits(CityGame game, SiegeEnemy enemy, HeroState hero, int contact)
    {
        Vector3 feet = enemy.WorldFeet(game.Map);
        Vector2 forward = enemy.HeroTarget - new Vector2((float)enemy.X, (float)enemy.Y);
        if (forward.LengthSquared() < 1e-8f) return false;
        forward = Vector2.Normalize(forward);
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(forward.X, forward.Y));
        float size = WorldScale.Feet((float)enemy.HeightFeet) / 2.25f;
        if (!Touches(feet, facing, size, hero.Position, contact, out var hit)) return false;
        return game.HeroCollision is { } collision &&
            !collision.Obstructed(feet + Vector3.UnitY * WorldScale.Feet(4), hit) &&
            !collision.Obstructed(hit, hero.Position + Vector3.UnitY *
                Math.Clamp(hit.Y - hero.Y, HeroState.Radius, HeroState.Height - HeroState.Radius));
    }

    private static bool Touches(Vector3 feet, Quaternion facing, float size, Vector3 hero, int contact, out Vector3 hit)
    {
        Vector3 a = hero + Vector3.UnitY * HeroState.Radius;
        Vector3 b = hero + Vector3.UnitY * (HeroState.Height - HeroState.Radius);
        foreach (var part in Contacts.Value[contact])
        {
            var rotation = Quaternion.Normalize(facing * part.Rotation);
            var center = feet + Vector3.Transform(part.Position * size, facing);
            var inverse = Quaternion.Conjugate(rotation);
            var low = Vector3.Transform(a - center, inverse);
            var high = Vector3.Transform(b - center, inverse);
            var extent = Vector3.Abs(part.Scale) * (size * .5f);
            float left = 0, right = 1;
            static float Distance(Vector3 p, Vector3 half) =>
                Vector3.DistanceSquared(p, Vector3.Clamp(p, -half, half));
            for (int i = 0; i < 24; i++)
            {
                float x = (2 * left + right) / 3, y = (left + 2 * right) / 3;
                if (Distance(Vector3.Lerp(low, high, x), extent) <
                    Distance(Vector3.Lerp(low, high, y), extent)) right = y;
                else left = x;
            }
            var local = Vector3.Lerp(low, high, (left + right) * .5f);
            if (Distance(local, extent) > HeroState.Radius * HeroState.Radius) continue;
            hit = center + Vector3.Transform(Vector3.Clamp(local, -extent, extent), rotation);
            return true;
        }
        hit = default;
        return false;
    }
}
