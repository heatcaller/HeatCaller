namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE (28 Nov 2026, stream setup plan S1, asked for by Asher:
/// "I can't get this to work and it's confusing to set up even for me ...
/// everything needed should be in one place", then "make it look/work like
/// you would pay $10k for it"). Before it, streaming a race night took 13
/// steps across YouTube Studio, OBS, the Race video card (the 12th card on
/// Club Website) and Local Screens' overlay address, and nothing said which
/// link had broken. Top to bottom:
///
///   The tiles          On air, Live for, Upload, Watching - the night at a
///                      glance, as the other redesigned pages open.
///   Tonight's stream   the signal path (SignalPathControl): six nodes from
///                      the camera to drivers' phones, lit as far as the
///                      signal gets; under it ONE callout - the worst link,
///                      what to do, and a big button that does it - and
///                      Go live (the page's one primary button), Test the
///                      stream, Stop and Be right back.
///   Every link         the six in words, each with its own button.
///   then the cards     handed in by MainForm (HostCard): YouTube, OBS,
///                      Sound, and the Race video card moved here from
///                      Club Website.
///
/// What it shows comes from <see cref="InputSource"/>, read once a second;
/// the page only draws, and every button is an event MainForm answers.
/// </summary>
internal sealed class StreamPageControl : UserControl
{
    private readonly TextSize _textSize = new();
    private readonly PageStack _page;
    private readonly StatTile[] _tiles = [new(), new(), new(), new()];
    private static readonly string[] TileCaptions = ["On air", "Live for", "Upload", "Drivers"];
    private readonly Section _chainCard = new("Tonight's stream");
    private readonly SignalPathControl _path = new();
    private readonly Label _calloutTitle = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _calloutWords = new() { AutoSize = true, UseMnemonic = false };
    private readonly Button _calloutFix = new() { AutoSize = true, Visible = false };
    private StreamChain.Fix _calloutFixShown;
    private readonly Section _linksCard = new("Every link");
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

    public Button GoLiveButton { get; } = new() { Text = "Go live", AutoSize = true };
    public Button TestButton { get; } = new() { Text = "Test the stream", AutoSize = true };
    public Button StopButton { get; } = new() { Text = "Stop", AutoSize = true };
    public Button BeRightBackButton { get; } = new() { Text = "Be right back", AutoSize = true };

    /// <summary>What the page is worked out from, read once a second. Null draws every light off.</summary>
    public Func<StreamChain.Input>? InputSource { get; set; }

    /// <summary>A fix button was pressed - the callout's or one beside a link.</summary>
    public event Action<StreamChain.Fix>? FixRequested;

    /// <summary>The six statuses last drawn - for Race Control's STREAM block and the tests.</summary>
    public IReadOnlyList<StreamChain.Status> Shown { get; private set; } = [];

    public StreamPageControl()
    {
        using var building = LayoutFreeze.HoldWhileBuilding();
        Dock = DockStyle.Fill;
        BackColor = AppTheme.Background;

        _page = new PageStack();

        var intro = _textSize.Wear(new Label
        {
            Text = "Everything to stream the night to the club's YouTube channel and drivers' phones, in one place. "
                 + "The signal path shows how far the picture gets; anything in its way is said under it, with the button that fixes it.",
            AutoSize = true,
            ForeColor = AppTheme.TextMuted,
            UseMnemonic = false,
        }, () => AppTheme.SmallFont);

        for (var i = 0; i < _tiles.Length; i++)
        {
            _textSize.Wear(_tiles[i].Value, () => AppTheme.TitleFont);
            _textSize.Wear(_tiles[i].Caption, () => AppTheme.MicroFont);
            _tiles[i].Set("-", TileCaptions[i]);
        }

        // The callout: one problem, said once, with the button that fixes it.
        _textSize.Wear(_calloutTitle, () => AppTheme.BoldFont);
        _textSize.Wear(_calloutWords, () => AppTheme.BodyFont);
        _calloutWords.MaximumSize = new Size(UiLayout.AtTextSize(820), 0);
        _calloutFix.Click += (_, _) => FixRequested?.Invoke(_calloutFixShown);
        AppTheme.StyleButton(_calloutFix, AppTheme.ButtonKind.Primary);

        AppTheme.StyleButton(GoLiveButton, AppTheme.ButtonKind.Primary);
        AppTheme.StyleButton(TestButton, AppTheme.ButtonKind.Secondary);
        AppTheme.StyleButton(StopButton, AppTheme.ButtonKind.Secondary);
        AppTheme.StyleButton(BeRightBackButton, AppTheme.ButtonKind.Secondary);

        _textSize.Wear(_samePc, () => AppTheme.SmallFont);
        _samePc.ForeColor = AppTheme.TextMuted;
        _samePc.Text = "OBS is on this laptop. That works; for the steadiest timing we recommend a second PC for streaming.";

        _chainCard.Add(_path, gapBelow: UiLayout.SectionGap);
        _chainCard.Add(_calloutTitle, stretch: false, gapBelow: UiLayout.HintGap);
        _chainCard.Add(_calloutWords, stretch: false, gapBelow: UiLayout.RowGap);
        _chainCard.Add(_samePc, gapBelow: UiLayout.RowGap);

        // The callout's fix first, where the eye is, then the night's own buttons.
        _chainCard.Add(new ButtonBar().With(_calloutFix, GoLiveButton, TestButton, StopButton, BeRightBackButton), gapBelow: 0);

        // Every link, in words, each with its own button.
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

        _linksCard.Add(_rows, gapBelow: 0);

        _page.Add(intro, gapBelow: UiLayout.RowGap);
        _page.Add(new TileStrip(_tiles), gapBelow: UiLayout.SectionGap);
        _page.Add(_chainCard);
        _page.Add(_linksCard);
        Controls.Add(_page);

        _tick.Tick += (_, _) => Redraw();
        _tick.Start();
        Disposed += (_, _) => _tick.Dispose();
        Redraw();
    }

    /// <summary>A card under the chain, in the order handed in (MainForm: YouTube, OBS, Sound, then Race video).</summary>
    public void HostCard(Control card, bool last = false) => _page.Add(card, gapBelow: last ? 0 : UiLayout.SectionGap);

    /// <summary>What a fix button reads.</summary>
    internal static string FixWords(StreamChain.Fix fix) => fix switch
    {
        StreamChain.Fix.OpenObsHelp => "How?",
        StreamChain.Fix.CopyObsPasswordAgain => "Paste the password",
        StreamChain.Fix.TryPort4455 => "Use 4455",
        StreamChain.Fix.SetUpObs => "Set up OBS",
        StreamChain.Fix.StartObs => "Start OBS",
        StreamChain.Fix.GetObs => "Get OBS",
        StreamChain.Fix.FindCameras => "Find cameras",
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

    /// <summary>The callout's heading and words for the chain: the worst link, or all's well, or nothing to say.</summary>
    internal static (string Title, string Words, StreamChain.Light Light, StreamChain.Fix Fix) Callout(IReadOnlyList<StreamChain.Status> chain)
    {
        var worst = StreamChain.Worst(chain);

        return worst.Light switch
        {
            StreamChain.Light.Red or StreamChain.Light.Amber => (worst.Name, worst.Words, worst.Light, worst.Fix),
            StreamChain.Light.Green when chain.All(s => s.Light is StreamChain.Light.Green or StreamChain.Light.Off)
                                         && chain.Any(s => s.Link == StreamChain.LinkId.Phones && s.Light == StreamChain.Light.Green)
                => ("Everything's working", "Drivers can watch live on their phones.", StreamChain.Light.Green, StreamChain.Fix.None),
            StreamChain.Light.Green => ("Ready", "Every link so far is working. Go live when you're ready.", StreamChain.Light.Green, StreamChain.Fix.None),
            _ => ("Race video is off", "Turn on Race video below to stream the night.", StreamChain.Light.Off, StreamChain.Fix.None),
        };
    }

    /// <summary>The page worked out again and drawn when anything changed.</summary>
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
        var tiles = StreamChain.Tiles(input);
        var key = string.Join("|", chain.Select(s => $"{s.Light}:{s.Words}:{s.Fix}"))
                  + "|" + string.Join("|", tiles.Select(t => t.Value + t.Caption))
                  + "|" + (input.VideoOn && input.ObsOnThisPc);

        if (key == _drawn)
        {
            return;
        }

        _drawn = key;
        SuspendLayout();

        for (var i = 0; i < tiles.Count && i < _tiles.Length; i++)
        {
            _tiles[i].Set(tiles[i].Value, tiles[i].Caption);
            _tiles[i].Value.ForeColor = i == 0 && tiles[i].Value == "LIVE" ? AppTheme.Danger : AppTheme.TextDark;
        }

        _path.Show(chain);

        var callout = Callout(chain);
        _calloutTitle.Text = callout.Title;
        _calloutTitle.ForeColor = LightColour(callout.Light, AppTheme.TextDark);
        _calloutWords.Text = callout.Words;
        _calloutFixShown = callout.Fix;
        _calloutFix.Text = FixWords(callout.Fix);
        _calloutFix.Visible = callout.Fix != StreamChain.Fix.None;

        _samePc.Visible = input.VideoOn && input.ObsOnThisPc;

        // One main button at a time (28 Nov 2026, the $10k pass's look at the
        // page): with a problem said, the fix is the button that matters, so
        // Go live steps back; while live, Go live has nothing left to do.
        var live = input.VideoOn && (input.OpenPieceSinceUtc is not null || input.Obs == StreamChain.ObsState.Streaming);
        var (goLiveText, goLiveEnabled, goLiveKind) = GoLiveLook(live, _calloutFix.Visible);
        GoLiveButton.Text = goLiveText;
        GoLiveButton.Enabled = goLiveEnabled;
        AppTheme.StyleButton(GoLiveButton, goLiveKind);
        StopButton.Enabled = live;

        for (var i = 0; i < chain.Count && i < 6; i++)
        {
            var s = chain[i];
            _dots[i].ForeColor = LightColour(s.Light, AppTheme.TextMuted);
            _dots[i].AccessibleName = s.Light.ToString();
            _words[i].Text = $"{s.Name}:  {s.Words}";
            _fixShown[i] = s.Fix;
            _fixes[i].Text = FixWords(s.Fix);
            _fixes[i].Visible = s.Fix != StreamChain.Fix.None && s.Light is StreamChain.Light.Red or StreamChain.Light.Amber;
        }

        ResumeLayout();
    }

    /// <summary>Go live's caption, whether it can be pressed, and its weight: "Live" and greyed while live; quiet while a fix is the button to press.</summary>
    internal static (string Text, bool Enabled, AppTheme.ButtonKind Kind) GoLiveLook(bool live, bool fixShowing) =>
        live ? ("Live", false, AppTheme.ButtonKind.Secondary)
        : fixShowing ? ("Go live", true, AppTheme.ButtonKind.Secondary)
        : ("Go live", true, AppTheme.ButtonKind.Primary);

    private static Color LightColour(StreamChain.Light light, Color off) => light switch
    {
        StreamChain.Light.Green => AppTheme.Success,
        StreamChain.Light.Amber => AppTheme.Warning,
        StreamChain.Light.Red => AppTheme.Danger,
        _ => off,
    };
}
