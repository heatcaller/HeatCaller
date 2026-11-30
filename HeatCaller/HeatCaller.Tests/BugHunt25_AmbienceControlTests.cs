using System.Reflection;
using System.Windows.Forms;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #48 (29 Nov 2026), the Ambience page's Preview. Preview
/// between races, then the sidebar's Mute and Unmute: the mute stops the
/// crowd, the page forgets its preview (bug hunt 24), and the unmute starts
/// the crowd again with the button saying "Preview" and nothing owning it.
/// Preview then Stop Preview left it playing - no button on the page stopped
/// it. A crowd that comes back untouched is still the preview's to stop.
/// </summary>
public sealed class BugHunt25_AmbienceControlTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    private static object? Call(object owner, string name, params object?[] args)
    {
        var method = owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
                     ?? throw new MissingMethodException(owner.GetType().Name, name);

        try
        {
            return method.Invoke(owner, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }

    private static FieldInfo FieldOf(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(owner.GetType().Name, name);

    /// <summary>Marks the page as previewing a crowd it started itself, as Preview pressed with nothing playing leaves it.</summary>
    private static void PreviewStartedByThePage(AmbienceControl page)
    {
        FieldOf(page, "_pagePreviewing").SetValue(page, true);
        FieldOf(page, "_pagePreviewStartedAmbience").SetValue(page, true);
    }

    /// <summary>One tick of the page's monitor timer, as the window's message loop would give it.</summary>
    private static void Tick(AmbienceControl page)
    {
        var timer = (System.Windows.Forms.Timer)FieldOf(page, "_monitorTimer").GetValue(page)!;
        var onTick = typeof(System.Windows.Forms.Timer).GetMethod("OnTick", BindingFlags.Instance | BindingFlags.NonPublic)
                     ?? throw new MissingMethodException(nameof(System.Windows.Forms.Timer), "OnTick");
        onTick.Invoke(timer, new object[] { EventArgs.Empty });
    }

    [Theory]
    // Nothing playing: the press starts the crowd, so it is the preview's.
    [InlineData(false, false, 5, 5, true)]
    // Somebody else's crowd is playing: not the preview's to stop.
    [InlineData(true, false, 5, 5, false)]
    // The preview's own crowd, stopped from outside and back with no mood asked since (mute, then unmute).
    [InlineData(true, true, 5, 5, true)]
    // Back, but something has asked it for a mood since - a race has it now.
    [InlineData(true, true, 6, 5, false)]
    public void The_preview_owns_a_crowd_it_starts_or_its_own_come_back_untouched(bool running, bool forgotten, int moodsNow, int moodsThen, bool owns)
    {
        Assert.Equal(owns, AmbienceControl.PreviewOwnsTheCrowd(running, forgotten, moodsNow, moodsThen));
    }

    [Fact]
    public void Preview_then_mute_and_unmute_leaves_a_crowd_the_button_can_stop()
    {
        var store = AmbienceStore.Load();

        var (afterFirstPress, runningAfterStop, text) = StaThread.Run(() =>
        {
            using var crowd = new AmbienceService();
            using var page = new AmbienceControl(store, crowd, new UndoService());
            var button = (Button)FieldOf(page, "_btnPreview").GetValue(page)!;

            // Preview pressed between races: running with no bed, as
            // BugHunt24_AmbienceControlTests does.
            FieldOf(crowd, "_running").SetValue(crowd, true);
            PreviewStartedByThePage(page);
            button.Text = "Stop Preview";

            // The sidebar's mute stops the crowd; the page's timer ticks.
            FieldOf(crowd, "_running").SetValue(crowd, false);
            Tick(page);

            // The unmute starts it again, asking for no mood.
            FieldOf(crowd, "_running").SetValue(crowd, true);

            // The button says Preview; pressing it takes the crowd back...
            Call(page, "TogglePreview", button);
            var first = button.Text;

            // ...and Stop Preview stops it. It used to play on.
            Call(page, "TogglePreview", button);
            var running = crowd.IsRunning;

            FieldOf(crowd, "_running").SetValue(crowd, false);
            return (first, running, button.Text);
        }, TimeSpan.FromSeconds(30), () => "previewing, muting and unmuting");

        Assert.Equal("Stop Preview", afterFirstPress);
        Assert.False(runningAfterStop);
        Assert.Equal("Preview", text);
    }

    [Fact]
    public void A_crowd_a_race_took_over_after_the_mute_is_not_the_previews_to_stop()
    {
        var store = AmbienceStore.Load();

        var runningAfterStop = StaThread.Run(() =>
        {
            using var crowd = new AmbienceService();
            using var page = new AmbienceControl(store, crowd, new UndoService());
            var button = (Button)FieldOf(page, "_btnPreview").GetValue(page)!;

            FieldOf(crowd, "_running").SetValue(crowd, true);
            PreviewStartedByThePage(page);

            FieldOf(crowd, "_running").SetValue(crowd, false);
            Tick(page);

            // A race is staged and its session takes the crowd as its own.
            FieldOf(crowd, "_running").SetValue(crowd, true);
            page.SessionAdoptedAmbience();

            // Preview, then Stop Preview, mid-race.
            Call(page, "TogglePreview", button);
            Call(page, "TogglePreview", button);
            var running = crowd.IsRunning;

            FieldOf(crowd, "_running").SetValue(crowd, false);
            return running;
        }, TimeSpan.FromSeconds(30), () => "previewing over a race's crowd");

        // The race's crowd plays on.
        Assert.True(runningAfterStop);
    }

    [Fact]
    public void A_crowd_the_page_itself_stopped_is_not_remembered()
    {
        var source = File.ReadAllText(SourcePath("AmbienceControl.cs")).Replace("\r\n", "\n");

        // Only the timer - which is what notices the mute's stop - remembers the crowd.
        Assert.Equal(1, source.Split("ForgetPreviewIfCrowdStopped(stoppedFromOutside: true);").Length - 1);
        Assert.Contains("_forgottenPreviewsCrowd = stoppedFromOutside && startedByThePage;", source, StringComparison.Ordinal);
    }

    private static string SourcePath(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", file);
    }
}
