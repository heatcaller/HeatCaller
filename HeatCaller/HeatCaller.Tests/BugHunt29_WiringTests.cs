using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 29 (1 Dec 2026), the pieces joined after the four fixers: the
/// sponsors' logo time asks OBS whether it streams (R1), and last night's
/// That's it for tonight is let go at 6am (C1, lookback).
/// </summary>
public sealed class BugHunt29_WiringTests
{
    [Fact]
    public void R1_The_window_tells_the_sponsor_count_to_ask_whether_obs_streams()
    {
        var pages = Source("MainForm.Pages.cs");

        // Bug hunt 29 lookback: refused only when the link is up and OBS says
        // it isn't streaming, and not while HeatCaller has a card on the program.
        Assert.Contains("Func<bool> onTheStream = () => SponsorStream.MaybeStreaming(_obsLink?.Status);", pages, StringComparison.Ordinal);
        Assert.Contains("SponsorStream.CardOnProgram(link.Status.Connected, link.UnconfirmedScene, _obsCollectionCurrent, _streamFlow?.TopTailWanted);", pages, StringComparison.Ordinal);
        Assert.Contains("SponsorStream.OnTheStream = onTheStream;", pages, StringComparison.Ordinal);
        Assert.Contains("SponsorStream.OnACard = onACard;", pages, StringComparison.Ordinal);
        Assert.DoesNotContain("_obsLink?.Status is { Connected: true, Streaming: true }", pages, StringComparison.Ordinal);
    }

    [Fact]
    public void Lookback_A_closed_window_lets_go_of_the_sponsor_questions()
    {
        // Bug hunt 29 lookback: every test that builds a whole main window
        // left its questions wired after the window was gone.
        var pages = Source("MainForm.Pages.cs");

        Assert.Contains("Disposed += (_, _) => SponsorStream.LetGo(onTheStream, onACard);", pages, StringComparison.Ordinal);
    }

    [Fact]
    public void C1_Thats_it_for_tonight_is_let_go_on_the_next_race_night()
    {
        var friday = new DateTime(2026, 12, 4);
        var saturday = new DateTime(2026, 12, 5);

        Assert.Equal(ObsSetupPlan.ThatsIt, StreamNightRules.TopTailStillWanted(ObsSetupPlan.ThatsIt, friday, friday));
        Assert.Equal(string.Empty, StreamNightRules.TopTailStillWanted(ObsSetupPlan.ThatsIt, friday, saturday));
    }

    [Fact]
    public void C1_Starting_soon_and_be_right_back_are_not_let_go_at_6am()
    {
        var friday = new DateTime(2026, 12, 4);
        var saturday = new DateTime(2026, 12, 5);

        Assert.Equal(ObsSetupPlan.StartingSoon, StreamNightRules.TopTailStillWanted(ObsSetupPlan.StartingSoon, friday, saturday));
        Assert.Equal(ObsSetupPlan.BeRightBack, StreamNightRules.TopTailStillWanted(ObsSetupPlan.BeRightBack, friday, saturday));
        Assert.Equal(string.Empty, StreamNightRules.TopTailStillWanted(string.Empty, friday, saturday));
    }

    [Fact]
    public void C1_The_nights_wanted_card_goes_through_the_6am_rule()
    {
        var flow = Source("StreamNightFlow.cs");

        Assert.Contains("get => StreamNightRules.TopTailStillWanted(_topTailWanted, _topTailNight, StreamTonight.NightOf(_p.UtcNow()));", flow, StringComparison.Ordinal);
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
