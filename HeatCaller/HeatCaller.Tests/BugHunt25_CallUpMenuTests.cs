namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #25, Call Up's right-click and the phone's MORE CALLS: one
/// marshal was found by the name the announcer says, and the first with that
/// name was taken. With two marshals said the same way (a father and son, two
/// drivers called Chris), picking "Chris - Turn 4" said "Chris, you're
/// marshalling Turn 1" and answered "Called Chris to Turn 1." - the wrong
/// corner. A shared name is now picked with its post.
/// </summary>
public sealed class BugHunt25_CallUpMenuTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);

    private static GapFacts TwoCalledChris() => new()
    {
        NextId = "r3",
        Round = "Heat 3",
        ClassName = "Box Stock",
        Drivers = new[] { "Sam", "Bill" },
        Marshals = new[] { ("Chris", "Turn 1"), ("Sam", "Turn 2"), ("Chris", "Turn 4") },
        Upcoming = new[] { new GapRace("r3", "Heat 3", "Box Stock", new[] { "Sam", "Bill" }, T0.AddMinutes(3)) },
    };

    [Fact]
    public void BugHunt25_25_a_shared_name_is_picked_with_its_post_and_a_name_nobody_shares_stays_bare()
    {
        var posted = TwoCalledChris().Marshals;

        Assert.Equal("Chris - Turn 1", RaceControlControl.MarshalPick(posted[0], posted));
        Assert.Equal("Sam", RaceControlControl.MarshalPick(posted[1], posted));
        Assert.Equal("Chris - Turn 4", RaceControlControl.MarshalPick(posted[2], posted));
    }

    [Fact]
    public void BugHunt25_25_picking_the_second_chris_sends_him_to_his_own_post()
    {
        var facts = TwoCalledChris();

        var second = RaceControlControl.MenuCall(CallUpChoice.MarshalOne, "Chris - Turn 4", facts, GapRules.Default, T0);
        Assert.Null(second.Refusal);
        Assert.Equal("Chris, you're marshalling Turn 4 for Heat 3. Out to your post please.", second.Text);
        Assert.Equal("Called Chris to Turn 4.", second.Answer);

        var first = RaceControlControl.MenuCall(CallUpChoice.MarshalOne, "Chris - Turn 1", facts, GapRules.Default, T0);
        Assert.Equal("Chris, you're marshalling Turn 1 for Heat 3. Out to your post please.", first.Text);

        // Not the same call said again: each has its own few seconds' guard.
        Assert.NotEqual(first.Key, second.Key);

        var gap = new GapState();
        gap.SaidByHand(first.Key, T0);
        Assert.NotNull(gap.WhyNotSayAgain(first.Key, first.What, T0.AddSeconds(5)));
        Assert.Null(gap.WhyNotSayAgain(second.Key, second.What, T0.AddSeconds(5)));
    }

    [Fact]
    public void BugHunt25_25_a_bare_name_two_marshals_share_is_refused_not_guessed()
    {
        var line = RaceControlControl.MenuCall(CallUpChoice.MarshalOne, "Chris", TwoCalledChris(), GapRules.Default, T0);

        Assert.Equal("More than one marshal for Heat 3 is called Chris. Pick the one you mean by their post.", line.Refusal);
        Assert.Equal(string.Empty, line.Text);
    }

    [Fact]
    public void BugHunt25_25_a_marshal_whose_name_nobody_shares_is_called_as_before()
    {
        var sam = RaceControlControl.MenuCall(CallUpChoice.MarshalOne, "Sam", TwoCalledChris(), GapRules.Default, T0);

        Assert.Null(sam.Refusal);
        Assert.Equal("Called Sam to Turn 2.", sam.Answer);
        Assert.Equal("marshal:Sam", sam.Key);
    }

    [Fact]
    public void BugHunt25_25_the_phones_more_calls_sends_each_chris_back_with_his_post_and_shows_his_own_words()
    {
        var calls = RemoteCalls.Of(TwoCalledChris(), GapRules.Default, T0, whereWeAreSaid: false, whyNotWhereWeAreAgain: null, muted: false);

        var turn4 = Assert.Single(calls, c => c.Label == "Chris - Turn 4");
        Assert.Equal("callup:marshal:Chris - Turn 4", turn4.Action);
        Assert.True(turn4.Enabled);
        Assert.Equal("Chris, you're marshalling Turn 4 for Heat 3. Out to your post please.", turn4.Words);

        var turn1 = Assert.Single(calls, c => c.Label == "Chris - Turn 1");
        Assert.Equal("callup:marshal:Chris - Turn 1", turn1.Action);
        Assert.Equal("Chris, you're marshalling Turn 1 for Heat 3. Out to your post please.", turn1.Words);

        Assert.Contains(calls, c => c.Action == "callup:marshal:Sam");

        // What the phone sends back is what Race Control runs, and it finds the one marshal.
        var sent = RemoteCalls.Parse(turn4.Action);
        Assert.Equal(("marshal", "Chris - Turn 4"), sent);
        Assert.Equal("Called Chris to Turn 4.",
            RaceControlControl.MenuCall(CallUpChoice.MarshalOne, sent!.Value.Who, TwoCalledChris(), GapRules.Default, T0).Answer);
    }

    [Fact]
    public void BugHunt25_25_the_laptops_menu_passes_the_pick_not_the_bare_name()
    {
        var gap = Source("RaceControlControl.BetweenRaces.cs");

        Assert.Contains("posted.Select(m => (MarshalPick(m, posted),", gap, StringComparison.Ordinal);
        Assert.Contains("pick => Answer(CallUpNow(CallUpChoice.MarshalOne, pick)));", gap, StringComparison.Ordinal);
    }

    private static string Source(string fileName)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "check.cmd")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine(folder!.FullName, "HeatCaller", "HeatCaller", fileName)).Replace("\r\n", "\n");
    }
}
