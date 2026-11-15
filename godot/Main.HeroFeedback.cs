using System.Buffers.Binary;
using Godot;
using TermCity.Core.Simulation;

namespace TermCity.GodotApp;

public partial class Main
{
    private HeroState? _feedbackHero;
    private long _feedbackHit, _feedbackBlock, _feedbackDamage, _feedbackBreak, _feedbackShot;
    private double _heroCueSeconds;
    private string _heroCue = "";
    private AudioStreamPlayer? _heroCuePlayer;
    private AudioStreamWav[] _heroCueClips = [];
    internal int HeroCuePlayCount { get; private set; }

    private void ShowHeroNotice(string message)
    {
        _heroCue = message;
        _heroCueSeconds = .8;
    }

    private void CreateHeroFeedbackAudio()
    {
        _heroCueClips = new[] { (150, false), (850, true), (340, true), (95, false), (420, false), (650, false) }
            .Select(cue => new AudioStreamWav
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = 22050,
                Stereo = false, Data = HeroCuePcm(cue.Item1, cue.Item2),
            }).ToArray();
        _heroCuePlayer = new AudioStreamPlayer { Name = "HeroCombatFeedback" };
        AddChild(_heroCuePlayer);
    }

    private static byte[] HeroCuePcm(int pitch, bool metal)
    {
        const int rate = 22050;
        var samples = new byte[rate / 8 * 2];
        for (int i = 0; i < samples.Length / 2; i++)
        {
            double seconds = i / (double)rate;
            double envelope = Math.Exp(-seconds * (metal ? 38 : 55)) * Math.Min(1, seconds * 1200);
            double phase = seconds * pitch * Math.Tau;
            double signal = Math.Sin(phase) + (metal ? .35 * Math.Sin(phase * 2.71) : .2 * Math.Sin(phase * 1.53));
            short value = (short)(Math.Clamp(signal * envelope * .35, -1, 1) * short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(i * 2, 2), value);
        }
        return samples;
    }

    private void ObserveHeroFeedback(double delta)
    {
        var hero = Session.Game.Hero;
        if (!ReferenceEquals(_feedbackHero, hero))
        {
            _feedbackHero = hero;
            _feedbackHit = hero?.HitSequence ?? 0; _feedbackBlock = hero?.BlockSequence ?? 0;
            _feedbackDamage = hero?.DamageSequence ?? 0; _feedbackBreak = hero?.GuardBreakSequence ?? 0;
            _feedbackShot = hero?.ShotSequence ?? 0;
            _heroCueSeconds = 0;
            _heroCue = "";
            return;
        }
        if (!Session.ClockSuspended) _heroCueSeconds = Math.Max(0, _heroCueSeconds - delta);
        if (hero is null) return;
        int cue = hero.GuardBreakSequence > _feedbackBreak ? 2 : hero.DamageSequence > _feedbackDamage ? 3 :
            hero.BlockSequence > _feedbackBlock ? 1 : hero.HitSequence > _feedbackHit ? 0 :
            hero.ShotSequence > _feedbackShot ? hero.LastShotWeapon == HeroWeapon.Bow ? 4 : 5 : -1;
        _feedbackHit = hero.HitSequence; _feedbackBlock = hero.BlockSequence;
        _feedbackDamage = hero.DamageSequence; _feedbackBreak = hero.GuardBreakSequence;
        _feedbackShot = hero.ShotSequence;
        if (cue < 0) return;
        _heroCue = cue switch
        {
            0 => "HIT", 1 => "BLOCK", 2 => "GUARD BROKEN", 3 => "WOUNDED", 4 => "ARROW LOOSE", _ => "FIRE BOLT",
        };
        _heroCueSeconds = .65;
        if (!_focused || !SoundEnabled || SoundVolume <= 0 ||
            !(Session.HeroControlled || Session.HeroSelected) || _heroCuePlayer is null) return;
        _heroCuePlayer.Stream = _heroCueClips[cue];
        _heroCuePlayer.VolumeDb = VolumeDb(SoundVolume, -15);
        _heroCuePlayer.Play();
        HeroCuePlayCount++;
    }

    private void DisposeHeroFeedbackAudio()
    {
        _heroCuePlayer?.Stop();
        if (_heroCuePlayer is not null) _heroCuePlayer.Stream = null;
        foreach (var clip in _heroCueClips) clip.Dispose();
        _heroCueClips = [];
    }
}
