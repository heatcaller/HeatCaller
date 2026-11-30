namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026), tonight's stream pieces.
/// #11: since the pieces became the race night's (6am to 6am), a piece that
/// began before 6am and ended after it was "an earlier night's" the moment it
/// ended: the relay never heard its end, and OBS stopping and starting again
/// after 6am wiped the night. Such a piece now stays tonight's for half an hour
/// after it ended, and the document is built before the night is let go.
/// #7: the piece a failed Test the stream leaves behind no longer counts as
/// "a piece of tonight's stream with no YouTube link".
/// Every time here is built as local time: the race night is on this laptop's clock.
/// </summary>
public sealed class BugHunt26_StreamTonightTests
{
    private const string Video = "A_JSVfrQYyM";

    private static DateTime Local(int day, int hour, int minute = 0, int second = 0) =>
        new DateTime(2026, 11, day, hour, minute, second, DateTimeKind.Local).ToUniversalTime();

    // ---------------------------------------------------------------- #11

    [Fact]
    public void BugHunt26_11_A_piece_that_began_before_6am_and_ended_after_it_is_still_tonights_and_its_end_is_in_the_document()
    {
        var stream = new StreamTonight();
        stream.Started(Local(30, 5, 0));
        stream.Stopped(Local(30, 7, 0));

        Assert.False(StreamTonight.EarlierNights(stream.Pieces[0], Local(30, 7, 1)));

        stream.ForgetEarlierNight(Local(30, 7, 1));

        var piece = Assert.Single(stream.Pieces);
        Assert.Equal(Local(30, 7, 0), piece.EndedUtc);

        var ended = Local(30, 7, 0).ToString("o", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains($"\"endedUtc\":\"{ended}\"", stream.Document(new AppSettings { VideoEnabled = true }, Array.Empty<string>()));
    }

    [Fact]
    public void BugHunt26_11_It_is_let_go_once_the_grace_is_over()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), StreamTonight.EndedGrace);

        var stream = new StreamTonight();
        stream.Started(Local(30, 5, 0));
        stream.Stopped(Local(30, 7, 0));

        stream.ForgetEarlierNight(Local(30, 7, 29));
        Assert.Single(stream.Pieces);

        stream.ForgetEarlierNight(Local(30, 7, 30));
        Assert.Empty(stream.Pieces);
    }

    [Fact]
    public void BugHunt26_11_A_piece_left_open_overnight_and_closed_in_the_morning_does_not_hold_yesterdays_night_for_that_evenings_stream()
    {
        // Saturday: ten pieces, the last left open when the lid was closed.
        var stream = new StreamTonight();

        for (var i = 0; i < 9; i++)
        {
            stream.Started(Local(28, 14 + i / 2, i % 2 * 30));
            stream.Stopped(Local(28, 14 + i / 2, i % 2 * 30 + 20));
        }

        stream.Started(Local(28, 20, 0));
        Assert.Equal(10, stream.Pieces.Count);

        // Sunday morning the laptop opens and OBS says it isn't streaming.
        stream.ObsSays(streaming: false, null, Local(29, 9, 0));
        Assert.Equal(Local(29, 9, 0), stream.Pieces[^1].EndedUtc);
        Assert.Equal(10, stream.PiecesTonight(Local(29, 9, 10)).Count);
        Assert.Empty(stream.PiecesTonight(Local(29, 9, 30)));

        // Sunday evening's stream is its own night, with its own piece and link.
        stream.Started(Local(29, 18, 0));
        stream.FromYouTube(Video, Local(29, 18, 0), Local(29, 18, 1));

        var sunday = Assert.Single(stream.Pieces);
        Assert.Equal(Local(29, 18, 0), sunday.StartedUtc);
        Assert.Equal(Video, sunday.VideoId);
        Assert.Null(sunday.EndedUtc);
    }

    [Fact]
    public void BugHunt26_11_A_piece_stopped_just_before_6am_can_still_join_back_just_after_it()
    {
        var stream = new StreamTonight();
        stream.FromYouTube(Video, Local(30, 2, 0), Local(30, 2, 1));
        stream.Stopped(Local(30, 5, 59, 50));
        stream.Started(Local(30, 6, 0, 10));

        Assert.Equal(2, stream.Pieces.Count);
        Assert.True(stream.JoinBackOnto(Video));
    }

    [Fact]
    public void BugHunt26_11_Obs_stopping_and_starting_after_6am_keeps_the_night_and_joins_back_onto_its_broadcast()
    {
        var stream = new StreamTonight();
        stream.FromYouTube(Video, Local(30, 5, 0), Local(30, 5, 1));
        stream.SetRaceHidden("0123456789abcdef0123456789abcdef", hidden: true);
        stream.SetPieceTest(0, true);
        stream.SetPieceTest(0, false);
        var token = stream.TestToken;
        Assert.NotEqual(string.Empty, token);

        stream.Stopped(Local(30, 6, 30));
        stream.Started(Local(30, 6, 30, 20));

        // The night's pieces, hidden races and test link are all still here.
        Assert.Equal(2, stream.Pieces.Count);
        Assert.Single(stream.HiddenRaces);
        Assert.Equal(token, stream.TestToken);

        Assert.True(stream.JoinBackOnto(Video));
        var piece = Assert.Single(stream.Pieces);
        Assert.Equal(Video, piece.VideoId);
        Assert.Equal(Local(30, 5, 0), piece.StartedUtc);
        Assert.Null(piece.EndedUtc);
    }

    [Fact]
    public void BugHunt26_11_What_obs_says_on_reconnecting_after_6am_keeps_the_night_too()
    {
        var stream = new StreamTonight();
        stream.FromYouTube(Video, Local(30, 5, 0), Local(30, 5, 1));

        // OBS's stream dropped and came back while the link was away.
        stream.ObsSays(streaming: true, Local(30, 6, 30, 20), Local(30, 6, 30, 25));

        Assert.Equal(2, stream.Pieces.Count);
        Assert.Equal(Video, stream.Pieces[0].VideoId);
        Assert.Equal(Local(30, 6, 30, 20), stream.Pieces[0].EndedUtc);
        Assert.Null(stream.Pieces[1].EndedUtc);
    }

    [Fact]
    public void BugHunt26_11_Yesterdays_ended_pieces_still_go_and_a_piece_left_open_20_hours_still_goes()
    {
        var ended = new StreamTonight.Piece { StartedUtc = Local(29, 17, 30), EndedUtc = Local(29, 23, 0) };
        Assert.False(StreamTonight.EarlierNights(ended, Local(30, 5, 59)));
        Assert.True(StreamTonight.EarlierNights(ended, Local(30, 6, 1)));

        // Ended after midnight but before 6am: still last night's, gone at 6am.
        var late = new StreamTonight.Piece { StartedUtc = Local(29, 20, 0), EndedUtc = Local(30, 1, 0) };
        Assert.True(StreamTonight.EarlierNights(late, Local(30, 12, 31)));

        var open = new StreamTonight.Piece { StartedUtc = Local(30, 5, 0) };
        Assert.False(StreamTonight.EarlierNights(open, Local(30, 7, 0)));
        Assert.True(StreamTonight.EarlierNights(open, Local(30, 7, 0).AddDays(1)));
    }

    [Fact]
    public void BugHunt26_11_The_closing_checklist_looks_at_tonights_pieces_without_letting_a_night_go()
    {
        var stream = new StreamTonight();
        stream.Started(Local(29, 17, 30));
        stream.Stopped(Local(29, 17, 38));
        var version = stream.Version;

        Assert.Single(stream.PiecesTonight(Local(29, 23, 0)));
        Assert.Empty(stream.PiecesTonight(Local(30, 12, 0)));

        // Only looked at: the night is still held for the document to send.
        Assert.Single(stream.Pieces);
        Assert.Equal(version, stream.Version);

        // A night that ran past 6am is one night: its evening piece still shows.
        var long_ = new StreamTonight();
        long_.Started(Local(29, 20, 0));
        long_.Stopped(Local(29, 23, 0));
        long_.Started(Local(30, 5, 0));
        long_.Stopped(Local(30, 7, 0));
        Assert.Equal(2, long_.PiecesTonight(Local(30, 7, 5)).Count);
    }

    [Fact]
    public void BugHunt26_11_The_document_is_built_before_the_night_is_let_go()
    {
        var source = Source("MainForm.Video.cs");

        var document = Between(source, "private string StreamDocument()", "private NightClose.VideoLeft? VideoLeftTonight()");
        var built = document.IndexOf("stream.Document(_settings, JuniorRacesToday())", StringComparison.Ordinal);
        var letGo = document.IndexOf("stream.ForgetEarlierNight(", StringComparison.Ordinal);
        Assert.True(built >= 0, "StreamDocument no longer builds the document from the stream.");
        Assert.True(letGo > built, "The night must be let go after the document is built, so the last piece's end is sent.");

        var checklist = Between(source, "private NightClose.VideoLeft? VideoLeftTonight()", "VideoRacesTonight()");
        // The checklist only looks; it lets go itself only when nothing is ever sent.
        var forget = checklist.IndexOf("ForgetEarlierNight(", StringComparison.Ordinal);
        var publishingOff = checklist.IndexOf("if (!_settings.RelayEnabled)", StringComparison.Ordinal);
        Assert.True(publishingOff >= 0 && forget > publishingOff, "The closing checklist must not let a night go while publishing is on.");
        Assert.Equal(forget, checklist.LastIndexOf("ForgetEarlierNight(", StringComparison.Ordinal));
        Assert.Contains("PiecesTonight(DateTime.UtcNow)", checklist);
    }

    // ------------------------------------------------- #11, the lookback
    // F1: the half hour for sending the end also let a NEW stream join
    // yesterday's night. F2: it was counted from the piece's end time, even
    // when the end was only heard of hours later.

    [Fact]
    public void BugHunt26_11_Lookback_Obs_stopped_at_610_and_started_at_612_in_the_same_broadcast_still_joins_back()
    {
        var stream = new StreamTonight();
        stream.FromYouTube(Video, Local(29, 19, 0), Local(29, 19, 1));
        stream.SetRaceHidden("0123456789abcdef0123456789abcdef", hidden: true);

        stream.Stopped(Local(30, 6, 10));
        stream.ForgetEarlierNight(Local(30, 6, 10, 2), documentBuilt: true);
        Assert.False(StreamTonight.StartsItsOwnNight(stream.Pieces, Local(30, 6, 12)));

        stream.Started(Local(30, 6, 12));
        stream.ForgetEarlierNight(Local(30, 6, 12, 2), documentBuilt: true);

        Assert.Equal(2, stream.Pieces.Count);
        Assert.Single(stream.HiddenRaces);

        Assert.True(stream.JoinBackOnto(Video));
        var piece = Assert.Single(stream.Pieces);
        Assert.Equal(Video, piece.VideoId);
        Assert.Equal(Local(29, 19, 0), piece.StartedUtc);
        Assert.Null(piece.EndedUtc);
    }

    [Fact]
    public void BugHunt26_11_Lookback_A_piece_left_open_overnight_and_closed_at_9_does_not_take_the_910_stream_into_yesterdays_ten_pieces()
    {
        // Saturday: ten pieces, the last left open when the lid was closed.
        var stream = new StreamTonight();

        for (var i = 0; i < 9; i++)
        {
            stream.Started(Local(28, 14 + i / 2, i % 2 * 30));
            stream.Stopped(Local(28, 14 + i / 2, i % 2 * 30 + 20));
        }

        stream.Started(Local(28, 20, 0));
        Assert.Equal(10, stream.Pieces.Count);

        // Sunday 9:00: the lid opens, OBS says it isn't streaming, and the
        // end goes to the relay with Saturday's ten pieces still held.
        stream.ObsSays(streaming: false, null, Local(29, 9, 0));
        stream.ForgetEarlierNight(Local(29, 9, 0, 2), documentBuilt: true);
        Assert.Equal(10, stream.Pieces.Count);
        Assert.Equal(Local(29, 9, 0), stream.Pieces[^1].EndedUtc);

        // Sunday 9:10: a night of its own, with its own piece and its own link.
        Assert.True(StreamTonight.StartsItsOwnNight(stream.Pieces, Local(29, 9, 10)));
        stream.Started(Local(29, 9, 10));
        stream.FromYouTube(Video, Local(29, 9, 10), Local(29, 9, 11));

        var sunday = Assert.Single(stream.Pieces);
        Assert.Equal(Local(29, 9, 10), sunday.StartedUtc);
        Assert.Equal(Video, sunday.VideoId);
        Assert.Null(sunday.EndedUtc);

        // And it stays Sunday's all day: nothing of Saturday's came back.
        stream.ForgetEarlierNight(Local(29, 9, 11), documentBuilt: true);
        Assert.Single(stream.PiecesTonight(Local(29, 18, 0)));
    }

    [Fact]
    public void BugHunt26_11_Lookback_Stream_stopped_then_Stream_went_live_the_next_morning_is_a_night_of_its_own()
    {
        // Saturday's piece was never closed; on Sunday morning the director
        // presses "Stream stopped", sets up, and presses "Stream went live".
        var stream = new StreamTonight();
        stream.Started(Local(28, 20, 0));
        stream.SetRaceHidden("0123456789abcdef0123456789abcdef", hidden: true);

        stream.Stopped(Local(29, 9, 0));
        stream.Started(Local(29, 9, 6));

        var sunday = Assert.Single(stream.Pieces);
        Assert.Equal(Local(29, 9, 6), sunday.StartedUtc);
        Assert.Null(sunday.EndedUtc);
        Assert.Empty(stream.HiddenRaces);
    }

    [Fact]
    public void BugHunt26_11_Lookback_A_new_piece_joins_an_earlier_nights_pieces_only_inside_five_minutes_of_the_last_end()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), StreamTonight.JoinWindow);
        Assert.True(StreamTonight.JoinWindow < StreamTonight.EndedGrace);

        var pieces = new List<StreamTonight.Piece>
        {
            new() { StartedUtc = Local(29, 19, 0), EndedUtc = Local(29, 22, 0) },
            new() { StartedUtc = Local(30, 5, 0), EndedUtc = Local(30, 9, 0) },
        };

        Assert.False(StreamTonight.StartsItsOwnNight(pieces, Local(30, 9, 4, 59)));
        Assert.True(StreamTonight.StartsItsOwnNight(pieces, Local(30, 9, 5)));
        Assert.True(StreamTonight.StartsItsOwnNight(pieces, Local(30, 9, 29)));

        // OBS's own account of a drop ends one piece and starts the next at
        // one moment, and YouTube's start can be a little before the end.
        Assert.False(StreamTonight.StartsItsOwnNight(pieces, Local(30, 9, 0)));
        Assert.False(StreamTonight.StartsItsOwnNight(pieces, Local(30, 8, 59)));

        // Nothing held, a piece of tonight's among them, or one still open
        // inside 20 hours: never a night of its own.
        Assert.False(StreamTonight.StartsItsOwnNight(new List<StreamTonight.Piece>(), Local(30, 12, 0)));

        pieces.Add(new StreamTonight.Piece { StartedUtc = Local(30, 10, 0), EndedUtc = Local(30, 11, 0) });
        Assert.False(StreamTonight.StartsItsOwnNight(pieces, Local(30, 12, 0)));

        var open = new List<StreamTonight.Piece> { new() { StartedUtc = Local(29, 20, 0) } };
        Assert.False(StreamTonight.StartsItsOwnNight(open, Local(30, 9, 0)));
        Assert.True(StreamTonight.StartsItsOwnNight(open, Local(30, 16, 0)));
    }

    [Fact]
    public void BugHunt26_11_Lookback_An_end_recorded_hours_after_it_happened_is_held_half_an_hour_from_when_it_was_recorded()
    {
        // The piece began before 6am. At 9:00 YouTube says its broadcast
        // ended at 5:30, and the document with that end is built then.
        var stream = new StreamTonight();
        stream.FromYouTube(Video, Local(30, 5, 0), Local(30, 5, 1));
        stream.ForgetEarlierNight(Local(30, 5, 1), documentBuilt: true);
        stream.Stopped(Local(30, 5, 30));

        // Counted from the end time alone the half hour is over already.
        Assert.True(StreamTonight.EarlierNights(stream.Pieces[0], Local(30, 9, 0)));
        Assert.False(StreamTonight.EarlierNights(stream.Pieces[0], Local(30, 9, 0), Local(30, 9, 0)));

        var version = stream.Version;
        stream.ForgetEarlierNight(Local(30, 9, 0), documentBuilt: true);

        var piece = Assert.Single(stream.Pieces);
        Assert.Equal(Local(30, 5, 30), piece.EndedUtc);

        // Noting the time is not a change: nothing is sent again for it.
        Assert.Equal(version, stream.Version);

        // Every later send (each 30 seconds, and the resend each ten minutes)
        // builds the document again; that must not start the half hour again.
        stream.ForgetEarlierNight(Local(30, 9, 10), documentBuilt: true);
        stream.ForgetEarlierNight(Local(30, 9, 20), documentBuilt: true);
        Assert.Single(stream.PiecesTonight(Local(30, 9, 29)));
        stream.ForgetEarlierNight(Local(30, 9, 29), documentBuilt: true);
        Assert.Single(stream.Pieces);

        Assert.Empty(stream.PiecesTonight(Local(30, 9, 30)));
        stream.ForgetEarlierNight(Local(30, 9, 30), documentBuilt: true);
        Assert.Empty(stream.Pieces);
        Assert.Equal(version + 1, stream.Version);
    }

    [Fact]
    public void BugHunt26_11_Lookback_Without_a_document_built_the_half_hour_is_still_counted_from_the_end()
    {
        // The closing checklist with publishing off, and every older test:
        // nothing is being sent, so there is nothing to hold the night for.
        var stream = new StreamTonight();
        stream.Started(Local(30, 5, 0));
        stream.Stopped(Local(30, 5, 30));

        stream.ForgetEarlierNight(Local(30, 9, 0));
        Assert.Empty(stream.Pieces);
    }

    [Fact]
    public void BugHunt26_11_Lookback_A_late_recorded_end_is_still_held_after_a_restart_and_a_file_from_before_reads_as_it_did()
    {
        var path = Path.Combine(Path.GetTempPath(), "hc-stream-recorded-" + Guid.NewGuid().ToString("N")[..8] + ".json");

        try
        {
            var stream = new StreamTonight(path, Local(30, 5, 0));
            stream.Started(Local(30, 5, 0));
            stream.Stopped(Local(30, 5, 30));
            stream.ForgetEarlierNight(Local(30, 9, 0), documentBuilt: true);
            Assert.Single(stream.Pieces);

            // HeatCaller closed and opened again at 9:10: what was waiting to
            // be sent is gone, so the night must still be here to send again.
            var reopened = new StreamTonight(path, Local(30, 9, 10));
            Assert.Equal(Local(30, 5, 30), Assert.Single(reopened.Pieces).EndedUtc);

            // Opening it is not a change, so the half hour is not started again.
            reopened.ForgetEarlierNight(Local(30, 9, 10), documentBuilt: true);
            reopened.ForgetEarlierNight(Local(30, 9, 30), documentBuilt: true);
            Assert.Empty(reopened.Pieces);
            Assert.Empty(new StreamTonight(path, Local(30, 9, 31)).Pieces);

            // A file written before this: counted from the end, as it was.
            File.WriteAllText(path, $$"""
                {"pieces":[{"started":"{{Local(30, 5, 0):O}}","ended":"{{Local(30, 5, 30):O}}","videoId":"{{Video}}"}],"hidden":[]}
                """);
            Assert.Single(new StreamTonight(path, Local(30, 5, 59)).Pieces);
            Assert.Empty(new StreamTonight(path, Local(30, 9, 0)).Pieces);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BugHunt26_11_Lookback_A_late_recorded_end_does_not_let_a_new_stream_join_that_night()
    {
        // Held until 9:30 so the end is sent; but the broadcast ended at
        // 5:30, so a stream at 9:02 is not that broadcast carrying on.
        var stream = new StreamTonight();
        stream.FromYouTube(Video, Local(30, 5, 0), Local(30, 5, 1));
        stream.Stopped(Local(30, 5, 30));
        stream.ForgetEarlierNight(Local(30, 9, 0), documentBuilt: true);
        Assert.Single(stream.Pieces);

        stream.Started(Local(30, 9, 2));

        var piece = Assert.Single(stream.Pieces);
        Assert.Equal(Local(30, 9, 2), piece.StartedUtc);
        Assert.Equal(string.Empty, piece.VideoId);
        Assert.False(stream.JoinBackOnto(Video));
    }

    [Fact]
    public void BugHunt26_11_Lookback_The_document_says_it_was_built_when_the_night_is_let_go()
    {
        var document = Between(Source("MainForm.Video.cs"), "private string StreamDocument()", "private NightClose.VideoLeft? VideoLeftTonight()");
        Assert.Contains("stream.ForgetEarlierNight(DateTime.UtcNow, documentBuilt: true);", document);

        // The time comes from the caller: StreamTonight never reads the clock
        // to note a change, or every test on a made-up clock would depend on
        // the day it is run.
        var noted = Between(Source("StreamTonight.cs"), "public void ForgetEarlierNight(DateTime nowUtc, bool documentBuilt)", "public DateTime JuniorsSinceUtc(");
        Assert.Contains("_saved.ChangedUtc = nowUtc;", noted);
        Assert.DoesNotContain("DateTime.UtcNow", noted);
    }

    // ---------------------------------------------------------------- #7

    [Fact]
    public void BugHunt26_7_An_ended_piece_with_no_link_needs_one_unless_it_is_hidden_or_the_directors_test()
    {
        var ended = new StreamTonight.Piece { StartedUtc = Local(30, 19, 0), EndedUtc = Local(30, 20, 0) };
        Assert.True(StreamTonight.StillNeedsLink(ended));

        Assert.False(StreamTonight.StillNeedsLink(new StreamTonight.Piece { StartedUtc = ended.StartedUtc, EndedUtc = ended.EndedUtc, Test = true }));
        Assert.False(StreamTonight.StillNeedsLink(new StreamTonight.Piece { StartedUtc = ended.StartedUtc, EndedUtc = ended.EndedUtc, Hidden = true }));
        Assert.False(StreamTonight.StillNeedsLink(new StreamTonight.Piece { StartedUtc = ended.StartedUtc, EndedUtc = ended.EndedUtc, VideoId = Video }));
        Assert.False(StreamTonight.StillNeedsLink(new StreamTonight.Piece { StartedUtc = ended.StartedUtc }));
    }

    [Fact]
    public void BugHunt26_7_A_test_piece_carried_on_as_the_real_stream_still_counts()
    {
        var stream = new StreamTonight();
        stream.Started(Local(30, 19, 0));
        stream.SetPieceTest(0, true);
        stream.SetPieceTest(0, false);
        stream.Stopped(Local(30, 21, 0));

        Assert.True(StreamTonight.StillNeedsLink(stream.Pieces[0]));
        Assert.Equal(1, StreamTonight.UnlinkedAtClose(stream.Pieces));
    }

    [Fact]
    public void BugHunt26_7_A_failed_tests_piece_is_marked_even_when_the_test_ended_before_marking_it()
    {
        var stream = new StreamTonight();
        stream.Started(Local(30, 18, 0));
        stream.Stopped(Local(30, 18, 30));

        // Test the stream starts OBS's stream at 19:00 and fails on its first look.
        var testBegan = Local(30, 19, 0);
        stream.Started(Local(30, 19, 0, 1));
        stream.Stopped(Local(30, 19, 0, 4));
        Assert.Equal(2, StreamTonight.UnlinkedAtClose(stream.Pieces));

        Assert.True(stream.MarkTestSince(testBegan));

        Assert.False(stream.Pieces[0].Test);
        Assert.True(stream.Pieces[1].Test);
        Assert.NotEqual(string.Empty, stream.TestToken);
        Assert.False(StreamTonight.StillNeedsLink(stream.Pieces[1]));

        // Only the real piece from earlier still needs its link.
        Assert.Equal(1, StreamTonight.UnlinkedAtClose(stream.Pieces));
        Assert.False(stream.MarkTestSince(testBegan));
    }

    [Fact]
    public void BugHunt26_7_The_closing_checklist_still_counts_a_piece_streaming_with_no_link_but_never_a_test()
    {
        var stream = new StreamTonight();
        stream.Started(Local(30, 19, 0));
        Assert.Equal(1, StreamTonight.UnlinkedAtClose(stream.Pieces));

        stream.SetPieceTest(0, true);
        Assert.Equal(0, StreamTonight.UnlinkedAtClose(stream.Pieces));

        stream.Stopped(Local(30, 19, 2));
        Assert.Equal(0, StreamTonight.UnlinkedAtClose(stream.Pieces));

        Assert.Contains("StreamTonight.UnlinkedAtClose(pieces)", Source("MainForm.Video.cs"));
    }

    private static string Source(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", file));
    }

    private static string Between(string source, string from, string to)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{from}' is not in the source any more.");
        var end = source.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        Assert.True(end > start, $"'{to}' is not after '{from}' in the source any more.");
        return source[start..end];
    }
}
