using System.Reflection;

namespace HeatCaller.Tests;

/// <summary>
/// The closing checklist's Close Day line closes the day (6 Dec 2026, Asher:
/// "ticking off the closing checklist and then Close doesn't look like it
/// closes the night"). A hand tick on that line used to be saved like any
/// other, so a director who ticked every line saw "All wrapped up - lights
/// out." in green, pressed Close, and left the race day open. Now only a
/// closed day counts, and the line's box and button close it.
/// </summary>
public sealed class CloseNightClosesTheDayTests
{
    private static readonly DateTime LastRace = new(2026, 12, 5, 21, 30, 0, DateTimeKind.Utc);

    /// <summary>Everything else done; only the day still open, or not.</summary>
    private static NightClose.Facts Facts(bool open) =>
        new(Array.Empty<string>(), null, null, LastRace.AddMinutes(5), open);

    private static readonly HashSet<string> EverythingTicked =
        new(StringComparer.OrdinalIgnoreCase) { "closeday", "own:Lock the clubhouse" };

    [Fact]
    public void A_hand_tick_on_Close_Day_does_not_count_while_the_day_is_open()
    {
        var items = CloseNightChecklist.Build(Facts(open: true), LastRace, new[] { "Lock the clubhouse" }, EverythingTicked);
        var closeDay = items.Single(i => i.Kind == CloseNightKind.CloseDay);

        Assert.False(closeDay.Ticked);
        Assert.False(closeDay.Done);
        Assert.Equal("Close Day", closeDay.Words);
        Assert.Equal(" Before lights out: Close Day.", CloseNightChecklist.Note(items));
    }

    [Fact]
    public void A_closed_day_is_seen_done()
    {
        var items = CloseNightChecklist.Build(Facts(open: false), LastRace, null, new HashSet<string>());
        var closeDay = items.Single(i => i.Kind == CloseNightKind.CloseDay);

        Assert.True(closeDay.SeenDone);
        Assert.Equal("The race day is closed", closeDay.Words);
        Assert.Equal(" All wrapped up - lights out.", CloseNightChecklist.Note(items));
    }

    [Fact]
    public void The_lines_button_closes_the_day_rather_than_going_to_Setup()
    {
        Assert.Equal("Close Day", CloseNightForm.GoCaption(CloseNightKind.CloseDay));
    }

    [Fact]
    public void Everything_ticked_but_the_day_open_is_not_wrapped_up()
    {
        var (headline, _, _, _) = Window(open: true, tickKey: null);

        Assert.Equal("Before lights out: 1 thing to do", headline);
    }

    [Fact]
    public void Ticking_the_Close_Day_box_closes_the_day_and_saves_no_tick()
    {
        var (_, goes, ticks, boxAfter) = Window(open: true, tickKey: "closeday");

        Assert.Equal(new[] { CloseNightKind.CloseDay }, goes);
        Assert.Empty(ticks);

        // Not closed here (the test's go does nothing, as a No would): the box goes back off.
        Assert.False(boxAfter);
    }

    [Fact]
    public void Ticking_any_other_line_still_saves_a_hand_tick()
    {
        var (_, goes, ticks, boxAfter) = Window(open: true, tickKey: "own:Lock the clubhouse");

        Assert.Empty(goes);
        Assert.Equal(new[] { ("own:Lock the clubhouse", true) }, ticks);
        Assert.True(boxAfter);
    }

    /// <summary>
    /// Opens the window on a list with everything done but the day, ticks
    /// the box for <paramref name="tickKey"/> if given, and says what the
    /// headline read, what was asked of the app, and whether the box stayed ticked.
    /// </summary>
    private static (string Headline, List<CloseNightKind> Goes, List<(string, bool)> Ticks, bool BoxAfter) Window(bool open, string? tickKey) =>
        StaThread.Run(() =>
        {
            var goes = new List<CloseNightKind>();
            var ticks = new List<(string, bool)>();

            using var form = new CloseNightForm(
                () => CloseNightChecklist.Build(Facts(open), LastRace, new[] { "Lock the clubhouse" }, EverythingTicked),
                (key, on) => ticks.Add((key, on)),
                kind => goes.Add(kind),
                () => new List<string> { "Lock the clubhouse" },
                _ => { });

            var headline = ((Label)Field(form, "_lblHeadline")).Text;
            var boxAfter = false;

            if (tickKey is not null)
            {
                var rows = (TableLayoutPanel)Field(form, "_rows");
                var box = rows.Controls.OfType<CheckBox>().Single(c => Equals(c.Tag, tickKey));

                // The own line was ticked already; untick it first so the tick below is a change.
                if (box.Checked)
                {
                    box.Checked = false;
                    ticks.Clear();
                }

                box.Checked = true;
                boxAfter = box.Checked;
            }

            return (headline, goes, ticks, boxAfter);
        }, TimeSpan.FromSeconds(30), () => "opening Close the Night");

    private static object Field(CloseNightForm form, string name) =>
        typeof(CloseNightForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
}
