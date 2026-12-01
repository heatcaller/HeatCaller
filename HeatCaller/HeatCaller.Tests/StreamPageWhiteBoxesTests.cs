namespace HeatCaller.Tests;

/// <summary>
/// The Stream page, 29 Nov 2026 (Asher: "fix the white", then "move the
/// notice to the top"): OBS's Advanced showed white boxes with pale words
/// on them, because its card was made before the window loaded the club's
/// look; and the streamed-event notice sat under the last row.
/// </summary>
public class StreamPageWhiteBoxesTests
{
    private string _now = "starting";

    [Fact]
    public void A_card_made_before_the_look_loads_takes_the_look_when_it_goes_on_screen()
    {
        var problems = StaThread.Run(() =>
        {
            var found = new List<string>();

            try
            {
                // Made as a window's field is: before the window picks the look.
                AppTheme.UseLook(Looks.FamilyBase(Look.FamilyLight));
                var early = new Section { Padding = Padding.Empty };
                var fields = new FieldGrid();
                fields.AddRow("Server IP:", new TextBox());
                early.Add(fields);
                var ownColour = new Section { BackColor = Color.Black };

                _now = "the dark look";
                AppTheme.UseLook(Looks.All.First(l => l.Family == Look.FamilySynthwave));

                using var window = new Form
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-20000, -20000),
                    FormBorderStyle = FormBorderStyle.None,
                    ShowInTaskbar = false,
                    Opacity = 0d,
                    BackColor = AppTheme.Background,
                    ClientSize = new Size(600, 300),
                };
                var card = new Section();
                card.Add(early);
                window.Controls.Add(card);
                window.Controls.Add(ownColour);
                window.Show();
                StaThread.Settle();

                if (early.BackColor.ToArgb() != AppTheme.Surface.ToArgb())
                {
                    found.Add($"the early card is {early.BackColor}, not the look's {AppTheme.Surface}");
                }

                if (fields.BackColor.ToArgb() != AppTheme.Surface.ToArgb())
                {
                    found.Add($"the fields in it are on {fields.BackColor}, not the look's {AppTheme.Surface}");
                }

                if (ownColour.BackColor.ToArgb() != Color.Black.ToArgb())
                {
                    found.Add("a card given its own colour lost it");
                }

                window.Close();
            }
            finally
            {
                // Back to the look every other test paints with.
                AppTheme.UseLook(Looks.FamilyBase(Look.FamilyLight));
            }

            return found;
        }, TimeSpan.FromMinutes(2), () => _now);

        Assert.Empty(problems);
    }

    [Fact]
    public void The_streamed_event_notice_is_above_the_rows()
    {
        var problems = StaThread.Run(() =>
        {
            var found = new List<string>();
            using var page = new StreamPageControl();
            var hosted = new Dictionary<StreamPageLayout.Row, Label>();

            foreach (var row in StreamPageLayout.AllRows)
            {
                hosted[row] = new Label { Text = row.ToString() };
                page.HostRow(row, hosted[row]);
            }

            page.HostGraphics(new Label());
            page.HostCamera(new Panel(), new Label());
            page.Finish();

            var notice = All(page).OfType<Label>().Single(l => l.Text.StartsWith("This event is streamed", StringComparison.Ordinal));
            var column = (TableLayoutPanel)notice.Parent!;
            var noticeRow = column.GetRow(notice);

            if (!hosted.Values.Any(l => l.Parent?.Parent == column))
            {
                found.Add("the rows aren't in the notice's column, so the test can't tell");
            }

            foreach (var (row, label) in hosted)
            {
                var card = label.Parent!;
                if (card.Parent == column && column.GetRow(card) < noticeRow)
                {
                    found.Add($"the {row} row is above the notice");
                }
            }

            return found;
        }, TimeSpan.FromMinutes(1), () => "building the page");

        Assert.Empty(problems);
    }

    /// <summary>
    /// 1 Dec 2026, Asher: the notice is the top of the page, with Print the
    /// notice under its words. It was under the buttons, and its button was
    /// in the Sound row ("Print the notice, under Sound").
    /// </summary>
    [Fact]
    public void The_streamed_event_notice_and_its_print_button_are_the_top_of_the_page()
    {
        var problems = StaThread.Run(() =>
        {
            var found = new List<string>();
            using var page = new StreamPageControl();

            foreach (var row in StreamPageLayout.AllRows)
            {
                page.HostRow(row, new Label { Text = row.ToString() });
            }

            page.HostGraphics(new Label());
            page.HostCamera(new Panel(), new Label());
            page.Finish();

            var notice = All(page).OfType<Label>().Single(l => l.Text.StartsWith("This event is streamed", StringComparison.Ordinal));
            var column = (TableLayoutPanel)notice.Parent!;

            if (notice.Text.Contains("under Sound", StringComparison.Ordinal))
            {
                found.Add("the notice still sends the director to the Sound row");
            }

            if (column.GetRow(notice) != 0)
            {
                found.Add($"the notice is in row {column.GetRow(notice)} of the page, not the first");
            }

            var bar = page.PrintNoticeButton.Parent;

            if (bar is null || bar.Parent != column || column.GetRow(bar) != 1)
            {
                found.Add("Print the notice is not straight under the notice's words");
            }

            if (page.PrintNoticeButton.Text != "Print the notice")
            {
                found.Add($"the button reads \"{page.PrintNoticeButton.Text}\"");
            }

            var goLive = page.GoLiveButton.Parent;

            if (goLive is null || goLive.Parent != column || column.GetRow(goLive) < 2)
            {
                found.Add("Go live's buttons are not below the notice");
            }

            return found;
        }, TimeSpan.FromMinutes(1), () => "building the page");

        Assert.Empty(problems);
    }

    /// <summary>
    /// 1 Dec 2026, Asher: Show what viewers see is off the YouTube row - it
    /// repeated What people see at the top of the page - and Print the notice
    /// is no longer a button in the Sound row.
    /// </summary>
    [Fact]
    public void The_youtube_row_has_no_second_picture_and_the_sound_row_no_print_button()
    {
        var root = AppContext.BaseDirectory;

        while (root is not null && !File.Exists(Path.Combine(root, "check.cmd")))
        {
            root = Path.GetDirectoryName(root);
        }

        Assert.True(root is not null, "Couldn't find the repo root");

        var setup = File.ReadAllText(Path.Combine(root!, "HeatCaller", "HeatCaller", "MainForm.StreamSetup.cs"));

        Assert.DoesNotContain("\"Show what viewers see\"", setup);
        Assert.DoesNotContain("StreamViewersPlayer", setup);
        Assert.DoesNotContain("new Button { Text = \"Print the notice\"", setup);
        Assert.Contains("page.PrintNoticeButton.Click += (_, _) => PrintStreamedNotice();", setup);
    }

    private static IEnumerable<Control> All(Control c) =>
        c.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(All(child)));
}
