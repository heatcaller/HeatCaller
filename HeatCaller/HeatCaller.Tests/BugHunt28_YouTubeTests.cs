namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 28 (30 Nov 2026), YouTube: a sign-in Google drops mid-stream, and
/// Schedule tonight's stream pressed while the stream is going out.
/// </summary>
public sealed class BugHunt28_YouTubeTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);

    private static readonly string Setup = Source("MainForm.StreamSetup.cs");

    private static string SignIn => Between(Setup, "private async Task SignInToYouTubeAsync(", "private async Task SignOutOfYouTubeAsync(");

    // --- The sign-in Google dropped mid-stream: the press goes through ---

    [Fact]
    public void A_sign_in_press_is_not_refused_while_live_once_google_dropped_the_sign_in()
    {
        // Before: busy alone refused it, for up to ten minutes, though the card asked for the press.
        Assert.False(MainForm.SignInPressRefusedFor(youTubeBusy: true, signedIn: false, signInLost: true));

        // Signed in while the stream goes out: changing the channel is still refused.
        Assert.True(MainForm.SignInPressRefusedFor(youTubeBusy: true, signedIn: true, signInLost: false));
        Assert.True(MainForm.SignInPressRefusedFor(youTubeBusy: true, signedIn: false, signInLost: false));

        // Nothing going out: never refused here.
        Assert.False(MainForm.SignInPressRefusedFor(youTubeBusy: false, signedIn: true, signInLost: false));
        Assert.False(MainForm.SignInPressRefusedFor(youTubeBusy: false, signedIn: false, signInLost: true));
    }

    [Fact]
    public void The_lost_channel_is_matched_so_the_same_channel_keeps_tonights_night_and_another_is_refused()
    {
        // The lost channel is passed as the channel before, while tonight's stream goes out.
        Assert.Equal(MainForm.SignInFinish.KeepTonightsNight, MainForm.SignInFinishFor(true, "UC-lost", "UC-lost"));
        Assert.Equal(MainForm.SignInFinish.Refuse, MainForm.SignInFinishFor(true, "UC-lost", "UC-other"));

        // Wired that way: who signed in now, or else the channel Google dropped.
        // CHANGED (bug hunt 28 lookback): the lost channel counts only while tonight's YouTube night is busy.
        Assert.Contains("var channelBefore = ChannelBeforeFor(who?.ChannelId, _ytLostChannelId, YouTubeBusy());", SignIn);
        Assert.Contains("finish = SignInFinishNow(channelBefore, picked.Id);", SignIn);
        Assert.Contains("if (SignInPressRefusedFor(YouTubeBusy(), who is not null, _ytSignInLost))", SignIn);

        // Remembered when it's lost, before the page is signed out.
        var lost = Between(Setup, "private void YouTubeSignInLost(YouTubeAuth from)", "private void TickYouTube()");
        Assert.True(lost.IndexOf("_ytLostChannelId = _ytSignedIn?.ChannelId", StringComparison.Ordinal)
            < lost.IndexOf("_ytSignedIn = null;", StringComparison.Ordinal));

        // Cleared wherever "lost" is cleared.
        Assert.Equal(Count(Setup, "_ytSignInLost = false;"), Count(Setup, "_ytLostChannelId = null;"));
    }

    [Fact]
    public void Signing_the_lost_channel_back_in_says_signed_in_again_not_a_pasted_link()
    {
        Assert.Equal("Signed in again. Tonight's stream carries on to Thunder Valley RC.", MainForm.SignInKeptWords(true, "Thunder Valley RC"));
        Assert.Contains("the link you paste", MainForm.SignInKeptWords(false, "Thunder Valley RC"));
    }

    // --- The YouTube row: not green while live with the sign-in lost ---

    // CHANGED (bug hunt 28 lookback): with tonight's YouTube night on that video unless told otherwise.
    private static StreamChain.Status Row(bool lost, bool live, string video, bool nightOn = true) =>
        StreamChain.YouTube(new StreamChain.Input
        {
            NowUtc = Now,
            VideoOn = true,
            Obs = live ? StreamChain.ObsState.Streaming : StreamChain.ObsState.Connected,
            ObsSetUp = true,
            SignedInToYouTube = false,
            YouTubeSignInLost = lost,
            YouTubeNightOn = nightOn,
            OpenPieceSinceUtc = live ? Now.AddMinutes(-60) : null,
            OpenPieceVideoId = video,
            BroadcastState = string.Empty,
            LinkCheck = StreamChain.VideoCheck.Playable,
        });

    [Fact]
    public void Live_with_a_video_and_the_sign_in_lost_the_row_asks_for_sign_in_not_green()
    {
        var row = Row(lost: true, live: true, video: "abcdefghijk");

        // Before: green "Live, plays on other sites · video abcd…".
        Assert.NotEqual(StreamChain.Light.Green, row.Light);
        Assert.Equal(StreamChain.Light.Amber, row.Light);
        Assert.Equal(StreamChain.Fix.SignInToYouTube, row.Fix);
        Assert.Equal(YouTubeWords.SignInLostWhileLive, row.Words);

        // Not lost: still green.
        Assert.Equal(StreamChain.Light.Green, Row(lost: false, live: true, video: "abcdefghijk").Light);
    }

    [Fact]
    public void Live_through_a_pasted_link_with_no_video_yet_still_asks_for_the_link()
    {
        // Hunt 27 lookback's rule kept.
        var row = Row(lost: true, live: true, video: string.Empty);
        Assert.Equal(StreamChain.Fix.PasteLink, row.Fix);

        // Before going live with no video: Sign in, as hunt 27 made it.
        var before = Row(lost: true, live: false, video: string.Empty);
        Assert.Equal(StreamChain.Fix.SignInToYouTube, before.Fix);
        Assert.Equal(YouTubeWords.SignInLost, before.Words);

        // Not live, with a pasted video phones are playing: left alone.
        Assert.NotEqual(StreamChain.Fix.SignInToYouTube, Row(lost: true, live: false, video: "abcdefghijk").Fix);
    }

    [Fact]
    public void The_card_says_sign_in_again_while_the_stream_goes_out_not_paste_the_link()
    {
        Assert.Equal(YouTubeWords.SignInLostWhileLive, YouTubeWords.SignInLostFor(true));
        Assert.Equal(YouTubeWords.SignInLost, YouTubeWords.SignInLostFor(false));
        Assert.DoesNotContain("paste", YouTubeWords.SignInLostWhileLive, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sign in with YouTube", YouTubeWords.SignInLostWhileLive);
    }

    // --- Schedule tonight's stream while the stream goes out ---

    [Fact]
    public void Schedule_tonights_stream_does_nothing_while_the_stream_goes_out()
    {
        // Before: it said "on the channel as Upcoming" on air, and could put a new broadcast in place of the live one.
        Assert.Equal(MainForm.ScheduleWhileStreaming, MainForm.ScheduleRefusalFor(videoOn: true, youTubeBusy: true));
        Assert.Equal("Turn on Race video first.", MainForm.ScheduleRefusalFor(videoOn: false, youTubeBusy: false));
        Assert.Null(MainForm.ScheduleRefusalFor(videoOn: true, youTubeBusy: false));

        var schedule = Between(Setup, "private async Task ScheduleTonightAsync(", "private bool YouTubeBusy()");
        Assert.True(schedule.IndexOf("ScheduleRefusalFor(_settings.VideoEnabled, YouTubeBusy())", StringComparison.Ordinal)
            < schedule.IndexOf("night.ScheduleAsync(", StringComparison.Ordinal));
    }

    [Fact]
    public void Schedule_tonights_stream_is_hidden_while_the_stream_goes_out()
    {
        Assert.True(MainForm.ScheduleShows(signedIn: true, youTubeBusy: false));
        Assert.False(MainForm.ScheduleShows(signedIn: true, youTubeBusy: true));
        Assert.False(MainForm.ScheduleShows(signedIn: false, youTubeBusy: false));
        Assert.Contains("_btnSchedule.Visible = ScheduleShows(signedIn is not null, YouTubeBusy());", Setup);
    }

    // --- Lookback (30 Nov 2026) ---

    [Fact]
    public void Lookback_Live_through_a_pasted_link_with_the_sign_in_lost_and_no_youtube_night_the_row_stays_green()
    {
        // Before: amber all night, promising a viewer count, chapters and Stop that signing in never brings.
        var row = Row(lost: true, live: true, video: "abcdefghijk", nightOn: false);
        Assert.Equal(StreamChain.Light.Green, row.Light);
        Assert.NotEqual(StreamChain.Fix.SignInToYouTube, row.Fix);
        Assert.NotEqual(YouTubeWords.SignInLostWhileLive, row.Words);

        // With tonight's YouTube night on that video: still asks for Sign in.
        Assert.Equal(YouTubeWords.SignInLostWhileLive, Row(lost: true, live: true, video: "abcdefghijk", nightOn: true).Words);
    }

    [Fact]
    public void Lookback_A_youtube_night_is_on_only_for_a_heatcaller_broadcast_on_the_open_video()
    {
        Assert.True(MainForm.YouTubeNightOnFor(YouTubeNightState.Live, "vid", "vid"));
        Assert.True(MainForm.YouTubeNightOnFor(YouTubeNightState.WaitingForLive, "vid", "vid"));
        Assert.True(MainForm.YouTubeNightOnFor(YouTubeNightState.Preparing, "vid", "vid"));

        // The viewers check fails once Google drops the sign-in: still tonight's to get back onto.
        Assert.True(MainForm.YouTubeNightOnFor(YouTubeNightState.Failed, "vid", "vid"));

        // A pasted link: another video, or no broadcast at all.
        Assert.False(MainForm.YouTubeNightOnFor(YouTubeNightState.Live, "vid", "pasted"));
        Assert.False(MainForm.YouTubeNightOnFor(YouTubeNightState.Failed, null, "pasted"));
        Assert.False(MainForm.YouTubeNightOnFor(YouTubeNightState.Off, null, "pasted"));

        // Made in the afternoon, over, or out of quota: nothing a sign-in goes back onto mid-stream.
        Assert.False(MainForm.YouTubeNightOnFor(YouTubeNightState.Scheduled, "vid", "vid"));
        Assert.False(MainForm.YouTubeNightOnFor(YouTubeNightState.Ended, "vid", "vid"));
        Assert.False(MainForm.YouTubeNightOnFor(YouTubeNightState.QuotaGone, "vid", "vid"));

        // Fed to the row from the stream's input.
        Assert.Contains("YouTubeNightOn = YouTubeNightOnNow(open?.VideoId ?? string.Empty),", Source("MainForm.Stream.cs"));
    }

    [Fact]
    public void Lookback_The_lost_channel_counts_as_channel_before_only_while_a_youtube_night_is_busy()
    {
        // Go live through the paste-the-link path, sign-in lost at start-up: no channel before.
        Assert.Null(MainForm.ChannelBeforeFor(null, "UC-lost", youTubeBusy: false));
        Assert.Equal(MainForm.SignInFinish.KeepTonightsNight, MainForm.SignInFinishFor(true, MainForm.ChannelBeforeFor(null, "UC-lost", false), "UC-other"));
        Assert.Contains("the link you paste", MainForm.SignInKeptWords(MainForm.ChannelBeforeFor(null, "UC-lost", false) is not null, "Club B"));

        // Tonight's YouTube night busy: the lost channel is matched.
        Assert.Equal("UC-lost", MainForm.ChannelBeforeFor(null, "UC-lost", youTubeBusy: true));
        Assert.Equal(MainForm.SignInFinish.Refuse, MainForm.SignInFinishFor(true, MainForm.ChannelBeforeFor(null, "UC-lost", true), "UC-other"));

        // Signed in: always that channel.
        Assert.Equal("UC-A", MainForm.ChannelBeforeFor("UC-A", "UC-lost", youTubeBusy: false));
    }

    [Fact]
    public void Lookback_A_refused_other_channel_after_the_sign_in_was_lost_says_which_channel_to_sign_in_with()
    {
        // Before: "HeatCaller kept the channel it had... press Stop first", with nothing signed in.
        var words = MainForm.SignInRefusedWords("signInWhileStreaming", signInWasLost: true, lostChannelTitle: "Thunder Valley RC");
        Assert.Equal("That sign-in was for a different channel from tonight's stream, so it wasn't used. Sign in again with Thunder Valley RC.", words);
        Assert.DoesNotContain("kept the channel", words, StringComparison.Ordinal);
        Assert.DoesNotContain("Stop", words, StringComparison.Ordinal);

        Assert.Equal(YouTubeWords.SignInLostOtherChannelUnnamed, MainForm.SignInRefusedWords("signInWhileStreaming", true, null));

        // Signed in: the hunt 27 words stand.
        Assert.Equal(YouTubeWords.SignInWhileStreaming, MainForm.SignInRefusedWords("signInWhileStreaming", false, null));
        Assert.Equal(YouTubeWords.For("invalid_grant"), MainForm.SignInRefusedWords("invalid_grant", true, "Club"));

        Assert.Contains("_ytSays.Text = SignInRefusedWords(ex.Reason, signInWasLost, lostChannelTitle);", SignIn);
        Assert.Equal(Count(Setup, "_ytLostChannelId = null;"), Count(Setup, "_ytLostChannelTitle = null;"));
    }

    [Fact]
    public void Lookback_The_card_and_the_row_use_one_while_live_rule()
    {
        Assert.True(StreamChain.SignInLostWhileLiveFor(live: true, "vid", youTubeNightOn: true));

        // Tonight's night failed but the stream is still live: still sign in, not paste the link (the night counts while Failed).
        Assert.True(StreamChain.SignInLostWhileLiveFor(true, "vid", MainForm.YouTubeNightOnFor(YouTubeNightState.Failed, "vid", "vid")));

        // Waiting for YouTube with nothing live: not "the stream still plays".
        Assert.False(StreamChain.SignInLostWhileLiveFor(live: false, "vid", youTubeNightOn: true));
        Assert.False(StreamChain.SignInLostWhileLiveFor(true, string.Empty, true));
        Assert.False(StreamChain.SignInLostWhileLiveFor(true, "vid", false));

        // The same "live" the rows use.
        Assert.True(StreamChain.LiveFor(null, StreamChain.ObsState.Streaming));
        Assert.True(StreamChain.LiveFor(Now, StreamChain.ObsState.Connected));
        Assert.False(StreamChain.LiveFor(null, StreamChain.ObsState.Connected));

        // The card reads it, not YouTubeBusy().
        Assert.Contains("YouTubeWords.SignInLostFor(SignInLostWhileLiveNow())", Setup);
        Assert.DoesNotContain("SignInLostFor(YouTubeBusy())", Setup);
        Assert.Contains("StreamChain.SignInLostWhileLiveFor(", Between(Setup, "private bool SignInLostWhileLiveNow()", "internal static string? ChannelBeforeFor("));
    }

    // --- helpers ---

    private static int Count(string source, string text)
    {
        var count = 0;

        for (var at = source.IndexOf(text, StringComparison.Ordinal); at >= 0; at = source.IndexOf(text, at + text.Length, StringComparison.Ordinal))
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

            throw new DirectoryNotFoundException("Couldn't find the repo root (the folder with check.cmd) above " + AppContext.BaseDirectory);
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
