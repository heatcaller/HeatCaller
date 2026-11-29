using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Call Up's right-click choices on the phone remote, MORE CALLS (29 Nov
/// 2026, Asher: step 6 of plans/call-up-menu-plan.md, "yes, build it").
///
/// The list and the commands are pure (RemoteCalls) and tested here without
/// a window; the server's two ends are tested over a real socket; Race
/// Control's side and the page are source checks, as Race Control cannot be
/// built in a test.
/// </summary>
public sealed class RemoteCallMenuTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);

    private static GapRace Race(string id, string round, string className, DateTime? due, params string[] drivers) =>
        new(id, round, className, drivers, due);

    /// <summary>Five races six minutes apart, two marshals, two drivers still to pass tech, one not checked in.</summary>
    private static GapFacts Night() => new()
    {
        NextId = "r3",
        Round = "Heat 3",
        ClassName = "Box Stock",
        Drivers = new[] { "Sam", "Bill" },
        Marshals = new[] { ("Sam O'Neil", "Turn 1"), ("Marshal 2", "") },
        NotCheckedIn = new[] { "Bill" },
        TwoOutRound = "Heat 4",
        TwoOutClassName = "Mod",
        TwoOutId = "r4",
        DueUtc = T0.AddMinutes(3),
        Upcoming = new[]
        {
            Race("r3", "Heat 3", "Box Stock", T0.AddMinutes(3), "Sam", "Bill"),
            Race("r4", "Heat 4", "Mod", T0.AddMinutes(9), "Jo"),
            Race("r5", "Heat 5", "Buggy", T0.AddMinutes(15), "Pat", "Lee"),
            Race("r6", "Heat 6", "Truck", T0.AddMinutes(21), "Ann"),
        },
        NeedsTech = new[]
        {
            new TechDue("Joe", "Heat 4", 1, Failed: false),
            new TechDue("Frank", "Heat 3", 0, Failed: true),
        },
    };

    private static IReadOnlyList<RemoteCall> Calls(GapFacts facts, bool whereWeAreSaid = false, string? whyNotAgain = null, bool muted = false) =>
        RemoteCalls.Of(facts, GapRules.Default, T0, whereWeAreSaid, whyNotAgain, muted);

    // ---------------------------------------------------------------- the commands

    [Theory]
    [InlineData("callup:next1", "next1", null)]
    [InlineData("callup:next3", "next3", null)]
    [InlineData("callup:twoout", "twoout", null)]
    [InlineData("callup:ready3", "ready3", null)]
    [InlineData("callup:readywindow", "readywindow", null)]
    [InlineData("callup:marshals", "marshals", null)]
    [InlineData("callup:tech", "tech", null)]
    [InlineData("callup:notin", "notin", null)]
    [InlineData("callup:wherewe", "wherewe", null)]
    [InlineData("callup:pushback", "pushback", null)]
    [InlineData("callup:marshal:Sam O'Neil", "marshal", "Sam O'Neil")]
    [InlineData("callup:techone:Jo: the Rocket", "techone", "Jo: the Rocket")]
    public void Each_pick_the_phone_can_send_is_read_with_its_name(string action, string pick, string? who)
    {
        Assert.Equal((pick, who), RemoteCalls.Parse(action));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("callup")]
    [InlineData("callup:")]
    [InlineData("callup:bogus")]
    [InlineData("callup:next1:Sam")]
    [InlineData("callup:marshal")]
    [InlineData("callup:marshal:")]
    [InlineData("callup:marshal:   ")]
    [InlineData("callup:marshal:Sam\nRED")]
    [InlineData("CALLUP:marshals")]
    [InlineData("stage")]
    public void Anything_else_is_not_one_of_the_picks(string? action)
    {
        Assert.Null(RemoteCalls.Parse(action));
    }

    [Fact]
    public void A_name_longer_than_a_name_is_turned_away()
    {
        Assert.NotNull(RemoteCalls.Parse("callup:marshal:" + new string('a', RemoteCalls.LongestName)));
        Assert.Null(RemoteCalls.Parse("callup:marshal:" + new string('a', RemoteCalls.LongestName + 1)));
    }

    // ---------------------------------------------------------------- the list

    [Fact]
    public void The_list_has_the_menu_s_choices_in_its_order_under_its_submenu_names()
    {
        var calls = Calls(Night(), whereWeAreSaid: true);

        Assert.Equal(new[]
        {
            ("", "Push the next race back 1 minute"),
            ("What's next", "Next race only"),
            ("What's next", "Next three races"),
            ("", "Call up two races out"),
            ("Get ready", "Three races out"),
            ("Get ready", "Everyone in the next 15 minutes"),
            ("Marshals", "All marshals for Heat 3"),
            ("Marshals", "Sam O'Neil - Turn 1"),
            ("Marshals", "Marshal 2"),
            ("To tech", "Everyone still to inspect (next 3 races)"),
            ("To tech", "Frank (Heat 3, failed)"),
            ("To tech", "Joe (Heat 4)"),
            ("", "Not checked in"),
            ("", "Say Where We Are again"),
        }, calls.Select(c => (c.Group, c.Label)));
    }

    [Fact]
    public void The_list_names_every_item_the_laptop_s_menu_has()
    {
        var menu = Source("RaceControlControl.BetweenRaces.cs");
        var built = menu[menu.IndexOf("internal ContextMenuStrip CallUpMenu(", StringComparison.Ordinal)..];
        built = built[..built.IndexOf("menu.Opening +=", StringComparison.Ordinal)];
        var labels = Calls(Night(), whereWeAreSaid: true).Select(c => c.Label).ToList();

        foreach (var fixedItem in new[] { "Push the next race back 1 minute", "Next race only", "Next three races", "Call up two races out",
                     "Three races out", "Everyone still to inspect (next 3 races)", "Not checked in", "Say Where We Are again" })
        {
            Assert.Contains($"new ToolStripMenuItem(\"{fixedItem}\"", built);
            Assert.Contains(fixedItem, labels);
        }

        // Named as they are when the menu opens.
        Assert.Contains("window.Text = $\"Everyone in the next {Plural.Of(rules.GetReadyMinutes, \"minute\")}\";", menu);
        Assert.Contains("allMarshals.Text = facts.HasNext ? $\"All marshals for {facts.Round.Trim()}\" : \"All marshals\";", menu);
    }

    [Fact]
    public void The_remote_heads_each_submenu_and_leaves_the_menu_s_own_items_without_one()
    {
        var page = Server().BuildRemotePage();

        Assert.Contains("const h = document.createElement(group ? 'h2' : 'div');", page);
        Assert.Contains("h.className = 'gap';", page);
    }

    [Fact]
    public void Every_choice_on_the_list_is_one_the_laptop_will_take_back()
    {
        foreach (var call in Calls(Night(), whereWeAreSaid: true))
        {
            Assert.NotNull(RemoteCalls.Parse(call.Action));
        }
    }

    [Fact]
    public void A_name_goes_back_exactly_as_the_laptop_has_it()
    {
        var calls = Calls(Night());

        Assert.Contains(calls, c => c.Action == "callup:marshal:Sam O'Neil");
        Assert.Contains(calls, c => c.Action == "callup:techone:Frank");
    }

    [Fact]
    public void Each_choice_shows_the_words_the_laptop_s_menu_would_say()
    {
        var facts = Night();
        var calls = Calls(facts);

        string Words(string label) => calls.Single(c => c.Label == label).Words;

        Assert.Equal(RaceControlControl.MenuCall(CallUpChoice.WhatsNextThree, null, facts, GapRules.Default, T0).Text, Words("Next three races"));
        Assert.Equal(RaceControlControl.MenuCall(CallUpChoice.MarshalOne, "Sam O'Neil", facts, GapRules.Default, T0).Text, Words("Sam O'Neil - Turn 1"));
        Assert.Equal(RaceControlControl.MenuCall(CallUpChoice.ToTech, "Joe", facts, GapRules.Default, T0).Text, Words("Joe (Heat 4)"));
        Assert.Equal(GapWords.TwoOut("Heat 4", "Mod"), Words("Call up two races out"));
        Assert.Equal(GapWords.NotCheckedIn(facts), Words("Not checked in"));
        Assert.Equal(GapWords.Marshals(facts, GapRules.Default, T0), Words("All marshals for Heat 3"));
    }

    [Fact]
    public void A_choice_that_can_t_go_is_greyed_with_why()
    {
        var empty = new GapFacts();
        var calls = Calls(empty);

        Assert.All(calls, c => Assert.False(c.Enabled, c.Label));
        Assert.Equal("Nothing is two races out in the program.", calls.Single(c => c.Label == "Call up two races out").Words);
        Assert.Equal("Nobody is posted to marshal the next race.", calls.Single(c => c.Label == "All marshals").Words);
        Assert.Equal("The program has nothing next.", calls.Single(c => c.Label == "Push the next race back 1 minute").Words);
    }

    [Fact]
    public void To_tech_not_checked_in_and_say_where_we_are_again_are_left_off_as_the_menu_hides_them()
    {
        var everyoneIn = Night() with { NotCheckedIn = Array.Empty<string>(), NeedsTech = Array.Empty<TechDue>() };
        var calls = Calls(everyoneIn, whereWeAreSaid: false);

        Assert.DoesNotContain(calls, c => c.Group == "To tech");
        Assert.DoesNotContain(calls, c => c.Label == "Not checked in");
        Assert.DoesNotContain(calls, c => c.Label == "Say Where We Are again");
    }

    [Fact]
    public void Say_where_we_are_again_is_greyed_once_it_is_out_of_date_or_while_muted()
    {
        RemoteCall Again(string? why, bool muted) => Calls(Night(), true, why, muted).Single(c => c.Label == "Say Where We Are again");

        Assert.True(Again(null, false).Enabled);
        Assert.Equal("Plays Where we are again, as the room heard it.", Again(null, false).Words);
        Assert.False(Again("the next race has changed", false).Enabled);
        Assert.Equal("the next race has changed", Again("the next race has changed", false).Words);
        Assert.Equal("The announcer is muted on the Mixer.", Again(null, true).Words);
    }

    [Fact]
    public void The_get_ready_window_is_named_by_the_card_s_minutes()
    {
        var calls = RemoteCalls.Of(Night(), GapRules.Default with { GetReadyMinutes = 20 }, T0, false, null, false);

        Assert.Contains(calls, c => c.Label == "Everyone in the next 20 minutes");
    }

    [Fact]
    public void The_list_goes_to_the_phone_as_json_with_each_choice_s_parts()
    {
        using var document = JsonDocument.Parse(WebServerService.CallMenuJson(Calls(Night())));
        var first = document.RootElement.GetProperty("calls")[1];

        Assert.True(document.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("callup:next1", first.GetProperty("action").GetString());
        Assert.Equal("What's next", first.GetProperty("group").GetString());
        Assert.Equal("Next race only", first.GetProperty("label").GetString());
        Assert.True(first.GetProperty("on").GetBoolean());
        Assert.False(string.IsNullOrEmpty(first.GetProperty("words").GetString()));
    }

    // ---------------------------------------------------------------- the server

    private const string TestPin = "73915";

    private static WebServerService Server() =>
        new(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: new AppSettings { DisplayLook = Looks.MidnightKey })
        {
            Pin = TestPin,
            HostReady = true,
        };

    [Fact]
    public void A_pick_with_a_name_reaches_race_control_whole()
    {
        var server = Server();
        string? ran = null;
        server.RunCommand = (action, _, _) =>
        {
            ran = action;
            return RemoteCommandOutcome.Done("Called Sam O'Neil to Turn 1.");
        };

        var (head, answer) = Send(server, "HandleCommand", "/api/command?action=" + Uri.EscapeDataString("callup:marshal:Sam O'Neil"), TestPin);

        Assert.Contains(" 200 ", head);
        Assert.Equal("callup:marshal:Sam O'Neil", ran);
        Assert.Contains("Called Sam O'Neil to Turn 1.", JsonDocument.Parse(answer).RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public void A_name_with_accents_reaches_race_control_as_typed()
    {
        var server = Server();
        string? ran = null;
        server.RunCommand = (action, _, _) =>
        {
            ran = action;
            return RemoteCommandOutcome.Done("Called José Núñez to Turn 1.");
        };

        var (head, _) = Send(server, "HandleCommand", "/api/command?action=" + Uri.EscapeDataString("callup:marshal:José Núñez"), TestPin);

        Assert.Contains(" 200 ", head);
        Assert.Equal("callup:marshal:José Núñez", ran);
    }

    [Fact]
    public void While_a_race_is_on_track_every_call_is_greyed_with_why_but_push_back()
    {
        var calls = RemoteCalls.Of(Night(), GapRules.Default, T0, true, null, false, RaceControlControl.WaitsForTheRace);

        Assert.All(calls.Where(c => c.Action != "callup:pushback"), c =>
        {
            Assert.False(c.Enabled, c.Label);
            Assert.Equal(RaceControlControl.WaitsForTheRace, c.Words);
        });
        Assert.True(calls.Single(c => c.Action == "callup:pushback").Enabled);
    }

    [Fact]
    public void Say_where_we_are_again_waits_for_the_race_on_track_on_the_laptop_and_the_phone()
    {
        var gap = Source("RaceControlControl.BetweenRaces.cs");
        var again = gap[gap.IndexOf("internal string SayWhereWeAreAgain()", StringComparison.Ordinal)..];
        again = again[..again.IndexOf("\n    }\n", StringComparison.Ordinal)];

        // Before anything is played - the menu on Call to the Stand opens mid-race.
        Assert.True(again.IndexOf("if (RaceOnTrack)", StringComparison.Ordinal) is var wait and >= 0
                    && wait < again.IndexOf("PlayLinesAgain(", StringComparison.Ordinal));
        Assert.Contains("var whyNotAgain = RaceOnTrack ? WaitsForTheRace : Gap.WhyNotSayWhereWeAreAgain(facts, now);", gap);
        Assert.Contains("RaceOnTrack ? WaitsForTheRace : null);", gap);
    }

    [Fact]
    public void A_pick_that_is_not_one_of_the_choices_never_reaches_race_control()
    {
        var server = Server();
        var ran = false;
        server.RunCommand = (_, _, _) =>
        {
            ran = true;
            return RemoteCommandOutcome.Done("x");
        };

        var (head, _) = Send(server, "HandleCommand", "/api/command?action=" + Uri.EscapeDataString("callup:red"), TestPin);

        Assert.Contains(" 400 ", head);
        Assert.False(ran);
    }

    [Fact]
    public void The_list_needs_the_remote_pin()
    {
        var server = Server();
        var asked = false;
        server.CallMenu = () =>
        {
            asked = true;
            return Calls(Night());
        };

        var (head, _) = Send(server, "HandleCallMenu", "/api/callmenu", "11111");

        Assert.DoesNotContain(" 200 ", head);
        Assert.False(asked);
    }

    [Fact]
    public void With_the_pin_the_phone_gets_the_laptop_s_list()
    {
        var server = Server();
        server.CallMenu = () => Calls(Night());

        var (head, answer) = Send(server, "HandleCallMenu", "/api/callmenu", TestPin);

        Assert.Contains(" 200 ", head);
        Assert.Contains("callup:marshal:Sam O'Neil", JsonDocument.Parse(answer).RootElement.GetProperty("calls").EnumerateArray()
            .Select(c => c.GetProperty("action").GetString()));
    }

    [Fact]
    public void A_laptop_that_can_t_answer_tells_the_phone_to_try_again()
    {
        var server = Server();
        server.CallMenu = () => null;

        var (head, answer) = Send(server, "HandleCallMenu", "/api/callmenu", TestPin);

        Assert.Contains(" 503 ", head);
        Assert.Contains("Try again", answer);
    }

    // ---------------------------------------------------------------- Race Control and the page

    [Fact]
    public void Race_control_takes_every_pick_and_runs_each_through_the_menu_s_own_calls()
    {
        var control = Source("RaceControlControl.cs");
        var gap = Source("RaceControlControl.BetweenRaces.cs");
        var run = gap[gap.IndexOf("internal string RunRemoteCall(", StringComparison.Ordinal)..];
        run = run[..run.IndexOf("\n    }\n", StringComparison.Ordinal)];

        Assert.Contains("&& RemoteCalls.Parse(action) is null)", control);
        Assert.Contains("case var _ when RemoteCalls.Parse(action) is { } call:", control);
        Assert.Contains("_ when action.StartsWith(RemoteCalls.Prefix, StringComparison.Ordinal) => talkAnswer,", control);

        var picks = new[] { "Plain", "Named" }
            .SelectMany(f => (string[])typeof(RemoteCalls).GetField(f, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!);

        foreach (var pick in picks)
        {
            Assert.Contains($"\"{pick}\"", run);
        }

        Assert.Contains("PushNextRaceBack();", run);
        Assert.Contains("SayWhereWeAreAgain();", run);
        Assert.Contains("return CallUpNow(pick switch", run);
    }

    [Fact]
    public void The_remote_has_more_calls_and_builds_its_list_from_text_never_markup()
    {
        var page = Server().BuildRemotePage();
        var open = page[page.IndexOf("async function openCalls(", StringComparison.Ordinal)..];
        open = open[..open.IndexOf("\n}\n", StringComparison.Ordinal)];

        Assert.Contains("onclick=\"openCalls()\"", page);
        Assert.Contains(">MORE CALLS</button>", page);
        Assert.Contains("fetch('/api/callmenu', { method: 'POST', headers: { 'X-HeatCaller': '1', 'X-Pin': pinBox.value }", open);
        Assert.Contains("b.textContent = c.label;", open);
        Assert.Contains("say.textContent = c.words;", open);
        Assert.DoesNotContain("innerHTML", open);
        Assert.Contains("go(c.action, false, undefined, c.label)", open);
        Assert.Contains("'/api/command?action=' + encodeURIComponent(a)", page);
    }

    // ------------------------------------------------------------------

    /// <summary>Sends one POST to a handler of the server over a real socket, and reads its answer.</summary>
    private static (string Head, string Body) Send(WebServerService server, string handler, string pathAndQuery, string pin)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        var ask = Encoding.ASCII.GetBytes("POST " + pathAndQuery + " HTTP/1.1\r\nHost: localhost:" + port + "\r\n"
            + "X-HeatCaller: 1\r\nX-Pin: " + pin + "\r\nContent-Length: 0\r\n\r\n");
        client.GetStream().Write(ask, 0, ask.Length);

        var context = listener.GetContext();
        var method = typeof(WebServerService).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!;

        try
        {
            method.Invoke(server, new object[] { context });
        }
        catch (TargetInvocationException failure) when (failure.InnerException is not null)
        {
            throw failure.InnerException;
        }

        var stream = client.GetStream();
        stream.ReadTimeout = 15000;
        var head = new List<byte>();

        while (head.Count < 4 || !(head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n'))
        {
            var b = stream.ReadByte();
            Assert.True(b >= 0, "The answer ended before its headers did.");
            head.Add((byte)b);
        }

        var text = Encoding.ASCII.GetString(head.ToArray());
        var lengthLine = text.Split("\r\n").First(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
        var body = new byte[int.Parse(lengthLine["Content-Length:".Length..].Trim())];
        stream.ReadExactly(body);
        return (text, Encoding.UTF8.GetString(body));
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
