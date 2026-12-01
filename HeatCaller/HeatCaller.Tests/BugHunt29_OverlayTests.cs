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

    /// <summary>
    /// Ten seconds of a page polling once a second with its sponsor graphic
    /// up, and one lead-change banner, counted or not as <paramref name="counts"/> says.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 lookback): these tests set
    /// SponsorStream.OnTheStream, which every test that builds a whole main
    /// window sets too, from other test classes running at the same time.
    /// The answer is given to the count here instead, so nothing else can
    /// change it mid-test.
    /// </remarks>
    private static void TenSecondsOfPolls(bool counts)
    {
        for (var i = 0; i <= 10; i++)
        {
            WebServerService.CountWhatTheStreamShowed("1", i == 5 ? "LeadChange" : null, "s1", Presented, At.AddSeconds(i), counts: counts);
        }
    }

    private static DateTime Night => TonightAtTheTrack.NightOf(At.ToLocalTime());

    [Fact]
    public void BugHunt29_ObsOpenButNotStreaming_CountsNoLogoTimeAndNoGraphics()
    {
        TenSecondsOfPolls(SponsorStream.Counts(() => false, null, heardOnProgram: false));

        Assert.Empty(SponsorStream.SecondsOn(Night));
        Assert.Empty(SponsorStream.GraphicsOn(Night));
    }

    [Fact]
    public void BugHunt29_WhileStreaming_LogoTimeAndGraphicsAreCounted()
    {
        TenSecondsOfPolls(SponsorStream.Counts(() => true, null, heardOnProgram: false));

        Assert.Equal(10, SponsorStream.SecondsOn(Night)["s1"]);
        Assert.Equal(1, SponsorStream.GraphicsOn(Night)["s1"]);
    }

    [Fact]
    public void BugHunt29_StreamStartsPartWay_OnlyTheStreamingTimeCounts()
    {
        var streaming = false;
        Func<bool> live = () => streaming;

        for (var i = 0; i <= 20; i++)
        {
            streaming = i >= 12;
            WebServerService.CountWhatTheStreamShowed("1", null, "s1", Presented, At.AddSeconds(i),
                counts: SponsorStream.Counts(live, null, heardOnProgram: false));
        }

        // From 12 s to 20 s: the first poll after the start sets the mark.
        Assert.Equal(8, SponsorStream.SecondsOn(Night)["s1"]);
    }

    [Fact]
    public void BugHunt29_AStreamQuestionThatThrows_CountsNothing()
    {
        TenSecondsOfPolls(SponsorStream.Counts(() => throw new InvalidOperationException("OBS link gone"), null, heardOnProgram: false));

        Assert.Empty(SponsorStream.SecondsOn(Night));
    }

    [Fact]
    public void BugHunt29_NotWired_CountsAsBefore()
    {
        TenSecondsOfPolls(SponsorStream.Counts(null, null, heardOnProgram: false));

        Assert.Equal(10, SponsorStream.SecondsOn(Night)["s1"]);
    }

    [Fact]
    public void BugHunt29_ResetForTests_ForgetsTheStreamQuestion()
    {
        Func<bool> mine = () => false;
        SponsorStream.OnTheStream = mine;
        SponsorStream.OnACard = mine;
        SponsorStream.ResetForTests();

        // Not Assert.Null: a main window built by another test may have
        // wired its own since (bug hunt 29 lookback).
        Assert.NotSame(mine, SponsorStream.OnTheStream);
        Assert.NotSame(mine, SponsorStream.OnACard);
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
        // Not heard from OBS yet is null, not "on the program" (lookback).
        Assert.Contains("let offProgram = null;", page);
        Assert.Contains("if (said.length && offProgram === false) said.push('prog=1');", page);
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

    // ------------------------------------------------- lookback (1 Dec 2026)

    [Fact]
    public void Lookback_NoLinkToObs_StillCounts()
    {
        // A club with an overlay added to OBS by hand, and race video off.
        Assert.True(SponsorStream.MaybeStreaming(null));
        Assert.True(SponsorStream.MaybeStreaming(ObsStatus.Off));
        // A link to another PC that dropped.
        Assert.True(SponsorStream.MaybeStreaming(new ObsStatus { Connected = true, Streaming = true, StreamKnown = true }.LinkGone()));
        // Connected, but OBS hasn't said yet.
        Assert.True(SponsorStream.MaybeStreaming(new ObsStatus { Connected = true }));

        TenSecondsOfPolls(SponsorStream.Counts(() => SponsorStream.MaybeStreaming(null), null, heardOnProgram: false));

        Assert.Equal(10, SponsorStream.SecondsOn(Night)["s1"]);
    }

    [Fact]
    public void Lookback_LinkUpAndObsSaysNotStreaming_CountsNothing()
    {
        var notStreaming = new ObsStatus { Connected = true, StreamKnown = true, Streaming = false };

        Assert.False(SponsorStream.MaybeStreaming(notStreaming));
        Assert.True(SponsorStream.MaybeStreaming(notStreaming with { Streaming = true }));

        TenSecondsOfPolls(SponsorStream.Counts(() => SponsorStream.MaybeStreaming(notStreaming), null, heardOnProgram: false));

        Assert.Empty(SponsorStream.SecondsOn(Night));
    }

    [Fact]
    public void Lookback_OverlayLoadedBehindStartingSoon_CountsNothingUntilOnTheProgram()
    {
        // Streaming, HeatCaller has Starting soon on the program, and the
        // page has heard nothing from OBS.
        TenSecondsOfPolls(SponsorStream.Counts(() => true, () => true, heardOnProgram: false));
        Assert.Empty(SponsorStream.SecondsOn(Night));

        // OBS puts the page's scene on: it says so, and is counted.
        Assert.True(SponsorStream.Counts(() => true, () => true, heardOnProgram: true));
        // The race's scene asked for: no card, counted whatever the page heard.
        Assert.True(SponsorStream.Counts(() => true, () => false, heardOnProgram: false));
        // Heard on the program is never counted while OBS says it isn't streaming.
        Assert.False(SponsorStream.Counts(() => false, () => false, heardOnProgram: true));
        // A card question that throws is taken as a card.
        Assert.False(SponsorStream.Counts(() => true, () => throw new InvalidOperationException(), heardOnProgram: false));
        Assert.True(SponsorStream.Counts(() => true, null, heardOnProgram: false));
    }

    [Fact]
    public void Lookback_ACardIsOnTheProgramOnlyWhenHeatCallerCanTell()
    {
        Assert.True(SponsorStream.CardOnProgram(true, "", true, ObsSetupPlan.StartingSoon));
        Assert.True(SponsorStream.CardOnProgram(true, null, true, ObsSetupPlan.BeRightBack));
        // The race's own scenes.
        Assert.False(SponsorStream.CardOnProgram(true, "", true, ""));
        Assert.False(SponsorStream.CardOnProgram(true, "", true, null));
        // No link: HeatCaller can't tell.
        Assert.False(SponsorStream.CardOnProgram(false, "", true, ObsSetupPlan.StartingSoon));
        // A scene change OBS hasn't answered yet: can't tell what it shows.
        Assert.False(SponsorStream.CardOnProgram(true, ObsSetupPlan.StartingSoon, true, ObsSetupPlan.StartingSoon));
        // An overlay added by hand to the club's own scenes: HeatCaller's
        // cards were never put there, so the logo is counted.
        Assert.False(SponsorStream.CardOnProgram(true, "", false, ObsSetupPlan.StartingSoon));
    }

    [Fact]
    public void Lookback_TheLaptopHearsThePageSayItIsOnTheProgram()
    {
        // The page's poll with prog=1 reaches the count as heard on the program.
        var server = Source("WebServerService.cs");
        Assert.Contains("_sponsorUpId, _presentedIds, DateTime.UtcNow, context.Request.QueryString[\"prog\"] == \"1\");", server, StringComparison.Ordinal);
    }

    [Fact]
    public void Lookback_AClosedWindowLetsGoOfItsQuestions_OnlyItsOwn()
    {
        Func<bool> mine = () => true;
        Func<bool> theirs = () => true;

        Assert.Null(SponsorStream.LetGoOf(mine, mine));
        Assert.Same(theirs, SponsorStream.LetGoOf(theirs, mine));
        Assert.Null(SponsorStream.LetGoOf(null, mine));
    }

    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);

            while (dir is not null && !System.IO.File.Exists(Path.Combine(dir.FullName, "check.cmd")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
        }
    }

    private static string Source(string fileName) =>
        System.IO.File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", fileName));
}
