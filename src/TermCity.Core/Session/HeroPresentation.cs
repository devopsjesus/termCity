using System.Numerics;
using TermCity.Core.Simulation;

namespace TermCity.Core.Session;

public sealed partial class GameSession
{
    public Vector3 HeroPresentationPosition => PredictHeroWalkingPosition(_heroPresentationUpdateStarted == 0 ? 0 :
        Math.Min(.05, System.Diagnostics.Stopwatch.GetElapsedTime(_heroPresentationUpdateStarted).TotalSeconds));

    internal Vector3 PredictHeroWalkingPosition(double extraSeconds)
    {
        // Replay only queued, collision-constrained walking for the view; never mutate simulation state.
        if (!double.IsFinite(extraSeconds) || extraSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(extraSeconds));
        var hero = Game.Hero ?? throw new InvalidOperationException("Hero presentation requires a founder.");
        if (!HeroControlled || ClockSuspended || Game.Paused || !hero.Grounded || hero.IsClimbing ||
            hero.Incapacitated || hero.GeometryBlocked || hero.IsWading || hero.WaterRescuePending ||
            hero.AttackSeconds >= 0 || hero.RollSeconds > 0 ||
            hero.Blocking || hero.BowDrawSeconds > 0 || hero.CastSeconds > 0 ||
            _heroCollision is not { Ready: true } collision)
            return hero.Position;
        bool Safe(HeroInput input) => (input.Buttons & ~HeroButtons.Sprint) == 0 &&
            (input.Weapon is null || input.Weapon == hero.Weapon);
        if (!Safe(_heroPresentationInput)) return hero.Position;
        foreach (var slice in _simulationSlices)
            if (slice.Hero is { } input && !Safe(input)) return hero.Position;
        if (Game.Settlement is { } settlement)
        {
            foreach (var enemy in settlement.Enemies)
                if (enemy.Health > 0 && (enemy.X - hero.X) * (enemy.X - hero.X) +
                    (enemy.Y - hero.Z) * (enemy.Y - hero.Z) < 9) return hero.Position;
            foreach (var defender in settlement.Defenders)
                if (defender.Health > 0 && (defender.X - hero.X) * (defender.X - hero.X) +
                    (defender.Y - hero.Z) * (defender.Y - hero.Z) < 9) return hero.Position;
        }
        var position = hero.Position;
        // Bound speculation and keep action/contact poses authoritative.
        double remaining = .2;
        Advance(hero.Input, hero.Accumulator);
        foreach (var slice in _simulationSlices)
        {
            if (remaining <= 0) break;
            if (slice.Hero is { } input) Advance(input, slice.Seconds);
        }
        Advance(_heroPresentationInput, extraSeconds);
        return position;

        void Advance(HeroInput input, double seconds)
        {
            double elapsed = Math.Min(remaining, seconds);
            remaining -= elapsed;
            if (elapsed <= 0) return;
            bool sprint = (input.Buttons & HeroButtons.Sprint) != 0 && hero.Stamina >= 5;
            var displacement = input.WalkingDirection * (float)elapsed *
                (sprint ? HeroState.SprintSpeed : HeroState.WalkSpeed);
            if (displacement.LengthSquared() < 1e-12f) return;
            displacement.Y = -.003f;
            var next = collision.Move(position, displacement, HeroState.Radius, HeroState.Height).Feet;
            if (Game.HeroWaterContactAt(next) != HeroWaterContact.Dry) return;
            position = next;
        }
    }
}
