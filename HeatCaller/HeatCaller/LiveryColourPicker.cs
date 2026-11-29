namespace HeatCaller;

/// <summary>
/// Up to three colours for a car's livery, each picked from the fixed list
/// (CarLivery.Palette), with a stripe under them showing the colours picked.
///
/// Drop-downs rather than a colour dialog, because every colour has to be a
/// word the announcer can say (28 Nov 2026, car livery). The stripe paints
/// itself rather than using BackColor, so the theme pass - which sets every
/// control's colours - can't turn it into the page background.
///
/// The three sit side by side, each as wide as its longest colour, and this
/// works out its own size from them (Arrange) rather than leaving it to a
/// flow panel: the form measures its rows once, and a row that later grew
/// or wrapped ran past its edge at 100% text in the window layout sweep.
/// </summary>
internal sealed class LiveryColourPicker : Panel
{
    /// <summary>One choice in a drop-down: the palette name kept, the word shown with a capital - "Light blue".</summary>
    private sealed record Choice(string Name)
    {
        public override string ToString() => Name.Length == 0 ? "None" : char.ToUpperInvariant(Name[0]) + Name[1..];
    }

    private readonly List<ComboBox> _boxes = new();
    private readonly Stripe _stripe = new();

    public LiveryColourPicker(IEnumerable<string>? colours)
    {
        Margin = Padding.Empty;
        Padding = Padding.Empty;

        var picked = CarLivery.CleanColours(colours);

        for (var i = 0; i < CarLivery.MaxColours; i++)
        {
            var box = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = i == 0 ? "Main colour" : $"Colour {i + 1}",
                Width = UiLayout.AtTextSize(100),
            };

            box.Items.Add(new Choice(string.Empty));

            foreach (var colour in CarLivery.Palette)
            {
                box.Items.Add(new Choice(colour.Name));
            }

            var start = i < picked.Count ? picked[i] : string.Empty;
            box.SelectedItem = box.Items.Cast<Choice>().First(c => c.Name == start);
            box.SelectedIndexChanged += (_, _) => _stripe.SetColours(Colours);

            _boxes.Add(box);
            Controls.Add(box);
        }

        _stripe.SetColours(Colours);
        Controls.Add(_stripe);
        Arrange();
    }

    /// <summary>
    /// Each drop-down as wide as its longest colour ("Light blue") in the
    /// font it ends up in - called after the theme pass, as the car form sizes
    /// its other fields - and the whole laid out again for it.
    /// </summary>
    public void FitToChoices()
    {
        (Font Font, int Count, int Width)? kept = null;

        foreach (var box in _boxes)
        {
            box.Width = Pieces.PickerWidth(box, ref kept);
        }

        Arrange();
    }

    /// <summary>The colours picked, main colour first, each once - "None" left out wherever it is.</summary>
    public List<string> Colours =>
        CarLivery.CleanColours(_boxes.Select(b => (b.SelectedItem as Choice)?.Name));

    public override Size GetPreferredSize(Size proposedSize) => Size;

    /// <summary>The drop-downs in a row, the stripe under them as wide as the row, and this exactly their size.</summary>
    private void Arrange()
    {
        var gap = UiLayout.AtTextSize(6);
        var x = 0;
        var height = 0;

        foreach (var box in _boxes)
        {
            box.Location = new Point(x, 0);
            x += box.Width + gap;
            height = Math.Max(height, box.Height);
        }

        var width = Math.Max(1, x - gap);

        _stripe.Bounds = new Rectangle(0, height + UiLayout.AtTextSize(4), width, UiLayout.AtTextSize(8));
        Size = new Size(width, _stripe.Bottom);
    }

    /// <summary>The colours picked, side by side in one bar - an empty outline when none are.</summary>
    private sealed class Stripe : Control
    {
        private List<Color> _colours = new();

        public Stripe()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            TabStop = false;
            AccessibleName = "Livery colours";
        }

        public void SetColours(IEnumerable<string> names)
        {
            _colours = names
                .Select(CarLivery.Colour)
                .Where(c => c is not null)
                .Select(c => ColorTranslator.FromHtml(c!.Hex))
                .ToList();

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? SystemColors.Control);

            var bar = new Rectangle(0, 0, Width - 1, Height - 1);

            for (var i = 0; i < _colours.Count; i++)
            {
                var left = bar.Width * i / _colours.Count;
                var right = bar.Width * (i + 1) / _colours.Count;

                using var fill = new SolidBrush(_colours[i]);
                e.Graphics.FillRectangle(fill, left, 0, right - left + 1, bar.Height + 1);
            }

            // An outline always, so white on a white page still shows.
            using var edge = new Pen(Color.FromArgb(120, 128, 128, 128));
            e.Graphics.DrawRectangle(edge, bar);
        }
    }
}
