using System.Runtime.InteropServices;

namespace HeatCaller.Tests;

/// <summary>
/// The wheel over each kind of control on a scrolling page, in a real
/// (hidden) window: the windows side of WheelRule (WheelPassThrough,
/// ControlSkins.cs), attached by the theme pass.
///
/// 30 Nov 2026, Asher: turning the wheel down the Stream page stopped at the
/// Camera: box, which changed camera instead. Before this every drop-down,
/// number box, slider, fader, list and table took the wheel from the page;
/// only many-line text boxes, one list and five drop-downs handed it back.
///
/// A hidden window cannot be given the keyboard, so "clicked into" is stood
/// in for by WheelPassThrough.FocusedForTests.
/// </summary>
public sealed class WheelScrollsThePageTests
{
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int Notch = 120;

    private static volatile string _now = "starting";

    private static void OnAPage(string what, Action<Panel> body, params Control[] parts)
    {
        var problems = StaThread.Run(() =>
        {
            _now = what;

            using var window = new QuietWindow { Size = new Size(500, 400) };

            var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            window.Controls.Add(page);

            foreach (var part in parts)
            {
                page.Controls.Add(part);
            }

            // Something far down, so the page scrolls.
            page.Controls.Add(new Panel { Bounds = new Rectangle(10, 1400, 10, 10) });

            // As a real page gets it, once built.
            AppTheme.ApplyRecursively(window);

            window.Show();
            StaThread.Settle();

            page.AutoScrollPosition = new Point(0, 200);
            StaThread.Settle();
            WheelPassThrough.ForgetLastScroll();

            var wrong = new List<string>();

            try
            {
                body(page);
            }
            catch (Xunit.Sdk.XunitException ex)
            {
                wrong.Add(ex.Message);
            }
            finally
            {
                WheelPassThrough.FocusedForTests = null;
            }

            return wrong;
        }, TimeSpan.FromMinutes(1), () => _now);

        Assert.True(problems.Count == 0, what + ":\n" + string.Join("\n", problems));
    }

    private static int At(ScrollableControl page) => page.VerticalScroll.Value;

    private static void ClickedInto(Control box) => WheelPassThrough.FocusedForTests = asked => ReferenceEquals(asked, box);

    // --- Drop-downs -----------------------------------------------------------

    [Fact]
    public void The_wheel_over_a_closed_drop_down_scrolls_the_page_and_leaves_the_choice_alone()
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(10, 300, 300, 24) };
        box.Items.AddRange(new object[] { "HP True Vision 5MP Camera", "Elgato Facecam 4K", "Logitech C920", "OBS Virtual Camera" });
        box.SelectedIndex = 1;

        OnAPage("A closed drop-down", page =>
        {
            var before = At(page);

            Wheel(box, -Notch);

            Assert.Equal(1, box.SelectedIndex);
            Assert.True(At(page) > before, $"wheel down left the page at {At(page)} (was {before})");

            // Clicked or not: a drop-down is changed by picking from its list.
            ClickedInto(box);
            WheelPassThrough.ForgetLastScroll();
            before = At(page);

            Wheel(box, Notch);

            Assert.Equal(1, box.SelectedIndex);
            Assert.True(At(page) < before, $"wheel up left the page at {At(page)} (was {before})");
        }, box);
    }

    [Fact]
    public void A_drop_down_you_can_type_in_does_not_change_on_the_wheel_either()
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Bounds = new Rectangle(10, 300, 300, 24) };
        box.Items.AddRange(new object[] { "Stock", "Modified", "Open" });
        box.SelectedIndex = 1;

        OnAPage("An editable drop-down", page =>
        {
            ClickedInto(box);

            var before = At(page);

            Wheel(box, -Notch);

            Assert.Equal(1, box.SelectedIndex);
            Assert.Equal("Modified", box.Text);
            Assert.True(At(page) > before, $"wheel down left the page at {At(page)} (was {before})");
        }, box);
    }

    // --- Numbers ---------------------------------------------------------------

    [Fact]
    public void The_wheel_changes_a_number_only_once_its_box_is_clicked_into()
    {
        var box = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 50, Bounds = new Rectangle(10, 300, 120, 24) };

        OnAPage("A number box", page =>
        {
            var before = At(page);

            Wheel(box, Notch);

            Assert.Equal(50m, box.Value);
            Assert.True(At(page) < before, $"not clicked: wheel up left the page at {At(page)} (was {before})");

            ClickedInto(box);
            WheelPassThrough.ForgetLastScroll();
            before = At(page);

            Wheel(box, Notch);

            Assert.True(box.Value > 50m, $"clicked: wheel up left the number at {box.Value}");
            Assert.Equal(before, At(page));
        }, box);
    }

    [Fact]
    public void A_number_clicked_into_earlier_does_not_take_the_wheel_as_it_slides_under_the_pointer()
    {
        var box = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 50, Bounds = new Rectangle(10, 500, 120, 24) };

        OnAPage("A scroll under way", page =>
        {
            ClickedInto(box);

            // How far one turn moves the page.
            var before = At(page);
            Wheel(page, -Notch, Centre(page));
            var step = At(page) - before;

            Assert.True(step > 0, "the page did not scroll");

            // The pointer rests where the box will be after one more turn.
            var centre = Centre(box);
            var pointer = new Point(centre.X, centre.Y - step);

            WheelPassThrough.ForgetLastScroll();
            Wheel(page, -Notch, pointer);

            Assert.True(Math.Abs(Centre(box).Y - pointer.Y) <= 2, "the box is not under the pointer");

            // The next turn lands on the box - and is still the page's.
            before = At(page);
            Wheel(box, -Notch, pointer);

            Assert.Equal(50m, box.Value);
            Assert.True(At(page) > before, $"the page stopped at {At(page)} (was {before})");

            // Once the scroll is over, the box is the pointer's again.
            WheelPassThrough.ForgetLastScroll();
            Wheel(box, -Notch);

            Assert.True(box.Value < 50m, $"after the scroll: wheel down left the number at {box.Value}");
        }, box);
    }

    // --- Over the part of a box that is a window of its own -------------------

    /// <summary>
    /// A number box's digits and a typed-in drop-down's text are windows of
    /// their own inside the box, and Windows gives the wheel to whichever
    /// window the pointer is over - so that is where a real turn arrives.
    /// </summary>
    [Fact]
    public void The_wheel_over_the_digits_of_a_number_box_follows_the_same_rule()
    {
        var box = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 50, Bounds = new Rectangle(10, 300, 120, 24) };

        OnAPage("A number box's digits", page =>
        {
            var digits = box.Controls.OfType<TextBoxBase>().First();
            var before = At(page);

            Wheel(digits.Handle, Notch, Centre(digits));

            Assert.Equal(50m, box.Value);
            Assert.True(At(page) < before, $"not clicked: wheel up left the page at {At(page)} (was {before})");

            ClickedInto(box);
            WheelPassThrough.ForgetLastScroll();
            before = At(page);

            Wheel(digits.Handle, Notch, Centre(digits));

            Assert.True(box.Value > 50m, $"clicked: wheel up left the number at {box.Value}");
            Assert.Equal(before, At(page));
        }, box);
    }

    [Fact]
    public void The_wheel_over_the_text_of_a_drop_down_you_can_type_in_scrolls_the_page()
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Bounds = new Rectangle(10, 300, 300, 24) };
        box.Items.AddRange(new object[] { "Stock", "Modified", "Open" });
        box.SelectedIndex = 1;

        OnAPage("An editable drop-down's text", page =>
        {
            var text = GetWindow(box.Handle, 5);

            Assert.True(text != IntPtr.Zero, "the drop-down has no text window of its own");

            ClickedInto(box);

            var before = At(page);

            Wheel(text, -Notch, Centre(box));

            Assert.Equal(1, box.SelectedIndex);
            Assert.Equal("Modified", box.Text);
            Assert.True(At(page) > before, $"wheel down left the page at {At(page)} (was {before})");
        }, box);
    }

    // --- The app's own sliders and faders -------------------------------------

    [Fact]
    public void The_wheel_moves_a_slider_only_once_it_is_clicked_and_then_the_page_stays_put()
    {
        var slider = new SliderControl { Minimum = 0, Maximum = 100, Value = 50, Bounds = new Rectangle(10, 300, 200, 32) };

        OnAPage("A slider", page =>
        {
            var before = At(page);

            Wheel(slider, Notch);

            Assert.Equal(50, slider.Value);
            Assert.True(At(page) < before, $"not clicked: wheel up left the page at {At(page)} (was {before})");

            ClickedInto(slider);
            WheelPassThrough.ForgetLastScroll();
            before = At(page);

            Wheel(slider, Notch);

            Assert.Equal(51, slider.Value);
            Assert.Equal(before, At(page));
        }, slider);
    }

    [Fact]
    public void The_wheel_moves_a_fader_only_once_it_is_clicked_and_then_the_page_stays_put()
    {
        var fader = new FaderControl { Percent = 50, Bounds = new Rectangle(10, 250, 48, 200) };

        OnAPage("A fader", page =>
        {
            var before = At(page);

            Wheel(fader, Notch);

            Assert.Equal(50, fader.Percent);
            Assert.True(At(page) < before, $"not clicked: wheel up left the page at {At(page)} (was {before})");

            ClickedInto(fader);
            WheelPassThrough.ForgetLastScroll();
            before = At(page);

            Wheel(fader, Notch);

            Assert.Equal(51, fader.Percent);
            Assert.Equal(before, At(page));
        }, fader);
    }

    // --- Lists and tables ------------------------------------------------------

    [Fact]
    public void The_wheel_goes_past_a_list_until_it_is_clicked_into()
    {
        var list = new ListBox { IntegralHeight = false, Bounds = new Rectangle(10, 300, 300, 100) };
        list.Items.AddRange(Enumerable.Range(1, 60).Select(i => (object)$"Backup {i}").ToArray());

        OnAPage("A list", page =>
        {
            var before = At(page);

            Wheel(list, -Notch);

            Assert.Equal(0, list.TopIndex);
            Assert.True(At(page) > before, $"not clicked: wheel down left the page at {At(page)} (was {before})");

            ClickedInto(list);
            WheelPassThrough.ForgetLastScroll();
            before = At(page);

            Wheel(list, -Notch);

            Assert.True(list.TopIndex > 0, "clicked: wheel down did not scroll the list");
            Assert.Equal(before, At(page));
        }, list);
    }

    [Fact]
    public void The_wheel_goes_past_a_table_until_it_is_clicked_into_or_the_page_has_reached_its_end()
    {
        var grid = new DataGridView
        {
            AllowUserToAddRows = false,
            RowHeadersVisible = false,
            Bounds = new Rectangle(10, 300, 400, 150),
        };

        grid.Columns.Add("Driver", "Driver");

        for (var i = 1; i <= 60; i++)
        {
            grid.Rows.Add($"Driver {i}");
        }

        OnAPage("A table", page =>
        {
            var before = At(page);

            Wheel(grid, -Notch);

            Assert.Equal(0, grid.FirstDisplayedScrollingRowIndex);
            Assert.True(At(page) > before, $"not clicked: wheel down left the page at {At(page)} (was {before})");

            ClickedInto(grid);
            WheelPassThrough.ForgetLastScroll();
            before = At(page);

            Wheel(grid, -Notch);

            var scrolledTo = grid.FirstDisplayedScrollingRowIndex;

            Assert.True(scrolledTo > 0, "clicked: wheel down did not scroll the table");
            Assert.Equal(before, At(page));

            // Not clicked, but the page is at its bottom and the table is
            // not: there is nothing else the turn could be for.
            WheelPassThrough.FocusedForTests = null;
            page.AutoScrollPosition = new Point(0, 100_000);
            StaThread.Settle();

            var jumpedTo = At(page);

            // The last of the way by the wheel, as a hand would.
            for (var i = 0; i < 20 && WheelPassThrough.CanScroll(page, up: false); i++)
            {
                Wheel(page, -Notch, Centre(page));
            }

            Assert.False(WheelPassThrough.CanScroll(page, up: false), $"the page never reached its bottom (jumped to {jumpedTo}, now {At(page)})");
            Assert.Equal(scrolledTo, grid.FirstDisplayedScrollingRowIndex);

            WheelPassThrough.ForgetLastScroll();
            before = At(page);

            Wheel(grid, -Notch);

            Assert.True(grid.FirstDisplayedScrollingRowIndex > scrolledTo, $"page at its end ({before}, jumped to {jumpedTo}): wheel down did not scroll the table");
            Assert.Equal(before, At(page));
        }, grid);
    }

    // --- A scrolling panel inside the page ------------------------------------

    [Fact]
    public void A_scrolling_panel_inside_the_page_hands_the_wheel_on_at_its_own_bottom()
    {
        var inner = new Panel { AutoScroll = true, Bounds = new Rectangle(10, 300, 300, 150) };
        inner.Controls.Add(new Label { Text = "Rows", Bounds = new Rectangle(0, 0, 100, 600) });

        OnAPage("A panel inside the page", page =>
        {
            var before = At(page);

            Wheel(inner, -Notch);

            Assert.True(At(inner) > 0, "the panel did not scroll itself");
            Assert.Equal(before, At(page));

            // To its bottom, a turn at a time as a hand would.
            for (var i = 0; i < 12 && WheelPassThrough.CanScroll(inner, up: false); i++)
            {
                Wheel(inner, -Notch);
            }

            Assert.False(WheelPassThrough.CanScroll(inner, up: false), "the panel never reached its bottom");
            Assert.Equal(before, At(page));

            Wheel(inner, -Notch);

            Assert.True(At(page) > before, $"at the panel's bottom the page stopped at {At(page)} (was {before})");
        }, inner);
    }

    // --- No scrolling page -----------------------------------------------------

    [Fact]
    public void With_no_page_to_scroll_a_drop_down_and_an_unclicked_number_still_do_not_change()
    {
        var problems = StaThread.Run(() =>
        {
            _now = "No scrolling page";

            using var window = new QuietWindow { Size = new Size(500, 400) };

            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(10, 20, 300, 24) };
            box.Items.AddRange(new object[] { "One", "Two", "Three" });
            box.SelectedIndex = 1;

            var number = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 50, Bounds = new Rectangle(10, 80, 120, 24) };

            window.Controls.Add(box);
            window.Controls.Add(number);
            AppTheme.ApplyRecursively(window);
            window.Show();
            StaThread.Settle();

            var wrong = new List<string>();

            Wheel(box, -Notch);
            Wheel(number, -Notch);

            if (box.SelectedIndex != 1)
            {
                wrong.Add($"the drop-down moved to {box.SelectedIndex}");
            }

            if (number.Value != 50m)
            {
                wrong.Add($"the number moved to {number.Value}");
            }

            return wrong;
        }, TimeSpan.FromMinutes(1), () => _now);

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    // --- The theme pass reaches every kind ------------------------------------

    [Fact]
    public void The_theme_pass_gives_the_rule_to_every_kind_of_control_that_takes_the_wheel()
    {
        var missed = StaThread.Run(() =>
        {
            _now = "The theme pass";

            using var window = new QuietWindow { Size = new Size(500, 400) };

            var parts = new Control[]
            {
                new ComboBox(), new NumericUpDown(), new TrackBar(), new DateTimePicker(), new ListBox(), new CheckedListBox(),
                new DataGridView(), new TextBox { Multiline = true }, new RichTextBox(),
                new SliderControl(), new FaderControl(), new TimePicker(),
            };

            var holder = new Panel { Dock = DockStyle.Fill };
            holder.Controls.AddRange(parts);
            window.Controls.Add(holder);

            AppTheme.ApplyRecursively(window);

            return parts.Where(part => !WheelPassThrough.IsAttached(part)).Select(part => part.GetType().Name).ToList();
        }, TimeSpan.FromMinutes(1), () => _now);

        Assert.True(missed.Count == 0, "Left taking the wheel from the page: " + string.Join(", ", missed));
    }

    [Fact]
    public void The_layout_check_names_a_control_added_after_the_theme_pass()
    {
        var found = StaThread.Run(() =>
        {
            _now = "The layout check";

            using var window = new QuietWindow { Size = new Size(500, 400) };

            var page = new Panel { Dock = DockStyle.Fill };
            window.Controls.Add(page);
            page.Controls.Add(new ComboBox { Name = "themed", Bounds = new Rectangle(10, 10, 200, 24) });

            AppTheme.ApplyRecursively(window);

            page.Controls.Add(new ComboBox { Name = "late", Bounds = new Rectangle(10, 60, 200, 24) });

            window.Show();
            StaThread.Settle();

            return LayoutAudit.Check(page, "Page", StaThread.Settle)
                .Where(finding => finding.Kind == LayoutAudit.TakesTheWheel)
                .Select(finding => finding.Detail)
                .ToList();
        }, TimeSpan.FromMinutes(1), () => _now);

        Assert.Single(found);
        Assert.Contains("late", found[0]);
    }

    // --- Turning the wheel -----------------------------------------------------

    private static Point Centre(Control box) => box.PointToScreen(new Point(box.Width / 2, box.Height / 2));

    private static void Wheel(Control box, int delta) => Wheel(box, delta, Centre(box));

    private static void Wheel(Control box, int delta, Point screen) => Wheel(box.Handle, delta, screen);

    private static void Wheel(IntPtr window, int delta, Point screen)
    {
        var wParam = (IntPtr)(delta << 16);
        var lParam = (IntPtr)((screen.Y << 16) | (screen.X & 0xFFFF));

        SendMessage(window, WM_MOUSEWHEEL, wParam, lParam);
        StaThread.Settle();
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint what);

    private sealed class QuietWindow : Form
    {
        public QuietWindow()
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-20000, -20000);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            Opacity = 0d;
            Font = AppTheme.BodyFont;
            BackColor = AppTheme.Background;
        }

        protected override bool ShowWithoutActivation => true;
    }
}
