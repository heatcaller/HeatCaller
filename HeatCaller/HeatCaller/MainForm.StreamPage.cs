namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE'S NEW PARTS (29 Nov 2026, Asher: "it's a mess right now
/// ... it's confusing", then "Build it"; plans/stream-tab-redesign-plan.md
/// option H with the fix guide): the Graphics panel beside What people see,
/// the program picture, the scene buttons, the one main button's actions,
/// the set-up guide's saved steps, and the overlay editor (the Studio) in
/// the page.
/// </summary>
public sealed partial class MainForm
{
    private OverlayStore? _overlays;
    private readonly ComboBox _cmbLook = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _lookWords = StreamHint(string.Empty);
    private readonly Label _lookLive = new() { AutoSize = true, UseMnemonic = false, Visible = false };
    private bool _looksFilling;
    private OverlayEditorForm? _studio;

    // What people see (L1): OBS's program scene and its picture, every 5 s while the page shows.
    private string _onAirScene = string.Empty;
    private DateTime _programNextUtc;
    private int _programBusy;

    /// <summary>G6: the camera's last picture (PNG), for the Studio's preview.</summary>
    private volatile byte[]? _cameraStill;

    // F5: Be right back that HeatCaller put on by itself, so it may take it off again.
    private bool _autoBrbOnNow;

    /// <summary>
    /// F5's flag, kept on disk too (AutoBrbNotePath, the time it went on).
    /// WHY (1 Dec 2026, bug hunt 30 lookback NL3): it lived only in memory, so
    /// after a restart HeatCaller's own Be right back, put on because the
    /// camera froze, was taken up as the director's (bug hunt 30 N2) and only
    /// Back to the race took it off: viewers sat on Be right back after the
    /// picture came back, though HeatCaller had said it would put the race
    /// back. The note is written and removed only when the flag changes.
    /// </summary>
    private bool _autoBrbOn
    {
        get => _autoBrbOnNow;
        set
        {
            if (value == _autoBrbOnNow)
            {
                return;
            }

            _autoBrbOnNow = value;
            ObsRecordingNote.Write(AutoBrbNotePath, value ? DateTime.UtcNow : null);
        }
    }

    /// <summary>Removes a note left from an earlier stream (bug hunt 30 lookback NL3).</summary>
    private void ForgetAutoBrbNote() => ObsRecordingNote.Write(AutoBrbNotePath, null);

    /// <summary>Where the note that HeatCaller put Be right back on by itself is kept (bug hunt 30 lookback NL3; tests point it elsewhere).</summary>
    internal string AutoBrbNotePath { get; set; } = Path.Combine(AppPaths.Root, "obs-auto-brb.txt");

    /// <summary>The layouts a club can put on the stream: every one but the opening and closing card's own.</summary>
    private IEnumerable<OverlayLayout> StreamLooks() =>
        OverlayLayouts.BuiltIns.Concat(_overlays?.Layouts ?? []).Where(l => l.Id != OverlayLayouts.BetweenId);

    private sealed record LookItem(OverlayLayout Layout)
    {
        public override string ToString() => Layout.Name;
    }

    /// <summary>G1: the Graphics panel beside What people see.</summary>
    private Control BuildGraphicsPanel()
    {
        _cmbLook.Width = UiLayout.AtTextSize(240);
        _cmbLook.SelectedIndexChanged += (_, _) =>
        {
            if (_looksFilling || _cmbLook.SelectedItem is not LookItem item)
            {
                return;
            }

            _settings.StreamOverlayId = item.Layout.Id;
            _settings.Save();
            ShowLookWords();
            PutLookOnTheStream();
        };

        var edit = new Button { Text = "Edit the graphics", AutoSize = true };
        _editLook = edit;
        edit.Click += (_, _) => OpenStudio(copyFirst: false);
        AppTheme.StyleButton(edit, AppTheme.ButtonKind.Secondary);
        var copy = new Button { Text = "Make a copy", AutoSize = true };
        copy.Click += (_, _) => OpenStudio(copyFirst: true);
        AppTheme.StyleButton(copy, AppTheme.ButtonKind.Secondary);

        _lookLive.ForeColor = AppTheme.Danger;
        _lookLive.Text = "You're live: changes to the graphics show on the stream as you make them.";

        var panel = new Section { Padding = Padding.Empty };
        var grid = new FieldGrid();
        grid.AddRow("Look:", _cmbLook, stretch: true);
        grid.AddHint(_lookWords);
        panel.Add(grid, gapBelow: UiLayout.HintGap);
        panel.Add(new ButtonBar().With(edit, copy), gapBelow: UiLayout.HintGap);
        panel.Add(_lookLive, gapBelow: 0);
        FillLooks();
        return panel;
    }

    /// <summary>
    /// The look picker from the store, the saved look picked. True when the
    /// saved look has gone (deleted in the Studio): it's Race night (auto)
    /// again, saved, so OBS isn't left on a page that says the overlay isn't
    /// in HeatCaller any more.
    /// </summary>
    private bool FillLooks()
    {
        var gone = false;
        _looksFilling = true;

        try
        {
            _cmbLook.Items.Clear();
            var want = _settings.StreamOverlayId is { Length: > 0 } id ? id : OverlayLayouts.AutoId;

            foreach (var layout in StreamLooks())
            {
                var index = _cmbLook.Items.Add(new LookItem(layout));

                if (layout.Id == want)
                {
                    _cmbLook.SelectedIndex = index;
                }
            }

            if (_cmbLook.SelectedIndex < 0 && _cmbLook.Items.Count > 0)
            {
                _cmbLook.SelectedIndex = 0;
                gone = _settings.StreamOverlayId.Length > 0 && _settings.StreamOverlayId != OverlayLayouts.AutoId;

                if (gone)
                {
                    _settings.StreamOverlayId = string.Empty;
                    _settings.Save();
                }
            }
        }
        finally
        {
            _looksFilling = false;
        }

        ShowLookWords();
        return gone;
    }

    private OverlayLayout? PickedLook() => (_cmbLook.SelectedItem as LookItem)?.Layout;

    private void ShowLookWords()
    {
        var look = PickedLook();
        var words = LookWords(look);

        if (_editLook is { } edit)
        {
            edit.Enabled = CanEditLook(look);
        }

        // Bug hunt 26 #29, lookback: a look OBS didn't take while Set up OBS or Go live had the other line.
        _lookWords.Text = LookWordsWith(words, _lookNotOnStreamWords);
    }

    /// <summary>Edit the graphics, set off for a look the Studio can't open (bug hunt 32 O2).</summary>
    private Button? _editLook;

    /// <summary>
    /// Whether the Studio can open this look to edit. Pure.
    /// WHY (1 Dec 2026, bug hunt 32 O2): the Results table has no graphics,
    /// and the Studio doesn't list it, so Edit the graphics opened Race night
    /// (auto) instead. The first change made a copy of that, which never went
    /// on the stream, and the Studio said to copy a new address for OBS that
    /// the Stream page doesn't show. Edit the graphics is off for it now;
    /// Make a copy still starts a look of the club's own from it.
    /// </summary>
    internal static bool CanEditLook(OverlayLayout? look) => look is not null && look.Id != OverlayLayouts.ResultsId;

    /// <summary>
    /// Look:'s line for the picked look. Pure.
    /// WHY (1 Dec 2026, bug hunt 32 O2): the Results table read "0 of 0
    /// graphics showing." It says what it is and what to do now.
    /// </summary>
    internal static string LookWords(OverlayLayout? look) => look is null ? string.Empty
        : look.Id == OverlayLayouts.AutoId ? "Follows the race by itself. Picking another look puts it on the stream now."
        : look.Id == OverlayLayouts.ResultsId ? "The results table has no graphics of its own to edit. Make a copy starts a look of your own from the Broadcast graphics. Picking another look puts it on the stream now."
        : $"{look.Elements.Count(e => e.On)} of {look.Elements.Count} graphics showing. Picking another look puts it on the stream now.";

    /// <summary>
    /// What Look:'s own line was last told about a look that didn't go on
    /// the stream while long work had the Camera and OBS row's line; empty
    /// when nothing.
    /// </summary>
    private string _lookNotOnStreamWords = string.Empty;

    /// <summary>
    /// What Look:'s own line is told after OBS was asked to show a look:
    /// empty unless it did NOT go on while Set up OBS, Go live or other long
    /// work was running. Pure.
    /// WHY (30 Nov 2026, bug hunt 26 #29, lookback): while long work runs
    /// the Camera and OBS row's line is theirs, so a look that didn't go on
    /// the stream then said nothing anywhere: the picker showed the new look
    /// and the stream kept the old one. It is said under Look: instead,
    /// which the long work never writes to, and stays until a later pick is
    /// answered. With no long work running the Camera and OBS row says it,
    /// as before.
    /// </summary>
    internal static string LookNotOnStreamWords(bool done, string failedWords, bool longWorkRunning) =>
        !done && longWorkRunning ? $"This look isn't on the stream: {failedWords}" : string.Empty;

    /// <summary>Look:'s own line with what didn't go on the stream after it, when there is any. Pure.</summary>
    internal static string LookWordsWith(string words, string notOnStreamWords) =>
        notOnStreamWords.Length == 0 ? words
        : words.Length == 0 ? notOnStreamWords
        : words + " " + notOnStreamWords;

    /// <summary>
    /// G2: the picked look onto the stream now - HeatCaller's overlay source
    /// in OBS is pointed at it. WHY (29 Nov 2026, plan section 9): Local
    /// Screens' Stream overlay only ever showed an address to paste, and Set
    /// up OBS always put Race night (auto) in, so a club's own look never
    /// reached YouTube. Only in HeatCaller's own collection; never while
    /// the page is loading (the picker's own fill doesn't write to OBS).
    /// </summary>
    private bool PutLookOnTheStream()
    {
        if (_obsLink is not { } obs || !obs.Status.Connected || !_obsCollectionCurrent || OverlayBase(obs.ObsIsThisPc) is not { } root)
        {
            return false;
        }

        var url = StreamWiring.LookUrl(root, _settings.StreamOverlayId);
        _ = StreamBackground(async ct =>
        {
            var moved = await ObsSetup.FollowOverlayAsync(obs, url, ct, ObsSetupPlan.OverlayInput);

            // WHY (30 Nov 2026, bug hunt 26 #29): whatever OBS answered was
            // written on the Camera and OBS row, so picking a look said
            // "OBS's overlay has the laptop's new address." though no
            // address had moved, and wrote over whatever a Set up OBS or a
            // Go live still running had on that line. A look that went on
            // says nothing there (Look:'s own line already says picking
            // one puts it on the stream); one that didn't still says why,
            // and that is taken off again once a later pick works. Asked
            // here, after OBS has answered: the long work may have started
            // or finished meanwhile.
            StreamPost(() =>
            {
                // Bug hunt 26 #29, lookback: one that didn't go on while
                // long work runs is said under Look: (LookNotOnStreamWords).
                if (!_obsSays.IsDisposed && !_lookWords.IsDisposed
                    && LookNotOnStreamWords(moved.Done, moved.Words, _streamMainRunning) is var waiting
                    && waiting != _lookNotOnStreamWords)
                {
                    _lookNotOnStreamWords = waiting;
                    ShowLookWords();
                }

                if (_obsSays.IsDisposed || LookLineAfter(moved.Done, moved.Words, _streamMainRunning, _obsSays.Text, _lookFailedWords) is not { } line)
                {
                    return;
                }

                _lookFailedWords = moved.Done ? string.Empty : line;
                _obsSays.Text = line;
            });
        });

        // Bug hunt 25 #4: whether OBS was asked, so the Studio only says "the stream shows your copy" when it was.
        return true;
    }

    /// <summary>What the Camera and OBS row was last told about a look that didn't go on the stream; empty when nothing.</summary>
    private string _lookFailedWords = string.Empty;

    /// <summary>
    /// What the Camera and OBS row's line says after OBS was asked to show
    /// a look, or null to leave it as it is (bug hunt 26 #29). Pure.
    /// While Set up OBS, Go live or other long work runs, the line is
    /// theirs. A look that went on says nothing new, and only takes off
    /// this method's own earlier "didn't work" when that is still what
    /// the line says. One that didn't go on says OBS's own words.
    /// </summary>
    internal static string? LookLineAfter(bool done, string failedWords, bool longWorkRunning, string lineNow, string ourFailedWords) =>
        longWorkRunning ? null
        : !done ? failedWords
        : ourFailedWords.Length > 0 && lineNow == ourFailedWords ? string.Empty
        : null;

    /// <summary>G3, G4: the Studio inside the Stream page, the header (Be right back, Stop) kept above it.</summary>
    private void OpenStudio(bool copyFirst, string? layoutId = null)
    {
        if (_overlays is not { } store || _streamPage is not { } page)
        {
            return;
        }

        var look = PickedLook();

        if (copyFirst && look is not null)
        {
            look = store.AddCopy(look, look.Name + " (our copy)");
            _settings.StreamOverlayId = look.Id;
            _settings.Save();
            _ = FillLooks();
            PutLookOnTheStream();
        }

        // Bug hunt 32 O2: nothing in the Results table to edit, and the
        // Studio would open on Race night (auto) instead.
        if (!copyFirst && (layoutId ?? look?.Id) == OverlayLayouts.ResultsId)
        {
            return;
        }

        CloseStudio();
        var root = OverlayBase(true) ?? string.Empty;

        // Built only when asked for (advisor's note: under the same build hold
        // as other dialogs, so window-building tests never pay for WebView2).
        using (LayoutFreeze.HoldWhileBuilding())
        {
            _studio = new OverlayEditorForm(store, id => root.Length == 0 ? string.Empty : StreamWiring.LookUrl(root, id), layoutId ?? look?.Id, _settings, dialogOwner: this, cameraBehind: _cameraStill is not null);
        }

        _studio.LookSwapped = StudioSwappedLook;
        page.ShowStudio(_studio.Body, UiLayout.AtTextSize(760));

        // WHY (29 Nov 2026, bug hunt 25 #5): the Studio's live picture was
        // only started when its own window was shown, and here the window
        // never is - only its page is put in this one - so the picture never
        // came up. Started here, once the page is in.
        _studio.StartPicture();
    }

    /// <summary>
    /// The Studio swapped one look for another: a preset's first change made
    /// the club's copy, or Undo took that copy away again. When the look on
    /// the stream is the one swapped out, the other goes on the stream.
    /// WHY (29 Nov 2026, bug hunt 25 #4): only Make a copy saved the copy
    /// and pointed OBS at it. After Edit the graphics on a preset, every
    /// change went into a copy that Look: didn't pick and OBS never showed,
    /// while the page said changes show on the stream as you make them.
    /// True only when OBS was pointed at it: a club with its own scene
    /// collection in OBS still has the new address to copy, and the Studio
    /// goes on saying so.
    /// </summary>
    private bool StudioSwappedLook(string fromId, string toId)
    {
        if (StreamPageLayout.LookAfterSwap(_settings.StreamOverlayId, fromId, toId) is not { } now)
        {
            return false;
        }

        _settings.StreamOverlayId = now;
        _settings.Save();
        _ = FillLooks();
        return PutLookOnTheStream();
    }

    private void CloseStudio()
    {
        if (_studio is null)
        {
            return;
        }

        _streamPage?.HideStudio();

        // Its page was moved out of the window into the Stream page, so it's
        // disposed on its own (its live picture holds a WebView2).
        _studio.Body.Dispose();
        _studio.Dispose();
        _studio = null;

        if (FillLooks())
        {
            PutLookOnTheStream();
        }
    }

    /// <summary>The page's own events, and what it reads once a second.</summary>
    private void WireStreamPage(StreamPageControl page)
    {
        page.FactsSource = StreamPageFacts;
        page.MainRequested += OnStreamMain;

        // What this laptop has learned about each step's time (plans/stream-wait-motion-plan.md).
        page.RunHistory = () => _settings.StreamStepHistoryMs ??= new Dictionary<string, List<long>>();
        page.RunHistoryChanged += () => _settings.Save();

        // D1: Stop trying, between steps.
        page.StopTryingRequested += () => Flow.StopTrying();

        // D2 (30 Nov 2026, Asher: "All as suggested"): a director who pressed
        // Go live and went back to Race Control saw nothing for up to a
        // minute, and Race Control isn't to change. The sidebar's Stream
        // shows a still dot while the work (and YouTube showing the stream) goes on.
        page.Run.Changed += () => lstNav.SetWorking("Stream", page.Run.Working || page.Run.Tail);
        page.StepsChanged += steps =>
        {
            _settings.StreamSetupSteps = steps.Select(s => s.ToString()).ToList();
            _settings.Save();
        };
        page.StartAgainRequested += OnStreamStartAgain;
        page.PasteLinksChosen += () =>
        {
            _settings.StreamPasteLinks = true;
            _settings.Save();
            _ytSays.Text = "Pasting a link each night: Go live notes when the stream starts, and you paste tonight's YouTube link on Drivers' phones.";
        };
        page.SceneRequested += OnSceneRequested;
        page.StudioClosed += CloseStudio;
        _webServer.CameraStill = () => _cameraStill;

        // G7: Local Screens' Edit... opens the Studio here, on the layout it had picked.
        if (_localScreens is { } screens)
        {
            screens.EditOnStreamPage = id =>
            {
                GoToPage("Stream");
                OpenStudio(copyFirst: false, layoutId: id);
            };
        }

        // L2: the hand buttons only for a club that isn't signed in to YouTube.
        if (_clubWebsite is { } club)
        {
            club.SignedInToYouTube = () => TierTwo;
        }

        if (_overlays is { } store)
        {
            // WHY (29 Nov 2026, bug hunt 25 #4): this used to throw away
            // FillLooks' answer, so a look deleted in the Studio while it was
            // on the stream was saved as Race night (auto) here, and closing
            // the Studio then saw nothing gone - OBS stayed on a page saying
            // the overlay isn't in HeatCaller any more.
            store.Changed += () => StreamPost(() =>
            {
                if (FillLooks())
                {
                    PutLookOnTheStream();
                }
            });
        }
    }

    /// <summary>What the page reads beyond the chain's input, once a second.</summary>
    private StreamPageControl.PageFacts StreamPageFacts()
    {
        var look = PickedLook();

        // Test the stream passing once counts for the guide's last step, as does a night already streamed.
        if (StreamPageLayout.CountsAsTested(_streamFlow?.TestedUtc is not null, _streamTonight?.Pieces.Any(p => !p.Test && p.VideoId.Length > 0) == true) && !_settings.StreamTestPassed)
        {
            _settings.StreamTestPassed = true;
            _settings.Save();
        }

        var live = _streamTonight?.Live == true;
        var quality = PickedQuality();
        var streaming = live || _obsLink?.Status.Streaming == true;

        // WHY (29 Nov 2026, bug hunt 25 #39): the Stream ended line was
        // written as soon as the Stop question was answered - No included -
        // with the length and the viewers as they were at that press. It
        // waits for the stream to end now, and says how long it really ran.
        if (_stopAsked && StreamPageLayout.EndedAfterStop(streaming, _streamTonight?.Pieces.LastOrDefault()?.EndedUtc, DateTime.UtcNow) is { } endedUtc)
        {
            _stopAsked = false;
            _streamEndedUtc = endedUtc;
            _streamEndedWords = StreamWiring.EndedWords(_stopAskedSince, endedUtc, _streamFlow?.PeakViewersTonight(DateTime.Now),

                // WHY (30 Nov 2026, bug hunt 26 #26): this was "any chapters
                // were ever made this run", so the line pointed at Copy
                // chapters when the chapters had gone into the description
                // (no button), and when the button still held an earlier
                // piece's chapters. Only while the button is showing the
                // chapters of the stream that just ended.
                CopyChaptersOffered);
        }
        else if (_streamEndedWords.Length > 0 && !StreamPageLayout.EndedWordsKept(streaming, _stopAsked, _streamEndedUtc, DateTime.UtcNow))
        {
            // A stream running again (Go live from any button) isn't the one that ended.
            // Bug hunt 31 P2, P6: nor is the next race night's (6am to 6am).
            _streamEndedWords = string.Empty;
        }

        _lookLive.Visible = live;

        return new StreamPageControl.PageFacts
        {
            Graphics = new StreamPageLayout.GraphicsFacts(
                _settings.VideoEnabled,
                _webServer.IsRunning,
                look?.Name ?? "Race night (auto)",
                look is null || look.Id == OverlayLayouts.AutoId,
                look?.Elements.Count(e => e.On) ?? 0,
                look?.Elements.Count ?? 0,
                ObsPcKeptOutWords(out var obsPcFix),
                obsPcFix),
            SavedSteps = _settings.StreamSetupSteps,
            YouTubeChosen = TierTwo || _settings.StreamPasteLinks,
            // Phase 1 (3 Dec 2026): a saved stream no longer counts (StreamPageLayout.CountsAsTested).
            Tested = _settings.StreamTestPassed,
            BeRightBackOn = _streamFlow?.BeRightBack == true,
            UploadMbps = _settings.StreamUploadMbps,
            Quality = quality?.Name,
            OnAirScene = _onAirScene,
            EndedWords = _streamEndedWords,

            // Bug hunt 28 lookback: a link that dropped or is just back doesn't end Go live's wait on YouTube.
            ObsSaidStreamStopped = _obsLink?.Status is { Connected: true, StreamKnown: true, Streaming: false },
        };
    }

    /// <summary>L15: what the Stream ended state says, set when Stop ends the night's stream.</summary>
    private string _streamEndedWords = string.Empty;

    /// <summary>When the stream the Stream ended words are about ended (bug hunt 31 P2: they go with its race night).</summary>
    private DateTime? _streamEndedUtc;

    /// <summary>Stop was pressed on the main button; the Stream ended line is written once the stream has ended (bug hunt 25 #39).</summary>
    private bool _stopAsked;

    /// <summary>When the stream that Stop was pressed on started.</summary>
    private DateTime? _stopAskedSince;

    /// <summary>Go live or Fix all from the main button is still running (bug hunt 25 #15).</summary>
    private bool _streamMainRunning;

    /// <summary>
    /// The main button's long work, one at a time.
    /// WHY (29 Nov 2026, bug hunt 25 #15): StreamRun only holds the button
    /// it is given, and the main button gave it none, so a second press (a
    /// double-click is two) ran Go live twice at once: two upload
    /// measurements sharing the line, Set up OBS twice, YouTube and OBS's
    /// stream started twice. Held here, and the button is off meanwhile.
    /// The small Go live beside the main button and the YouTube light's Go
    /// live come through here too: they only held themselves, so either
    /// could start Go live on top of a Fix all still running.
    /// <paramref name="button"/> is the pressed button when it has its own
    /// off-while-it-runs look (StreamRun gives it that).
    /// WHY (30 Nov 2026, bug hunt 25 #15, open items): Set up OBS, Test the
    /// stream, Lower the quality, the club's stream key and Measure did not
    /// come through here, so each could be started on top of a Go live or a
    /// Fix all still running, and Go live on top of them. They all come
    /// through here now (<paramref name="what"/> says which, see
    /// StreamPageLayout.LongRun), their buttons are off while any of them
    /// runs, and a row's fix pressed meanwhile is told what to wait for.
    /// Stop, Be right back and the scene buttons never come through here.
    /// </summary>
    private void StreamRunMain(Func<CancellationToken, Task> work, Button? button = null, StreamPageLayout.LongRun what = StreamPageLayout.LongRun.GoLive)
    {
        // A button already off is running its own work: StreamRun would turn
        // the press away without running anything, and the hold below would
        // never be let go.
        if (_streamMainRunning || button is { Enabled: false })
        {
            if (StreamPageLayout.LongRunHeld(_streamLongRun, what))
            {
                StreamSayWait(what);
            }

            return;
        }

        _streamMainRunning = true;
        _streamLongRun = what;
        Flow.ForgetStopTrying();

        // WHY (1 Dec 2026, bug hunt 29 lookback): an earlier Stop was never
        // forgotten, so after Stop, Go live, and the new stream dropping by
        // itself, the strip took the drop for that Stop and showed no red.
        // Every Go live (the main button, the small one, the YouTube light's)
        // comes through here and forgets it.
        if (what == StreamPageLayout.LongRun.GoLive)
        {
            _streamStopWentAheadUtc = null;
        }

        // Nothing may come after StreamRun here: the work can finish before it returns.
        StreamRun(button, async ct =>
        {
            // The other long buttons go off in here, after StreamRun has
            // turned the pressed one off: turned off before, StreamRun would
            // take the pressed button for one already running and run nothing.
            var off = new List<Button>();

            try
            {
                foreach (var other in new[] { _btnSetUpObs, _btnClubKey, _btnMeasure })
                {
                    if (other is { IsDisposed: false, Enabled: true })
                    {
                        other.Enabled = false;
                        off.Add(other);
                    }
                }

                if (_streamPage is { IsDisposed: false } page)
                {
                    page.MainRunning = true;
                    page.RunStarted(what);
                }

                try
                {
                    await work(ct);
                }
                catch (StreamStoppedTrying)
                {
                    // D1: stopped between steps, as asked. Said where the run's words go.
                    // Bug hunt 28 page-2: Fix all's words send the director back to Fix, not Go live.
                    var stopped = StreamPageLayout.StoppedTryingWords(what);
                    _streamPage?.RunReport(new HeatCaller.StreamRun.Report(null, HeatCaller.StreamRun.State.Stopped, stopped));
                    ShowLiveWords(stopped);
                }
            }
            finally
            {
                // Bug hunt 29 lookback: the test's own stream is still ending; the strip waits it out (StreamAlert.StreamingForTheStrip).
                if (what == StreamPageLayout.LongRun.TestTheStream)
                {
                    _streamTestEndedUtc = DateTime.UtcNow;
                }

                _streamMainRunning = false;
                _streamLongRun = StreamPageLayout.LongRun.None;

                if (_streamPage is { IsDisposed: false } ran)
                {
                    ran.RunEnded();
                }

                foreach (var other in off)
                {
                    if (!other.IsDisposed)
                    {
                        other.Enabled = true;
                    }
                }

                if (_streamPage is { IsDisposed: false } shown)
                {
                    shown.MainRunning = false;
                }

                StreamWaitOver();
            }
        });
    }

    /// <summary>Which long work holds the others (StreamPageLayout.LongRun); None when nothing runs.</summary>
    private StreamPageLayout.LongRun _streamLongRun;

    /// <summary>The line a turned-away press was answered on, and what it said before.</summary>
    private Label? _streamWaitLine;
    private string _streamWaitWas = string.Empty;
    private string _streamWaitWords = string.Empty;

    /// <summary>
    /// A press turned away says what to wait for, on the line beside the
    /// button pressed: the YouTube row's for its Go live, the Upload row's
    /// for Lower the quality, the Camera and OBS row's for the rest. Not on
    /// the Going live line, which the work still
    /// running is writing its steps to.
    /// </summary>
    private void StreamSayWait(StreamPageLayout.LongRun asked)
    {
        var words = StreamPageLayout.WaitWords(_streamLongRun);
        var line = asked switch
        {
            StreamPageLayout.LongRun.GoLive => _ytSays,
            StreamPageLayout.LongRun.LowerQuality => _uploadSays,
            _ => _obsSays,
        };

        if (words.Length == 0 || line.IsDisposed || line.Text == words)
        {
            return;
        }

        StreamWaitOver();
        _streamWaitLine = line;
        _streamWaitWas = line.Text;
        _streamWaitWords = words;
        line.Text = words;
    }

    /// <summary>The wait is over: the line says what it said before, unless something newer is on it.</summary>
    private void StreamWaitOver()
    {
        if (_streamWaitLine is { IsDisposed: false } line && _streamWaitWords.Length > 0 && line.Text == _streamWaitWords)
        {
            line.Text = _streamWaitWas;
        }

        _streamWaitLine = null;
        _streamWaitWas = string.Empty;
        _streamWaitWords = string.Empty;
    }

    /// <summary>
    /// TEMPORARY (3 Dec 2026, Asher: "sign out of everything. this is a
    /// tempoary button I want to use to see the onboarding experience"):
    /// Start the setup again signs out of YouTube, turns race video off and
    /// forgets every step (StreamPageLayout.ForgetSetup). Never while a
    /// stream or Go live is under way.
    /// </summary>
    private void OnStreamStartAgain()
    {
        StreamJournal.Note("Pressed: Start the setup again.");
        // Lookback (3 Dec 2026): not only while YouTube is busy. OBS streaming
        // by itself (a pasted link, or started in OBS) is live too, and race
        // video off under it leaves the stream going with no Stop, as the
        // Club Website's own switch refuses (bug hunt 26 #32).
        if (_streamMainRunning || YouTubeBusy() || _streamTonight?.Live == true || _obsLink?.Status.Streaming == true)
        {
            AppDialog.Show(this, "Stop tonight's stream before starting the setup again.", StreamPageControl.StartAgainText, MessageBoxButtons.OK);
            return;
        }

        if (AppDialog.Show(this,
                "Start the stream setup again? This signs out of YouTube, turns race video off and unticks all six steps, as on a first run. "
                + "Go live then makes a new YouTube stream and gives OBS its key.",
                StreamPageControl.StartAgainText, MessageBoxButtons.YesNo) != DialogResult.Yes)
        {
            return;
        }

        // Lookback: the setup is forgotten first, so a sign-out that fails
        // (offline, say) still leaves the guide at step 1, and says so. The
        // test that passed this session goes too, or the page ticked Test the
        // stream again a second later; and last stream's Stream ended words.
        StreamPageLayout.ForgetSetup(_settings);
        _settings.Save();
        _streamFlow?.ForgetTest();
        _streamEndedWords = string.Empty;
        _clubWebsite?.ReloadVideoFields();
        _streamPage?.SetUpForgotten();
        StreamRun(null, SignOutOfYouTubeAsync);
    }

    /// <summary>The one main button (StreamPageLayout.MainButtonFor).</summary>
    private void OnStreamMain(StreamPageLayout.MainButton main)
    {
        // Phase 0 (3 Dec 2026): every press of the main button, as it read.
        StreamJournal.Note($"Pressed: {main.Text} (the main button, {main.Action}{(main.Fix != StreamChain.Fix.None ? ", " + main.Fix : string.Empty)}).");
        // Bug hunt 25 #15: Go live or Fix all is still running; not again on top of it.
        // Open items (30 Nov 2026): nor a fix that is long work itself (Set up OBS,
        // Lower the quality, the club's stream key), while any long work runs.
        if (StreamPageLayout.MainHeld(_streamMainRunning, main))
        {
            return;
        }

        switch (main.Action)
        {
            case StreamPageLayout.MainAction.TurnOn:
                _settings.VideoEnabled = true;
                _settings.Save();
                _clubWebsite?.ReloadVideoFields();
                break;
            case StreamPageLayout.MainAction.GoLive:
                _streamEndedWords = string.Empty;
                _stopAsked = false;
                StreamRunMain(Flow.GoLiveAsync);
                break;
            case StreamPageLayout.MainAction.Fix:
                _streamPage?.Problems.Fixing(RowOf(main.Fix), StreamPageControl.FixWords(main.Fix));

                // Bug hunt 25 #15: the main button's Go live after YouTube ended
                // the broadcast is Go live too, and is held the same way.
                if (main.Fix == StreamChain.Fix.GoLiveAgain)
                {
                    StreamRunMain(Flow.GoLiveAsync);
                    break;
                }

                OnStreamFix(main.Fix);
                break;
            case StreamPageLayout.MainAction.FixAll:
                foreach (var row in _streamPage?.RowsShown.Where(r => r.Light is StreamChain.Light.Red or StreamChain.Light.Amber) ?? [])
                {
                    _streamPage!.Problems.Fixing(row.Row, main.Text);
                }

                // F3: what Go live does before YouTube, in order, stopping only at a person's step.
                StreamRunMain(async ct => await Flow.FixWhatItCanAsync(ct), what: StreamPageLayout.LongRun.FixAll);
                break;
            case StreamPageLayout.MainAction.BeRightBack:
                if (PressBeRightBack())
                {
                    _autoBrbOn = false;
                }

                break;
            case StreamPageLayout.MainAction.Stop:
                // Bug hunt 31 P1: the second click of a double-click on Be right back, after the draw made the button Stop.
                if (StreamPageLayout.MainStopPressCounts(_brbPressedUtc, DateTime.UtcNow))
                {
                    StreamStop(null);
                }

                break;
        }
    }

    /// <summary>When a press of Be right back last did something (bug hunt 30 P3).</summary>
    private DateTime? _brbPressedUtc;

    /// <summary>
    /// A press of Be right back, the main button's or the small one's: on or
    /// off, unless the last press was inside the hold (a double-click,
    /// StreamPageLayout.BeRightBackPressCounts). True when it did something.
    /// </summary>
    internal bool PressBeRightBack()
    {
        var now = DateTime.UtcNow;

        if (!StreamPageLayout.BeRightBackPressCounts(_brbPressedUtc, now))
        {
            return false;
        }

        _brbPressedUtc = now;
        Flow.ToggleBeRightBack();
        return true;
    }

    /// <summary>
    /// Stop, from the main button or the small Stop beside it: one way, held
    /// against a second press while it runs.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #P4): the small Stop went straight to the
    /// flow's Stop and skipped what this does after a Stop that went ahead,
    /// so it left no Stream ended line, Go live's wait on YouTube running on,
    /// and "YouTube ended tonight's broadcast" to be said of the next stream.
    /// Both Stops come here now. Held by StreamPageLayout.StopHold (#P5).
    /// </remarks>
    private void StreamStop(Button? button)
    {
        StreamRun(button, async ct => await _streamStopHold.RunAsync(async () =>
                {
                    var since = _streamTonight?.Pieces.LastOrDefault(p => p.EndedUtc is null)?.StartedUtc;

                    // Bug hunt 29 lookback: read before Stop, which ends the piece and OBS's stream.
                    // WHY (1 Dec 2026, bug hunt 32 N5): a Stop during Test the
                    // stream, before tonight's stream, counted the test's own
                    // piece and stream as tonight's, so the guide said "Stream
                    // ended" with the test's run time. A Stop that only ends
                    // the test notes nothing (StreamNightFlow.StopEndsOnlyTheTest).
                    var tonightsOn = StreamWiring.StopNotesTonightsEnd(since is not null, _obsLink?.Status.Streaming == true, Flow.StopEndsOnlyTheTest);

                    // WHY (1 Dec 2026, bug hunt 29 lookback): the strip's
                    // Stop was noted only once Stop's whole run came back
                    // true, so a network failure writing the chapters (after
                    // OBS had stopped) left the red strip up. Nothing in
                    // StopStreamAsync throws before its question, so a throw
                    // means Yes was answered and the stop went ahead.
                    try
                    {
                        // WHY (29 Nov 2026, bug hunt 25 #39): StopStreamAsync
                        // came back the same way for No as for Yes, and the
                        // Stream ended line was written here either way. It says
                        // which now: a Stop answered No notes nothing, so nothing
                        // shows even when the stream later ends by itself. A Stop
                        // that went ahead is only noted; StreamPageFacts writes
                        // the line when the stream has really ended.
                        if (await Flow.StopStreamAsync(ct))
                        {
                            // Bug hunt 29 lookback: not for a Stop of yesterday's broadcast alone (StopNotesTheEnd).
                            if (tonightsOn)
                            {
                                _stopAskedSince = since;
                                _stopAsked = true;
                            }

                            // WHY (30 Nov 2026, bug hunt 28 page-1): a Stop
                            // inside Go live's first minute left the page
                            // waiting on YouTube, then saying to check YouTube
                            // Studio, with the sidebar's working dot on. The
                            // wait ends quietly now: the stream was stopped.
                            _streamPage?.RunTailDropped();

                            // Bug hunt 26 #17: a Stop here ends the stream YouTube
                            // had ended; "YouTube ended tonight's broadcast" is
                            // not said of whatever streams next.
                            _ytEnded = null;

                            // Bug hunt 29 #P8: the stream strip's red stays only for a stream that dropped by itself.
                            // Lookback: kept as when, so it lets go only if OBS stops soon after (StreamAlert.WentLiveThisRun).
                            _streamStopWentAheadUtc = DateTime.UtcNow;
                        }
                    }
                    catch
                    {
                        _streamStopWentAheadUtc = DateTime.UtcNow;
                        throw;
                    }
                }));
    }

    private readonly StreamPageLayout.StopHold _streamStopHold = new();

    /// <summary>The row a fix belongs to, for the night's list: the row showing it (bug hunt 31 P4, StreamPageLayout.RowForFix).</summary>
    private StreamPageLayout.Row RowOf(StreamChain.Fix fix) => StreamPageLayout.RowForFix(_streamPage?.RowsShown ?? [], fix);

    /// <summary>
    /// The scene buttons under What people see (L16). Be right back goes
    /// through the flow's own toggle; Racing takes Be right back off first;
    /// while live, any other scene asks first.
    /// </summary>
    private void OnSceneRequested(string scene)
    {
        StreamJournal.Note($"Pressed: {scene} (scene button).");
        if (_obsLink is not { Status.Connected: true } obs)
        {
            return;
        }

        var brb = Flow.BeRightBack;

        if (scene == ObsSetupPlan.BeRightBack)
        {
            if (!brb)
            {
                _autoBrbOn = false;
                Flow.ToggleBeRightBack();
            }

            return;
        }

        // WHY (1 Dec 2026, bug hunt 32 P2): Racing took Be right back off with
        // no hold, and a double-click is two Clicks, so the second found Be
        // right back already off and asked "You're live. Put Racing on air
        // now?" about what had just happened; Yes forced the plain Racing
        // scene over the race's own. It goes through Be right back's own
        // press now, and a scene press inside that hold is let be
        // (StreamPageLayout.ScenePressCounts).
        if (scene == ObsSetupPlan.Racing && brb)
        {
            PressBeRightBack();
            return;
        }

        if (!StreamPageLayout.ScenePressCounts(_brbPressedUtc, DateTime.UtcNow))
        {
            return;
        }

        if (_streamTonight?.Live == true
            && AppDialog.Show(this, $"You're live. Put {scene} on air now? Viewers see it straight away.", "What people see", MessageBoxButtons.YesNo) != DialogResult.Yes)
        {
            return;
        }

        if (brb)
        {
            Flow.SetBeRightBack(false);
        }

        obs.SwitchTo(scene);

        // Bug hunt 28 flow-2 (30 Nov 2026): the night knows what was picked, for a reconnect.
        Flow.SceneAskedByHand(scene);
        _programNextUtc = DateTime.MinValue;
    }

    /// <summary>The Stream tick's part for the new page: the program picture, and F5's back to the race.</summary>
    private void StreamPageTick(ObsLink? obs, bool connected, StreamChain.Picture picture, DateTime now)
    {
        // Bug hunt 26 #17: "YouTube ended tonight's broadcast" is forgotten once
        // it is no longer how things stand (StreamChain.EndedToRemember).
        _ytEnded = YouTubeEndedRemembered();

        // F5: back to the race by itself only after HeatCaller's own Be right back.
        if (StreamPageLayout.BackToTheRaceByItself(Flow.BeRightBack, _autoBrbOn, picture))
        {
            _autoBrbOn = false;
            Flow.ToggleBeRightBack();
        }

        if (!Flow.BeRightBack)
        {
            _autoBrbOn = false;
        }

        // L1, L19: what people see - the program scene, 420 px wide, every 5 s, only while the page shows.
        var showing = obs is not null && connected && pageStream.Visible;

        if (!connected)
        {
            // WHY (29 Nov 2026, look-back 1): a picture kept after OBS went
            // looked like a live one - the camera's used to hide itself.
            ClearStreamPictures();
        }

        if (!showing)
        {
            return;
        }

        if (now >= _programNextUtc && Interlocked.Exchange(ref _programBusy, 1) == 0)
        {
            _programNextUtc = now.AddSeconds(5);
            _ = UpdateProgramPictureAsync(obs!);
        }
    }

    private static void ClearPicture(PictureBox? box)
    {
        if (box?.Image is { } old)
        {
            box.Image = null;
            old.Dispose();
        }
    }

    /// <summary>What people see: OBS's program scene, drawn over black (a browser source is see-through; viewers see black under it). Never throws.</summary>
    private async Task UpdateProgramPictureAsync(IObsRequests obs)
    {
        try
        {
            var token = _streamWatchStop.Token;
            var (scene, shot) = await Task.Run(() => ObsSetup.ProgramShotAsync(obs, token, 420), token);

            // WHY (30 Nov 2026, bug hunt 26 #27): a picture asked for just
            // before Race video was turned off, or OBS went, came back after
            // the page was cleared and put the scene and the picture up
            // again - "OBS is showing: Racing" under "Race video is off".
            if (!StreamPicturesWanted())
            {
                return;
            }

            _onAirScene = scene ?? string.Empty;

            if (ObsFrameCheck.ImageBytes(shot) is { } bytes && !IsDisposed && _streamPage is { } page)
            {
                using var stream = new MemoryStream(bytes);
                using var picture = new Bitmap(stream);
                var onBlack = new Bitmap(picture.Width, picture.Height);

                using (var g = Graphics.FromImage(onBlack))
                {
                    g.Clear(Color.Black);
                    g.DrawImage(picture, 0, 0, picture.Width, picture.Height);
                }

                var old = page.OnAirPicture.Image;
                page.OnAirPicture.Image = onBlack;
                old?.Dispose();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ArgumentException or System.Runtime.InteropServices.ExternalException or InvalidOperationException or IOException)
        {
            // The next tick tries again.
        }
        finally
        {
            Interlocked.Exchange(ref _programBusy, 0);
        }
    }

    /// <summary>
    /// Takes what OBS was showing off the page: the scene on air, the What
    /// people see picture, the camera preview, and the camera's last
    /// picture kept for the Studio and the overlay page.
    /// WHY (30 Nov 2026, bug hunt 26 #27): this was only done in the
    /// one-second tick when OBS went. Turning Race video off returns from
    /// the tick before that, so the header said "Race video is off" over a
    /// last frame captioned "OBS is showing: Racing", and the camera's
    /// last picture was still handed to the Studio and the phone pages
    /// server. Its own method, so the tick can call it there too.
    /// </summary>
    private void ClearStreamPictures()
    {
        _onAirScene = string.Empty;
        ClearPicture(_streamPage?.OnAirPicture);
        ClearPicture(_cameraPreview);
        _cameraStill = null;

        // WHY (30 Nov 2026, bug hunt 27 L6): the card's "No picture from
        // OBS" flag stayed up after the picture was cleared, so it was never
        // drawn again: after OBS restarted with the camera still held the
        // card was a plain black box, which looks like a black camera.
        _cameraCardBlank = false;
        _cameraCardFails = 0;
    }

    /// <summary>Whether a picture from OBS that has just come back is still wanted on the page (bug hunt 26 #27).</summary>
    private bool StreamPicturesWanted() => StreamPicturesWanted(_settings.VideoEnabled, _obsLink?.Status.Connected == true);

    /// <summary>Pictures from OBS are only put up with Race video on and OBS there: both are when ClearStreamPictures is not being called.</summary>
    internal static bool StreamPicturesWanted(bool videoOn, bool obsConnected) => videoOn && obsConnected;
}
