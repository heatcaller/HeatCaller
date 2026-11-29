namespace HeatCaller;

/// <summary>
/// THE RACE VIDEO CARD (14 Nov 2026, race video plan Phase 0). The club
/// streams from a second PC with OBS to its own YouTube channel; this card
/// says where OBS is, how far before the green each race's video opens, and
/// whether video shows on public results - and lists tonight's stream, one
/// row a piece, for pasting the YouTube link and nudging it into line.
/// "Stream went live now" / "Stream stopped" are for a club without the OBS
/// link.
/// </summary>
public sealed partial class RelaySettingsControl
{
    private readonly CheckBox _chkVideo = new ThemedCheckBox();
    private readonly CheckBox _chkVideoPublic = new ThemedCheckBox();
    private readonly CheckBox _chkVideoLowLatency = new ThemedCheckBox();
    private readonly TextBox _txtObsHost = new();
    private readonly NumericUpDown _numObsPort = new();
    private readonly TextBox _txtObsPassword = new();
    private readonly NumericUpDown _numLeadIn = new();

    // Switch OBS scenes with the race (stream overlay plan 6.1).
    private readonly CheckBox _chkObsScenes = new ThemedCheckBox();
    private readonly TextBox _txtSceneStaging = new();
    private readonly TextBox _txtSceneRacing = new();
    private readonly TextBox _txtSceneFinished = new();
    private readonly TextBox _txtSceneBetween = new();
    private readonly Label _lblObsState = new() { AutoSize = true };
    private readonly FlowLayoutPanel _pieces = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private readonly System.Windows.Forms.Timer _obsTimer = new() { Interval = 1000 };
    private bool _piecesStale;

    /// <summary>"Stream went live now" and "Stream stopped" show only while the OBS link isn't up (S2.7).</summary>
    internal static bool ManualPieceButtonsShown(string? obsState) => obsState is not ("connected" or "streaming");

    /// <summary>The Race video card, built with this page and hosted on the Stream page (stream setup plan S1.1).</summary>
    internal Section? VideoCard { get; private set; }

    /// <summary>"Open the Stream page" on the pointer card left here.</summary>
    public event Action? OpenStreamPageRequested;

    /// <summary>What's left of race video on this page: where it went, and the way there.</summary>
    private Section BuildStreamPointerCard()
    {
        var open = new Button { Text = "Open the Stream page", AutoSize = true };
        open.Click += (_, _) => OpenStreamPageRequested?.Invoke();
        var card = new Section("Race video (YouTube)");
        card.Add(HintLabel("Race video is on the Stream page now: OBS, YouTube, the sound, tonight's stream and who sees video, in one place."));
        card.Add(new ButtonBar().With(open), gapBelow: 0);
        return card;
    }

    private Section BuildVideoCard()
    {
        _chkVideo.Text = "Race video: put each race's moment in the club's YouTube stream on the drivers' pages";
        _chkVideo.AutoSize = true;
        _chkVideo.CheckedChanged += (_, _) => { if (!_loading) { _settings.VideoEnabled = _chkVideo.Checked; _settings.Save(); } };

        _chkVideoPublic.Text = "Show it on the public results too (juniors' races stay on their own night)";
        _chkVideoPublic.AutoSize = true;
        _chkVideoPublic.CheckedChanged += (_, _) => { if (!_loading) { _settings.VideoOnPublicResults = _chkVideoPublic.Checked; _settings.Save(); } };

        _chkVideoLowLatency.Text = "We stream with YouTube's Ultra-low latency (Live tells phones the video is a few seconds behind, not about 20)";
        _chkVideoLowLatency.AutoSize = true;
        // One choice with the Stream page's YouTube latency (28 Nov 2026, stream setup plan S5.3).
        _chkVideoLowLatency.CheckedChanged += (_, _) => { if (!_loading) { StreamWiring.SetLatency(_settings, _chkVideoLowLatency.Checked); _settings.Save(); } };

        _txtObsHost.PlaceholderText = "the streaming PC's address, e.g. 192.168.1.40";
        _txtObsHost.TextChanged += (_, _) => { if (!_loading) _settings.VideoObsHost = _txtObsHost.Text.Trim(); };
        _txtObsHost.Leave += (_, _) => _settings.Save();
        _numObsPort.Minimum = 1;
        _numObsPort.Maximum = 65535;
        _numObsPort.ValueChanged += (_, _) => { if (!_loading) { _settings.VideoObsPort = (int)_numObsPort.Value; _settings.Save(); } };
        _txtObsPassword.UseSystemPasswordChar = true;
        _txtObsPassword.TextChanged += (_, _) => { if (!_loading) _settings.VideoObsPassword = _txtObsPassword.Text; };
        _txtObsPassword.Leave += (_, _) => _settings.Save();
        _numLeadIn.Minimum = 0;
        _numLeadIn.Maximum = 30;
        _numLeadIn.ValueChanged += (_, _) => { if (!_loading) { _settings.VideoLeadInSeconds = (int)_numLeadIn.Value; _settings.Save(); } };

        _chkObsScenes.Text = "Switch OBS scenes with the race (the scene names below; a blank one leaves OBS alone)";
        _chkObsScenes.AutoSize = true;
        _chkObsScenes.CheckedChanged += (_, _) => { if (!_loading) { _settings.ObsSwitchScenes = _chkObsScenes.Checked; _settings.Save(); } };

        foreach (var (box, set) in new (TextBox, Action<string>)[]
                 {
                     (_txtSceneStaging, v => _settings.ObsSceneStaging = v),
                     (_txtSceneRacing, v => _settings.ObsSceneRacing = v),
                     (_txtSceneFinished, v => _settings.ObsSceneFinished = v),
                     (_txtSceneBetween, v => _settings.ObsSceneBetween = v),
                 })
        {
            box.PlaceholderText = "an OBS scene's name, exactly as OBS has it";
            box.TextChanged += (_, _) => { if (!_loading) set(box.Text.Trim()); };
            box.Leave += (_, _) => _settings.Save();
        }

        var grid = new FieldGrid();
        grid.AddRow("OBS on:", _txtObsHost);
        // Stretched with the row, so "4455" fits at any text size, changed while running too (LayoutTests).
        grid.AddRow("Port:", _numObsPort, stretch: true);
        grid.AddRow("OBS password:", _txtObsPassword);
        grid.AddRow("Lead-in (seconds):", _numLeadIn);
        grid.AddField(_chkObsScenes);
        grid.AddRow("Scene for the grid:", _txtSceneStaging);
        grid.AddRow("Scene while racing:", _txtSceneRacing);
        grid.AddRow("Scene for the result:", _txtSceneFinished);
        grid.AddRow("Scene between races:", _txtSceneBetween);
        _linedUp.Add(grid);

        var live = new Button { Text = "Stream went live now", AutoSize = true };
        live.Click += (_, _) => Stream?.Started(DateTime.UtcNow);
        var stopped = new Button { Text = "Stream stopped", AutoSize = true };
        stopped.Click += (_, _) => Stream?.Stopped(DateTime.UtcNow);

        // WHY (28 Nov 2026, stream setup plan decision 4, found by the docs
        // review): this said "never the timing laptop" and listed the OBS and
        // YouTube Studio steps by hand - the Stream page now does those, and
        // OBS on this laptop works (a second PC is only the steadier choice).
        var hint = HintLabel(
            "OBS can run on this laptop; for the steadiest timing we recommend a second PC for streaming. "
            + "The cards above set up OBS and YouTube for you. "
            + "HeatCaller notes when the stream starts and stops; when HeatCaller isn't signed in to YouTube, paste each piece's YouTube link below, before or after, "
            + "and turn on Auto-start and Auto-stop in YouTube Studio's stream settings, or races open early. "
            + "If a race opens in the wrong place, nudge that piece - every race in it moves. "
            + "HeatCaller only decides where it shows the link: anyone with a Public or Unlisted video's link can watch it. "
            + "Use Unlisted videos if you show video on drivers' own nights only.");

        // V6: the club hides one race, or a piece (the whole night when it's the only one).
        var hide = new Button { Text = "Hide races...", AutoSize = true };
        hide.Click += (_, _) => PickHiddenRaces();

        var card = new Section("Race video (YouTube)");
        card.Add(_chkVideo, stretch: false);
        card.Add(_chkVideoPublic, stretch: false);
        card.Add(_chkVideoLowLatency, stretch: false);
        card.Add(grid, gapBelow: UiLayout.HintGap);
        card.Add(hint);
        card.Add(_lblObsState, gapBelow: UiLayout.HintGap);
        card.Add(_pieces, stretch: false);
        card.Add(new ButtonBar().With(live, stopped, hide), gapBelow: 0);

        var deadSeen = string.Empty;
        _obsTimer.Tick += (_, _) =>
        {
            _lblObsState.Text = ObsWords();

            // WHY (28 Nov 2026, stream setup plan S2.7, look-back L17): on
            // 28 Nov the hand buttons and the OBS link both made pieces and
            // fought - a piece said 3:25-3:32 when OBS ran 3:19-3:29 and from
            // 3:31, and every race would have opened 1 min 53 s out. While the
            // OBS link is up, OBS's own times are the only ones.
            var handButtons = ManualPieceButtonsShown(Obs?.State);
            live.Visible = handButtons;
            stopped.Visible = handButtons;

            // Redrawn when the relay's word on a video changes (V7).
            var dead = string.Join(",", (DeadVideos?.Invoke() ?? Array.Empty<string>()).Order(StringComparer.Ordinal));
            if (dead != deadSeen)
            {
                deadSeen = dead;
                _piecesStale = true;
            }

            if (_piecesStale)
            {
                DrawPiecesWhenFree();
            }
        };
        _obsTimer.Start();
        Disposed += (_, _) => _obsTimer.Dispose();

        if (Stream is { } stream)
        {
            // WHY (23 Nov 2026, bug hunt 24): a change is never dropped. The
            // old handler did nothing when the page had no window handle yet
            // - OBS already streaming when HeatCaller opened lands in the
            // few seconds before the page is first built on screen - so the
            // card said "Nothing streamed tonight yet." under "connected, and
            // streaming", with no row to paste the link into, till the stream
            // stopped. Now it is marked stale (a bool, safe from any thread)
            // and the card's one-second timer, which ticks without a handle,
            // redraws it.
            stream.Changed += () =>
            {
                _piecesStale = true;

                try
                {
                    if (IsHandleCreated && !IsDisposed) BeginInvoke(DrawPiecesWhenFree);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                {
                    // The handle went between the check and the call; the timer redraws.
                }
            };
        }

        DrawPieces();
        return card;
    }

    /// <summary>Fills the card from settings - called with the rest in LoadFromSettings.</summary>
    private void LoadVideoSettings()
    {
        _chkVideo.Checked = _settings.VideoEnabled;
        _chkVideoPublic.Checked = _settings.VideoOnPublicResults;
        _chkVideoLowLatency.Checked = _settings.VideoUltraLowLatency;
        _txtObsHost.Text = _settings.VideoObsHost;
        _numObsPort.Value = Math.Clamp(_settings.VideoObsPort, 1, 65535);
        _txtObsPassword.Text = _settings.VideoObsPassword;
        _numLeadIn.Value = Math.Clamp(_settings.VideoLeadInSeconds, 0, 30);
        _chkObsScenes.Checked = _settings.ObsSwitchScenes;
        _txtSceneStaging.Text = _settings.ObsSceneStaging;
        _txtSceneRacing.Text = _settings.ObsSceneRacing;
        _txtSceneFinished.Text = _settings.ObsSceneFinished;
        _txtSceneBetween.Text = _settings.ObsSceneBetween;
    }

    /// <summary>
    /// The card's OBS and latency boxes read again from settings, after the
    /// Stream page changed them (28 Nov 2026, stream setup plan S2.2, S3.2,
    /// S5): a pasted connect info, scene names Set up OBS filled in, or the
    /// YouTube card's latency. Without it this card kept showing the old
    /// values, and the next edit here would have saved them back.
    /// </summary>
    internal void ReloadVideoFields()
    {
        var was = _loading;
        _loading = true;

        try
        {
            LoadVideoSettings();
        }
        finally
        {
            _loading = was;
        }
    }

    /// <summary>
    /// The open piece's link box, scrolled into view and focused (the Stream
    /// page's Paste the link, S4.4). Found when asked: the rows are rebuilt
    /// whenever the stream changes. False when no piece has a box.
    /// </summary>
    internal bool FocusOpenPieceLink()
    {
        var box = _pieces.Controls.OfType<FlowLayoutPanel>().SelectMany(r => r.Controls.OfType<TextBox>()).LastOrDefault();

        if (box is null)
        {
            return false;
        }

        for (var parent = box.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ScrollableControl { AutoScroll: true } scroller)
            {
                scroller.ScrollControlIntoView(box);
                break;
            }
        }

        box.Focus();
        box.SelectAll();
        return true;
    }

    private string ObsWords()
    {
        if (!_settings.VideoEnabled && !_settings.ObsSwitchScenes) return "Race video is off.";
        var state = Obs?.State ?? "off";
        var live = Stream?.Live == true ? " The stream is live." : string.Empty;
        return state switch
        {
            "off" => "Not watching OBS - put in the streaming PC's address above." + live,
            "connecting" => "Connecting to OBS..." + live,
            "connected" => "OBS link: connected." + live,
            "streaming" => "OBS link: connected, and streaming.",
            _ => "OBS link: " + state + live,
        };
    }

    /// <summary>
    /// The rows redrawn, but not under the operator's hands (bug hunt 19,
    /// #49): never while a mouse button is down - leaving a link box fires on
    /// mouse-down, and a redraw then would take away the nudge or Hide being
    /// clicked - and never while a link is being typed. Put off till the
    /// card's next tick.
    /// </summary>
    private void DrawPiecesWhenFree()
    {
        var typing = _pieces.Controls.OfType<FlowLayoutPanel>().SelectMany(r => r.Controls.OfType<TextBox>())
            .Any(t => t.Focused && t.Text != t.Tag as string);

        if (MouseButtons != MouseButtons.None || typing)
        {
            _piecesStale = true;
            return;
        }

        _piecesStale = false;
        DrawPieces();
    }

    /// <summary>
    /// The old rows taken off the card and let go.
    /// WHY (23 Nov 2026, bug hunt 24): the card used to only Clear() them,
    /// which unparents but does not dispose - every nudge, Hide tick or link
    /// save left about 11 live window handles a piece behind (and each link
    /// box's save timer, which goes only when its box is disposed), as
    /// ThemesControl once did. Disposed over a copy, then cleared.
    /// </summary>
    internal static void DisposeRows(Control panel)
    {
        var old = panel.Controls.Cast<Control>().ToList();
        panel.Controls.Clear();

        foreach (var row in old)
        {
            row.Dispose();
        }
    }

    /// <summary>One row a piece: when it ran, its YouTube link, and the nudge.</summary>
    private void DrawPieces()
    {
        _pieces.SuspendLayout();
        DisposeRows(_pieces);
        var pieces = Stream?.Pieces ?? Array.Empty<StreamTonight.Piece>();

        if (pieces.Count == 0)
        {
            _pieces.Controls.Add(new Label { AutoSize = true, Text = "Nothing streamed tonight yet." });
        }

        for (var i = 0; i < pieces.Count; i++)
        {
            var index = i;
            var p = pieces[i];
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            var when = AppTime.TimeOfDay(p.StartedUtc.ToLocalTime()) + (p.EndedUtc is { } e ? " - " + AppTime.TimeOfDay(e.ToLocalTime()) : " - live");
            row.Controls.Add(new Label { AutoSize = true, Text = $"Piece {i + 1}, {when}:", Margin = new Padding(0, 6, 6, 0) });
            var link = new TextBox { Width = UiLayout.AtTextSize(260), Text = p.VideoId, Tag = p.VideoId, PlaceholderText = "YouTube link" };
            // Saved on paste, a second after typing stops, and on leaving (open items item 1).
            _ = new VideoLinkBoxSaver(
                link,
                text => Stream?.SetLink(index, text) != false,
                () => MessageBox.Show(this, "That isn't a YouTube link HeatCaller can read. Paste the link from YouTube Studio or the watch page.", "Race video"));
            row.Controls.Add(link);

            foreach (var (label, seconds) in new[] { ("-30s", -30.0), ("-5s", -5.0), ("-1s", -1.0), ("+1s", 1.0), ("+5s", 5.0), ("+30s", 30.0) })
            {
                var b = new Button { Text = label, AutoSize = true };
                b.Click += (_, _) => Stream?.Nudge(index, seconds);
                row.Controls.Add(b);
            }

            row.Controls.Add(new Label { AutoSize = true, Text = p.NudgeSeconds == 0 ? string.Empty : $"nudged {p.NudgeSeconds:+0;-0}s", Margin = new Padding(6, 6, 0, 0) });
            var hidden = new ThemedCheckBox { Text = "Hide", AutoSize = true, Checked = p.Hidden, Margin = new Padding(10, 4, 0, 0) };
            hidden.CheckedChanged += (_, _) => Stream?.SetPieceHidden(index, hidden.Checked);
            row.Controls.Add(hidden);
            _pieces.Controls.Add(row);

            // V7: the relay asked YouTube, and YouTube won't play this one.
            if (p.VideoId is { Length: > 0 } id && DeadVideos?.Invoke().Contains(id) == true)
            {
                _pieces.Controls.Add(new Label
                {
                    AutoSize = true,
                    ForeColor = AppTheme.Warning,
                    Text = "YouTube won't play this video for drivers. Check in YouTube Studio that it's Public or Unlisted and that Allow embedding is on.",
                });
            }
        }

        _pieces.ResumeLayout();
    }

    /// <summary>Tonight's races, newest first, by session id and name (MainForm.Video) - for "Hide races...".</summary>
    internal static Func<IReadOnlyList<(string Id, string Label)>>? RacesTonight { get; set; }

    /// <summary>
    /// "Hide races..." (V6): tick the races whose video HeatCaller should stop
    /// showing, everywhere, at once. The video itself stays on YouTube.
    /// </summary>
    private void PickHiddenRaces()
    {
        if (Stream is not { } stream)
        {
            return;
        }

        var races = RacesTonight?.Invoke() ?? Array.Empty<(string Id, string Label)>();

        if (races.Count == 0)
        {
            AppDialog.Show(this, "No races from tonight yet.", "Hide races");
            return;
        }

        var hidden = stream.HiddenRaces.ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var form = new Form
        {
            Text = "Hide race videos",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(UiLayout.AtTextSize(420), UiLayout.AtTextSize(360)),
            BackColor = AppTheme.Background,
            ForeColor = AppTheme.TextDark,
        };
        var note = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = UiLayout.AtTextSize(54),
            Text = "Ticked races show no video on any driver's page. To remove the video itself, edit it on YouTube.",
        };
        var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, BackColor = AppTheme.Background, ForeColor = AppTheme.TextDark };

        foreach (var (id, label) in races)
        {
            list.Items.Add(label, hidden.Contains(id));
        }

        var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        bar.Controls.Add(cancel);
        bar.Controls.Add(ok);
        form.Controls.Add(list);
        form.Controls.Add(note);
        form.Controls.Add(bar);
        form.AcceptButton = ok;
        form.CancelButton = cancel;

        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        for (var i = 0; i < races.Count; i++)
        {
            var want = list.GetItemChecked(i);

            if (want != hidden.Contains(races[i].Id))
            {
                stream.SetRaceHidden(races[i].Id, want);
            }
        }
    }
}
