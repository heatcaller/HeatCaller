using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// Talkback (co-announcer plan, phase 3 step 4): the announcer holds a key,
/// a pedal or the button, asks a question off-air into their headset, lets
/// go, and the words go to the ask chain.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): the question is heard by ElevenLabs' realtime
/// speech to text, on a single-use token the club's relay mints per press,
/// with tonight's names as keyterms. Nothing is sent unless the key is held.
/// The same audio is kept on this PC while held, so when the relay has no
/// talkback, the internet is down, or the cloud answers nothing in time, the
/// laptop's own speech recognition hears it instead - a slower, rougher
/// answer beats none mid-race. With "Offline voices for juniors" on and a
/// junior racing tonight, nothing goes to the cloud at all: the question
/// might name the junior, and that can't be known before it's heard. Only
/// the headset path is built; feeding the PA mic through the laptop and
/// cutting it is a later step.
/// </remarks>
internal sealed class Talkback : IDisposable
{
    /// <summary>How long the cloud's words are waited for after the key is let go.</summary>
    public static readonly TimeSpan CommitWait = TimeSpan.FromSeconds(3);

    /// <summary>The longest press kept. A question is a sentence; a stuck pedal stops here.</summary>
    public static readonly TimeSpan DefaultLongestPress = TimeSpan.FromSeconds(30);

    /// <summary>This talkback's longest press.</summary>
    public TimeSpan LongestPress { get; }

    private const int Rate = 16_000;
    private const int MaxBytes = Rate * 2 * 30;

    private readonly Func<CancellationToken, Task<(string Token, string Model)?>> _token;
    private readonly Func<IScribeSocket> _socket;
    private readonly Func<byte[], IReadOnlyList<string>, string?> _local;
    private readonly object _gate = new();

    private MemoryStream? _held;
    private Task<IScribeSocket?>? _opening;
    private CancellationTokenSource? _press;
    private long _sent;
    private System.Diagnostics.Stopwatch _heldFor = new();
    private IReadOnlyList<string> _names = Array.Empty<string>();

    /// <param name="token">The relay's single-use token and the model to open, or null when the relay has no talkback.</param>
    /// <param name="socket">A new connection to ElevenLabs (a fake in tests).</param>
    /// <param name="local">This PC's own recognition of 16 kHz 16-bit mono audio, given tonight's names.</param>
    /// <param name="longestPress">How long a press may be held before it's dropped; tests shorten it.</param>
    public Talkback(
        Func<CancellationToken, Task<(string Token, string Model)?>> token,
        Func<IScribeSocket> socket,
        Func<byte[], IReadOnlyList<string>, string?> local,
        TimeSpan? longestPress = null)
    {
        _token = token;
        _socket = socket;
        _local = local;
        LongestPress = longestPress ?? DefaultLongestPress;
    }

    /// <summary>Talkback on this PC: the relay's token, ElevenLabs' socket, Windows speech.</summary>
    /// <param name="relay">The club's relay.</param>
    /// <param name="relayAllowed">False when the club keeps commentary off the relay (CommentaryUseRelay).</param>
    public static Talkback ForThisPc(RelayCommentaryClient relay, Func<bool> relayAllowed) =>
        new(ct => relayAllowed() ? relay.ListenTokenAsync(ct) : Task.FromResult<(string, string)?>(null), () => new ScribeSocket(), WindowsTranscriber.RecogniseOnce);

    /// <summary>Whether the key is held now.</summary>
    public bool Held
    {
        get
        {
            lock (_gate)
            {
                AbandonIfStuck();
                return _held is not null;
            }
        }
    }

    /// <summary>
    /// A press held past LongestPress is dropped, never asked.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, review of phase 3): F15 coming up is only seen while
    /// HeatCaller has the focus, so alt-tabbing mid-press lost it. Talkback
    /// then stayed held, the room-hearing stayed off, and the next release
    /// would have asked half a minute of commentary as a question. Called
    /// under the lock.
    /// </remarks>
    private void AbandonIfStuck()
    {
        if (_held is not null && _heldFor.Elapsed > LongestPress)
        {
            _press?.Cancel();
            _press?.Dispose();
            (_held, _opening, _press) = (null, null, null);
        }
    }

    /// <summary>Which ears heard the last question: "cloud", "this PC", or null for nothing heard.</summary>
    public string? LastHeardBy { get; private set; }

    /// <summary>
    /// The key went down. <paramref name="cloudAllowed"/> is false when the
    /// juniors rule keeps the question on this PC. A second press while held
    /// (a key repeating) changes nothing.
    /// </summary>
    public void Press(IReadOnlyList<string> keyterms, IReadOnlyList<string> names, bool cloudAllowed)
    {
        lock (_gate)
        {
            if (_held is not null)
            {
                return;
            }

            _held = new MemoryStream();
            _heldFor = System.Diagnostics.Stopwatch.StartNew();
            _sent = 0;
            _names = names;
            _press = new CancellationTokenSource(LongestPress + CommitWait);
            _opening = cloudAllowed ? OpenAsync(keyterms, _press.Token) : null;
        }
    }

    /// <summary>A frame of the mic. Ignored unless the key is held.</summary>
    public void Feed(float[] frame, int sampleRate)
    {
        byte[]? unsent = null;
        IScribeSocket? open = null;
        lock (_gate)
        {
            AbandonIfStuck();
            if (_held is null || _held.Length >= MaxBytes)
            {
                return;
            }

            _held.Write(WindowsTranscriber.To16k(frame, sampleRate));

            // Sent as it comes once the socket is open: everything not sent
            // yet, so audio from before it opened (OpenAsync sends what there
            // was) and from while it was opening isn't lost.
            if (_opening is { IsCompletedSuccessfully: true, Result: { } socket })
            {
                open = socket;
                unsent = _held.ToArray()[(int)_sent..];
                _sent = _held.Length;
            }
        }

        if (open is not null && unsent is { Length: > 0 })
        {
            _ = open.SendAsync(ScribeWords.Chunk(unsent, commit: false), CancellationToken.None);
        }
    }

    /// <summary>
    /// The key came up: the words heard, from the cloud if it answered in
    /// time, else from this PC, or null when nothing was made out.
    /// </summary>
    public async Task<string?> ReleaseAsync()
    {
        MemoryStream? held;
        Task<IScribeSocket?>? opening;
        CancellationTokenSource? press;
        IReadOnlyList<string> names;
        lock (_gate)
        {
            AbandonIfStuck();
            (held, opening, press, names) = (_held, _opening, _press, _names);
            (_held, _opening, _press) = (null, null, null);
        }

        if (held is null)
        {
            return null;
        }

        using (press)
        {
            var audio = held.ToArray();
            if (audio.Length < Rate / 5)
            {
                // A tap, not a question: under a fifth of a second.
                LastHeardBy = null;
                return null;
            }

            var cloud = opening is null ? null : await CloudWordsAsync(opening, press!.Token).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(cloud))
            {
                LastHeardBy = "cloud";
                return cloud.Trim();
            }

            string? local;
            try
            {
                local = _local(audio, names);
            }
            catch (Exception)
            {
                local = null;
            }

            LastHeardBy = string.IsNullOrWhiteSpace(local) ? null : "this PC";
            return string.IsNullOrWhiteSpace(local) ? null : local.Trim();
        }
    }

    private async Task<IScribeSocket?> OpenAsync(IReadOnlyList<string> keyterms, CancellationToken cancel)
    {
        IScribeSocket? socket = null;
        try
        {
            if (await _token(cancel).ConfigureAwait(false) is not { } ticket)
            {
                return null;
            }

            socket = _socket();
            await socket.ConnectAsync(ScribeWords.Address(ticket.Token, ticket.Model, keyterms), cancel).ConfigureAwait(false);

            byte[] sofar;
            lock (_gate)
            {
                sofar = _held?.ToArray() ?? Array.Empty<byte>();
                _sent = sofar.Length;
            }

            if (sofar.Length > 0)
            {
                await socket.SendAsync(ScribeWords.Chunk(sofar, commit: false), cancel).ConfigureAwait(false);
            }

            return socket;
        }
        catch (Exception)
        {
            socket?.Dispose();
            return null;
        }
    }

    private static async Task<string?> CloudWordsAsync(Task<IScribeSocket?> opening, CancellationToken press)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(press);
        wait.CancelAfter(CommitWait);
        IScribeSocket? socket = null;
        try
        {
            socket = await opening.WaitAsync(wait.Token).ConfigureAwait(false);
            if (socket is null)
            {
                return null;
            }

            // A little silence carries the commit: the message must hold audio.
            await socket.SendAsync(ScribeWords.Chunk(new byte[Rate / 10 * 2], commit: true), wait.Token).ConfigureAwait(false);
            while (await socket.ReceiveAsync(wait.Token).ConfigureAwait(false) is { } message)
            {
                var read = ScribeWords.Read(message);
                if (read.Kind == ScribeHeard.Committed)
                {
                    return read.Text;
                }

                if (read.Kind == ScribeHeard.Failed)
                {
                    return null;
                }
            }

            return null;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            socket?.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _press?.Cancel();
            _press?.Dispose();
            (_held, _opening, _press) = (null, null, null);
        }
    }
}

/// <summary>What a message from the realtime speech to text was.</summary>
internal enum ScribeHeard
{
    /// <summary>Anything else: the session starting, a warning.</summary>
    Other,

    /// <summary>Words so far, which may change.</summary>
    Partial,

    /// <summary>The words, final, after a commit.</summary>
    Committed,

    /// <summary>An error of any kind: the session is no use.</summary>
    Failed,
}

/// <summary>
/// ElevenLabs' realtime speech to text, as talkback uses it: the address,
/// the audio messages and the answers (from their API reference, 2 Dec 2026).
/// </summary>
internal static class ScribeWords
{
    /// <summary>The most keyterms sent: tonight's names first.</summary>
    public const int MaxKeyterms = 100;

    /// <summary>The most characters of keyterms sent, all together.</summary>
    public const int MaxKeytermChars = 1000;

    /// <summary>
    /// The socket's address: the model, the token, 16 kHz audio, commit on
    /// release, and the keyterms each as its own parameter.
    /// </summary>
    public static Uri Address(string token, string model, IReadOnlyList<string> keyterms)
    {
        var url = new StringBuilder("wss://api.elevenlabs.io/v1/speech-to-text/realtime")
            .Append("?model_id=").Append(Uri.EscapeDataString(model))
            .Append("&token=").Append(Uri.EscapeDataString(token))
            .Append("&audio_format=pcm_16000&commit_strategy=manual&language_code=en");
        foreach (var term in keyterms)
        {
            url.Append("&keyterms=").Append(Uri.EscapeDataString(term));
        }

        return new Uri(url.ToString());
    }

    /// <summary>One audio message: 16 kHz 16-bit mono, base64, committing when the key is let go.</summary>
    public static string Chunk(byte[] pcm16k, bool commit) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["message_type"] = "input_audio_chunk",
        ["audio_base_64"] = Convert.ToBase64String(pcm16k),
        ["commit"] = commit,
        ["sample_rate"] = 16_000,
    });

    /// <summary>What a message from the socket says. Anything unreadable is a failure.</summary>
    public static (ScribeHeard Kind, string? Text) Read(string message)
    {
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            var type = root.TryGetProperty("message_type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            var text = root.TryGetProperty("text", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;
            return type switch
            {
                "partial_transcript" => (ScribeHeard.Partial, text),
                "committed_transcript" or "committed_transcript_with_timestamps" => (ScribeHeard.Committed, text),
                "session_started" or "warning" => (ScribeHeard.Other, null),
                null => (ScribeHeard.Failed, null),
                _ when root.TryGetProperty("error", out _) => (ScribeHeard.Failed, null),
                _ => (ScribeHeard.Other, null),
            };
        }
        catch (JsonException)
        {
            return (ScribeHeard.Failed, null);
        }
    }

    /// <summary>
    /// The keyterms for tonight: the race on track, then the grids coming up,
    /// each name whole, then the words a question about racing uses - within
    /// the counts the service takes. A junior's name is left out when the
    /// club keeps juniors' names on this PC.
    /// </summary>
    public static IReadOnlyList<string> Keyterms(IEnumerable<AskEntry> entries, Func<string, bool> isJunior, bool juniorsStayHere)
    {
        string[] raceWords = { "gap", "lap", "fastest lap", "best lap", "leader", "P1", "P2", "P3", "head to head", "how far back", "time left", "laps left" };
        var terms = new List<string>();
        var chars = 0;
        foreach (var term in entries
                     .Where(e => !(juniorsStayHere && isJunior(e.Transponder)))
                     .Select(e => e.Name.Trim())
                     .Concat(raceWords)
                     .Where(n => n.Length is > 1 and <= 50)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (terms.Count == MaxKeyterms || chars + term.Length > MaxKeytermChars)
            {
                break;
            }

            terms.Add(term);
            chars += term.Length;
        }

        return terms;
    }

    /// <summary>
    /// Whether a question may be heard in the cloud tonight: not with the
    /// club keeping juniors' names on this PC and a junior racing tonight.
    /// </summary>
    public static bool CloudAllowed(bool juniorsStayHere, bool juniorTonight) => !(juniorsStayHere && juniorTonight);
}

/// <summary>A connection to the realtime speech to text. A seam so talkback is tested without the internet.</summary>
internal interface IScribeSocket : IDisposable
{
    Task ConnectAsync(Uri address, CancellationToken cancel);

    Task SendAsync(string message, CancellationToken cancel);

    /// <summary>The next text message, or null when the connection closed.</summary>
    Task<string?> ReceiveAsync(CancellationToken cancel);
}

/// <summary>The real connection, over a ClientWebSocket.</summary>
internal sealed class ScribeSocket : IScribeSocket
{
    private readonly ClientWebSocket _socket = new();
    private readonly SemaphoreSlim _sending = new(1, 1);

    public Task ConnectAsync(Uri address, CancellationToken cancel) => _socket.ConnectAsync(address, cancel);

    public async Task SendAsync(string message, CancellationToken cancel)
    {
        // One send at a time: a ClientWebSocket refuses two at once, and the
        // mic's frames and the commit can arrive together.
        await _sending.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            await _socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, cancel).ConfigureAwait(false);
        }
        finally
        {
            _sending.Release();
        }
    }

    public async Task<string?> ReceiveAsync(CancellationToken cancel)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            var got = await _socket.ReceiveAsync(buffer, cancel).ConfigureAwait(false);
            if (got.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, got.Count);
            if (message.Length > 256 * 1024)
            {
                return null;
            }

            if (got.EndOfMessage)
            {
                return Encoding.UTF8.GetString(message.ToArray());
            }
        }
    }

    public void Dispose()
    {
        _socket.Abort();
        _socket.Dispose();
        _sending.Dispose();
    }
}
