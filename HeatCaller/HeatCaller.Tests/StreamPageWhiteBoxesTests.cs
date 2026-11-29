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

    private static IEnumerable<Control> All(Control c) =>
        c.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(All(child)));
}
