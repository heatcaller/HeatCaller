using System.Collections.Concurrent;
using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Talkback (co-announcer plan, phase 3 step 4): hold, ask off-air, let go.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): nothing goes to the cloud unless the key is
/// held; every bit of the held audio reaches it, the first word included;
/// the question is still heard on this PC when the cloud can't hear it; and
/// with juniors kept on this PC, a night with a junior never uses the cloud.
/// </remarks>
public class TalkbackTests
{
    private static readonly float[] Frame = Enumerable.Repeat(0.1f, 1600).ToArray(); // 0.1 s at 16 kHz

    private sealed class FakeSocket : IScribeSocket
    {
        public readonly ConcurrentQueue<string> Sent = new();
        public readonly TaskCompletionSource Connected = new();
        public Uri? Address;
        public string? Answer = """{"message_type":"committed_transcript","text":"where's Mia"}""";
        public TimeSpan ConnectTakes = TimeSpan.Zero;
        private bool _answered;

        public async Task ConnectAsync(Uri address, CancellationToken cancel)
        {
            Address = address;
            await Task.Delay(ConnectTakes, cancel);
            Connected.TrySetResult();
        }

        public Task SendAsync(string message, CancellationToken cancel)
        {
            Sent.Enqueue(message);
            return Task.CompletedTask;
        }

        public async Task<string?> ReceiveAsync(CancellationToken cancel)
        {
            if (_answered || Answer is null || !Sent.Any(m => m.Contains("\"commit\":true")))
            {
                await Task.Delay(Timeout.Infinite, cancel);
            }

            _answered = true;
            return Answer;
        }

        public void Dispose()
        {
        }
    }

    private static Talkback Make(FakeSocket socket, Func<byte[], IReadOnlyList<string>, string?>? local = null, bool relay = true) =>
        new(_ => Task.FromResult<(string, string)?>(relay ? ("sutkn_test1234", "scribe_v2_realtime") : null), () => socket, local ?? ((_, _) => "local words"));

    private static int AudioBytesSent(FakeSocket socket) => socket.Sent
        .Select(m => System.Text.Json.JsonDocument.Parse(m).RootElement)
        .Where(m => !m.GetProperty("commit").GetBoolean())
        .Sum(m => Convert.FromBase64String(m.GetProperty("audio_base_64").GetString()!).Length);

    [Fact]
    public void A_held_question_is_heard_by_the_cloud_with_every_bit_of_audio_sent()
    {
        var socket = new FakeSocket { ConnectTakes = TimeSpan.FromMilliseconds(150) };
        using var talk = Make(socket);

        talk.Press(new[] { "Mia Torres" }, new[] { "Mia Torres" }, cloudAllowed: true);
        for (var i = 0; i < 5; i++)
        {
            talk.Feed(Frame, 16_000); // before the socket is open
        }

        Assert.True(socket.Connected.Task.Wait(TimeSpan.FromSeconds(5)));
        Thread.Sleep(100);
        for (var i = 0; i < 5; i++)
        {
            talk.Feed(Frame, 16_000); // after
        }

        var words = talk.ReleaseAsync().GetAwaiter().GetResult();

        Assert.Equal("where's Mia", words);
        Assert.Equal("cloud", talk.LastHeardBy);
        Assert.Equal(10 * 1600 * 2, AudioBytesSent(socket));
        Assert.Contains("\"commit\":true", socket.Sent.Last());
        Assert.Contains("keyterms=Mia%20Torres", socket.Address!.Query);
        Assert.Contains("token=sutkn_test1234", socket.Address.Query);
    }

    [Fact]
    public void Nothing_is_sent_or_heard_unless_the_key_is_held()
    {
        var socket = new FakeSocket();
        using var talk = Make(socket);

        talk.Feed(Frame, 16_000);

        Assert.Null(talk.ReleaseAsync().GetAwaiter().GetResult());
        Assert.Empty(socket.Sent);
        Assert.Null(socket.Address);
    }

    [Fact]
    public void A_tap_is_not_a_question()
    {
        using var talk = Make(new FakeSocket());

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: true);
        talk.Feed(Frame[..800], 16_000);

        Assert.Null(talk.ReleaseAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void With_no_talkback_on_the_relay_the_question_is_heard_on_this_PC()
    {
        var socket = new FakeSocket();
        IReadOnlyList<string>? names = null;
        using var talk = Make(socket, (_, n) => { names = n; return "gap to second"; }, relay: false);

        talk.Press(new[] { "Mia Torres" }, new[] { "Mia Torres" }, cloudAllowed: true);
        for (var i = 0; i < 5; i++)
        {
            talk.Feed(Frame, 16_000);
        }

        Assert.Equal("gap to second", talk.ReleaseAsync().GetAwaiter().GetResult());
        Assert.Equal("this PC", talk.LastHeardBy);
        Assert.Equal(new[] { "Mia Torres" }, names);
        Assert.Null(socket.Address);
    }

    [Fact]
    public void A_cloud_that_answers_nothing_in_time_falls_back_to_this_PC_within_the_wait()
    {
        var socket = new FakeSocket { Answer = null };
        using var talk = Make(socket);

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: true);
        for (var i = 0; i < 5; i++)
        {
            talk.Feed(Frame, 16_000);
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("local words", talk.ReleaseAsync().GetAwaiter().GetResult());
        Assert.True(watch.Elapsed < Talkback.CommitWait + TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void A_cloud_error_falls_back_to_this_PC()
    {
        var socket = new FakeSocket { Answer = """{"message_type":"auth_error","error":"bad token"}""" };
        using var talk = Make(socket);

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: true);
        for (var i = 0; i < 5; i++)
        {
            talk.Feed(Frame, 16_000);
        }

        Assert.Equal("local words", talk.ReleaseAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void With_the_cloud_not_allowed_nothing_is_sent()
    {
        var socket = new FakeSocket();
        using var talk = Make(socket);

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: false);
        for (var i = 0; i < 5; i++)
        {
            talk.Feed(Frame, 16_000);
        }

        Assert.Equal("local words", talk.ReleaseAsync().GetAwaiter().GetResult());
        Assert.Null(socket.Address);
        Assert.Empty(socket.Sent);
    }

    [Fact]
    public void A_key_repeating_while_held_starts_nothing_new()
    {
        var opened = 0;
        using var talk = new Talkback(
            _ => { Interlocked.Increment(ref opened); return Task.FromResult<(string, string)?>(null); },
            () => new FakeSocket(),
            (_, _) => null);

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), true);
        talk.Press(Array.Empty<string>(), Array.Empty<string>(), true);
        talk.Press(Array.Empty<string>(), Array.Empty<string>(), true);

        Assert.Equal(1, opened);
        Assert.True(talk.Held);
    }

    // ---- Keyterms and the juniors rule ----------------------------------

    private static readonly AskEntry[] Entries =
    {
        new("t1", "Jake Lee", null, true),
        new("t2", "Mia Torres", null, true),
        new("t3", "Sam Ray", null, false),
    };

    [Fact]
    public void Keyterms_are_tonights_names_then_race_words_with_juniors_left_out_when_kept_here()
    {
        var all = ScribeWords.Keyterms(Entries, t => t == "t2", juniorsStayHere: false);
        var kept = ScribeWords.Keyterms(Entries, t => t == "t2", juniorsStayHere: true);

        Assert.Equal(new[] { "Jake Lee", "Mia Torres", "Sam Ray" }, all.Take(3));
        Assert.Contains("fastest lap", all);
        Assert.DoesNotContain("Mia Torres", kept);
    }

    [Fact]
    public void Keyterms_stay_within_what_the_service_takes()
    {
        var many = Enumerable.Range(0, 300).Select(i => new AskEntry($"t{i}", $"Driver Number{i:000}", null, false));
        var terms = ScribeWords.Keyterms(many, _ => false, false);

        Assert.True(terms.Count <= ScribeWords.MaxKeyterms);
        Assert.True(terms.Sum(t => t.Length) <= ScribeWords.MaxKeytermChars);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void A_junior_night_with_juniors_kept_here_never_uses_the_cloud(bool juniorsStayHere, bool juniorTonight, bool allowed) =>
        Assert.Equal(allowed, ScribeWords.CloudAllowed(juniorsStayHere, juniorTonight));

    // ---- The wire -----------------------------------------------------------

    [Theory]
    [InlineData("""{"message_type":"partial_transcript","text":"where"}""", "Partial", "where")]
    [InlineData("""{"message_type":"committed_transcript","text":"where's Mia"}""", "Committed", "where's Mia")]
    [InlineData("""{"message_type":"committed_transcript_with_timestamps","text":"gap","words":[]}""", "Committed", "gap")]
    [InlineData("""{"message_type":"session_started","session_id":"s"}""", "Other", null)]
    [InlineData("""{"message_type":"quota_exceeded","error":"no"}""", "Failed", null)]
    [InlineData("not json", "Failed", null)]
    public void Messages_from_the_service_are_read_plainly(string message, string kind, string? text)
    {
        var read = ScribeWords.Read(message);

        Assert.Equal(Enum.Parse<ScribeHeard>(kind), read.Kind);
        Assert.Equal(text, read.Text);
    }

    [Fact]
    public void An_audio_message_carries_the_rate_and_whether_it_commits()
    {
        var doc = System.Text.Json.JsonDocument.Parse(ScribeWords.Chunk(new byte[] { 1, 2, 3, 4 }, commit: true)).RootElement;

        Assert.Equal("input_audio_chunk", doc.GetProperty("message_type").GetString());
        Assert.Equal(16_000, doc.GetProperty("sample_rate").GetInt32());
        Assert.True(doc.GetProperty("commit").GetBoolean());
        Assert.Equal("AQIDBA==", doc.GetProperty("audio_base_64").GetString());
    }

    [Theory]
    [InlineData("""{"ok":true,"token":"sutkn_abc12345","model":"scribe_v2_realtime","maxSeconds":30}""", true)]
    [InlineData("""{"ok":true,"token":"sutkn_abc12345","model":"bad model; drop"}""", false)]
    [InlineData("""{"ok":false,"refusal":"off"}""", false)]
    [InlineData("nope", false)]
    public void Only_a_proper_token_from_the_relay_opens_the_cloud(string body, bool usable) =>
        Assert.Equal(usable, RelayCommentaryClient.ReadListenAnswer(body) is not null);

    [Theory]
    [InlineData(0x0100, true)]
    [InlineData(0x0104, true)]
    [InlineData(0x0101, false)]
    [InlineData(0x0105, false)]
    public void F15_down_starts_talkback_and_up_asks(int message, bool down) =>
        Assert.Equal(down, TalkbackKeyFilter.Edge(message, (IntPtr)(int)Keys.F15));

    [Fact]
    public void Other_keys_pass_through() =>
        Assert.Null(TalkbackKeyFilter.Edge(0x0100, (IntPtr)(int)Keys.F14));
}

/// <summary>The review of phase 3 (2 Dec 2026): a key-up talkback never saw.</summary>
public class TalkbackStuckKeyTests
{
    [Fact]
    public void A_press_held_past_its_limit_is_dropped_and_never_asked()
    {
        var asked = 0;
        using var talk = new Talkback(
            _ => Task.FromResult<(string, string)?>(null),
            () => throw new InvalidOperationException("no cloud"),
            (_, _) => { asked++; return "half a minute of commentary"; },
            longestPress: TimeSpan.FromMilliseconds(200));

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: false);
        talk.Feed(Enumerable.Repeat(0.1f, 16_000).ToArray(), 16_000);
        Thread.Sleep(400);

        Assert.False(talk.Held);
        Assert.Null(talk.ReleaseAsync().GetAwaiter().GetResult());
        Assert.Equal(0, asked);
    }

    [Fact]
    public void F15_does_nothing_while_the_laptop_is_in_Desk_View()
    {
        var filter = new TalkbackKeyFilter(null!, () => true);
        var message = Message.Create(IntPtr.Zero, 0x0100, (IntPtr)(int)Keys.F15, IntPtr.Zero);

        Assert.False(filter.PreFilterMessage(ref message));
    }
}

/// <summary>
/// The build lookback of phases 3 and 3b (3 Dec 2026): each press owns its
/// audio and its connection, and whatever ends a press closes it.
/// </summary>
public class TalkbackPressTests
{
    private static readonly float[] Frame = Enumerable.Repeat(0.1f, 1600).ToArray(); // 0.1 s at 16 kHz

    private sealed class Socket : IScribeSocket
    {
        public readonly ConcurrentQueue<string> Sent = new();
        public readonly TaskCompletionSource Connected = new();
        public readonly TaskCompletionSource Closed = new();
        public TimeSpan ConnectTakes = TimeSpan.Zero;

        public async Task ConnectAsync(Uri address, CancellationToken cancel)
        {
            await Task.Delay(ConnectTakes, cancel);
            Connected.TrySetResult();
        }

        public Task SendAsync(string message, CancellationToken cancel)
        {
            Sent.Enqueue(message);
            return Task.CompletedTask;
        }

        public async Task<string?> ReceiveAsync(CancellationToken cancel)
        {
            await Task.Delay(Timeout.Infinite, cancel);
            return null;
        }

        public void Dispose() => Closed.TrySetResult();
    }

    private static Talkback Make(Queue<Socket> sockets, TimeSpan? longest = null) =>
        new(_ => Task.FromResult<(string, string)?>(("sutkn_test1234", "scribe_v2_realtime")), () => sockets.Dequeue(), (_, _) => "local words", longest);

    [Fact]
    public void Under_a_fifth_of_a_second_is_a_tap()
    {
        // WHY: the tap check counted bytes as samples, so a tenth of a second was a question.
        using var talk = Make(new Queue<Socket>(new[] { new Socket() }));

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: false);
        talk.Feed(Frame, 16_000);
        talk.Feed(Frame[..800], 16_000);

        Assert.Null(talk.ReleaseAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void A_tap_closes_the_connection_it_opened()
    {
        var socket = new Socket();
        using var talk = Make(new Queue<Socket>(new[] { socket }));

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: true);
        Assert.True(socket.Connected.Task.Wait(TimeSpan.FromSeconds(5)));
        talk.Feed(Frame[..400], 16_000);

        Assert.Null(talk.ReleaseAsync().GetAwaiter().GetResult());
        Assert.True(socket.Closed.Task.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_press_dropped_for_being_held_too_long_closes_its_connection_and_says_so()
    {
        var socket = new Socket();
        using var talk = Make(new Queue<Socket>(new[] { socket }), TimeSpan.FromMilliseconds(200));

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: true);
        Assert.True(socket.Connected.Task.Wait(TimeSpan.FromSeconds(5)));
        Thread.Sleep(400);

        Assert.False(talk.Held);
        Assert.True(talk.LastPressDropped);
        Assert.True(socket.Closed.Task.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_slow_connection_from_a_finished_press_never_gets_the_next_press_audio()
    {
        var slow = new Socket { ConnectTakes = TimeSpan.FromMilliseconds(400) };
        using var talk = Make(new Queue<Socket>(new[] { slow }));

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: true);
        Assert.Null(talk.ReleaseAsync().GetAwaiter().GetResult()); // a tap, before it opened

        talk.Press(Array.Empty<string>(), Array.Empty<string>(), cloudAllowed: false);
        for (var i = 0; i < 5; i++)
        {
            talk.Feed(Frame, 16_000);
        }

        Thread.Sleep(700);

        Assert.Empty(slow.Sent);
        Assert.Equal("local words", talk.ReleaseAsync().GetAwaiter().GetResult());
    }
}

/// <summary>
/// Talkback's own juniors switch (3 Dec 2026, Asher: "the junior questions
/// turn it on and send to elevenlabs. make it an option to turn it off").
/// </summary>
public sealed class TalkbackJuniorsSwitchTests
{
    [Fact]
    public void Juniors_are_in_for_talkback_to_begin_with()
    {
        Assert.True(new AppSettings().CoAnnouncerTalkbackJuniors);
        Assert.False(ScribeWords.JuniorsStayHere(new AppSettings().CoAnnouncerTalkbackJuniors));
        Assert.True(ScribeWords.CloudAllowed(ScribeWords.JuniorsStayHere(true), juniorTonight: true));
    }

    [Fact]
    public void Unticked_no_juniors_name_is_sent_and_a_night_with_a_junior_is_heard_on_this_pc()
    {
        var entries = new[] { new AskEntry("J1", "Sam Parker", "7", true), new AskEntry("A1", "Alex Jones", "8", true) };
        var stay = ScribeWords.JuniorsStayHere(false);

        Assert.DoesNotContain("Sam Parker", ScribeWords.Keyterms(entries, t => t == "J1", stay));
        Assert.Contains("Alex Jones", ScribeWords.Keyterms(entries, t => t == "J1", stay));
        Assert.False(ScribeWords.CloudAllowed(stay, juniorTonight: true));
        Assert.True(ScribeWords.CloudAllowed(stay, juniorTonight: false));
    }

    [Fact]
    public void Talkback_follows_its_own_switch_not_offline_voices_for_juniors()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var source = File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", "AnnouncerControl.Talkback.cs"));
        Assert.Contains("ScribeWords.JuniorsStayHere(_settings.CoAnnouncerTalkbackJuniors)", source);
        Assert.DoesNotContain("OfflineVoicesForJuniors", source);
    }

    [Fact]
    public void A_settings_file_from_before_the_switch_keeps_juniors_in()
    {
        var read = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"CoAnnouncerThrowWord\":true}");
        Assert.NotNull(read);
        Assert.True(read!.CoAnnouncerTalkbackJuniors);
    }
}
