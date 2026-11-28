namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE (28 Nov 2026, stream setup plan S1, asked for by Asher:
/// "I can't get this to work and it's confusing to set up even for me ...
/// everything needed should be in one place"). Before it, streaming a race
/// night took 13 steps across YouTube Studio, OBS, the Race video card (the
/// 12th card on Club Website) and Local Screens' overlay address, and nothing
/// said which link in the chain had broken. This page puts it in one place:
///
///   Tonight's stream   six lights, OBS to drivers' phones (StreamChain),
///                      each red or amber one with what to do and the button
///                      that does it; Test the stream, Go live, Stop and
///                      Be right back under them.
///   then the cards     handed in by MainForm (HostCard): YouTube, OBS,
///                      Sound, and the Race video card moved here from
///                      Club Website (its pieces, nudges, Hide and who sees
///                      video).
///
/// What the lights say comes from <see cref="InputSource"/>, read once a
/// second; the page only draws. Every button is an event MainForm answers,
/// so nothing here talks to OBS, YouTube or the relay itself.
/// </summary>
internal sealed class StreamPageControl : UserControl
{
    private readonly TextSize _textSize = new();
    private readonly PageStack _page;
    private readonly Section _chainCard = new("Tonight's stream");
    private readonly TableLayoutPanel _rows = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 3,
        Margin = Padding.Empty,
        Tag = AppTheme.KeepBackColor,
    };
    private readonly Label[] _dots = new Label[6];
    private readonly Label[] _words = new Label[6];
    private readonly Button[] _fixes = new Button[6];
    private readonly StreamChain.Fix[] _fixShown = new StreamChain.Fix[6];
    private readonly Label _samePc = new() { AutoSize = true, UseMnemonic = false, Visible = false };
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };
    private string _drawn = string.Empty;

    public Button TestButton { get; } = new() { Text = "Test the stream", AutoSize = true };
    public Button GoLiveButton { get; } = new() { Text = "Go live", AutoSize = true };
    public Button StopButton { get; } = new() { Text = "Stop", AutoSize = true };
    public Button BeRightBackButton { get; } = new() { Text = "Be right back", AutoSize = true };

    /// <summary>What the lights are worked out from, read once a second. Null draws every light off.</summary>
    public Func<StreamChain.Input>? InputSource { get; set; }

    /// <summary>A fix button beside a light was pressed.</summary>
    public event Action<StreamChain.Fix>? FixRequested;

    /// <summary>The six statuses last drawn - for Race Control's stream light and the tests.</summary>
    public IReadOnlyList<StreamChain.Status> Shown { get; private set; } = [];

    public StreamPageControl()
    {
        using var building = LayoutFreeze.HoldWhileBuilding();
        Dock = DockStyle.Fill;
        BackColor = AppTheme.Background;

        _page = new PageStack();

        var intro = _textSize.Wear(new Label
        {
            Text = "Everything to stream the night to the club's YouTube channel and drivers' phones. "
                 + "Each light below is one link from OBS to the phones; a red one says what to do.",
            AutoSize = true,
            ForeColor = AppTheme.TextMuted,
            UseMnemonic = false,
        }, () => AppTheme.SmallFont);

        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        for (var i = 0; i < 6; i++)
        {
            var index = i;
            _dots[i] = new Label { Text = "●", AutoSize = true, ForeColor = AppTheme.TextMuted, Margin = new Padding(0, 4, 8, 4), UseMnemonic = false };
            _words[i] = new Label { AutoSize = true, Margin = new Padding(0, 4, 8, 4), UseMnemonic = false, MaximumSize = new Size(UiLayout.AtTextSize(760), 0) };
            _fixes[i] = new Button { AutoSize = true, Visible = false, Margin = new Padding(0, 0, 0, 2) };
            _fixes[i].Click += (_, _) => FixRequested?.Invoke(_fixShown[index]);
            _rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _rows.Controls.Add(_dots[i], 0, i);
            _rows.Controls.Add(_words[i], 1, i);
            _rows.Controls.Add(_fixes[i], 2, i);
        }

        _textSize.Wear(_samePc, () => AppTheme.SmallFont);
        _samePc.ForeColor = AppTheme.TextMuted;
        _samePc.Text = "OBS is on this laptop. That works; for the steadiest timing we recommend a second PC for streaming.";

        _chainCard.Add(_rows);
        _chainCard.Add(_samePc, gapBelow: UiLayout.HintGap);
        _chainCard.Add(new ButtonBar().With(TestButton, GoLiveButton, StopButton, BeRightBackButton), gapBelow: 0);

        _page.Add(intro, gapBelow: UiLayout.RowGap);
        _page.Add(_chainCard);
        Controls.Add(_page);

        _tick.Tick += (_, _) => Redraw();
        _tick.Start();
        Disposed += (_, _) => _tick.Dispose();
        Redraw();
    }

    /// <summary>A card under the chain, in the order handed in (MainForm: YouTube, OBS, Sound, then Race video).</summary>
    public void HostCard(Control card, bool last = false) => _page.Add(card, gapBelow: last ? 0 : UiLayout.SectionGap);

    /// <summary>What the fix button beside a light reads.</summary>
    internal static string FixWords(StreamChain.Fix fix) => fix switch
    {
        StreamChain.Fix.OpenObsHelp => "How?",
        StreamChain.Fix.CopyObsPasswordAgain => "Paste the password",
        StreamChain.Fix.TryPort4455 => "Use 4455",
        StreamChain.Fix.SetUpObs => "Set up OBS",
        StreamChain.Fix.StartWebServer => "Start it",
        StreamChain.Fix.RestartCamera => "Restart camera",
        StreamChain.Fix.UseClubStreamKey => "Use the club's stream key instead",
        StreamChain.Fix.PasteLink => "Paste the link",
        StreamChain.Fix.CheckLinkAgain => "Check again",
        StreamChain.Fix.SignInToYouTube => "Sign in with YouTube",
        StreamChain.Fix.TurnOnPublishing => "Open Club Website",
        StreamChain.Fix.LowerQuality => "Lower the quality",
        _ => string.Empty,
    };

    /// <summary>The lights worked out again and drawn when anything changed.</summary>
    internal void Redraw()
    {
        StreamChain.Input input;

        try
        {
            input = InputSource?.Invoke() ?? new StreamChain.Input { NowUtc = DateTime.UtcNow };
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or NullReferenceException)
        {
            // A part not built yet (start-up) or going (closing): draw nothing new.
            return;
        }

        var chain = StreamChain.For(input);
        Shown = chain;
        var key = string.Join("|", chain.Select(s => $"{s.Light}:{s.Words}:{s.Fix}")) + "|" + (input.VideoOn && input.ObsOnThisPc);

        if (key == _drawn)
        {
            return;
        }

        _drawn = key;
        _samePc.Visible = input.VideoOn && input.ObsOnThisPc;
        _rows.SuspendLayout();

        for (var i = 0; i < chain.Count && i < 6; i++)
        {
            var s = chain[i];
            _dots[i].ForeColor = s.Light switch
            {
                StreamChain.Light.Green => AppTheme.Success,
                StreamChain.Light.Amber => AppTheme.Warning,
                StreamChain.Light.Red => AppTheme.Danger,
                _ => AppTheme.TextMuted,
            };
            _dots[i].AccessibleName = s.Light.ToString();
            _words[i].Text = $"{s.Name}:  {s.Words}";
            _fixShown[i] = s.Fix;
            _fixes[i].Text = FixWords(s.Fix);
            _fixes[i].Visible = s.Fix != StreamChain.Fix.None && s.Light is StreamChain.Light.Red or StreamChain.Light.Amber;
        }

        _rows.ResumeLayout();
    }
}
