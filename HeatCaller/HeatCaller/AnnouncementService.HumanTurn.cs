namespace HeatCaller;

/// <summary>
/// The voice queue waits while the human at the mic is talking (co-announcer
/// plan, phase 2 step 3). The rules are in <see cref="HumanTurns"/>.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): with a mic picked on the Announcer window,
/// HeatCaller hears the human start a sentence and holds its next line until
/// they stop. Waited for before the next line is taken, beside the finish
/// call's hold, so what is taken is whatever is at the front once the human
/// is done - and a line that waited too long is then dropped as stale by its
/// own freshness check, not said late. Flags, the countdown, the start and
/// the finish never wait, and a newly queued one ends the wait. This is its
/// own reason: it never touches the director's Hold.
/// </remarks>
public sealed partial class AnnouncementService
{
    private volatile bool _humanTalking;
    private TaskCompletionSource _humanQuiet = NewQuiet();

    private static TaskCompletionSource NewQuiet()
    {
        var quiet = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        quiet.TrySetResult();
        return quiet;
    }

    /// <summary>The human at the mic started or stopped talking. From the mic's thread.</summary>
    public void SetHumanTalking(bool talking)
    {
        if (_humanTalking == talking)
        {
            return;
        }

        _humanTalking = talking;
        if (talking)
        {
            Interlocked.Exchange(ref _humanQuiet, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        }
        else
        {
            Volatile.Read(ref _humanQuiet).TrySetResult();
        }

        HumanTalkingChanged?.Invoke(talking);
    }

    /// <summary>Whether the human is talking now, as the mic last said.</summary>
    public bool HumanTalking => _humanTalking;

    /// <summary>Raised when the human starts or stops talking: the Announcer window's mark, the duck.</summary>
    public event Action<bool>? HumanTalkingChanged;

    /// <summary>Raised when HeatCaller has a line waiting on the human (true) and when it stops waiting.</summary>
    public event Action<bool>? WaitingOnHumanChanged;

    /// <summary>How often the wait looks again for a call that never waits.</summary>
    private static readonly TimeSpan HumanWaitLook = TimeSpan.FromMilliseconds(100);

    /// <summary>Waits, from the voice queue, while the human talks. Always ends: see HumanTurns.LongestWait.</summary>
    private async Task WaitForHumanTurnAsync()
    {
        if (!_humanTalking)
        {
            return;
        }

        var started = TimingClock.NowMs;
        bool said = false;
        try
        {
            while (true)
            {
                List<AnnouncementEventType> waiting;
                lock (_voiceQueueLock)
                {
                    waiting = _voiceQueue.Select(i => i.Type).ToList();
                }

                if (!HumanTurns.KeepWaiting(_humanTalking, waiting, TimeSpan.FromMilliseconds(TimingClock.NowMs - started)))
                {
                    return;
                }

                if (!said)
                {
                    said = true;
                    StatusMessage?.Invoke("[voice] Waiting for the announcer to finish talking.");
                    WaitingOnHumanChanged?.Invoke(true);
                }

                await Task.WhenAny(Volatile.Read(ref _humanQuiet).Task, Task.Delay(HumanWaitLook));
            }
        }
        finally
        {
            if (said)
            {
                WaitingOnHumanChanged?.Invoke(false);
            }
        }
    }
}
