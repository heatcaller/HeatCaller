using System.Diagnostics;
using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// BUG HUNT 31 (1 Dec 2026), the stream's graphics:
///  - O1: the hunt 30 release notes said Race night (auto) puts up "That's
///    it for tonight" by itself once the night is over. It can't tell the
///    last race from a break (a race stays Finished until the next is
///    staged), so a race left on its result never brings them up; a race
///    reset to idle with nothing next does, and so does Stop on the Stream
///    page. The words are corrected and the page's rule is pinned as it is;
///  - O2: the corner bug went by the race's state, so after the first heat
///    it showed the last race and "Won by" all break and never "Up next";
///  - O3: captions ignored the look's "shows in" setting.
/// The page's rules are run under Node where it is installed; the pins
/// always run.
/// </summary>
public sealed class BugHunt31_OverlaysTests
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
        var file = Path.Combine(Path.GetTempPath(), "hc-bh31-" + Guid.NewGuid().ToString("N")[..8] + ".js");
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

    private static bool[] Bools(JsonElement result) => result.EnumerateArray().Select(e => e.GetBoolean()).ToArray();

    private static string RepoRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("Couldn't find the repo root (check.cmd) above the test folder.");
    }

    // --- O1: the closing words, as they really are ---------------------------------------------------

    [Fact]
    public void BugHunt31_O1_TheReleaseNotesNoLongerSayTheClosingWordsComeByThemselves()
    {
        var notes = File.ReadAllText(Path.Combine(RepoRoot(), "website", "docs", "release-notes.md"));
        var hunt30 = notes.IndexOf("**Bug hunt 30:", StringComparison.Ordinal);
        Assert.True(hunt30 >= 0, "The bug hunt 30 entry is no longer in the release notes.");

        var bullet = notes[hunt30..].Split('\n').First(l => l.Contains("**Between races on the stream.**", StringComparison.Ordinal));

        Assert.DoesNotContain("The night's last card waits until the night is really over", bullet, StringComparison.Ordinal);
        Assert.DoesNotContain("**That's it for tonight** never came. They now come back", bullet, StringComparison.Ordinal);
        // WHY (1 Dec 2026, bug hunt 31 lookback OL1): the first correction
        // said only Stop puts the closing words up, but the page puts them up
        // itself once a race is reset to idle with nothing seeded next
        // (nightOver('Idle', raced, false), pinned below), so a director who
        // pressed Reset after the last heat saw what the notes said couldn't
        // happen. The notes name both ways now.
        Assert.DoesNotContain("doesn't put up **That's it for tonight** by itself", bullet, StringComparison.Ordinal);
        Assert.Contains("a last race left on its result doesn't bring up **That's it for tonight**", bullet, StringComparison.Ordinal);
        Assert.Contains("put back with **Reset** in Race Control and nothing is seeded next", bullet, StringComparison.Ordinal);
        Assert.Contains("a reset between rounds at a club with no program does the same", bullet, StringComparison.Ordinal);
        Assert.Contains("press **Stop** on the **Stream** page", bullet, StringComparison.Ordinal);
    }

    [Fact]
    public void BugHunt31_O1_ALastRaceLeftFinishedIsNotTakenForTheEndOfTheNight()
    {
        // What the corrected words describe: Finished never counts as the
        // night over (bug hunt 30 OL1), only a race reset to idle does.
        var result = RunRules(Page(OverlayLayouts.AutoId), """
            [nightOver('Finished', 5, false), nightOver('Idle', 5, false), nightOver('Idle', 5, true), nightOver('Idle', 0, false)]
            """);

        if (result is { } r)
        {
            Assert.Equal([false, true, false, false], Bools(r));
        }
    }

    // --- O2: the corner bug goes by the part of the night --------------------------------------------

    [Fact]
    public void BugHunt31_O2_TheCornerBugSaysUpNextOnceTheResultHasHadItsTime()
    {
        var result = RunRules(Page("corner"), """
            [bugShows('racing', ''), bugShows('staging', ''), bugShows('finished', 'Heat 2'),
             bugShows(partOf('Finished', RESULT_MS, false), '7:40 pm  •  Stock  •  Heat 2'),
             bugShows(partOf('Finished', RESULT_MS, false), ''),
             bugShows(partOf('Idle', 0, false), 'Heat 1')]
            """);

        if (result is { } r)
        {
            Assert.Equal(["race", "race", "race", "next", "", "next"], Strings(r));
        }
    }

    [Fact]
    public void BugHunt31_O2_TheCornerBugNoLongerReadsTheRaceStateStraight()
    {
        var page = Page("corner");

        Assert.Contains("const bugWhat = want('bug') ? bugShows(PART, d.onDeck) : '';", page, StringComparison.Ordinal);
        Assert.Contains("if (bugWhat === 'race'){", page, StringComparison.Ordinal);
        Assert.DoesNotContain("want('bug') && (onTrack || PART === 'staging' || d.onDeck)", page, StringComparison.Ordinal);
    }

    // --- O3: captions keep to the look's parts of the night ------------------------------------------

    [Fact]
    public void BugHunt31_O3_CaptionsKeepToTheLooksPartsOfTheNight()
    {
        var result = RunRules(Page(OverlayLayouts.AutoId), """
            [captionWanted({ on: true, during: ['racing'] }, false, 'racing'),
             captionWanted({ on: true, during: ['racing'] }, false, 'between'),
             captionWanted({ on: true, during: ['racing'] }, true, 'finished'),
             captionWanted({ on: true, during: [] }, false, 'between'),
             captionWanted({ on: true }, false, 'staging'),
             captionWanted({ on: false, during: ['racing'] }, true, 'between'),
             captionWanted(undefined, true, 'between'),
             captionWanted({ on: false, during: [] }, false, 'racing')]
            """);

        if (result is { } r)
        {
            Assert.Equal([true, false, false, true, true, true, true, false], Bools(r));
        }
    }

    [Fact]
    public void BugHunt31_O3_CaptionsAreCheckedAfterThePartIsKnownAndStillCountLinesNotShown()
    {
        var page = Page(OverlayLayouts.AutoId);

        // Shown after this poll's part is worked out, not the last poll's.
        var part = page.IndexOf("PART = partOf(d.state, DEMO ? 0 : Date.now() - finishedSince, CARD);", StringComparison.Ordinal);
        var captions = page.IndexOf("showCaptions(d.captions);", StringComparison.Ordinal);
        Assert.True(part > 0 && captions > part, "Captions must be shown after the part of the night is worked out.");
        Assert.Equal(captions, page.LastIndexOf("showCaptions(d.captions);", StringComparison.Ordinal));

        // The look's setting is asked, a line up comes off, and a line not
        // shown is still counted as said before the page returns.
        Assert.Contains("const wanted = captionWanted(PARTS.captions, params.get('captions') === '1', PART);", page, StringComparison.Ordinal);
        Assert.Contains("if (!wanted){ clearTimeout(captionTimer); el.classList.remove('show'); }", page, StringComparison.Ordinal);
        var seen = page.IndexOf("captionSeen = newest.n;", StringComparison.Ordinal);
        var stop = page.IndexOf("if (!wanted) return;", StringComparison.Ordinal);
        Assert.True(seen > 0 && stop > seen, "A caption not shown must still be counted as said.");
    }
}
