using System.Text.Json.Nodes;
using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Phase 0 of plans/stream-reliability-plan.md (3 Dec 2026): the stream's
/// flight recorder. Before it, a stall on YouTube left nothing in the log but
/// "The stream went live". The sink is shared by every test, so each test
/// looks only for lines carrying its own made-up ids.
/// </summary>
[Collection(StreamJournalCollection.Name)]
public sealed class StreamJournalTests
{
    private static List<string> Capture(out Action restore)
    {
        var lines = new List<string>();
        var was = StreamJournal.Sink;
        StreamJournal.Sink = line => { lock (lines) { lines.Add(line); } };
        restore = () => StreamJournal.Sink = was;
        return lines;
    }

    [Fact]
    public void A_key_is_never_written_whole()
    {
        Assert.Equal("(none)", StreamJournal.MaskKey(null));
        Assert.Equal("(****, 3)", StreamJournal.MaskKey("abc"));
        Assert.Equal("(abcd…, 24)", StreamJournal.MaskKey("abcd-efgh-ijkl-mnop-qrst"));
        Assert.DoesNotContain("efgh", StreamJournal.MaskKey("abcd-efgh-ijkl-mnop-qrst"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_thing_twice_writes_one_line_and_a_change_writes_another()
    {
        var lines = Capture(out var restore);

        try
        {
            var subject = "test subject " + Guid.NewGuid();
            StreamJournal.Changed(subject, "first " + subject);
            StreamJournal.Changed(subject, "first " + subject);
            StreamJournal.Changed(subject, "second " + subject);

            var mine = lines.Where(l => l.Contains(subject, StringComparison.Ordinal)).ToList();
            Assert.Equal(2, mine.Count);
            Assert.All(mine, l => Assert.StartsWith(StreamJournal.Tag + " ", l, StringComparison.Ordinal));
        }
        finally
        {
            restore();
        }
    }

    [Fact]
    public void Each_broadcast_YouTube_describes_is_written_once_per_change()
    {
        var lines = Capture(out var restore);

        try
        {
            var id = "bc" + Guid.NewGuid().ToString("N")[..10];
            JsonObject Item(string life, string bound) => new()
            {
                ["id"] = id,
                ["snippet"] = new JsonObject { ["title"] = "Club night" },
                ["status"] = new JsonObject { ["lifeCycleStatus"] = life, ["privacyStatus"] = "unlisted" },
                ["contentDetails"] = new JsonObject { ["boundStreamId"] = bound },
            };

            YouTubeLive.ReadBroadcast(Item("ready", "s1"));
            YouTubeLive.ReadBroadcast(Item("ready", "s1"));
            YouTubeLive.ReadBroadcast(Item("live", "s1"));

            var mine = lines.Where(l => l.Contains(id, StringComparison.Ordinal)).ToList();
            Assert.Equal(2, mine.Count);
            Assert.Contains("ready, unlisted, bound to stream s1", mine[0], StringComparison.Ordinal);
            Assert.Contains("live", mine[1], StringComparison.Ordinal);
        }
        finally
        {
            restore();
        }
    }

    // WHY (3 Dec 2026, stream reliability final lookback): the times were
    // written HH:mm:ss with no date, which the no-fixed-clock rule refuses. A
    // log read the next day needs the date too: the whole UTC time, marked Z.
    [Fact]
    public void A_broadcasts_times_carry_the_date_and_say_UTC()
    {
        var start = new DateTime(2026, 12, 3, 23, 15, 4, DateTimeKind.Utc);
        var line = StreamJournal.BroadcastLine(new YouTubeBroadcast("b1", "Club night", "complete", "unlisted", null, start, start.AddHours(3), "s1"));
        Assert.Contains("live since 2026-12-03 23:15:04Z", line, StringComparison.Ordinal);
        Assert.Contains("ended 2026-12-04 02:15:04Z", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_finished_broadcast_never_seen_is_not_written_but_one_seen_ending_is()
    {
        var lines = Capture(out var restore);

        try
        {
            var old = "old" + Guid.NewGuid().ToString("N")[..10];
            var tonight = "ton" + Guid.NewGuid().ToString("N")[..10];
            JsonObject Item(string id, string life) => new()
            {
                ["id"] = id,
                ["status"] = new JsonObject { ["lifeCycleStatus"] = life },
            };

            YouTubeLive.ReadBroadcast(Item(old, "complete"));
            YouTubeLive.ReadBroadcast(Item(tonight, "live"));
            YouTubeLive.ReadBroadcast(Item(tonight, "complete"));

            Assert.DoesNotContain(lines, l => l.Contains(old, StringComparison.Ordinal));
            Assert.Equal(2, lines.Count(l => l.Contains(tonight, StringComparison.Ordinal)));
        }
        finally
        {
            restore();
        }
    }

    [Fact]
    public void A_stream_line_says_whether_YouTube_gets_the_picture_and_masks_its_key()
    {
        var lines = Capture(out var restore);

        try
        {
            var id = "st" + Guid.NewGuid().ToString("N")[..10];
            YouTubeLive.ReadStream(new JsonObject
            {
                ["id"] = id,
                ["cdn"] = new JsonObject { ["ingestionInfo"] = new JsonObject { ["streamName"] = "wxyz-secret-key-1234" } },
                ["status"] = new JsonObject { ["streamStatus"] = "active", ["healthStatus"] = new JsonObject { ["status"] = "noData" } },
            });

            var line = Assert.Single(lines, l => l.Contains(id, StringComparison.Ordinal));
            Assert.Contains("active, health noData", line, StringComparison.Ordinal);
            Assert.Contains("(wxyz…, 20)", line, StringComparison.Ordinal);
            Assert.DoesNotContain("secret", line, StringComparison.Ordinal);
        }
        finally
        {
            restore();
        }
    }

    [Fact]
    public void Lines_for_steps_refusals_and_the_key_check()
    {
        Assert.Equal("Step YouTubeShows: Running.", StreamJournal.StepLine(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running)));
        Assert.Equal("Run Stopped - OBS isn't connected.", StreamJournal.StepLine(new StreamRun.Report(null, StreamRun.State.Stopped, "OBS isn't connected")));
        Assert.Equal("YouTube liveBroadcasts.bind failed: quotaExceeded (HTTP 403).",
            StreamJournal.RefusedLine("liveBroadcasts.bind", new YouTubeException(YouTubeFailure.Quota, "quotaExceeded", 403)));

        var check = StreamJournal.KeyCheckLine(obsStreaming: true, obsHere: true, keyInObs: null, "abcd1234efgh", "Go");
        Assert.Contains("OBS streaming", check, StringComparison.Ordinal);
        Assert.Contains("key not read", check, StringComparison.Ordinal);
        Assert.Contains("(abcd…, 12)", check, StringComparison.Ordinal);
        Assert.DoesNotContain("1234efgh", check, StringComparison.Ordinal);
    }

    [Fact]
    public void OBS_is_described_by_its_rare_facts_only()
    {
        Assert.Equal("OBS: not connected.", StreamJournal.ObsLine(ObsStatus.Off));
        Assert.Equal("OBS: connected, stream not known yet.", StreamJournal.ObsLine(new ObsStatus { Connected = true }));
        Assert.Equal("OBS: connected, reconnecting to the stream server, recording.",
            StreamJournal.ObsLine(new ObsStatus { Connected = true, StreamKnown = true, Streaming = true, Reconnecting = true, RecordKnown = true, Recording = true }));

        // Bytes and frames change every second: they must not make a new line.
        Assert.Equal(
            StreamJournal.ObsLine(new ObsStatus { Connected = true, StreamKnown = true, Streaming = true, Bytes = 1 }),
            StreamJournal.ObsLine(new ObsStatus { Connected = true, StreamKnown = true, Streaming = true, Bytes = 2, OutputTotalFrames = 9 }));
    }

    [Fact]
    public void A_line_that_breaks_the_sink_never_breaks_the_caller()
    {
        var was = StreamJournal.Sink;
        StreamJournal.Sink = _ => throw new IOException("disk full");

        try
        {
            StreamJournal.Note("anything");
            StreamJournal.Changed("broken sink " + Guid.NewGuid(), "anything");
        }
        finally
        {
            StreamJournal.Sink = was;
        }
    }

    [Fact]
    public void The_hooks_are_in_place()
    {
        var screen = Source("MainForm.StreamSetup.cs");
        Assert.Contains("StreamJournal.Changed(\"step\", StreamJournal.StepLine(report));", screen, StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Changed(\"going live card\", \"Going live card: \" + words);", screen, StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Changed(\"obs card\", \"OBS card: \" + words);", screen, StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Changed(\"youtube card\", \"YouTube card: \" + words);", screen, StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Note($\"Box \\\"{title}\\\": {words}\");", screen, StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Note(\"Pressed: Test the stream.\");", screen, StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Note(\"Pressed: Stop.\");", screen, StringComparison.Ordinal);

        Assert.Contains("StreamJournal.Note($\"Pressed: {main.Text} (the main button", Source("MainForm.StreamPage.cs"), StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Note($\"Pressed: {StreamPageControl.FixWords(fix)} (fix {fix}).\");", Source("MainForm.Stream.cs"), StringComparison.Ordinal);

        var flow = Source("StreamNightFlow.cs");
        Assert.Contains("StreamJournal.Note(StreamJournal.KeyCheckLine(", flow, StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Changed(\"test\", \"Test the stream: \"", flow, StringComparison.Ordinal);

        Assert.Contains("StreamJournal.Note(StreamJournal.RefusedLine(call, ex));", Source("YouTubeLive.cs"), StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Changed(\"youtube night\",", Source("YouTubeNight.cs"), StringComparison.Ordinal);
        Assert.Contains("StreamJournal.Changed(\"obs\", StreamJournal.ObsLine(now));", Source("ObsLink.cs"), StringComparison.Ordinal);
    }

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", file));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }
}

/// <summary>The journal's sink is one for the whole run: its tests don't swap it at the same time.</summary>
[CollectionDefinition(StreamJournalCollection.Name, DisableParallelization = true)]
public sealed class StreamJournalCollection
{
    public const string Name = "Stream journal sink";
}
