using System.Text.Json;
using System.Text.Json.Nodes;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026) #35: a club that used race video before 28 Nov
/// has a settings file with the Ultra-low tick off and no YouTube latency in
/// it. On load the tick stayed off and the latency took its new default, so
/// HeatCaller made ultra-low broadcasts while phones were told the video
/// runs about 20 seconds behind. The latency now follows the saved tick.
/// </summary>
public sealed class BugHunt25_LatencySettingsTests
{
    /// <summary>What the next start does with the file: read it, then run the step on the raw JSON.</summary>
    private static (AppSettings Loaded, bool Changed) LoadedAsAtStart(string json)
    {
        var loaded = JsonSerializer.Deserialize<AppSettings>(json)!;
        var changed = loaded.LatencyFollowsSavedTick(json);
        return (loaded, changed);
    }

    /// <summary>A whole settings file as Save writes it, changed the way an older build would have left it.</summary>
    private static string SavedBy(Action<JsonObject> older)
    {
        var root = JsonNode.Parse(JsonSerializer.Serialize(new AppSettings(), new JsonSerializerOptions { WriteIndented = true }))!.AsObject();
        older(root);
        return root.ToJsonString();
    }

    [Fact]
    public void A_file_from_before_the_latency_setting_with_the_tick_off_makes_low_latency_broadcasts()
    {
        var json = SavedBy(root =>
        {
            root.Remove(nameof(AppSettings.YouTubeLatency));
            root[nameof(AppSettings.VideoUltraLowLatency)] = false;
        });

        var (loaded, changed) = LoadedAsAtStart(json);

        Assert.True(changed);
        Assert.False(loaded.VideoUltraLowLatency);
        Assert.Equal(YouTubeLive.LatencyLow, loaded.YouTubeLatency);

        // The broadcast HeatCaller makes and what phones are told now agree.
        var plan = YouTubeNightPlan.For(loaded, "Upstate Mini Z", new DateTime(2026, 11, 29, 19, 0, 0));
        Assert.Equal(YouTubeLive.LatencyLow, plan.Latency);
    }

    [Fact]
    public void Once_saved_it_is_not_done_again_and_a_later_choice_of_ultra_low_is_kept()
    {
        var json = SavedBy(root =>
        {
            root.Remove(nameof(AppSettings.YouTubeLatency));
            root[nameof(AppSettings.VideoUltraLowLatency)] = false;
        });
        var (first, _) = LoadedAsAtStart(json);

        // The director then picks Ultra-low on the Stream page, and it is saved.
        StreamWiring.SetLatency(first, ultraLow: true);
        var (second, changed) = LoadedAsAtStart(JsonSerializer.Serialize(first));

        Assert.False(changed);
        Assert.True(second.VideoUltraLowLatency);
        Assert.Equal(YouTubeLive.LatencyUltraLow, second.YouTubeLatency);
    }

    [Fact]
    public void A_file_with_the_tick_on_or_with_neither_setting_is_left_ultra_low()
    {
        var ticked = SavedBy(root =>
        {
            root.Remove(nameof(AppSettings.YouTubeLatency));
            root[nameof(AppSettings.VideoUltraLowLatency)] = true;
        });
        var (on, onChanged) = LoadedAsAtStart(ticked);
        Assert.False(onChanged);
        Assert.Equal(YouTubeLive.LatencyUltraLow, on.YouTubeLatency);

        // From before race video existed at all: a fresh start for both.
        var neither = SavedBy(root =>
        {
            root.Remove(nameof(AppSettings.YouTubeLatency));
            root.Remove(nameof(AppSettings.VideoUltraLowLatency));
        });
        var (fresh, freshChanged) = LoadedAsAtStart(neither);
        Assert.False(freshChanged);
        Assert.True(fresh.VideoUltraLowLatency);
        Assert.Equal(YouTubeLive.LatencyUltraLow, fresh.YouTubeLatency);
    }

    [Fact]
    public void Lookback_A_file_holding_the_tick_off_and_ultra_low_is_put_in_step_with_the_tick()
    {
        // What a 28-29 Nov build left after one save: the old tick, and the new default written beside it.
        var json = SavedBy(root =>
        {
            root[nameof(AppSettings.VideoUltraLowLatency)] = false;
            root[nameof(AppSettings.YouTubeLatency)] = YouTubeLive.LatencyUltraLow;
        });

        var (loaded, changed) = LoadedAsAtStart(json);

        Assert.True(changed);
        Assert.False(loaded.VideoUltraLowLatency);
        Assert.Equal(YouTubeLive.LatencyLow, loaded.YouTubeLatency);
        Assert.Equal(YouTubeLive.LatencyLow, YouTubeNightPlan.For(loaded, "Upstate Mini Z", new DateTime(2026, 11, 29, 19, 0, 0)).Latency);

        // Saved like that, the next start changes nothing.
        var (again, changedAgain) = LoadedAsAtStart(JsonSerializer.Serialize(loaded));
        Assert.False(changedAgain);
        Assert.Equal(YouTubeLive.LatencyLow, again.YouTubeLatency);
    }

    [Fact]
    public void Lookback_A_file_holding_the_tick_on_and_low_is_put_in_step_with_the_tick()
    {
        // An older backup's tick restored over a file that had Low.
        var json = SavedBy(root =>
        {
            root[nameof(AppSettings.VideoUltraLowLatency)] = true;
            root[nameof(AppSettings.YouTubeLatency)] = YouTubeLive.LatencyLow;
        });

        var (loaded, changed) = LoadedAsAtStart(json);

        Assert.True(changed);
        Assert.True(loaded.VideoUltraLowLatency);
        Assert.Equal(YouTubeLive.LatencyUltraLow, loaded.YouTubeLatency);
    }

    [Fact]
    public void Lookback_A_choice_of_low_made_in_the_latency_box_is_kept()
    {
        // The Latency box writes both together, so they agree and nothing is touched.
        var chosen = new AppSettings();
        StreamWiring.SetLatency(chosen, ultraLow: false);

        var (loaded, changed) = LoadedAsAtStart(JsonSerializer.Serialize(chosen));

        Assert.False(changed);
        Assert.False(loaded.VideoUltraLowLatency);
        Assert.Equal(YouTubeLive.LatencyLow, loaded.YouTubeLatency);
    }

    [Fact]
    public void A_file_that_cannot_be_read_as_settings_changes_nothing()
    {
        var settings = new AppSettings();

        Assert.False(settings.LatencyFollowsSavedTick("not json"));
        Assert.False(settings.LatencyFollowsSavedTick("[]"));
        Assert.Equal(YouTubeLive.LatencyUltraLow, settings.YouTubeLatency);
    }

    [Fact]
    public void Load_runs_it()
    {
        // Load is the only place a saved file becomes the app's settings; a form can't be built here, so the call is pinned.
        var source = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "AppSettings.cs"));
        Assert.Contains("| loaded.LatencyFollowsSavedTick(json))", source);
    }

    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder is not null)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }

                folder = folder.Parent;
            }

            throw new DirectoryNotFoundException("No folder with check.cmd in it above " + AppContext.BaseDirectory);
        }
    }
}
