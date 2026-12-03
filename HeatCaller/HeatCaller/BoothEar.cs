using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace HeatCaller;

/// <summary>
/// The announcer's ear: nudges said quietly in an earpiece of its own
/// (co-announcer plan, phase 2 step 4). The card offers the nudge it shows;
/// the ear says it at the human's next breath, or straight away while they
/// are quiet.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): an announcer mid-sentence can't read a card,
/// but can hear a name and three words in one ear. The ear's sound never
/// goes through AudioBus, so it is never in Listen, the stream, a screen or
/// Play Again, and the device is checked against the speakers again before
/// every nudge, because Windows can move its default output mid-night.
/// </remarks>
internal sealed class BoothEar
{
    private readonly Func<string, Task<byte[]>> _render;
    private readonly Func<byte[], string, Task> _play;
    private readonly Func<IReadOnlyList<SoundDevice>> _outputs;
    private readonly Func<string?> _speakersId;
    private readonly Func<DateTime> _clock;
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private (string Key, string Words)? _waiting;
    private DateTime? _lastUtc;
    private bool _saying;

    /// <param name="render">Turns words into a WAV (Kokoro).</param>
    /// <param name="play">Plays a WAV on the output with that Windows id, and finishes when it has.</param>
    /// <param name="outputs">The outputs plugged in now.</param>
    /// <param name="speakersId">The speakers' output now.</param>
    /// <param name="clock">UTC now.</param>
    public BoothEar(
        Func<string, Task<byte[]>> render,
        Func<byte[], string, Task> play,
        Func<IReadOnlyList<SoundDevice>> outputs,
        Func<string?> speakersId,
        Func<DateTime> clock)
    {
        _render = render;
        _play = play;
        _outputs = outputs;
        _speakersId = speakersId;
        _clock = clock;
    }

    /// <summary>The ear on this PC: Kokoro in the given voice, played straight to the device.</summary>
    public static BoothEar ForThisPc(Func<string> kokoroVoice) => new(
        text => KokoroSpeech.RenderAsync(new VoiceProfile { KokoroVoiceName = kokoroVoice() }, text),
        PlayOnDeviceAsync,
        SoundDevices.Outputs,
        SoundDevices.SpeakersId,
        () => DateTime.UtcNow);

    /// <summary>The ear's output, by Windows id; empty for none.</summary>
    public string EarId { get; set; } = string.Empty;

    /// <summary>Why the ear can't be used now, in plain words; null when it can or none is picked.</summary>
    public string? Problem { get; private set; }

    /// <summary>The words of the nudge waiting for a breath, for tests.</summary>
    internal string? Waiting
    {
        get
        {
            lock (_gate)
            {
                return _waiting?.Words;
            }
        }
    }

    /// <summary>Raised with the words once a nudge has gone to the ear.</summary>
    public event Action<string>? Said;

    /// <summary>Raised when Problem changes.</summary>
    public event Action? ProblemChanged;

    /// <summary>A new night: every nudge may be said again.</summary>
    public void NewNight()
    {
        lock (_gate)
        {
            _said.Clear();
            _waiting = null;
        }
    }

    /// <summary>
    /// What the card shows now. A nudge not said yet waits for a breath; a
    /// nudge the card has dropped, or null, takes the waiting one away, so
    /// the ear never says something the card no longer stands behind.
    /// </summary>
    public void Offer(Nudge? nudge)
    {
        lock (_gate)
        {
            if (nudge is null || _said.Contains(nudge.Key))
            {
                _waiting = null;
                return;
            }

            if (_waiting?.Key != nudge.Key)
            {
                _waiting = (nudge.Key, EarRules.Words(nudge.Name, nudge.Short));
            }
        }
    }

    /// <summary>
    /// Says the waiting nudge if the rules let it go now. Returns true when it started.
    /// </summary>
    /// <param name="role">What the human may be handed in this part of the race.</param>
    /// <param name="humanTalking">The human has the turn.</param>
    /// <param name="atABreath">The human has just paused for breath.</param>
    public bool TryNow(HumanRole role, bool humanTalking, bool atABreath)
    {
        (string Key, string Words) next;
        var now = _clock();

        lock (_gate)
        {
            if (_waiting is not { } waiting || _saying || string.IsNullOrWhiteSpace(EarId))
            {
                return false;
            }

            if (!EarRules.MayNudge(role, humanTalking, atABreath, _lastUtc, now))
            {
                return false;
            }

            next = waiting;
        }

        // Checked at every nudge, not once when picked: the speakers can move.
        if (!CheckDevice())
        {
            return false;
        }

        lock (_gate)
        {
            if (_saying || _waiting?.Key != next.Key)
            {
                return false;
            }

            _saying = true;
            _waiting = null;
            _said.Add(next.Key);
            _lastUtc = now;
        }

        _ = SayAsync(next.Words);
        return true;
    }

    /// <summary>
    /// An answer the human asked for, said in the ear now: no breath to wait
    /// for and no 8 s gap, because they asked. The device is still checked
    /// first. Returns false when the ear can't take it (then it goes on the card).
    /// </summary>
    public bool Answer(string words)
    {
        if (string.IsNullOrWhiteSpace(words) || string.IsNullOrWhiteSpace(EarId) || !CheckDevice())
        {
            return false;
        }

        lock (_gate)
        {
            if (_saying)
            {
                return false;
            }

            _saying = true;
            _lastUtc = _clock();
        }

        _ = SayAsync(words.Trim());
        return true;
    }

    /// <summary>Works Problem out again for the picked ear. True when it can be used.</summary>
    public bool CheckDevice()
    {
        var problem = string.IsNullOrWhiteSpace(EarId)
            ? null
            : EarRules.WhyNotUsable(EarId, _outputs(), _speakersId());

        if (problem != Problem)
        {
            Problem = problem;
            ProblemChanged?.Invoke();
        }

        return problem is null && !string.IsNullOrWhiteSpace(EarId);
    }

    private async Task SayAsync(string words)
    {
        try
        {
            var wav = await _render(words).ConfigureAwait(false);
            await _play(wav, EarId).ConfigureAwait(false);
            Said?.Invoke(words);
        }
        catch (Exception ex)
        {
            // Shown on the card rather than lost: an ear that stays quiet with
            // no reason looks like a quiet night.
            Problem = $"The earpiece couldn't say the last nudge: {ex.Message}";
            ProblemChanged?.Invoke();
        }
        finally
        {
            lock (_gate)
            {
                _saying = false;
            }
        }
    }

    /// <summary>Plays a WAV on one device by id, outside AudioBus, and finishes when it has.</summary>
    private static async Task PlayOnDeviceAsync(byte[] wav, string deviceId)
    {
        var device = SoundDevices.Find(deviceId) ?? throw new InvalidOperationException("The earpiece isn't plugged in.");
        using var reader = new WaveFileReader(new MemoryStream(wav));
        using var output = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: 100);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, _) => done.TrySetResult();
        output.Init(reader);
        output.Play();
        await done.Task.ConfigureAwait(false);
    }
}
