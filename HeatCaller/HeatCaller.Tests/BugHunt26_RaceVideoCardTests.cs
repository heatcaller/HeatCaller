namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026): the Race video card in the Drivers' phones
/// row. Paste the link opens the row and goes to the right piece's box (#5,
/// #6), and Race video can't be unticked while the stream is going out (#32).
/// </summary>
public sealed class BugHunt26_RaceVideoCardTests
{
    private static readonly DateTime Start = new(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc);

    private static StreamTonight.Piece Piece(int startMinute, int? endMinute, string videoId = "", bool hidden = false, bool test = false) => new()
    {
        StartedUtc = Start.AddMinutes(startMinute),
        EndedUtc = endMinute is { } end ? Start.AddMinutes(end) : null,
        VideoId = videoId,
        Hidden = hidden,
        Test = test,
    };

    // ---------------------------------------------------------------- #6: which link box

    [Fact]
    public void Hunt26_6_No_piece_no_box()
    {
        Assert.Null(RelaySettingsControl.LinkBoxFor([]));
    }

    [Fact]
    public void Hunt26_6_While_live_it_is_the_open_piece()
    {
        // The open piece is the last one, whatever the earlier ones hold.
        Assert.Equal((1, true), RelaySettingsControl.LinkBoxFor([Piece(0, 30), Piece(40, null)]));
        Assert.Equal((1, true), RelaySettingsControl.LinkBoxFor([Piece(0, 30, "aaaaaaaaaaa"), Piece(40, null, "bbbbbbbbbbb")]));
        Assert.Equal((0, true), RelaySettingsControl.LinkBoxFor([Piece(0, null)]));
    }

    [Fact]
    public void Hunt26_6_After_the_night_it_is_the_first_piece_missing_its_link_never_a_good_link()
    {
        // The finding: piece 1 has no link, piece 2 has a good one. The old rule selected piece 2's.
        Assert.Equal((0, true), RelaySettingsControl.LinkBoxFor([Piece(0, 30), Piece(40, 90, "bbbbbbbbbbb")]));

        // The first of several, and a hidden piece without a link is not the one asked for.
        Assert.Equal((1, true), RelaySettingsControl.LinkBoxFor([Piece(0, 30, "aaaaaaaaaaa"), Piece(40, 90), Piece(95, 120)]));
        Assert.Equal((2, true), RelaySettingsControl.LinkBoxFor([Piece(0, 30, "aaaaaaaaaaa"), Piece(40, 90, hidden: true), Piece(95, 120)]));
    }

    [Fact]
    public void Hunt26_6_With_every_link_in_nothing_is_selected_for_typing_over()
    {
        // YouTube's daily allowance gone, not live, every piece linked: the last box, but its good link is not selected.
        Assert.Equal((1, false), RelaySettingsControl.LinkBoxFor([Piece(0, 30, "aaaaaaaaaaa"), Piece(40, 90, "bbbbbbbbbbb")]));
        Assert.Equal((0, false), RelaySettingsControl.LinkBoxFor([Piece(0, 30, hidden: true)]));
    }

    [Fact]
    public void Hunt26_6_Lookback_A_leftover_test_piece_is_never_the_box_chosen()
    {
        // The lookback's path: a failed Test the stream left piece 1 as a test, and the night ran as piece 2.
        // The light counts piece 2 (StillNeedsLink); the box was piece 1's.
        Assert.Equal((1, true), RelaySettingsControl.LinkBoxFor([Piece(0, 5, test: true), Piece(40, 90)]));
        Assert.Equal((2, true), RelaySettingsControl.LinkBoxFor([Piece(0, 5, test: true), Piece(40, 90, "bbbbbbbbbbb"), Piece(95, 120)]));

        // The box chosen is always one the light counts, when it counts any.
        StreamTonight.Piece[] pieces = [Piece(0, 5, test: true), Piece(10, 30, hidden: true), Piece(40, 90), Piece(95, 120)];
        var pick = RelaySettingsControl.LinkBoxFor(pieces);
        Assert.NotNull(pick);
        Assert.True(StreamTonight.StillNeedsLink(pieces[pick!.Value.Index]));

        // A test piece the director carried on as the real stream is real again, and still chosen.
        Assert.Equal((0, true), RelaySettingsControl.LinkBoxFor([Piece(0, 30, test: false), Piece(40, 90, "bbbbbbbbbbb")]));
    }

    // ---------------------------------------------------------------- #5: the row is opened first

    [Fact]
    public void Hunt26_5_Paste_the_link_opens_the_drivers_phones_row_before_the_keyboard_goes_to_the_box()
    {
        var focus = Between(Source("RelaySettingsControl.Video.cs"), "internal bool FocusOpenPieceLink()", "private string ObsWords()");
        var opened = focus.IndexOf("OpenRowFromOutside(StreamPageLayout.Row.Phones)", StringComparison.Ordinal);
        var focused = focus.IndexOf("box.Focus()", StringComparison.Ordinal);

        Assert.True(opened >= 0 && focused > opened);
        Assert.Contains("LinkBoxFor(", focus);
        Assert.Contains("HoldOutsideRowWhile(", focus);
    }

    [Fact]
    public void Hunt26_5_Lookback_The_row_is_held_whether_or_not_the_box_took_the_keyboard_and_by_the_pages_rule()
    {
        var focus = Between(Source("RelaySettingsControl.Video.cs"), "internal bool FocusOpenPieceLink()", "private static string LinkOf(");

        // The hold used to be set only inside "if (box.Focus())": a box that could not take the keyboard left the row borrowed for good.
        Assert.DoesNotContain("if (box.Focus())", focus);
        Assert.Contains("var tookKeyboard = box.Focus();", focus);
        Assert.Contains("new StreamPageControl.BorrowedRowHold(tookKeyboard, DateTime.UtcNow)", focus);

        // And it used to be the card's ContainsFocus alone, false the moment the browser is in front.
        Assert.DoesNotContain("HoldOutsideRowWhile(() => card is { IsDisposed: false } && card.ContainsFocus)", focus);
        Assert.Contains("hold.StillNeeded(", focus);
        Assert.Contains("keyboardElsewhereOnPage: !inCard && onPage.ContainsFocus", focus);
        Assert.Contains("gotWhatItCameFor: linkNow.Length > 0 && linkNow != linkBefore", focus);
    }

    // ---------------------------------------------------------------- #32: Race video can't be turned off under a stream

    [Theory]
    // Unticked with a piece open, or OBS streaming: refused.
    [InlineData(false, true, "streaming", true)]
    [InlineData(false, true, "connected", true)]
    [InlineData(false, true, null, true)]
    [InlineData(false, false, "streaming", true)]
    // Unticked with nothing going out: turned off, as before.
    [InlineData(false, false, "connected", false)]
    [InlineData(false, false, "off", false)]
    [InlineData(false, false, null, false)]
    // Ticking it is never refused.
    [InlineData(true, true, "streaming", false)]
    [InlineData(true, false, null, false)]
    public void Hunt26_32_Race_video_is_not_turned_off_while_the_stream_goes_out(bool ticked, bool pieceOpen, string? obsState, bool refused) =>
        Assert.Equal(refused, RelaySettingsControl.VideoOffRefused(ticked, pieceOpen, obsState));

    [Fact]
    public void Hunt26_32_The_untick_asks_the_rule_before_it_saves_and_says_where_stop_is()
    {
        var card = Between(Source("RelaySettingsControl.Video.cs"), "_chkVideo.CheckedChanged +=", "_chkVideoPublic.Text");
        var asked = card.IndexOf("VideoOffRefused(_chkVideo.Checked, Stream?.Live == true, Obs?.State)", StringComparison.Ordinal);
        var saved = card.IndexOf("_settings.VideoEnabled = _chkVideo.Checked;", StringComparison.Ordinal);

        Assert.True(asked >= 0 && saved > asked);
        Assert.Contains("Stop", RelaySettingsControl.VideoOffRefusedWords);
        Assert.Contains("Stream page", RelaySettingsControl.VideoOffRefusedWords);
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
