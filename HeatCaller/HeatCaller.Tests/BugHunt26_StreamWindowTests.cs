namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026): the main window's side of the Stream page
/// (MainForm.Stream.cs, MainForm.StreamPage.cs) and the rules it asks.
/// "YouTube ended tonight's broadcast" forgotten once it is no longer how
/// things stand (#17); the count of pieces with no link leaving the test
/// out (#7); a hidden live piece told to the lights (#31); the Sound light
/// saying the stream may have no sound, and its fix on the Sound row (#3);
/// the Stream ended line pointing at Copy chapters only while it is there
/// (#26); picking a look not writing "the laptop's new address" (#29); and
/// the last pictures taken off when Race video is turned off (#27).
/// The window can't be built in a test, so its wiring is read from the source.
/// </summary>
public sealed class BugHunt26_StreamWindowTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Ended = new(2026, 11, 30, 19, 58, 59, DateTimeKind.Utc);
    private static readonly (string Video, DateTime EndedUtc) WasEnded = ("A_JSVfrQYyM", Ended);

    private static StreamChain.Input Ready(DateTime now) => new()
    {
        NowUtc = now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Connected,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsRunningHere = true,
        ObsInstalledHere = true,
        ObsVersion = "32.0.2",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        WebServerRunning = true,
        StreamMixOn = true,
        SignedInToYouTube = true,
        PublishingOn = true,
    };

    private static StreamChain.Status Link(StreamChain.Input i, StreamChain.LinkId id) =>
        StreamChain.For(i).Single(s => s.Link == id);

    // ---------------------------------------------------------------- #17: YouTube ended the broadcast, remembered only while true

    [Fact]
    public void Hunt26_17_It_is_remembered_while_obs_still_sends_into_the_piece_that_opened_when_the_video_ended()
    {
        // Straight after: the new, empty piece started at the ended time.
        Assert.Equal(WasEnded, StreamChain.EndedToRemember(WasEnded, obsSaysNotStreaming: false, openVideo: string.Empty, openSinceUtc: Ended, lastPieceEndedUtc: null, newRaceNight: false));

        // Hours on, and past 6am: still what viewers and phones see, so never forgotten by time alone.
        Assert.Equal(WasEnded, StreamChain.EndedToRemember(WasEnded, false, string.Empty, Ended, null, newRaceNight: true));

        // The ended video itself on the open piece (its link pasted in again) is still the ended video.
        Assert.Equal(WasEnded, StreamChain.EndedToRemember(WasEnded, false, "A_JSVfrQYyM", Ended.AddMinutes(40), null, false));

        // No piece could be opened (the night's ten are used): nothing has happened since the piece was ended then.
        Assert.Equal(WasEnded, StreamChain.EndedToRemember(WasEnded, false, null, null, lastPieceEndedUtc: Ended, false));

        // The light is red for it, as StreamYouTubeEndedTests pins.
        Assert.NotNull(StreamWiring.EndedWhileStreaming(StreamChain.EndedToRemember(WasEnded, false, string.Empty, Ended, null, false), true, string.Empty));
    }

    [Fact]
    public void Hunt26_17_It_is_forgotten_once_obs_stops_or_the_pieces_move_on()
    {
        // OBS says it has stopped streaming.
        Assert.Null(StreamChain.EndedToRemember(WasEnded, obsSaysNotStreaming: true, string.Empty, Ended, null, false));

        // Go live made a new broadcast: the open piece has another video.
        Assert.Null(StreamChain.EndedToRemember(WasEnded, false, "newVideo123", Ended, null, false));

        // A later stream's piece, with no video yet: the seconds between OBS starting and YouTube going live.
        Assert.Null(StreamChain.EndedToRemember(WasEnded, false, string.Empty, Ended.AddMinutes(25), null, false));

        // A Stop here ended the empty piece later, and OBS was left streaming with no piece open.
        Assert.Null(StreamChain.EndedToRemember(WasEnded, false, null, null, lastPieceEndedUtc: Ended.AddMinutes(10), false));

        // No pieces at all (a new night let them go), or a new race night with nothing open.
        Assert.Null(StreamChain.EndedToRemember(WasEnded, false, null, null, null, false));
        Assert.Null(StreamChain.EndedToRemember(WasEnded, false, null, null, Ended, newRaceNight: true));

        // Nothing ended is nothing to remember.
        Assert.Null(StreamChain.EndedToRemember(null, false, string.Empty, Ended, null, false));
    }

    [Fact]
    public void Hunt26_17_A_later_stream_is_not_red_with_the_old_end_time()
    {
        // What the reader saw: any later moment with OBS streaming and no video on the open piece matched.
        Assert.NotNull(StreamWiring.EndedWhileStreaming(WasEnded, true, string.Empty));

        var later = StreamChain.EndedToRemember(WasEnded, false, string.Empty, Ended.AddHours(1), null, false);
        Assert.Null(StreamWiring.EndedWhileStreaming(later, true, string.Empty));
    }

    [Fact]
    public void Hunt26_17_The_window_forgets_it_on_the_tick_and_on_a_stop_and_the_lights_read_only_what_is_remembered()
    {
        var stream = Source("MainForm.Stream.cs");
        var input = Between(stream, "private StreamChain.Input StreamInput()", "internal static (string Words, StreamChain.Light Light) StreamBarWords(");
        Assert.Contains("StreamWiring.EndedWhileStreaming(YouTubeEndedRemembered(),", input);
        Assert.DoesNotContain("EndedWhileStreaming(_ytEnded", input);

        // Reading the lights changes nothing: only the tick and Stop write it.
        Assert.DoesNotContain("_ytEnded =", input);

        var remembered = stream[stream.IndexOf("private (string Video, DateTime EndedUtc)? YouTubeEndedRemembered()", StringComparison.Ordinal)..];
        Assert.Contains("StreamChain.EndedToRemember(", remembered);

        // A lost link says nothing about whether OBS streams: only OBS's own word on this connection.
        Assert.Contains("obs.Connected && obs.StreamKnown && !obs.Streaming", remembered);
        Assert.Contains("StreamTonight.NightOf(ended.EndedUtc) < StreamTonight.NightOf(DateTime.UtcNow)", remembered);
        Assert.DoesNotContain("_ytEnded =", remembered);

        var page = Source("MainForm.StreamPage.cs");
        Assert.Contains("_ytEnded = YouTubeEndedRemembered();", Between(page, "private void StreamPageTick(", "private static void ClearPicture("));

        var stop = Between(page, "case StreamPageLayout.MainAction.Stop:", "private static StreamPageLayout.Row RowOf(");
        var wentAhead = stop.IndexOf("if (await Flow.StopStreamAsync(ct))", StringComparison.Ordinal);
        Assert.True(wentAhead >= 0 && stop.IndexOf("_ytEnded = null;", StringComparison.Ordinal) > wentAhead, "A Stop that went ahead forgets that YouTube ended the broadcast.");
    }

    // ---------------------------------------------------------------- #7 and #31: what the lights are told about tonight's pieces

    [Fact]
    public void Hunt26_7_31_The_lights_are_told_of_a_hidden_live_piece_and_count_pieces_by_the_nights_own_rule()
    {
        var input = Between(Source("MainForm.Stream.cs"), "private StreamChain.Input StreamInput()", "internal static (string Words, StreamChain.Light Light) StreamBarWords(");

        Assert.Contains("PiecesWithoutLink = pieces.Count(StreamTonight.StillNeedsLink),", input);
        Assert.DoesNotContain("string.IsNullOrEmpty(p.VideoId) && !p.Hidden", input);
        Assert.Contains("OpenPieceHidden = open?.Hidden == true,", input);

        // The rule the count now uses: a test piece left behind is not a piece that needs a link.
        var began = Now.AddMinutes(-30);
        Assert.False(StreamTonight.StillNeedsLink(new StreamTonight.Piece { StartedUtc = began, EndedUtc = Now, Test = true }));
        Assert.True(StreamTonight.StillNeedsLink(new StreamTonight.Piece { StartedUtc = began, EndedUtc = Now }));
    }

    // ---------------------------------------------------------------- #3: the stream may have no sound

    [Fact]
    public void Hunt26_3_Obs_sound_muted_and_stream_sound_off_is_amber_and_says_the_stream_may_have_no_sound()
    {
        var silent = Ready(Now) with { StreamMixOn = false, NoSoundOnStream = true };
        var light = Link(silent, StreamChain.LinkId.Sound);

        Assert.Equal(StreamChain.Light.Amber, light.Light);
        Assert.Equal(StreamChain.NoSoundOnStreamWords, light.Words);
        Assert.StartsWith("The stream may have no sound", light.Words);
        Assert.Equal(StreamChain.Fix.TurnOnStreamSound, light.Fix);

        // Both ways out are said, and the one that sends the room's music says so.
        Assert.Contains("Turn on Stream sound", light.Words);
        Assert.Contains("unmute Desktop Audio or the mic in OBS", light.Words);
        Assert.Contains("music not marked safe to stream included", light.Words);

        // While OBS streams too: ticking Stream sound works then, so the button stays.
        var streaming = Link(silent with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = Now.AddMinutes(-5) }, StreamChain.LinkId.Sound);
        Assert.Equal(StreamChain.Light.Amber, streaming.Light);
        Assert.Equal(StreamChain.Fix.TurnOnStreamSound, streaming.Fix);

        // It was grey before, saying only that the stream sound is off.
        var before = Link(Ready(Now) with { StreamMixOn = false }, StreamChain.LinkId.Sound);
        Assert.Equal(StreamChain.Light.Off, before.Light);
        Assert.Equal("HeatCaller's stream sound is off.", before.Words);
    }

    [Fact]
    public void Hunt26_3_The_no_sound_state_keeps_its_place_among_the_sound_lights_others()
    {
        var silent = Ready(Now) with { StreamMixOn = false, NoSoundOnStream = true };

        // Race video off, or OBS not there: an old answer from the look lights nothing.
        Assert.Equal(StreamChain.Light.Off, Link(silent with { VideoOn = false }, StreamChain.LinkId.Sound).Light);
        Assert.Equal(StreamChain.Light.Off, Link(silent with { Obs = StreamChain.ObsState.NotAnswering }, StreamChain.LinkId.Sound).Light);
        Assert.Equal(StreamChain.Light.Off, Link(silent with { Obs = StreamChain.ObsState.Connecting }, StreamChain.LinkId.Sound).Light);

        // Stream sound on again (the look can be a minute behind the tick): the light is the stream sound's own.
        var on = Link(silent with { StreamMixOn = true }, StreamChain.LinkId.Sound);
        Assert.Equal(StreamChain.Light.Green, on.Light);
        Assert.StartsWith("HeatCaller's stream sound", on.Words);

        // OBS taking the laptop's whole sound is said first, as it was.
        Assert.StartsWith(StreamChain.WholeSoundWords, Link(silent with { ObsTakesDesktopAudio = true }, StreamChain.LinkId.Sound).Words);
    }

    [Fact]
    public void Hunt26_3_The_window_fills_it_from_the_look_and_the_fix_ticks_stream_sound_on_the_sound_row()
    {
        var stream = Source("MainForm.Stream.cs");
        var input = Between(stream, "private StreamChain.Input StreamInput()", "internal static (string Words, StreamChain.Light Light) StreamBarWords(");

        // Only with OBS there, and only while Stream sound is unticked.
        Assert.Contains("NoSoundOnStream = _obsNoSoundOnStream && obs.Connected && !_settings.StreamMixEnabled,", input);

        // The press goes on to the rows' own fixes, where the Stream sound tick lives.
        var fix = Between(stream, "private void OnStreamFix(", "private (string Video, DateTime EndedUtc)? YouTubeEndedRemembered()");
        Assert.DoesNotContain("case StreamChain.Fix.TurnOnStreamSound:", fix);
        Assert.Contains("OnStreamSetupFix(fix);", fix);

        var setup = Source("MainForm.StreamSetup.cs");
        var pressed = setup.IndexOf("case StreamChain.Fix.TurnOnStreamSound:", StringComparison.Ordinal);
        Assert.True(pressed >= 0, "The Sound light's Turn on Stream sound is answered.");
        Assert.True(setup.IndexOf("_chkStreamSound.Checked = true;", pressed, StringComparison.Ordinal) > pressed);

        // The night's list files the fix under Sound, not Camera and OBS.
        var rowOf = Between(Source("MainForm.StreamPage.cs"), "private static StreamPageLayout.Row RowOf(", "private void OnSceneRequested(");
        Assert.Contains("StreamChain.Fix.TurnOnStreamSound => StreamPageLayout.Row.Sound,", rowOf);
    }

    // ---------------------------------------------------------------- #26: the Stream ended line and Copy chapters

    [Fact]
    public void Hunt26_26_The_stream_ended_line_points_at_copy_chapters_only_while_it_is_offered()
    {
        var facts = Between(Source("MainForm.StreamPage.cs"), "private StreamPageControl.PageFacts StreamPageFacts()", "return new StreamPageControl.PageFacts");
        var call = facts[facts.IndexOf("StreamWiring.EndedWords(_stopAskedSince, endedUtc,", StringComparison.Ordinal)..];
        call = call[..(call.IndexOf(");", StringComparison.Ordinal) + 2)];

        Assert.EndsWith("CopyChaptersOffered);", call);
        Assert.DoesNotContain("_chaptersBlock", facts);

        // What the flag decides, as the words have always been.
        Assert.Contains("Copy chapters", StreamWiring.EndedWords(Now.AddHours(-1), Now, null, chapters: true));
        Assert.DoesNotContain("Copy chapters", StreamWiring.EndedWords(Now.AddHours(-1), Now, null, chapters: false));
    }

    // ---------------------------------------------------------------- #29: picking a look

    [Fact]
    public void Hunt26_29_A_look_that_went_on_the_stream_says_nothing_on_the_camera_and_obs_row()
    {
        const string moved = "OBS's overlay has the laptop's new address.";
        const string setUp = "OBS is set up for HeatCaller.";

        // It went on: the line is left as it is, whatever it says.
        Assert.Null(MainForm.LookLineAfter(done: true, moved, longWorkRunning: false, lineNow: setUp, ourFailedWords: string.Empty));
        Assert.Null(MainForm.LookLineAfter(true, moved, false, string.Empty, string.Empty));

        // It didn't: OBS's own words, as before.
        const string failed = "Updating the overlay's address didn't work: OBS didn't answer.";
        Assert.Equal(failed, MainForm.LookLineAfter(done: false, failed, false, setUp, string.Empty));

        // A later pick that works takes that line off again - but only while it is still what the line says.
        Assert.Equal(string.Empty, MainForm.LookLineAfter(true, moved, false, lineNow: failed, ourFailedWords: failed));
        Assert.Null(MainForm.LookLineAfter(true, moved, false, lineNow: setUp, ourFailedWords: failed));

        // While Set up OBS or Go live runs, the line is theirs, whatever OBS answered.
        Assert.Null(MainForm.LookLineAfter(true, moved, longWorkRunning: true, "Setting up OBS...", failed));
        Assert.Null(MainForm.LookLineAfter(false, failed, longWorkRunning: true, "Setting up OBS...", string.Empty));
    }

    [Fact]
    public void Hunt26_29_Picking_a_look_asks_the_rule_after_obs_has_answered_and_still_says_whether_obs_was_asked()
    {
        var source = Source("MainForm.StreamPage.cs");
        var put = Between(source, "private bool PutLookOnTheStream()", "private string _lookFailedWords");

        Assert.DoesNotContain("_obsSays.Text = moved.Words", put);
        Assert.Contains("LookLineAfter(moved.Done, moved.Words, _streamMainRunning, _obsSays.Text, _lookFailedWords)", put);

        // The long work is looked at once OBS has answered, not when the look was picked.
        Assert.True(
            put.IndexOf("await ObsSetup.FollowOverlayAsync(", StringComparison.Ordinal) < put.IndexOf("_streamMainRunning", StringComparison.Ordinal),
            "Whether Set up OBS or Go live is running is asked after OBS answers.");

        // Bug hunt 25 #4: still true only when OBS was asked.
        Assert.Contains("return true;", put);
        Assert.Contains("return false;", put);

        // The words themselves are still OBS's for the once-a-minute follow, where they are true.
        Assert.Contains("has the laptop's new address.", Source("ObsSetup.cs"));
    }

    // ---------------------------------------------------------------- lookback: a look that didn't go on during long work

    [Fact]
    public void Hunt26_29_Lookback_A_look_that_did_not_go_on_while_long_work_runs_is_said_under_look()
    {
        const string failed = "Updating the overlay's address didn't work: OBS didn't answer.";

        // The Camera and OBS row's line is still the long work's (as pinned above)...
        Assert.Null(MainForm.LookLineAfter(false, failed, longWorkRunning: true, "Setting up OBS...", string.Empty));

        // ...so it is said under Look: instead. Before, nothing said it anywhere.
        var waiting = MainForm.LookNotOnStreamWords(done: false, failed, longWorkRunning: true);
        Assert.Equal("This look isn't on the stream: " + failed, waiting);

        // With no long work running the Camera and OBS row says it, so it is not said twice.
        Assert.Equal(string.Empty, MainForm.LookNotOnStreamWords(false, failed, longWorkRunning: false));

        // A look that went on says nothing, and so takes an earlier one off.
        Assert.Equal(string.Empty, MainForm.LookNotOnStreamWords(true, "OBS's overlay has the laptop's new address.", true));
        Assert.Equal(string.Empty, MainForm.LookNotOnStreamWords(true, "OBS's overlay has the laptop's new address.", false));

        // Look:'s own words stay, with it after them.
        const string own = "Follows the race by itself. Picking another look puts it on the stream now.";
        Assert.Equal(own, MainForm.LookWordsWith(own, string.Empty));
        Assert.Equal(own + " " + waiting, MainForm.LookWordsWith(own, waiting));
        Assert.Equal(waiting, MainForm.LookWordsWith(string.Empty, waiting));
    }

    [Fact]
    public void Hunt26_29_Lookback_The_window_keeps_it_under_look_and_asks_after_obs_has_answered()
    {
        var source = Source("MainForm.StreamPage.cs");
        var put = Between(source, "private bool PutLookOnTheStream()", "private string _lookFailedWords");

        var answered = put.IndexOf("await ObsSetup.FollowOverlayAsync(", StringComparison.Ordinal);
        var asked = put.IndexOf("LookNotOnStreamWords(moved.Done, moved.Words, _streamMainRunning)", StringComparison.Ordinal);
        Assert.True(answered >= 0 && asked > answered, "Whether the look went on during long work is asked once OBS has answered.");
        Assert.Contains("_lookNotOnStreamWords = waiting;", put);

        // Look:'s line is drawn with it, every time it is drawn.
        Assert.Contains("_lookWords.Text = LookWordsWith(words, _lookNotOnStreamWords);", Between(source, "private void ShowLookWords()", "private string _lookNotOnStreamWords"));
    }

    // ---------------------------------------------------------------- lookback: a part missing from HeatCaller's scenes (P3 / O2)

    [Fact]
    public void Hunt26_Lookback_A_missing_part_is_named_and_the_light_does_not_say_obs_has_no_heatcaller_scenes()
    {
        var part = Ready(Now) with { ObsSetUp = false, ObsMissing = "HeatCaller's sound" };

        // Not streaming: the scenes are there, the part is named, and Set up OBS adds it.
        var before = Link(part, StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Amber, before.Light);
        Assert.Equal(StreamChain.Fix.SetUpObs, before.Fix);
        Assert.Equal(
            "OBS 32.0.2 on this laptop has HeatCaller's scenes, but something Set up OBS makes is missing: HeatCaller's sound. Press Set up OBS to add it.",
            before.Words);

        // Streaming (Stream sound ticked while live, as the Sound light says to): no button, and nothing untrue.
        var streaming = Link(part with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = Now.AddMinutes(-5) }, StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Amber, streaming.Light);
        Assert.Equal(StreamChain.Fix.None, streaming.Fix);
        Assert.Equal(
            "OBS 32.0.2 on this laptop is streaming with HeatCaller's scenes, but something Set up OBS makes is missing: HeatCaller's sound. Once the stream has stopped, Set up OBS adds it.",
            streaming.Words);
        Assert.DoesNotContain("without HeatCaller's scenes", streaming.Words);
        Assert.DoesNotContain("Press Set up OBS", streaming.Words);

        // A full stop the window's words may end with is not doubled.
        Assert.Contains("is missing: the overlay in Grid. Press", StreamChain.PartMissingWords("OBS", "this laptop", "the overlay in Grid.", streaming: false));
    }

    [Fact]
    public void Hunt26_Lookback_Not_set_up_at_all_keeps_its_words_and_a_whole_set_up_is_never_called_missing()
    {
        // Nothing named: not set up at all, or not the collection in use. As before.
        var none = Ready(Now) with { ObsSetUp = false };
        Assert.Contains("Press Set up OBS to add HeatCaller's scenes, camera and graphics.", Link(none, StreamChain.LinkId.CameraAndObs).Words);
        Assert.Contains(
            "is streaming without HeatCaller's scenes, camera and graphics. Once the stream has stopped, Set up OBS adds them.",
            Link(none with { Obs = StreamChain.ObsState.Streaming }, StreamChain.LinkId.CameraAndObs).Words);

        // Words left over from an earlier look never amber a set-up that is whole.
        Assert.Equal(StreamChain.Light.Green, Link(Ready(Now) with { ObsMissing = "HeatCaller's sound" }, StreamChain.LinkId.CameraAndObs).Light);

        // The states said before it still are: the phone pages server off is red, whatever is missing.
        Assert.Equal(StreamChain.Fix.StartWebServer, Link(none with { ObsMissing = "HeatCaller's sound", WebServerRunning = false }, StreamChain.LinkId.CameraAndObs).Fix);

        // The window passes on what the once-a-minute look found.
        var input = Between(Source("MainForm.Stream.cs"), "private StreamChain.Input StreamInput()", "internal static (string Words, StreamChain.Light Light) StreamBarWords(");
        Assert.Contains("ObsMissing = _obsMissingWords,", input);
    }

    // ---------------------------------------------------------------- lookback: Stream sound ticked but not running yet (P4)

    [Fact]
    public void Hunt26_3_Lookback_Turn_on_stream_sound_is_only_offered_while_the_box_is_unticked()
    {
        var whole = Ready(Now) with { ObsTakesDesktopAudio = true, StreamMixOn = false };

        // Unticked: the button, as before.
        Assert.Equal(StreamChain.Fix.TurnOnStreamSound, Link(whole, StreamChain.LinkId.Sound).Fix);

        // Ticked, the stream sound not running yet: it said "turn on Stream sound" with a button that did nothing.
        var starting = Link(whole with { StreamSoundTicked = true }, StreamChain.LinkId.Sound);
        Assert.Equal(StreamChain.Light.Amber, starting.Light);
        Assert.Equal(StreamChain.Fix.None, starting.Fix);
        Assert.Equal(StreamChain.WholeSoundWords + " " + StreamChain.SoundStartingWords, starting.Words);
        Assert.Contains("stream sound is starting", starting.Words);
        Assert.DoesNotContain("turn on Stream sound", starting.Words, StringComparison.OrdinalIgnoreCase);

        // The same while OBS streams, where Set up OBS waits for the stream to stop.
        var live = Link(whole with { StreamSoundTicked = true, Obs = StreamChain.ObsState.Streaming }, StreamChain.LinkId.Sound);
        Assert.Equal(StreamChain.Fix.None, live.Fix);
        Assert.Equal(StreamChain.WholeSoundWords + " " + StreamChain.SoundStartingWhileStreamingWords, live.Words);
        Assert.DoesNotContain("turn on Stream sound", live.Words, StringComparison.OrdinalIgnoreCase);

        // Running: Set up OBS, as before.
        Assert.Equal(StreamChain.Fix.SetUpObs, Link(whole with { StreamSoundTicked = true, StreamMixOn = true }, StreamChain.LinkId.Sound).Fix);

        // The other sound lights ask the tick too: never "is off", or "Turn on Stream sound", beside a ticked box.
        var quiet = Link(Ready(Now) with { StreamMixOn = false, StreamSoundTicked = true, NoSoundOnStream = true }, StreamChain.LinkId.Sound);
        Assert.Equal(StreamChain.Light.Off, quiet.Light);
        Assert.Equal(StreamChain.Fix.None, quiet.Fix);
        Assert.Equal(StreamChain.SoundStartingAloneWords, quiet.Words);

        // The window gives the lights the setting itself, beside "ticked and running".
        var input = Between(Source("MainForm.Stream.cs"), "private StreamChain.Input StreamInput()", "internal static (string Words, StreamChain.Light Light) StreamBarWords(");
        Assert.Contains("StreamSoundTicked = _settings.StreamMixEnabled,", input);
        Assert.Contains("StreamMixOn = _settings.StreamMixEnabled && StreamMix.Current?.Running == true,", input);
    }

    // ---------------------------------------------------------------- lookback: words that are true where there is no row

    [Fact]
    public void Hunt26_3_Lookback_The_sound_lights_words_name_the_row_because_they_also_show_where_there_is_none()
    {
        // Ready to race and Race Control's STREAM block show these too.
        Assert.DoesNotContain("in this row", StreamChain.NoSoundOnStreamWords);
        Assert.Contains("Turn on Stream sound in the Stream page's Sound row", StreamChain.NoSoundOnStreamWords);

        var live = Link(Ready(Now) with { ObsTakesDesktopAudio = true, StreamMixOn = false, Obs = StreamChain.ObsState.Streaming }, StreamChain.LinkId.Sound);
        Assert.DoesNotContain("in this row", live.Words);
        Assert.Contains("turn on Stream sound in the Stream page's Sound row, then press Set up OBS once the stream has stopped.", live.Words);
    }

    // ---------------------------------------------------------------- #27: the last pictures

    [Fact]
    public void Hunt26_27_The_pictures_are_cleared_in_one_place_and_one_still_on_its_way_is_not_put_up_after()
    {
        var source = Source("MainForm.StreamPage.cs");

        // One method clears them all (whichever of the window's two stream files holds it).
        var holder = source.Contains("private void ClearStreamPictures()", StringComparison.Ordinal) ? source : Source("MainForm.StreamSetup.cs");
        var from = holder.IndexOf("private void ClearStreamPictures()", StringComparison.Ordinal);
        Assert.True(from >= 0, "ClearStreamPictures() is not in MainForm.StreamPage.cs or MainForm.StreamSetup.cs any more.");
        var clear = holder[from..(holder.IndexOf("_cameraStill = null;", from, StringComparison.Ordinal) + "_cameraStill = null;".Length)];
        Assert.Contains("_onAirScene = string.Empty;", clear);
        Assert.Contains("ClearPicture(_streamPage?.OnAirPicture);", clear);
        Assert.Contains("ClearPicture(_cameraPreview);", clear);
        Assert.Contains("_cameraStill = null;", clear);

        // Still cleared when OBS goes, as before.
        var tick = Between(source, "private void StreamPageTick(", "private static void ClearPicture(");
        var gone = tick.IndexOf("if (!connected)", StringComparison.Ordinal);
        Assert.True(gone >= 0 && tick.IndexOf("ClearStreamPictures();", StringComparison.Ordinal) > gone);

        // A picture that comes back after the clear is dropped before the scene or the picture is set.
        var picture = Between(source, "private async Task UpdateProgramPictureAsync(", "private bool StreamPicturesWanted()");
        var asked = picture.IndexOf("ObsSetup.ProgramShotAsync(", StringComparison.Ordinal);
        var wanted = picture.IndexOf("if (!StreamPicturesWanted())", StringComparison.Ordinal);
        var scene = picture.IndexOf("_onAirScene =", StringComparison.Ordinal);
        Assert.True(asked >= 0 && wanted > asked && scene > wanted, "The picture is only put up when it is still wanted once OBS has answered.");

        // The hold is let go on that way out too.
        Assert.Contains("Interlocked.Exchange(ref _programBusy, 0);", picture[picture.IndexOf("finally", StringComparison.Ordinal)..]);

        Assert.True(MainForm.StreamPicturesWanted(videoOn: true, obsConnected: true));
        Assert.False(MainForm.StreamPicturesWanted(videoOn: false, obsConnected: true));
        Assert.False(MainForm.StreamPicturesWanted(videoOn: true, obsConnected: false));
    }

    // ---------------------------------------------------------------- reading the source

    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder is not null)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }

                folder = folder.Parent;
            }

            throw new DirectoryNotFoundException("No folder with check.cmd in it above " + AppContext.BaseDirectory);
        }
    }

    private static string Source(string fileName) =>
        File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", fileName));

    private static string Between(string source, string from, string until)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"\"{from}\" is not in the file any more - this test needs its name updated.");

        var end = source.IndexOf(until, start + from.Length, StringComparison.Ordinal);
        Assert.True(end >= 0, $"\"{until}\" is not in the file any more - this test needs its name updated.");

        return source[start..end];
    }
}
