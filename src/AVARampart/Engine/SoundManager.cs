using System.Diagnostics;
using AVARampart.Audio;

namespace AVARampart.Engine;

/// <summary>
/// Plays the game's sounds through OpenAL Soft, which mixes as many at once as the game needs. A broadside can land a
/// dozen balls at once, so each effect is held back if it played a moment ago. In a virtual machine a larger mixing
/// buffer keeps the sound from breaking up.
/// </summary>
public sealed class SoundManager : IDisposable
{
    private readonly IAudioEngine _engine;
    private readonly string _folder;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<Sfx, double> _last = [];

    public SoundManager(bool silent = false)
    {
        _folder = Path.Combine(AppContext.BaseDirectory, "Sounds");
        _engine = silent
            ? new NullAudioEngine("silent")
            : OpenAlAudioEngine.CreateOrSilent(AudioBuffer.PeriodFrames(AudioBuffer.Automatic, VirtualMachine.Detect()));
        _engine.SetVolumes(0.9f, 0.8f, 0.7f);
    }

    public bool IsAvailable => _engine.IsAvailable;

    public bool IsMuted
    {
        get => _muted;
        set
        {
            _muted = value;
            if (value) _engine.StopMusic();
        }
    }
    private bool _muted;

    /// <summary>The tunes; everything else is an effect.</summary>
    public static bool IsTune(Sfx s) => s is Sfx.BattleStart or Sfx.RepairStart or Sfx.FlagLost or Sfx.GameOver;

    /// <summary>The shortest gap, in seconds, between two plays of the same effect.</summary>
    private static double Gap(Sfx s) => s switch
    {
        Sfx.EnemyFire or Sfx.Splash or Sfx.Thud or Sfx.WallHit => 0.08,
        Sfx.Fire => 0.05,
        _ => 0.02,
    };

    public void Play(Sfx sfx)
    {
        if (_muted) return;
        if (IsTune(sfx))
        {
            _engine.PlayMusic(Path.Combine(_folder, $"{sfx}.wav"), loop: false);
            return;
        }
        double now = _clock.Elapsed.TotalSeconds;
        if (_last.TryGetValue(sfx, out double then) && now - then < Gap(sfx)) return;
        _last[sfx] = now;
        float gain = sfx switch
        {
            Sfx.EnemyFire or Sfx.Splash or Sfx.Thud => 0.55f,
            Sfx.Tick or Sfx.Rotate => 0.5f,
            _ => 1f,
        };
        _engine.PlayEffect(Path.Combine(_folder, $"{sfx}.wav"), gain);
    }

    public void Dispose() => _engine.Dispose();
}
