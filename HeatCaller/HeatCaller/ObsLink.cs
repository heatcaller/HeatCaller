using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace HeatCaller;

/// <summary>What can ask OBS things: the OBS link, or a stand-in in a test.</summary>
public interface IObsRequests
{
    /// <summary>
    /// Sends one request and waits for OBS's answer: the whole answer's "d"
    /// (requestType, requestStatus, responseData), or null when the link is
    /// down or OBS didn't answer in <paramref name="timeout"/>.
    /// </summary>
    Task<JsonElement?> RequestAsync(string type, object? data, TimeSpan timeout, CancellationToken token);

    /// <summary>The next event of <paramref name="eventType"/> (its eventData) that <paramref name="match"/> accepts, or null after <paramref name="timeout"/>.</summary>
    Task<JsonElement?> WaitForEventAsync(string eventType, Func<JsonElement, bool>? match, TimeSpan timeout, CancellationToken token);

    /// <summary>True when the OBS on the other end is on this laptop, so a stream key may be sent to it (N4).</summary>
    bool ObsIsThisPc { get; }
}

/// <summary>Which kind of trouble the OBS link is in (S2.9). Each is said differently.</summary>
public enum ObsProblem
{
    None,
    /// <summary>OBS closed the link with 4009: the password is wrong. The link stops knocking until it changes.</summary>
    PasswordRefused,
    /// <summary>Nothing answered at all before the timeout: the wrong address, client isolation, a firewall, a PC that's off.</summary>
    NothingAnswering,
    /// <summary>The PC is there but nothing listens on that port: OBS is closed or its WebSocket server is off.</summary>
    ConnectionRefused,
    /// <summary>The name can't be found, or there's no route to that address from this laptop.</summary>
    NoRoute,
    /// <summary>OBS older than 28.</summary>
    TooOld,
    /// <summary>The link was up but OBS stopped answering the heartbeat (a Wi-Fi drop, N14).</summary>
    StoppedAnswering,
    /// <summary>OBS closed the link (it was closed, or its server restarted).</summary>
    ClosedByObs,
    Other,
}

/// <summary>What OBS's last GetStats said (S3.6): its CPU, frames it couldn't draw or send, and the disk left.</summary>
public sealed record ObsStats(
    double CpuPercent,
    long RenderSkippedFrames,
    long RenderTotalFrames,
    long OutputSkippedFrames,
    long OutputTotalFrames,
    double AvailableDiskMb,
    DateTime AtUtc)
{
    /// <summary>The share of frames OBS couldn't send (encoding) or draw (rendering), whichever is worse, as a percentage.</summary>
    public double SkippedPercent => Math.Max(
        OutputTotalFrames > 0 ? 100.0 * OutputSkippedFrames / OutputTotalFrames : 0,
        RenderTotalFrames > 0 ? 100.0 * RenderSkippedFrames / RenderTotalFrames : 0);

    /// <summary>GetStats' responseData, or null when it isn't that.</summary>
    public static ObsStats? From(JsonElement responseData, DateTime nowUtc)
    {
        if (responseData.ValueKind != JsonValueKind.Object || !responseData.TryGetProperty("cpuUsage", out _))
        {
            return null;
        }

        return new ObsStats(
            ObsJson.Number(responseData, "cpuUsage"),
            (long)ObsJson.Number(responseData, "renderSkippedFrames"),
            (long)ObsJson.Number(responseData, "renderTotalFrames"),
            (long)ObsJson.Number(responseData, "outputSkippedFrames"),
            (long)ObsJson.Number(responseData, "outputTotalFrames"),
            ObsJson.Number(responseData, "availableDiskSpace"),
            nowUtc);
    }
}

/// <summary>
/// How the OBS link and OBS's stream stand right now, as one snapshot
/// (S2.10, S3.6, S11.2). Swapped whole, so any thread can read it.
/// </summary>
public sealed record ObsStatus
{
    public static readonly ObsStatus Off = new();

    public bool Connected { get; init; }
    public bool Streaming { get; init; }
    public bool Reconnecting { get; init; }
    /// <summary>OBS's outputCongestion, 0 to 1.</summary>
    public double Congestion { get; init; }
    public long Bytes { get; init; }
    public long OutputSkippedFrames { get; init; }
    public long OutputTotalFrames { get; init; }
    /// <summary>How long OBS has been streaming (outputDuration).</summary>
    public TimeSpan Duration { get; init; }
    /// <summary>"33.0.3", or null before GetVersion answered.</summary>
    public string? ObsVersion { get; init; }
    /// <summary>The last GetStats, or null before one answered.</summary>
    public ObsStats? Stats { get; init; }
    public bool Recording { get; init; }

    /// <summary>
    /// When OBS's recording started, on this laptop's clock (now less
    /// GetRecordStatus' outputDuration, or when RecordStateChanged said it
    /// started); null when not recording or not known. Bug hunt 29 lookback:
    /// so a note that HeatCaller started a recording is only taken for the
    /// recording it was written for (StreamWiring.RecordingNoteTaken).
    /// </summary>
    public DateTime? RecordingSinceUtc { get; init; }

    /// <summary>The file OBS's last recording went to, from RecordStateChanged or StopRecord.</summary>
    public string? LastRecordPath { get; init; }
    /// <summary>When OBS last answered anything, on this laptop's clock.</summary>
    public DateTime? HeardUtc { get; init; }

    /// <summary>OBS has said, on this connection, whether it is streaming (an answer to GetStreamStatus, or the stream starting or stopping).</summary>
    public bool StreamKnown { get; init; }

    /// <summary>OBS has said, on this connection, whether it is recording (an answer to GetRecordStatus, or the recording starting or stopping).</summary>
    public bool RecordKnown { get; init; }

    /// <summary>
    /// True once OBS has said both whether it streams and whether it records
    /// on the connection that is up now. Until then Streaming and Recording
    /// are only "not heard yet", not "no".
    /// WHY (30 Nov 2026, bug hunt 26 #22): a new connection starts as
    /// "connected, not streaming, not recording" and two separate loops fill
    /// the two answers in. A rule that read the snapshot in between took
    /// "not heard yet" for "no": the keep-a-copy rule saw a live stream as
    /// stopped and started (HeatCaller's own recording stopped mid-stream and
    /// a second file begun), or asked OBS to start a recording that was
    /// already running and left "Starting the recording didn't work" on the
    /// OBS card. Anything that acts on Streaming or Recording waits for this.
    /// False on every new connection and once the link has gone (LinkGone).
    /// </summary>
    public bool StreamAndRecordKnown => Connected && StreamKnown && RecordKnown;

    /// <summary>
    /// When OBS stopped the stream while reconnecting to YouTube - it tried
    /// again and gave up - or null. Cleared when the stream starts again.
    /// </summary>
    public DateTime? GaveUpUtc { get; init; }

    /// <summary>
    /// This snapshot after OBS said the stream started or stopped.
    /// WHY (30 Nov 2026, Asher: "at every step on the chain it should be
    /// monitoring"): a stop while reconnecting is OBS giving up on YouTube,
    /// which looked the same as a stop on purpose. It's kept (GaveUpUtc).
    /// </summary>
    public ObsStatus WithStreamEvent(bool started, DateTime nowUtc) => this with
    {
        Streaming = started,
        Reconnecting = false,
        // Bug hunt 30 C2: a stop the director asked for is never OBS giving up.
        GaveUpUtc = started ? null : Reconnecting && !StopWanted ? nowUtc : GaveUpUtc,
        StopWanted = !started && StopWanted,
    };

    /// <summary>
    /// The director asked for the stream to stop (Stop, or HeatCaller sent
    /// OBS StopStream), so the next stop isn't OBS giving up. Dropped when the
    /// stream starts again.
    /// </summary>
    public bool StopWanted { get; init; }

    /// <summary>
    /// This snapshot once the director has asked for the stream to stop: any
    /// give-up is over, and the stop that follows isn't one. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 C2): a stop that landed while OBS was
    /// reconnecting was always taken for OBS giving up, even when it was the
    /// director's own Stop (OBS sends no "reconnected" first). The OBS to
    /// YouTube light then went red for half an hour - "OBS lost YouTube...
    /// gave up... press Go live" - during prize-giving, for a stream ended
    /// on purpose. A stop pressed only in OBS's own window mid-reconnect
    /// still can't be told from a give-up.
    /// </remarks>
    public ObsStatus WithStopWanted() => this with { StopWanted = true, GaveUpUtc = null };

    /// <summary>
    /// This snapshot once the link has dropped: not connected, and nothing
    /// known about OBS's stream or recording any more.
    /// WHY (29 Nov 2026, bug hunt 25 #42): only Connected was cleared, so
    /// after OBS crashed or its PC went away mid-stream the snapshot went on
    /// saying OBS was streaming and recording until the next connection.
    /// Measure refused with "OBS is streaming", Go live with OBS on another PC
    /// said "OBS is already streaming.", and the Stream page's YouTube row
    /// said "though OBS is still sending" about an OBS that was gone.
    /// What OBS last said it had sent (bytes, duration, stats, version, the
    /// last recording's file) is kept; the next connection asks again.
    /// </summary>
    public ObsStatus LinkGone() =>
        // Bug hunt 26 #22: and neither answer has been heard on the next connection yet.
        this with { Connected = false, Streaming = false, Reconnecting = false, Recording = false, RecordingSinceUtc = null, Congestion = 0, StreamKnown = false, RecordKnown = false };

    /// <summary>
    /// This snapshot with GetRecordStatus' responseData folded in: whether OBS
    /// records, and since when (bug hunt 29 lookback); null when the answer
    /// doesn't say whether it records. Pure.
    /// </summary>
    public ObsStatus? WithRecordStatus(JsonElement responseData, DateTime nowUtc)
    {
        if (responseData.ValueKind != JsonValueKind.Object
            || !responseData.TryGetProperty("outputActive", out var active)
            || active.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        var recording = active.GetBoolean();
        DateTime? since = !recording ? null
            : responseData.TryGetProperty("outputDuration", out var duration) && duration.TryGetDouble(out var ms) && ms >= 0
                ? nowUtc - TimeSpan.FromMilliseconds(ms)
                : Recording ? RecordingSinceUtc : null;

        return this with { Recording = recording, RecordingSinceUtc = since, RecordKnown = true };
    }

    /// <summary>This snapshot with GetStreamStatus' responseData folded in.</summary>
    public ObsStatus WithStreamStatus(JsonElement responseData, DateTime nowUtc)
    {
        if (responseData.ValueKind != JsonValueKind.Object || !responseData.TryGetProperty("outputActive", out var active)
            || active.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return this;
        }

        return this with
        {
            Streaming = active.GetBoolean(),
            // Bug hunt 30 C2: a stream OBS says has started again (no event heard) is a new one.
            StopWanted = StopWanted && !(active.GetBoolean() && !Streaming),
            StreamKnown = true,
            Reconnecting = responseData.TryGetProperty("outputReconnecting", out var r) && r.ValueKind == JsonValueKind.True,
            Congestion = ObsJson.Number(responseData, "outputCongestion"),
            Bytes = (long)ObsJson.Number(responseData, "outputBytes"),
            OutputSkippedFrames = (long)ObsJson.Number(responseData, "outputSkippedFrames"),
            OutputTotalFrames = (long)ObsJson.Number(responseData, "outputTotalFrames"),
            Duration = TimeSpan.FromMilliseconds(Math.Max(0, ObsJson.Number(responseData, "outputDuration"))),
            HeardUtc = nowUtc,
        };
    }
}

/// <summary>
/// Where OBS sends its stream, without the key (S4.1, N4): the service type
/// and name, the server, whether a key is set, and its last four characters.
/// </summary>
public sealed record ObsServiceSummary(string ServiceType, string ServiceName, string Server, bool HasKey, string KeyLast4)
{
    /// <summary>GetStreamServiceSettings' responseData reduced; the key itself goes nowhere.</summary>
    public static ObsServiceSummary From(JsonElement responseData)
    {
        var type = ObsJson.Text(responseData, "streamServiceType");
        var settings = responseData.ValueKind == JsonValueKind.Object && responseData.TryGetProperty("streamServiceSettings", out var s) && s.ValueKind == JsonValueKind.Object ? s : default;
        var key = settings.ValueKind == JsonValueKind.Object ? ObsJson.Text(settings, "key") : string.Empty;

        return new ObsServiceSummary(
            type,
            settings.ValueKind == JsonValueKind.Object ? ObsJson.Text(settings, "service") : string.Empty,
            settings.ValueKind == JsonValueKind.Object ? ObsJson.Text(settings, "server") : string.Empty,
            key.Length > 0,
            // Only from a key long enough that four characters don't give it away.
            key.Length >= 8 ? key[^4..] : string.Empty);
    }
}

/// <summary>Small readers for OBS's JSON answers.</summary>
public static class ObsJson
{
    public static double Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var n) ? n : 0;

    public static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>True when an answer's requestStatus.result is true.</summary>
    public static bool Succeeded(JsonElement? answer) =>
        answer is { } d && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("requestStatus", out var status)
        && status.TryGetProperty("result", out var ok) && ok.ValueKind == JsonValueKind.True;

    /// <summary>An answer's requestStatus.code (100 is success), or 0 with none.</summary>
    public static int Code(JsonElement? answer) =>
        answer is { } d && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("requestStatus", out var status)
        && status.TryGetProperty("code", out var code) && code.TryGetInt32(out var n) ? n : 0;

    /// <summary>What OBS said went wrong, or "".</summary>
    public static string Comment(JsonElement? answer) =>
        answer is { } d && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("requestStatus", out var status) ? Text(status, "comment") : string.Empty;

    /// <summary>An answer's responseData, or an Undefined element.</summary>
    public static JsonElement Data(JsonElement? answer) =>
        answer is { } d && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("responseData", out var data) ? data : default;
}

/// <summary>What the link can be given in a test instead of the real files, network and clocks.</summary>
internal sealed record ObsLinkOptions
{
    public Func<ObsWebSocketConfig?> ReadConfig { get; init; } = () => ObsConfigFile.TryRead();
    public Func<string, bool> IsThisPc { get; init; } = ObsHost.IsThisPc;
    public TimeSpan HeartbeatEvery { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan StatsEvery { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan SettingsCheck { get; init; } = TimeSpan.FromSeconds(2);
    public Func<int, TimeSpan> RetryWait { get; init; } = failures => ObsLink.RetryWait(failures, Random.Shared.NextDouble());
    /// <summary>The wait between tries just after TryNow (Start OBS), in place of the back-off.</summary>
    public TimeSpan KeenWait { get; init; } = TimeSpan.FromSeconds(1);
    /// <summary>The port OBS uses out of the box, tried when the saved one gets no answer (S2.4). Null tries none.</summary>
    public int? UsualPort { get; init; } = ObsLink.UsualPort;
}

/// <summary>
/// THE OBS LINK (14 Nov 2026, race video plan Phase 0). OBS 28 and later has
/// a WebSocket server built in (Tools > WebSocket Server Settings, port 4455).
/// This connects to it on the club's network, from its own thread - never the
/// timing thread, and a failure here never touches timing - and listens for
/// the stream starting and stopping (StreamStateChanged). Each is stamped on
/// this laptop's own clock as it arrives and handed to StreamTonight, which
/// is what lines the races up with the YouTube video.
///
/// Protocol v5: Hello (op 0, with a challenge when OBS has a password),
/// Identify (op 1, rpcVersion 1, subscribed to Outputs events), Identified
/// (op 2), then events (op 5), requests (op 6) and their answers (op 7). The
/// password's answer is base64(sha256(base64(sha256(password + salt)) + challenge)).
///
/// The stream setup plan (28 Nov 2026) added: the port and password from
/// OBS's own settings file when OBS is on this laptop (S2.1); no knocking
/// after OBS refuses the password (S2.3); each kind of failure said in its
/// own words, naming the address (S2.4, S2.9); a heartbeat that notices a
/// dead link (S2.10) with backoff of 5, 10, 20 and 30 s; GetStats every 30 s
/// (S3.6); and a general request API (RequestAsync) for setting OBS up (S3),
/// all sent from one send loop.
/// </summary>
public sealed class ObsLink : IDisposable, IObsRequests, IStreamObs
{
    /// <summary>The port OBS's WebSocket server uses out of the box.</summary>
    public const int UsualPort = 4455;

    /// <summary>The oldest OBS with obs-websocket 5 built in.</summary>
    public const int OldestObs = 28;

    private readonly Func<AppSettings> _settings;
    private readonly StreamTonight _stream;
    private readonly Action<string>? _log;
    private readonly ObsLinkOptions _options;
    private readonly CancellationTokenSource _stop = new();
    private Task? _run;

    /// <summary>"off", "connecting", "connected", "streaming", or a short problem in words.</summary>
    public string State { get; private set; } = "off";

    /// <summary>Which kind of trouble the link is in, or None.</summary>
    public ObsProblem Problem { get; private set; }

    /// <summary>The port OBS last answered on, which may not be the saved one (S2.4: "offer to switch").</summary>
    public int? AnsweredOnPort { get; private set; }

    private ObsStatus _status = ObsStatus.Off;

    /// <summary>The latest snapshot of the link and OBS's stream. Safe from any thread.</summary>
    public ObsStatus Status => Volatile.Read(ref _status);

    public ObsLink(Func<AppSettings> settings, StreamTonight stream, Action<string>? log = null)
        : this(settings, stream, log, null)
    {
    }

    internal ObsLink(Func<AppSettings> settings, StreamTonight stream, Action<string>? log, ObsLinkOptions? options)
    {
        _settings = settings;
        _stream = stream;
        _log = log;
        _options = options ?? new ObsLinkOptions();
    }

    public void Start()
    {
        _run ??= Task.Run(() => RunAsync(_stop.Token));
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _run?.Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { /* closing */ }
        _live?.FailAll();
        _stop.Dispose();
    }

    /// <summary>The answer to OBS's password challenge.</summary>
    public static string AuthAnswer(string password, string salt, string challenge)
    {
        var secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    /// <summary>What a StreamStateChanged event says: true started, false stopped, null neither.</summary>
    public static bool? StreamEvent(JsonElement message)
    {
        if (!message.TryGetProperty("op", out var op) || op.GetInt32() != 5
            || !message.TryGetProperty("d", out var d)
            || !d.TryGetProperty("eventType", out var type) || type.GetString() != "StreamStateChanged"
            || !d.TryGetProperty("eventData", out var data) || !data.TryGetProperty("outputState", out var state))
        {
            return null;
        }

        return state.GetString() switch
        {
            "OBS_WEBSOCKET_OUTPUT_STARTED" => true,
            "OBS_WEBSOCKET_OUTPUT_STOPPED" => false,
            _ => null,
        };
    }

    /// <summary>
    /// OBS's answer to GetStreamStatus (op 7): whether it is streaming, and
    /// since when on this laptop's clock (now less outputDuration, when OBS
    /// gives it). Null for any other message.
    /// </summary>
    /// <remarks>
    /// WHY (28 Nov 2026, stream setup plan S11.2): GetRecordStatus' answer
    /// has outputActive and outputDuration too, so once HeatCaller asks about
    /// the recording, an answer that names another request is not the stream.
    /// </remarks>
    public static (bool Streaming, DateTime? LiveSinceUtc)? StreamStatus(JsonElement message, DateTime nowUtc)
    {
        if (!message.TryGetProperty("op", out var op) || op.GetInt32() != 7
            || !message.TryGetProperty("d", out var d)
            || (d.TryGetProperty("requestType", out var type) && type.GetString() != "GetStreamStatus")
            || !d.TryGetProperty("responseData", out var data))
        {
            return null;
        }

        return StreamStatusOf(data, nowUtc);
    }

    /// <summary>GetStreamStatus' responseData: streaming or not, and since when on this laptop's clock.</summary>
    public static (bool Streaming, DateTime? LiveSinceUtc)? StreamStatusOf(JsonElement data, DateTime nowUtc)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("outputActive", out var active)
            || active.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        DateTime? since = active.GetBoolean() && data.TryGetProperty("outputDuration", out var duration) && duration.TryGetDouble(out var ms) && ms >= 0
            ? nowUtc - TimeSpan.FromMilliseconds(ms)
            : null;

        return (active.GetBoolean(), since);
    }

    private const string ProblemKey = "ObsProblem";

    /// <summary>
    /// What OBS closing the link means. 4009 is obs-websocket's
    /// AuthenticationFailed: a wrong or missing password (bug hunt 19, #23),
    /// said as such rather than "isn't answering".
    /// </summary>
    public static Exception Closed(WebSocketCloseStatus? status)
    {
        if ((int?)status == 4009)
        {
            var refused = new InvalidOperationException("OBS refused the password. Check it matches the one in OBS's WebSocket Server Settings.");
            refused.Data[ProblemKey] = ObsProblem.PasswordRefused;
            return refused;
        }

        return new WebSocketException("OBS closed the link.");
    }

    /// <summary>What the link says (State, and the log) after a connection failed with <paramref name="ex"/>.</summary>
    /// <remarks>
    /// WHY (23 Nov 2026, bug hunt 24): an OBS PC that never answers (off,
    /// asleep, wrong address, or its firewall not letting port 4455 in) runs
    /// out the five-second connect timeout, and ClientWebSocket throws that
    /// as a plain cancel. Only WebSocket, socket and HTTP errors were said as
    /// "isn't answering", so the Race video card read "OBS link: The
    /// operation was canceled." - nothing had been cancelled, and there was
    /// no hint to look at the PC. Any cancel that gets this far is the
    /// connect timeout: the app closing and the settings changing are both
    /// caught before it.
    /// </remarks>
    public static string FailureWords(Exception ex) =>
        ex is WebSocketException or System.Net.Sockets.SocketException or HttpRequestException or OperationCanceledException
            ? "OBS isn't answering - is it open, with its WebSocket server on?"
            : ex.Message;

    /// <summary>The same failure said with the address it was at (S2.4, S2.9).</summary>
    public static string FailureWords(Exception ex, string host, int port, bool samePc) =>
        Classify(ex) is var kind && kind == ObsProblem.Other ? ex.Message : ProblemWords(kind, host, port, samePc, null);

    /// <summary>
    /// Which kind of failure <paramref name="ex"/> is. WHY (28 Nov 2026,
    /// stream setup plan S2.9 / network review N6): a timeout (client
    /// isolation, the wrong address, a firewall), a refused connection (the
    /// PC is there, OBS's server is off) and no route are three different
    /// fixes, and all of them read "OBS isn't answering".
    /// </summary>
    public static ObsProblem Classify(Exception ex)
    {
        if (ex.Data[ProblemKey] is ObsProblem marked)
        {
            return marked;
        }

        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e.Data[ProblemKey] is ObsProblem inner)
            {
                return inner;
            }

            if (e is SocketException socket)
            {
                return socket.SocketErrorCode switch
                {
                    SocketError.ConnectionRefused => ObsProblem.ConnectionRefused,
                    SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain
                        or SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.HostDown or SocketError.NetworkDown => ObsProblem.NoRoute,
                    SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown => ObsProblem.ClosedByObs,
                    _ => ObsProblem.NothingAnswering,
                };
            }
        }

        return ex switch
        {
            OperationCanceledException => ObsProblem.NothingAnswering,
            HttpRequestException => ObsProblem.NothingAnswering,
            WebSocketException { InnerException: null } => ObsProblem.ClosedByObs,
            WebSocketException => ObsProblem.NothingAnswering,
            _ => ObsProblem.Other,
        };
    }

    /// <summary>
    /// The sentence for each kind of trouble, naming the address (S2.4, S2.9).
    /// <paramref name="samePc"/> says where to turn the server on in this
    /// laptop's OBS rather than "on that PC".
    /// </summary>
    public static string ProblemWords(ObsProblem kind, string host, int port, bool samePc, string? obsVersion)
    {
        var at = $"{host}:{port}";
        var usual = port != UsualPort ? $" OBS normally uses {UsualPort}." : string.Empty;
        const string turnOn = "In OBS: Tools → WebSocket Server Settings → tick Enable WebSocket server.";

        return kind switch
        {
            ObsProblem.None => string.Empty,
            ObsProblem.PasswordRefused => samePc
                ? $"OBS at {at} refused the password, even the one in its own settings. Copy it again from Tools → WebSocket Server Settings → Show Connect Info."
                : $"OBS at {at} refused the password. Copy it again from Tools → WebSocket Server Settings → Show Connect Info.",
            ObsProblem.NothingAnswering => samePc
                ? $"Nothing is answering at {at}.{usual} Is OBS open on this laptop? {turnOn}"
                : $"Nothing is answering at {at}.{usual} Check the address, that OBS is open on that PC, and that both PCs are on the same network.",
            ObsProblem.ConnectionRefused => samePc
                ? $"OBS isn't listening at {at}.{usual} Is OBS open? {turnOn}"
                : $"The PC at {host} is there, but nothing is listening on port {port}.{usual} Is OBS open on it? {turnOn}",
            ObsProblem.NoRoute => $"This laptop can't reach {at}. Check the address, and that both PCs are on the same network.",
            ObsProblem.TooOld => $"OBS {(string.IsNullOrEmpty(obsVersion) ? string.Empty : obsVersion + " ")}at {at} is too old. HeatCaller needs OBS {OldestObs} or newer.",
            ObsProblem.StoppedAnswering => $"OBS at {at} stopped answering. Trying again.",
            ObsProblem.ClosedByObs => $"OBS at {at} closed the link. Trying again.",
            _ => $"OBS at {at} isn't answering.",
        };
    }

    /// <summary>
    /// How long to wait after the <paramref name="failures"/>th failure in a
    /// row: 5, 10, 20, then 30 s. WHY (28 Nov 2026, stream setup plan S2.10):
    /// a fixed 10 s retry from every laptop at a venue knocks in step; a
    /// little jitter (<paramref name="jitter01"/>, 0 to 1, takes up to a
    /// fifth off) spreads them, and the wait never goes over 30 s.
    /// </summary>
    public static TimeSpan RetryWait(int failures, double jitter01)
    {
        var seconds = Math.Max(1, failures) switch
        {
            1 => 5,
            2 => 10,
            3 => 20,
            _ => 30,
        };

        return TimeSpan.FromSeconds(seconds * (1 - 0.2 * Math.Clamp(jitter01, 0, 1)));
    }

    /// <summary>OBS's major version from GetVersion's obsVersion ("33.0.3" is 33), or null.</summary>
    public static int? MajorVersion(string? obsVersion) =>
        obsVersion is { Length: > 0 } && int.TryParse(obsVersion.Split('.', '-', ' ')[0], out var major) ? major : null;

    /// <summary>Which OBS the settings point at: host, port and password - or null with neither race video nor scene switching on.</summary>
    public readonly record struct Target(string Host, int Port, string Password)
    {
        /// <summary>Never the password.</summary>
        public override string ToString() => $"{Host}:{Port}";
    }

    /// <summary>The OBS <paramref name="settings"/> say to connect to, or null when neither race video nor scene switching is on. No host typed is OBS on this laptop.</summary>
    /// <remarks>Bug hunt 31 C1: a blank host gave null here, so the link stayed "off" with OBS on this laptop (see ObsHost.ForLink).</remarks>
    public static Target? TargetOf(AppSettings settings) =>
        settings.VideoEnabled || settings.ObsSwitchScenes
            ? new Target(ObsHost.ForLink(settings.VideoObsHost), settings.VideoObsPort, settings.VideoObsPassword ?? string.Empty)
            : null;

    /// <summary>
    /// What the link really uses: the saved target, with the password from
    /// OBS's own settings file when OBS is on this laptop and auto-connect is
    /// on (S2.1). <paramref name="file"/> is null otherwise. The saved port is
    /// tried first; the file's port comes next (see PortsToTry).
    /// </summary>
    public static Target Effective(Target saved, ObsWebSocketConfig? file) =>
        file is null
            ? saved
            : saved with { Password = file.AuthRequired ? file.Password : string.Empty };

    /// <summary>
    /// The ports to try, in order: the saved one, then the one OBS's settings
    /// file says (same PC), then OBS's usual 4455 (S2.4: "HeatCaller tries
    /// 4455 when the saved port gets no answer").
    /// </summary>
    public static IReadOnlyList<int> PortsToTry(int saved, int? filePort, int? usualPort)
    {
        var ports = new List<int> { saved };

        foreach (var port in new[] { filePort, usualPort })
        {
            if (port is { } p && p is > 0 and <= 65535 && !ports.Contains(p))
            {
                ports.Add(p);
            }
        }

        return ports;
    }

    private void SetProblem(ObsProblem kind, string words)
    {
        Problem = kind;

        // WHY (1 Dec 2026, bug hunt 31 C2): this compared against State, but
        // every round of tries sets State to "connecting" first, so the same
        // problem was logged on every retry: every 30 s all night with OBS
        // closed (about 700 lines), and every second just after Start OBS.
        // The last problem logged is kept until the link connects or goes off.
        if (_loggedProblem != words)
        {
            _log?.Invoke($"[video] OBS link: {words}");
            _loggedProblem = words;
        }

        State = words;
    }

    /// <summary>The problem words last written to the log, or null since it connected or went off (bug hunt 31 C2).</summary>
    private string? _loggedProblem;

    private void SetStatus(Func<ObsStatus, ObsStatus> change)
    {
        ObsStatus now;

        lock (_statusGate)
        {
            now = change(_status);
            Volatile.Write(ref _status, now);
        }

        // WHY (3 Dec 2026, stream reliability phase 0 lookback): the night it
        // hung, nothing said when OBS started or stopped sending, or began
        // reconnecting. Only those few facts are written, and only when one changes.
        StreamJournal.Changed("obs", StreamJournal.ObsLine(now));
    }

    private readonly object _statusGate = new();

    private async Task RunAsync(CancellationToken token)
    {
        var failures = 0;
        Target? refused = null;
        var refusedKicks = 0;

        while (!token.IsCancellationRequested)
        {
            var settings = _settings();

            if (TargetOf(settings) is not { } saved)
            {
                State = "off";
                Problem = ObsProblem.None;
                _loggedProblem = null;
                refused = null;
                failures = 0;
                await Delay(TimeSpan.FromSeconds(5), token);
                continue;
            }

            var samePc = _options.IsThisPc(saved.Host);
            var file = samePc && settings.VideoObsAutoConnect ? SafeReadConfig() : null;
            var target = Effective(saved, file);

            // WHY (28 Nov 2026, stream setup plan S2.3): after OBS refused the
            // password the link knocked again every ten seconds, and OBS put up
            // a pop-up each time. Now it waits for the host, the port or the
            // password (typed, or in OBS's own settings file) to change.
            if (StillWaitingAfterRefusal(refused, target, refusedKicks, Volatile.Read(ref _kicks)))
            {
                await Delay(_options.SettingsCheck, token);
                continue;
            }

            refused = null;
            var kicksAtKnock = Volatile.Read(ref _kicks);
            var ports = PortsToTry(target.Port, file?.Port, _options.UsualPort);
            Exception? first = null;
            var tried = target.Port;

            try
            {
                // Each port in turn while nothing answers. A connection only
                // ever ends by throwing, or returning because the settings
                // changed - then straight on to the new OBS, or to "off",
                // without a wait.
                for (var i = 0; ; i++)
                {
                    State = "connecting";
                    tried = ports[i];

                    try
                    {
                        await OneConnectionAsync(saved, target with { Port = ports[i] }, samePc, token);
                        failures = 0;
                        break;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && !_identified
                        && i + 1 < ports.Count && Classify(ex) is ObsProblem.NothingAnswering or ObsProblem.ConnectionRefused)
                    {
                        // Said with the saved port, not the last one tried.
                        first ??= ex;
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Nothing answering is said with the saved port; but an OBS
                // that answered on another port and refused the password is
                // said (and stopped) as that, at the port that refused.
                var own = Classify(ex);
                var answered = _identified || own == ObsProblem.PasswordRefused;
                var kind = answered ? own : Classify(first ?? ex);

                if (kind == ObsProblem.PasswordRefused)
                {
                    // WHY (28 Nov 2026, stream setup plan S2.1): OBS's
                    // password changed while HeatCaller was connected. Read
                    // OBS's settings file again before saying anything.
                    if (file is not null && SafeReadConfig() is { } again && Effective(saved, again) != target)
                    {
                        _log?.Invoke("[video] OBS's password changed in its settings - trying the new one.");
                        continue;
                    }

                    refused = target;
                    refusedKicks = kicksAtKnock;
                }

                var failedPort = answered ? tried : target.Port;
                SetProblem(kind, ProblemWords(kind, saved.Host, failedPort, samePc && file is not null, Status.ObsVersion));

                if (kind != ObsProblem.PasswordRefused)
                {
                    // It was up, then OBS went: back in 5 s, then backing off.
                    // An OBS too old to use isn't going to change in seconds.
                    failures = kind == ObsProblem.TooOld ? 4 : _identified ? 1 : failures + 1;

                    // WHY (29 Nov 2026, Asher, Start OBS): just after HeatCaller
                    // started OBS, OBS takes a few seconds to open its WebSocket
                    // server; the back-off had grown to 30 s while it was closed,
                    // so the director waited up to half a minute. While keen, it
                    // tries every second, and the back-off starts again after.
                    var keen = Keen;
                    if (keen)
                    {
                        failures = 0;
                    }

                    await DelayUnlessChanged(keen ? _options.KeenWait : _options.RetryWait(failures), saved, token);
                }
            }
        }
    }

    private ObsWebSocketConfig? SafeReadConfig()
    {
        try
        {
            return _options.ReadConfig();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Waits <paramref name="wait"/>, or less if the settings stop pointing at <paramref name="saved"/>.</summary>
    private async Task DelayUnlessChanged(TimeSpan wait, Target saved, CancellationToken token)
    {
        var until = DateTime.UtcNow + wait;
        var kicks = Volatile.Read(ref _kicks);

        while (!token.IsCancellationRequested && DateTime.UtcNow < until)
        {
            var left = until - DateTime.UtcNow;
            await Delay(left < _options.SettingsCheck ? left : _options.SettingsCheck, token);

            if (TargetOf(_settings()) != saved || Volatile.Read(ref _kicks) != kicks)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Whether the link still waits after OBS refused the password, rather
    /// than knock again: the same host, port and password it was refused
    /// with, and no TryNow since that knock. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 C1): it waited only for HeatCaller's own
    /// OBS settings to change. A fix made on OBS's side - Enable
    /// Authentication unticked, or OBS's password set to the one HeatCaller
    /// has, with OBS on a second PC - changed nothing it looked at, and Go
    /// live, Start OBS and the start-up launch (TryNow) didn't reach it
    /// either. The light stayed on "refused the password" and every Go live
    /// failed until HeatCaller was restarted. Now each TryNow knocks once
    /// more - one knock, so OBS's pop-up comes only when the director asks.
    /// </remarks>
    internal static bool StillWaitingAfterRefusal(Target? refused, Target target, int kicksAtRefusal, int kicksNow) =>
        refused == target && kicksAtRefusal == kicksNow;

    // TryNow: how many times it was asked, and until when it tries every second (UTC ticks).
    private int _kicks;
    private long _keenUntilTicks;

    private bool Keen => DateTime.UtcNow.Ticks < Interlocked.Read(ref _keenUntilTicks);

    /// <summary>
    /// Try OBS again now, then every second for <paramref name="keenFor"/>
    /// (a minute when not given), instead of waiting out the back-off: for
    /// just after HeatCaller started OBS (Start OBS, 29 Nov 2026).
    /// </summary>
    /// <remarks>
    /// After OBS refused the password it also knocks once more, however the
    /// settings stand (bug hunt 30 C1, StillWaitingAfterRefusal).
    /// </remarks>
    public void TryNow(TimeSpan? keenFor = null)
    {
        Interlocked.Exchange(ref _keenUntilTicks, (DateTime.UtcNow + (keenFor ?? TimeSpan.FromMinutes(1))).Ticks);
        Interlocked.Increment(ref _kicks);
    }

    // Set by each connection: whether it got as far as Identified.
    private volatile bool _identified;

    /// <summary>One connection, until OBS drops it (it throws) or the settings stop pointing at it (it returns).</summary>
    /// <remarks>
    /// WHY (15 Nov 2026, bug hunt 20): the settings were read only before
    /// connecting, so a corrected host or password, or video switched off,
    /// did nothing while connected - the link stayed on the first OBS all
    /// night, and its stream pieces were the ones races were lined up with.
    /// </remarks>
    private async Task OneConnectionAsync(Target saved, Target target, bool samePc, CancellationToken token)
    {
        _identified = false;
        using var changed = CancellationTokenSource.CreateLinkedTokenSource(token);
        var watch = WatchSettingsAsync(saved, changed);

        try
        {
            await ConnectedAsync(target, samePc, changed.Token);
        }
        catch (Exception) when (changed.IsCancellationRequested && !token.IsCancellationRequested)
        {
            _log?.Invoke("[video] The OBS settings changed - leaving that OBS.");
            State = "connecting";
        }
        finally
        {
            changed.Cancel();
            await watch;
            // Bug hunt 25 #42: streaming and recording are not known once the link is gone (ObsStatus.LinkGone).
            SetStatus(s => s.LinkGone());
        }
    }

    /// <summary>
    /// Cancels <paramref name="changed"/> once the settings no longer point at
    /// <paramref name="saved"/>. (A new password in OBS restarts OBS's
    /// server, which drops the link; the file is read again then.)
    /// </summary>
    private async Task WatchSettingsAsync(Target saved, CancellationTokenSource changed)
    {
        while (!changed.IsCancellationRequested)
        {
            await Delay(_options.SettingsCheck, changed.Token);

            if (!changed.IsCancellationRequested && TargetOf(_settings()) != saved)
            {
                changed.Cancel();
            }
        }
    }

    /// <summary>One live connection's sending queue and the requests waiting on OBS.</summary>
    private sealed class Live
    {
        public Live(bool samePc, System.Net.IPAddress? localAddress = null, System.Net.IPAddress? remoteAddress = null)
        {
            SamePc = samePc;
            LocalAddress = localAddress;
            RemoteAddress = remoteAddress;
        }

        public bool SamePc { get; }

        /// <summary>Not said to be connected until GetVersion has answered (bug hunt 32 C1).</summary>
        public bool HeldForVersion { get; init; }

        /// <summary>This laptop's address on the socket that reached OBS, or null when it couldn't be read.</summary>
        public System.Net.IPAddress? LocalAddress { get; }

        /// <summary>OBS's own address on that socket (its PC), or null when it couldn't be read.</summary>
        public System.Net.IPAddress? RemoteAddress { get; }

        /// <summary>Everything sent once the link is up goes through here: one sender, so sends never overlap.</summary>
        public Channel<byte[]> Outgoing { get; } = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });

        public ConcurrentDictionary<string, TaskCompletionSource<JsonElement?>> Pending { get; } = new();

        public void FailAll()
        {
            Outgoing.Writer.TryComplete();

            foreach (var id in Pending.Keys)
            {
                if (Pending.TryRemove(id, out var waiting))
                {
                    waiting.TrySetResult(null);
                }
            }
        }
    }

    private volatile Live? _live;
    private long _nextRequest;

    /// <inheritdoc />
    public bool ObsIsThisPc => _live?.SamePc ?? false;

    /// <summary>
    /// This laptop's own address on the connection that is talking to OBS
    /// now: the address OBS's PC can certainly reach the laptop at, because
    /// it is answering it there. Null while the link is down, or when the
    /// connection didn't say.
    /// WHY (30 Nov 2026, bug hunt 26 #23): an OBS on a second PC was given
    /// the laptop's best-guess address for the overlay, the card and the
    /// sound. With two networks up (venue Wi-Fi and a cable to the OBS PC)
    /// the guess prefers the one with a gateway, which is not always the one
    /// the OBS PC is on, so the graphics and the sound never arrived; with no
    /// router at all (a direct cable, 169.254.x.x) the guess was "localhost",
    /// which on the other PC means the other PC. ObsHost.HostForAnotherPc
    /// puts this first and the guess second.
    /// </summary>
    public System.Net.IPAddress? LocalAddress => _live?.LocalAddress;

    /// <summary>
    /// The OBS PC's own address on the connection talking to it now, or null
    /// while the link is down. WHY (1 Dec 2026, plans/stream-network-setup-plan.md
    /// L13): the address OBS was found at can be a name, and the laptop's
    /// server knows its callers only by address - this is how it tells the
    /// OBS PC's requests from a phone's.
    /// </summary>
    public System.Net.IPAddress? RemoteAddress => _live?.RemoteAddress;

    /// <summary>The local end of a connected socket as an address: IPv4 out of its IPv6 wrapping, and null for anything that isn't an address.</summary>
    internal static System.Net.IPAddress? LocalAddressOf(System.Net.EndPoint? local) =>
        local is System.Net.IPEndPoint { Address: var address }
            ? address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address
            : null;

    private async Task ConnectedAsync(Target target, bool samePc, CancellationToken token)
    {
        using var socket = new ClientWebSocket();
        socket.Options.AddSubProtocol("obswebsocket.json");

        // WHY (30 Nov 2026, bug hunt 26 #23): ClientWebSocket never says which
        // of the laptop's addresses its connection left from, and that is the
        // one address the OBS PC is known to reach (LocalAddress). So the
        // connection is opened here, the same way ClientWebSocket opens its
        // own (one TCP socket to the host, no delay, never pooled), only so
        // the socket's local end can be read once it is connected.
        System.Net.IPAddress? localAddress = null;
        System.Net.IPAddress? remoteAddress = null;
        using var opener = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.Zero,
            UseCookies = false,
            ConnectCallback = async (context, connectToken) =>
            {
                var tcp = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

                try
                {
                    await tcp.ConnectAsync(context.DnsEndPoint, connectToken).ConfigureAwait(false);
                    localAddress = LocalAddressOf(tcp.LocalEndPoint);
                    remoteAddress = LocalAddressOf(tcp.RemoteEndPoint);
                    return new NetworkStream(tcp, ownsSocket: true);
                }
                catch
                {
                    tcp.Dispose();
                    throw;
                }
            },
        };
        using var invoker = new HttpMessageInvoker(opener);

        using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            connectTimeout.CancelAfter(_options.ConnectTimeout);
            await socket.ConnectAsync(new Uri($"ws://{target.Host}:{target.Port}"), invoker, connectTimeout.Token);
        }

        using (var hello = await ReceiveAsync(socket, token))
        {
            var identify = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = 64 };

            if (hello.RootElement.GetProperty("d").TryGetProperty("authentication", out var auth))
            {
                identify["authentication"] = AuthAnswer(target.Password, auth.GetProperty("salt").GetString() ?? "", auth.GetProperty("challenge").GetString() ?? "");
            }

            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new { op = 1, d = identify }), WebSocketMessageType.Text, true, token);
        }

        using (var identified = await ReceiveAsync(socket, token))
        {
            if (identified.RootElement.GetProperty("op").GetInt32() != 2)
            {
                throw Closed((WebSocketCloseStatus)4009);
            }
        }

        // WHY (1 Dec 2026, bug hunt 32 C1): every connection that reached
        // Identified cleared the kept problem and logged "connected" at once.
        // An OBS older than 28 is identified, then refused after GetVersion,
        // so each round of tries logged "OBS link connected." and the
        // too-old sentence again (every 30 s all night, every second after
        // Start OBS), and the OBS light read connected for a moment. After a
        // too-old round, the link now waits for the version before it says so.
        var live = new Live(samePc, localAddress, remoteAddress) { HeldForVersion = HoldConnectedUntilVersion(Problem) };
        _identified = true;
        _lastStreaming = null;
        AnsweredOnPort = target.Port;
        // Bug hunt 26 #22: ObsStatus.Off has heard neither answer, so
        // StreamAndRecordKnown is false until both arrive on this connection.
        SetStatus(_ => ObsStatus.Off with { Connected = !live.HeldForVersion, HeardUtc = DateTime.UtcNow });

        if (!live.HeldForVersion)
        {
            SayConnected();
        }

        using var connection = CancellationTokenSource.CreateLinkedTokenSource(token);
        _live = live;

        // Only the send loop writes to the socket once the link is up; scene
        // switches (stream overlay plan 6.1), requests and the heartbeat all
        // queue for it, so a switch never waits on OBS saying something.
        var send = Task.Run(() => SendLoopAsync(socket, live, connection.Token), CancellationToken.None);
        // Bug hunt 24's open item, closed 30 Nov 2026: a scene missed while
        // the link was down is made up for now - see SwitchTo.
        // WHY (30 Nov 2026, bug hunt 27 M4): "missed" used to mean only
        // "asked for while the state said down". After a Wi-Fi drop the
        // state stays "connected" for up to a minute, so Staging, Racing,
        // Be right back or That's it for tonight went into the dead socket
        // and nothing made them up. Now any scene OBS hasn't said yes to is
        // made up, whichever way it was lost.
        while (_scenes.Reader.TryRead(out _))
        {
            // A leftover from the dead link: the make-up below replaces it.
        }

        long unconfirmedNumber;
        string unconfirmed;

        lock (_sceneGate)
        {
            unconfirmedNumber = _unconfirmedNumber;
            unconfirmed = _unconfirmedScene;
        }

        if (unconfirmed.Length > 0)
        {
            string? sceneNow = null;
            string? topTailNow = null;

            try
            {
                sceneNow = SceneOnReconnect?.Invoke();
                topTailNow = TopTailOnReconnect?.Invoke();
            }
            catch (Exception)
            {
                // The window is closing; OBS is left as it is.
            }

            if (SceneAfterReconnect(unconfirmed, sceneNow, topTailNow) is { Length: > 0 } scene)
            {
                Ask(scene);
            }
            else
            {
                // Nothing to send now (switching turned off, practice): the
                // old ask is let go, so it isn't asked about again next time.
                Confirm(unconfirmedNumber);
            }
        }

        var scenes = Task.Run(() => PumpScenesAsync(live, connection.Token), CancellationToken.None);
        var listen = Task.Run(() => ListenAsync(socket, live, connection.Token), CancellationToken.None);
        var mind = Task.Run(() => MindAsync(live, connection.Token), CancellationToken.None);
        var stats = Task.Run(() => StatsLoopAsync(live, connection.Token), CancellationToken.None);

        Task ended;

        try
        {
            ended = await Task.WhenAny(listen, send, mind);
        }
        finally
        {
            _live = null;
            connection.Cancel();
            live.FailAll();
            FailEventWaiters();
            socket.Abort();

            foreach (var task in new[] { send, scenes, listen, mind, stats })
            {
                try { await task; } catch (Exception) { /* the one that ended says why, below */ }
            }
        }

        token.ThrowIfCancellationRequested();
        await ended;

        // The listen loop ending without an error means the socket closed.
        throw new WebSocketException("OBS closed the link.");
    }

    /// <summary>
    /// Whether a connection that has just been identified waits for OBS's
    /// version before it counts as connected: only after a round that ended
    /// with OBS too old (bug hunt 32 C1). Pure.
    /// </summary>
    public static bool HoldConnectedUntilVersion(ObsProblem lastProblem) => lastProblem == ObsProblem.TooOld;

    private void SayConnected()
    {
        Problem = ObsProblem.None;
        _loggedProblem = null;
        State = "connected";
        SetStatus(s => s with { Connected = true });
        _log?.Invoke("[video] OBS link connected.");
    }

    private static async Task SendLoopAsync(ClientWebSocket socket, Live live, CancellationToken token)
    {
        await foreach (var bytes in live.Outgoing.Reader.ReadAllAsync(token))
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, token);
        }
    }

    /// <summary>
    /// The link's own questions, in turn: the version (S2.6), the stream on
    /// connecting, then a GetStreamStatus heartbeat every 15 s (S2.10).
    /// GetStats has its own loop (StatsLoopAsync), so a slow answer to it
    /// never holds the heartbeat up.
    /// </summary>
    private async Task MindAsync(Live live, CancellationToken token)
    {
        var shortWait = TimeSpan.FromSeconds(5);
        var version = await RequestOnAsync(live, "GetVersion", null, shortWait, token);

        if (ObsJson.Succeeded(version))
        {
            var obsVersion = ObsJson.Text(ObsJson.Data(version), "obsVersion");
            SetStatus(s => s with { ObsVersion = obsVersion, HeardUtc = DateTime.UtcNow });

            if (MajorVersion(obsVersion) is { } major && major < OldestObs)
            {
                var old = new InvalidOperationException($"OBS {obsVersion} is too old.");
                old.Data[ProblemKey] = ObsProblem.TooOld;
                throw old;
            }
        }

        if (live.HeldForVersion)
        {
            // Bug hunt 32 C1: OBS has been updated since the too-old round.
            SayConnected();
        }

        // A stream already live when HeatCaller started counts from when OBS went live.
        var firstAsked = StreamEventsSoFar;

        if (await RequestOnAsync(live, "GetStreamStatus", null, shortWait, token) is { } first)
        {
            Heard(first, always: true, firstAsked);
        }

        var misses = 0;

        while (!token.IsCancellationRequested)
        {
            await Task.Delay(_options.HeartbeatEvery, token);

            // WHY (28 Nov 2026, stream setup plan S2.10 / N14): after a Wi-Fi
            // drop a WebSocket can look open long after it's dead, until
            // something is sent on it. Two heartbeats with no answer is gone.
            var asked = StreamEventsSoFar;
            var beat = await RequestOnAsync(live, "GetStreamStatus", null, _options.HeartbeatEvery, token);

            if (beat is null)
            {
                if (++misses >= 2)
                {
                    var dead = new TimeoutException("OBS stopped answering.");
                    dead.Data[ProblemKey] = ObsProblem.StoppedAnswering;
                    throw dead;
                }

                continue;
            }

            misses = 0;
            Heard(beat.Value, always: false, asked);
        }
    }

    /// <summary>GetStats and GetRecordStatus every 30 s (S3.6, S11.2), from connecting.</summary>
    private async Task StatsLoopAsync(Live live, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await AskStatsAsync(live, token);
            await Task.Delay(_options.StatsEvery, token);
        }
    }

    private async Task AskStatsAsync(Live live, CancellationToken token)
    {
        var wait = TimeSpan.FromSeconds(5);

        if (await RequestOnAsync(live, "GetStats", null, wait, token) is { } stats
            && ObsStats.From(ObsJson.Data(stats), DateTime.UtcNow) is { } read)
        {
            SetStatus(s => s with { Stats = read, HeardUtc = read.AtUtc });
        }

        if (await RequestOnAsync(live, "GetRecordStatus", null, wait, token) is { } record
            && ObsJson.Data(record) is { ValueKind: JsonValueKind.Object } data)
        {
            // Bug hunt 29 lookback: since when, too (ObsStatus.RecordingSinceUtc).
            var heard = DateTime.UtcNow;
            SetStatus(s => s.WithRecordStatus(data, heard) ?? s);
        }
    }

    private bool? _lastStreaming;

    /// <summary>
    /// A GetStreamStatus answer. On connecting it settles the open piece
    /// (bug hunt 19, #6: a stop or restart while the link was down sent no
    /// event). After that only a change is handed on, so the heartbeat never
    /// nudges a piece every 15 s - it catches an event OBS didn't send.
    /// </summary>
    /// <param name="askedAt">StreamEventsSoFar when the request was sent.</param>
    private void Heard(JsonElement answer, bool always, long askedAt)
    {
        var now = DateTime.UtcNow;
        var data = ObsJson.Data(answer);

        if (StreamStatusOf(data, now) is not { } status)
        {
            return;
        }

        // WHY (1 Dec 2026, bug hunt 29 #C4): this answer is finished off the
        // link's own thread, so it could be applied after a newer
        // StreamStateChanged the listen thread had already taken. An answer
        // from before the stream stopped then said "streaming" again: the
        // page read live for up to 15 s, and the night got a phantom piece of
        // stream with no YouTube link (and "Paste the link" for it). An
        // answer asked for before the latest stream event is dropped now -
        // the event is newer - and both are applied under one lock, so the
        // check and the writes can't be split. The next heartbeat still
        // catches an event OBS didn't send.
        lock (_streamOrder)
        {
            if (!StreamAnswerStillCurrent(askedAt, _streamEvents))
            {
                return;
            }

            SetStatus(s => s.WithStreamStatus(data, now));

            if (always || _lastStreaming != status.Streaming)
            {
                _stream.ObsSays(status.Streaming, status.LiveSinceUtc, now);
            }

            _lastStreaming = status.Streaming;
            State = status.Streaming ? "streaming" : "connected";
        }
    }

    // Bug hunt 29 #C4: stream events taken so far, and the lock that puts them and GetStreamStatus answers in order.
    private readonly object _streamOrder = new();
    private long _streamEvents;

    private long StreamEventsSoFar => Interlocked.Read(ref _streamEvents);

    /// <summary>Whether a GetStreamStatus answer asked for at <paramref name="askedAt"/> stream events may still be applied: none came since (bug hunt 29 #C4). Pure.</summary>
    internal static bool StreamAnswerStillCurrent(long askedAt, long eventsNow) => askedAt == eventsNow;

    /// <summary>
    /// The scenes asked for, the newest kept when several queue up while OBS
    /// is away - only the last one matters by the time it is back. Each
    /// carries its own number, which becomes its request id (hc-scene-N), so
    /// OBS's answer can be matched to the ask it is for.
    /// </summary>
    private readonly Channel<(long Number, string Scene)> _scenes =
        Channel.CreateBounded<(long Number, string Scene)>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
        });

    /// <summary>
    /// Asks OBS to show this scene. Never waits and never throws: only while
    /// the link is up; a scene OBS doesn't have comes back in OBS's own
    /// answer and is logged once (see ListenAsync).
    /// </summary>
    public void SwitchTo(string scene)
    {
        if (string.IsNullOrWhiteSpace(scene))
        {
            return;
        }

        if (State is "connected" or "streaming")
        {
            Ask(scene.Trim());
        }
        else
        {
            // WHY (30 Nov 2026, asked by Asher after bug hunt 26; bug hunt 24
            // left it open): a scene asked for while the link was down was
            // thrown away and nothing set the scene when the link came back.
            // With OBS on a second PC and the Wi-Fi dropping across the
            // start, viewers sat on Starting soon's card through the racing
            // until the next change of race state. It is noted here, and the
            // scene for the race as it then stands is asked for once the
            // link is back (SceneAfterReconnect).
            NoteAsked(scene.Trim());
        }
    }

    private readonly object _sceneGate = new();
    private long _sceneCount;
    private long _unconfirmedNumber;
    private string _unconfirmedScene = string.Empty;

    /// <summary>
    /// The last scene asked for, until OBS answers that very ask with
    /// success; blank once it has. A link that comes back while this holds a
    /// scene makes it up (SceneAfterReconnect).
    /// WHY (30 Nov 2026, bug hunt 27 M4): this replaces a flag set only while
    /// the link's state said down, which missed the minute after a Wi-Fi
    /// drop when the state still says "connected".
    /// </summary>
    internal string UnconfirmedScene
    {
        get { lock (_sceneGate) { return _unconfirmedScene; } }
    }

    /// <summary>Notes the scene as the newest ask, not yet confirmed, and gives it its number.</summary>
    private long NoteAsked(string scene)
    {
        lock (_sceneGate)
        {
            _unconfirmedNumber = ++_sceneCount;
            _unconfirmedScene = scene;
            return _unconfirmedNumber;
        }
    }

    /// <summary>Queues the scene for the link and keeps it unconfirmed until OBS says yes.</summary>
    private void Ask(string scene)
    {
        var number = NoteAsked(scene);
        _scenes.Writer.TryWrite((number, scene));
    }

    /// <summary>
    /// OBS said yes to ask <paramref name="number"/>. Only that ask is
    /// cleared: a late yes to an older scene never clears a newer one still
    /// waiting.
    /// </summary>
    internal void Confirm(long number)
    {
        lock (_sceneGate)
        {
            if (number == _unconfirmedNumber)
            {
                _unconfirmedScene = string.Empty;
            }
        }
    }

    /// <summary>
    /// Asked once the link is back after a scene went unconfirmed: the scene
    /// for the race as it stands NOW (not the one that was missed), or blank
    /// to leave OBS alone. Set by the main window; called on the link's thread.
    /// </summary>
    public Func<string?>? SceneOnReconnect { get; set; }

    /// <summary>The opening or closing scene the night wants now, empty for none, null when not known (bug hunt 27 lookback). Called on the link's thread.</summary>
    public Func<string?>? TopTailOnReconnect { get; set; }

    /// <summary>
    /// The scene to ask for as the link comes back: only when the last one
    /// asked for was never confirmed by OBS, and then the one for the race as
    /// it stands now. A link that comes back with nothing unconfirmed leaves
    /// OBS on whatever it is showing - Starting soon, or a scene the director
    /// picked.
    /// WHY (30 Nov 2026, bug hunt 27 M4): Starting soon, Be right back and
    /// That's it for tonight are asked for again as they were. The race's
    /// scene now is blank while Be right back is held and is the
    /// between-races scene after Stop, so making those up with the race's
    /// scene would leave OBS on the race while HeatCaller shows Be right
    /// back on, or on the race scenes after the night is over. The race
    /// moving on replaces them only by asking for a new scene, which then
    /// becomes the unconfirmed one.
    /// </summary>
    /// <param name="topTailNow">
    /// The opening or closing scene the night wants now (StreamNightFlow.TopTailWanted):
    /// empty for the race's own scenes, null when not known (no night yet),
    /// which keeps the rule above.
    /// WHY (30 Nov 2026, bug hunt 27 lookback): an unconfirmed Be right back
    /// or That's it for tonight was asked for again after Stop or Go live had
    /// moved the night on while the link was known to be down. What the night
    /// wants now wins.
    /// </param>
    internal static string SceneAfterReconnect(string? unconfirmed, string? sceneNow, string? topTailNow = null)
    {
        var missed = (unconfirmed ?? string.Empty).Trim();

        if (missed.Length == 0)
        {
            return string.Empty;
        }

        if (topTailNow is not null)
        {
            if (topTailNow.Trim().Length > 0)
            {
                return topTailNow.Trim();
            }

            // The night is on the race's scenes: an opening or closing scene
            // missed since has been let go (Back to the race, the first heat).
            if (!string.IsNullOrWhiteSpace(sceneNow))
            {
                return sceneNow.Trim();
            }

            // WHY (30 Nov 2026, bug hunt 28 flow-2): with no race scene to
            // send (automatic switching off), a race scene the director
            // picked with the scene buttons and lost in the drop was let go
            // too, so OBS stayed on the card it was leaving. It is the
            // director's own pick: it is asked for again.
            return ObsSetupPlan.TopTailScenes.Contains(missed, StringComparer.Ordinal) ? string.Empty : missed;
        }

        if (ObsSetupPlan.TopTailScenes.Contains(missed, StringComparer.Ordinal))
        {
            return missed;
        }

        return string.IsNullOrWhiteSpace(sceneNow) ? string.Empty : sceneNow.Trim();
    }

    /// <summary>The number of our scene ask that OBS answered with success, or null when the message is something else or the ask failed.</summary>
    internal static long? SceneConfirmed(JsonElement message)
    {
        if (!message.TryGetProperty("op", out var op) || op.ValueKind != JsonValueKind.Number || op.GetInt32() != 7
            || !message.TryGetProperty("d", out var d)
            || !d.TryGetProperty("requestId", out var id) || id.ValueKind != JsonValueKind.String
            || !d.TryGetProperty("requestStatus", out var status)
            || !status.TryGetProperty("result", out var ok) || ok.ValueKind != JsonValueKind.True)
        {
            return null;
        }

        const string prefix = "hc-scene-";
        var text = id.GetString() ?? string.Empty;

        return text.StartsWith(prefix, StringComparison.Ordinal) && long.TryParse(text.AsSpan(prefix.Length), out var number)
            ? number
            : null;
    }

    private async Task PumpScenesAsync(Live live, CancellationToken token)
    {
        await foreach (var (number, scene) in _scenes.Reader.ReadAllAsync(token))
        {
            live.Outgoing.Writer.TryWrite(Message("hc-scene-" + number, "SetCurrentProgramScene", new { sceneName = scene }));
        }
    }

    private static byte[] Message(string id, string type, object? data)
    {
        var d = new Dictionary<string, object?> { ["requestType"] = type, ["requestId"] = id };

        if (data is not null)
        {
            d["requestData"] = data;
        }

        return JsonSerializer.SerializeToUtf8Bytes(new { op = 6, d });
    }

    /// <summary>The requests that carry the stream key in clear (N4).</summary>
    private static bool CarriesKey(string type) => type is "GetStreamServiceSettings" or "SetStreamServiceSettings";

    /// <inheritdoc />
    /// <remarks>
    /// WHY (28 Nov 2026, stream setup plan S4.1, S5.2 / network review N4):
    /// obs-websocket isn't encrypted, so the stream key crosses the venue
    /// Wi-Fi readable to a second PC. Asking for it or sending it is refused
    /// unless OBS is on this laptop, and GetStreamServiceSettings' answer is
    /// cut down to the service, the server, whether there's a key, and its
    /// last four characters before anyone sees it. Nothing here logs what a
    /// request carried.
    /// </remarks>
    public Task<JsonElement?> RequestAsync(string type, object? data, TimeSpan timeout, CancellationToken token)
    {
        if (_live is not { } live)
        {
            return Task.FromResult<JsonElement?>(null);
        }

        if (CarriesKey(type) && !live.SamePc)
        {
            return Task.FromResult<JsonElement?>(Refusal(type,
                "HeatCaller only sends or reads a stream key when OBS is on this laptop. OBS's link isn't encrypted, so the key would cross the network readable."));
        }

        // Bug hunt 30 C2: HeatCaller stopping the stream (Stop, a test's end) is never OBS giving up.
        if (type == "StopStream")
        {
            StopIsWanted();
        }

        return RequestOnAsync(live, type, data, timeout, token);
    }

    /// <summary>
    /// The director asked for the stream to stop: any "OBS gave up" goes, and
    /// the stop that follows - sent by HeatCaller or pressed in OBS - isn't
    /// taken for one (bug hunt 30 C2, ObsStatus.WithStopWanted).
    /// </summary>
    public void StopIsWanted()
    {
        lock (_streamOrder)
        {
            SetStatus(s => s.WithStopWanted());
        }
    }

    private async Task<JsonElement?> RequestOnAsync(Live live, string type, object? data, TimeSpan timeout, CancellationToken token)
    {
        var id = "hc-req-" + Interlocked.Increment(ref _nextRequest);
        var answer = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        live.Pending[id] = answer;

        try
        {
            if (!live.Outgoing.Writer.TryWrite(Message(id, type, data)))
            {
                return null;
            }

            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(timeout);
            using (wait.Token.Register(() => answer.TrySetResult(null)))
            {
                var got = await answer.Task.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();

                return got is { } d && type == "GetStreamServiceSettings" ? WithoutKey(d) : got;
            }
        }
        finally
        {
            live.Pending.TryRemove(id, out _);
        }
    }

    /// <summary>GetStreamServiceSettings' answer with the settings replaced by ObsServiceSummary's fields.</summary>
    public static JsonElement WithoutKey(JsonElement answer)
    {
        var summary = ObsServiceSummary.From(ObsJson.Data(answer));
        var reduced = new Dictionary<string, object?>
        {
            ["requestType"] = ObsJson.Text(answer, "requestType"),
            ["requestId"] = ObsJson.Text(answer, "requestId"),
            ["requestStatus"] = answer.TryGetProperty("requestStatus", out var status) ? status : null,
            ["responseData"] = new
            {
                streamServiceType = summary.ServiceType,
                service = summary.ServiceName,
                server = summary.Server,
                hasKey = summary.HasKey,
                keyLast4 = summary.KeyLast4,
            },
        };

        return JsonSerializer.SerializeToElement(reduced);
    }

    /// <summary>An answer that says HeatCaller didn't send the request, in OBS's own shape.</summary>
    public static JsonElement Refusal(string type, string words) =>
        JsonSerializer.SerializeToElement(new
        {
            requestType = type,
            requestStatus = new { result = false, code = -1, comment = words },
        });

    private readonly object _eventGate = new();
    private readonly List<(string Type, Func<JsonElement, bool>? Match, TaskCompletionSource<JsonElement?> Got)> _eventWaiters = [];

    /// <inheritdoc />
    public async Task<JsonElement?> WaitForEventAsync(string eventType, Func<JsonElement, bool>? match, TimeSpan timeout, CancellationToken token)
    {
        var got = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiter = (eventType, match, got);

        lock (_eventGate)
        {
            _eventWaiters.Add(waiter);
        }

        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(timeout);
            using (wait.Token.Register(() => got.TrySetResult(null)))
            {
                var answer = await got.Task.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return answer;
            }
        }
        finally
        {
            lock (_eventGate)
            {
                _eventWaiters.Remove(waiter);
            }
        }
    }

    private void FailEventWaiters()
    {
        lock (_eventGate)
        {
            foreach (var waiter in _eventWaiters)
            {
                waiter.Got.TrySetResult(null);
            }
        }
    }

    private string _sceneProblem = string.Empty;

    private async Task ListenAsync(ClientWebSocket socket, Live live, CancellationToken token)
    {
        while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            using var message = await ReceiveAsync(socket, token);
            var root = message.RootElement;

            if (!root.TryGetProperty("op", out var opElement) || !root.TryGetProperty("d", out var d))
            {
                continue;
            }

            var op = opElement.GetInt32();
            SetStatus(s => s with { HeardUtc = DateTime.UtcNow });

            if (op == 7)
            {
                // WHY (30 Nov 2026, bug hunt 27 M4): OBS's yes to a scene
                // switch used to be dropped unread, so nothing could tell a
                // scene OBS took from one sent into a dead link. The yes now
                // clears that ask; one never answered is made up on reconnect.
                if (SceneConfirmed(root) is { } confirmed)
                {
                    Confirm(confirmed);
                    continue;
                }

                // OBS's answer to a scene switch that failed - a scene name it
                // doesn't have, most often. Said once until it changes.
                if (SceneProblem(root) is { } problem)
                {
                    if (problem != _sceneProblem)
                    {
                        _sceneProblem = problem;
                        _log?.Invoke("[video] OBS didn't switch scene: " + problem);
                    }

                    continue;
                }

                // Each answer goes only to the request that asked: a
                // GetRecordStatus answer is never taken for the stream's.
                if (ObsJson.Text(d, "requestId") is { Length: > 0 } id && live.Pending.TryRemove(id, out var waiting))
                {
                    waiting.TrySetResult(d.Clone());
                }

                continue;
            }

            if (op != 5)
            {
                continue;
            }

            if (StreamEvent(root) is { } started)
            {
                bool gaveUp;

                // Bug hunt 29 #C4: in order with the heartbeat's answers, and any answer asked for before this is dropped.
                lock (_streamOrder)
                {
                    Interlocked.Increment(ref _streamEvents);
                    if (started) { _stream.Started(DateTime.UtcNow); State = "streaming"; }
                    else { _stream.Stopped(DateTime.UtcNow); State = "connected"; }
                    _lastStreaming = started;
                    // WHY (1 Dec 2026, bug hunt 30 lookback CL2): the log still
                    // said "OBS ... gave up" for a Stop pressed mid-reconnect,
                    // though the light knew it was meant (StopWanted).
                    gaveUp = !started && Status.Reconnecting && !Status.StopWanted;
                    SetStatus(s => s.WithStreamEvent(started, DateTime.UtcNow) with { StreamKnown = true });
                }

                _log?.Invoke(started ? "[video] The stream went live." : gaveUp ? "[video] OBS lost YouTube, tried again and gave up: the stream stopped." : "[video] The stream stopped.");
            }

            var eventType = ObsJson.Text(d, "eventType");
            var eventData = d.TryGetProperty("eventData", out var ed) ? ed : default;

            if (eventType == "StreamStateChanged")
            {
                var state = ObsJson.Text(eventData, "outputState");
                if (state is "OBS_WEBSOCKET_OUTPUT_RECONNECTING" or "OBS_WEBSOCKET_OUTPUT_RECONNECTED")
                {
                    // WHY (1 Dec 2026, bug hunt 30 C2): this was applied outside
                    // the bug hunt 29 #C4 order and didn't count as a stream
                    // event, so a heartbeat answer asked before "reconnected"
                    // could land after it and say "reconnecting" again for up
                    // to 15 s - and a stop then read as OBS giving up. It is in
                    // order now, and an answer asked before it is dropped.
                    lock (_streamOrder)
                    {
                        Interlocked.Increment(ref _streamEvents);
                        SetStatus(s => s with { Reconnecting = state == "OBS_WEBSOCKET_OUTPUT_RECONNECTING" });
                    }
                }
            }
            else if (eventType == "RecordStateChanged")
            {
                var state = ObsJson.Text(eventData, "outputState");
                var path = ObsJson.Text(eventData, "outputPath");

                if (state is "OBS_WEBSOCKET_OUTPUT_STARTED" or "OBS_WEBSOCKET_OUTPUT_STOPPED")
                {
                    SetStatus(s => s with
                    {
                        Recording = state == "OBS_WEBSOCKET_OUTPUT_STARTED",
                        // Bug hunt 29 lookback: a recording starting now started now; a stopped one has no start.
                        RecordingSinceUtc = state == "OBS_WEBSOCKET_OUTPUT_STARTED" ? DateTime.UtcNow : null,
                        RecordKnown = true,
                        LastRecordPath = path.Length > 0 ? path : s.LastRecordPath,
                    });
                }
            }

            if (eventType.Length > 0)
            {
                HandEvent(eventType, eventData);
            }
        }
    }

    private void HandEvent(string eventType, JsonElement eventData)
    {
        lock (_eventGate)
        {
            foreach (var waiter in _eventWaiters)
            {
                if (waiter.Type == eventType && !waiter.Got.Task.IsCompleted)
                {
                    var copy = eventData.ValueKind == JsonValueKind.Undefined ? default : eventData.Clone();

                    if (waiter.Match is null || waiter.Match(copy))
                    {
                        waiter.Got.TrySetResult(copy);
                    }
                }
            }
        }
    }

    /// <summary>Records the path StopRecord answered with (S11.2), for the status snapshot.</summary>
    internal void NoteRecordPath(string path)
    {
        if (path.Length > 0)
        {
            SetStatus(s => s with { LastRecordPath = path, Recording = false, RecordingSinceUtc = null });
        }
    }

    /// <summary>What OBS said was wrong with one of our scene switches, or null when the message is something else or the switch worked.</summary>
    public static string? SceneProblem(JsonElement message)
    {
        if (!message.TryGetProperty("op", out var op) || op.GetInt32() != 7
            || !message.TryGetProperty("d", out var d)
            || !d.TryGetProperty("requestId", out var id) || !(id.GetString() ?? string.Empty).StartsWith("hc-scene-", StringComparison.Ordinal)
            || !d.TryGetProperty("requestStatus", out var status)
            || !status.TryGetProperty("result", out var ok) || ok.ValueKind != JsonValueKind.False)
        {
            return null;
        }

        return status.TryGetProperty("comment", out var comment) && comment.GetString() is { Length: > 0 } words
            ? words
            : "OBS refused the scene.";
    }

    private static async Task<JsonDocument> ReceiveAsync(ClientWebSocket socket, CancellationToken token)
    {
        var buffer = new byte[64 * 1024];
        using var stream = new MemoryStream();

        while (true)
        {
            var got = await socket.ReceiveAsync(buffer, token);

            if (got.MessageType == WebSocketMessageType.Close)
            {
                throw Closed(got.CloseStatus);
            }

            stream.Write(buffer, 0, got.Count);

            if (got.EndOfMessage)
            {
                break;
            }

            // A 320-pixel screenshot (S11.1) is about 170 KB as base64 PNG.
            if (stream.Length > 8_000_000)
            {
                throw new InvalidOperationException("OBS sent more than expected.");
            }
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static async Task Delay(TimeSpan wait, CancellationToken token)
    {
        if (wait <= TimeSpan.Zero)
        {
            return;
        }

        try { await Task.Delay(wait, token); } catch (OperationCanceledException) { /* closing */ }
    }
}
