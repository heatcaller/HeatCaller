using HeatCaller;

namespace HeatCaller.Tests;

/// <summary>
/// Step 6 of the co-announcer (2 Dec 2026, Asher: "proceed from step to
/// step"): Quiet, You Take It / I'm Back, and Correction.
/// </summary>
public class BoothHandsTests
{
    private static string Name(string t) => t;

    [Fact]
    public void Quiet_stops_everything_and_keeps_HeatCaller_quiet_until_talk_again()
    {
        var hands = new BoothHands();

        Assert.Equal(HandsCut.Everything, hands.PressQuiet());
        Assert.False(hands.RoomLinesAllowed);
        Assert.False(hands.SayItAllowed);
        Assert.Equal("Talk Again", hands.QuietText);

        Assert.Equal(HandsCut.None, hands.PressQuiet());
        Assert.True(hands.RoomLinesAllowed);
        Assert.Equal("Quiet", hands.QuietText);
    }

    [Fact]
    public void You_take_it_hands_over_the_race_and_im_back_cuts_it_off_at_once()
    {
        var hands = new BoothHands();

        Assert.Equal(HandsCut.None, hands.PressYouTakeIt());
        Assert.True(hands.TakenOver);
        Assert.Equal("I'm Back", hands.TakeText);

        // The race call is talking: no extra lines of HeatCaller's own on top.
        Assert.False(hands.RoomLinesAllowed);

        Assert.Equal(HandsCut.Everything, hands.PressYouTakeIt());
        Assert.False(hands.TakenOver);
        Assert.Equal("You Take It", hands.TakeText);
    }

    [Fact]
    public void Quiet_takes_back_a_race_handed_over_and_handing_over_lifts_quiet()
    {
        var hands = new BoothHands();

        hands.PressYouTakeIt();
        hands.PressQuiet();
        Assert.False(hands.TakenOver);
        Assert.True(hands.Quiet);

        hands.PressYouTakeIt();
        Assert.False(hands.Quiet);
        Assert.True(hands.TakenOver);
        Assert.Equal(2, hands.HandedOverTonight);

        hands.NewNight();
        Assert.Equal(0, hands.HandedOverTonight);
    }

    [Fact]
    public void A_wrong_gap_is_corrected_with_the_figure_from_now()
    {
        var order = new[] { new BoothCar("Mia", 1, null), new BoothCar("Jake", 2, 900) };

        var correction = BoothCorrections.Correct("room.fight:Mia:Jake", "HeatCaller here. Mia and Jake, four tenths apart.", order, Name, null);

        Assert.Equal("Correction: Mia and Jake, nine tenths apart.", correction);
    }

    [Fact]
    public void A_gap_that_was_right_or_cars_no_longer_together_get_no_correction()
    {
        var together = new[] { new BoothCar("Mia", 1, null), new BoothCar("Jake", 2, 400) };
        var apart = new[] { new BoothCar("Mia", 1, null), new BoothCar("Tom", 2, 300), new BoothCar("Jake", 3, 200) };

        Assert.Null(BoothCorrections.Correct("room.fight:Mia:Jake", "Mia and Jake, four tenths apart.", together, Name, null));
        Assert.Null(BoothCorrections.Correct("room.fight:Mia:Jake", "Mia and Jake, four tenths apart.", apart, Name, null));
    }

    [Fact]
    public void A_fastest_lap_beaten_since_is_corrected_and_other_lines_are_left_to_the_human()
    {
        var correction = BoothCorrections.Correct("room.fastest:Mia:6102", "Fastest lap so far, Mia, a six point one oh.",
            Array.Empty<BoothCar>(), Name, ("Jake", 6050));

        Assert.Equal("Correction: fastest lap so far, Jake, a six point oh five.", correction);
        Assert.Null(BoothCorrections.Correct("room.after.pb:Tom", "A personal best for Tom.", Array.Empty<BoothCar>(), Name, null));
    }

    [Fact]
    public void More_than_one_correction_a_night_is_a_fault()
    {
        Assert.False(BoothCorrections.IsAFault(1));
        Assert.True(BoothCorrections.IsAFault(2));
    }

    [Fact]
    public void On_the_announcer_window_you_take_it_hands_the_race_calls_over_and_the_pad_keys_work()
    {
        var (handedOver, afterBack, quietBySay) = StaThread.Run(() =>
        {
            var profiles = ProfileStore.Load();
            var service = new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load());
            using var announcer = new AnnouncerControl(
                new RaceTiming(new RaceControlSession()),
                profiles,
                SessionHistoryStore.FromSessions(new List<SessionRecord>()),
                DayScheduleStore.Load(),
                service,
                commentary: null,
                settings: new AppSettings(),
                undo: new UndoService())
            {
                NextRaces = () => Array.Empty<UpcomingRace>(),
                SayToRoom = _ => true,
            };

            announcer.HandsKey(AnnouncerControl.TakeItKey);
            var over = service.RaceCallsHandedOver?.Invoke() == true;
            announcer.HandsKey(AnnouncerControl.TakeItKey);
            var back = service.RaceCallsHandedOver?.Invoke() == true;

            announcer.HandsKey(AnnouncerControl.QuietKey);
            announcer.RefreshBooth();
            var say = announcer.BoothCardShown?.SayIt;

            return (over, back, say);
        }, TimeSpan.FromMinutes(2), () => "the co-announcer's hand-over on the Announcer window");

        Assert.True(handedOver);
        Assert.False(afterBack);
        Assert.Null(quietBySay);
    }

    [Fact]
    public void The_pad_keys_do_nothing_while_the_card_is_off()
    {
        var used = StaThread.Run(() =>
        {
            var profiles = ProfileStore.Load();
            using var announcer = new AnnouncerControl(
                new RaceTiming(new RaceControlSession()),
                profiles,
                SessionHistoryStore.FromSessions(new List<SessionRecord>()),
                DayScheduleStore.Load(),
                new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
                commentary: null,
                settings: new AppSettings(),
                undo: new UndoService());

            return announcer.HandsKey(AnnouncerControl.QuietKey);
        }, TimeSpan.FromMinutes(2), () => "the pad keys with the card off");

        Assert.False(used);
    }
}
