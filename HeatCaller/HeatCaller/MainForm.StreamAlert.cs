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
    private StreamAlert.Alert? _streamAlertShown;
    private readonly ToolTip _streamAlertTip = new();
    private bool _streamWentLiveThisRun;

    // 30 Nov 2026 (asked by Asher after bug hunt 26): since when the page has counted as live, and the amber lights seen at going live (StreamAlert.SeenAtGoingLive).
    private DateTime? _streamAlertLiveSinceUtc;
    private IReadOnlyDictionary<StreamChain.LinkId, string>? _streamAlertSeen;

    private void BuildStreamAlert()
    {
        var bar = new Panel { Dock = DockStyle.Top, Visible = false, Padding = new Padding(UiLayout.AtDpi(12), UiLayout.AtDpi(6), UiLayout.AtDpi(8), UiLayout.AtDpi(6)) };
        var words = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Font = new Font(Font, FontStyle.Bold) };
        var open = new Button { Text = "Open Stream", AutoSize = true, Dock = DockStyle.Right };
        AppTheme.StyleButton(open, AppTheme.ButtonKind.Secondary);
        open.Click += (_, _) => GoToPage("Stream");
        bar.Controls.Add(words);
        bar.Controls.Add(open);
        bar.Height = Math.Max(open.PreferredSize.Height, words.PreferredHeight) + bar.Padding.Vertical;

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

        _streamWentLiveThisRun |= streaming;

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
            alert = StreamAlert.For(chain, true, live, _streamWentLiveThisRun, pageStream.Visible, _streamAlertSeen);
        }
        else
        {
            // Race video off is not live: a later stream starts again.
            _streamAlertLiveSinceUtc = null;
            _streamAlertSeen = null;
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
        _streamAlertBar.BackColor = red ? AppTheme.Danger : AppTheme.Warning;
        _streamAlertWords.ForeColor = red ? AppTheme.OnDanger : AppTheme.OnWarning;
        _streamAlertWords.Text = alert.Words;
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
