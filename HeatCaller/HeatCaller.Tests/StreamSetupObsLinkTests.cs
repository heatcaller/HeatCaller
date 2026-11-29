using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan S2 (28 Nov 2026): the OBS link connects without typing
/// on the same PC, stops knocking after a refused password, says which kind
/// of failure it is with the address, backs off, notices a dead link, and
/// carries requests for setting OBS up without ever handing out the key.
/// </summary>
public class StreamSetupObsLinkTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    // --- Words and rules -----------------------------------------------------

    [Fact]
    public void Each_kind_of_failure_names_the_address_and_the_usual_port()
    {
        var timeout = ObsLink.ProblemWords(ObsProblem.NothingAnswering, "192.168.1.142", 4450, samePc: false, null);
        Assert.StartsWith("Nothing is answering at 192.168.1.142:4450.", timeout);
        Assert.Contains("OBS normally uses 4455.", timeout);

        Assert.DoesNotContain("normally uses", ObsLink.ProblemWords(ObsProblem.NothingAnswering, "192.168.1.142", 4455, false, null));

        var refused = ObsLink.ProblemWords(ObsProblem.ConnectionRefused, "192.168.1.142", 4455, false, null);
        Assert.Contains("The PC at 192.168.1.142 is there", refused);
        Assert.Contains("Tools → WebSocket Server Settings → tick Enable WebSocket server", refused);

        Assert.Contains("can't reach studio-pc:4455", ObsLink.ProblemWords(ObsProblem.NoRoute, "studio-pc", 4455, false, null));
        Assert.Contains("OBS at localhost:4455 refused the password", ObsLink.ProblemWords(ObsProblem.PasswordRefused, "localhost", 4455, true, null));
        Assert.Contains("Show Connect Info", ObsLink.ProblemWords(ObsProblem.PasswordRefused, "localhost", 4455, true, null));
        Assert.Equal("OBS 27.1.3 at localhost:4455 is too old. HeatCaller needs OBS 28 or newer.",
            ObsLink.ProblemWords(ObsProblem.TooOld, "localhost", 4455, true, "27.1.3"));
    }

    [Fact]
    public void A_timeout_a_refused_connection_and_no_route_are_told_apart()
    {
        Exception Wrapped(SocketError code) =>
            new WebSocketException("Unable to connect to the remote server", new HttpRequestException("x", new SocketException((int)code)));

        Assert.Equal(ObsProblem.NothingAnswering, ObsLink.Classify(new TaskCanceledException()));
        Assert.Equal(ObsProblem.NothingAnswering, ObsLink.Classify(Wrapped(SocketError.TimedOut)));
        Assert.Equal(ObsProblem.ConnectionRefused, ObsLink.Classify(Wrapped(SocketError.ConnectionRefused)));
        Assert.Equal(ObsProblem.NoRoute, ObsLink.Classify(Wrapped(SocketError.HostNotFound)));
        Assert.Equal(ObsProblem.NoRoute, ObsLink.Classify(Wrapped(SocketError.NetworkUnreachable)));
        Assert.Equal(ObsProblem.PasswordRefused, ObsLink.Classify(ObsLink.Closed((WebSocketCloseStatus)4009)));
        Assert.Equal(ObsProblem.ClosedByObs, ObsLink.Classify(ObsLink.Closed(WebSocketCloseStatus.NormalClosure)));

        // The address goes into the words.
        Assert.StartsWith("Nothing is answering at localhost:4450.", ObsLink.FailureWords(new TaskCanceledException(), "localhost", 4450, true));
    }

    [Fact]
    public void The_one_argument_words_are_unchanged_for_the_race_video_card()
    {
        Assert.Equal("OBS isn't answering - is it open, with its WebSocket server on?", ObsLink.FailureWords(new TaskCanceledException()));
        Assert.IsType<InvalidOperationException>(ObsLink.Closed((WebSocketCloseStatus)4009));
    }

    [Fact]
    public void Retries_back_off_5_10_20_30_and_never_past_30()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), ObsLink.RetryWait(1, 0));
        Assert.Equal(TimeSpan.FromSeconds(10), ObsLink.RetryWait(2, 0));
        Assert.Equal(TimeSpan.FromSeconds(20), ObsLink.RetryWait(3, 0));
        Assert.Equal(TimeSpan.FromSeconds(30), ObsLink.RetryWait(4, 0));
        Assert.Equal(TimeSpan.FromSeconds(30), ObsLink.RetryWait(50, 0));

        // Jitter takes up to a fifth off, never adds.
        Assert.Equal(TimeSpan.FromSeconds(24), ObsLink.RetryWait(9, 1));
        Assert.InRange(ObsLink.RetryWait(1, 0.5), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void On_the_same_pc_the_password_comes_from_obss_own_file()
    {
        var saved = new ObsLink.Target("localhost", 4455, "old");

        Assert.Equal("new", ObsLink.Effective(saved, new ObsWebSocketConfig(true, 4455, true, "new")).Password);
        Assert.Equal(string.Empty, ObsLink.Effective(saved, new ObsWebSocketConfig(true, 4455, false, "unused")).Password);
        Assert.Equal(saved, ObsLink.Effective(saved, null));

        Assert.Equal([4450, 4460, 4455], ObsLink.PortsToTry(4450, 4460, 4455));
        Assert.Equal([4455], ObsLink.PortsToTry(4455, 4455, 4455));
        Assert.Equal([4450], ObsLink.PortsToTry(4450, null, null));
    }

    [Fact]
    public void The_password_never_shows_in_a_target_or_config_printed()
    {
        Assert.DoesNotContain("hunter2", new ObsLink.Target("localhost", 4455, "hunter2").ToString());
        Assert.DoesNotContain("hunter2", new ObsWebSocketConfig(true, 4455, true, "hunter2").ToString());
    }

    [Fact]
    public void A_record_status_answer_is_never_taken_for_the_stream()
    {
        using var record = JsonDocument.Parse("""{"op":7,"d":{"requestType":"GetRecordStatus","requestId":"x","responseData":{"outputActive":true,"outputDuration":5000}}}""");
        using var stream = JsonDocument.Parse("""{"op":7,"d":{"requestType":"GetStreamStatus","requestId":"x","responseData":{"outputActive":true,"outputDuration":5000}}}""");

        Assert.Null(ObsLink.StreamStatus(record.RootElement, DateTime.UtcNow));
        Assert.True(ObsLink.StreamStatus(stream.RootElement, DateTime.UtcNow)!.Value.Streaming);
    }

    [Fact]
    public void The_stream_key_is_cut_down_to_its_last_four()
    {
        using var answer = JsonDocument.Parse("""
            {"requestType":"GetStreamServiceSettings","requestId":"r1","requestStatus":{"result":true,"code":100},
             "responseData":{"streamServiceType":"rtmp_common","streamServiceSettings":{"service":"YouTube - RTMPS","server":"rtmp://a.rtmp.youtube.com/live2","key":"abcd-efgh-ijkl-mnop-WXYZ"}}}
            """);

        var reduced = ObsLink.WithoutKey(answer.RootElement);
        var text = reduced.GetRawText();

        Assert.DoesNotContain("abcd-efgh", text);
        Assert.True(ObsJson.Succeeded(reduced));
        var summary = ObsJson.Data(reduced);
        Assert.Equal("rtmp_common", ObsJson.Text(summary, "streamServiceType"));
        Assert.Equal("YouTube - RTMPS", ObsJson.Text(summary, "service"));
        Assert.Equal("WXYZ", ObsJson.Text(summary, "keyLast4"));
        Assert.True(summary.GetProperty("hasKey").GetBoolean());

        // A short key isn't shown even in part.
        using var shortKey = JsonDocument.Parse("""{"streamServiceType":"rtmp_custom","streamServiceSettings":{"server":"rtmps://x","key":"abc12"}}""");
        Assert.Equal(string.Empty, ObsServiceSummary.From(shortKey.RootElement).KeyLast4);
    }

    [Fact]
    public void Obs_versions_older_than_28_are_spotted()
    {
        Assert.Equal(33, ObsLink.MajorVersion("33.0.3"));
        Assert.Equal(27, ObsLink.MajorVersion("27.2.4"));
        Assert.Null(ObsLink.MajorVersion(""));
    }

    // --- Against a stand-in OBS ---------------------------------------------

    [Fact]
    public async Task After_a_refused_password_it_stops_knocking_until_the_password_changes()
    {
        using var obs = new FakeObs(password: "right");
        var settings = TestLinks.Settings(obs.Port, "wrong");
        using var link = TestLinks.Make(settings, samePc: false);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.PasswordRefused), link.State);
        Assert.Contains($"localhost:{obs.Port}", link.State);

        // Well past several retry waits: no more knocks.
        await Task.Delay(1500);
        Assert.Equal(1, obs.PasswordRefusals);

        settings.VideoObsPassword = "right";
        Assert.True(await TestLinks.Within(Wait, () => link.State is "connected" or "streaming"), link.State);
        Assert.Equal(ObsProblem.None, link.Problem);
    }

    [Fact]
    public async Task On_the_same_pc_a_refused_password_reads_obss_file_again_before_giving_up()
    {
        // The 28 Nov break: OBS's password changed at 3:33 PM; the new one was in its file.
        using var obs = new FakeObs(password: "before");
        var file = new ObsWebSocketConfig(true, obs.Port, true, "before");
        var settings = TestLinks.Settings(obs.Port, "typed-long-ago");
        using var link = TestLinks.Make(settings, readConfig: () => file);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.State is "connected" or "streaming"), link.State);

        obs.Password = "after";
        file = new ObsWebSocketConfig(true, obs.Port, true, "after");
        obs.Drop();

        Assert.True(await TestLinks.Within(Wait, () => obs.Identified >= 2), link.State);
        Assert.Equal(0, obs.PasswordRefusals);
    }

    [Fact]
    public async Task On_the_same_pc_with_auto_connect_off_the_typed_password_is_used()
    {
        using var obs = new FakeObs(password: "in-file");
        var settings = TestLinks.Settings(obs.Port, "typed");
        settings.VideoObsAutoConnect = false;
        using var link = TestLinks.Make(settings, readConfig: () => new ObsWebSocketConfig(true, obs.Port, true, "in-file"));
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.PasswordRefused), link.State);
    }

    [Fact]
    public async Task On_the_same_pc_a_refused_password_that_the_file_also_has_stops_knocking()
    {
        using var obs = new FakeObs(password: "real");
        var reads = 0;
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings, readConfig: () => { Interlocked.Increment(ref reads); return new ObsWebSocketConfig(true, obs.Port, true, "stale"); });
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.PasswordRefused), link.State);
        Assert.Contains("even the one in its own settings", link.State);
        await Task.Delay(1000);
        Assert.Equal(1, obs.PasswordRefusals);
        Assert.True(reads >= 2, "the file is read again after the refusal");
    }

    [Fact]
    public async Task Nothing_listening_is_said_with_the_saved_port_and_the_file_port_is_tried_next()
    {
        using var obs = new FakeObs();
        var dead = FakeObs.FreePort();
        var settings = TestLinks.Settings(dead);
        using var link = TestLinks.Make(settings, readConfig: () => new ObsWebSocketConfig(true, obs.Port, false, ""));
        link.Start();

        // The saved port is dead, but OBS's file names the port it really uses.
        Assert.True(await TestLinks.Within(Wait, () => link.State is "connected" or "streaming"), link.State);
        Assert.Equal(obs.Port, link.AnsweredOnPort);
    }

    [Fact]
    public async Task A_refused_password_on_the_fallback_port_still_stops_knocking()
    {
        // The saved port is dead; the usual port answers and refuses the password.
        using var obs = new FakeObs(password: "right");
        var dead = FakeObs.FreePort();
        var settings = TestLinks.Settings(dead, "wrong");
        using var link = TestLinks.Make(settings, samePc: false, usualPort: obs.Port);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.PasswordRefused), link.State);
        Assert.Contains($"localhost:{obs.Port} refused the password", link.State);
        Assert.DoesNotContain("even the one in its own settings", link.State);

        await Task.Delay(1500);
        Assert.Equal(1, obs.PasswordRefusals);
    }

    [Fact]
    public async Task A_dead_port_is_said_as_such_with_the_address()
    {
        var dead = FakeObs.FreePort();
        var settings = TestLinks.Settings(dead);
        using var link = TestLinks.Make(settings, samePc: false);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem is ObsProblem.ConnectionRefused or ObsProblem.NothingAnswering), link.State);
        Assert.Contains(dead.ToString(System.Globalization.CultureInfo.InvariantCulture), link.State);
        Assert.Contains("localhost", link.State);
        Assert.Contains("OBS normally uses 4455.", link.State);
    }

    [Fact]
    public async Task Two_missed_heartbeats_count_as_disconnected_and_it_reconnects()
    {
        using var obs = new FakeObs();
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected && link.Status.ObsVersion == "33.0.3"), link.State);

        obs.Answering = false;
        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.StoppedAnswering), link.State);
        Assert.False(link.Status.Connected);

        obs.Answering = true;
        Assert.True(await TestLinks.Within(Wait, () => obs.Identified >= 2 && link.Status.Connected), link.State);
    }

    [Fact]
    public async Task The_heartbeat_and_stats_fill_the_status_snapshot()
    {
        using var obs = new FakeObs { Streaming = true };
        var stream = new StreamTonight();
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings, stream);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Status.Stats is not null && link.Status.Streaming), link.State);

        var status = link.Status;
        Assert.Equal("streaming", link.State);
        Assert.Equal(0.25, status.Congestion);
        Assert.Equal(1234567, status.Bytes);
        Assert.Equal(3, status.OutputSkippedFrames);
        Assert.Equal(3600, status.OutputTotalFrames);
        Assert.Equal(TimeSpan.FromMinutes(1), status.Duration);
        Assert.Equal(12.5, status.Stats!.CpuPercent);
        Assert.Equal(2.0, status.Stats.SkippedPercent);
        Assert.Equal(390305.09375, status.Stats.AvailableDiskMb);
        Assert.True(stream.Live);
        Assert.Contains("GetStats", obs.RequestTypes);
        Assert.Contains("GetRecordStatus", obs.RequestTypes);
    }

    [Fact]
    public async Task Answers_go_to_the_request_that_asked_even_out_of_order()
    {
        using var obs = new FakeObs();
        obs.Delays["GetSceneList"] = TimeSpan.FromMilliseconds(400);
        obs.Answers["GetSceneList"] = (true, 100, "", new { scenes = new[] { new { sceneName = "Racing" } } });
        obs.Answers["GetInputList"] = (true, 100, "", new { inputs = new[] { new { inputName = "HeatCaller camera" } } });
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var slow = link.RequestAsync("GetSceneList", null, TimeSpan.FromSeconds(5), CancellationToken.None);
        var fast = link.RequestAsync("GetInputList", null, TimeSpan.FromSeconds(5), CancellationToken.None);

        var fastAnswer = await fast;
        Assert.False(slow.IsCompleted);
        var slowAnswer = await slow;

        Assert.Equal("GetInputList", ObsJson.Text(fastAnswer!.Value, "requestType"));
        Assert.Equal("GetSceneList", ObsJson.Text(slowAnswer!.Value, "requestType"));
        Assert.Contains("Racing", slowAnswer.Value.GetRawText());
    }

    [Fact]
    public async Task A_request_with_no_answer_times_out_as_null_and_a_refusal_keeps_obss_words()
    {
        using var obs = new FakeObs();
        obs.Answers["CreateScene"] = (false, 601, "A source already exists by that scene name.", null);
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);

        Assert.Null(await link.RequestAsync("GetVersion", null, TimeSpan.FromMilliseconds(100), CancellationToken.None));

        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var refused = await link.RequestAsync("CreateScene", new { sceneName = "Racing" }, TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.False(ObsJson.Succeeded(refused));
        Assert.Equal(601, ObsJson.Code(refused));
        Assert.Contains("already exists", ObsJson.Comment(refused));
        Assert.Contains(obs.Requests, r => r.Type == "CreateScene" && r.Data.Contains("Racing"));
    }

    [Fact]
    public async Task The_stream_key_is_never_asked_for_from_another_pc_and_cut_down_on_this_one()
    {
        using var obs = new FakeObs();
        obs.Answers["GetStreamServiceSettings"] = (true, 100, "", new
        {
            streamServiceType = "rtmp_custom",
            streamServiceSettings = new { server = "rtmps://a.rtmps.youtube.com/live2", key = "secret-stream-key-1234" },
        });

        var settings = TestLinks.Settings(obs.Port);

        using (var away = TestLinks.Make(settings, samePc: false))
        {
            away.Start();
            Assert.True(await TestLinks.Within(Wait, () => away.Status.Connected), away.State);

            var refused = await away.RequestAsync("GetStreamServiceSettings", null, TimeSpan.FromSeconds(5), CancellationToken.None);
            Assert.False(ObsJson.Succeeded(refused));
            Assert.Contains("only sends or reads a stream key when OBS is on this laptop", ObsJson.Comment(refused));
            Assert.DoesNotContain(obs.Requests, r => r.Type == "GetStreamServiceSettings");
        }

        using var here = TestLinks.Make(settings, samePc: true);
        here.Start();
        Assert.True(await TestLinks.Within(Wait, () => here.Status.Connected), here.State);

        var answer = await here.RequestAsync("GetStreamServiceSettings", null, TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.True(ObsJson.Succeeded(answer));
        Assert.DoesNotContain("secret-stream-key", answer!.Value.GetRawText());
        Assert.Equal("1234", ObsJson.Text(ObsJson.Data(answer), "keyLast4"));
    }

    [Fact]
    public async Task Too_old_an_obs_is_refused_in_plain_words()
    {
        using var obs = new FakeObs { ObsVersion = "27.2.4" };
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.TooOld), link.State);
        Assert.Contains("OBS 27.2.4", link.State);
        Assert.Contains("needs OBS 28 or newer", link.State);
    }

    [Fact]
    public async Task Scene_switching_still_goes_out()
    {
        using var obs = new FakeObs();
        var settings = TestLinks.Settings(obs.Port);
        settings.ObsSwitchScenes = true;
        using var link = TestLinks.Make(settings);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.State == "connected"), link.State);

        link.SwitchTo("Racing");

        Assert.True(await TestLinks.Within(Wait, () => obs.Requests.Any(r => r.Type == "SetCurrentProgramScene" && r.Data.Contains("Racing"))));
    }

    [Fact]
    public async Task A_recording_event_gives_the_file_path_and_events_reach_their_waiter()
    {
        using var obs = new FakeObs();
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var waiting = link.WaitForEventAsync("RecordStateChanged", e => ObsJson.Text(e, "outputState") == "OBS_WEBSOCKET_OUTPUT_STARTED", TimeSpan.FromSeconds(5), CancellationToken.None);
        await obs.SendEventAsync("RecordStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_STARTED", outputPath = @"C:\Videos\2026-11-28 19-00-00.mp4" });

        var got = await waiting;
        Assert.Equal(@"C:\Videos\2026-11-28 19-00-00.mp4", ObsJson.Text(got!.Value, "outputPath"));
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Recording && link.Status.LastRecordPath == @"C:\Videos\2026-11-28 19-00-00.mp4"));
    }
}
