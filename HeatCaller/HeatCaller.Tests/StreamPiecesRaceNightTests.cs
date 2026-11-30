namespace HeatCaller.Tests;

/// <summary>
/// Tonight's stream pieces belong to the race night, 6am to 6am (30 Nov 2026,
/// Asher: "the app isn't pasting the youtube link automaticly"). Yesterday's
/// last stream began at 5:30 PM and today's at 12:31 PM, 19 hours later, so
/// the old "every piece more than 20 hours old" rule kept yesterday's ten
/// pieces; today's stream found the cap full, got no piece, and YouTube's link
/// went into yesterday's ended piece, which then ended before it started.
/// </summary>
public class StreamPiecesRaceNightTests
{
    private static DateTime Local(int day, int hour, int minute = 0) =>
        new DateTime(2026, 11, day, hour, minute, 0, DateTimeKind.Local).ToUniversalTime();

    [Fact]
    public void Yesterday_afternoons_pieces_are_let_go_for_a_stream_19_hours_later()
    {
        var stream = new StreamTonight();
        stream.Started(Local(29, 17, 30));
        stream.Stopped(Local(29, 17, 38));

        stream.Started(Local(30, 12, 31));

        var piece = Assert.Single(stream.Pieces);
        Assert.Equal(Local(30, 12, 31), piece.StartedUtc);
        Assert.Null(piece.EndedUtc);
    }

    [Fact]
    public void A_full_night_of_pieces_yesterday_does_not_fill_todays()
    {
        var stream = new StreamTonight();

        for (var i = 0; i < 10; i++)
        {
            stream.Started(Local(29, 12 + i / 2, i % 2 * 30));
            stream.Stopped(Local(29, 12 + i / 2, i % 2 * 30 + 20));
        }

        Assert.Equal(10, stream.Pieces.Count);

        stream.Started(Local(30, 12, 31));
        stream.FromYouTube("TL5JdwQ7SiQ", Local(30, 12, 31), Local(30, 12, 32));

        var today = Assert.Single(stream.Pieces);
        Assert.Equal("TL5JdwQ7SiQ", today.VideoId);
        Assert.Null(today.EndedUtc);
    }

    [Fact]
    public void Youtubes_link_never_goes_into_a_piece_that_has_ended()
    {
        // Tonight's cap of ten is full and all have ended: nowhere for the link.
        var stream = new StreamTonight();

        for (var i = 0; i < 10; i++)
        {
            stream.Started(Local(30, 12 + i / 2, i % 2 * 30));
            stream.Stopped(Local(30, 12 + i / 2, i % 2 * 30 + 20));
        }

        var last = stream.Pieces[^1];
        stream.FromYouTube("TL5JdwQ7SiQ", Local(30, 18, 0), Local(30, 18, 1));

        Assert.Equal(last.VideoId, stream.Pieces[^1].VideoId);
        Assert.Equal(last.StartedUtc, stream.Pieces[^1].StartedUtc);
        Assert.All(stream.Pieces, p => Assert.True(p.EndedUtc >= p.StartedUtc));
    }

    [Fact]
    public void A_piece_that_ended_before_it_started_is_mended_and_let_go_with_its_night()
    {
        var path = Path.Combine(Path.GetTempPath(), "hc-stream-mend-" + Guid.NewGuid().ToString("N")[..8] + ".json");

        try
        {
            // The shape Asher's file was in on 30 Nov 2026.
            File.WriteAllText(path, $$"""
                {"pieces":[
                  {"started":"{{Local(29, 12, 0):O}}","ended":"{{Local(29, 13, 0):O}}","videoId":"0vWLiN4q0SU"},
                  {"started":"{{Local(30, 12, 31):O}}","ended":"{{Local(29, 17, 38):O}}","videoId":"TL5JdwQ7SiQ"}
                ],"hidden":[]}
                """);

            // Today: both are yesterday's once mended, so the night starts clean.
            Assert.Empty(new StreamTonight(path, Local(30, 13, 0)).Pieces);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_stream_running_past_6am_is_not_cut_off_but_one_left_open_a_day_is()
    {
        var stream = new StreamTonight();
        stream.Started(Local(30, 5, 0));

        stream.ForgetEarlierNight(Local(30, 7, 0));
        Assert.Single(stream.Pieces);

        stream.ForgetEarlierNight(Local(30, 7, 0).AddDays(1));
        Assert.Empty(stream.Pieces);
    }
}
