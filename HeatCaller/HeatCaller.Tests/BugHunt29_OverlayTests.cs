namespace HeatCaller.Tests;

/// <summary>
/// BUG HUNT 29 (1 Dec 2026), the stream's graphics and voice:
///  - R1: sponsor logo time and "presented by" graphics were counted while
///    OBS was open but not streaming, so the sponsor's report claimed the
///    whole evening;
///  - R2: the lead-change and milestone banners named the sponsor as spelt
///    for the voice, and were never counted;
///  - R5: a streamed call was clipped flat after its gain, where a whole
///    clip has its top rounded off.
/// </summary>
[Collection(SponsorStreamCollection.Name)]
public sealed class BugHunt29_OverlayTests : IDisposable
{
    private static readonly DateTime At = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Local).ToUniversalTime();

    private static readonly Dictionary<string, string> Presented = new(StringComparer.Ordinal)
    {
        ["LeadChange"] = "s1",
        ["Milestones"] = "s1",
    };

    public BugHunt29_OverlayTests() => SponsorStream.ResetForTests();

    public void Dispose() => SponsorStream.ResetForTests();

    /// <summary>Ten seconds of a page polling once a second with its sponsor graphic up, and one lead-change banner.</summary>
    private static void TenSecondsOfPolls()
    {
        for (var i = 0; i <= 10; i++)
        {
            WebServerService.CountWhatTheStreamShowed("1", i == 5 ? "LeadChange" : null, "s1", Presented, At.AddSeconds(i));
        }
    }

    private static DateTime Night => TonightAtTheTrack.NightOf(At.ToLocalTime());

    [Fact]
    public void BugHunt29_ObsOpenButNotStreaming_CountsNoLogoTimeAndNoGraphics()
    {
        SponsorStream.OnTheStream = () => false;

        TenSecondsOfPolls();

        Assert.Empty(SponsorStream.SecondsOn(Night));
        Assert.Empty(SponsorStream.GraphicsOn(Night));
    }

    [Fact]
    public void BugHunt29_WhileStreaming_LogoTimeAndGraphicsAreCounted()
    {
        SponsorStream.OnTheStream = () => true;

        TenSecondsOfPolls();

        Assert.Equal(10, SponsorStream.SecondsOn(Night)["s1"]);
        Assert.Equal(1, SponsorStream.GraphicsOn(Night)["s1"]);
    }

    [Fact]
    public void BugHunt29_StreamStartsPartWay_OnlyTheStreamingTimeCounts()
    {
        var streaming = false;
        SponsorStream.OnTheStream = () => streaming;

        for (var i = 0; i <= 20; i++)
        {
            streaming = i >= 12;
            WebServerService.CountWhatTheStreamShowed("1", null, "s1", Presented, At.AddSeconds(i));
        }

        // From 12 s to 20 s: the first poll after the start sets the mark.
        Assert.Equal(8, SponsorStream.SecondsOn(Night)["s1"]);
    }

    [Fact]
    public void BugHunt29_AStreamQuestionThatThrows_CountsNothing()
    {
        SponsorStream.OnTheStream = () => throw new InvalidOperationException("OBS link gone");

        TenSecondsOfPolls();

        Assert.Empty(SponsorStream.SecondsOn(Night));
    }

    [Fact]
    public void BugHunt29_NotWired_CountsAsBefore()
    {
        SponsorStream.OnTheStream = null;

        TenSecondsOfPolls();

        Assert.Equal(10, SponsorStream.SecondsOn(Night)["s1"]);
    }

    [Fact]
    public void BugHunt29_ResetForTests_ForgetsTheStreamQuestion()
    {
        SponsorStream.OnTheStream = () => false;
        SponsorStream.ResetForTests();

        Assert.Null(SponsorStream.OnTheStream);
    }

    private static string Page() =>
        new WebServerService(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: new AppSettings { DisplayLook = Looks.MidnightKey })
            .BuildBroadcastPage(OverlayLayouts.BuiltIn(OverlayLayouts.BroadcastId));

    [Fact]
    public void BugHunt29_ASourceOffTheProgram_SaysNothingWasShown()
    {
        var page = Page();

        Assert.Contains("window.addEventListener('obsSourceActiveChanged'", page);
        Assert.Contains("if (sponsorShowing && !offProgram) said.push('sponsor=1');", page);
        Assert.Contains("if (graphicsShown.size && !offProgram) said.push", page);
        // A made-up race still never asks: it does not poll at all.
        Assert.Contains("if (DEMO) d = demoState();", page);
    }

    [Fact]
    public void BugHunt29_LeadChangeAndMilestoneBanners_UseTheWebNameAndAreCounted()
    {
        var page = Page();

        Assert.DoesNotContain("'Presented by ' + m.sponsor", page);
        Assert.Contains("m.by ? 'Presented by ' + m.by : ''", page);
        Assert.Contains("if (m.key && !DEMO) graphicsShown.add(m.key);", page);
        // The keys are the moment names the laptop counts by (_presentedIds).
        Assert.Contains("{ lead: 'LeadChange', milestone: 'Milestones' }[m.kind]", page);
        Assert.Contains("by: named ? d.presented[named] : (m.sponsor || '')", page);
        Assert.Contains(SponsoredMoment.LeadChange.ToString(), "{ lead: 'LeadChange', milestone: 'Milestones' }");
        Assert.Contains(SponsoredMoment.Milestones.ToString(), "{ lead: 'LeadChange', milestone: 'Milestones' }");
    }

    [Fact]
    public void BugHunt29_StreamedCallMadeLouder_IsRoundedOffAsAWholeClipIs()
    {
        var gain = (float)Math.Pow(10, 9 / 20.0);

        foreach (short sample in new short[] { 30000, 25000, -30000, 4000 })
        {
            var expected = KokoroLoudness.Limit(sample / 32768.0 * gain);
            Assert.Equal(expected, StreamingVoiceLine.Sample(sample, gain), 5);
        }

        // Two loud words stay two levels, not both flat at full scale.
        Assert.True(StreamingVoiceLine.Sample(30000, gain) > StreamingVoiceLine.Sample(25000, gain));
        Assert.True(StreamingVoiceLine.Sample(32767, gain) < 1f);
        Assert.True(StreamingVoiceLine.Sample(short.MinValue, gain) > -1f);
    }

    [Fact]
    public void BugHunt29_StreamedCallMadeQuieter_IsPlainlyScaled()
    {
        var gain = (float)Math.Pow(10, -6 / 20.0);

        Assert.Equal(30000 / 32768.0 * gain, StreamingVoiceLine.Sample(30000, gain), 5);
        Assert.Equal(0.5 * 1f, StreamingVoiceLine.Sample(16384, 1f), 5);
        Assert.Equal(30000 / 32768.0, StreamingVoiceLine.Sample(30000, 1f), 5);
    }
}
