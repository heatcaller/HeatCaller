using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// 3 Dec 2026, Asher: "pluging in my camera is not auto switching to it in
/// the app. I see in the drop down but it should be auto". The Camera box
/// was filled once per connection to OBS, and only the club's saved camera
/// coming back in place of HeatCaller's stand-in went into OBS by itself.
/// </summary>
public sealed class CameraPlugInTests
{
    private static readonly ObsCamera Laptop = new("HP True Vision 5MP Camera", "hp-id", true);
    private static readonly ObsCamera Facecam = new("Elgato Facecam 4K", "facecam-id", true);
    private static readonly ObsCamera Logitech = new("Logitech C920", "c920-id", true);

    [Fact]
    public void The_box_follows_a_camera_plugged_in_or_pulled_out()
    {
        var before = new[] { Laptop };
        var after = new[] { Laptop, Facecam };

        // The bug: the Facecam back in OBS's list, OBS showing it again, the box left as it was.
        Assert.True(StreamWiring.CameraBoxStale(before, "facecam-id", after, "facecam-id"));
        Assert.True(StreamWiring.CameraBoxStale(after, "facecam-id", before, "facecam-id"));
        // The first list since connecting.
        Assert.True(StreamWiring.CameraBoxStale(null, null, after, "facecam-id"));
        // Another camera in OBS's source.
        Assert.True(StreamWiring.CameraBoxStale(after, "hp-id", after, "facecam-id"));
        // Nothing changed: the box is left alone (a director's open list isn't shut every 5 s).
        Assert.False(StreamWiring.CameraBoxStale(after, "facecam-id", new[] { Facecam, Laptop }, "facecam-id"));
        // A greyed-out camera isn't one the box can offer.
        Assert.False(StreamWiring.CameraBoxStale(before, "hp-id", new[] { Laptop, Facecam with { Enabled = false } }, "hp-id"));
    }

    [Fact]
    public void A_camera_plugged_in_over_the_laptops_own_goes_into_OBS()
    {
        var before = new[] { Laptop };
        var after = new[] { Laptop, Facecam };

        Assert.Equal(Facecam, StreamWiring.PluggedInCameraTakesOver(before, after, "hp-id", saved: "hp-id"));
        Assert.Equal(Facecam, StreamWiring.PluggedInCameraTakesOver(before, after, "hp-id", saved: null));
        // OBS showing no camera at all.
        Assert.Equal(Facecam, StreamWiring.PluggedInCameraTakesOver(before, after, null, saved: null));
        // The club's saved camera away and another real camera plugged in: it goes in (saved or not is CameraPickIsSaved's call).
        Assert.Equal(Logitech, StreamWiring.PluggedInCameraTakesOver(before, new[] { Laptop, Logitech }, "hp-id", saved: "facecam-id"));
    }

    [Fact]
    public void What_a_plug_in_never_changes()
    {
        var before = new[] { Laptop };

        // The first look since connecting: the camera was there, not plugged in.
        Assert.Null(StreamWiring.PluggedInCameraTakesOver(null, new[] { Laptop, Facecam }, "hp-id", null));
        // OBS already shows a real camera.
        Assert.Null(StreamWiring.PluggedInCameraTakesOver(new[] { Laptop, Facecam }, new[] { Laptop, Facecam, Logitech }, "facecam-id", "facecam-id"));
        // The club's saved camera is back: that is the swap back's job, under its own rules (bug hunt 27 L3).
        Assert.Null(StreamWiring.PluggedInCameraTakesOver(before, new[] { Laptop, Facecam }, "hp-id", "facecam-id"));
        // A laptop camera plugged in (a second built-in name) isn't taken over to.
        Assert.Null(StreamWiring.PluggedInCameraTakesOver(Array.Empty<ObsCamera>(), new[] { Laptop }, null, null));
        // Two new cameras at once: a person picks.
        Assert.Null(StreamWiring.PluggedInCameraTakesOver(before, new[] { Laptop, Facecam, Logitech }, "hp-id", null));
        // Greyed out: OBS can't use it yet.
        Assert.Null(StreamWiring.PluggedInCameraTakesOver(before, new[] { Laptop, Facecam with { Enabled = false } }, "hp-id", null));
    }

    [Fact]
    public void The_record_names_the_list_and_the_camera_shown()
    {
        Assert.Equal("OBS lists HP True Vision 5MP Camera, Elgato Facecam 4K; it shows Elgato Facecam 4K.",
            StreamWiring.CameraListLine(new[] { Laptop, Facecam }, "facecam-id"));
        Assert.Equal("OBS lists no camera; it shows no camera.", StreamWiring.CameraListLine(Array.Empty<ObsCamera>(), "facecam-id"));
    }

    [Fact]
    public void The_camera_watch_follows_the_list_never_on_air()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamSetup.cs"));
        Assert.Contains("FollowCameraList(nowListed, plug.Device);", source, StringComparison.Ordinal);
        Assert.Contains("!_streamMainRunning && StreamInput() is { } input && !StreamChain.CameraOnAir(input)", source, StringComparison.Ordinal);
        Assert.Contains("StreamRun(null, ct => PutCameraAsync(listed, ct));", source, StringComparison.Ordinal);
        Assert.Contains("_cameraListBefore = null;", source, StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Couldn't find the repo root (the folder with check.cmd) above " + AppContext.BaseDirectory);
    }
}
