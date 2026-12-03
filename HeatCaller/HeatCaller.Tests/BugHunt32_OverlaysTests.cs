using System.Diagnostics;
using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// BUG HUNT 32 (1 Dec 2026), the stream's graphics:
///  - O1: a graphic left on Auto went by the race's state alone, so on the
///    Broadcast look the podium, positions, ticker and race box stayed up
///    all break, unlike what the Studio says Auto means;
///  - O2: with the Results table on the stream, Edit the graphics opened
///    Race night (auto), and Look: read "0 of 0 graphics showing.";
///  - O3: a reload of the overlay page during a break put the last result
///    back for another 45 s.
/// The page's rules are run under Node where it is installed; the pins
/// always run.
/// </summary>
public sealed class BugHunt32_OverlaysTests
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

    /// <summary>The page's want(), as plain script.</summary>
    private static string Want(string page)
    {
        var start = page.IndexOf("function want(part){", StringComparison.Ordinal);
        var end = page.IndexOf("// Moved by the layout", start, StringComparison.Ordinal);

        Assert.True(start > 0 && end > start, "The page's want() is no longer where this test reads it.");

        return page[start..end];
    }

    /// <summary>Runs <paramref name="script"/> then prints <paramref name="cases"/> (a JS expression); null without Node.</summary>
    private static JsonElement? Run(string script, string cases)
    {
        var file = Path.Combine(Path.GetTempPath(), "hc-bh32-" + Guid.NewGuid().ToString("N")[..8] + ".js");
        File.WriteAllText(file, script + "\nconsole.log(JSON.stringify(" + cases + "));\n");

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

    private static bool[] Bools(JsonElement result) => result.EnumerateArray().Select(e => e.GetBoolean()).ToArray();

    private static readonly (OverlayDuring Part, string Name)[] Parts =
    [
        (OverlayDuring.Staging, "staging"),
        (OverlayDuring.Racing, "racing"),
        (OverlayDuring.Finished, "finished"),
        (OverlayDuring.Between, "between"),
    ];

    // --- O1: Auto keeps to the parts the Studio says ------------------------------------------------

    [Fact]
    public void BugHunt32_O1_AutoOnThePageMatchesWhatTheStudioSaysForEveryGraphic()
    {
        var kinds = Enum.GetValues<OverlayElementKind>();
        var calls = string.Join(",", kinds.SelectMany(k => Parts.Select(p => $"autoShows('{OverlayLayouts.ElementName(k)}', '{p.Name}')")));
        var result = Run(Rules(Page(OverlayLayouts.BroadcastId)), "[" + calls + "]");

        if (result is { } r)
        {
            var expected = kinds.SelectMany(k => Parts.Select(p => OverlayEditorForm.NaturalParts(k).HasFlag(p.Part))).ToArray();
            Assert.Equal(expected, Bools(r));
        }
    }

    [Fact]
    public void BugHunt32_O1_TheBroadcastResultGoesOnceItHasHadItsTime()
    {
        var page = Page(OverlayLayouts.BroadcastId);
        var parts = OverlayLayouts.ScriptJson(OverlayLayouts.BuiltIn(OverlayLayouts.BroadcastId)!);
        var script = Rules(page) + "\nconst hide = [];\nconst PARTS = (" + parts + ").elements;\nlet PART = 'between';\n" + Want(page);

        // The old page said true for all of these in the break.
        var result = Run(script, """
            (() => {
              const out = [];
              PART = partOf('Finished', 1000, false);
              out.push(want('podium'), want('tower'));
              PART = partOf('Finished', RESULT_MS, false);
              out.push(want('podium'), want('tower'), want('grid'), want('mark'));
              PART = partOf('Racing', 0, false);
              out.push(want('tower'), want('battle'), want('podium'));
              return out;
            })()
            """);

        if (result is { } r)
        {
            Assert.Equal([true, true, false, false, false, true, true, true, false], Bools(r));
        }
    }

    [Fact]
    public void BugHunt32_O1_AChosenPartStillWinsOverAuto()
    {
        var page = Page(OverlayLayouts.BroadcastId);
        var script = Rules(page) + "\nconst hide = [];\nconst PARTS = { tower: { on: true, during: ['between'] }, podium: { on: true, during: [] } };\nlet PART = 'between';\n" + Want(page);

        var result = Run(script, "[want('tower'), want('podium')]");

        if (result is { } r)
        {
            Assert.Equal([true, false], Bools(r));
        }
    }

    [Fact]
    public void BugHunt32_O1_WantAsksAutoShowsForAGraphicLeftOnAuto()
    {
        Assert.Contains("return autoShows(part, PART);", Want(Page(OverlayLayouts.BroadcastId)), StringComparison.Ordinal);
    }

    [Fact]
    public void BugHunt32_O1_TheRaceBoxOnAutoIsNotWarnedAboutOverUpNext()
    {
        static OverlayElement At(OverlayElementKind kind, double y) =>
            new() { Kind = kind, Anchor = OverlayAnchor.TopRight, X = 2, Y = y, Scale = 1, During = OverlayDuring.Always, On = true };

        // The race box and Up next never show together, so no warning.
        var layout = new OverlayLayout { Id = "bh32", Name = "Ours", Elements = new() { At(OverlayElementKind.Status, 2), At(OverlayElementKind.Schedule, 3) } };
        Assert.Empty(OverlayOverlap.Warnings(layout, OverlayEditorForm.KindWords));

        // The race box and the sponsor do, at the grid, the race and the result.
        layout.Elements[1] = At(OverlayElementKind.Sponsor, 3);
        Assert.NotEmpty(OverlayOverlap.Warnings(layout, OverlayEditorForm.KindWords));
    }

    // --- O2: the Results table on the Stream page ---------------------------------------------------

    [Fact]
    public void BugHunt32_O2_EditTheGraphicsIsOffForTheResultsTable()
    {
        Assert.False(MainForm.CanEditLook(OverlayLayouts.BuiltIn(OverlayLayouts.ResultsId)));
        Assert.False(MainForm.CanEditLook(null));
        Assert.True(MainForm.CanEditLook(OverlayLayouts.BuiltIn(OverlayLayouts.AutoId)));
        Assert.True(MainForm.CanEditLook(OverlayLayouts.BuiltIn(OverlayLayouts.BroadcastId)));
    }

    [Fact]
    public void BugHunt32_O2_LookSaysWhatTheResultsTableIsNotZeroOfZero()
    {
        var words = MainForm.LookWords(OverlayLayouts.BuiltIn(OverlayLayouts.ResultsId));

        Assert.DoesNotContain("0 of 0", words, StringComparison.Ordinal);
        Assert.Contains("no graphics of its own to edit", words, StringComparison.Ordinal);
        Assert.Contains("Make a copy", words, StringComparison.Ordinal);
        Assert.Equal("Follows the race by itself. Picking another look puts it on the stream now.", MainForm.LookWords(OverlayLayouts.BuiltIn(OverlayLayouts.AutoId)));
        Assert.StartsWith("8 of 9 graphics showing.", MainForm.LookWords(OverlayLayouts.BuiltIn(OverlayLayouts.BroadcastId)), StringComparison.Ordinal);
    }

    [Fact]
    public void BugHunt32_O2_TheStudioIsNotOpenedOnTheResultsTable()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamPage.cs"));
        var open = source.IndexOf("private void OpenStudio(", StringComparison.Ordinal);
        var guard = source.IndexOf("if (!copyFirst && (layoutId ?? look?.Id) == OverlayLayouts.ResultsId)", open, StringComparison.Ordinal);
        var build = source.IndexOf("_studio = new OverlayEditorForm(", open, StringComparison.Ordinal);

        Assert.True(open > 0 && guard > open && build > guard, "OpenStudio must stop before building the Studio for the Results table.");
        Assert.Contains("edit.Enabled = CanEditLook(look);", source, StringComparison.Ordinal);
    }

    // --- O3: a reload keeps the result's time -------------------------------------------------------

    [Fact]
    public void BugHunt32_O3_AReloadCarriesOnFromWhenTheResultWentUp()
    {
        var result = Run(Rules(Page(OverlayLayouts.BroadcastId)), """
            (() => {
              const saved = { since: 1000 };
              // Reloaded after the result had its time: still between races.
              const same = resultClock('Finished', saved, 1000 + RESULT_MS + 5);
              const fresh = resultClock('Finished', null, 5000);
              const future = resultClock('Finished', { since: 99999 }, 5000);
              const junk = resultClock('Finished', 7, 5000);
              return [same.since === 1000,
                      partOf('Finished', (1000 + RESULT_MS + 5) - same.since, false) === 'between',
                      fresh.since === 5000, future.since === 5000, junk.since === 5000,
                      resultClock('Staging', saved, 5000) === null];
            })()
            """);

        if (result is { } r)
        {
            Assert.Equal([true, true, true, true, true, true], Bools(r));
        }
    }

    [Fact]
    public void BugHunt32_O3_TheResultsTimeIsKeptInTheSourcesSession()
    {
        var page = Page(OverlayLayouts.BroadcastId);

        Assert.Contains("try { resultSeen = JSON.parse(sessionStorage.getItem(RESULT_KEY) || 'null'); } catch (e) { resultSeen = null; }", page, StringComparison.Ordinal);
        Assert.Contains("const clockNow = resultClock(d.state, resultSeen, Date.now());", page, StringComparison.Ordinal);
        Assert.Contains("finishedSince = resultSeen ? resultSeen.since : 0;", page, StringComparison.Ordinal);
        Assert.DoesNotContain("else if (!finishedSince) finishedSince = Date.now();", page, StringComparison.Ordinal);
        Assert.Contains("PART = partOf(d.state, DEMO ? 0 : Date.now() - finishedSince, CARD);", page, StringComparison.Ordinal);
    }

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
}
