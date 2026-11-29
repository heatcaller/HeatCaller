using System.Net;
using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// OPEN IN YOUTUBE AT THIS RACE (28 Nov 2026, stream setup plan S4.3,
/// decision 5; Asher: "show it"): signed in, the laptop asks YouTube whether
/// a refused video plays on YouTube's own site, marks its pieces, and the
/// relay gives drivers' phones a link instead of nothing.
/// </summary>
public sealed class StreamSetupOpenYouTubeTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc);
    private const string Vid = "z1VDKrXxHw8";
    private const string Other = "AAAAAAAAAAA";

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly FakeAccess _access = new();

    public StreamSetupOpenYouTubeTests()
    {
        _google = new FakeGoogle(_clock);
    }

    private YouTubeLive Live() => new(_clock.Http(_google), _access);

    private static YouTubeVideoStatus Status(bool embeddable, string privacy) =>
        new("x", embeddable, privacy, "uploaded", null, null, null);

    private static string VideoJson(bool embeddable, string privacy) =>
        "{\"items\":[{\"id\":\"" + Vid + "\",\"status\":{\"embeddable\":" + (embeddable ? "true" : "false") + ",\"privacyStatus\":\"" + privacy + "\"}}]}";

    private static StreamTonight Tonight(params string[] videos)
    {
        var tonight = new StreamTonight(null, Now);

        for (var i = 0; i < videos.Length; i++)
        {
            tonight.Started(Now.AddMinutes(i * 30));
            Assert.True(tonight.SetLink(i, videos[i]));

            if (i < videos.Length - 1)
            {
                tonight.Stopped(Now.AddMinutes(i * 30 + 20));
            }
        }

        return tonight;
    }

    // ---- The rule ----

    [Theory]
    [InlineData(false, "unlisted", true)]
    [InlineData(false, "public", true)]
    [InlineData(false, "private", false)]
    [InlineData(true, "unlisted", false)]
    [InlineData(true, "public", false)]
    [InlineData(false, "", false)]
    public void Only_a_video_that_plays_on_YouTube_but_not_embedded_counts(bool embeddable, string privacy, bool counts)
    {
        Assert.Equal(counts, StreamOpenOnYouTube.PlaysOnlyOnYouTube(Status(embeddable, privacy)));
    }

    [Fact]
    public void A_video_YouTube_doesnt_have_counts_as_not()
    {
        Assert.False(StreamOpenOnYouTube.PlaysOnlyOnYouTube(null));
    }

    [Fact]
    public void Only_refused_videos_are_asked_about_and_a_playable_one_is_cleared_without_asking()
    {
        var tonight = Tonight(Vid, Other);
        var check = (string id) => id == Vid ? StreamChain.VideoCheck.Refused : StreamChain.VideoCheck.Playable;

        var plan = StreamOpenOnYouTube.Plan(tonight.Pieces, check, new Dictionary<string, DateTime>(), Now);

        Assert.Equal(new[] { (Vid, StreamOpenOnYouTube.Step.Ask), (Other, StreamOpenOnYouTube.Step.Clear) }, plan.Select(p => (p.VideoId, p.Step)));
    }

    [Fact]
    public void Tier_one_alone_oEmbed_not_asked_or_could_not_ask_asks_nothing()
    {
        var tonight = Tonight(Vid);

        Assert.Empty(StreamOpenOnYouTube.Plan(tonight.Pieces, _ => StreamChain.VideoCheck.NotAsked, new Dictionary<string, DateTime>(), Now));
        Assert.Empty(StreamOpenOnYouTube.Plan(tonight.Pieces, _ => StreamChain.VideoCheck.CouldNotAsk, new Dictionary<string, DateTime>(), Now));
    }

    [Fact]
    public void A_refused_video_is_asked_about_at_most_every_five_minutes_and_test_pieces_never()
    {
        var tonight = Tonight(Vid);
        var asked = new Dictionary<string, DateTime> { [Vid] = Now.AddMinutes(-4) };

        Assert.Empty(StreamOpenOnYouTube.Plan(tonight.Pieces, _ => StreamChain.VideoCheck.Refused, asked, Now));
        Assert.Single(StreamOpenOnYouTube.Plan(tonight.Pieces, _ => StreamChain.VideoCheck.Refused, asked, Now.AddMinutes(1)));

        tonight.SetPieceTest(0, true);
        Assert.Empty(StreamOpenOnYouTube.Plan(tonight.Pieces, _ => StreamChain.VideoCheck.Refused, new Dictionary<string, DateTime>(), Now));
    }

    // ---- Against a pretend Google ----

    [Fact]
    public async Task Unlisted_with_embedding_off_marks_every_piece_of_that_video_and_goes_in_the_document()
    {
        _google.On(HttpMethod.Get, "/videos", VideoJson(embeddable: false, "unlisted"));
        var tonight = Tonight(Vid, Vid);
        var asked = new Dictionary<string, DateTime>();

        Assert.Equal(1, await StreamOpenOnYouTube.CheckAsync(Live(), tonight, _ => StreamChain.VideoCheck.Refused, asked, Now, CancellationToken.None));

        Assert.All(tonight.Pieces, p => Assert.True(p.WatchOnYouTube));
        Assert.Contains("part=status", Uri.UnescapeDataString(_google.Calls.Single().Url));

        using var doc = JsonDocument.Parse(tonight.Document(new AppSettings { VideoEnabled = true }, Array.Empty<string>()));
        Assert.All(doc.RootElement.GetProperty("pieces").EnumerateArray(), p => Assert.True(p.GetProperty("watchOnYouTube").GetBoolean()));
    }

    [Fact]
    public async Task Private_is_not_marked_since_its_link_would_open_a_dead_page()
    {
        _google.On(HttpMethod.Get, "/videos", VideoJson(embeddable: false, "private"));
        var tonight = Tonight(Vid);

        await StreamOpenOnYouTube.CheckAsync(Live(), tonight, _ => StreamChain.VideoCheck.Refused, new Dictionary<string, DateTime>(), Now, CancellationToken.None);

        Assert.False(tonight.Pieces.Single().WatchOnYouTube);
        using var doc = JsonDocument.Parse(tonight.Document(new AppSettings { VideoEnabled = true }, Array.Empty<string>()));
        Assert.False(doc.RootElement.GetProperty("pieces")[0].GetProperty("watchOnYouTube").GetBoolean());
    }

    [Fact]
    public async Task Cleared_when_YouTube_later_says_embeddable_or_the_video_is_gone()
    {
        var tonight = Tonight(Vid);
        tonight.SetWatchOnYouTube(Vid, true);

        _google.On(HttpMethod.Get, "/videos", VideoJson(embeddable: true, "unlisted"), once: true);
        await StreamOpenOnYouTube.CheckAsync(Live(), tonight, _ => StreamChain.VideoCheck.Refused, new Dictionary<string, DateTime>(), Now, CancellationToken.None);
        Assert.False(tonight.Pieces.Single().WatchOnYouTube);

        tonight.SetWatchOnYouTube(Vid, true);
        _google.On(HttpMethod.Get, "/videos", """{"items":[]}""", once: true);
        await StreamOpenOnYouTube.CheckAsync(Live(), tonight, _ => StreamChain.VideoCheck.Refused, new Dictionary<string, DateTime>(), Now, CancellationToken.None);
        Assert.False(tonight.Pieces.Single().WatchOnYouTube);

        tonight.SetWatchOnYouTube(Vid, true);
        await StreamOpenOnYouTube.CheckAsync(Live(), tonight, _ => StreamChain.VideoCheck.Playable, new Dictionary<string, DateTime>(), Now, CancellationToken.None);
        Assert.False(tonight.Pieces.Single().WatchOnYouTube);
    }

    [Fact]
    public async Task A_call_that_fails_leaves_the_mark_as_it_was()
    {
        var tonight = Tonight(Vid);
        tonight.SetWatchOnYouTube(Vid, true);
        _google.On(HttpMethod.Get, "/videos", FakeGoogle.Error(403, "forbidden"), HttpStatusCode.Forbidden);

        await StreamOpenOnYouTube.CheckAsync(Live(), tonight, _ => StreamChain.VideoCheck.Refused, new Dictionary<string, DateTime>(), Now, CancellationToken.None);

        Assert.True(tonight.Pieces.Single().WatchOnYouTube);
    }

    // ---- StreamTonight ----

    [Fact]
    public void A_new_link_clears_what_YouTube_said_about_the_old_one()
    {
        var tonight = Tonight(Vid);
        Assert.True(tonight.SetWatchOnYouTube(Vid, true));
        Assert.False(tonight.SetWatchOnYouTube(Vid, true), "no change, no redraw");

        tonight.SetLink(0, Other);
        Assert.False(tonight.Pieces.Single().WatchOnYouTube);

        tonight.SetWatchOnYouTube(Other, true);
        tonight.FromYouTube(Vid, Now, Now.AddMinutes(1));
        Assert.False(tonight.Pieces.Single().WatchOnYouTube);
    }

    [Fact]
    public void Kept_across_a_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), "hc-openyt-" + Guid.NewGuid().ToString("N") + ".json");

        try
        {
            var tonight = new StreamTonight(path, Now);
            tonight.Started(Now);
            tonight.SetLink(0, Vid);
            tonight.SetWatchOnYouTube(Vid, true);

            Assert.True(new StreamTonight(path, Now.AddMinutes(5)).Pieces.Single().WatchOnYouTube);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- The Stream page's words ----

    private static StreamChain.Input Refused => new()
    {
        NowUtc = Now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Streaming,
        LinkCheck = StreamChain.VideoCheck.Refused,
        OpenPieceSinceUtc = Now.AddMinutes(-20),
        OpenPieceVideoId = Vid,
        PublishingOn = true,
        RelayLiveVideo = Vid,
        RelayAskedUtc = Now.AddSeconds(-20),
    };

    private static StreamChain.Status Link(StreamChain.Input i, StreamChain.LinkId id) =>
        StreamChain.For(i).Single(s => s.Link == id);

    [Fact]
    public void Tier_one_refused_still_says_to_turn_on_Allow_embedding_in_red()
    {
        var s = Link(Refused, StreamChain.LinkId.YouTube);

        Assert.Equal(StreamChain.Light.Red, s.Light);
        Assert.Contains("Allow embedding is on", s.Words);
    }

    [Fact]
    public void Known_to_play_on_YouTube_is_amber_and_says_what_phones_show_once_the_relay_does()
    {
        var notYet = Link(Refused with { OpenPieceWatchOnYouTube = true, SignedInToYouTube = true }, StreamChain.LinkId.YouTube);
        Assert.Equal(StreamChain.Light.Red, notYet.Light);
        Assert.DoesNotContain("Open in YouTube", notYet.Words);

        var s = Link(Refused with { OpenPieceWatchOnYouTube = true, SignedInToYouTube = true, RelayLiveOpenOnly = true }, StreamChain.LinkId.YouTube);

        Assert.Equal(StreamChain.Light.Amber, s.Light);
        Assert.Contains("Open in YouTube at this race", s.Words);
        Assert.Contains("turn on Allow embedding", s.Words);

        var phones = Link(Refused with { OpenPieceWatchOnYouTube = true, RelayLiveOpenOnly = true }, StreamChain.LinkId.Phones);
        Assert.Equal(StreamChain.Light.Amber, phones.Light);
        Assert.Contains("Open in YouTube", phones.Words);
    }
}
