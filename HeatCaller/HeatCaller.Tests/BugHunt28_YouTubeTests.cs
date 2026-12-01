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
        Assert.Contains("var channelBefore = who?.ChannelId ?? _ytLostChannelId;", SignIn);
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

    private static StreamChain.Status Row(bool lost, bool live, string video) =>
        StreamChain.YouTube(new StreamChain.Input
        {
            NowUtc = Now,
            VideoOn = true,
            Obs = live ? StreamChain.ObsState.Streaming : StreamChain.ObsState.Connected,
            ObsSetUp = true,
            SignedInToYouTube = false,
            YouTubeSignInLost = lost,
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
