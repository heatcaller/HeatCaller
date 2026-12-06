using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// The iPad Announcer plan, steps 4 and 5 (6 Dec 2026): the presses and the
/// iPad's own arrangement. A press sent twice can never undo itself, a press
/// for a card that has gone says nothing, a hold the iPad stops beating is
/// let go after a second, an unknown press is refused, and the iPad's
/// arrangement starts as the PC's and never moves the PC's.
/// </summary>
public sealed class AnnouncerPressTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    private static readonly DateTime Now = new(2026, 12, 6, 20, 0, 0, DateTimeKind.Utc);

    // --- Reading a press -----------------------------------------------------------------

    [Fact]
    public void A_press_is_read_only_when_it_is_one_the_page_could_send()
    {
        Assert.Equal(new AnnouncerPress("quiet", "on", null, "a1"), AnnouncerPressRules.Parse("""{"press":"quiet","want":"on","id":"a1"}"""));
        Assert.Equal("sayit", AnnouncerPressRules.Parse("""{"press":"SayIt","card":"abc","id":"a2"}""")!.Press);

        Assert.Null(AnnouncerPressRules.Parse("""{"press":"redflag","id":"a3"}"""));
        Assert.Null(AnnouncerPressRules.Parse("""{"press":"quiet","want":"on"}"""));
        Assert.Null(AnnouncerPressRules.Parse("""{"press":"quiet","id":""}"""));
        Assert.Null(AnnouncerPressRules.Parse("not json"));
        Assert.Null(AnnouncerPressRules.Parse("[1,2]"));
        Assert.Null(AnnouncerPressRules.Parse(null));
        Assert.Null(AnnouncerPressRules.Parse("{\"press\":\"quiet\",\"id\":\"x\",\"want\":\"on\",\"pad\":\"" + new string('x', 5000) + "\"}"));
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("OFF", false)]
    [InlineData("toggle", null)]
    [InlineData(null, null)]
    public void On_and_off_are_the_only_wants_a_switch_takes(string? want, bool? expected) =>
        Assert.Equal(expected, AnnouncerPressRules.OnOff(want));

    [Fact]
    public void A_hold_with_no_beat_for_a_second_is_let_go()
    {
        Assert.False(AnnouncerPressRules.HoldLetGo(Now, Now.AddMilliseconds(999)));
        Assert.True(AnnouncerPressRules.HoldLetGo(Now, Now.AddSeconds(1)));
    }

    // --- Press ids ----------------------------------------------------------------------

    [Fact]
    public void A_press_sent_twice_is_answered_with_the_first_answer_and_not_run_again()
    {
        var ids = new AnnouncerPressIds();

        Assert.True(ids.TryBegin("ipad|p1", Now, out _));
        ids.Finish("ipad|p1", new AnnouncerPressAnswer(true, "Talk Again"));

        Assert.False(ids.TryBegin("ipad|p1", Now.AddSeconds(5), out var first));
        Assert.Equal("Talk Again", first.Result.Message);
    }

    [Fact]
    public void A_repeat_that_comes_while_the_first_press_is_running_waits_for_its_answer()
    {
        var ids = new AnnouncerPressIds();

        Assert.True(ids.TryBegin("p1", Now, out _));
        Assert.False(ids.TryBegin("p1", Now, out var waiting));
        Assert.False(waiting.IsCompleted);

        ids.Finish("p1", new AnnouncerPressAnswer(true, "Said."));
        Assert.True(waiting.Wait(TimeSpan.FromSeconds(5)));
        Assert.Equal("Said.", waiting.Result.Message);
    }

    [Fact]
    public void Ids_are_kept_for_a_minute_and_only_the_last_fifty()
    {
        var ids = new AnnouncerPressIds();
        ids.TryBegin("old", Now, out _);
        Assert.True(ids.TryBegin("old", Now.AddMinutes(1).AddSeconds(1), out _));

        var many = new AnnouncerPressIds();
        for (var i = 0; i < AnnouncerPressIds.Keep + 1; i++)
        {
            many.TryBegin("p" + i, Now, out _);
        }

        Assert.True(many.TryBegin("p0", Now, out _));
        Assert.False(many.TryBegin("p" + AnnouncerPressIds.Keep, Now, out _));
    }

    // --- Presses on the window ----------------------------------------------------------

    [Fact]
    public void A_retried_Quiet_stays_quiet_and_a_retried_Talk_Again_stays_talking()
    {
        var seen = StaThread.Run(() =>
        {
            var (announcer, _, _) = AnnouncerViewTests.Make();
            using var _ = announcer;

            var quiet1 = announcer.TabletPress(new AnnouncerPress("quiet", "on", null, "1"), Now)!;
            var quiet2 = announcer.TabletPress(new AnnouncerPress("quiet", "on", null, "2"), Now)!;
            var afterQuiet = announcer.Hands.Quiet;

            announcer.TabletPress(new AnnouncerPress("quiet", "off", null, "3"), Now);
            announcer.TabletPress(new AnnouncerPress("quiet", "off", null, "4"), Now);
            var afterTalk = announcer.Hands.Quiet;

            announcer.TabletPress(new AnnouncerPress("takeit", "on", null, "5"), Now);
            announcer.TabletPress(new AnnouncerPress("takeit", "on", null, "6"), Now);
            var taken = announcer.Hands.TakenOver;

            return (quiet1, quiet2, afterQuiet, afterTalk, taken);
        }, TimeSpan.FromMinutes(2), () => "Quiet pressed twice from the iPad");

        Assert.True(seen.afterQuiet);
        Assert.True(seen.quiet1.Ok);
        Assert.True(seen.quiet2.Ok);
        Assert.False(seen.afterTalk);
        Assert.True(seen.taken);
    }

    [Fact]
    public void Say_It_for_a_card_that_has_gone_says_nothing_and_a_retry_never_says_twice()
    {
        var history = new List<SessionRecord>
        {
            Race(DateTime.UtcNow.AddDays(-1), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-2), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-3), "Jake", "Mia"),
        };
        var said = new List<string>();

        var (stale, first, retry) = StaThread.Run(() =>
        {
            var profiles = ProfileStore.Load();
            using var announcer = new AnnouncerControl(
                new RaceTiming(new RaceControlSession()),
                profiles,
                SessionHistoryStore.FromSessions(history),
                DayScheduleStore.Load(),
                new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
                commentary: null,
                settings: new AppSettings { CoAnnouncerTalksToRoom = true },
                undo: new UndoService())
            {
                NextRaces = () => new[] { new UpcomingRace("Heat 4", new[] { "Jake", "Mia" }, OnTrack: false) },
                SayToRoom = line => { said.Add(line); return true; },
            };

            announcer.RefreshBooth();
            var key = announcer.BannerKeyNow();
            Assert.NotNull(key);

            var stale = announcer.TabletPress(new AnnouncerPress("sayit", null, "not-this-card", "1"), Now)!;
            var first = announcer.TabletPress(new AnnouncerPress("sayit", null, key, "2"), Now)!;

            // The page's retry of the same card, with a new id: the card has moved on.
            var retry = announcer.TabletPress(new AnnouncerPress("sayit", null, key, "3"), Now)!;
            return (stale, first, retry);
        }, TimeSpan.FromMinutes(2), () => "Say It from the iPad");

        Assert.False(stale.Ok);
        Assert.Equal(AnnouncerPressRules.CardChanged, stale.Message);
        Assert.True(first.Ok, first.Message);
        Assert.Single(said);
        Assert.False(retry.Ok);
        Assert.Equal(AnnouncerPressRules.CardChanged, retry.Message);
    }

    [Fact]
    public void A_hold_from_the_iPad_with_no_beat_is_let_go_by_the_PC_after_a_second()
    {
        var seen = StaThread.Run(() =>
        {
            var (announcer, _, _) = AnnouncerViewTests.Make();
            using var _ = announcer;

            announcer.HoldFromTabletForTest(Now);
            announcer.TabletPress(new AnnouncerPress("hold", null, null, "1"), Now.AddMilliseconds(600));
            announcer.CheckTabletHold(Now.AddMilliseconds(1500));
            var stillHeld = announcer.TabletHolding;

            announcer.CheckTabletHold(Now.AddMilliseconds(1600));
            var letGo = !announcer.TabletHolding;

            var lateBeat = announcer.TabletPress(new AnnouncerPress("hold", null, null, "2"), Now.AddMilliseconds(1700))!;
            return (stillHeld, letGo, lateBeat);
        }, TimeSpan.FromMinutes(2), () => "the iPad's hold timeout");

        Assert.True(seen.stillHeld);
        Assert.True(seen.letGo);
        Assert.False(seen.lateBeat.Ok);
    }

    [Fact]
    public void Hold_to_ask_with_no_mic_says_why_and_holds_nothing()
    {
        var (answer, holding) = StaThread.Run(() =>
        {
            var (announcer, _, _) = AnnouncerViewTests.Make();
            using var _ = announcer;
            var answer = announcer.TabletPress(new AnnouncerPress("holdstart", null, null, "1"), Now)!;
            return (answer, announcer.TabletHolding);
        }, TimeSpan.FromMinutes(2), () => "Hold to ask with no mic");

        Assert.False(answer.Ok);
        Assert.False(holding);
    }

    [Theory]
    [InlineData("quiet", "toggle", null)]
    [InlineData("quiet", null, null)]
    [InlineData("arrange", "sideways", "order")]
    [InlineData("arrange", "hide", "radio")]
    [InlineData("text", "250", null)]
    [InlineData("contrast", "neon", null)]
    public void A_press_the_PC_doesnt_know_is_refused(string press, string? want, string? card)
    {
        var answer = StaThread.Run(() =>
        {
            var (announcer, _, _) = AnnouncerViewTests.Make();
            using var _ = announcer;
            return announcer.TabletPress(new AnnouncerPress(press, want, card, "1"), Now);
        }, TimeSpan.FromMinutes(2), () => "an unknown press");

        Assert.Null(answer);
    }

    [Fact]
    public void Ask_by_typing_is_refused_mid_race()
    {
        var answer = StaThread.Run(() =>
        {
            var (announcer, race, _) = AnnouncerViewTests.Make();
            using var _ = announcer;
            race.Stage();
            race.GreenFlag(0);
            return announcer.TabletPress(new AnnouncerPress("ask", "gap to second", null, "1"), Now)!;
        }, TimeSpan.FromMinutes(2), () => "Ask mid-race");

        Assert.False(answer.Ok);
        Assert.Equal(AnnouncerPressRules.AskBetweenRaces, answer.Message);
    }

    // --- The iPad's own arrangement and reading ------------------------------------------

    [Fact]
    public void The_iPad_follows_the_PC_until_its_first_change_then_keeps_its_own()
    {
        var pc = AnnouncerColumns.Write(AnnouncerColumns.Hide(AnnouncerColumns.Default, AnnouncerCard.LastRaceSummary));

        var following = AnnouncerTabletRules.From("", 0.5, pc, 0.6, 100, null, null);
        Assert.True(following.FollowsPc);
        Assert.Equal(pc, AnnouncerColumns.Write(following.Arrangement));
        Assert.Equal(0.6, following.Share);

        var moved = AnnouncerTabletRules.Arrange(following, "moveto-right", "spotlight")!;
        var own = AnnouncerTabletRules.From(moved.Cards, moved.Share, pc, 0.6, 100, null, null);
        Assert.False(own.FollowsPc);
        Assert.Equal(CardColumn.Right, own.Arrangement.ColumnOf(AnnouncerCard.Spotlight));

        // Copied from the PC's: the PC's hidden card stays hidden on the iPad.
        Assert.Equal(CardColumn.Hidden, own.Arrangement.ColumnOf(AnnouncerCard.LastRaceSummary));

        // The PC changes after that: the iPad keeps its own.
        var pcLater = AnnouncerColumns.Write(AnnouncerColumns.Default);
        Assert.Equal(moved.Cards, AnnouncerColumns.Write(AnnouncerTabletRules.From(moved.Cards, moved.Share, pcLater, 0.6, 100, null, null).Arrangement));
    }

    [Fact]
    public void Put_the_Cards_Back_on_the_iPad_follows_the_PC_again()
    {
        var own = AnnouncerTabletRules.From("L=summary;R=order,talk,spotlight;H=", 0.4, "", 0.5, 100, null, null);
        var back = AnnouncerTabletRules.Arrange(own, "putback", null)!;

        Assert.Equal(string.Empty, back.Cards);
        Assert.Equal(AnnouncerTabletRules.BackToPc, back.Said);
        Assert.True(AnnouncerTabletRules.From(back.Cards, back.Share, "", 0.5, 100, null, null).FollowsPc);
    }

    [Theory]
    [InlineData("L=order,order;R=talk,spotlight,summary;H=")]
    [InlineData("L=order;R=talk;H=")]
    [InlineData("L=order,talk,spotlight,radio;R=summary;H=")]
    [InlineData("X=order,talk,spotlight,summary")]
    [InlineData("H=order,talk,spotlight,summary")]
    [InlineData("garbage")]
    public void A_broken_saved_arrangement_falls_back_to_the_PCs(string saved)
    {
        var pc = "L=talk;R=order,spotlight,summary;H=";
        var tablet = AnnouncerTabletRules.From(saved, 0.4, pc, 0.5, 100, null, null);

        Assert.True(tablet.FollowsPc);
        Assert.Equal(pc, AnnouncerColumns.Write(tablet.Arrangement));
    }

    [Fact]
    public void An_unknown_look_text_size_or_contrast_falls_back()
    {
        var tablet = AnnouncerTabletRules.From("", 0.5, "", 0.5, 175, "neon", "no-such-look");

        Assert.Equal(string.Empty, tablet.Look);
        Assert.Equal(100, tablet.TextSize);
        Assert.Equal("auto", tablet.Contrast);
        Assert.Equal(Looks.MidnightKey, AnnouncerTabletRules.LookOf("Midnight".ToLowerInvariant()));
    }

    [Fact]
    public void Arranging_on_the_iPad_saves_the_iPads_own_and_never_moves_the_PCs()
    {
        var settings = StaThread.Run(() =>
        {
            var (announcer, _, settings) = AnnouncerViewTests.Make();
            using var _ = announcer;
            var pcBefore = settings.AnnouncerCards;

            Assert.True(announcer.TabletPress(new AnnouncerPress("arrange", "hide", "summary", "1"), Now)!.Ok);
            Assert.True(announcer.TabletPress(new AnnouncerPress("arrange", "share:0.62", null, "2"), Now)!.Ok);
            Assert.True(announcer.TabletPress(new AnnouncerPress("text", "130", null, "3"), Now)!.Ok);
            Assert.True(announcer.TabletPress(new AnnouncerPress("contrast", "dark", null, "4"), Now)!.Ok);
            Assert.True(announcer.TabletPress(new AnnouncerPress("look", Looks.SynthwaveKey, null, "5"), Now)!.Ok);

            Assert.Equal(pcBefore, settings.AnnouncerCards);
            return settings;
        }, TimeSpan.FromMinutes(2), () => "arranging on the iPad");

        Assert.Equal(CardColumn.Hidden, AnnouncerColumns.Parse(settings.AnnouncerTabletCards).ColumnOf(AnnouncerCard.LastRaceSummary));
        Assert.Equal(0.62, settings.AnnouncerTabletShare, 3);
        Assert.Equal(130, settings.AnnouncerTabletTextSize);
        Assert.Equal("dark", settings.AnnouncerTabletContrast);
        Assert.Equal(Looks.SynthwaveKey, settings.AnnouncerTabletLook);

        // And kept on the PC: read back as the next run would.
        var kept = AppSettings.Load();
        Assert.Equal(settings.AnnouncerTabletCards, kept.AnnouncerTabletCards);
        Assert.Equal(Looks.SynthwaveKey, kept.AnnouncerTabletLook);
    }

    [Fact]
    public void The_view_carries_the_iPads_arrangement_and_reading()
    {
        var json = StaThread.Run(() =>
        {
            var (announcer, _, _) = AnnouncerViewTests.Make();
            using var _ = announcer;
            announcer.TabletPress(new AnnouncerPress("arrange", "moveto-right", "spotlight", "1"), Now);
            announcer.TabletPress(new AnnouncerPress("text", "115", null, "2"), Now);
            return announcer.PublishedView.Body;
        }, TimeSpan.FromMinutes(2), () => "the iPad's arrangement in the view");

        using var doc = JsonDocument.Parse(json);
        var tablet = doc.RootElement.GetProperty("tablet");
        Assert.Contains("spotlight", tablet.GetProperty("right").EnumerateArray().Select(e => e.GetString()));
        Assert.False(tablet.GetProperty("followsPc").GetBoolean());
        Assert.Equal(115, tablet.GetProperty("textSize").GetInt32());
    }

    // --- The server ----------------------------------------------------------------------

    private const string TestPin = "4826";

    [Fact]
    public void With_no_Announcer_PIN_set_the_view_and_the_presses_are_refused()
    {
        var server = Server(pin: string.Empty, run: _ => new AnnouncerPressAnswer(true, "x"));

        var (viewHead, view) = Request(server, "GET /api/announcer HTTP/1.1\r\nHost: localhost\r\n\r\n");
        Assert.Contains(" 403 ", viewHead);
        Assert.Contains("The Announcer needs a PIN", view);

        var (pressHead, _) = Press(server, """{"press":"quiet","want":"on","id":"1"}""", pin: TestPin);
        Assert.Contains(" 403 ", pressHead);
    }

    [Fact]
    public void A_press_sent_twice_to_the_server_runs_once()
    {
        var runs = 0;
        var server = Server(TestPin, press =>
        {
            Interlocked.Increment(ref runs);
            return new AnnouncerPressAnswer(true, "Talk Again");
        });

        var (_, first) = Press(server, """{"press":"quiet","want":"on","id":"same"}""", TestPin);
        var (_, second) = Press(server, """{"press":"quiet","want":"on","id":"same"}""", TestPin);

        Assert.Equal(1, runs);
        Assert.Equal(first, second);
        Assert.Contains("Talk Again", second);
    }

    [Fact]
    public void An_unknown_press_is_refused_by_the_server_and_never_reaches_the_PC()
    {
        var runs = 0;
        var server = Server(TestPin, _ => { runs++; return new AnnouncerPressAnswer(true, "x"); });

        var (head, body) = Press(server, """{"press":"redflag","id":"1"}""", TestPin);

        Assert.Contains(" 400 ", head);
        Assert.Contains(AnnouncerPressRules.Unknown, body);
        Assert.Equal(0, runs);
    }

    [Fact]
    public void A_press_the_PC_refuses_is_answered_unknown()
    {
        var server = Server(TestPin, _ => null);
        var (head, _) = Press(server, """{"press":"arrange","want":"sideways","card":"order","id":"1"}""", TestPin);
        Assert.Contains(" 400 ", head);
    }

    [Fact]
    public void A_press_without_the_apps_header_is_refused()
    {
        var server = Server(TestPin, _ => new AnnouncerPressAnswer(true, "x"));
        var body = """{"press":"quiet","want":"on","id":"1"}""";

        var (head, _) = Request(server,
            "POST /api/announcer/press HTTP/1.1\r\nHost: localhost\r\nX-Pin: " + TestPin + "\r\n"
            + "Content-Type: application/json\r\nContent-Length: " + Encoding.ASCII.GetByteCount(body) + "\r\n\r\n" + body);

        Assert.Contains(" 405 ", head);
    }

    [Fact]
    public void The_view_answers_same_when_nothing_but_the_clock_changed()
    {
        var published = new AnnouncerPublished(4, AnnouncerJson.Body(AnnouncerView.Empty), AnnouncerView.Empty);
        var server = Server(TestPin, _ => null, () => published);

        var (_, whole) = Request(server, "GET /api/announcer HTTP/1.1\r\nHost: localhost\r\nX-Pin: " + TestPin + "\r\n\r\n");
        var (_, same) = Request(server, "GET /api/announcer?v=4 HTTP/1.1\r\nHost: localhost\r\nX-Pin: " + TestPin + "\r\n\r\n");

        Assert.Contains("\"view\"", whole);
        Assert.Contains("\"same\":true", same);
        Assert.DoesNotContain("\"view\"", same);
    }

    // --- Helpers ------------------------------------------------------------------------

    private static WebServerService Server(string pin, Func<AnnouncerPress, AnnouncerPressAnswer?> run, Func<AnnouncerPublished?>? view = null) =>
        new(new RaceTiming(new RaceControlSession()), ProfileStore.Load())
        {
            AnnouncerPin = pin,
            HostReady = true,
            RunAnnouncerPress = run,
            AnnouncerViewNow = view ?? (() => AnnouncerPublished.Empty),
        };

    private static (string Head, string Body) Press(WebServerService server, string body, string pin) =>
        Request(server,
            "POST /api/announcer/press HTTP/1.1\r\nHost: localhost\r\n"
            + "X-HeatCaller: 1\r\nX-Pin: " + pin + "\r\n"
            + "Content-Type: application/json\r\nContent-Length: " + Encoding.ASCII.GetByteCount(body) + "\r\n\r\n" + body);

    /// <summary>One request through the server's own HandleRequest, and its answer.</summary>
    private static (string Head, string Body) Request(WebServerService server, string request)
    {
        using var listener = Listener(out var port);
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        var ask = Encoding.ASCII.GetBytes(request.Replace("Host: localhost\r\n", $"Host: localhost:{port}\r\n"));
        client.GetStream().Write(ask, 0, ask.Length);

        var context = listener.GetContext();
        typeof(WebServerService).GetMethod("HandleRequest", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(server, new object[] { context });

        var (head, body) = ReadAnswer(client.GetStream());
        return (head, Encoding.UTF8.GetString(body));
    }

    private static HttpListener Listener(out int port)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        return listener;
    }

    private static (string Head, byte[] Body) ReadAnswer(NetworkStream stream)
    {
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
        return (text, body);
    }

    private static SessionRecord Race(DateTime startedUtc, params string[] finishOrder) => new()
    {
        SessionType = RaceSessionType.Race,
        StartedAtUtc = startedUtc,
        Results = finishOrder.Select((t, i) => new SessionResultEntry { Position = i + 1, Transponder = t }).ToList(),
    };
}
