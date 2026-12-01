namespace HeatCaller.Tests;

/// <summary>
/// Stream follow-ups (30 Nov 2026, asked by Asher after bug hunt 26): the
/// strip across every page shows any red light, and an amber one only if it
/// is new since the stream went live. Before, every amber showed while live,
/// so a club on default settings (OBS on this laptop taking its whole sound)
/// had the strip on every page all night.
///
/// The rule is pure (StreamAlert.SeenAtGoingLive and StreamAlert.For); the
/// window only keeps what it returns, which is held here by its source text.
/// </summary>
public sealed class StreamFollowUps_StripTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 20, 40, 0, DateTimeKind.Utc);

    /// <summary>Live with every light green: OBS streaming HeatCaller's own sound, the link in, phones showing it.</summary>
    private static StreamChain.Input Live => new()
    {
        NowUtc = Now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Streaming,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsVersion = "33.0.3",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        Picture = StreamChain.Picture.Moving,
        WebServerRunning = true,
        StreamMixOn = true,
        BitrateKbps = 9000,
        LinkCheck = StreamChain.VideoCheck.Playable,
        OpenPieceSinceUtc = Now.AddMinutes(-20),
        OpenPieceVideoId = "z1VDKrXxHw8",
        PublishingOn = true,
        RelayLiveVideo = "z1VDKrXxHw8",
        RelayAskedUtc = Now.AddSeconds(-20),
    };

    /// <summary>The same on default settings: Stream sound unticked, OBS taking the laptop's whole sound. The Sound light is amber all night.</summary>
    private static StreamChain.Input DefaultClubLive => Live with { StreamMixOn = false, StreamSoundTicked = false, ObsTakesDesktopAudio = true };

    private static IReadOnlyList<StreamChain.Status> Chain(StreamChain.Input i) => StreamChain.For(i);

    private static StreamAlert.Alert? Strip(IReadOnlyList<StreamChain.Status> chain, IReadOnlyDictionary<StreamChain.LinkId, string>? seen) =>
        StreamAlert.For(chain, videoOn: true, live: true, wentLiveThisRun: true, onStreamPage: false, seen);

    private static StreamChain.Status Amber(StreamChain.LinkId link, string words) => new(link, link.ToString(), StreamChain.Light.Amber, words);

    private static StreamChain.Status Green(StreamChain.LinkId link) => new(link, link.ToString(), StreamChain.Light.Green, "fine");

    // ---------------------------------------------------------------- the case it was asked for

    [Fact]
    public void A_default_clubs_amber_Sound_light_is_not_on_the_strip_all_night()
    {
        var chain = Chain(DefaultClubLive);

        // The made-up night is what it claims: only the Sound light is wrong, and it is amber.
        Assert.Equal(StreamChain.Light.Amber, chain.Single(s => s.Link == StreamChain.LinkId.Sound).Light);
        Assert.All(chain.Where(s => s.Link != StreamChain.LinkId.Sound), s => Assert.NotEqual(StreamChain.Light.Amber, s.Light));
        Assert.All(chain, s => Assert.NotEqual(StreamChain.Light.Red, s.Light));

        // Before: the strip, on every page, for as long as the stream ran.
        Assert.StartsWith("Stream · Sound: OBS takes this laptop's whole sound", Strip(chain, null)!.Words);

        // Now: it was amber when the stream went live, so the director has seen it.
        var seen = StreamAlert.SeenAtGoingLive(null, chain, live: true, goingLive: true);
        Assert.Null(Strip(chain, seen));

        // And an hour on, long after going live has finished, still not.
        var later = Chain(DefaultClubLive with { NowUtc = Now.AddHours(1), RelayAskedUtc = Now.AddHours(1).AddSeconds(-5) });
        seen = StreamAlert.SeenAtGoingLive(seen, later, live: true, goingLive: false);
        Assert.Null(Strip(later, seen));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Going_live_in_either_order_never_makes_the_old_Sound_warning_look_new(bool pieceOpensFirst)
    {
        // The page counts as live from whichever comes first: tonight's piece opening, or OBS sending.
        // The Sound light's words differ between the two ("...then press Set up OBS" / "...once the
        // stream has stopped"), so a single reading at the first moment would call it new a second later.
        var first = pieceOpensFirst
            ? DefaultClubLive with { Obs = StreamChain.ObsState.Connected, BitrateKbps = 0, OpenPieceSinceUtc = Now }
            : DefaultClubLive with { OpenPieceSinceUtc = null, OpenPieceVideoId = string.Empty, RelayLiveVideo = null, RelayAskedUtc = null };
        var both = DefaultClubLive with { NowUtc = Now.AddSeconds(8), OpenPieceSinceUtc = Now };

        if (pieceOpensFirst)
        {
            // The order that bites: the same warning, in other words, a few seconds apart.
            Assert.NotEqual(
                StreamChain.For(first).Single(s => s.Link == StreamChain.LinkId.Sound).Words,
                StreamChain.For(both).Single(s => s.Link == StreamChain.LinkId.Sound).Words);
        }

        var seen = StreamAlert.SeenAtGoingLive(null, Chain(first), live: true, StreamAlert.StillGoingLive(Now, Now));
        seen = StreamAlert.SeenAtGoingLive(seen, Chain(both), live: true, StreamAlert.StillGoingLive(Now, Now.AddSeconds(8)));
        Assert.DoesNotContain("Sound", Strip(Chain(both), seen)?.Words ?? string.Empty);

        // Going live has finished: the warning stays seen.
        var settled = Chain(both with { NowUtc = Now.AddMinutes(5) });
        seen = StreamAlert.SeenAtGoingLive(seen, settled, live: true, StreamAlert.StillGoingLive(Now, Now.AddMinutes(5)));
        Assert.Null(Strip(settled, seen));
    }

    [Fact]
    public void Going_live_takes_a_minute_and_no_longer()
    {
        Assert.False(StreamAlert.StillGoingLive(null, Now));
        Assert.True(StreamAlert.StillGoingLive(Now, Now));
        Assert.True(StreamAlert.StillGoingLive(Now, Now.AddSeconds(59)));
        Assert.False(StreamAlert.StillGoingLive(Now, Now.AddSeconds(60)));
        Assert.False(StreamAlert.StillGoingLive(Now, Now.AddHours(2)));
    }

    // ---------------------------------------------------------------- what still shows

    [Fact]
    public void An_amber_that_starts_after_going_live_shows_even_behind_one_already_seen()
    {
        var seen = StreamAlert.SeenAtGoingLive(null, Chain(DefaultClubLive), live: true, goingLive: true);

        // The upload stops keeping up, twenty minutes in. The seen Sound light comes first in the chain
        // and is just as amber: taking the worst light of all six first would have hidden this one.
        var chain = Chain(DefaultClubLive with { Congestion = 0.6 });
        seen = StreamAlert.SeenAtGoingLive(seen, chain, live: true, goingLive: false);

        var strip = Strip(chain, seen);
        Assert.NotNull(strip);
        Assert.Equal(StreamChain.Light.Amber, strip!.Light);
        Assert.Equal("Stream · OBS to YouTube: The upload can't keep up with the stream. Lower the quality.", strip.Words);

        // Nothing is ever added once going live has finished: it goes on showing until it is green.
        seen = StreamAlert.SeenAtGoingLive(seen, chain, live: true, goingLive: false);
        Assert.NotNull(Strip(chain, seen));
        Assert.False(seen!.ContainsKey(StreamChain.LinkId.ObsToYouTube));
    }

    [Fact]
    public void A_red_always_shows_whether_or_not_it_was_there_at_going_live()
    {
        // Online publishing off when the stream went live: red, and no phone sees the video.
        var chain = Chain(DefaultClubLive with { PublishingOn = false });
        var seen = StreamAlert.SeenAtGoingLive(null, chain, live: true, goingLive: true);

        var strip = Strip(chain, seen);
        Assert.Equal(StreamChain.Light.Red, strip!.Light);
        Assert.StartsWith("Stream · Drivers' phones: Online publishing is off", strip.Words);

        // A pulled cord later on, over the seen Sound warning.
        var pulled = Chain(DefaultClubLive with { CameraUnplugged = true });
        seen = StreamAlert.SeenAtGoingLive(StreamAlert.SeenAtGoingLive(null, Chain(DefaultClubLive), true, true), pulled, live: true, goingLive: false);
        Assert.Equal(StreamChain.Light.Red, Strip(pulled, seen)!.Light);
        Assert.StartsWith("Stream · Camera and OBS: The camera (Elgato Facecam 4K) isn't plugged in", Strip(pulled, seen)!.Words);
    }

    [Fact]
    public void Amber_at_going_live_then_green_then_amber_again_is_new()
    {
        var amber = Chain(DefaultClubLive);
        var seen = StreamAlert.SeenAtGoingLive(null, amber, live: true, goingLive: true);
        Assert.Null(Strip(amber, seen));

        // Stream sound turned on and Set up OBS run: the Sound light is green.
        var green = Chain(Live);
        Assert.Equal(StreamChain.Light.Green, green.Single(s => s.Link == StreamChain.LinkId.Sound).Light);
        seen = StreamAlert.SeenAtGoingLive(seen, green, live: true, goingLive: false);
        Assert.Null(Strip(green, seen));

        // Amber again, with the very same words as at going live: it is new now.
        seen = StreamAlert.SeenAtGoingLive(seen, amber, live: true, goingLive: false);
        Assert.StartsWith("Stream · Sound: OBS takes this laptop's whole sound", Strip(amber, seen)!.Words);
    }

    [Fact]
    public void A_seen_amber_that_goes_red_and_comes_back_amber_is_new_too()
    {
        const StreamChain.LinkId link = StreamChain.LinkId.YouTube;
        IReadOnlyList<StreamChain.Status> amber = [Green(StreamChain.LinkId.CameraAndObs), Amber(link, "YouTube is getting a poor picture.")];
        IReadOnlyList<StreamChain.Status> red = [Green(StreamChain.LinkId.CameraAndObs), new(link, "YouTube", StreamChain.Light.Red, "YouTube isn't getting anything from OBS.")];

        var seen = StreamAlert.SeenAtGoingLive(null, amber, live: true, goingLive: true);
        Assert.Null(Strip(amber, seen));

        seen = StreamAlert.SeenAtGoingLive(seen, red, live: true, goingLive: false);
        Assert.Equal(StreamChain.Light.Red, Strip(red, seen)!.Light);

        seen = StreamAlert.SeenAtGoingLive(seen, amber, live: true, goingLive: false);
        Assert.Equal(StreamChain.Light.Amber, Strip(amber, seen)!.Light);
    }

    [Fact]
    public void A_light_that_was_amber_for_another_reason_at_going_live_shows_with_its_new_words()
    {
        // No link yet when the stream went live: "Waiting for tonight's YouTube link."
        var waiting = Live with { OpenPieceSinceUtc = Now, OpenPieceVideoId = string.Empty, LinkCheck = StreamChain.VideoCheck.NotAsked, RelayLiveVideo = null, RelayAskedUtc = null };
        var seen = StreamAlert.SeenAtGoingLive(null, Chain(waiting), live: true, goingLive: true);
        Assert.Null(Strip(Chain(waiting), seen));

        // Two minutes on it is a different problem, which nobody has seen: paste the link.
        var paste = Chain(waiting with { NowUtc = Now.AddMinutes(2) });
        seen = StreamAlert.SeenAtGoingLive(seen, paste, live: true, goingLive: false);
        Assert.Equal("Stream · YouTube: Paste tonight's YouTube link so drivers can watch live.", Strip(paste, seen)!.Words);
    }

    [Fact]
    public void A_seconds_counter_does_not_make_a_seen_amber_look_new_and_other_words_do()
    {
        static IReadOnlyList<StreamChain.Status> Phones(string words) => [Green(StreamChain.LinkId.CameraAndObs), Amber(StreamChain.LinkId.Phones, words)];
        var at20 = Phones($"Phones show Open in YouTube, not the player{StreamChain.CheckedMark}20 s ago");
        var at21 = Phones($"Phones show Open in YouTube, not the player{StreamChain.CheckedMark}21 s ago");
        var other = Phones($"Phones will see it within a minute{StreamChain.CheckedMark}3 s ago");

        var seen = StreamAlert.SeenAtGoingLive(null, at20, live: true, goingLive: true);
        seen = StreamAlert.SeenAtGoingLive(seen, at21, live: true, goingLive: false);
        Assert.Null(Strip(at21, seen));

        // Other words while still amber: a different problem, so it shows...
        seen = StreamAlert.SeenAtGoingLive(seen, other, live: true, goingLive: false);
        Assert.Equal("Stream · Phones: Phones will see it within a minute", Strip(other, seen)!.Words);

        // ...and back to the first words (the light never left amber) it is the one already seen. A lost
        // connection to OBS does exactly this to the Sound light, for a few seconds.
        seen = StreamAlert.SeenAtGoingLive(seen, at20, live: true, goingLive: false);
        Assert.Null(Strip(at20, seen));
    }

    // ---------------------------------------------------------------- stopping, starting again, restarting

    [Fact]
    public void A_stream_that_stops_forgets_everything_so_a_later_one_starts_again()
    {
        var first = Chain(Live);
        var seen = StreamAlert.SeenAtGoingLive(null, first, live: true, goingLive: true);
        Assert.Empty(seen!);

        // The Sound warning begins mid-stream: new, so it shows.
        var amber = Chain(DefaultClubLive);
        seen = StreamAlert.SeenAtGoingLive(seen, amber, live: true, goingLive: false);
        Assert.NotNull(Strip(amber, seen));

        // Stop. Nothing is kept while not live, whatever the lights say.
        seen = StreamAlert.SeenAtGoingLive(seen, amber, live: false, goingLive: false);
        Assert.Null(seen);

        // The next Go live, with that warning still there: seen at this going live, and off the strip.
        seen = StreamAlert.SeenAtGoingLive(seen, amber, live: true, goingLive: true);
        Assert.Null(Strip(amber, seen));
    }

    [Fact]
    public void HeatCaller_restarted_mid_stream_takes_its_first_reading_while_live_as_the_lights_at_going_live()
    {
        // No "going live" was seen by this run (goingLive false on the very first reading):
        // the first reading is still taken, so the old warning is not across every page again.
        var chain = Chain(DefaultClubLive);
        var seen = StreamAlert.SeenAtGoingLive(null, chain, live: true, goingLive: false);
        Assert.Null(Strip(chain, seen));

        // In the real window that first reading also starts the minute: OBS is still connecting then
        // (amber, "Connecting to OBS"), and the Sound warning arrives once OBS has been looked at.
        var connecting = Chain(DefaultClubLive with { Obs = StreamChain.ObsState.Connecting, ObsTakesDesktopAudio = false, BitrateKbps = 0 });
        seen = StreamAlert.SeenAtGoingLive(null, connecting, live: true, StreamAlert.StillGoingLive(Now, Now));
        seen = StreamAlert.SeenAtGoingLive(seen, chain, live: true, StreamAlert.StillGoingLive(Now, Now.AddSeconds(20)));
        Assert.Null(Strip(chain, seen));
    }

    // ---------------------------------------------------------------- what the old rule still does

    [Fact]
    public void With_nothing_seen_the_strip_is_as_it_was()
    {
        var chain = Chain(DefaultClubLive);

        // The old five-argument call still means "nothing seen".
        Assert.Equal(Strip(chain, null), StreamAlert.For(chain, videoOn: true, live: true, wentLiveThisRun: true, onStreamPage: false));

        // Never with race video off or on the Stream page; no amber before going live.
        var seen = new Dictionary<StreamChain.LinkId, string>();
        Assert.Null(StreamAlert.For(chain, videoOn: false, live: true, wentLiveThisRun: true, onStreamPage: false, seen));
        Assert.Null(StreamAlert.For(chain, videoOn: true, live: true, wentLiveThisRun: true, onStreamPage: true, seen));
        Assert.Null(StreamAlert.For(chain, videoOn: true, live: false, wentLiveThisRun: true, onStreamPage: false, seen));

        // A healthy stream shows nothing either way.
        Assert.Null(Strip(Chain(Live), null));
        Assert.Null(Strip(Chain(Live), seen));
    }

    // ---------------------------------------------------------------- the window keeps what the rule returns

    [Fact]
    public void The_window_keeps_the_seen_lights_and_hands_them_to_the_strip()
    {
        var window = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "MainForm.StreamAlert.cs"));

        var since = window.IndexOf("_streamAlertLiveSinceUtc = live ? _streamAlertLiveSinceUtc ?? input.NowUtc : null;", StringComparison.Ordinal);
        var kept = window.IndexOf("_streamAlertSeen = StreamAlert.SeenAtGoingLive(_streamAlertSeen, chain, live, StreamAlert.StillGoingLive(_streamAlertLiveSinceUtc, input.NowUtc));", StringComparison.Ordinal);
        // Bug hunt 27 L7: the strip and the dismiss are now worked out together (StreamAlert.Next), so a Stream page visit no longer forgets a dismiss.
        var used = window.IndexOf("var tick = StreamAlert.Next(chain, true, live, _streamWentLiveThisRun, pageStream.Visible, _streamAlertSeen, _streamAlertShown, _streamAlertDismissed);", StringComparison.Ordinal);

        Assert.True(since >= 0 && kept > since && used > kept, "Since when it is live, then what was seen, then the strip, in that order on every tick.");

        // "Live" is the test the strip has always used.
        Assert.Contains("var live = input.OpenPieceSinceUtc is not null || input.Obs == StreamChain.ObsState.Streaming;", window);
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
}
