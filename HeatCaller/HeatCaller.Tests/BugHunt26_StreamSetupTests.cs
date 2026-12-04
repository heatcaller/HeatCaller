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

    private static string SignIn => Between(Setup, "private async Task SignInToYouTubeAsync(", "private async Task SignOutOfYouTubeAsync(");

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
        Assert.True(said >= 0 && setUp.IndexOf("await Flow.SetUpObsAsync(askFirst: true, token, mayStopStream: true);", StringComparison.Ordinal) > said); // stream reliability phase 3 added mayStopStream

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
        var fill = Between(Tick, "if (await Flow.FillCameraAsync(obs, ct, pickIfMissing: false) is { } doubt)", "else if (!status.Connected)");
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
        // Bug hunt 27 L15: the call now also asks whether to take the channel (mayTake).
        var started = SignIn.IndexOf("await auth.SignInAsync(chooseAccount, wait.Token, mayTake:", StringComparison.Ordinal);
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

    // The lookback (F3): and only when OBS says it is showing some other scene.

    [Theory]
    [InlineData(true, false, true, "Racing", true)]           // the stream stopped with Be right back on, OBS showing the race
    [InlineData(true, false, true, "Starting soon", true)]
    [InlineData(true, false, true, "Be right back", false)]   // OBS still shows Be right back: it stays on
    [InlineData(true, false, true, null, false)]              // OBS didn't say: nothing proves it is off
    [InlineData(true, false, true, "", false)]
    [InlineData(true, false, false, "Racing", false)]         // nothing to take off
    [InlineData(true, true, true, "Racing", false)]           // still streaming: it stays the director's
    [InlineData(false, false, true, "Racing", false)]         // not the tick it stopped on
    [InlineData(false, true, true, "Racing", false)]          // a stream starting
    public void Hunt26_16_Be_right_back_comes_off_only_for_a_stop_with_obs_showing_another_scene(bool was, bool now, bool on, string? scene, bool off)
    {
        Assert.Equal(off, MainForm.StreamStoppedTakesBeRightBackOff(was, now, on, scene));
    }

    [Fact]
    public void Hunt26_16_Lookback_Be_right_back_kept_through_a_stop_still_goes_back_to_the_race_by_itself()
    {
        // The scene the rule knows is the one Set up OBS makes and Be right back switches to.
        Assert.False(MainForm.StreamStoppedTakesBeRightBackOff(true, false, true, ObsSetupPlan.BeRightBack));

        // Kept on, HeatCaller's own still comes back when the camera moves again; cleared, it never did.
        Assert.True(StreamPageLayout.BackToTheRaceByItself(beRightBackOn: true, heatCallerPutItOn: true, StreamChain.Picture.Moving));
        Assert.False(StreamPageLayout.BackToTheRaceByItself(beRightBackOn: false, heatCallerPutItOn: true, StreamChain.Picture.Moving));
    }

    [Theory]
    [InlineData(true, false, true, true)]    // the stream stopped with Be right back on
    [InlineData(true, false, false, false)]  // nothing to take off: OBS isn't asked
    [InlineData(true, true, true, false)]    // still streaming
    [InlineData(false, false, true, false)]  // not the tick it stopped on
    [InlineData(false, true, true, false)]   // a stream starting
    public void Hunt26_16_Obs_is_asked_its_scene_only_on_the_tick_the_stream_stops_with_be_right_back_on(bool was, bool now, bool on, bool asks)
    {
        Assert.Equal(asks, MainForm.StreamStopAsksObsItsScene(was, now, on));
    }

    [Fact]
    public void Hunt26_16_The_tick_asks_before_it_forgets_that_obs_was_streaming()
    {
        var asks = Tick.IndexOf("if (StreamStopAsksObsItsScene(_wasStreaming, status.Streaming, Flow.BeRightBack))", StringComparison.Ordinal);
        var forgets = Tick.IndexOf("_wasStreaming = status.Streaming;", StringComparison.Ordinal);

        Assert.True(asks >= 0 && forgets > asks, "asked while _wasStreaming still says what OBS was doing");

        // Lookback: OBS is asked what it shows now (not the page's own note, kept only while the page is on screen),
        // off the window's thread, and the flag only comes off through the rule, back on the window's thread.
        var stop = Tick[asks..forgets];
        var scene = stop.IndexOf("var scene = await ProgramSceneAsync(stopped, ct);", StringComparison.Ordinal);
        var posted = stop.IndexOf("StreamPost(() =>", StringComparison.Ordinal);
        var rule = stop.IndexOf("if (StreamStoppedTakesBeRightBackOff(wasStreaming: true, streamingNow: false, Flow.BeRightBack, scene))", StringComparison.Ordinal);
        var off = stop.IndexOf("Flow.SetBeRightBack(false);", StringComparison.Ordinal);

        var background = stop.IndexOf("StreamBackground(async ct =>", StringComparison.Ordinal);

        Assert.True(background >= 0 && scene > background && posted > scene && rule > posted && off > rule);
        Assert.Equal(1, Count(stop, "Flow.SetBeRightBack(false);"));
        Assert.DoesNotContain("_onAirScene", stop);

        var ask = Between(Setup, "private static async Task<string?> ProgramSceneAsync(", "private void AfterResumeTry(");
        Assert.Contains("\"GetCurrentProgramScene\"", ask);
        Assert.Contains("\"currentProgramSceneName\"", ask);
    }

    // --- O5 (lookback): the minute to the next look is only counted from a look that started ---

    [Fact]
    public void Hunt26_Lookback_O5_A_look_that_did_not_start_keeps_its_due_time_so_a_look_soon_is_not_lost()
    {
        var now = new DateTime(2026, 11, 30, 23, 0, 0, DateTimeKind.Utc);

        // Started: the next one is a minute on.
        Assert.Equal(now.AddMinutes(1), MainForm.NextLookAfter(lookStarted: true, now, DateTime.MinValue));

        // Skipped because an OBS chore was still running: "look now" (the earliest time there is) stands, and so does any other due time.
        Assert.Equal(DateTime.MinValue, MainForm.NextLookAfter(lookStarted: false, now, DateTime.MinValue));
        Assert.Equal(now.AddSeconds(-3), MainForm.NextLookAfter(lookStarted: false, now, now.AddSeconds(-3)));

        // The tick takes the next time from whether the chore really started, and the chore says so.
        Assert.Contains("_obsLookNextUtc = NextLookAfter(ObsChore(obs, LookAtObsAsync), now, _obsLookNextUtc);", Tick);
        Assert.DoesNotContain("_obsLookNextUtc = now.AddMinutes(1);", Setup);

        var chore = Between(Setup, "private bool ObsChore(IObsRequests obs, Func<IObsRequests, CancellationToken, Task> chore)", "private async Task LookAtObsAsync(");
        var busy = chore.IndexOf("if (Interlocked.Exchange(ref _obsChoreBusy, 1) == 1)", StringComparison.Ordinal);
        var skipped = chore.IndexOf("return false;", StringComparison.Ordinal);
        var started = chore.IndexOf("return true;", StringComparison.Ordinal);
        Assert.True(busy >= 0 && skipped > busy && started > chore.IndexOf("Task.Run(", StringComparison.Ordinal) && started > skipped);
        Assert.Equal(1, Count(chore, "return false;"));

        // The camera watch shares the one-at-a-time hold and is as it was.
        Assert.Contains("ObsChore(obs, WatchCameraAsync);", Tick);
    }

    // --- P3/O2 (lookback), the window's half: what is missing, in words, for the light ---

    [Fact]
    public void Hunt26_Lookback_P3_The_missing_words_follow_the_look_and_stay_when_obs_did_not_say()
    {
        IReadOnlyList<string> sound = ["HeatCaller's sound in Starting soon", "HeatCaller's sound in Grid", "HeatCaller's sound in Racing"];

        Assert.Equal("HeatCaller's sound", MainForm.MissingWordsAfterLook(ObsSetUpState.PartMissing, sound, before: string.Empty));

        // Whole, not there at all, or not the collection in use: nothing to name.
        Assert.Equal(string.Empty, MainForm.MissingWordsAfterLook(ObsSetUpState.Whole, [], before: "HeatCaller's sound"));
        Assert.Equal(string.Empty, MainForm.MissingWordsAfterLook(ObsSetUpState.NotSetUp, [], before: "HeatCaller's sound"));
        Assert.Equal(string.Empty, MainForm.MissingWordsAfterLook(ObsSetUpState.NotInUse, [], before: "HeatCaller's sound"));

        // OBS didn't say: as it was.
        Assert.Equal("HeatCaller's sound", MainForm.MissingWordsAfterLook(ObsSetUpState.NotKnown, [], before: "HeatCaller's sound"));
        Assert.Equal(string.Empty, MainForm.MissingWordsAfterLook(ObsSetUpState.NotKnown, [], before: string.Empty));
    }

    [Fact]
    public void Hunt26_Lookback_P3_The_missing_parts_are_said_as_a_few_words_for_inside_a_sentence()
    {
        // One part in one scene keeps its scene.
        Assert.Equal("the overlay in Grid", MainForm.MissingInWords(["the overlay in Grid"]));

        // The same part missing from several scenes is said once.
        Assert.Equal("HeatCaller's sound", MainForm.MissingInWords(ObsSetupPlan.AllScenes.Select(s => "HeatCaller's sound in " + s).ToList()));

        // Two and three things, as a person would list them; no full stop.
        Assert.Equal("the Racing scene and the overlay in Grid", MainForm.MissingInWords(["the Racing scene", "the overlay in Grid"]));
        Assert.Equal("the Racing scene, the camera and the overlay in Grid",
            MainForm.MissingInWords(["the Racing scene", "the camera in Grid", "the camera in Result", "the overlay in Grid"]));

        // Past three, the rest are counted.
        Assert.Equal("the Grid scene, the Racing scene, the Result scene and 2 more",
            MainForm.MissingInWords(["the Grid scene", "the Racing scene", "the Result scene", "the Between races scene", "the opening and closing card in Starting soon"]));

        Assert.Equal(string.Empty, MainForm.MissingInWords([]));

        // From a real look: Stream sound ticked after a set-up without it (the lookback's path).
        var scenes = ObsSetupPlan.AllScenes;
        IReadOnlyList<string> has = [ObsSetupPlan.CameraInput, ObsSetupPlan.OverlayInput, ObsSetupPlan.CardInput];
        var items = scenes.ToDictionary(s => s, _ => has);
        var look = new ObsLookResult(HasCollection: true, CollectionCurrent: true, TakesDesktopAudio: false, OverlayUrl: string.Empty)
        {
            Contents = new ObsContents(scenes, items),
        };

        Assert.Equal(ObsSetUpState.Whole, StreamObsLook.SetUpFor(look, streamSound: false));
        Assert.Equal(ObsSetUpState.PartMissing, StreamObsLook.SetUpFor(look, streamSound: true));
        Assert.Equal("HeatCaller's sound",
            MainForm.MissingWordsAfterLook(StreamObsLook.SetUpFor(look, streamSound: true), StreamObsLook.MissingFor(look, streamSound: true), string.Empty));
        Assert.Equal(string.Empty,
            MainForm.MissingWordsAfterLook(StreamObsLook.SetUpFor(look, streamSound: false), StreamObsLook.MissingFor(look, streamSound: false), "HeatCaller's sound"));
    }

    [Fact]
    public void Hunt26_Lookback_P3_The_look_keeps_the_missing_words_in_the_agreed_field()
    {
        Assert.Contains("private volatile string _obsMissingWords = string.Empty;", Setup);

        var kept = Look.IndexOf("_obsMissingWords = MissingWordsAfterLook(", StringComparison.Ordinal);
        Assert.True(kept >= 0);

        var call = Look[kept..Look.IndexOf(';', kept)];
        Assert.Contains("StreamObsLook.SetUpFor(look, _settings.StreamMixEnabled)", call);
        Assert.Contains("StreamObsLook.MissingFor(look, _settings.StreamMixEnabled)", call);
        Assert.Contains("_obsMissingWords)", call);
    }

    // --- O1 (lookback), the window's half: the unasked fill never swaps a camera that isn't plugged in ---

    [Fact]
    public void Hunt26_Lookback_O1_Only_the_ticks_unasked_fill_is_told_not_to_pick_another_camera()
    {
        Assert.Contains("if (await Flow.FillCameraAsync(obs, ct, pickIfMissing: false) is { } doubt)", Tick);
        // 30 Nov 2026 (Asher): a second unasked fill puts the club's camera
        // back when it's plugged in again (CameraTrustTests). It too is told
        // never to pick another camera, and nothing unasked picks.
        Assert.Equal(2, Count(Setup, "pickIfMissing: false"));
        Assert.Equal(0, Count(Setup, "pickIfMissing: true"));

        // Still only once a connection, and never while streaming.
        Assert.Contains("if (obs is not null && status.Connected && !status.Streaming && !_camerasListed && (_obsCollectionCurrent || Flow.SetUpThisRun))", Tick);

        // A press by the director (Find cameras, the Camera box) picks as before.
        var find = Between(Setup, "private async Task FindCamerasAsync(", "private void FillCameraBox(");
        Assert.Contains("CameraPick.Choose(cameras, _settings.StreamCameraDeviceId)", find);
        Assert.DoesNotContain("pickIfMissing", find);
    }

    // --- #4 (lookback): Find cameras never saves a stand-in over the club's camera ---

    [Fact]
    public void Hunt26_Lookback_4_A_stand_in_find_cameras_picked_is_not_saved_over_the_clubs_camera()
    {
        const string club = "elgato-1";
        var webcam = new ObsCamera("Integrated Webcam", "webcam-2", true);
        var unplugged = new List<ObsCamera> { webcam };
        var greyedOut = new List<ObsCamera> { new("Elgato Facecam 4K", club, false), webcam };
        var pluggedIn = new List<ObsCamera> { new("Elgato Facecam 4K", club, true), webcam };

        // Before: HeatCaller's own pick was saved whatever it stood in for.
        Assert.False(MainForm.CameraPickIsSaved(unplugged, club));
        Assert.False(MainForm.CameraPickIsSaved(greyedOut, club));

        // The club's camera is there (or none was ever saved): the pick is saved, as before.
        Assert.True(MainForm.CameraPickIsSaved(pluggedIn, club));
        Assert.True(MainForm.CameraPickIsSaved(unplugged, string.Empty));
        Assert.True(MainForm.CameraPickIsSaved(unplugged, null));

        // A camera the director chooses in the Camera box is always saved.
        Assert.True(MainForm.CameraPickIsSaved(null, club));

        // The words are the flow's own, for the same thing done by Go live.
        Assert.Equal(
            "Your camera (Elgato Facecam 4K) isn't plugged in, or OBS was opened before it was. OBS is showing Integrated Webcam until it's back. "
            + "To keep Integrated Webcam instead, pick it in Camera: in the Camera and OBS row.",
            StreamNightRules.CameraAwayWords("Elgato Facecam 4K", webcam.Name));
    }

    [Fact]
    public void Hunt26_Lookback_4_Find_cameras_puts_its_pick_in_as_its_own_and_the_camera_box_as_the_directors()
    {
        // Find cameras hands over the list it picked from.
        var find = Between(Setup, "private async Task FindCamerasAsync(", "private void FillCameraBox(");
        Assert.Contains("await PutCameraAsync(cameras, token);", find);
        Assert.DoesNotContain("await SetCameraAsync(token);", find);

        // The Camera box is the director's choice.
        Assert.Contains("if (!_streamCardsLoading) StreamRun(null, SetCameraAsync);", Setup);
        Assert.Contains("private Task SetCameraAsync(CancellationToken token) => PutCameraAsync(null, token);", Setup);

        // The save is behind the rule; a stand-in is still put into OBS, and said with the flow's words.
        var put = Between(Setup, "private async Task PutCameraAsync(", "private sealed record CameraItem(");
        var done = put.IndexOf("if (result.Done)", StringComparison.Ordinal);
        var rule = put.IndexOf("if (CameraPickIsSaved(ownPickFrom, _settings.StreamCameraDeviceId))", StringComparison.Ordinal);
        var save = put.IndexOf("_settings.StreamCameraDeviceId = picked.Camera.DeviceId;", StringComparison.Ordinal);
        Assert.True(done >= 0 && rule > done && save > rule, "The camera is saved only after it went into OBS, and only when the rule says so.");
        Assert.Equal(1, Count(put, "_settings.StreamCameraDeviceId = picked.Camera.DeviceId;"));
        Assert.Contains("_obsSays.Text = StreamNightRules.CameraAwayWords(_settings.StreamCameraName, picked.Camera.Name);", put);
        Assert.Contains("ObsSetup.SetCameraAsync(obs, picked.Camera.DeviceId, token)", put);
    }

    // --- #23 (lookback): Local Screens' own address for OBS ---

    [Fact]
    public void Hunt26_Lookback_23_Local_screens_never_gives_localhost_to_an_obs_on_another_pc()
    {
        // OBS on this laptop: localhost, as before.
        Assert.Equal("http://localhost:8080/overlay/auto", WebServerControl.StreamAddressFor(obsElsewhere: false, 8080, forAnotherPc: null, "auto"));

        // OBS on another PC: the address the laptop gives another PC.
        Assert.Equal("http://169.254.20.7:8080/overlay/auto", WebServerControl.StreamAddressFor(obsElsewhere: true, 8080, "http://169.254.20.7:8080/", "auto"));

        // None to give: blank, never localhost.
        Assert.Equal(string.Empty, WebServerControl.StreamAddressFor(obsElsewhere: true, 8080, forAnotherPc: null, "auto"));
        Assert.Equal(string.Empty, WebServerControl.StreamAddressFor(obsElsewhere: true, 8080, forAnotherPc: string.Empty, "auto"));

        var address = Between(Source("WebServerControl.cs"), "private string StreamAddress(string id)", "internal void FillStreamOverlays()");
        Assert.Contains("_server.UrlForAnotherPc(RelaySettingsControl.Obs?.LocalAddress)", address);
        Assert.DoesNotContain("_server.LocalUrl()", address);
    }

    [Fact]
    public void Hunt26_23_The_flow_is_told_whether_the_server_is_running()
    {
        Assert.Contains("ServerRunning = () => _webServer.IsRunning,", Setup, StringComparison.Ordinal);
    }


    [Fact]
    public void Hunt26_Lookback_4_A_stand_in_from_find_cameras_is_told_to_the_flow_so_the_clubs_camera_goes_back()
    {
        var away = Setup.IndexOf("_obsSays.Text = StreamNightRules.CameraAwayWords(_settings.StreamCameraName, picked.Camera.Name);", StringComparison.Ordinal);
        var told = Setup.IndexOf("Flow.NoteStandInCamera(picked.Camera.DeviceId);", StringComparison.Ordinal);

        Assert.True(away >= 0 && told > away && told - away < 400, "told right where the stand-in is said");
        // CHANGED (30 Nov 2026, bug hunt 27 M2): NoteStandInCamera has a body now (it also ends the wait for the club camera's picture).
        Assert.Contains("public void NoteStandInCamera(string? deviceId)", Source("StreamNightFlow.cs"), StringComparison.Ordinal);
        Assert.Contains("_standInCamera = string.IsNullOrEmpty(deviceId) ? null : deviceId;", Source("StreamNightFlow.cs"), StringComparison.Ordinal);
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

    // ---------------------------------------------------------------- merged with the camera watch: the look and the 5-second watch agree

    [Fact]
    public void Hunt26_Merged_The_cord_going_back_in_takes_no_camera_picked_down_with_it()
    {
        // Before: the watch cleared "isn't plugged in" within 5 s, and the look's own flag (set because
        // OBS listed the camera greyed out) said "OBS has no camera picked" for up to a minute more.
        Assert.False(MainForm.CameraMissingAfterWatch(pluggedIn: true, before: true));
        Assert.False(MainForm.CameraMissingAfterWatch(pluggedIn: true, before: false));

        // Not plugged in: the look's flag is the look's to set, and stays as it was.
        Assert.True(MainForm.CameraMissingAfterWatch(pluggedIn: false, before: true));
        Assert.False(MainForm.CameraMissingAfterWatch(pluggedIn: false, before: false));

        var watch = Between(Setup, "private async Task WatchCameraAsync(", "private void LogCameraChanges(");
        Assert.Contains("_cameraSourceEmpty = CameraMissingAfterWatch(pluggedIn, _cameraSourceEmpty);", watch);
    }

    [Fact]
    public void Hunt26_Merged_A_change_of_plug_asks_the_look_to_look_now()
    {
        var now = new DateTime(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);
        var due = now.AddSeconds(40);

        Assert.Equal(DateTime.MinValue, MainForm.LookDueAfterPlug(unpluggedBefore: false, unpluggedNow: true, due));
        Assert.Equal(DateTime.MinValue, MainForm.LookDueAfterPlug(unpluggedBefore: true, unpluggedNow: false, due));
        Assert.Equal(due, MainForm.LookDueAfterPlug(unpluggedBefore: false, unpluggedNow: false, due));
        Assert.Equal(due, MainForm.LookDueAfterPlug(unpluggedBefore: true, unpluggedNow: true, due));

        // A look that can't start yet (the watch itself is still running) keeps the "look now".
        Assert.Equal(DateTime.MinValue, MainForm.NextLookAfter(lookStarted: false, now, MainForm.LookDueAfterPlug(false, true, due)));

        var log = Between(Setup, "private void LogCameraChanges(", "internal static DateTime LookDueAfterPlug(");
        var asked = log.IndexOf("_obsLookNextUtc = LookDueAfterPlug(_cameraLogged.Unplugged, now.Item2, _obsLookNextUtc);", StringComparison.Ordinal);
        Assert.True(asked >= 0 && asked < log.IndexOf("_cameraLogged = now;", StringComparison.Ordinal), "Asked before the new plug state is noted as seen.");
    }

    [Fact]
    public void Hunt26_Merged_Find_cameras_keeps_the_clubs_camera_found_in_another_usb_socket()
    {
        const string old = "Elgato Facecam 4K:\\\\?\\usb#vid_0fd9&pid_0092#6&4d45f09";
        const string moved = "Elgato Facecam 4K:\\\\?\\usb#vid_0fd9&pid_0092#7&1aa2b3c";
        IReadOnlyList<ObsCamera> cameras = [new("Integrated Camera", "Integrated Camera:\\\\?\\usb#vid_04f2", true), new("Elgato Facecam 4K", old, false), new("Elgato Facecam 4K", moved, true)];

        // Before: the exact id was wanted, so the club's own camera was a stand-in and was not saved.
        Assert.True(MainForm.CameraPickIsSaved(cameras, old));
        Assert.False(MainForm.CameraPickIsSaved(cameras.Where(c => c.DeviceId != moved).ToList(), old));

        // And it is the pick, before any other camera.
        var find = Between(Setup, "private async Task FindCamerasAsync(", "private void FillCameraBox(");
        Assert.Contains("ObsSetup.ListedCamera(_settings.StreamCameraDeviceId, cameras) ?? CameraPick.Choose(cameras, _settings.StreamCameraDeviceId)", find);
    }
}
