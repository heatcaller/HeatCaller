using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The on-air throw (co-announcer plan, phase 3b): "HeatCaller, ..." said
/// on the mic.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): "HeatCaller" is said in welcomes and sponsor
/// reads, so these pin that only a question or a hand-over straight after
/// it at the start of what was heard counts, that I'm Back is never taken
/// from a word, and that the throw does nothing until the club ticks it.
/// </remarks>
public class ThrowWordTests
{
    [Theory]
    [InlineData("HeatCaller, where's Mia", "where's Mia")]
    [InlineData("heat caller what's the gap to second?", "what's the gap to second?")]
    [InlineData("Hey HeatCaller, has Tom ever beaten Sam", "has Tom ever beaten Sam")]
    [InlineData("Heat-Caller who's third", "who's third")]
    public void A_question_after_the_name_is_asked(string heard, string question)
    {
        var (kind, asked) = ThrowWord.Read(heard);

        Assert.Equal(ThrowKind.Question, kind);
        Assert.Equal(question, asked);
    }

    [Theory]
    [InlineData("HeatCaller, you take it")]
    [InlineData("heat caller over to you.")]
    [InlineData("HeatCaller it's yours")]
    public void A_hand_over_after_the_name_hands_the_race_over(string heard) =>
        Assert.Equal(ThrowKind.YouTakeIt, ThrowWord.Read(heard).Kind);

    [Theory]
    [InlineData("HeatCaller timing tonight is brought to you by Apex Hobbies")]
    [InlineData("welcome to HeatCaller night, where's everybody")]
    [InlineData("brought to you by HeatCaller")]
    [InlineData("HeatCaller")]
    [InlineData("HeatCaller, what")]
    [InlineData("HeatCaller, I'm back")]
    [InlineData("where's Mia")]
    [InlineData("")]
    public void The_name_in_a_sponsor_read_or_mid_sentence_wakes_nothing(string heard) =>
        Assert.Equal(ThrowKind.None, ThrowWord.Read(heard).Kind);

    private static AskResult? ThrowBetweenRaces(bool ticked)
    {
        return StaThread.Run(() =>
        {
            var profiles = ProfileStore.Load();
            using var announcer = new AnnouncerControl(
                new RaceTiming(new RaceControlSession()),
                profiles,
                SessionHistoryStore.FromSessions(new List<SessionRecord>()),
                DayScheduleStore.Load(),
                new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
                commentary: null,
                settings: new AppSettings { CoAnnouncerThrowWord = ticked },
                undo: new UndoService())
            {
                NextRaces = () => new[] { new UpcomingRace("Heat 4", new[] { "Jake", "Mia" }, OnTrack: false) },
                SayToRoom = _ => true,
            };

            announcer.RefreshBooth();
            announcer.HumanSaid("HeatCaller, who's third");
            return announcer.LastThrow?.GetAwaiter().GetResult();
        }, TimeSpan.FromMinutes(2), () => "a throw between races");
    }

    [Fact]
    public void A_throw_with_the_tick_on_is_asked_like_a_typed_question()
    {
        var result = ThrowBetweenRaces(ticked: true);

        Assert.NotNull(result);
        Assert.Equal(AskFailures.NoRaceOn, result!.Line);
    }

    [Fact]
    public void A_throw_with_the_tick_off_is_just_words() =>
        Assert.Null(ThrowBetweenRaces(ticked: false));
}
