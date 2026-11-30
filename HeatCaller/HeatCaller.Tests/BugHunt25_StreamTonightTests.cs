namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026), #16: signed in to YouTube, OBS's stream stopped
/// and started again inside a broadcast that stayed live (a wrong click, or
/// OBS restarted within a minute). The piece ended and a new one opened with
/// no video, and nothing ever gave it one: phones lost Watch live and every
/// later race had no Watch button until HeatCaller was restarted. The stream
/// now carries on as the piece it was.
/// </summary>
public sealed class BugHunt25_StreamTonightTests
{
    private const string Video = "A_JSVfrQYyM";
    private static readonly DateTime Then = new(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);

    /// <summary>Live on YouTube since Then, OBS stopped at 40 minutes and started again 20 seconds later.</summary>
    private static StreamTonight StoppedAndStartedAgain()
    {
        var tonight = new StreamTonight(null, Then);
        tonight.FromYouTube(Video, Then, Then.AddSeconds(10));
        tonight.Stopped(Then.AddMinutes(40));
        tonight.Started(Then.AddMinutes(40).AddSeconds(20));
        return tonight;
    }

    [Fact]
    public void BugHunt25_16_Obs_starting_again_inside_the_same_broadcast_carries_on_as_one_piece()
    {
        var tonight = StoppedAndStartedAgain();
        Assert.Equal(2, tonight.Pieces.Count);
        Assert.Equal(string.Empty, tonight.Pieces[1].VideoId);
        var before = tonight.Version;

        Assert.True(StreamTonight.SameBroadcastCarriesOn(tonight.Pieces, Video));
        Assert.True(tonight.JoinBackOnto(Video));

        // One piece, open, with the broadcast's video and the start races are counted from.
        var piece = Assert.Single(tonight.Pieces);
        Assert.Equal(Video, piece.VideoId);
        Assert.Equal(Then, piece.StartedUtc);
        Assert.Null(piece.EndedUtc);
        Assert.True(tonight.Live);
        Assert.True(tonight.Version > before);

        // Nothing left to join a second time.
        Assert.False(tonight.JoinBackOnto(Video));
    }

    [Fact]
    public void BugHunt25_16_A_piece_is_never_joined_onto_another_video()
    {
        var tonight = StoppedAndStartedAgain();

        Assert.False(tonight.JoinBackOnto("newVideo123"));
        Assert.False(tonight.JoinBackOnto(string.Empty));
        Assert.Equal(2, tonight.Pieces.Count);
    }

    [Fact]
    public void BugHunt25_16_A_new_piece_with_its_own_link_or_a_test_piece_stays_its_own_piece()
    {
        var linked = StoppedAndStartedAgain();
        Assert.True(linked.SetLink(1, "newVideo123"));
        Assert.False(linked.JoinBackOnto(Video));

        var test = StoppedAndStartedAgain();
        test.SetPieceTest(1, true);
        Assert.False(test.JoinBackOnto(Video));

        // And with the stream stopped, or only ever one piece, there is nothing to carry on.
        var stopped = StoppedAndStartedAgain();
        stopped.Stopped(Then.AddMinutes(50));
        Assert.False(stopped.JoinBackOnto(Video));

        var one = new StreamTonight(null, Then);
        one.FromYouTube(Video, Then, Then.AddSeconds(10));
        Assert.False(one.JoinBackOnto(Video));
        Assert.Single(one.Pieces);
    }

    [Fact]
    public void BugHunt25_16_The_flow_looks_for_it_while_youtube_is_live_and_never_for_an_ended_video()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "StreamNightFlow.cs"));

        var tick = Between(source, "public async Task TickYouTubeAsync(", "private void CarryOnInTheSameBroadcast(");
        Assert.Contains("StreamTonight.SameBroadcastCarriesOn(tonight.Pieces, video)", tick);
        Assert.Contains("_p.Post(() => CarryOnInTheSameBroadcast(night))", tick);

        var carryOn = Between(source, "private void CarryOnInTheSameBroadcast(", "public void NoteYouTubeEnded(");
        Assert.Contains("video == _stoppedVideo || video == _endedVideo", carryOn);
        Assert.Contains("JoinBackOnto(video)", carryOn);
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

    private static string Between(string source, string from, string to)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{from}' is not in the source any more.");
        var end = source.IndexOf(to, start, StringComparison.Ordinal);
        Assert.True(end > start, $"'{to}' is not after '{from}' in the source any more.");
        return source[start..end];
    }
}
