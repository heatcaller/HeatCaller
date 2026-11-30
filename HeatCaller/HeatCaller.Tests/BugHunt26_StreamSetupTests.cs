using System.Net;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026): the Stream page's cards and its one-second
/// tick (MainForm.StreamSetup.cs). The same channel signing in again goes
/// back onto tonight's broadcast (#1) and the going-back is tried again when
/// YouTube didn't answer (#14); "set up" is OBS holding everything Set up
/// OBS makes (#2); a camera OBS no longer lists is missing (#4); the
/// stream-may-have-no-sound flag and the Sound light's own button (#3); the
/// recording rule waits for both of OBS's answers (#22); a second-PC OBS
/// gets an address it can reach and a hand-corrected one is left alone
/// (#23); a director's own Be right back stays theirs (#25); Copy chapters
/// is only offered for the stream that just ended (#26); Race video off
/// clears the last pictures (#27); a press while a sign-in waits is
/// answered (#28); and the camera preview owns its picture (#30).
///
/// The window itself can't be built in a test, so each decision is a pure
/// static rule tested here, and the wiring is held by its source text.
/// </summary>
public sealed class BugHunt26_StreamSetupTests
{
    private static readonly string Setup = Source("MainForm.StreamSetup.cs");

    private static string Tick => Between(Setup, "private void StreamSetupTick()", "private void ShowStreamCardWords(");

    private static string Look => Between(Setup, "private async Task LookAtObsAsync(", "private async Task UpdateCameraPreviewAsync(");

    private static string SignIn => Between(Setup, "private async Task SignInToYouTubeAsync(", "private async Task ToggleViewersAsync()");

    // ---------------------------------------------------------------- #1: the same channel signing in again

    [Fact]
    public void Hunt26_1_The_plan_carries_the_signed_in_channels_id()
    {
        Assert.Contains("YouTubeNightPlan.For(_settings, PinMailer.ClubName(_settings), DateTime.Now, _ytSignedIn?.ChannelId)", Setup);

        // And the plan made that way keeps it, so a broadcast saved under another channel isn't taken.
        var plan = YouTubeNightPlan.For(new AppSettings(), "Thunder Valley RC", new DateTime(2026, 11, 30, 19, 0, 0), " UC123 ");
        Assert.Equal("UC123", plan.ChannelId);
    }

    [Fact]
    public void Hunt26_1_A_sign_in_asks_the_fresh_night_to_go_back_onto_tonights_broadcast()
    {
        var forgot = SignIn.IndexOf("Flow.ForgetNight();", StringComparison.Ordinal);
        var asked = SignIn.IndexOf("AskForResumeNow();", StringComparison.Ordinal);

        // The old object is still dropped (a real channel switch starts clean), and only then is the new one asked.
        Assert.True(forgot >= 0 && asked > forgot, "After a sign-in the night is forgotten, then a resume is asked for.");

        var ask = Between(Setup, "private void AskForResumeNow()", "private void ShowStreamCardWords(");
        Assert.Contains("_ytResumeTries = 0;", ask);
        Assert.Contains("_ytResumeNextUtc = DateTime.MinValue;", ask);
        Assert.Contains("_ytResumeDue = true;", ask);
    }

    [Fact]
    public void Hunt26_1_Sign_out_asks_for_nothing_and_new_sign_in_details_ask_again()
    {
        var signOut = Between(Setup, "private async Task SignOutOfYouTubeAsync(", "private async Task ScheduleTonightAsync(");
        var forgot = signOut.IndexOf("Flow.ForgetNight();", StringComparison.Ordinal);
        Assert.True(forgot >= 0 && signOut.IndexOf("_ytResumeDue = false;", forgot, StringComparison.Ordinal) > forgot);

        var save = Between(Setup, "private void SaveYouTubeAdvanced()", "private async Task<bool> AnswersAsync(");
        Assert.Contains("Flow.ForgetNight();", save);
        Assert.Contains("RebuildYouTubeAuth(resume: true)", save);
        Assert.DoesNotContain("RebuildYouTubeAuth(resume: false)", save);
    }

    // ---------------------------------------------------------------- #14: tried again when YouTube didn't answer

    [Fact]
    public void Hunt26_14_No_answer_asks_again_after_a_growing_wait_and_any_other_answer_stops()
    {
        var first = MainForm.ResumeNext(YouTubeResume.NoAnswer, 0);
        Assert.True(first.Again);
        Assert.Equal(1, first.Tries);
        Assert.Equal(YouTubeNight.ResumeAgainAfter(1), first.Wait);

        var second = MainForm.ResumeNext(YouTubeResume.NoAnswer, first.Tries);
        Assert.Equal(2, second.Tries);
        Assert.Equal(YouTubeNight.ResumeAgainAfter(2), second.Wait);

        var later = MainForm.ResumeNext(YouTubeResume.NoAnswer, 7);
        Assert.Equal(8, later.Tries);
        Assert.Equal(TimeSpan.FromMinutes(5), later.Wait);

        // Never sooner than a minute and a half: no loop against a dead line.
        Assert.True(first.Wait >= TimeSpan.FromSeconds(90));

        foreach (var how in new[] { YouTubeResume.Attached, YouTubeResume.NothingToResume, YouTubeResume.Refused })
        {
            var done = MainForm.ResumeNext(how, 4);
            Assert.False(done.Again);
            Assert.Equal(0, done.Tries);
        }
    }

    [Fact]
    public void Hunt26_14_The_tick_uses_the_try_that_says_how_it_went_and_waits_for_the_next_due_time()
    {
        Assert.Contains("if (_ytResumeDue && now >= _ytResumeNextUtc && _ytSignedIn is not null && Flow.NightFor() is { } resumed)", Tick);
        Assert.Contains("how = await resumed.TryResumeAsync(ct);", Tick);
        Assert.DoesNotContain("resumed.ResumeAsync(", Tick);
        Assert.Contains("StreamPost(() => AfterResumeTry(resumed, how));", Tick);

        // The answer only counts for the broadcast object still in use.
        var after = Between(Setup, "private void AfterResumeTry(", "private void AskForResumeNow()");
        Assert.Contains("!ReferenceEquals(flow.Night, asked)", after);
        Assert.Contains("ResumeNext(how, _ytResumeTries)", after);
        Assert.Contains("_ytResumeNextUtc = DateTime.UtcNow + next.Wait;", after);
    }

    // ---------------------------------------------------------------- #2: what "set up" means

    [Fact]
    public void Hunt26_2_Set_up_is_whole_only_and_an_answer_that_did_not_come_changes_nothing()
    {
        Assert.True(MainForm.SetUpAfterLook(ObsSetUpState.Whole));
        Assert.False(MainForm.SetUpAfterLook(ObsSetUpState.PartMissing));
        Assert.False(MainForm.SetUpAfterLook(ObsSetUpState.NotSetUp));
        Assert.False(MainForm.SetUpAfterLook(ObsSetUpState.NotInUse));
        Assert.Null(MainForm.SetUpAfterLook(ObsSetUpState.NotKnown));

        // The collection in use, its scenes not read: not known, so what was known before stands.
        var unread = new ObsLookResult(HasCollection: true, CollectionCurrent: true, TakesDesktopAudio: false, OverlayUrl: string.Empty);
        Assert.Null(MainForm.SetUpAfterLook(StreamObsLook.SetUpFor(unread, streamSound: false)));

        // The collection there by name but not the one OBS is showing: no longer "set up".
        var elsewhere = new ObsLookResult(HasCollection: true, CollectionCurrent: false, TakesDesktopAudio: false, OverlayUrl: string.Empty);
        Assert.False(MainForm.SetUpAfterLook(StreamObsLook.SetUpFor(elsewhere, streamSound: false)));

        // In use with nothing in it (a set-up that stopped at the start): not set up.
        var empty = unread with { Contents = new ObsContents([], new Dictionary<string, IReadOnlyList<string>>()) };
        Assert.False(MainForm.SetUpAfterLook(StreamObsLook.SetUpFor(empty, streamSound: false)));
    }

    [Fact]
    public void Hunt26_2_Go_live_is_told_whole_not_whole_or_not_known()
    {
        Assert.Null(MainForm.SetUpWholeNow(known: false, whole: false));
        Assert.Null(MainForm.SetUpWholeNow(known: false, whole: true));
        Assert.True(MainForm.SetUpWholeNow(known: true, whole: true));
        Assert.False(MainForm.SetUpWholeNow(known: true, whole: false));

        Assert.Contains("ObsSetUpWhole = () => SetUpWholeNow(_obsCollectionKnown, _obsHasCollection),", Setup);

        // The look sets both from SetUpFor, and only on a known answer.
        Assert.Contains("if (SetUpAfterLook(StreamObsLook.SetUpFor(look, _settings.StreamMixEnabled)) is { } whole)", Look);
        Assert.DoesNotContain("_obsHasCollection = look.HasCollection;", Look);
    }

    // ---------------------------------------------------------------- #4: a camera OBS no longer lists

    [Fact]
    public void Hunt26_4_A_camera_obs_does_not_list_is_missing_and_an_unread_list_says_nothing()
    {
        Assert.True(MainForm.CameraMissingFor(ObsCameraState.NoDevice));
        Assert.True(MainForm.CameraMissingFor(ObsCameraState.NotListed));
        Assert.False(MainForm.CameraMissingFor(ObsCameraState.Listed));
        Assert.Null(MainForm.CameraMissingFor(ObsCameraState.NotKnown));
        Assert.Null(MainForm.CameraMissingFor(ObsCameraState.ListNotRead));

        // From the source's device and OBS's list, through the rule the look uses.
        var cameras = new List<ObsCamera> { new("Elgato Facecam", "elgato-1", true), new("Old webcam", "old-2", false) };
        Assert.True(MainForm.CameraMissingFor(ObsSetup.CameraStateOf("gone-3", cameras)));
        Assert.True(MainForm.CameraMissingFor(ObsSetup.CameraStateOf("old-2", cameras)));
        Assert.False(MainForm.CameraMissingFor(ObsSetup.CameraStateOf("elgato-1", cameras)));
        Assert.Null(MainForm.CameraMissingFor(ObsSetup.CameraStateOf("elgato-1", null)));

        Assert.Contains("CameraMissingFor((await ObsSetup.CameraStateAsync(obs, token)).State) is { } missing", Look);
        Assert.DoesNotContain("ObsSetup.CameraSourceDeviceAsync(obs, token) is { Length: 0 }", Look);
    }

    // ---------------------------------------------------------------- #3: the stream may have no sound

    [Fact]
    public void Hunt26_3_The_no_sound_flag_follows_the_look_and_stays_when_obs_did_not_say()
    {
        var muted = new ObsLookResult(true, true, false, string.Empty, OwnSoundMuted: true);
        var unmuted = muted with { OwnSoundMuted = false };
        var notSaid = muted with { OwnSoundMuted = null };
        var elsewhere = new ObsLookResult(true, false, false, string.Empty);

        // OBS's own sound muted and Stream sound off: nothing goes out.
        Assert.True(MainForm.NoSoundAfterLook(muted, streamSound: false, before: false));

        // Unmuted in OBS: there is sound, whatever was thought before.
        Assert.False(MainForm.NoSoundAfterLook(unmuted, streamSound: false, before: true));

        // OBS didn't say: as it was.
        Assert.True(MainForm.NoSoundAfterLook(notSaid, streamSound: false, before: true));
        Assert.False(MainForm.NoSoundAfterLook(notSaid, streamSound: false, before: false));

        // Another collection in use: not HeatCaller's to say.
        Assert.False(MainForm.NoSoundAfterLook(elsewhere, streamSound: false, before: true));

        Assert.Contains("private volatile bool _obsNoSoundOnStream;", Setup);
        Assert.Contains("_obsNoSoundOnStream = NoSoundAfterLook(look, _settings.StreamMixEnabled && StreamMix.Current?.Running == true, _obsNoSoundOnStream);", Look);
    }

    [Fact]
    public void Hunt26_3_The_sound_lights_button_ticks_stream_sound()
    {
        var fixes = Between(Setup, "private bool OnStreamSetupFix(StreamChain.Fix fix)", "private void StartObsHere() =>");
        var pressed = fixes.IndexOf("case StreamChain.Fix.TurnOnStreamSound:", StringComparison.Ordinal);
        Assert.True(pressed >= 0);

        var ticked = fixes.IndexOf("_chkStreamSound.Checked = true;", pressed, StringComparison.Ordinal);
        Assert.True(ticked > pressed);
        Assert.True(fixes.IndexOf("return true;", ticked, StringComparison.Ordinal) > ticked);
    }

    // ---------------------------------------------------------------- #22: the recording rule waits for both answers

    [Fact]
    public void Hunt26_22_The_recording_rule_only_runs_once_obs_has_said_both_streaming_and_recording()
    {
        var guard = Tick.IndexOf("if (obs is not null && status.Connected && status.StreamAndRecordKnown)", StringComparison.Ordinal);
        var rule = Tick.IndexOf("StreamWiring.RecordStepFor(", StringComparison.Ordinal);
        var was = Tick.IndexOf("_wasStreaming = status.Streaming;", StringComparison.Ordinal);

        Assert.True(guard >= 0 && rule > guard && was > rule, "RecordStepFor and _wasStreaming sit inside the both-answers-known guard.");
        Assert.Equal(1, Count(Tick, "_wasStreaming = status.Streaming;"));

        // A fresh connection knows neither; both must arrive.
        Assert.False((ObsStatus.Off with { Connected = true }).StreamAndRecordKnown);
        Assert.False((ObsStatus.Off with { Connected = true, RecordKnown = true }).StreamAndRecordKnown);
        Assert.True((ObsStatus.Off with { Connected = true, RecordKnown = true, StreamKnown = true }).StreamAndRecordKnown);
    }

    // ---------------------------------------------------------------- #23: OBS on a second PC

    [Fact]
    public void Hunt26_23_A_second_pc_is_given_the_address_the_obs_link_uses_and_never_the_guess_alone()
    {
        var overlayBase = Between(Setup, "private string? OverlayBase(bool samePc) =>", "internal const string NoAddressForObsPc");
        Assert.Contains("_webServer.UrlForAnotherPc(_obsLink?.LocalAddress)", overlayBase);
        Assert.DoesNotContain("_webServer.LocalUrl()", Setup);
    }

    [Fact]
    public void Hunt26_23_No_address_for_the_obs_pc_has_its_own_true_words()
    {
        // Only OBS on another PC, with the server running, and nothing to give.
        Assert.True(MainForm.NoAddressToGive(samePc: false, serverRunning: true, laptopBase: null));
        Assert.False(MainForm.NoAddressToGive(samePc: false, serverRunning: false, laptopBase: null));
        Assert.False(MainForm.NoAddressToGive(samePc: true, serverRunning: true, laptopBase: null));
        Assert.False(MainForm.NoAddressToGive(samePc: false, serverRunning: true, laptopBase: "http://10.0.0.7:8080/"));

        // The words don't blame the server, which is running.
        Assert.DoesNotContain("server", MainForm.NoAddressForObsPc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("same network", MainForm.NoAddressForObsPc);
        Assert.Contains("Set up OBS", MainForm.NoAddressForObsPc);

        // Said before Set up OBS can refuse with the server's words: by its own button and by Lower the quality.
        var setUp = Between(Setup, "private async Task SetUpObsStartingItFirstAsync(", "private bool SaysNoAddressForObsPc()");
        var said = setUp.IndexOf("if (SaysNoAddressForObsPc())", StringComparison.Ordinal);
        Assert.True(said >= 0 && setUp.IndexOf("await Flow.SetUpObsAsync(askFirst: true, token);", StringComparison.Ordinal) > said);

        var lower = Between(Setup, "private async Task LowerQualityAsync(", "private void PrintStreamedNotice()");
        var saidToo = lower.IndexOf("if (SaysNoAddressForObsPc())", StringComparison.Ordinal);
        Assert.True(saidToo >= 0 && lower.IndexOf("await Flow.SetUpObsAsync(askFirst: false, token);", StringComparison.Ordinal) > saidToo);
    }

    [Fact]
    public void Hunt26_23_A_hand_corrected_address_is_left_alone_and_a_stale_one_still_follows()
    {
        IPAddress[] own = [IPAddress.Parse("10.0.0.7"), IPAddress.Parse("192.168.137.1")];
        const string wanted = "http://10.0.0.7:8080/";
        const string byHand = "http://192.168.137.1:8080/overlay/auto";

        // The director put the laptop's address on the cable into OBS; HeatCaller's own guess hasn't changed: left alone.
        Assert.False(MainForm.FollowDue(samePc: false, byHand, wanted, baseBefore: wanted, port: 8080, own));

        // The first look of a run always follows.
        Assert.True(MainForm.FollowDue(samePc: false, byHand, wanted, baseBefore: null, port: 8080, own));

        // The laptop's address changed since the last look: follows.
        Assert.True(MainForm.FollowDue(samePc: false, byHand, wanted, baseBefore: "http://10.0.0.99:8080/", port: 8080, own));

        // OBS holds an address that is no longer this laptop's (another venue), or localhost, or the wrong port: follows.
        Assert.True(MainForm.FollowDue(samePc: false, "http://172.16.4.20:8080/overlay/auto", wanted, wanted, 8080, own));
        Assert.True(MainForm.FollowDue(samePc: false, "http://localhost:8080/overlay/auto", wanted, wanted, 8080, own));
        Assert.True(MainForm.FollowDue(samePc: false, "http://192.168.137.1:9090/overlay/auto", wanted, wanted, 8080, own));

        // OBS on this laptop follows as it always did.
        Assert.True(MainForm.FollowDue(samePc: true, "http://localhost:8080/overlay/auto", "http://localhost:8080/", "http://localhost:8080/", 8080, own));

        Assert.True(MainForm.FollowBaseChanged(wanted, null));
        Assert.True(MainForm.FollowBaseChanged(wanted, "http://10.0.0.8:8080/"));
        Assert.False(MainForm.FollowBaseChanged(wanted, "http://10.0.0.7:8080"));
    }

    [Fact]
    public void Hunt26_23_The_minutes_look_asks_whether_each_source_is_due_before_rewriting_it()
    {
        var sources = Look.IndexOf("StreamWiring.FollowedSources(look, wantedBase)", StringComparison.Ordinal);
        var due = Look.IndexOf("if (!FollowDue(samePc, input == ObsSetupPlan.CardInput ? look.CardUrl : look.OverlayUrl, wantedBase, baseBefore, port))", StringComparison.Ordinal);
        var write = Look.IndexOf("await ObsSetup.FollowOverlayAsync(obs, wanted, token, input)", StringComparison.Ordinal);
        Assert.True(sources >= 0 && due > sources && write > due, "Each of the overlay and the card is checked before it is rewritten.");

        var soundDue = Look.IndexOf("await SoundFollowDueAsync(obs, look, samePc, wantedBase, baseBefore, port, token)", StringComparison.Ordinal);
        var sound = Look.IndexOf("await StreamWiring.FollowSoundAsync(obs, look, OverlayBase(obs.ObsIsThisPc), token)", StringComparison.Ordinal);
        Assert.True(soundDue > write && sound > soundDue, "The sound source is checked before it is rewritten.");

        // What was wanted is remembered only once every source due has taken it.
        Assert.Contains("if (wantedBase is not null && allFollowed)", Look);
        Assert.Contains("_followBaseBefore = wantedBase;", Look);
    }

    // ---------------------------------------------------------------- #25: the director's own Be right back

    [Fact]
    public void Hunt26_25_A_be_right_back_already_on_is_not_taken_over_and_the_automatic_one_still_fires()
    {
        var frozenWhileRacing = StreamWiring.ShouldGoBeRightBack(settingOn: true, racing: true, StreamChain.Picture.Frozen, alreadyDidForThisOne: false);
        Assert.True(frozenWhileRacing);

        // The director hasn't pressed it: HeatCaller's own goes on.
        Assert.True(MainForm.AutoBeRightBackGoesOn(frozenWhileRacing, onAlready: false));

        // The director's is on: left alone, so nothing takes it off but them.
        Assert.False(MainForm.AutoBeRightBackGoesOn(frozenWhileRacing, onAlready: true));
        Assert.False(StreamPageLayout.BackToTheRaceByItself(beRightBackOn: true, heatCallerPutItOn: false, StreamChain.Picture.Moving));

        // And never when the rule says no.
        Assert.False(MainForm.AutoBeRightBackGoesOn(ruleSaysGo: false, onAlready: false));
    }

    [Fact]
    public void Hunt26_25_The_tick_marks_the_freeze_dealt_with_then_asks_before_taking_be_right_back_as_its_own()
    {
        var rule = Tick.IndexOf("StreamWiring.ShouldGoBeRightBack(_settings.StreamAutoBeRightBack, _race.State is RaceState.Racing, picture, _autoBrbDone)", StringComparison.Ordinal);
        var done = Tick.IndexOf("_autoBrbDone = true;", rule, StringComparison.Ordinal);
        var guard = Tick.IndexOf("if (AutoBeRightBackGoesOn(ruleSaysGo: true, onAlready: Flow.BeRightBack))", StringComparison.Ordinal);
        var switched = Tick.IndexOf("obs.SwitchTo(ObsSetupPlan.BeRightBack);", StringComparison.Ordinal);
        var own = Tick.IndexOf("_autoBrbOn = true;", StringComparison.Ordinal);

        Assert.True(rule >= 0 && done > rule && guard > done && switched > guard && own > guard,
            "Once per freeze; the switch and the 'HeatCaller put it on' note only when Be right back wasn't on already.");
        Assert.Equal(1, Count(Tick, "_autoBrbOn = true;"));
    }

    // ---------------------------------------------------------------- #26: Copy chapters on offer

    [Fact]
    public void Hunt26_26_Copy_chapters_is_offered_only_for_the_stream_that_just_ended()
    {
        var first = new DateTime(2026, 11, 30, 23, 0, 0, DateTimeKind.Utc);
        var second = first.AddHours(1);
        const string block = "0:00 Start\n4:10 A Main";

        // The button shows this piece's chapters.
        Assert.True(MainForm.ChaptersOfferedFor(buttonShown: true, block, first, first));

        // The chapters went into the description: no button, so not offered.
        Assert.False(MainForm.ChaptersOfferedFor(buttonShown: false, block, first, first));

        // The button holds an earlier piece's chapters: not offered for the one that just ended.
        Assert.False(MainForm.ChaptersOfferedFor(buttonShown: true, block, first, second));

        // No chapters, or no piece at all.
        Assert.False(MainForm.ChaptersOfferedFor(buttonShown: true, string.Empty, first, first));
        Assert.False(MainForm.ChaptersOfferedFor(buttonShown: true, block, null, first));
        Assert.False(MainForm.ChaptersOfferedFor(buttonShown: true, block, first, null));
    }

    [Fact]
    public void Hunt26_26_An_earlier_pieces_chapters_come_off_the_page_when_a_later_piece_ends_without_any()
    {
        var first = new DateTime(2026, 11, 30, 23, 0, 0, DateTimeKind.Utc);
        var second = first.AddHours(1);

        // Still this piece's, ended or not.
        Assert.True(MainForm.ChaptersButtonStays(true, first, first, lastPieceEnded: true));
        Assert.True(MainForm.ChaptersButtonStays(true, first, first, lastPieceEnded: false));

        // A later piece is running: the director may still want the earlier chapters.
        Assert.True(MainForm.ChaptersButtonStays(true, first, second, lastPieceEnded: false));

        // The later piece ended and brought none of its own: off the page.
        Assert.False(MainForm.ChaptersButtonStays(true, first, second, lastPieceEnded: true));

        // Tonight's pieces gone (a new race night).
        Assert.False(MainForm.ChaptersButtonStays(true, first, null, lastPieceEnded: false));

        // Kept every second, video on or off, and the screen ties chapters to their piece and hides a button not needed.
        var kept = Tick.IndexOf("KeepChaptersHonest();", StringComparison.Ordinal);
        Assert.True(kept >= 0 && kept < Tick.IndexOf("if (!videoOn)", StringComparison.Ordinal));

        var set = Between(Setup, "public void SetChapters(string block, bool showCopyButton)", "public void ShowTesting(bool on)");
        Assert.Contains("form._chaptersForPieceUtc = form.LastRealPiece()?.StartedUtc;", set);
        Assert.Contains("form._copyChaptersShown = showCopyButton && block.Length > 0;", set);
        Assert.Contains("form._copyChapters.Visible = form._copyChaptersShown;", set);

        Assert.Contains("private bool CopyChaptersOffered", Setup);
    }

    // ---------------------------------------------------------------- #27: Race video off

    [Fact]
    public void Hunt26_27_Race_video_off_clears_the_last_pictures_and_still_asks_obs_nothing()
    {
        var off = Between(Tick, "if (!videoOn)", "NoteSoundListeners(");
        var cleared = off.IndexOf("ClearStreamPictures();", StringComparison.Ordinal);
        Assert.True(cleared >= 0 && off.IndexOf("return;", cleared, StringComparison.Ordinal) > cleared, "Cleared, then the early return.");
        Assert.DoesNotContain("ObsChore(", off);
        Assert.DoesNotContain("StreamPageTick(", off);

        // A camera picture that lands after the switch-off isn't put up.
        var preview = Between(Setup, "private async Task UpdateCameraPreviewAsync(", "private async Task WatchCameraAsync(");
        Assert.Contains("is { } bytes && !IsDisposed && StreamPicturesWanted())", preview);
        Assert.Equal(1, Count(Setup + Source("MainForm.StreamPage.cs"), "private void ClearStreamPictures()"));
    }

    [Fact]
    public void Hunt26_4_A_camera_fill_that_found_nothing_to_do_no_longer_clears_the_missing_flag()
    {
        // "Nothing to do" also comes back when OBS didn't answer: the look decides, and is asked to look now.
        var fill = Between(Tick, "if (await Flow.FillCameraAsync(obs, ct) is { } doubt)", "else if (!status.Connected)");
        Assert.DoesNotContain("_cameraSourceEmpty = false;", fill);
        Assert.Contains("_obsLookNextUtc = DateTime.MinValue;", fill);
    }

    [Fact]
    public void Hunt26_3_Ticking_or_unticking_stream_sound_looks_at_obs_again_at_once()
    {
        var card = Between(Setup, "private Section BuildSoundCard()", "private void LoadStreamCards()");
        Assert.Contains("_settings.StreamMixEnabled = _chkStreamSound.Checked; _settings.Save(); _obsLookNextUtc = DateTime.MinValue;", card);
    }

    // ---------------------------------------------------------------- #28: a sign-in still waiting for the browser

    [Fact]
    public void Hunt26_28_A_press_while_a_sign_in_waits_is_answered_and_never_starts_a_second_listener()
    {
        Assert.Equal(MainForm.SignInPress.Start, MainForm.SignInPressFor(oneIsWaiting: false));
        Assert.Equal(MainForm.SignInPress.AskToStartAgain, MainForm.SignInPressFor(oneIsWaiting: true));

        // No: the slow real sign-in keeps its five minutes.
        Assert.Equal(MainForm.SignInWaitAnswer.KeepWaiting, MainForm.SignInWaitAnswerFor(saidYes: false, stillWaiting: true));

        // Yes: the waiting one is stopped first; the same call then starts the one new one.
        Assert.Equal(MainForm.SignInWaitAnswer.StopItAndStartAgain, MainForm.SignInWaitAnswerFor(saidYes: true, stillWaiting: true));

        // It finished while the question was up: nothing is started on top of it.
        Assert.Equal(MainForm.SignInWaitAnswer.Nothing, MainForm.SignInWaitAnswerFor(saidYes: true, stillWaiting: false));
        Assert.Equal(MainForm.SignInWaitAnswer.Nothing, MainForm.SignInWaitAnswerFor(saidYes: false, stillWaiting: false));

        Assert.Contains("still waiting for your browser", MainForm.SignInStillWaitingAsk);
        Assert.Contains("Yes", MainForm.SignInStillWaitingAsk);
        Assert.Contains("No", MainForm.SignInStillWaitingAsk);
        Assert.Equal(TimeSpan.FromMinutes(5), YouTubeAuth.SignInTimeout);
    }

    [Fact]
    public void Hunt26_28_The_sign_in_buttons_are_not_held_off_and_one_call_owns_the_one_listener()
    {
        // No button is turned off for the wait, so no press is dropped: its own, Switch channel's, and the YouTube row's.
        Assert.DoesNotContain("StreamRun(_btnSignIn,", Setup);
        Assert.DoesNotContain("StreamRun(_btnSwitchChannel,", Setup);
        Assert.Equal(2, Count(Setup, "StreamRun(null, ct => SignInToYouTubeAsync(chooseAccount: false, ct));"));
        Assert.Equal(1, Count(Setup, "StreamRun(null, ct => SignInToYouTubeAsync(chooseAccount: true, ct));"));

        // The press is checked against the waiting sign-in before anything else, and returns without starting one.
        var asked = SignIn.IndexOf("if (SignInPressFor(_signInWait is not null) == SignInPress.AskToStartAgain)", StringComparison.Ordinal);
        var started = SignIn.IndexOf("await auth.SignInAsync(chooseAccount, wait.Token);", StringComparison.Ordinal);
        Assert.True(asked >= 0 && started > asked);
        Assert.True(SignIn.IndexOf("return;", asked, StringComparison.Ordinal) < started);

        // One place starts a sign-in, on its own cancel that a "start again" pulls, and the hold is always let go.
        Assert.Equal(1, Count(Setup, "auth.SignInAsync("));
        Assert.Contains("using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);", SignIn);
        Assert.Contains("catch (OperationCanceledException) when (_signInAgain && !token.IsCancellationRequested)", SignIn);
        var letGo = SignIn.IndexOf("finally", started, StringComparison.Ordinal);
        Assert.True(letGo > started && SignIn.IndexOf("_signInWait = null;", letGo, StringComparison.Ordinal) > letGo, "The hold is let go on every way out.");
    }

    // ---------------------------------------------------------------- #30: the camera preview owns its picture

    [Fact]
    public void Hunt26_30_The_camera_preview_is_given_a_picture_of_its_own_not_one_reading_a_closed_stream()
    {
        var preview = Between(Setup, "private async Task UpdateCameraPreviewAsync(", "private async Task WatchCameraAsync(");

        Assert.Contains("using var decoded = new Bitmap(stream);", preview);
        Assert.Contains("var image = new Bitmap(decoded);", preview);
        Assert.DoesNotContain("var image = new Bitmap(stream);", preview);

        // What it must keep: the still for the graphics editor, the old picture let go, and the hold released.
        Assert.Contains("_cameraStill = bytes;", preview);
        Assert.Contains("old?.Dispose();", preview);
        Assert.Contains("Interlocked.Exchange(ref _previewBusy, 0);", preview);
    }

    [Fact]
    public void Hunt26_30_A_copied_picture_outlives_the_stream_it_was_read_from()
    {
        byte[] png;

        using (var made = new Bitmap(8, 6))
        using (var into = new MemoryStream())
        {
            made.SetPixel(3, 2, Color.FromArgb(255, 10, 200, 30));
            made.Save(into, System.Drawing.Imaging.ImageFormat.Png);
            png = into.ToArray();
        }

        Bitmap image;

        using (var stream = new MemoryStream(png))
        using (var decoded = new Bitmap(stream))
        {
            image = new Bitmap(decoded);
        }

        using (image)
        using (var canvas = new Bitmap(8, 6))
        using (var g = Graphics.FromImage(canvas))
        {
            // Drawn after the stream has gone, as the picture box draws it.
            g.DrawImage(image, 0, 0, 8, 6);
            Assert.Equal(Color.FromArgb(255, 10, 200, 30).ToArgb(), image.GetPixel(3, 2).ToArgb());
        }
    }

    // ---------------------------------------------------------------- reading the source

// --- #16 (the window's half): a stream seen to stop takes Be right back off ---

    [Theory]
    [InlineData(true, false, true, true)]    // the stream stopped with Be right back on
    [InlineData(true, false, false, false)]  // nothing to take off
    [InlineData(true, true, true, false)]    // still streaming: it stays the director's
    [InlineData(false, false, true, false)]  // not the tick it stopped on
    [InlineData(false, true, true, false)]   // a stream starting
    public void Hunt26_16_Be_right_back_comes_off_only_on_the_tick_the_stream_stops(bool was, bool now, bool on, bool off)
    {
        Assert.Equal(off, MainForm.StreamStoppedTakesBeRightBackOff(was, now, on));
    }

    [Fact]
    public void Hunt26_16_The_tick_asks_before_it_forgets_that_obs_was_streaming()
    {
        var asks = Tick.IndexOf("StreamStoppedTakesBeRightBackOff(_wasStreaming, status.Streaming, Flow.BeRightBack)", StringComparison.Ordinal);
        var forgets = Tick.IndexOf("_wasStreaming = status.Streaming;", StringComparison.Ordinal);

        Assert.True(asks >= 0 && forgets > asks, "asked while _wasStreaming still says what OBS was doing");
        Assert.Contains("Flow.SetBeRightBack(false);", Tick[asks..forgets], StringComparison.Ordinal);
    }

    [Fact]
    public void Hunt26_23_The_flow_is_told_whether_the_server_is_running()
    {
        Assert.Contains("ServerRunning = () => _webServer.IsRunning,", Setup, StringComparison.Ordinal);
    }


    private static int Count(string text, string what)
    {
        var count = 0;

        for (var at = text.IndexOf(what, StringComparison.Ordinal); at >= 0; at = text.IndexOf(what, at + what.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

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
