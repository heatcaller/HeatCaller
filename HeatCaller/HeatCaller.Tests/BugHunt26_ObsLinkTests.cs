using System.Net;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026), the OBS link.
/// #22: after a reconnect the status read "connected, not streaming, not
/// recording" until two separate loops filled it in, and the keep-a-copy
/// rule could act in between. #23: an OBS on a second PC was given the
/// laptop's best-guess address; the link now says which of the laptop's
/// addresses its own connection to OBS uses. Against the stand-in OBS only.
/// </summary>
public sealed class BugHunt26_ObsLinkTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    // ---------------------------------------------------------------- #22

    [Fact]
    public void BugHunt26_22_A_new_connection_knows_neither_answer_until_both_have_arrived()
    {
        var connected = ObsStatus.Off with { Connected = true };
        Assert.False(connected.StreamAndRecordKnown);

        using var answer = System.Text.Json.JsonDocument.Parse("""{"outputActive":true,"outputDuration":60000}""");
        var stream = connected.WithStreamStatus(answer.RootElement, DateTime.UtcNow);
        Assert.True(stream.StreamKnown);
        Assert.True(stream.Streaming);

        // The stream's answer alone is not both: Recording is still "not heard", not "no".
        Assert.False(stream.StreamAndRecordKnown);
        Assert.False((connected with { RecordKnown = true }).StreamAndRecordKnown);

        var both = stream with { Recording = true, RecordKnown = true };
        Assert.True(both.StreamAndRecordKnown);

        // An answer that isn't GetStreamStatus' says nothing.
        using var odd = System.Text.Json.JsonDocument.Parse("""{"cpuUsage":3}""");
        Assert.False(connected.WithStreamStatus(odd.RootElement, DateTime.UtcNow).StreamKnown);
    }

    [Fact]
    public void BugHunt26_22_A_link_that_has_gone_knows_nothing_and_keeps_the_last_recordings_file()
    {
        var both = ObsStatus.Off with
        {
            Connected = true,
            Streaming = true,
            StreamKnown = true,
            Recording = true,
            RecordKnown = true,
            LastRecordPath = @"D:\Videos\night.mkv",
        };

        var gone = both.LinkGone();

        Assert.False(gone.StreamKnown);
        Assert.False(gone.RecordKnown);
        Assert.False(gone.StreamAndRecordKnown);
        Assert.Equal(@"D:\Videos\night.mkv", gone.LastRecordPath);

        // Known flags without a connection are not "known" either.
        Assert.False((both with { Connected = false }).StreamAndRecordKnown);
    }

    [Fact]
    public async Task BugHunt26_22_Between_the_two_answers_the_status_does_not_claim_to_know()
    {
        // OBS is streaming and recording; its answer about the stream comes late.
        using var obs = new FakeObs { Streaming = true, Recording = true };
        obs.Delays["GetStreamStatus"] = TimeSpan.FromSeconds(3);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Status.RecordKnown), link.State);

        // This is the moment the keep-a-copy rule used to act on: connected,
        // "not streaming", recording. It is marked as not yet known.
        var between = link.Status;
        Assert.True(between.Connected);
        Assert.True(between.Recording);
        Assert.False(between.Streaming);
        Assert.False(between.StreamKnown);
        Assert.False(between.StreamAndRecordKnown);

        // The late answer is on its way; the heartbeats after it are answered at once.
        obs.Delays.Clear();

        Assert.True(await TestLinks.Within(Wait, () => link.Status.StreamAndRecordKnown), link.State);
        Assert.True(link.Status.Streaming);
        Assert.True(link.Status.Recording);
    }

    [Fact]
    public async Task BugHunt26_22_Obs_going_away_takes_the_knowledge_with_it()
    {
        var obs = new FakeObs { Streaming = true };
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));

        try
        {
            link.Start();
            Assert.True(await TestLinks.Within(Wait, () => link.Status.StreamAndRecordKnown), link.State);
        }
        finally
        {
            obs.Dispose();
        }

        Assert.True(await TestLinks.Within(Wait, () => !link.Status.Connected), link.State);
        Assert.False(link.Status.StreamKnown);
        Assert.False(link.Status.RecordKnown);
        Assert.False(link.Status.StreamAndRecordKnown);
    }

    [Fact]
    public async Task BugHunt26_22_The_stream_starting_or_the_recording_starting_is_an_answer_too()
    {
        using var obs = new FakeObs();
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.StreamAndRecordKnown), link.State);

        await obs.StreamStateAsync(true);
        await obs.SendEventAsync("RecordStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_STARTED", outputPath = @"C:\Videos\a.mp4" });

        Assert.True(await TestLinks.Within(Wait, () => link.Status.Streaming && link.Status.Recording), link.State);
        Assert.True(link.Status.StreamAndRecordKnown);
    }

    // ---------------------------------------------------------------- #23

    [Fact]
    public async Task BugHunt26_23_The_link_says_which_of_the_laptops_addresses_is_talking_to_obs()
    {
        var obs = new FakeObs();
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), samePc: false);

        // Not up yet: nothing to say, so the caller falls back to its guess.
        Assert.Null(link.LocalAddress);

        try
        {
            link.Start();
            Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

            // The stand-in is on this PC, so the connection's own end is a loopback address.
            var local = link.LocalAddress;
            Assert.NotNull(local);
            Assert.True(IPAddress.IsLoopback(local!), local.ToString());
        }
        finally
        {
            obs.Dispose();
        }

        Assert.True(await TestLinks.Within(Wait, () => !link.Status.Connected), link.State);
        Assert.True(await TestLinks.Within(Wait, () => link.LocalAddress is null), link.State);
    }

    [Fact]
    public void BugHunt26_23_A_sockets_local_end_is_read_as_a_plain_address()
    {
        var v4 = IPAddress.Parse("192.168.1.142");

        Assert.Equal(v4, ObsLink.LocalAddressOf(new IPEndPoint(v4, 51234)));

        // A socket that speaks both families reports IPv4 wrapped in IPv6.
        Assert.Equal(v4, ObsLink.LocalAddressOf(new IPEndPoint(v4.MapToIPv6(), 51234)));

        Assert.Null(ObsLink.LocalAddressOf(null));
        Assert.Null(ObsLink.LocalAddressOf(new DnsEndPoint("obs-pc", 4455)));
    }
}
