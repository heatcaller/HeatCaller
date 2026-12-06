namespace HeatCaller;

/// <summary>Turn the local web server on/off, set the port and the remote, check-in and manager PINs, and see the URLs to open on other devices.</summary>
public sealed partial class WebServerControl : UserControl
{
    private readonly WebServerService _server;
    private readonly AppSettings _settings;
    private readonly Action _openBigScreen;
    private readonly RelayPublisher _relay;

    /// <summary>The app's undo, for the column pickers. Null when the host didn't pass one.</summary>
    private readonly UndoService? _undo;

    private readonly NumericUpDown _numPort = new();
    private readonly TextBox _txtPin = new();
    private readonly TextBox _txtCheckInPin = new();
    private readonly TextBox _txtAnnouncerPin = new();
    private readonly TextBox _txtManagerPin = new();
    private readonly CheckBox _chkAllowResultEditing = new ThemedCheckBox();
    private readonly CheckBox _chkShowPins = new ThemedCheckBox();
    private readonly Button _btnStart = new();
    private readonly Button _btnStop = new();

    /// <summary>"Start the server automatically when the app opens" - a field so a first good Start can tick it (setup plan A2).</summary>
    private readonly CheckBox _chkAutoStart = new ThemedCheckBox();

    /// <summary>
    /// The one-off administrator step phones need - see NetworkSetup. Not
    /// enabled while it runs: it opens a UAC prompt, and a second press
    /// behind that prompt would open another.
    /// </summary>
    private readonly Button _btnSetUpPhonePages = new();

    /// <summary>Whether the phone-pages setup is waiting on the administrator prompt or on netsh.</summary>
    private bool _settingUpPhonePages;
    private readonly Label _lblStatus = new();
    private readonly Label _lblLastAction = new();
    private readonly TextBox _txtRemoteUrl = new();
    private readonly TextBox _txtCheckInUrl = new();
    private readonly TextBox _txtManageUrl = new();
    private readonly TextBox _txtAnnouncerUrl = new();
    private readonly TextBox _txtBroadcastUrl = new();

    /// <summary>
    /// STREAM OVERLAYS (14 Nov 2026, stream overlay plan section 3): pick a
    /// layout - a preset or one of the club's own - and copy its address
    /// into OBS, or preview it with a made-up race (?demo=1).
    /// </summary>
    private readonly ComboBox _cmbStreamOverlay = new();
    private readonly TextBox _txtStreamUrl = new();
    private readonly Button _btnPreviewStream = new() { Text = "Preview" };

    /// <summary>The preview as a phone viewer sees it (overlay plan 6.8): the whole picture at 390 px wide.</summary>
    private readonly Button _btnPhoneStream = new() { Text = "Phone view" };
    private readonly Label _lblStreamAbout = new();

    /// <summary>How a junior's name shows on the stream (overlay plan 7.5): "Mia K", "Mia" or in full.</summary>
    private readonly ComboBox _cmbJuniorNames = new();
    private static readonly (string Rule, string Words)[] JuniorNameChoices =
    {
        (JuniorNames.Initial, "First name and initial (Mia K)"),
        (JuniorNames.First, "First name only (Mia)"),
        (JuniorNames.Full, "Full name"),
    };

    /// <summary>The club's own layouts, for the drop-down after the presets - set by MainForm (section 4).</summary>
    internal Func<IReadOnlyList<OverlayLayout>>? CustomOverlays { get; set; }

    /// <summary>The club's own layouts, for the editor (section 4) - set by MainForm.</summary>
    internal OverlayStore? Overlays { get; set; }

    private readonly Button _btnEditStream = new() { Text = "Edit..." };

    // WHY (1 Dec 2026, asked for by Asher): this page had an "Off this
    // Wi-Fi" card - the relay's one line and Club Website Settings... - a
    // second, smaller copy of what the Club Website page says, one click
    // away in the sidebar. Gone; the timer stays for the manager's line.
    private readonly System.Windows.Forms.Timer _relayTick = new();

    /// <summary>What this page keeps in step with the text size - see TextSize.</summary>
    private readonly TextSize _textSize = new();

    /// <summary>
    /// The page at a glance, over the cards (17 Nov 2026, page jazz-up):
    /// whether the server is running, the address phones use, whether the
    /// remote has a PIN, and how many stream overlays there are to pick.
    /// </summary>
    private readonly StatTile[] _tiles = { new(), new(), new(), new() };
    private static readonly string[] TileCaptions = { "Server", "Address", "Remote PIN", "Stream overlays" };

    /// <summary>The streaming addresses' card and grid, built with the phone pages' - see BuildUrlCard.</summary>
    private Section? _streamCard;
    private FieldGrid? _streamGrid;

    /// <summary>The PIN boxes and the address boxes at the normal text size.</summary>
    private const int PinBoxWidth = 130;
    private const int UrlBoxWidth = 420;

    public WebServerControl(
        WebServerService server,
        AppSettings settings,
        Action openBigScreen,
        RelayPublisher relay,
        UndoService? undo = null)
    {
        _undo = undo;
        _server = server;
        _settings = settings;
        _openBigScreen = openBigScreen;
        _relay = relay;

        Dock = DockStyle.Fill;

        // The body face, worn rather than set once, so it follows the text
        // size - see TextSize.
        //
        // No MinimumSize: the 820x700 floor was honoured over the size the
        // page was given, and a small window lost the bottom of the page. A
        // short window scrolls the page instead (PageStack).
        _textSize.Wear(this, () => AppTheme.BodyFont);

        BuildLayout();

        // The three PIN boxes are saved as soon as somebody is done with
        // them, not only when Start Server is pressed. The Manager PIN in
        // particular is read straight from the settings by the relay - the
        // Club Website page's "Set Manager PIN..." sends people here to set
        // it - and a club that only reaches the manager through the relay
        // has no reason ever to start the LAN server, so a PIN that waited
        // for Start was never stored, never published, and gone after a
        // restart. Leave covers clicking or tabbing away; Validated covers
        // the window closing while the caret is still in a box, which
        // validates the focused control without moving focus off it.
        foreach (var box in new[] { _txtPin, _txtAnnouncerPin, _txtCheckInPin, _txtManagerPin })
        {
            box.Leave += (_, _) => SavePins();
            box.Validated += (_, _) => SavePins();
        }

        // And when the page goes out of sight - another page picked in the
        // sidebar - in case focus never left the box on the way.
        VisibleChanged += (_, _) =>
        {
            if (!Visible)
            {
                SavePins();
            }
        };

        UpdateUi();
        RefreshLastAction();

        // Two seconds is plenty: this is a reassurance line, not an
        // instrument. The Club Website page ticks once a second because that is
        // where somebody watches it while fixing something.
        _relayTick.Interval = 2000;
        _relayTick.Tick += (_, _) => RefreshLastAction();
        _relayTick.Start();

        // No auto-start here any more - see AutoStartIfConfigured.
    }

    /// <summary>The page's own face changed - handed the body face at a new text size - so everything else it keeps in step follows. See TextSize.</summary>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _textSize.Apply();
    }

    /// <summary>A new text size, reaching this page through its parent's font - the only way it does, since the page wears a face of its own. See TextSize.</summary>
    protected override void OnParentFontChanged(EventArgs e)
    {
        base.OnParentFontChanged(e);
        _textSize.Apply();
    }

    /// <summary>
    /// Starts the server if the settings say to. Called by the host once
    /// its window has been shown.
    ///
    /// It used to happen in this constructor, which runs inside the main
    /// window's constructor - so the server was answering phones before
    /// there was a window to hand their requests to. A flag thrown from
    /// the remote in those seconds was answered "sent" and went nowhere.
    /// </summary>
    public void AutoStartIfConfigured()
    {
        if (_settings.WebServerAutoStart && !_server.IsRunning)
        {
            StartServer(silent: true);
        }
    }

    /// <summary>
    /// The intro, then three cards down the page. Server: the port and the
    /// two PINs, with Show PINs under them, what the PINs are for, starting
    /// with the app, and Start and Stop with what the server is doing beside
    /// them. Race-day manager: its PIN - in the same caption column as the
    /// server's, so the three PIN boxes line up down the page - its one
    /// switch, what it is, and what it last did. Then the five addresses,
    /// each with its Copy and QR code buttons. Under the cards the column
    /// pickers and Open Big Screen, the note on the crowd-screen look, and
    /// the relay's line with the way to the Club Website page. On the layout
    /// pieces (LayoutPieces.cs), so nothing is placed by hand; the page
    /// scrolls when it is taller than the window (PageStack).
    ///
    /// It used to be placed in pixels down a 780px column, each block
    /// measured from the one above it: the group boxes sized to what they
    /// held once, at build, Start and Stop pinned to the Server group's
    /// right-hand edge, the check-in PIN's caption worked out backwards from
    /// the remote's box, the address boxes clamped between 200px and 420px
    /// with their buttons worked out beside them - and an 820x700 floor the
    /// page kept however small its window. Every font was set once, so
    /// nothing followed the text size.
    /// </summary>
    private void BuildLayout()
    {
        var lblIntro = new Label
        {
            Text = "Serves pages to any device on the same Wi-Fi: a phone remote for throwing flags, "
                 + "a self check-in page for drivers, a race-day manager for entries, the program and results, and "
                 + "overlays for streaming.",
            AutoSize = true,
            ForeColor = AppTheme.TextMuted,
        };

        var server = BuildServerCard(out var serverGrid);
        var manager = BuildManagerCard(out var managerGrid);
        var urls = BuildUrlCard(out var urlGrid);

        // --- The screens' columns, and the Big Screen ---

        var btnWebColumns = new Button { Text = "Choose Web Columns..." };
        btnWebColumns.Click += (_, _) =>
        {
            using var form = new KpiPickerForm("Results table overlay", _settings.WebKpis, KpiCatalog.DefaultWeb);
            if (form.ShowDialog(this) == DialogResult.OK)
            {
                // The picker's Restore Defaults lands here too, so the old
                // list is kept for Undo. Settings only - the page reads them
                // live when it serves.
                var before = _settings.WebKpis.ToList();
                if (!before.SequenceEqual(form.SelectedKeys))
                {
                    _undo?.Capture("Change the Results table overlay columns", () =>
                    {
                        _settings.WebKpis = before.ToList();
                        _settings.Save();
                    });
                }

                _settings.WebKpis = form.SelectedKeys;
                _settings.Save();
            }
        };

        var btnBigScreenColumns = new Button { Text = "Choose Big Screen Columns..." };
        btnBigScreenColumns.Click += (_, _) =>
        {
            using var form = new KpiPickerForm("Big Screen", _settings.BigScreenKpis, KpiCatalog.DefaultBigScreen);
            if (form.ShowDialog(this) == DialogResult.OK)
            {
                var before = _settings.BigScreenKpis.ToList();
                if (!before.SequenceEqual(form.SelectedKeys))
                {
                    _undo?.Capture("Change the Big Screen columns", () =>
                    {
                        _settings.BigScreenKpis = before.ToList();
                        _settings.Save();
                    });
                }

                _settings.BigScreenKpis = form.SelectedKeys;
                _settings.Save();
            }
        };

        var btnOpenBigScreen = new Button { Text = "Open Big Screen" };
        btnOpenBigScreen.Click += (_, _) => _openBigScreen();

        // Where the old "Use the Synthwave palette on the Big Screen" box
        // was. The Big Screen's colours are the crowd-screen look now, one
        // choice shared with these pages and the online ones, so a second
        // switch here could only disagree with it.
        var lblLooksNote = new Label
        {
            Text = "The Big Screen and these pages use the crowd-screen look set in the Looks card on the Themes page.",
            AutoSize = true,
            ForeColor = AppTheme.TextMuted,
        };

        _textSize.Wear(lblLooksNote, () => AppTheme.SmallFont);

        var lblColumnsHint = new Label
        {
            Text = "Column changes apply immediately on the web pages, and the next time the Big Screen is opened.",
            AutoSize = true,
            ForeColor = AppTheme.TextMuted,
        };

        _textSize.Wear(lblColumnsHint, () => AppTheme.SmallFont);

        // --- The page ---

        var page = new PageStack();

        // --- The tiles: the page at a glance ---

        for (var i = 0; i < _tiles.Length; i++)
        {
            _textSize.Wear(_tiles[i].Value, () => AppTheme.TitleFont);
            _textSize.Wear(_tiles[i].Caption, () => AppTheme.MicroFont);
            _tiles[i].Set("-", TileCaptions[i]);
        }

        // --- The Big Screen ---

        var bigScreen = new Section("Big Screen");

        bigScreen.Add(Hint("The crowd screen for a TV in the pits, and the columns it and the Results table overlay show."));
        bigScreen.Add(new ButtonBar().With(btnWebColumns, btnBigScreenColumns, btnOpenBigScreen), gapBelow: UiLayout.RowGap);
        bigScreen.Add(lblLooksNote, gapBelow: UiLayout.HintGap);
        bigScreen.Add(lblColumnsHint, gapBelow: 0);

        page.Add(lblIntro);
        page.Add(new TileStrip(_tiles), gapBelow: UiLayout.SectionGap);
        page.Add(server);
        page.Add(manager);
        page.Add(urls);
        page.Add(_streamCard!);
        page.Add(bigScreen, gapBelow: 0);

        Controls.Add(page);

        // Once the fields are on the page and wear its face - what they are
        // measured in.
        //
        // One caption column for the server's PINs and the manager's, so
        // the three PIN boxes line up down the page as they are read.
        // (22 Oct 2026, page tidy): the addresses' grid was left out, so its
        // boxes started at a different x from the PIN boxes above them.
        _textSize.Keep(SizeFields);
        _textSize.Keep(() => FieldGrid.LineUp(new[] { serverGrid, managerGrid, urlGrid, _streamGrid! }));
    }

    /// <summary>A line of help in the small muted type the app's hints use, in that face at every text size.</summary>
    private Label Hint(string text) =>
        _textSize.Wear(new Label { Text = text, AutoSize = true, ForeColor = AppTheme.TextMuted }, () => AppTheme.SmallFont);

    /// <summary>
    /// What the Remote PIN tile says, and whether that is good news: "Set"
    /// only for a PIN the remote will take (WebServerService.IsUsableRemotePin),
    /// "Not set" when there is none, "Too short" for under four digits, and
    /// "Digits only" for one with anything but digits in it.
    /// </summary>
    internal static (string Text, bool Ok) RemotePinTile(string? pin)
    {
        var trimmed = (pin ?? string.Empty).Trim();
        if (trimmed.Length == 0) return ("Not set", false);
        if (WebServerService.IsUsableRemotePin(trimmed)) return ("Set", true);
        return trimmed.All(char.IsAsciiDigit) ? ("Too short", false) : ("Digits only", false);
    }

    /// <summary>The tiles over the cards - see _tiles. Run with UpdateUi, and when the overlays are listed again.</summary>
    private void ShowTiles()
    {
        var running = _server.IsRunning;

        // 1 Dec 2026 (L7): a server for this laptop only isn't "Running" for the phones the tiles are about.
        var thisLaptopOnly = running && _server.ThisLaptopOnly;
        _tiles[0].Set(thisLaptopOnly ? "This laptop only" : running ? "Running" : "Stopped", TileCaptions[0]);
        _tiles[0].Value.ForeColor = thisLaptopOnly ? AppTheme.Warning : running ? AppTheme.Success : AppTheme.TextMuted;

        // The address without its scheme or the slash after it: what a
        // volunteer reads out to somebody typing it into a phone.
        var address = running && !thisLaptopOnly ? _server.LocalUrl().Replace("http://", string.Empty).TrimEnd('/') : "-";
        _tiles[1].Set(address, TileCaptions[1]);

        // WHY (23 Nov 2026, bug hunt 24): the tile used to read "Set" for any
        // PIN of four or more characters, so "race1" or "12 34" showed Set in
        // the normal colour while the remote refused every command from the
        // phone. It now uses the server's own rule (RemotePinTile).
        var (pinText, pinOk) = RemotePinTile(_settings.WebServerPin);
        _tiles[2].Set(pinText, TileCaptions[2]);
        _tiles[2].Value.ForeColor = pinOk ? AppTheme.TextDark : AppTheme.Warning;

        var yours = _cmbStreamOverlay.Items.OfType<StreamOverlayItem>().Count(i => !i.Layout.BuiltIn);
        var all = _cmbStreamOverlay.Items.Count;
        _tiles[3].Set(all == 0 ? "-" : yours == 0 ? all.ToString() : $"{all} ({yours} yours)", TileCaptions[3]);
    }

    /// <summary>
    /// The port and the remote and check-in PINs, one caption column, with
    /// Show PINs under them; what the PINs are for; starting with the app;
    /// and Start and Stop with the status line at the end of their line - or
    /// on a line of its own when it no longer fits there (FieldRow).
    /// </summary>
    private Section BuildServerCard(out FieldGrid grid)
    {
        _numPort.Minimum = 1024;
        _numPort.Maximum = 65535;
        _numPort.Value = Math.Clamp(_settings.WebServerPort, 1024, 65535);

        // WHY (20 Oct 2026): the port used to be saved only when Start was
        // pressed. 'Set up phone pages' sets Windows up for the port in this
        // box, but auto-start reads the saved one - so a club that changed
        // the port, set it up and closed the app came back to a server on
        // the old port, with no permission or firewall rule for it. Now it is
        // saved as it changes, the same way the auto-start box is. Hooked up
        // after the saved value is loaded above, so loading it saves nothing;
        // never while the server runs (the box is disabled then anyway).
        _numPort.ValueChanged += (_, _) =>
        {
            if (!_server.IsRunning && _settings.WebServerPort != (int)_numPort.Value)
            {
                _settings.WebServerPort = (int)_numPort.Value;
                _settings.Save();
            }
        };

        _txtPin.Text = _settings.WebServerPin;
        _txtPin.PlaceholderText = "4+ digits";
        _txtPin.UseSystemPasswordChar = true;

        // The iPad Announcer's own PIN (6 Dec 2026, Asher, iPad Announcer plan
        // section 5), next to the remote's: neither one opens the other's page.
        _txtAnnouncerPin.Text = _settings.WebServerAnnouncerPin;
        _txtAnnouncerPin.PlaceholderText = "4+ digits";
        _txtAnnouncerPin.UseSystemPasswordChar = true;

        // A row of its own, under the remote's. Its caption is the longest,
        // and sets the caption column, so the boxes line up under each
        // other however long it turns out to be.
        _txtCheckInPin.Text = _settings.WebServerCheckInPin;
        _txtCheckInPin.PlaceholderText = "blank = open";
        _txtCheckInPin.UseSystemPasswordChar = true;

        // Hidden by default: this page is the one on the laptop screen at
        // the desk, where drivers queue to check in.
        _chkShowPins.Text = "Show PINs";
        _chkShowPins.AutoSize = true;
        _chkShowPins.CheckedChanged += (_, _) =>
        {
            _txtPin.UseSystemPasswordChar = !_chkShowPins.Checked;
            _txtAnnouncerPin.UseSystemPasswordChar = !_chkShowPins.Checked;
            _txtCheckInPin.UseSystemPasswordChar = !_chkShowPins.Checked;
            _txtManagerPin.UseSystemPasswordChar = !_chkShowPins.Checked;
        };

        grid = new FieldGrid();

        grid.AddRow("Port:", _numPort);
        grid.AddRow("Remote PIN:", _txtPin);
        grid.AddRow("Announcer PIN:", _txtAnnouncerPin);
        grid.AddRow("Check-in PIN (optional):", _txtCheckInPin);
        grid.AddField(_chkShowPins);

        var lblPinHint = new Label
        {
            Text = "The race remote only works with a PIN of four or more digits, or anybody on the venue's Wi-Fi "
                 + "could throw flags. The Announcer screen for a tablet needs its own PIN, four or more digits. "
                 + "The check-in PIN goes on the wall for drivers, so never make it the remote's. "
                 + "Live results are always open. Ten wrong PINs from one phone make it wait five minutes. The port "
                 + "and PINs can only be changed while the server is stopped.",
            AutoSize = true,
            ForeColor = AppTheme.TextMuted,
        };

        _textSize.Wear(lblPinHint, () => AppTheme.SmallFont);

        var chkAutoStart = _chkAutoStart;
        chkAutoStart.Text = "Start the server automatically when the app opens";
        chkAutoStart.AutoSize = true;
        chkAutoStart.Checked = _settings.WebServerAutoStart;

        chkAutoStart.CheckedChanged += (_, _) =>
        {
            _settings.WebServerAutoStart = chkAutoStart.Checked;

            // Somebody has decided, either way: never tick it for them after this.
            _settings.WebServerAutoStartOffered = true;
            _settings.Save();
        };

        _btnStart.Text = "Start Server";
        _btnStart.Click += (_, _) => StartServer(silent: false, offerSetUp: true);

        _btnStop.Text = "Stop Server";
        _btnStop.Click += (_, _) =>
        {
            _server.Stop();
            UpdateUi();
        };

        _btnSetUpPhonePages.Text = "Set up phone pages";
        _btnSetUpPhonePages.Click += BtnSetUpPhonePages_Click;

        // At the end of the buttons' line, cut short with "..." rather than
        // wrapped - or on a line of its own when it no longer fits there
        // (FieldRow).
        _lblStatus.AutoSize = false;
        _lblStatus.AutoEllipsis = true;
        _textSize.Wear(_lblStatus, () => AppTheme.BoldFont);

        var run = new FieldRow();

        run.Add(null, new ButtonBar().With(_btnStart, _btnStop, _btnSetUpPhonePages));
        run.AddLast(null, _lblStatus, () => _lblStatus.GetPreferredSize(Size.Empty).Width);

        var card = new Section("Server");

        card.Add(Hint("Turns the pages below on, for phones, tablets and OBS on this laptop's Wi-Fi."));
        card.Add(grid);
        card.Add(lblPinHint);
        card.Add(chkAutoStart, stretch: false);
        card.Add(run, gapBelow: 0);

        return card;
    }

    /// <summary>
    /// The race-day manager's own PIN and its one policy switch. Kept apart
    /// from the Server card above: it guards a whole phone page - entries,
    /// programme, race control, results - not just a couple of fields, and
    /// it is new enough that most clubs will never open it, so it earns its
    /// own explanation rather than a third row wedged into the server's.
    /// </summary>
    private Section BuildManagerCard(out FieldGrid grid)
    {
        _txtManagerPin.Text = _settings.ManagerPin;
        _txtManagerPin.PlaceholderText = "6+ digits";
        _txtManagerPin.UseSystemPasswordChar = true;

        grid = new FieldGrid();

        grid.AddRow("Manager PIN:", _txtManagerPin);

        _chkAllowResultEditing.Text = "Allow corrections to saved results";
        _chkAllowResultEditing.AutoSize = true;
        _chkAllowResultEditing.Checked = _settings.AllowResultEditing;

        _chkAllowResultEditing.CheckedChanged += (_, _) =>
        {
            _settings.AllowResultEditing = _chkAllowResultEditing.Checked;
            _settings.Save();
        };

        var lblManagerHint = new Label
        {
            Text = "A fuller phone page than the remote: it can add and edit drivers, check people in, build the "
                 + "program, start races, throw flags and, with the box above ticked, correct a saved result. It "
                 + "refuses every request until its PIN is six or more digits, so give it only to people you'd "
                 + "trust with the laptop. Like the PINs above, ten wrong tries mean a five-minute wait, and it can "
                 + "only be changed while the server is stopped.",
            AutoSize = true,
            ForeColor = AppTheme.TextMuted,
        };

        _textSize.Wear(lblManagerHint, () => AppTheme.SmallFont);

        _lblLastAction.Text = "Race-day manager - no changes yet this session.";
        _lblLastAction.AutoSize = true;
        _lblLastAction.ForeColor = AppTheme.TextMuted;
        _textSize.Wear(_lblLastAction, () => AppTheme.SmallFont);

        var card = new Section("Race-day manager (phone)");

        card.Add(grid);
        card.Add(_chkAllowResultEditing, stretch: false);
        card.Add(lblManagerHint);
        card.Add(_lblLastAction, gapBelow: 0);

        return card;
    }

    /// <summary>
    /// The addresses, their captions in one column, each box followed
    /// by its Copy and QR code buttons - which go under the box when the
    /// line is too narrow for them (FieldGrid.Inline) - and a note under
    /// them.
    ///
    /// Live Results and the phone coach page were taken off the LAN (13 Nov
    /// 2026) and their rows with them. The OBS overlay row (/overlay, the
    /// results table) went on 29 Nov 2026; the address still answers.
    /// </summary>
    private Section BuildUrlCard(out FieldGrid grid)
    {
        var btnCopyRemote = new Button { Text = "Copy" };
        var btnQrRemote = new Button { Text = "QR code" };
        var btnCopyCheckIn = new Button { Text = "Copy" };
        var btnQrCheckIn = new Button { Text = "QR code" };
        var btnCopyManage = new Button { Text = "Copy" };
        var btnQrManage = new Button { Text = "QR code" };
        var btnCopyAnnouncer = new Button { Text = "Copy" };
        var btnQrAnnouncer = new Button { Text = "QR code" };
        var btnCopyBroadcast = new Button { Text = "Copy" };

        foreach (var box in new[] { _txtRemoteUrl, _txtCheckInUrl, _txtManageUrl, _txtAnnouncerUrl, _txtBroadcastUrl })
        {
            box.ReadOnly = true;
        }

        // One column for every caption, as wide as the widest - which is
        // what makes the five boxes line up rather than each starting
        // wherever its own caption happened to end.
        grid = new FieldGrid();

        grid.AddRow("Phone remote:", FieldGrid.Inline(_txtRemoteUrl, btnCopyRemote, btnQrRemote));
        grid.AddRow("Driver check-in:", FieldGrid.Inline(_txtCheckInUrl, btnCopyCheckIn, btnQrCheckIn));
        grid.AddRow("Race manager:", FieldGrid.Inline(_txtManageUrl, btnCopyManage, btnQrManage));
        // The iPad Announcer's address (6 Dec 2026, Asher, iPad Announcer plan):
        // the PIN alone gave the announcer nothing to open it with.
        grid.AddRow("Announcer:", FieldGrid.Inline(_txtAnnouncerUrl, btnCopyAnnouncer, btnQrAnnouncer));

        // The streaming addresses in a card of their own under the phone
        // pages' (17 Nov 2026, page jazz-up), their captions in the same
        // column - see BuildLayout.
        var phoneGrid = grid;
        grid = new FieldGrid();

        var btnCopyStream = new Button { Text = "Copy" };
        _txtStreamUrl.ReadOnly = true;
        _cmbStreamOverlay.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbStreamOverlay.SelectedIndexChanged += (_, _) => ShowStreamOverlay();
        FillStreamOverlays();

        _lblStreamAbout.AutoSize = true;
        _lblStreamAbout.ForeColor = AppTheme.TextMuted;
        _textSize.Wear(_lblStreamAbout, () => AppTheme.SmallFont);

        grid.AddRow("Stream overlay:", FieldGrid.Inline(_cmbStreamOverlay, _btnEditStream));
        _btnEditStream.Click += (_, _) => EditStreamOverlays();
        grid.AddHint(_lblStreamAbout);
        grid.AddRow("Its address:", FieldGrid.Inline(_txtStreamUrl, btnCopyStream, _btnPreviewStream, _btnPhoneStream));
        btnCopyStream.Click += (_, _) => CopyIfPresent(_txtStreamUrl.Text);
        _btnPhoneStream.Click += (_, _) =>
        {
            if (_txtStreamUrl.Text.Length > 0)
            {
                AppSupport.Open(_txtStreamUrl.Text + "?demo=1&phone=1");
            }
        };
        _btnPreviewStream.Click += (_, _) =>
        {
            if (_txtStreamUrl.Text.Length > 0)
            {
                AppSupport.Open(_txtStreamUrl.Text + "?demo=1");
            }
        };

        _cmbJuniorNames.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var (_, words) in JuniorNameChoices)
        {
            _cmbJuniorNames.Items.Add(words);
        }

        _cmbJuniorNames.SelectedIndex = Math.Max(0, Array.FindIndex(JuniorNameChoices, c => c.Rule == JuniorNames.Rule(_settings.JuniorNamesOnStream)));
        _cmbJuniorNames.SelectedIndexChanged += (_, _) =>
        {
            var rule = JuniorNameChoices[Math.Max(0, _cmbJuniorNames.SelectedIndex)].Rule;

            if (rule != JuniorNames.Rule(_settings.JuniorNamesOnStream))
            {
                _settings.JuniorNamesOnStream = rule;
                _settings.Save();
            }
        };

        grid.AddRow("Junior drivers:", _cmbJuniorNames);
        grid.AddHint("How an under-18's name shows on every stream overlay and its captions. A stream is public; the room and their own night keep the full name.");

        // WHY (29 Nov 2026, Asher): the OBS overlay row is gone. It sat next to
        // Broadcast graphics and looked like a second way to do the same job,
        // with a Wi-Fi address that broke a saved OBS source whenever the
        // venue's Wi-Fi gave the laptop a new address. /overlay still answers,
        // so a source already pointed at it keeps working, and the results
        // table is still on offer as the Results table stream overlay.

        // The broadcast graphics for a stream - see WebServerService.Camera.
        grid.AddRow("Broadcast graphics:", FieldGrid.Inline(_txtBroadcastUrl, btnCopyBroadcast));

        btnCopyRemote.Click += (_, _) => CopyIfPresent(_txtRemoteUrl.Text);
        btnCopyCheckIn.Click += (_, _) => CopyIfPresent(_txtCheckInUrl.Text);
        btnCopyManage.Click += (_, _) => CopyIfPresent(_txtManageUrl.Text);
        btnCopyAnnouncer.Click += (_, _) => CopyIfPresent(_txtAnnouncerUrl.Text);
        btnCopyBroadcast.Click += (_, _) => CopyIfPresent(_txtBroadcastUrl.Text);

        btnQrRemote.Click += (_, _) => ShowPoster(
            _txtRemoteUrl.Text, "RACE REMOTE", "Scan to control the race from your phone. Same Wi-Fi as this laptop.");

        btnQrCheckIn.Click += (_, _) => ShowPoster(
            _txtCheckInUrl.Text, "CHECK IN", "Scan, find your name, tap it. Same Wi-Fi as the timing laptop.");

        btnQrManage.Click += (_, _) => ShowPoster(
            _txtManageUrl.Text, "RACE MANAGER", "Scan, then enter the Manager PIN. Same Wi-Fi as the timing laptop.");

        btnQrAnnouncer.Click += (_, _) => ShowPoster(
            _txtAnnouncerUrl.Text, "ANNOUNCER", "Scan on the announcer's tablet, then enter the Announcer PIN. Same Wi-Fi as the timing laptop.");

        var lblUrlHint = new Label
        {
            Text = "All devices must be on the same Wi-Fi. Stream overlay is the one to paste into OBS as a Browser source "
                 + "(1920 x 1080); Preview shows it with a made-up race. The Broadcast graphics address "
                 + "still works, for sources already set up. The check-in wall poster is Self Check-In Poster on Race Day > Who's Racing.",
            AutoSize = true,
            ForeColor = AppTheme.TextMuted,
        };

        _textSize.Wear(lblUrlHint, () => AppTheme.SmallFont);

        var stream = new Section("Streaming in OBS");

        stream.Add(Hint("Paste one of these into OBS as a Browser source. They work while the server is running."));
        stream.Add(grid);
        stream.Add(lblUrlHint, gapBelow: 0);

        _streamCard = stream;
        _streamGrid = grid;
        grid = phoneGrid;

        var card = new Section("Phone and tablet pages");

        card.Add(Hint("Scan a QR code or copy an address onto a phone on the same Wi-Fi. They show once the server is running."));
        card.Add(grid, gapBelow: 0);

        return card;
    }

    /// <summary>
    /// The fields' widths at the text size in use. The port box is as wide
    /// as its five digits and its arrows need, and never narrower than a
    /// number box was at the normal text size; the PIN boxes and the address
    /// boxes are the width they were at the normal text size, at this size -
    /// an address is a few dozen characters, and a box across the page for
    /// it would push its buttons out to the far edge.
    ///
    /// Run again when the text size changes (TextSize.Keep).
    /// </summary>
    /// <summary>
    /// The one-off administrator step: a URL reservation and a firewall rule,
    /// so phones on the track's Wi-Fi can reach these pages. Asks first,
    /// because it opens a UAC prompt and a volunteer who did not expect one
    /// will answer No to it.
    ///
    /// Why there is a button at all: both changes are administrator-only, so
    /// a per-user installer cannot make them, and the alternative is a
    /// volunteer pasting two netsh commands into an admin Command Prompt on a
    /// race night. See NetworkSetup.
    /// </summary>
    private void BtnSetUpPhonePages_Click(object? sender, EventArgs e) => SetUpPhonePages(askFirst: true);

    /// <param name="askFirst">False straight after Start Server's own question, which already asked.</param>
    private async void SetUpPhonePages(bool askFirst)
    {
        if (_settingUpPhonePages)
        {
            return;
        }

        // The port the server is on while it runs (the box can't change then).
        var port = _server.IsRunning ? _server.Port : (int)_numPort.Value;

        // WHY (1 Dec 2026, Asher: "is this needed to stream from a second pc
        // or only the local screens"): it said phones only, but an OBS on a
        // second PC loads its graphics from this laptop the same way, so a
        // club streaming from one skipped it and got the camera with no
        // graphics. It now names both.
        var answer = !askFirst ? DialogResult.OK : AppDialog.Show(this,
            "Windows needs two one-off changes before other devices on this network - phones, and "
            + "OBS on a second PC - can open HeatCaller's pages: permission for the app to accept "
            + $"connections on port {port}, and a firewall rule to let them through.\r\n\r\n"
            + "Both need administrator, so Windows will ask you to allow it once. HeatCaller itself "
            + "keeps running as it is - nothing else changes, and this doesn't need doing again "
            + "unless you change the port.\r\n\r\n"
            + NetworkSetup.PrivateNetworkNote,
            "Set up phone pages",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Information);

        if (answer != DialogResult.OK)
        {
            return;
        }

        _settingUpPhonePages = true;
        _btnSetUpPhonePages.Text = "Setting up...";
        UpdateUi();

        NetworkSetup.Result result;

        try
        {
            result = await NetworkSetup.RunAsync(port);
        }
        finally
        {
            _settingUpPhonePages = false;

            // IsDisposed: this page is rebuilt when a soundscape, a venue
            // or Lap times only is applied, and the await above outlives
            // that - the same trap the Kokoro download has to guard against
            // on Voice Settings.
            if (!IsDisposed)
            {
                _btnSetUpPhonePages.Text = "Set up phone pages";
                UpdateUi();
            }
        }

        if (IsDisposed)
        {
            return;
        }

        // The console gets what netsh actually said - it is what a support
        // bundle will be read for if this goes wrong on somebody else's PC -
        // and the dialog gets the sentence.
        if (result.Transcript.Length > 0)
        {
            SessionLog.Write($"[web] Phone pages setup, port {port}:\r\n{result.Transcript}");
        }
        else
        {
            SessionLog.Write($"[web] Phone pages setup, port {port}: {result.Message}");
        }

        // 1 Dec 2026: a server running for this laptop only is opened to
        // phones and other PCs at once, with no restart (OpenToOtherDevices).
        if (result.Done && _server.ThisLaptopOnly && !_server.OpenToOtherDevices(out var openError))
        {
            result = new NetworkSetup.Result(false,
                $"Windows gave the permission, but the server couldn't open to other devices ({openError}). Stop the server and start it again.",
                result.Transcript);
        }

        UpdateUi();

        if (!result.Done)
        {
            // The commands themselves, so somebody with an admin account can
            // run them by hand - the fallback this button was meant to
            // replace, not remove.
            SessionLog.Write("[web] The two commands, for an admin Command Prompt:\r\n" + NetworkSetup.BothCommands(port));
        }

        AppDialog.Show(this,
            result.Message,
            result.Done ? "Phone pages are set up" : "Phone pages aren't set up",
            MessageBoxButtons.OK,
            result.Done ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void SizeFields()
    {
        var digits = new string('0', ((int)_numPort.Maximum).ToString().Length);
        var port = Math.Max(
            UiLayout.AtTextSize(UiLayout.NumericWidth),
            TextRenderer.MeasureText(digits, Font).Width + SystemInformation.VerticalScrollBarWidth + 12 + UpDownButtonsSkin.Extra);

        var pin = UiLayout.AtTextSize(PinBoxWidth);
        var url = UiLayout.AtTextSize(UrlBoxWidth);

        Fit(_numPort, port);

        foreach (var box in new[] { _txtPin, _txtAnnouncerPin, _txtCheckInPin, _txtManagerPin })
        {
            Fit(box, pin);
        }

        foreach (var box in new[] { _txtRemoteUrl, _txtCheckInUrl, _txtManageUrl, _txtAnnouncerUrl, _txtBroadcastUrl, _txtStreamUrl })
        {
            Fit(box, url);
        }

        Fit(_cmbStreamOverlay, url);
        Fit(_cmbJuniorNames, url);

        // Only when it changed: a new width lays the grid out again.
        static void Fit(Control field, int width)
        {
            if (field.Width != width)
            {
                field.Width = width;
            }
        }
    }

    private void CopyIfPresent(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            // Caught (17 Oct 2026, Bug Hunt 8, A18-1): a clipboard another
            // program is holding throws, and on a button click that was the
            // "Unexpected error" crash dialog. Every other copy in the app
            // already catches it.
            try
            {
                Clipboard.SetText(text);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                AppDialog.Show(this,
                    "Couldn't copy - another program is using the clipboard. Try again.",
                    "Not copied",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }
    }

    /// <summary>
    /// Copies the three PIN boxes, trimmed, into the settings and saves
    /// them - but only when one of them actually differs, so tabbing
    /// through the page does not rewrite settings.json each time. A changed
    /// Manager PIN is also handed to the relay publisher at once: the relay
    /// manager checks every request against it, and a PIN changed to clear
    /// a relay lockout should not wait for the next pass to be published.
    ///
    /// Does nothing while the server is running: the boxes are read-only
    /// then, and the PINs saved are the ones it started with.
    /// </summary>
    private void SavePins()
    {
        if (_server.IsRunning)
        {
            return;
        }

        // A changed PIN that is already some racer's personal PIN is not
        // taken (RacerPins.IsHeldByRacer): its box goes back to the PIN
        // saved, the others are saved as usual, and the page says so - in
        // words that don't tell the desk whose PIN it is.
        var refused = new List<string>();

        var pin = Allowed(_txtPin, _settings.WebServerPin, "Remote PIN");
        var announcerPin = Allowed(_txtAnnouncerPin, _settings.WebServerAnnouncerPin, "Announcer PIN");
        var checkInPin = Allowed(_txtCheckInPin, _settings.WebServerCheckInPin, "check-in PIN");
        var managerPin = Allowed(_txtManagerPin, _settings.ManagerPin, "Manager PIN");

        if (refused.Count > 0)
        {
            AppDialog.Show(this,
                $"The {string.Join(" and the ", refused)} you typed can't be used - "
                + (refused.Count == 1 ? "it is" : "they are") + " already in use elsewhere in HeatCaller. "
                + "Choose another. " + (refused.Count == 1 ? "The box has" : "The boxes have") + " been put back to what was saved.",
                "PIN not saved", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        var managerChanged = !string.Equals(_settings.ManagerPin, managerPin, StringComparison.Ordinal);

        if (!managerChanged
            && string.Equals(_settings.WebServerPin, pin, StringComparison.Ordinal)
            && string.Equals(_settings.WebServerAnnouncerPin, announcerPin, StringComparison.Ordinal)
            && string.Equals(_settings.WebServerCheckInPin, checkInPin, StringComparison.Ordinal))
        {
            return;
        }

        _settings.WebServerPin = pin;
        _settings.WebServerAnnouncerPin = announcerPin;
        _settings.WebServerCheckInPin = checkInPin;
        _settings.ManagerPin = managerPin;

        // Set again after a restore whose keys couldn't be had back: check-in
        // may open now, and a PIN cleared after this is the club's own choice
        // (AppSettings.CheckInPinNeedsEntering).
        if (checkInPin.Length > 0)
        {
            _settings.CheckInPinRestored();
        }

        _settings.Save();

        if (managerChanged)
        {
            _relay.SettingsChanged();
        }

        ShowTiles();

        string Allowed(TextBox box, string saved, string name)
        {
            var typed = box.Text.Trim();

            if (string.Equals(typed, saved, StringComparison.Ordinal) || !RacerPins.IsHeldByRacer(_settings, typed))
            {
                return typed;
            }

            refused.Add(name);
            box.Text = saved;
            return saved;
        }
    }

    /// <summary>Starts the server from another page - the Stream page's "Start it" (stream setup plan S1.2).</summary>
    internal void StartServerFromElsewhere() => StartServer(silent: false);

    /// <summary>The server's state changed from elsewhere (the Stream page let other devices in): the page shows it.</summary>
    internal void ServerStateChanged()
    {
        if (!IsDisposed)
        {
            UpdateUi();
        }
    }

    /// <summary>What Start Server asks when Windows let it start for this laptop only.</summary>
    internal const string StartedThisLaptopOnlyQuestion =
        "The server started for this laptop only: Windows hasn't given HeatCaller permission to accept connections from "
        + "phones or other PCs yet. OBS on this laptop works as it is.\r\n\r\nSet up phone pages now? Windows will ask you to allow it once.";

    /// <param name="offerSetUp">
    /// The Start Server button itself: a server Windows let start for this
    /// laptop only offers Set up phone pages straight away. Never from the
    /// Stream page's flows, which let the OBS PC in themselves, nor an
    /// auto-start (1 Dec 2026).
    /// </param>
    private void StartServer(bool silent, bool offerSetUp = false)
    {
        // Normally already saved as the boxes were left (pressing Start
        // moves focus off them), but an auto-start or a keyboard shortcut
        // may not have moved it, so saved here too before the server reads
        // them.
        SavePins();

        _server.Pin = _settings.WebServerPin;
        _server.AnnouncerPin = _settings.WebServerAnnouncerPin;
        _server.CheckInPin = _settings.WebServerCheckInPin;
        _server.ManagerPin = _settings.ManagerPin;
        _settings.WebServerPort = (int)_numPort.Value;
        _settings.Save();

        if (!_server.Start((int)_numPort.Value, out var error))
        {
            if (!silent)
            {
                AppDialog.Show(this, error ?? "Couldn't start the server.", "Server didn't start", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        else
        {
            // It worked, so from next week it starts by itself (12 Nov 2026,
            // setup plan A2) - once, and never over a club's own choice.
            if (!silent && !_settings.WebServerAutoStart && !_settings.WebServerAutoStartOffered)
            {
                _chkAutoStart.Checked = true;
                _chkAutoStart.Text = AutoStartTurnedOnCaption;
            }

            if (!silent && PinWarning() is { } warning)
            {
                // Started regardless: live results and check-in are worth
                // having even while the remote is locked. The server logs the
                // same thing to the console for an auto-start nobody watched.
                AppDialog.Show(this, warning, "Server started - check the PINs", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        UpdateUi();

        // WHY (1 Dec 2026, Asher: "heatcaller should recognize that and fix
        // it automatically"): no permission used to be a dialog of netsh
        // commands and no server. It starts for this laptop now, and the
        // press offers the fix (after the PIN warning, so two boxes never
        // stand on each other).
        if (offerSetUp && _server.ThisLaptopOnly
            && AppDialog.Show(this, StartedThisLaptopOnlyQuestion, "Server started for this laptop only", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
        {
            SetUpPhonePages(askFirst: false);
        }
    }

    /// <summary>The auto-start tick's caption once the app has turned it on for the club, so it's plain who did.</summary>
    internal const string AutoStartTurnedOnCaption = "Start the server automatically when the app opens (turned on for you)";

    /// <summary>What is wrong with the PINs as set, in plain words, or null when nothing is.</summary>
    private string? PinWarning()
    {
        if (!WebServerService.IsUsableRemotePin(_server.Pin))
        {
            return "The phone remote will refuse every command until its PIN is four or more digits (numbers only). "
                 + "Stop the server, set the Remote PIN, and start it again.";
        }

        if (_server.CheckInPin.Length > 0 && _server.CheckInPin == _server.Pin)
        {
            return "The check-in PIN is the same as the remote PIN. The check-in PIN goes on the wall for drivers, "
                 + "so anyone who reads it could throw flags too. Stop the server and change one of them.";
        }

        // Blank is left alone here, same as the check-in PIN: the manager is
        // an opt-in page, and most clubs will never set this. Only a PIN
        // that was actually typed in and doesn't meet the bar gets a nudge.
        if (_server.ManagerPin.Length > 0 && !RaceDayService.IsUsableManagerPin(_server.ManagerPin))
        {
            return "The race-day manager will refuse every request until its PIN is six or more digits (numbers "
                 + "only). Stop the server, fix the Manager PIN, and start it again.";
        }

        if (_server.CheckInPin.Length > 0 && _server.CheckInPin == _server.ManagerPin)
        {
            return "The check-in PIN is the same as the manager PIN. The check-in PIN goes on the wall for "
                 + "drivers, so anyone who reads it could edit entries, the program, and saved results too. "
                 + "Stop the server and change one of them.";
        }

        return AnnouncerPinWarning(_server.AnnouncerPin, _server.Pin, _server.CheckInPin, _server.ManagerPin);
    }

    /// <summary>
    /// What is wrong with the Announcer PIN, or null. Blank is left alone: the
    /// iPad Announcer is an opt-in page (6 Dec 2026, Asher, iPad Announcer
    /// plan section 5). One that matches another page's PIN would let
    /// whoever has the iPad into that page, or the other way round.
    /// </summary>
    internal static string? AnnouncerPinWarning(string announcer, string remote, string checkIn, string manager)
    {
        if (announcer.Length == 0)
        {
            return null;
        }

        if (!WebServerService.IsUsableRemotePin(announcer))
        {
            return "The Announcer screen won't open until its PIN is four or more digits (numbers only). "
                 + "Stop the server, fix the Announcer PIN, and start it again.";
        }

        if (announcer == remote)
        {
            return "The Announcer PIN is the same as the remote PIN, so whoever has the announcer's tablet could throw "
                 + "flags too. Stop the server and change one of them.";
        }

        if (announcer == checkIn)
        {
            return "The Announcer PIN is the same as the check-in PIN, which goes on the wall for drivers, so anyone "
                 + "who reads it could silence the PA. Stop the server and change one of them.";
        }

        if (announcer == manager)
        {
            return "The Announcer PIN is the same as the manager PIN. Stop the server and change one of them.";
        }

        return null;
    }

    private void UpdateUi()
    {
        var running = _server.IsRunning;

        _btnStart.Enabled = !running;
        _btnStop.Enabled = running;

        // Allowed whether the server is running or not: the usual way a club
        // finds out it is needed is starting the server and watching every
        // phone time out.
        _btnSetUpPhonePages.Enabled = !_settingUpPhonePages;
        // Enabled, not ReadOnly, for the port: on a NumericUpDown ReadOnly
        // only stops typing, and the spin buttons, the arrow keys and the
        // mouse wheel still change the value. A stray wheel over the box
        // mid-meeting left it showing a port the server was not on, and the
        // next Stop and Start moved the server there - and every QR poster,
        // OBS source and bookmarked phone with it.
        _numPort.Enabled = !running;
        _txtPin.ReadOnly = running;
        _txtAnnouncerPin.ReadOnly = running;
        _txtCheckInPin.ReadOnly = running;
        _txtManagerPin.ReadOnly = running;

        if (running)
        {
            // Says what to do about it, not just what is true. The port goes
            // gray and the three PIN boxes read-only while the server is running -
            // they are read as it starts - and a box that silently will not
            // take a keystroke reads as a broken page rather than as a
            // setting that is locked on purpose.
            // WHY (1 Dec 2026, plans/stream-network-setup-plan.md L7): a
            // server running for this laptop only said Running in green and
            // showed the phone addresses, which no phone could open.
            _lblStatus.Text = _server.ThisLaptopOnly
                ? WebServerService.ThisLaptopOnlyWords
                : $"Running on port {_server.Port} - stop the server to change the port or PINs";
            _lblStatus.ForeColor = _server.ThisLaptopOnly ? AppTheme.Warning : AppTheme.Success;

            var phones = _server.ThisLaptopOnly ? string.Empty : _server.LocalUrl();
            _txtRemoteUrl.Text = phones.Length == 0 ? string.Empty : phones + "remote";
            _txtCheckInUrl.Text = phones.Length == 0 ? string.Empty : phones + "checkin";
            _txtManageUrl.Text = phones.Length == 0 ? string.Empty : phones + "manage";
            _txtAnnouncerUrl.Text = phones.Length == 0 ? string.Empty : phones + "announcer";
            // localhost, not the network address: OBS runs on this PC, and a
            // saved source must not break when the venue's Wi-Fi hands the
            // laptop a different address.
            _txtBroadcastUrl.Text = $"http://localhost:{_server.Port}/broadcast";
        }
        else
        {
            _lblStatus.Text = "Stopped";
            _lblStatus.ForeColor = AppTheme.TextMuted;

            _txtRemoteUrl.Text = string.Empty;
            _txtCheckInUrl.Text = string.Empty;
            _txtManageUrl.Text = string.Empty;
            _txtAnnouncerUrl.Text = string.Empty;
            _txtBroadcastUrl.Text = string.Empty;
        }

        ShowStreamOverlay();
        ShowTiles();
    }

    /// <summary>
    /// G7 (29 Nov 2026, Stream page overhaul): Edit... opens the Studio on the
    /// Stream page, next to What people see, with this row's layout.
    /// </summary>
    public Action<string?>? EditOnStreamPage { get; set; }

    /// <summary>Opens the layout editor on the picked layout, then lists what it leaves.</summary>
    private void EditStreamOverlays()
    {
        if (Overlays is not { } store)
        {
            return;
        }

        var picked = (_cmbStreamOverlay.SelectedItem as StreamOverlayItem)?.Layout.Id;

        if (EditOnStreamPage is { } there)
        {
            there(picked);
            return;
        }

        using var editor = new OverlayEditorForm(store, StreamAddress, picked, _settings);
        editor.ShowDialog(FindForm());
        FillStreamOverlays();
    }

    /// <summary>A layout's address for OBS, or empty while the server is stopped.</summary>
    private string StreamAddress(string id)
    {
        if (!_server.IsRunning)
        {
            return string.Empty;
        }

        // Any loopback address, the laptop's name or its own address is this PC (ObsHost, 28 Nov 2026).
        var elsewhere = !ObsHost.IsThisPc(_settings.VideoObsHost);

        // WHY (30 Nov 2026, bug hunt 26 #23, lookback): for an OBS on
        // another PC this still gave the best guess for phones, which is
        // "localhost" when the laptop has no private address (a cable
        // straight to the OBS PC) - and on the OBS PC that is the OBS PC.
        // It is now the address Set up OBS itself gives OBS: the laptop's
        // own end of the connection already talking to OBS, then the guess,
        // and never localhost. With none to give the box is blank.
        return StreamAddressFor(elsewhere, _server.Port, elsewhere ? _server.UrlForAnotherPc(RelaySettingsControl.Obs?.LocalAddress) : null, id);
    }

    /// <summary>
    /// A layout's address for OBS (bug hunt 26 #23, lookback): localhost
    /// when OBS is on this laptop; else the laptop's address for another PC
    /// (WebServerService.UrlForAnotherPc, ending in "/"), or empty when
    /// there is none to give - never localhost for another PC. Pure.
    /// </summary>
    internal static string StreamAddressFor(bool obsElsewhere, int port, string? forAnotherPc, string id) =>
        !obsElsewhere
            ? $"http://localhost:{port}/overlay/{id}"
            : forAnotherPc is { Length: > 0 }
                ? forAnotherPc + "overlay/" + id
                : string.Empty;

    /// <summary>The presets, then the club's own layouts, keeping the one picked if it is still there.</summary>
    internal void FillStreamOverlays()
    {
        var picked = (_cmbStreamOverlay.SelectedItem as StreamOverlayItem)?.Layout.Id ?? OverlayLayouts.AutoId;
        var layouts = OverlayLayouts.BuiltIns.ToList();

        try
        {
            layouts.AddRange(CustomOverlays?.Invoke() ?? Array.Empty<OverlayLayout>());
        }
        catch
        {
            // The club's own could not be read: the presets still work.
        }

        _cmbStreamOverlay.BeginUpdate();
        _cmbStreamOverlay.Items.Clear();

        foreach (var layout in layouts)
        {
            _cmbStreamOverlay.Items.Add(new StreamOverlayItem(layout));
        }

        _cmbStreamOverlay.EndUpdate();

        var again = _cmbStreamOverlay.Items.Cast<StreamOverlayItem>().ToList().FindIndex(i => i.Layout.Id == picked);
        _cmbStreamOverlay.SelectedIndex = again >= 0 ? again : 0;
        ShowTiles();
    }

    /// <summary>The picked layout's line and address. localhost, as for the broadcast graphics: OBS runs on this PC.</summary>
    private void ShowStreamOverlay()
    {
        var layout = (_cmbStreamOverlay.SelectedItem as StreamOverlayItem)?.Layout;
        // WHY (1 Dec 2026, bug hunt 32 lookback OL2): Edit... on the Results
        // table took the director to the Stream page and opened nothing (the
        // Studio has no graphics of the table's to edit), with no words to
        // say why. It is off for the table now, and the line says so.
        var editable = MainForm.CanEditLook(layout);
        _btnEditStream.Enabled = layout is null || editable;
        _lblStreamAbout.Text = StreamOverlayAbout(layout);

        var running = _server.IsRunning;

        // OBS on another PC (the Race video card's advice: stream from a
        // second PC, never the timing laptop) needs this laptop's network
        // address; OBS on this PC, localhost, which never changes.
        _txtStreamUrl.Text = layout is null ? string.Empty : StreamAddress(layout.Id);
        _btnPreviewStream.Enabled = running && layout is not null;
        _btnPhoneStream.Enabled = running && layout is not null && layout.Id != OverlayLayouts.ResultsId;
    }

    /// <summary>The line under Stream overlay: for the picked layout, and why Edit... is off for the Results table (bug hunt 32 lookback OL2). Pure.</summary>
    internal static string StreamOverlayAbout(OverlayLayout? layout) =>
        layout is null ? string.Empty
        : layout.Id == OverlayLayouts.ResultsId ? layout.About + " It has no graphics of its own to edit."
        : layout.About;

    /// <summary>A layout in the drop-down, shown by its name.</summary>
    private sealed record StreamOverlayItem(OverlayLayout Layout)
    {
        public override string ToString() => Layout.BuiltIn ? Layout.Name : Layout.Name + " (yours)";
    }

    /// <summary>
    /// Opens the scan-to-join poster for one of the URLs.
    ///
    /// Refuses on an empty URL rather than showing an unscannable card:
    /// before the server is running there is no address to encode, and a
    /// code that leads nowhere is worse than being told why.
    /// </summary>
    private void ShowPoster(string url, string heading, string subtitle)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            AppDialog.Show(
                this,
                "Start the web server first - there's no address to put in a code until it's listening.",
                "Nothing to scan yet",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            return;
        }

        // Shown non-modally so the race can carry on behind it - the poster
        // is meant to sit open on a second screen for the whole meeting.
        var poster = new JoinPosterForm(url, heading, subtitle);
        poster.Show(this);
    }

    /// <summary>
    /// What the race-day manager last did from a phone, if anything - the
    /// same reassurance the relay line gives for publishing, so somebody
    /// watching this page can tell a change actually reached the laptop.
    /// </summary>
    private void RefreshLastAction()
    {
        var manager = _server.Manager;

        _lblLastAction.Text = manager?.LastActionUtc is { } utc
            ? $"Race-day manager - last from a phone: {manager.LastAction} ({AppTime.TimeOfDay(utc.ToLocalTime())})"
            : "Race-day manager - no changes yet this session.";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _relayTick.Stop();
            _relayTick.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Handing the desk to a phone (12 Nov 2026, setup plan D8).</summary>
public sealed partial class WebServerControl
{
    /// <summary>
    /// The phone remote's QR code, worded for a deputy: Hold, +1 min, Start
    /// now and Marshals in from their phone while the director races. Starts
    /// the phone pages first when they aren't running, after asking.
    /// </summary>
    public void ShowDeskHandover()
    {
        if (!_server.IsRunning)
        {
            if (AppDialog.Show(this, "The phone pages aren't running, so there's no remote to hand over. Start them now?",
                    "Hand the desk to a phone", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            StartServer(silent: false);
        }

        ShowPoster(_txtRemoteUrl.Text, "HAND THE DESK OVER",
            "Scan to run the starts from your phone - Hold, +1 min, Start now, Marshals in. Then type the Remote PIN. Same Wi-Fi as this laptop.");
    }
}
