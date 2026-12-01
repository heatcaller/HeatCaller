using System.Runtime.InteropServices;

namespace HeatCaller;

/// <summary>
/// The stream strip (30 Nov 2026, StreamAlert): a stream problem shown across
/// the top of the window on every page, with Open Stream. It sits above the
/// pages and the sidebar; no page draws it.
/// </summary>
public sealed partial class MainForm
{
    private Panel? _streamAlertBar;
    private Label? _streamAlertWords;
    private Label? _streamAlertMark;
    private StreamAlert.Alert? _streamAlertShown;
    private StreamAlert.Alert? _streamAlertDismissed;
    private readonly ToolTip _streamAlertTip = new();
    private bool _streamWentLiveThisRun;

    // Bug hunt 29 #P8 and lookback: when the director's Stop went ahead (set by StreamStop, forgotten at Go live), and the race night the stream was last seen live in.
    private DateTime? _streamStopWentAheadUtc;
    private DateTime? _streamLiveNight;

    // Bug hunt 29 lookback: when Test the stream last ended (StreamRunMain), so its own stream isn't counted as going live.
    private DateTime? _streamTestEndedUtc;

    // 30 Nov 2026 (asked by Asher after bug hunt 26): since when the page has counted as live, and the amber lights seen at going live (StreamAlert.SeenAtGoingLive).
    private DateTime? _streamAlertLiveSinceUtc;
    private IReadOnlyDictionary<StreamChain.LinkId, string>? _streamAlertSeen;

    private void BuildStreamAlert()
    {
        // WHY (30 Nov 2026, Asher: "change the look of the warning banner on
        // race control themed"): the strip was a slab of solid red or amber
        // with plain text, unlike anything else in HeatCaller. It now wears
        // the app's own card colour and text, with the light as a stripe down
        // its left edge and a mark before the words, and a hairline under it.
        var bar = new Panel { Dock = DockStyle.Top, Visible = false, Tag = AppTheme.KeepBackColor, Padding = new Padding(UiLayout.AtDpi(18), UiLayout.AtDpi(7), UiLayout.AtDpi(10), UiLayout.AtDpi(8)) };
        bar.Paint += (_, e) =>
        {
            var red = _streamAlertShown?.Light == StreamChain.Light.Red;
            using var stripe = new SolidBrush(red ? AppTheme.Danger : AppTheme.Warning);
            e.Graphics.FillRectangle(stripe, 0, 0, UiLayout.AtDpi(5), bar.Height);
            using var line = new Pen(AppTheme.Border);
            e.Graphics.DrawLine(line, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };
        _streamAlertMark = new Label { Dock = DockStyle.Left, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Font = AppTheme.TitleFont, UseMnemonic = false, Padding = new Padding(0, 0, UiLayout.AtDpi(8), 0) };
        var words = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Font = AppTheme.BoldFont, UseMnemonic = false };
        var open = new Button { Text = "Open Stream", AutoSize = true, Dock = DockStyle.Right };
        AppTheme.StyleButton(open, AppTheme.ButtonKind.Secondary);
        open.Click += (_, _) => GoToPage("Stream");

        // 30 Nov 2026 (Asher): Dismiss hides this one problem; anything else, or this one back after it clears, shows again (StreamAlert.KeepDismissed).
        var dismiss = new Button { Text = "Dismiss", AutoSize = true, Dock = DockStyle.Right, Margin = new Padding(UiLayout.AtDpi(6), 0, 0, 0) };
        AppTheme.StyleButton(dismiss, AppTheme.ButtonKind.Secondary);
        dismiss.Click += (_, _) =>
        {
            _streamAlertDismissed = _streamAlertShown;
            _streamAlertShown = null;
            bar.Visible = false;
        };
        bar.Controls.Add(words);
        bar.Controls.Add(_streamAlertMark);
        bar.Controls.Add(open);
        bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiLayout.AtDpi(6), Tag = AppTheme.KeepBackColor });
        bar.Controls.Add(dismiss);
        bar.Height = Math.Max(open.PreferredSize.Height, Math.Max(words.PreferredHeight, _streamAlertMark.PreferredHeight)) + bar.Padding.Vertical;

        // Added last, so it docks first: across the whole window, above the sidebar and the pages.
        Controls.Add(bar);
        _streamAlertBar = bar;
        _streamAlertWords = words;
        FormClosed += (_, _) => _streamAlertTip.Dispose();
    }

    /// <summary>Each stream tick: the strip shown, changed or hidden - touched only when what it says changes.</summary>
    private void UpdateStreamAlert(bool streaming)
    {
        if (_streamAlertBar is null || _streamAlertWords is null)
        {
            return;
        }

        // Bug hunt 29 #P8: cleared by the director's own Stop and at 6am, kept for a stream that dropped (StreamAlert.WentLiveThisRun).
        // Bug hunt 29 lookback: Test the stream's own stream (StreamAlert.StreamingForTheStrip) doesn't count as going live.
        var nowUtc = DateTime.UtcNow;
        var night = StreamTonight.NightOf(nowUtc);
        var testRunning = (_streamMainRunning && _streamLongRun == StreamPageLayout.LongRun.TestTheStream) || _streamFlow?.Testing == true;
        var counts = StreamAlert.StreamingForTheStrip(streaming, testRunning, _streamTestEndedUtc, nowUtc);
        (_streamWentLiveThisRun, _streamStopWentAheadUtc) = StreamAlert.WentLiveThisRun(
            _streamWentLiveThisRun, counts, _streamStopWentAheadUtc, _streamLiveNight is { } liveNight && liveNight < night, nowUtc);
        _streamLiveNight = counts ? night : _streamWentLiveThisRun ? _streamLiveNight : null;

        StreamAlert.Alert? alert = null;

        if (_settings.VideoEnabled)
        {
            var input = StreamInput();
            var chain = _streamPage is { Shown.Count: > 0 } page ? page.Shown : StreamChain.For(input);
            var live = input.OpenPieceSinceUtc is not null || input.Obs == StreamChain.ObsState.Streaming;

            // WHY (30 Nov 2026, asked by Asher after bug hunt 26): every
            // amber light showed while live, so a warning that was there
            // before Go live was pressed (the Sound light, on default
            // settings) sat across every page all night. What was amber at
            // going live is kept here and left off the strip; the rule is
            // StreamAlert.SeenAtGoingLive. "Going live" is the moment this
            // page starts counting as live, the same test the strip always
            // used. Kept up on the Stream page too, where no strip shows.
            _streamAlertLiveSinceUtc = live ? _streamAlertLiveSinceUtc ?? input.NowUtc : null;
            _streamAlertSeen = StreamAlert.SeenAtGoingLive(_streamAlertSeen, chain, live, StreamAlert.StillGoingLive(_streamAlertLiveSinceUtc, input.NowUtc));
            // WHY (30 Nov 2026, bug hunt 27 L7 and L8): the dismiss was worked
            // out from the strip after it was hidden for the Stream page, so a
            // visit there forgot it, and it compared the exact words, so a
            // count that ticked ("no sound for 32 seconds") brought it back.
            // StreamAlert.Next keeps it from the lights, the page or not.
            var tick = StreamAlert.Next(chain, true, live, _streamWentLiveThisRun, pageStream.Visible, _streamAlertSeen, _streamAlertShown, _streamAlertDismissed);
            _streamAlertDismissed = tick.Dismissed;
            alert = tick.Shows;
        }
        else
        {
            // Race video off is not live: a later stream starts again, and nothing stays dismissed.
            _streamAlertLiveSinceUtc = null;
            _streamAlertSeen = null;
            _streamAlertDismissed = null;
        }

        if (alert == _streamAlertShown)
        {
            return;
        }

        var before = _streamAlertShown;
        _streamAlertShown = alert;

        if (alert is null)
        {
            _streamAlertBar.Visible = false;
            return;
        }

        var red = alert.Light == StreamChain.Light.Red;
        _streamAlertBar.BackColor = AppTheme.Surface;

        foreach (Control part in _streamAlertBar.Controls)
        {
            if (part is Panel gap)
            {
                gap.BackColor = AppTheme.Surface;
            }
        }

        _streamAlertWords.ForeColor = AppTheme.TextDark;

        if (_streamAlertMark is not null)
        {
            // The same marks as the Stream page's lights: ✕ red, ! amber.
            _streamAlertMark.Text = red ? "✕" : "!";
            _streamAlertMark.ForeColor = red ? AppTheme.Danger : AppTheme.Warning;
        }

        _streamAlertWords.Text = alert.Words;
        _streamAlertBar.Invalidate();
        _streamAlertTip.SetToolTip(_streamAlertWords, alert.Words);
        _streamAlertBar.Visible = true;

        // Whoever is in OBS or another window sees the taskbar button flash.
        if (StreamAlert.JustWentRed(before, alert) && !ContainsFocus)
        {
            FlashTaskbar();
        }
    }

    private void FlashTaskbar()
    {
        try
        {
            var info = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = Handle, Flags = 3 | 12, Count = 0, Timeout = 0 };
            FlashWindowEx(ref info);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ObjectDisposedException or InvalidOperationException)
        {
            // Only a nudge: the strip itself still shows.
        }
    }

    // FLASHW_ALL (3) | FLASHW_TIMERNOFG (12): flash until the window comes to the front.
    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);
}
