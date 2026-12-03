using System.Collections;
using System.Reflection;
using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Turn-taking (co-announcer plan, phase 2 step 3): HeatCaller's lines wait
/// while the human at the mic talks, except the calls that never may; the
/// wait always ends; the mic isn't heard while HeatCaller is on speakers it
/// can hear; the bed ducks for either voice; and the room lines need the
/// human quiet.
/// </summary>
public sealed class HumanTurnsTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    /// <summary>The calls that wait for the human. Every other call never does.</summary>
    private static readonly AnnouncementEventType[] MayWait =
    {
        AnnouncementEventType.FastLap, AnnouncementEventType.PersonalBestLap, AnnouncementEventType.TrackRecord,
        AnnouncementEventType.LeaderChange, AnnouncementEventType.LapCompleted, AnnouncementEventType.LapTime,
        AnnouncementEventType.Streak, AnnouncementEventType.Reminder, AnnouncementEventType.PositionReport,
        AnnouncementEventType.CloseBattle, AnnouncementEventType.Lapped, AnnouncementEventType.GhostPassed,
        AnnouncementEventType.PassedByGhost, AnnouncementEventType.StreakLead, AnnouncementEventType.AchievementUnlocked,
        AnnouncementEventType.RecordPace, AnnouncementEventType.LastLap, AnnouncementEventType.FinalMinute,
        AnnouncementEventType.ProvisionalPole, AnnouncementEventType.QualifyingImprovement, AnnouncementEventType.GridCall,
        AnnouncementEventType.FastestSector, AnnouncementEventType.SplitPace, AnnouncementEventType.SplitRecordPace,
        AnnouncementEventType.SplitTime, AnnouncementEventType.SplitDelta, AnnouncementEventType.SplitBattle,
        AnnouncementEventType.SectorsRecap, AnnouncementEventType.TargetPace, AnnouncementEventType.ConsistencyCoach,
        AnnouncementEventType.GhostGap, AnnouncementEventType.MinutesLeft, AnnouncementEventType.PersonalBestsTogether,
        AnnouncementEventType.BestEverHere, AnnouncementEventType.FinalLapsGap, AnnouncementEventType.BeatLastTimeOut,
        AnnouncementEventType.BackOnForm, AnnouncementEventType.Milestone, AnnouncementEventType.RivalsSideBySide,
    };

    [Fact]
    public void Every_kind_of_call_is_decided_waits_or_never_waits()
    {
        // A new kind of call added later fails here until someone decides whether it may sit behind the human.
        foreach (var type in Enum.GetValues<AnnouncementEventType>())
        {
            Assert.True(HumanTurns.NeverWaits(type) ^ MayWait.Contains(type), $"{type} isn't decided");
        }
    }

    [Theory]
    [InlineData(AnnouncementEventType.RaceStarted)]
    [InlineData(AnnouncementEventType.CountdownStarted)]
    [InlineData(AnnouncementEventType.YellowFlag)]
    [InlineData(AnnouncementEventType.RedFlag)]
    [InlineData(AnnouncementEventType.RaceCompleted)]
    [InlineData(AnnouncementEventType.WinnerCalled)]
    [InlineData(AnnouncementEventType.DriverRelease)]
    [InlineData(AnnouncementEventType.FinalSeconds)]
    public void Safety_and_timing_calls_never_wait_and_end_the_wait_for_everything(AnnouncementEventType type)
    {
        Assert.True(HumanTurns.NeverWaits(type));
        Assert.False(HumanTurns.KeepWaiting(true, new[] { AnnouncementEventType.LapTime, type }, TimeSpan.Zero));
    }

    [Fact]
    public void A_line_waits_while_the_human_talks_and_never_longer_than_its_limit()
    {
        var queued = new[] { AnnouncementEventType.LapTime, AnnouncementEventType.Reminder };
        Assert.True(HumanTurns.KeepWaiting(true, queued, TimeSpan.FromSeconds(19)));
        Assert.False(HumanTurns.KeepWaiting(true, queued, HumanTurns.LongestWait));
        Assert.False(HumanTurns.KeepWaiting(false, queued, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(MicMode.Off, false, false, false)]
    [InlineData(MicMode.Headset, false, false, true)]
    [InlineData(MicMode.Headset, true, false, false)]
    [InlineData(MicMode.Headset, true, true, true)]
    [InlineData(MicMode.MixerAux, true, true, true)]
    [InlineData(MicMode.MainMix, false, false, true)]
    [InlineData(MicMode.MainMix, true, true, false)]
    public void The_mic_is_not_heard_while_HeatCaller_is_on_speakers_it_can_hear(MicMode mode, bool speaking, bool cantHear, bool heard)
    {
        Assert.Equal(heard, HumanTurns.MicHeard(mode, speaking, cantHear));
    }

    [Fact]
    public void The_bed_ducks_for_either_voice()
    {
        Assert.False(HumanTurns.DuckTheBed(false, false));
        Assert.True(HumanTurns.DuckTheBed(true, false));
        Assert.True(HumanTurns.DuckTheBed(false, true));
    }

    [Fact]
    public void HeatCaller_says_no_line_of_its_own_while_the_human_talks_or_just_after()
    {
        var now = new DateTime(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);
        var role = BoothRoles.For(BoothPhase.MidRace);
        bool May(bool talking, DateTime? quietSince) =>
            BoothRoomLines.MaySpeak(true, role, false, now.AddSeconds(-10), null, now, TimeSpan.FromMinutes(3), talking, quietSince);

        Assert.True(May(false, null));
        Assert.False(May(true, null));
        Assert.False(May(false, now.AddSeconds(-1)));
        Assert.True(May(false, now.AddSeconds(-10)));
    }

    // The voice queue's own wait, driven through its private parts as the
    // winner tests do: a line queued while the human talks stays queued.

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static object Item(AnnouncementEventType type)
    {
        var itemType = typeof(AnnouncementService).GetNestedType("QueuedVoiceItem", BindingFlags.NonPublic)!;
        return Activator.CreateInstance(itemType, type, null, (Func<Task>)(() => Task.CompletedTask), null, null, null, null, null)!;
    }

    private static void Queue(AnnouncementService announcer, AnnouncementEventType type)
    {
        var queue = (IList)typeof(AnnouncementService).GetField("_voiceQueue", Private)!.GetValue(announcer)!;
        lock (typeof(AnnouncementService).GetField("_voiceQueueLock", Private)!.GetValue(announcer)!)
        {
            queue.Add(Item(type));
        }
    }

    private static Task Wait(AnnouncementService announcer) =>
        (Task)typeof(AnnouncementService).GetMethod("WaitForHumanTurnAsync", Private)!.Invoke(announcer, null)!;

    private static AnnouncementService NewAnnouncer() =>
        new(ProfileStore.Load(), VoiceSettingsStore.Load(), SoundEffectsStore.Load());

    [Fact]
    public async Task The_queue_waits_while_the_human_talks_and_goes_when_they_stop()
    {
        var announcer = NewAnnouncer();
        var waiting = new List<bool>();
        announcer.WaitingOnHumanChanged += waiting.Add;

        Assert.True(Wait(announcer).IsCompleted);

        announcer.SetHumanTalking(true);
        Queue(announcer, AnnouncementEventType.LapTime);
        var wait = Wait(announcer);
        await Task.Delay(300);
        Assert.False(wait.IsCompleted);
        Assert.Equal(new[] { true }, waiting);

        announcer.SetHumanTalking(false);
        await wait.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { true, false }, waiting);
    }

    [Fact]
    public async Task A_flag_queued_while_the_human_talks_ends_the_wait()
    {
        var announcer = NewAnnouncer();
        announcer.SetHumanTalking(true);
        Queue(announcer, AnnouncementEventType.LapTime);
        var wait = Wait(announcer);
        await Task.Delay(200);
        Assert.False(wait.IsCompleted);

        Queue(announcer, AnnouncementEventType.YellowFlag);
        await wait.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(announcer.HumanTalking);
    }

    [Fact]
    public void The_human_talking_is_said_once_per_change()
    {
        var announcer = NewAnnouncer();
        var changes = new List<bool>();
        announcer.HumanTalkingChanged += changes.Add;

        announcer.SetHumanTalking(true);
        announcer.SetHumanTalking(true);
        announcer.SetHumanTalking(false);
        announcer.SetHumanTalking(false);

        Assert.Equal(new[] { true, false }, changes);
    }
}
