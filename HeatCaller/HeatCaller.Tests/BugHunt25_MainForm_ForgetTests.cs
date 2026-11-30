namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #7 (29 Nov 2026), Forget this driver: forgetting a driver
/// while the club website's address was paused after a restore never owed
/// the relay anything, because a paused address reads as "not set up". The
/// question had said "It is taken off the club website too", the badge
/// codes went with the profile, and the driver's records online stayed for
/// good. A paused address now still owes the forget.
/// </summary>
public sealed class BugHunt25_MainForm_ForgetTests
{
    [Theory]
    [InlineData(true, false, true)]   // set up: owed, as before
    [InlineData(false, true, true)]   // paused after a restore: owed, sent once the address is checked
    [InlineData(true, true, true)]
    [InlineData(false, false, false)] // no club website at all: nothing online to remove
    public void A_forgotten_driver_is_owed_to_the_relay_while_its_address_is_only_paused(bool configured, bool paused, bool owed)
    {
        Assert.Equal(owed, MainForm.OwesRelayForget(configured, paused));
    }

    [Fact]
    public void Forget_asks_that_rule_and_says_when_the_forget_has_to_wait()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.Forget.cs"));
        var forget = source[source.IndexOf("internal DriverForget.Outcome ForgetDriverEverywhere(", StringComparison.Ordinal)..];
        forget = forget[..forget.IndexOf("internal static bool OwesRelayForget(", StringComparison.Ordinal)];

        Assert.Contains("var paused = RestoredSettings.IsHeld(RestoredSettings.Part.PublishRelay);", forget);
        Assert.Contains("var owed = OwesRelayForget(_relayPublisher.Status.Configured, paused);", forget);
        Assert.DoesNotContain("if (_relayPublisher.Status.Configured)", forget);

        var asked = forget.IndexOf("if (owed)", StringComparison.Ordinal);
        var added = forget.IndexOf("_settings.RelayForgetsOwed.Add(", StringComparison.Ordinal);
        var saved = forget.IndexOf("_settings.Save();", StringComparison.Ordinal);

        Assert.True(asked > 0 && added > asked && saved > added, "the forget is owed and saved before anything is sent");
        Assert.Contains("OnClientRawMessage(\"[privacy] \" + ForgetWaitsForAddress);", forget);
    }

    [Fact]
    public void The_waiting_line_says_what_to_do_in_the_pages_own_words()
    {
        Assert.Contains("Club Website page", MainForm.ForgetWaitsForAddress);
        Assert.Contains("Save or Test Connection", MainForm.ForgetWaitsForAddress);
        Assert.Contains("still online", MainForm.ForgetWaitsForAddress);

        // The same two buttons the page's own paused line names.
        Assert.Contains("Save or Test Connection", RestoredSettings.PublishRelayMessage);
    }

    [Fact]
    public void The_owed_forgets_still_wait_for_an_address_that_is_set_up_before_they_are_sent()
    {
        // Nothing is sent to a paused address: the send is the same one
        // that runs on the roster tick once the address is confirmed.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.Forget.cs"));
        var send = source[source.IndexOf("private async void SendOwedRelayForgets()", StringComparison.Ordinal)..];

        Assert.Contains("|| !_relayPublisher.Status.Configured)", send);
        Assert.Contains("partial void RosterTickForget() => SendOwedRelayForgets();", source);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root.");
    }
}
