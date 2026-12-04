namespace HeatCaller;

/// <summary>
/// "How Did HeatCaller Do Tonight?" on the co-announcer card, once the
/// night's racing is done: three questions for the announcer (did it help,
/// did it get in the way, what was missing), and after a night mostly on
/// You Take It, whether help finding someone for the mic would be useful.
/// The answers go into tonight's counts, kept on this PC.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, co-announcer plan phase 5, Asher: "it's time to build
/// the 2.0 plan using the build it skill"): plan section 12 asks the human
/// these three after each night, and section 8 asks about the mic after a
/// night run mostly on You Take It, which is for stepping away, not for a
/// night with nobody on the mic. Nothing here leaves the PC.
/// </remarks>
internal sealed class BoothNightForm : Form
{
    private readonly BoothNight _night;
    private readonly List<RadioButton> _helped = new();
    private readonly List<RadioButton> _inTheWay = new();
    private readonly List<RadioButton> _mic = new();
    private readonly TextBox _txtMissing = new() { Multiline = true, Height = 70, ScrollBars = ScrollBars.Vertical, MaxLength = 1000 };

    /// <summary>The questions to ask, as the window asks them.</summary>
    public const string HelpedQuestion = "Did HeatCaller help tonight?";
    public const string InTheWayQuestion = "Did it get in the way?";
    public const string MissingQuestion = "What was missing?";
    public const string MicQuestion = "HeatCaller had most of tonight's races. Would help finding someone for the mic be useful?";

    /// <summary>True when the announcer chose Not Tonight: the questions go for tonight, unanswered.</summary>
    public bool PutAway { get; private set; }

    public BoothNightForm(BoothNight night)
    {
        _night = night;

        Text = "How Did HeatCaller Do Tonight?";
        Font = AppTheme.BodyFont;
        BackColor = AppTheme.Background;

        var card = new Section("After the racing");

        if (night.Summary() is { Length: > 0 } summary)
        {
            card.Add(new Label { Text = summary, AutoSize = true, MaximumSize = new Size(UiLayout.AtTextSize(480), 0), ForeColor = AppTheme.TextMuted, UseMnemonic = false }, gapBelow: UiLayout.RowGap);
        }

        card.Add(Question(HelpedQuestion), gapBelow: 0);
        card.Add(Choices(BoothNight.HelpedChoices, night.Helped, _helped), gapBelow: UiLayout.RowGap);
        card.Add(Question(InTheWayQuestion), gapBelow: 0);
        card.Add(Choices(BoothNight.InTheWayChoices, night.GotInTheWay, _inTheWay), gapBelow: UiLayout.RowGap);
        card.Add(Question(MissingQuestion), gapBelow: 0);
        _txtMissing.Text = night.Missing ?? string.Empty;
        _txtMissing.Width = UiLayout.AtTextSize(480);
        card.Add(_txtMissing, gapBelow: UiLayout.RowGap);

        if (night.AskAboutTheMic)
        {
            var mic = Question(MicQuestion);
            mic.MaximumSize = new Size(UiLayout.AtTextSize(480), 0);
            card.Add(mic, gapBelow: 0);
            card.Add(Choices(new[] { "Yes", "No" }, night.WantsMicHelp, _mic), gapBelow: UiLayout.RowGap);
        }

        var save = new Button { Text = "Save", DialogResult = DialogResult.OK };
        save.Click += (_, _) => Keep();
        var later = new Button { Text = "Not Tonight", DialogResult = DialogResult.Cancel };
        later.Click += (_, _) => PutAway = true;
        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel };

        var footer = new ButtonBar(alignRight: true).With(close, later, save);

        var page = new FillPage();
        page.AddFill(card, card.LeastHeight, gapBelow: UiLayout.RowGap);
        page.Add(footer, gapBelow: 0);
        Controls.Add(page);

        AcceptButton = save;
        CancelButton = close;

        AppTheme.ApplyRecursively(this);
        AppTheme.StyleButton(save, AppTheme.ButtonKind.Primary);
        AppTheme.StyleButton(later, AppTheme.ButtonKind.Secondary);
        AppTheme.StyleButton(close, AppTheme.ButtonKind.Secondary);

        var width = Math.Max(UiLayout.AtTextSize(560), UiLayout.PageLeft + footer.OneLineWidth + UiLayout.PageRight);
        DialogFit.Keep(this, page, width, height: night.AskAboutTheMic ? 560 : 480, widthMeasured: true);
    }

    private static Label Question(string words) => new() { Text = words, AutoSize = true, Font = AppTheme.BoldFont, UseMnemonic = false };

    private static FlowLayoutPanel Choices(IEnumerable<string> words, string? picked, List<RadioButton> into)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty };

        foreach (var word in words)
        {
            var choice = new RadioButton { Text = word, AutoSize = true, Checked = word == picked, UseMnemonic = false };
            into.Add(choice);
            row.Controls.Add(choice);
        }

        return row;
    }

    /// <summary>The answers, as the window has them now, into tonight's counts.</summary>
    internal void Keep()
    {
        _night.Helped = Picked(_helped) ?? _night.Helped;
        _night.GotInTheWay = Picked(_inTheWay) ?? _night.GotInTheWay;
        _night.Missing = string.IsNullOrWhiteSpace(_txtMissing.Text) ? _night.Missing : _txtMissing.Text.Trim();
        _night.WantsMicHelp = Picked(_mic) ?? _night.WantsMicHelp;
    }

    private static string? Picked(IEnumerable<RadioButton> choices) => choices.FirstOrDefault(c => c.Checked)?.Text;

    /// <summary>For tests: ticks a choice by its words.</summary>
    internal void Pick(string question, string choice)
    {
        var list = question switch
        {
            HelpedQuestion => _helped,
            InTheWayQuestion => _inTheWay,
            _ => _mic,
        };

        list.First(c => c.Text == choice).Checked = true;
    }

    /// <summary>For tests: types what was missing.</summary>
    internal void TypeMissing(string words) => _txtMissing.Text = words;

    /// <summary>For tests: whether the mic question is asked.</summary>
    internal bool AsksAboutTheMic => _mic.Count > 0;
}
