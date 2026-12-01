using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// A stand-in obs-websocket 5 server for the stream setup plan's OBS layer
/// tests (28 Nov 2026). The real OBS on Asher's laptop is his live setup, so
/// nothing but these fakes ever gets a Set, Create, Start, Stop or Remove.
///
/// It speaks Hello (with a challenge when it has a password), checks the
/// Identify answer (closing with 4009 when it's wrong, as OBS does), answers
/// requests (op 6 to op 7) from a table the test fills in, and can send
/// events, stop answering (a dead Wi-Fi link), or answer one request type
/// late so answers arrive out of order.
/// </summary>
internal sealed class FakeObs : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private WebSocket? _socket;

    /// <param name="port">A port to open on (an OBS started after the link was already knocking, Start OBS 29 Nov 2026); a free one when not given.</param>
    public FakeObs(string? password = null, int? port = null)
    {
        Password = password;
        Port = port ?? FreePort();
        _listener.Prefixes.Add($"http://localhost:{Port}/");
        _listener.Start();
        _ = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }

    /// <summary>OBS's WebSocket password, or null for none. Can be changed mid-test (OBS's 3:33 PM change).</summary>
    public string? Password { get; set; }

    public string ObsVersion { get; set; } = "33.0.3";
    public bool Streaming { get; set; }
    public bool Recording { get; set; }

    /// <summary>False: requests are taken in but never answered (a dead link that looks open).</summary>
    public bool Answering { get; set; } = true;

    /// <summary>
    /// True: StartStream and StopStream start and stop the stream, and the
    /// StreamStateChanged event follows the answer, as OBS does (the Stream
    /// page's flow tests). False: they're only answered.
    /// </summary>
    public bool FollowsStartStop { get; set; }

    /// <summary>How much outputBytes grows with each GetStreamStatus answer while streaming (0: it stays put).</summary>
    public long BytesPerAnswer { get; set; }

    private long _bytes = 1234567;

    /// <summary>Tells the link the stream started or stopped, as OBS's own Start Streaming button does.</summary>
    public Task StreamStateAsync(bool started)
    {
        Streaming = started;
        return SendEventAsync("StreamStateChanged", new
        {
            outputActive = started,
            outputState = started ? "OBS_WEBSOCKET_OUTPUT_STARTED" : "OBS_WEBSOCKET_OUTPUT_STOPPED",
        });
    }

    /// <summary>Request types answered this late.</summary>
    public ConcurrentDictionary<string, TimeSpan> Delays { get; } = new();

    /// <summary>Canned answers by request type: ok, code, comment, responseData.</summary>
    public ConcurrentDictionary<string, (bool Ok, int Code, string Comment, object? Data)> Answers { get; } = new();

    /// <summary>Every request taken in, in order: type and requestData as JSON ("" for none).</summary>
    public ConcurrentQueue<(string Type, string Data)> Requests { get; } = new();

    /// <summary>An answer chosen from the request's data (one input's settings, not another's); null falls through to Answers.</summary>
    public Func<string, string, (bool Ok, int Code, string Comment, object? Data)?>? AnswerFor { get; set; }

    /// <summary>
    /// Called with each request's type and data as it's taken in, before it
    /// is answered: a stand-in that keeps state (StatefulObs) changes its
    /// table here, so the next request is answered from the new state.
    /// </summary>
    public Action<string, string>? Taken { get; set; }

    public int Connections;
    public int Identified;
    public int PasswordRefusals;

    public IEnumerable<string> RequestTypes => Requests.Select(r => r.Type);

    public static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    /// <summary>Sends an event to the connected link.</summary>
    public Task SendEventAsync(string eventType, object eventData) =>
        SendAsync(new { op = 5, d = new { eventType, eventIntent = 64, eventData } });

    /// <summary>Drops the current connection without a word.</summary>
    public void Drop() => _socket?.Abort();

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;

            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception)
            {
                return;
            }

            if (!context.Request.IsWebSocketRequest)
            {
                context.Response.StatusCode = 400;
                context.Response.Close();
                continue;
            }

            _ = Task.Run(() => SessionAsync(context));
        }
    }

    private async Task SessionAsync(HttpListenerContext context)
    {
        WebSocket socket;

        try
        {
            socket = (await context.AcceptWebSocketAsync("obswebsocket.json")).WebSocket;
        }
        catch (Exception)
        {
            return;
        }

        Interlocked.Increment(ref Connections);
        _socket = socket;

        try
        {
            var salt = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            var challenge = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            var password = Password;

            object hello = password is null
                ? new { op = 0, d = new { obsWebSocketVersion = "5.7.6", rpcVersion = 1 } }
                : new { op = 0, d = new { obsWebSocketVersion = "5.7.6", rpcVersion = 1, authentication = new { challenge, salt } } };
            await SendAsync(hello);

            using (var identify = await ReceiveAsync(socket))
            {
                if (identify is null)
                {
                    return;
                }

                if (password is not null)
                {
                    var given = identify.RootElement.GetProperty("d").TryGetProperty("authentication", out var a) ? a.GetString() : null;

                    if (given != ObsLink.AuthAnswer(password, salt, challenge))
                    {
                        Interlocked.Increment(ref PasswordRefusals);
                        await socket.CloseAsync((WebSocketCloseStatus)4009, "Authentication failed.", CancellationToken.None);
                        return;
                    }
                }
            }

            await SendAsync(new { op = 2, d = new { negotiatedRpcVersion = 1 } });
            Interlocked.Increment(ref Identified);

            while (socket.State == WebSocketState.Open && !_stop.IsCancellationRequested)
            {
                using var message = await ReceiveAsync(socket);

                if (message is null)
                {
                    return;
                }

                var d = message.RootElement.GetProperty("d");
                var type = d.GetProperty("requestType").GetString() ?? string.Empty;
                var id = d.GetProperty("requestId").GetString() ?? string.Empty;
                var data = d.TryGetProperty("requestData", out var rd) ? rd.GetRawText() : string.Empty;
                Requests.Enqueue((type, data));
                Taken?.Invoke(type, data);

                if (!Answering)
                {
                    continue;
                }

                var answer = AnswerFor?.Invoke(type, data) is { } picked
                    ? Reply(type, id, picked.Ok, picked.Code, picked.Comment, picked.Data)
                    : Answer(type, id);

                if (Delays.TryGetValue(type, out var late))
                {
                    _ = Task.Run(async () => { await Task.Delay(late); await SendAsync(answer); });
                }
                else
                {
                    await SendAsync(answer);
                }

                if (FollowsStartStop && type is "StartStream" or "StopStream" && !Answers.ContainsKey(type))
                {
                    await StreamStateAsync(type == "StartStream");
                }
            }
        }
        catch (Exception)
        {
            // The link went; the next one starts its own session.
        }
    }

    private object Answer(string type, string id)
    {
        if (Answers.TryGetValue(type, out var canned))
        {
            return Reply(type, id, canned.Ok, canned.Code, canned.Comment, canned.Data);
        }

        object? data = type switch
        {
            "GetVersion" => new { obsVersion = ObsVersion, obsWebSocketVersion = "5.7.6", rpcVersion = 1 },
            "GetStreamStatus" => new
            {
                outputActive = Streaming,
                outputReconnecting = false,
                outputTimecode = "00:01:00.000",
                outputDuration = Streaming ? 60_000 : 0,
                outputCongestion = 0.25,
                outputBytes = Streaming ? Interlocked.Add(ref _bytes, BytesPerAnswer) : Interlocked.Read(ref _bytes),
                outputSkippedFrames = 3,
                outputTotalFrames = 3600,
            },
            "GetRecordStatus" => new { outputActive = Recording, outputPaused = false, outputTimecode = "00:00:00.000", outputDuration = 0, outputBytes = 0 },
            "GetStats" => new
            {
                activeFps = 60.0,
                availableDiskSpace = 390305.09375,
                averageFrameRenderTime = 1.02,
                cpuUsage = 12.5,
                memoryUsage = 278.5,
                outputSkippedFrames = 20,
                outputTotalFrames = 1000,
                renderSkippedFrames = 5,
                renderTotalFrames = 1000,
            },
            _ => null,
        };

        return Reply(type, id, true, 100, string.Empty, data);
    }

    private static object Reply(string type, string id, bool ok, int code, string comment, object? data) =>
        data is null
            ? new { op = 7, d = new { requestType = type, requestId = id, requestStatus = new { result = ok, code, comment } } }
            : new { op = 7, d = new { requestType = type, requestId = id, requestStatus = new { result = ok, code, comment }, responseData = data } };

    private async Task SendAsync(object message)
    {
        if (_socket is not { State: WebSocketState.Open } socket)
        {
            return;
        }

        await _sendGate.WaitAsync();

        try
        {
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        catch (Exception)
        {
            // Closed under us.
        }
        finally
        {
            _sendGate.Release();
        }
    }

    private static async Task<JsonDocument?> ReceiveAsync(WebSocket socket)
    {
        var buffer = new byte[64 * 1024];
        using var stream = new MemoryStream();

        while (true)
        {
            var got = await socket.ReceiveAsync(buffer, CancellationToken.None);

            if (got.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            stream.Write(buffer, 0, got.Count);

            if (got.EndOfMessage)
            {
                return JsonDocument.Parse(stream.ToArray());
            }
        }
    }

    public bool Disposed => _stop.IsCancellationRequested;

    public void Dispose()
    {
        _stop.Cancel();
        _socket?.Abort();

        try { _listener.Stop(); } catch (ObjectDisposedException) { }

        _listener.Close();
    }
}

/// <summary>Builds OBS links for tests that can never reach the real OBS on this laptop.</summary>
internal static class TestLinks
{
    /// <summary>
    /// A link with fast clocks and no real files: OBS's settings file is
    /// <paramref name="readConfig"/> (none by default), no 4455 fallback (the
    /// real OBS listens there), and same-PC as <paramref name="samePc"/> says.
    /// </summary>
    public static ObsLink Make(AppSettings settings, StreamTonight? stream = null, Func<ObsWebSocketConfig?>? readConfig = null, bool samePc = true, List<string>? log = null, int? usualPort = null) =>
        new(() => settings, stream ?? new StreamTonight(), line => { if (log is not null) { lock (log) { log.Add(line); } } }, new ObsLinkOptions
        {
            ReadConfig = readConfig ?? (() => null),
            IsThisPc = _ => samePc,
            HeartbeatEvery = TimeSpan.FromMilliseconds(250),
            StatsEvery = TimeSpan.FromMilliseconds(300),
            ConnectTimeout = TimeSpan.FromSeconds(2),
            SettingsCheck = TimeSpan.FromMilliseconds(100),
            RetryWait = _ => TimeSpan.FromMilliseconds(200),
            UsualPort = usualPort,
        });

    public static AppSettings Settings(int port, string password = "") =>
        new() { VideoEnabled = true, VideoObsHost = "localhost", VideoObsPort = port, VideoObsPassword = password, VideoObsAutoConnect = true };

    public static async Task<bool> Within(TimeSpan wait, Func<bool> condition)
    {
        var until = DateTime.UtcNow + wait;

        while (DateTime.UtcNow < until)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(25);
        }

        return condition();
    }
}

public class StreamSetupObsFakeObsTests
{
    [Fact]
    public async Task The_fake_obs_refuses_a_wrong_password_with_4009_as_obs_does()
    {
        using var obs = new FakeObs(password: "right");
        var settings = TestLinks.Settings(obs.Port, "wrong");
        using var link = TestLinks.Make(settings);
        link.Start();

        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => link.Problem == ObsProblem.PasswordRefused), link.State);
        Assert.Equal(0, obs.Identified);
    }
}
