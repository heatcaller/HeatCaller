using System.Diagnostics;
using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// BUG HUNT 30 (1 Dec 2026), the stream's graphics:
///  - O1: the part of the night came from the race's state alone, and a
///    race stays Finished until the next is staged, so "between races"
///    (Up next, the basics, That's it for tonight) only ever showed before
///    the first heat;
///  - O2: the one card in Starting soon, Be right back and That's it for
///    tonight couldn't tell which it was, never said "be right back", and
///    mid-race showed no words at all;
///  - O3: milestone banners arrive after the finish and the looks showed
///    banners only while racing; with the recap's achievements segment on,
///    none was posted at all.
/// The page's rules are run under Node where it is installed (the relay's
/// tests need it anyway); the pins always run.
/// </summary>
public sealed class BugHunt30_OverlaysTests
{
    private static WebServerService Server() =>
        new(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: new AppSettings { DisplayLook = Looks.MidnightKey });

    private static string Page(string layoutId) => Server().BuildBroadcastPage(OverlayLayouts.BuiltIn(layoutId));

    /// <summary>The page's own rules, from RESULT_MS to the end marker, as plain script.</summary>
    private static string Rules(string page)
    {
        var start = page.IndexOf("const RESULT_MS", StringComparison.Ordinal);
        var end = page.IndexOf("/* part rules: end */", StringComparison.Ordinal);

        Assert.True(start > 0 && end > start, "The page's part rules are no longer where this test reads them.");

        return page[start..end];
    }

    /// <summary>Runs <paramref name="cases"/> (a JS array expression) after the page's rules; null without Node.</summary>
    private static JsonElement? RunRules(string page, string cases)
    {
        var file = Path.Combine(Path.GetTempPath(), "hc-bh30-" + Guid.NewGuid().ToString("N")[..8] + ".js");
        File.WriteAllText(file, Rules(page) + "\nconsole.log(JSON.stringify(" + cases + "));\n");

        try
        {
            Process? node;

            try
            {
                node = Process.Start(new ProcessStartInfo("node", $"\"{file}\"")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    // Node writes UTF-8 whatever the console's code page.
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
            }
            catch
            {
                return null;
            }

            if (node is null)
            {
                return null;
            }

            using (node)
            {
                var output = node.StandardOutput.ReadToEnd();
                var error = node.StandardError.ReadToEnd();
                node.WaitForExit(20_000);

                Assert.True(node.ExitCode == 0, error);

                return JsonDocument.Parse(output).RootElement.Clone();
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static string[] Strings(JsonElement result) => result.EnumerateArray().Select(e => e.GetString() ?? "").ToArray();

    // --- O1: between races after a result has had its time ----------------------------------------

    [Fact]
    public void BugHunt30_O1_AFinishedRaceIsBetweenRacesOnceItsResultHasHadItsTime()
    {
        var result = RunRules(Page(OverlayLayouts.AutoId), """
            [partOf('Finished', 0, false), partOf('Finished', RESULT_MS - 1, false), partOf('Finished', RESULT_MS, false),
             partOf('Racing', 0, false), partOf('Staging', 0, false), partOf('Countdown', 0, false), partOf('Idle', 0, false)]
            """);

        if (result is { } r)
        {
            Assert.Equal(["finished", "finished", "between", "racing", "staging", "staging", "between"], Strings(r));
        }
    }

    [Fact]
    public void BugHunt30_O1_TheResultTimeIsTheBigScreensAndTheDemoKeepsItsResult()
    {
        var page = Page(OverlayLayouts.AutoId);

        Assert.Contains("const RESULT_MS = " + (int)AttractMode.ResultTime.TotalMilliseconds + ";", page, StringComparison.Ordinal);
        Assert.Contains("PART = partOf(d.state, DEMO ? 0 : Date.now() - finishedSince, CARD);", page, StringComparison.Ordinal);
        Assert.Contains("if (d.state !== 'Finished') finishedSince = 0;", page, StringComparison.Ordinal);
        Assert.DoesNotContain("PART = partOf(d.state);", page, StringComparison.Ordinal);
    }

    // --- O2: the card says which card it is ----------------------------------------------------------

    [Fact]
    public void BugHunt30_O2_OnlyTheCardIsAlwaysBetweenRaces()
    {
        Assert.Contains("const CARD = true;", Page(OverlayLayouts.BetweenId), StringComparison.Ordinal);
        Assert.Contains("const CARD = false;", Page(OverlayLayouts.AutoId), StringComparison.Ordinal);

        var result = RunRules(Page(OverlayLayouts.BetweenId), "[partOf('Racing', 0, true), partOf('Staging', 0, true), partOf('Finished', 0, true)]");

        if (result is { } r)
        {
            Assert.Equal(["between", "between", "between"], Strings(r));
        }
    }

    [Fact]
    public void BugHunt30_O2_TheCardKnowsTheThreeScenesByOBSsNames()
    {
        var result = RunRules(Page(OverlayLayouts.BetweenId), $$"""
            [cardOf({{JsonSerializer.Serialize(ObsSetupPlan.StartingSoon)}}), cardOf({{JsonSerializer.Serialize(ObsSetupPlan.BeRightBack)}}),
             cardOf({{JsonSerializer.Serialize(ObsSetupPlan.ThatsIt)}}), cardOf({{JsonSerializer.Serialize(ObsSetupPlan.Racing)}}),
             cardOf('constructor'), cardOf(undefined)]
            """);

        if (result is { } r)
        {
            Assert.Equal(["soon", "brb", "end", "", "", ""], Strings(r));
        }
    }

    [Fact]
    public void BugHunt30_O2_BeRightBackSaysSoAndMidRaceTheCardIsNeverWordless()
    {
        var result = RunRules(Page(OverlayLayouts.BetweenId), """
            [cardWords('brb', 'Idle', 2, true), cardWords('brb', 'Racing', 2, true), cardWords('', 'Racing', 2, true),
             cardWords('', 'Staging', 2, true), cardWords('soon', 'Idle', 0, true), cardWords('end', 'Finished', 5, true),
             cardWords('', 'Idle', 0, false), cardWords('', 'Finished', 5, false), cardWords('', 'Finished', 5, true)]
            """);

        if (result is not { } r)
        {
            return;
        }

        var words = r.EnumerateArray().ToList();
        string Head(int i) => words[i].GetProperty("head").GetString()!;

        Assert.Equal("Be right back", Head(0));
        Assert.True(words[0].GetProperty("list").GetBoolean(), "between heats, Be right back still says what's up next");
        Assert.Equal("Be right back", Head(1));
        Assert.False(words[1].GetProperty("list").GetBoolean(), "mid-race, Be right back doesn't list the races to come");
        Assert.Contains("back in a moment", words[1].GetProperty("line").GetString(), StringComparison.Ordinal);

        // OBS hasn't said which card: a race on means the picture went.
        Assert.Equal("Be right back", Head(2));
        Assert.Equal("Be right back", Head(3));

        Assert.Equal("Starting soon", Head(4));
        Assert.Equal("That's it for tonight", Head(5));
        Assert.True(words[5].GetProperty("end").GetBoolean());
        Assert.Contains("Thanks for watching", words[5].GetProperty("line").GetString(), StringComparison.Ordinal);

        Assert.Equal("Starting soon", Head(6));
        Assert.Equal("That's it for tonight", Head(7));
        Assert.Equal("Back shortly · up next", Head(8));
    }

    [Fact]
    public void BugHunt30_O2_TheCardFollowsTheSceneOBSSaysIsOn()
    {
        var page = Page(OverlayLayouts.BetweenId);

        Assert.Contains("window.obsstudio.getCurrentScene(", page, StringComparison.Ordinal);
        Assert.Contains("addEventListener('obsSceneChanged'", page, StringComparison.Ordinal);
        Assert.Contains("cardWords(cardScene, d.state,", page, StringComparison.Ordinal);
    }

    [Fact]
    public void BugHunt30_O2_SetUpOBSLetsTheCardReadWhichSceneIsOn()
    {
        var plan = ObsSetupPlan.Build(new ObsSetupInputs
        {
            SamePc = true,
            OverlayUrl = "http://localhost:8080/overlay/auto",
            TopTailUrl = "http://localhost:8080/overlay/between",
            CurrentCollection = "Untitled",
            Collections = ["Untitled"],
        });

        var card = plan.Steps
            .Where(s => s.RequestType == "CreateInput")
            .Select(s => JsonSerializer.SerializeToElement(s.Data))
            .Single(d => d.GetProperty("inputName").GetString() == ObsSetupPlan.CardInput);

        // OBS's "Read access to user information": the current scene, nothing that changes OBS.
        Assert.Equal(2, card.GetProperty("inputSettings").GetProperty("webpage_control_level").GetInt32());
    }

    // --- O3: milestone banners -----------------------------------------------------------------------

    [Fact]
    public void BugHunt30_O3_AMilestoneIsShownWhateverThePartOfTheNight()
    {
        var result = RunRules(Page(OverlayLayouts.AutoId), """
            [momentWanted('milestone', { on: true, during: ['racing'] }, false, 'finished'),
             momentWanted('milestone', { on: true, during: ['racing'] }, false, 'between'),
             momentWanted('lead', { on: true, during: ['racing'] }, false, 'finished'),
             momentWanted('lead', { on: true, during: ['racing'] }, false, 'racing'),
             momentWanted('milestone', { on: true, during: [] }, true, 'racing'),
             momentWanted('milestone', { on: false, during: [] }, false, 'racing'),
             momentWanted('milestone', undefined, false, 'racing')]
            """);

        if (result is { } r)
        {
            Assert.Equal([true, true, false, true, false, false, false], r.EnumerateArray().Select(e => e.GetBoolean()).ToArray());
        }
    }

    [Fact]
    public void BugHunt30_O3_ThePageQueuesMomentsByKind()
    {
        var page = Page(OverlayLayouts.AutoId);

        Assert.Contains("if (!first && momentWanted(m.kind, PARTS.moment, hide.includes('moment'), PART)) {", page, StringComparison.Ordinal);
        Assert.DoesNotContain("if (!first && want('moment')) {", page, StringComparison.Ordinal);
    }

    private static AnnouncementService Announcer()
    {
        var profiles = ProfileStore.Load();
        profiles.Upsert(new DriverProfile { Transponder = "301", DriverName = "Mia Kent" });

        var voice = VoiceSettingsStore.Load();
        foreach (var config in voice.Current.Events.Values)
        {
            config.Enabled = false;
            config.EnabledInPractice = false;
        }

        var sounds = SoundEffectsStore.Load();
        foreach (var effect in sounds.Current.Effects.Values)
        {
            effect.Enabled = false;
        }

        return new AnnouncementService(profiles, voice, sounds);
    }

    [Fact]
    public void BugHunt30_O3_AMilestoneBannerGoesUpWithoutTheVoice()
    {
        var announcer = Announcer();
        var posted = new List<BroadcastMoment>();
        announcer.MomentHappened += posted.Add;

        announcer.PostMilestoneBanner("301", "On the Box");
        announcer.PostMilestoneBanner(Ghosts.Prefix + "1", "On the Box");
        announcer.PostMilestoneBanner("301", " ");

        var banner = Assert.Single(posted);
        Assert.Equal("milestone", banner.Kind);
        Assert.Contains("Mia Kent", banner.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void BugHunt30_O3_ACallForABannerAlreadyUpDoesNotPostASecond()
    {
        var announcer = Announcer();
        var posted = new List<BroadcastMoment>();
        announcer.MomentHappened += posted.Add;

        announcer.NotifyAchievement("301", "On the Box", banner: false);
        Assert.Empty(posted);

        announcer.NotifyAchievement("301", "On the Box");
        Assert.Single(posted);
    }

    private static string AfterRaceSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", "RaceControlControl.AfterRace.cs")).ReplaceLineEndings("\n");
    }

    [Fact]
    public void BugHunt30_O3_BadgesHeldForTheRecapStillPutTheirBannersUp()
    {
        var source = AfterRaceSource();

        var decided = source.IndexOf("_honours = PlanHonours(unlocks, record);", StringComparison.Ordinal);
        var banners = source.IndexOf("_announcer.PostMilestoneBanner(unlock.Transponder, unlock.Badge.Name);", decided, StringComparison.Ordinal);
        var returned = source.IndexOf("return;", decided, StringComparison.Ordinal);

        Assert.True(decided > 0 && banners > decided && banners < returned,
            "The badges kept for the achievements segment no longer put their banners up before AwardAchievements returns.");

        // The calls made later, when the segment never came, don't post them again.
        Assert.Equal(2, source.Split("_announcer.NotifyAchievement(unlock.Transponder, unlock.Badge.Name, banner: false);").Length - 1);
    }
}
