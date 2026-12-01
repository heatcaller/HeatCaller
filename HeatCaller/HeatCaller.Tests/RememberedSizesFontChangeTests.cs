namespace HeatCaller.Tests;

/// <summary>
/// A caption measured from inside its page's font change - as TextSize.Apply
/// does, lining captions up from a FontChanged handler - must not leave the
/// old font's size remembered under the new font (RememberedSizes.HasTakenItsFont).
///
/// WHY (30 Nov 2026, Asher): it did. The Connection page's "Status:" was
/// remembered 15px tall (Segoe UI 9pt) under Barlow 11.5pt, so its row was
/// worked out short and the caption squeezed to 19px of 22 - and cut off
/// at 150% and 200% - at every start, with the layout test passing because
/// it asked through the same remembered size.
/// </summary>
public sealed class RememberedSizesFontChangeTests
{
    /// <summary><paramref name="text"/> in <paramref name="font"/>, measured by a plain Label that remembers nothing.</summary>
    private static Size TrueSize(string text, Font font, Size least, Size asked)
    {
        using var plain = new Label { Text = text, AutoSize = true, Font = font, MinimumSize = least };
        return plain.GetPreferredSize(asked);
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(1.5f)]
    [InlineData(2.0f)]
    public void ACaptionMeasuredDuringItsPagesFontChangeIsRememberedInTheNewFont(float scale)
    {
        StaThread.Run(() =>
        {
            AppTheme.SetFontScale(scale);

            try
            {
                // A caption of its own for each size: the remembered sizes
                // are the whole process's, and a size another test stored
                // for the same caption and font would answer for this one.
                var text = $"Status at {scale * 100:0}%:";

                using var font = new Font(AppTheme.BodyFont.FontFamily, AppTheme.BodyFont.SizeInPoints);
                using var page = new Panel();
                var grid = new FieldGrid();
                var caption = grid.AddRow(text, new Label { Text = "Disconnected", AutoSize = true });
                page.Controls.Add(grid);

                var least = new Size(TextRenderer.MeasureText(text, font).Width, 0);
                var asked = new Size(least.Width, 0);

                // Inside the page's own font change, before it has reached the
                // caption: what TextSize.Apply -> FieldGrid.LineUp does.
                page.FontChanged += (_, _) =>
                {
                    caption.MinimumSize = least;
                    caption.GetPreferredSize(asked);
                };

                page.Font = font;

                var wanted = TrueSize(text, font, least, asked);

                Assert.Equal(font, caption.Font);
                Assert.Equal(wanted, caption.GetPreferredSize(asked));
                Assert.Equal(wanted.Height, caption.PreferredHeight);
            }
            finally
            {
                AppTheme.SetFontScale(1f);
            }

            return 0;
        }, TimeSpan.FromMinutes(1), () => "measuring the caption");
    }

    /// <summary>The layout check sees what a label really needs, whatever was remembered for it.</summary>
    [Fact]
    public void FreshMeasuresWhateverWasRemembered()
    {
        StaThread.Run(() =>
        {
            using var label = new MeasuredLabel { Text = "Status:", AutoSize = true, Font = AppTheme.BodyFont };
            var remembered = label.GetPreferredSize(Size.Empty);

            using (RememberedSizes.Fresh())
            {
                Assert.Equal(TrueSize("Status:", AppTheme.BodyFont, Size.Empty, Size.Empty), label.GetPreferredSize(Size.Empty));
            }

            Assert.Equal(remembered, label.GetPreferredSize(Size.Empty));
            return 0;
        }, TimeSpan.FromMinutes(1), () => "measuring the label");
    }
}
