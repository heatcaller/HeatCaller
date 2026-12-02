using System.Reflection;
using System.Windows.Forms;

namespace HeatCaller.Tests;

/// <summary>
/// The filling Go live button stays up to the end of Go live (1 Dec 2026,
/// Asher: "the moving go live button isn't visible through the whole
/// thing. It disappeared.").
///
/// Go live's last steps start OBS streaming, which makes the page live and
/// the main button Stop. The filling button was never shown in place of
/// Stop, nor in the wait on YouTube after the work, so it vanished at about
/// 80% and Stop took its place. Now it stays until YouTube shows the
/// stream, with Stop and Be right back beside it once live.
/// </summary>
public sealed class StreamGoingButtonTests
{
    private sealed record Frame(string At, bool Going, bool Main, string MainText, bool Stop, bool BeRightBack);

    /// <summary>The page in a real window, walked through Go live, with what is really on screen at each step.</summary>
    private static List<Frame> WalkGoLive()
    {
        var obs = StreamChain.ObsState.Connected;
        var broadcast = "ready";
        var frames = new List<Frame>();
        Exception? failed = null;

        var thread = new Thread(() =>
        {
            try
            {
                var now = DateTime.UtcNow.AddMinutes(5);
                using var form = new Form { Width = 1400, Height = 900, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) };
                var page = new StreamPageControl { Dock = DockStyle.Fill };
                page.InputSource = () => new StreamChain.Input
                {
                    NowUtc = now,
                    VideoOn = true,
                    Obs = obs,
                    ObsHost = "localhost",
                    ObsOnThisPc = true,
                    ObsRunningHere = true,
                    ObsInstalledHere = true,
                    ObsVersion = "32.0.2",
                    ObsSetUp = true,
                    CameraName = "Elgato Facecam 4K",
                    WebServerRunning = true,
                    StreamMixOn = true,
                    SignedInToYouTube = true,
                    PublishingOn = true,
                    BroadcastState = broadcast,
                };
                page.FactsSource = () => new StreamPageControl.PageFacts
                {
                    Graphics = new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16),
                    SavedSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList(),
                    YouTubeChosen = true,
                    Tested = true,
                };

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new Label { Text = row.ToString() });
                }

                page.HostGraphics(new Label());
                page.HostCamera(new Panel(), new Label());
                form.Controls.Add(page);
                page.Finish();
                form.Show();
                page.UtcNow = () => now;
                page.MotionOn = () => true;

                var going = (Control)typeof(StreamPageControl).GetField("_going", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(page)!;
                var main = (Control)typeof(StreamPageControl).GetField("_main", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(page)!;

                void Look(string at)
                {
                    page.Redraw();
                    page.Animate();
                    Application.DoEvents();
                    frames.Add(new Frame(at, going.Visible, main.Visible, main.Text, page.StopButton.Visible, page.BeRightBackButton.Visible));
                }

                Look("before");
                page.MainRunning = true;
                page.RunStarted(StreamPageLayout.LongRun.GoLive);
                var plan = new[] { StreamRun.Id.Internet, StreamRun.Id.StartObs, StreamRun.Id.YouTubeStream, StreamRun.Id.KeyIntoObs, StreamRun.Id.Broadcast, StreamRun.Id.ObsSends, StreamRun.Id.YouTubeShows };
                page.RunPlan(plan);

                foreach (var id in plan[..^1])
                {
                    page.RunReport(new StreamRun.Report(id, StreamRun.State.Running));
                    now = now.AddSeconds(2);
                    Look(id.ToString());
                    page.RunReport(new StreamRun.Report(id, StreamRun.State.Done));
                }

                obs = StreamChain.ObsState.Streaming;
                now = now.AddSeconds(1);
                Look("OBS streaming");

                page.RunReport(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running));
                now = now.AddSeconds(2);
                Look("YouTube shows");

                page.MainRunning = false;
                page.RunEnded();
                now = now.AddSeconds(1);
                Look("waiting on YouTube");

                broadcast = "live";
                now = now.AddSeconds(3);
                Look("YouTube live");
                form.Close();
            }
            catch (Exception ex)
            {
                failed = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failed is not null)
        {
            throw new Xunit.Sdk.XunitException(failed.ToString());
        }

        return frames;
    }

    [Fact]
    public void The_filling_button_shows_from_the_press_until_YouTube_shows_the_stream()
    {
        var frames = WalkGoLive();

        Assert.False(frames[0].Going);
        Assert.True(frames[0].Main);

        // Every step of the run, the live ones and the wait on YouTube among them.
        foreach (var f in frames.Skip(1).SkipLast(1))
        {
            Assert.True(f.Going, $"The filling button was gone at '{f.At}'.");
            Assert.False(f.Main, $"The main button showed beside the filling one at '{f.At}'.");
        }

        // Done: the main button is back, as Stop, and the filling one is gone.
        var last = frames[^1];
        Assert.False(last.Going);
        Assert.True(last.Main);
        Assert.Equal("Stop", last.MainText);
    }

    [Fact]
    public void Once_live_mid_run_Stop_and_Be_right_back_stay_reachable_beside_it()
    {
        foreach (var f in WalkGoLive().Where(f => f.At is "OBS streaming" or "YouTube shows" or "waiting on YouTube"))
        {
            Assert.True(f.Stop, $"No Stop at '{f.At}'.");
            Assert.True(f.BeRightBack, $"No Be right back at '{f.At}'.");
        }
    }

    [Fact]
    public void The_rules_say_so()
    {
        Assert.True(StreamPageLayout.GoingShown(working: true, tail: false));
        Assert.True(StreamPageLayout.GoingShown(working: false, tail: true));
        Assert.False(StreamPageLayout.GoingShown(working: false, tail: false));

        // Live with Stop as the main button: the small Stop shows only while the filling button covers it.
        Assert.False(StreamPageLayout.StopShown(live: true, yesterdaysStillLive: false, StreamPageLayout.MainAction.Stop));
        Assert.True(StreamPageLayout.StopShown(live: true, yesterdaysStillLive: false, StreamPageLayout.MainAction.Stop, going: true));
        Assert.False(StreamPageLayout.StopShown(live: false, yesterdaysStillLive: false, StreamPageLayout.MainAction.GoLive, going: true));
    }
}
