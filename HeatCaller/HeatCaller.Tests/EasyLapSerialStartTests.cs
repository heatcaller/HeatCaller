using System.Collections.Concurrent;

namespace HeatCaller.Tests;

/// <summary>
/// The serial EasyLap / Robitronic (27 Nov 2026, Asher: "I'm concerned that
/// easy lap serial won't work"). Not the blue box: that is an older USB
/// EasyLap and stays on Direct EasyLap Decoder (USB) (28 Nov 2026).
/// The one published description of the box (Flip Side
/// Racing's lap counter wiki, RobitronicSerial) says it sends nothing until
/// the PC sends 03 B9 01, and HeatCaller sent nothing. These pin the start
/// command, its 00 answer, sending it again after silence, the practice
/// decoder waiting for it, and the heartbeat being watched as the USB box's
/// is. See plans/easylap-serial-blue-box-plan.md.
/// </summary>
public sealed class EasyLapSerialStartTests
{
    private static readonly byte[] Start = { 0x03, 0xB9, 0x01 };

    private static byte[] Hex(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(b => Convert.ToByte(b, 16)).ToArray();

    // --- The protocol ------------------------------------------------------------------

    [Fact]
    public void The_serial_EasyLap_is_sent_its_start_command_and_again_after_five_quiet_seconds()
    {
        var protocol = DecoderProtocols.For(DecoderConnection.EasyLapSerial);

        Assert.Equal(Start, protocol.Greeting);
        Assert.Equal(TimeSpan.FromSeconds(5), protocol.ResendGreetingWhenQuietFor);
        Assert.True(protocol.SendsHeartbeat);
    }

    [Theory]
    [InlineData(DecoderConnection.MyLapsP3)]
    [InlineData(DecoderConnection.ZRound)]
    [InlineData(DecoderConnection.Cano)]
    [InlineData(DecoderConnection.OpenStint)]
    public void The_other_decoders_are_greeted_once_or_not_at_all_as_before(int decoder)
    {
        var protocol = DecoderProtocols.For(decoder);

        Assert.Null(protocol.ResendGreetingWhenQuietFor);
        Assert.False(protocol.SendsHeartbeat);
        Assert.Equal(decoder == DecoderConnection.ZRound ? "%C&%I&" : string.Empty, System.Text.Encoding.ASCII.GetString(protocol.Greeting));
    }

    [Fact]
    public void The_wiki_s_own_pass_and_time_packet_read_as_a_car_and_a_clock()
    {
        var protocol = DecoderProtocols.For(DecoderConnection.EasyLapSerial);
        var readings = new List<DecoderReading>();

        protocol.Feed(Hex("0B 5C 83 9B 3A 00 00 14 D0 01 02 0D BD 84 1E 08 00 00 E7 36 00 00 55 F9"), readings, _ => { });

        Assert.Equal(2, readings.Count);
        Assert.Null(readings[0].TransponderId);
        Assert.Equal(0x3A9B, readings[0].DeviceMs);
        Assert.Equal("841E08", readings[1].TransponderId);
        Assert.Equal(0x36E7, readings[1].DeviceMs);
        Assert.Equal(0x55, readings[1].Hits);
        Assert.Equal(0xF9, readings[1].Strength);
    }

    [Fact]
    public void The_00_answer_to_the_start_command_is_taken_quietly_and_the_laps_after_it_still_read()
    {
        var protocol = DecoderProtocols.For(DecoderConnection.EasyLapSerial);
        var readings = new List<DecoderReading>();
        var log = new List<string>();

        protocol.GreetingSent();
        protocol.Feed(Hex("00 0B 5C 83 9B 3A 00 00 14 D0 01 02 0D BD 84 1E 08 00 00 E7 36 00 00 55 F9"), readings, log.Add);

        Assert.Contains("[decoder] The EasyLap answered the start command.", log);
        Assert.DoesNotContain(log, l => l.Contains("Skipped", StringComparison.Ordinal));
        Assert.Equal("841E08", readings.Last().TransponderId);
    }

    [Fact]
    public void A_00_that_is_not_an_answer_is_skipped_as_before()
    {
        var protocol = DecoderProtocols.For(DecoderConnection.EasyLapSerial);
        var log = new List<string>();

        // Answered once; a later stray 00 is the framer's, as it always was.
        protocol.GreetingSent();
        protocol.Feed(Hex("00"), new List<DecoderReading>(), log.Add);
        protocol.Feed(Hex("00"), new List<DecoderReading>(), log.Add);

        Assert.Single(log, l => l.Contains("answered", StringComparison.Ordinal));
        Assert.Single(log, l => l.Contains("Skipped 1 byte(s)", StringComparison.Ordinal));
    }

    [Fact]
    public void An_answer_that_does_not_come_does_not_eat_the_first_byte_of_the_stream()
    {
        var protocol = DecoderProtocols.For(DecoderConnection.EasyLapSerial);
        var readings = new List<DecoderReading>();

        protocol.GreetingSent();
        protocol.Feed(Hex("0B 5C 83 9B 3A 00 00 14 D0 01 02 0D BD 84 1E 08 00 00 E7 36 00 00 55 F9"), readings, _ => { });

        Assert.Equal(2, readings.Count);
    }

    [Theory]
    [InlineData(null, 60.0, 60.0, false)]
    [InlineData(5.0, 4.9, 60.0, false)]
    [InlineData(5.0, 5.0, 5.0, true)]
    [InlineData(5.0, 60.0, 4.9, false)]
    [InlineData(5.0, 60.0, 5.0, true)]
    public void The_start_command_goes_again_only_after_five_seconds_of_silence_and_never_faster(
        double? everySeconds, double quietSeconds, double sinceSentSeconds, bool due)
    {
        var every = everySeconds is { } s ? TimeSpan.FromSeconds(s) : (TimeSpan?)null;

        Assert.Equal(due, DecoderProtocols.GreetingDue(every, TimeSpan.FromSeconds(quietSeconds), TimeSpan.FromSeconds(sinceSentSeconds)));
    }

    [Fact]
    public void A_box_silent_all_evening_is_mentioned_on_the_first_resend_then_once_a_minute()
    {
        var every = TimeSpan.FromSeconds(5);
        var logged = Enumerable.Range(1, 25).Where(n => StreamDecoderClient.ResendIsLogged(n, every)).ToList();

        // Resends every 5 s: the first, then the 13th (a minute on) and the 25th.
        Assert.Equal(new[] { 1, 13, 25 }, logged);
    }

    // --- The practice decoder -----------------------------------------------------------

    [Fact]
    public void The_practice_serial_EasyLap_says_nothing_until_it_has_its_start_command()
    {
        var sent = new List<byte[]>();
        using var simulator = new SimulatedDecoder(DecoderConnection.EasyLapSerial, new[] { "84C1C4" }, sent.Add, seed: 3);
        long beat = 0;

        for (long now = 0; now <= 30_000; now += 50)
        {
            simulator.Tick(now, ref beat);
        }

        Assert.Empty(sent);

        simulator.Received(Start);

        Assert.Equal(new byte[] { 0x00 }, sent.Single());

        for (long now = 30_000; now <= 31_000; now += 50)
        {
            simulator.Tick(now, ref beat);
        }

        // Its clock straight away, and no burst of the passes it sat on.
        Assert.Contains(sent, b => b[0] == 0x0B);
        Assert.True(sent.Count(b => b[0] == 0x0D) <= 1);
    }

    [Fact]
    public void A_practice_box_that_loses_power_goes_silent_until_it_is_started_again()
    {
        var sent = new List<byte[]>();
        using var simulator = new SimulatedDecoder(DecoderConnection.EasyLapSerial, new[] { "84C1C4" }, sent.Add, seed: 3);
        long beat = 0;

        simulator.Received(Start);
        simulator.Tick(0, ref beat);
        simulator.PowerCycle();
        sent.Clear();

        for (long now = 50; now <= 10_000; now += 50)
        {
            simulator.Tick(now, ref beat);
        }

        Assert.Empty(sent);

        simulator.Received(Start);
        simulator.Tick(10_050, ref beat);

        Assert.Equal(0x00, sent[0][0]);
        Assert.Contains(sent, b => b[0] == 0x0B);
    }

    // --- The whole client -----------------------------------------------------------

    [Fact]
    public void A_practice_serial_EasyLap_laps_through_the_whole_client_once_started()
    {
        var captures = Path.Combine(Path.GetTempPath(), "HeatCaller.Tests", "easylap-start-" + Guid.NewGuid().ToString("N"));
        var passes = new ConcurrentQueue<DirectLapEvent>();
        var log = new ConcurrentQueue<string>();
        var beats = 0;

        using (var client = new StreamDecoderClient(captures))
        {
            client.LapEventReceived += passes.Enqueue;
            client.RawMessage += log.Enqueue;
            client.HeartbeatReceived += () => Interlocked.Increment(ref beats);

            client.Connect(new StreamDecoderOptions
            {
                Decoder = DecoderConnection.EasyLapSerial,
                Transport = DecoderTransport.Simulated,
                SimulatedTransponders = new[] { "84C1C4" },
            });

            var waited = System.Diagnostics.Stopwatch.StartNew();

            while (passes.IsEmpty)
            {
                Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20), "Timed out waiting for the practice car's first pass");
                Thread.Sleep(20);
            }
        }

        Assert.Equal("84C1C4", passes.First().TransponderId);
        Assert.Contains(log, l => l.EndsWith("[decoder] The EasyLap answered the start command.", StringComparison.Ordinal));
        Assert.True(Volatile.Read(ref beats) > 0);

        try
        {
            Directory.Delete(captures, recursive: true);
        }
        catch
        {
            // A capture writer still closing - the temp folder can keep it.
        }
    }

    // --- Watching it, and what the director is told -----------------------------------

    [Fact]
    public void Both_EasyLaps_have_their_heartbeat_watched_and_no_other_decoder_does()
    {
        Assert.True(DecoderConnection.SendsHeartbeat(DecoderConnection.EasyLap));
        Assert.True(DecoderConnection.SendsHeartbeat(DecoderConnection.EasyLapSerial));
        Assert.False(DecoderConnection.SendsHeartbeat(DecoderConnection.ILap));
        Assert.False(DecoderConnection.SendsHeartbeat(DecoderConnection.MyLapsP3));
        Assert.False(DecoderConnection.SendsHeartbeat(DecoderConnection.Cano));
    }

    [Fact]
    public void Mission_Control_waits_for_the_serial_EasyLap_s_heartbeat_rather_than_saying_it_is_not_watched()
    {
        var inputs = new MissionControl.Inputs(
            LineDecoder: DecoderConnection.ShortName(DecoderConnection.EasyLapSerial),
            LineState: DecoderConnectionState.Connected,
            HeartbeatAge: null,
            LastPassAge: null,
            SplitState: null,
            CarsHeard: 0,
            WeakCars: Array.Empty<string>(),
            Roster: null,
            RosterMissing: Array.Empty<string>(),
            TimingProblem: null,
            Fading: Array.Empty<string>(),
            Relay: null,
            VoiceMuted: false);

        var tile = MissionControl.Assess(inputs).Single(t => t.Key == "heartbeat");

        Assert.Equal("None yet since connecting.", tile.Detail);
    }

    [Fact]
    public void Ten_silent_seconds_on_the_serial_EasyLap_point_at_the_box_its_cable_and_its_COM_port()
    {
        var advice = StreamDecoderClient.NothingHeardAdvice(DecoderConnection.EasyLapSerial);

        Assert.Contains("power", advice, StringComparison.Ordinal);
        Assert.Contains("COM port", advice, StringComparison.Ordinal);
        Assert.Equal("Check this is the decoder's address or port, and the decoder's own settings.", StreamDecoderClient.NothingHeardAdvice(DecoderConnection.MyLapsP3));
    }

    [Fact]
    public void No_USB_EasyLap_found_does_not_send_an_older_USB_box_to_the_serial_entry()
    {
        // 28 Nov 2026, Asher: "blue is just an older usb version. it's still usb".
        var serialEntry = DecoderConnection.Items()[DecoderConnection.IndexOf(DecoderConnection.EasyLapSerial)];

        Assert.Equal("No CP2110 device found (VID 0x10C4, PID 0x86B9). Is the EasyLap decoder plugged in?", DirectDecoderClient.NoDeviceMessage);
        Assert.DoesNotContain(serialEntry, DirectDecoderClient.NoDeviceMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("COM port", DirectDecoderClient.NoDeviceMessage, StringComparison.Ordinal);
    }
}
