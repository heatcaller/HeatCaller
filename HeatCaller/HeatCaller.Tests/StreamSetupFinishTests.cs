namespace HeatCaller.Tests;

/// <summary>
/// The stream setup items the look-back left unbuilt (28 Nov 2026, stream
/// setup plan section 11): tonight's peak viewers in the sponsor report and
/// the closing checklist (S5.17), and the second-laptop sign-in warning
/// (S5.13).
/// </summary>
public class StreamSetupFinishTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Night = new(2026, 11, 28, 21, 0, 0, DateTimeKind.Local);

    // ---- S5.17: peak viewers ----

    [Fact]
    public void The_peak_is_kept_across_broadcast_objects_on_one_night()
    {
        var kept = (NightId: string.Empty, Peak: 0);
        kept = StreamWiring.KeepPeak(kept, "2026-11-28", 37);

        // A new sign-in made a new YouTubeNight, which starts at 0 and then sees 12.
        kept = StreamWiring.KeepPeak(kept, "2026-11-28", 0);
        kept = StreamWiring.KeepPeak(kept, "2026-11-28", 12);

        Assert.Equal(("2026-11-28", 37), kept);
    }

    [Fact]
    public void A_new_race_night_starts_the_peak_again()
    {
        var kept = StreamWiring.KeepPeak(("2026-11-27", 90), "2026-11-28", 5);
        Assert.Equal(("2026-11-28", 5), kept);
    }

    [Fact]
    public void The_peak_is_said_only_signed_in_tonight_and_above_nought()
    {
        Assert.Equal(37, StreamWiring.PeakToSay(true, ("2026-11-28", 37), "2026-11-28"));
        Assert.Null(StreamWiring.PeakToSay(false, ("2026-11-28", 37), "2026-11-28"));
        Assert.Null(StreamWiring.PeakToSay(true, ("2026-11-27", 37), "2026-11-28"));
        Assert.Null(StreamWiring.PeakToSay(true, ("2026-11-28", 0), "2026-11-28"));
    }

    [Fact]
    public void Sponsor_report_says_the_peak_viewers_when_there_is_one()
    {
        var sponsors = new[] { new SponsorBooking { Id = "a", Name = "Ralph's Tavern", Weight = 1, Enabled = true } };

        var with = SponsorReport.ForTheNight(sponsors, null, SponsorPlacement.Everywhere, "Club Night", Night, peakViewers: 37);
        var without = SponsorReport.ForTheNight(sponsors, null, SponsorPlacement.Everywhere, "Club Night", Night);
        var zero = SponsorReport.ForTheNight(sponsors, null, SponsorPlacement.Everywhere, "Club Night", Night, peakViewers: 0);

        Assert.Contains("Peak viewers on the stream: 37", with);
        Assert.DoesNotContain("Peak viewers", without);
        Assert.DoesNotContain("Peak viewers", zero);
        Assert.Equal(without, zero);
    }

    [Fact]
    public void NightClose_note_ends_with_the_peak_viewers_when_known()
    {
        Assert.Equal(" Peak viewers on the stream: 37.", NightClose.ViewersWords(37));
        Assert.Equal(string.Empty, NightClose.ViewersWords(null));
        Assert.Equal(string.Empty, NightClose.ViewersWords(0));
    }

    // ---- S9.4: marking imaging, effect and crowd files Safe to stream ----

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "HeatCallerApp", "Assets");
    private static readonly string Shipped = Path.Combine(Root, "Imaging", "Broadcast", "station id.mp3");
    private static readonly string Jingle = Path.Combine(Path.GetTempPath(), "Club", "Imaging", "our jingle.mp3");
    private static readonly string Crowd = Path.Combine(Path.GetTempPath(), "Club", "crowd.wav");

    [Fact]
    public void Safe_to_stream_marks_the_clubs_file_and_a_second_press_unmarks_it()
    {
        var (marked, safe) = StreamFiles.Toggle(null, [Jingle], Root);
        Assert.True(safe);
        Assert.True(StreamFiles.IsSafe(Jingle, Root, marked));
        Assert.Equal("Yes", StreamFiles.Column(Jingle, Root, marked));

        var (unmarked, safeAgain) = StreamFiles.Toggle(marked, [Jingle.ToUpperInvariant()], Root);
        Assert.False(safeAgain);
        Assert.Empty(unmarked);
        Assert.Equal("No", StreamFiles.Column(Jingle, Root, unmarked));
    }

    [Fact]
    public void Safe_to_stream_leaves_HeatCallers_own_files_and_other_marks_alone()
    {
        var (marks, safe) = StreamFiles.Toggle([Crowd], [Shipped, null, " "], Root);
        Assert.Null(safe);
        Assert.Equal([Crowd], marks);

        var (both, on) = StreamFiles.Toggle([Crowd], [Jingle, Shipped], Root);
        Assert.True(on);
        Assert.Equal(2, both.Count);
        Assert.DoesNotContain(both, m => m.Contains("Assets"));

        // One already marked, one not: the press marks them both rather than flipping each.
        var (agree, to) = StreamFiles.Toggle([Crowd], [Crowd, Jingle], Root);
        Assert.True(to);
        Assert.True(StreamFiles.IsSafe(Crowd, Root, agree) && StreamFiles.IsSafe(Jingle, Root, agree));
        Assert.Equal(2, agree.Count);
    }

    [Fact]
    public void Safe_to_stream_columns_and_captions_say_yes_for_HeatCallers_own_and_no_file()
    {
        Assert.Equal("Yes", StreamFiles.Column(Shipped, Root, null));
        Assert.Equal("Yes", StreamFiles.Column(string.Empty, Root, null));
        Assert.Equal("No", StreamFiles.Column(Crowd, Root, null));
        Assert.True(StreamFiles.IsTheClubs(Crowd, Root));
        Assert.False(StreamFiles.IsTheClubs(Shipped, Root));
        Assert.False(StreamFiles.IsTheClubs("", Root));
        Assert.StartsWith("Stream: ", StreamFiles.WidestCaption);
    }

    [Fact]
    public void Safe_to_stream_mark_goes_with_a_replaced_or_removed_file()
    {
        // The opener is copied in as opener.mp3 each time: a Yes for the old song mustn't pass to the new one.
        var opener = Path.Combine(Path.GetTempPath(), "Club", "ShowMusic", "opener.mp3");
        var marks = StreamFiles.Without([opener.ToUpperInvariant(), Crowd], [opener, null]);

        Assert.Equal([Crowd], marks);
        Assert.False(StreamFiles.IsSafe(opener, Root, marks));
        Assert.Equal(2, StreamFiles.Without([opener, Crowd], [Jingle]).Count);
    }

    [Fact]
    public void Safe_to_stream_words_say_what_the_press_did()
    {
        Assert.Equal("Marked safe to stream - it goes on the stream's sound.", StreamFiles.ToggledWords(1, true));
        Assert.Equal("Marked not safe to stream - it plays in the room only.", StreamFiles.ToggledWords(1, false));
        Assert.Equal("2 files marked safe to stream.", StreamFiles.ToggledWords(2, true));
        Assert.StartsWith("HeatCaller's own sounds always go on the stream", StreamFiles.ToggledWords(0, null));
    }

    // ---- S11.4: what viewers see ----

    private static StreamTonight.Piece Piece(string video, bool open = false) =>
        new() { StartedUtc = Now, EndedUtc = open ? null : Now.AddHours(1), VideoId = video };

    [Fact]
    public void What_viewers_see_shows_the_open_piece_then_YouTubes_then_the_latest()
    {
        Assert.Equal("bbbbbbbbbbb", StreamWiring.TonightsVideoId([Piece("aaaaaaaaaaa"), Piece("bbbbbbbbbbb", open: true)], "ccccccccccc"));
        Assert.Equal("ccccccccccc", StreamWiring.TonightsVideoId([Piece("aaaaaaaaaaa")], "ccccccccccc"));
        Assert.Equal("aaaaaaaaaaa", StreamWiring.TonightsVideoId([Piece("aaaaaaaaaaa"), Piece("", open: true)], null));
        Assert.Null(StreamWiring.TonightsVideoId([], null));
        Assert.Null(StreamWiring.TonightsVideoId(null, ""));
    }

    [Fact]
    public void What_viewers_see_is_youtubes_muted_privacy_player_on_the_laptops_own_page()
    {
        Assert.Equal("https://www.youtube-nocookie.com/embed/z1VDKrXxHw8?autoplay=1&mute=1&playsinline=1", StreamWiring.ViewersEmbedUrl("z1VDKrXxHw8"));
        Assert.Equal("http://localhost:8080/stream/viewers?v=z1VDKrXxHw8", StreamWiring.ViewersPageAddress("http://localhost:8080/", "z1VDKrXxHw8"));
        Assert.Equal("https://www.youtube.com/watch?v=z1VDKrXxHw8", StreamWiring.WatchUrl("z1VDKrXxHw8"));

        // The server off, or no video: no page, and the browser is used instead.
        Assert.Null(StreamWiring.ViewersPageAddress(null, "z1VDKrXxHw8"));
        Assert.Null(StreamWiring.ViewersPageAddress("http://localhost:8080/", null));

        var page = StreamWiring.ViewersPageHtml("z1VDKrXxHw8")!;
        Assert.Contains("src=\"https://www.youtube-nocookie.com/embed/z1VDKrXxHw8?autoplay=1&amp;mute=1&amp;playsinline=1\"", page);
        Assert.Contains("referrerpolicy=\"strict-origin-when-cross-origin\"", page);
        Assert.DoesNotContain("<script", page);
        Assert.Contains("frame-src https://www.youtube-nocookie.com", StreamWiring.ViewersPagePolicy);
        Assert.StartsWith("default-src 'none'", StreamWiring.ViewersPagePolicy);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("z1VDKrXxHw8\"><script>")]
    [InlineData("https://www.youtube.com/watch?v=z1VDKrXxHw8")]
    [InlineData("../../etc/passwd")]
    public void What_viewers_see_frames_nothing_but_a_video_id(string? asked)
    {
        Assert.Null(StreamWiring.ViewersPageHtml(asked));
        Assert.Null(StreamWiring.ViewersEmbedUrl(asked));
    }

    // ---- S5.13: a sign-in made on another laptop ----

    [Fact]
    public void The_card_warns_when_the_saved_sign_in_names_another_laptop()
    {
        var other = new YouTubeSignedIn("UC1", "Thunder Valley RC", "", "TIMING-PC", Now);

        Assert.Equal(
            "Signed in as Thunder Valley RC on TIMING-PC. " + YouTubeWords.OtherLaptopMaySignOut,
            StreamWiring.SignInWords(other, null, "STANDBY-PC"));
        Assert.Equal(
            "Signed in as Thunder Valley RC on TIMING-PC.",
            StreamWiring.SignInWords(other, null, "timing-pc"));
    }

    [Fact]
    public void Sign_in_warns_before_replacing_another_laptops_sign_in()
    {
        var other = new YouTubeSignedIn("UC1", "Thunder Valley RC", "", "TIMING-PC", Now);
        var mine = other with { Laptop = "STANDBY-PC" };

        Assert.Equal(YouTubeWords.OtherLaptopMaySignOut + " ", StreamWiring.SignInNote(other, "STANDBY-PC"));
        Assert.Equal(string.Empty, StreamWiring.SignInNote(mine, "STANDBY-PC"));
        Assert.Equal(YouTubeWords.UseClubChannel + " ", StreamWiring.SignInNote(null, "STANDBY-PC"));
    }
}
