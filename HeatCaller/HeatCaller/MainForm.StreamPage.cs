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
    private bool _autoBrbOn;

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
        _lookWords.Text = look is null ? string.Empty
            : look.Id == OverlayLayouts.AutoId ? "Follows the race by itself. Picking another look puts it on the stream now."
            : $"{look.Elements.Count(e => e.On)} of {look.Elements.Count} graphics showing. Picking another look puts it on the stream now.";
    }

    /// <summary>
    /// G2: the picked look onto the stream now - HeatCaller's overlay source
    /// in OBS is pointed at it. WHY (29 Nov 2026, plan section 9): Local
    /// Screens' Stream overlay only ever showed an address to paste, and Set
    /// up OBS always put Race night (auto) in, so a club's own look never
    /// reached YouTube. Only in HeatCaller's own collection; never while
    /// the page is loading (the picker's own fill doesn't write to OBS).
    /// </summary>
    private void PutLookOnTheStream()
    {
        if (_obsLink is not { } obs || !obs.Status.Connected || !_obsCollectionCurrent || OverlayBase(obs.ObsIsThisPc) is not { } root)
        {
            return;
        }

        var url = StreamWiring.LookUrl(root, _settings.StreamOverlayId);
        _ = StreamBackground(async ct =>
        {
            var moved = await ObsSetup.FollowOverlayAsync(obs, url, ct, ObsSetupPlan.OverlayInput);
            StreamPost(() => _obsSays.Text = moved.Words);
        });
    }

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

        CloseStudio();
        var root = OverlayBase(true) ?? string.Empty;

        // Built only when asked for (advisor's note: under the same build hold
        // as other dialogs, so window-building tests never pay for WebView2).
        using (LayoutFreeze.HoldWhileBuilding())
        {
            _studio = new OverlayEditorForm(store, id => root.Length == 0 ? string.Empty : StreamWiring.LookUrl(root, id), layoutId ?? look?.Id, _settings, dialogOwner: this, cameraBehind: _cameraStill is not null);
        }

        page.ShowStudio(_studio.Body, UiLayout.AtTextSize(760));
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
        page.StepsChanged += steps =>
        {
            _settings.StreamSetupSteps = steps.Select(s => s.ToString()).ToList();
            _settings.Save();
        };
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
            store.Changed += () => StreamPost(() => FillLooks());
        }
    }

    /// <summary>What the page reads beyond the chain's input, once a second.</summary>
    private StreamPageControl.PageFacts StreamPageFacts()
    {
        var look = PickedLook();

        // Test the stream passing once counts for the guide's last step, as does a night already streamed.
        if (_streamFlow?.TestedUtc is not null && !_settings.StreamTestPassed)
        {
            _settings.StreamTestPassed = true;
            _settings.Save();
        }

        var live = _streamTonight?.Live == true;
        var quality = PickedQuality();
        _lookLive.Visible = live;

        return new StreamPageControl.PageFacts
        {
            Graphics = new StreamPageLayout.GraphicsFacts(
                _settings.VideoEnabled,
                _webServer.IsRunning,
                look?.Name ?? "Race night (auto)",
                look is null || look.Id == OverlayLayouts.AutoId,
                look?.Elements.Count(e => e.On) ?? 0,
                look?.Elements.Count ?? 0),
            SavedSteps = _settings.StreamSetupSteps,
            YouTubeChosen = TierTwo || _settings.StreamPasteLinks,
            Tested = _settings.StreamTestPassed || _settings.YouTubeReusableStreamId.Length > 0,
            BeRightBackOn = _streamFlow?.BeRightBack == true,
            UploadMbps = _settings.StreamUploadMbps,
            Quality = quality?.Name,
            OnAirScene = _onAirScene,
            EndedWords = _streamEndedWords,
        };
    }

    /// <summary>L15: what the Stream ended state says, set when Stop ends the night's stream.</summary>
    private string _streamEndedWords = string.Empty;

    /// <summary>The one main button (StreamPageLayout.Main).</summary>
    private void OnStreamMain(StreamPageLayout.MainButton main)
    {
        switch (main.Action)
        {
            case StreamPageLayout.MainAction.TurnOn:
                _settings.VideoEnabled = true;
                _settings.Save();
                _clubWebsite?.ReloadVideoFields();
                break;
            case StreamPageLayout.MainAction.GoLive:
                _streamEndedWords = string.Empty;
                StreamRun(null, Flow.GoLiveAsync);
                break;
            case StreamPageLayout.MainAction.Fix:
                _streamPage?.Problems.Fixing(RowOf(main.Fix), StreamPageControl.FixWords(main.Fix));
                OnStreamFix(main.Fix);
                break;
            case StreamPageLayout.MainAction.FixAll:
                foreach (var row in _streamPage?.RowsShown.Where(r => r.Light is StreamChain.Light.Red or StreamChain.Light.Amber) ?? [])
                {
                    _streamPage!.Problems.Fixing(row.Row, main.Text);
                }

                // F3: what Go live does before YouTube, in order, stopping only at a person's step.
                StreamRun(null, async ct => await Flow.FixWhatItCanAsync(ct));
                break;
            case StreamPageLayout.MainAction.BeRightBack:
                _autoBrbOn = false;
                Flow.ToggleBeRightBack();
                break;
            case StreamPageLayout.MainAction.Stop:
                StreamRun(null, async ct =>
                {
                    var since = _streamTonight?.Pieces.LastOrDefault(p => p.EndedUtc is null)?.StartedUtc;
                    await Flow.StopStreamAsync(ct);
                    _streamEndedWords = StreamWiring.EndedWords(since, DateTime.UtcNow, Flow.PeakViewersTonight(DateTime.Now), _chaptersBlock.Length > 0);
                });
                break;
        }
    }

    /// <summary>The row a fix belongs to, for the night's list.</summary>
    private static StreamPageLayout.Row RowOf(StreamChain.Fix fix) => fix switch
    {
        StreamChain.Fix.SignInToYouTube or StreamChain.Fix.UseClubStreamKey => StreamPageLayout.Row.YouTube,
        StreamChain.Fix.LowerQuality => StreamPageLayout.Row.Upload,
        StreamChain.Fix.PasteLink or StreamChain.Fix.CheckLinkAgain or StreamChain.Fix.TurnOnPublishing => StreamPageLayout.Row.Phones,
        _ => StreamPageLayout.Row.CameraAndObs,
    };

    /// <summary>
    /// The scene buttons under What people see (L16). Be right back goes
    /// through the flow's own toggle; Racing takes Be right back off first;
    /// while live, any other scene asks first.
    /// </summary>
    private void OnSceneRequested(string scene)
    {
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

        if (scene == ObsSetupPlan.Racing && brb)
        {
            Flow.ToggleBeRightBack();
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
        _programNextUtc = DateTime.MinValue;
    }

    /// <summary>The Stream tick's part for the new page: the program picture, and F5's back to the race.</summary>
    private void StreamPageTick(ObsLink? obs, bool connected, StreamChain.Picture picture, DateTime now)
    {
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
            _onAirScene = string.Empty;
            ClearPicture(_streamPage?.OnAirPicture);
            ClearPicture(_cameraPreview);
            _cameraStill = null;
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
}
