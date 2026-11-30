using System.Runtime.InteropServices;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026), a long drop-down's own list (ComboListPopup):
///
/// #11 - the rows were counted from the larger of the room below and above
/// the box, but the list always opened below, so on a box low on the screen
/// it was slid up over its own box and the pointer; and letting go of the
/// button over a row picked it wherever the press had been, so the release
/// of the click that opened the list picked a row.
///
/// #38 - the open list is a copy of the choices, but a pick was applied by
/// row number to the choices as they were when it closed, so a refill while
/// it was open (Race Control's Round list, as a race is filed) picked a
/// different choice from the one clicked.
/// </summary>
public sealed class BugHunt25_ComboListPopupTests
{
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;

    // ------------------------------------------------------------ #11: where it opens

    [Fact]
    public void A_long_list_low_on_the_screen_opens_above_its_box_with_no_more_rows_than_fit_there()
    {
        // A 1366x768 laptop: a box with 280 px under it and 420 px over it, 26 px rows, 31 voices.
        var (rows, above) = ComboListPopup.Placement(choices: 31, roomBelow: 280, roomAbove: 420, rowHeight: 26);

        Assert.True(above);
        Assert.Equal(15, rows);
        Assert.True(rows * 26 <= 420 - 8, "the list fits in the room above its box");
    }

    [Fact]
    public void A_list_that_fits_below_opens_below()
    {
        Assert.Equal((10, false), ComboListPopup.Placement(choices: 10, roomBelow: 280, roomAbove: 420, rowHeight: 26));
        Assert.Equal((ComboListPopup.MostRows, false), ComboListPopup.Placement(choices: 31, roomBelow: 700, roomAbove: 40, rowHeight: 26));
    }

    [Fact]
    public void A_long_list_with_more_room_below_opens_below_with_the_rows_that_fit_there()
    {
        var (rows, above) = ComboListPopup.Placement(choices: 31, roomBelow: 420, roomAbove: 280, rowHeight: 26);

        Assert.False(above);
        Assert.Equal(15, rows);
    }

    [Fact]
    public void The_rows_are_never_counted_from_the_side_the_list_does_not_open_on()
    {
        // The fault: 16 rows (the room above) shown below, in room for 10.
        for (var below = 0; below <= 900; below += 37)
        {
            for (var over = 0; over <= 900; over += 41)
            {
                var (rows, above) = ComboListPopup.Placement(31, below, over, 26);
                var room = above ? over : below;

                Assert.True(rows >= 1 && rows <= ComboListPopup.MostRows);
                Assert.True(rows <= 3 || rows * 26 <= room - 8, $"{rows} rows in {room} px (below {below}, above {over})");
            }
        }
    }

    private static (Form Form, ComboBox Combo) Window(int choices, Point at)
    {
        var form = new Form { StartPosition = FormStartPosition.Manual, Location = at, Size = new Size(400, 120), ShowInTaskbar = false };
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(10, 10), Width = 250 };

        for (var i = 0; i < choices; i++)
        {
            combo.Items.Add("Heat " + i);
        }

        combo.SelectedIndex = 2;
        form.Controls.Add(combo);
        AppTheme.ApplyRecursively(form);
        form.Show();
        StaThread.Settle();
        return (form, combo);
    }

    [Fact]
    public void A_long_list_on_a_box_near_the_bottom_of_the_screen_does_not_cover_its_own_box()
    {
        var seen = StaThread.Run(() =>
        {
            var screen = Screen.PrimaryScreen!.WorkingArea;
            var (form, combo) = Window(31, new Point(screen.Left + 200, screen.Bottom - 130));

            using (form)
            {
                combo.DroppedDown = true;
                StaThread.Settle();

                var list = ComboListPopup.OpenList(combo)!;
                var box = combo.RectangleToScreen(combo.ClientRectangle);
                var rows = list.RectangleToScreen(list.ClientRectangle);
                var open = ComboListPopup.IsOpen(combo);

                ComboListPopup.Close(combo);
                StaThread.Settle();

                return (open, box, rows);
            }
        }, TimeSpan.FromSeconds(60), () => "a long drop-down list low on the screen");

        Assert.True(seen.open);
        Assert.False(seen.rows.IntersectsWith(seen.box), $"the list {seen.rows} lies over its box {seen.box}");
        Assert.True(seen.rows.Bottom <= seen.box.Top, "it opened above the box");
    }

    // ------------------------------------------------------------ #11: the click that opened it

    [Fact]
    public void Letting_go_of_the_button_over_a_row_picks_nothing_unless_the_press_was_on_the_list()
    {
        var seen = StaThread.Run(() =>
        {
            var (form, combo) = Window(31, new Point(200, 200));

            using (form)
            {
                var committed = 0;
                combo.SelectionChangeCommitted += (_, _) => committed++;

                combo.DroppedDown = true;
                StaThread.Settle();

                var list = ComboListPopup.OpenList(combo)!;
                var row = list.GetItemRectangle(list.TopIndex + 1);
                var lParam = (IntPtr)(((row.Top + row.Height / 2) << 16) | (row.Left + 5));

                // The release of the click on the box that opened the list,
                // landing on a row: no press on the list came before it.
                SendMessage(list.Handle, WM_MOUSEMOVE, IntPtr.Zero, lParam);
                SendMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, lParam);
                StaThread.Settle();

                var afterRelease = (combo.SelectedIndex, committed, open: ComboListPopup.IsOpen(combo));

                // A whole click on the row still picks it.
                var rowIndex = list.TopIndex + 1;
                SendMessage(list.Handle, WM_LBUTTONDOWN, (IntPtr)1, lParam);
                SendMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, lParam);
                StaThread.Settle();

                return (afterRelease, rowIndex, clicked: combo.SelectedIndex, committed, open: ComboListPopup.IsOpen(combo));
            }
        }, TimeSpan.FromSeconds(60), () => "a release with no press");

        Assert.Equal((2, 0, true), seen.afterRelease);
        Assert.Equal(seen.rowIndex, seen.clicked);
        Assert.Equal(1, seen.committed);
        Assert.False(seen.open);
    }

    // ------------------------------------------------------------ #38: a refill while it is open

    [Fact]
    public void A_pick_holds_only_while_its_row_is_still_that_choice()
    {
        static string? Text(object? item) => item?.ToString();

        var shown = new object[] { "Heat 1", "Heat 2", "Heat 3" };

        Assert.True(ComboListPopup.PickStillTrue(shown, new object[] { "Heat 1", "Heat 2", "Heat 3" }, 1, Text));

        // Heat 1 was filed and dropped off the list: row 1 is Heat 3 now.
        Assert.False(ComboListPopup.PickStillTrue(shown, new object[] { "Heat 2", "Heat 3" }, 1, Text));
        Assert.False(ComboListPopup.PickStillTrue(shown, new object[] { "Heat 2", "Heat 3" }, 2, Text));
        Assert.False(ComboListPopup.PickStillTrue(shown, Array.Empty<object>(), 0, Text));
        Assert.False(ComboListPopup.PickStillTrue(shown, shown, -1, Text));

        // A list filled again with new choices that read the same is the same list to whoever clicked.
        Assert.True(ComboListPopup.PickStillTrue(
            new object[] { new Version(1, 0), new Version(2, 0) }, new object[] { new Version(1, 0), new Version(2, 0) }, 1, Text));
        Assert.True(ComboListPopup.PickStillTrue(new object[] { new Named("A") }, new object[] { new Named("A") }, 0, Text));
    }

    private sealed class Named(string name)
    {
        public override string ToString() => name;
    }

    [Fact]
    public void A_click_on_a_row_after_the_choices_were_refilled_does_not_pick_a_different_choice()
    {
        var seen = StaThread.Run(() =>
        {
            var (form, combo) = Window(31, new Point(200, 200));

            using (form)
            {
                var committed = 0;
                combo.SelectionChangeCommitted += (_, _) => committed++;

                combo.DroppedDown = true;
                StaThread.Settle();

                var list = ComboListPopup.OpenList(combo)!;
                var rowIndex = list.TopIndex + 3;
                var clickedText = (string)list.Items[rowIndex];

                // The race on track is filed: its heat drops off the list
                // and every row moves up one, as RefreshActiveRoundCombo does.
                var was = (string)combo.SelectedItem!;
                combo.Items.RemoveAt(0);
                combo.SelectedItem = was;
                var before = combo.SelectedIndex;

                var row = list.GetItemRectangle(rowIndex);
                var lParam = (IntPtr)(((row.Top + row.Height / 2) << 16) | (row.Left + 5));
                SendMessage(list.Handle, WM_LBUTTONDOWN, (IntPtr)1, lParam);
                SendMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, lParam);
                StaThread.Settle();

                return (clickedText, was, now: (string)combo.SelectedItem!, moved: combo.SelectedIndex != before, committed, open: ComboListPopup.IsOpen(combo));
            }
        }, TimeSpan.FromSeconds(60), () => "a refill while the list is open");

        Assert.NotEqual(seen.clickedText, seen.was);
        Assert.Equal(seen.was, seen.now);
        Assert.False(seen.moved, "the box picked a row by its number in a list that had changed");
        Assert.Equal(0, seen.committed);
        Assert.False(seen.open);
    }
}
