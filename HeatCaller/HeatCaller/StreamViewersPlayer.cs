using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace HeatCaller;

/// <summary>
/// WHAT VIEWERS SEE (28 Nov 2026, stream setup plan S11.4): a small, muted
/// copy of tonight's live video on the Stream page, opened by Show what
/// viewers see and gone again with Hide.
///
/// WHY: a director had no way to see what YouTube was actually sending out
/// - the picture, the overlay, how far behind it ran - without a phone in
/// his hand. Closed by default, and nothing is loaded from YouTube until
/// the press: the engine is made when it opens and thrown away when it
/// closes, so a laptop that never presses it never talks to YouTube from
/// here. The page is the laptop's own (StreamWiring.ViewersPageHtml), and
/// the window goes nowhere else; a link out of YouTube's player opens in
/// the browser.
///
/// Like OverlayPreview, it needs the WebView2 runtime; without it,
/// <see cref="OpenAsync"/> says so and the Stream page opens the video in
/// the browser instead.
/// </summary>
internal sealed class StreamViewersPlayer : Panel
{
    /// <summary>The player's size at the normal text size: 16:9, small enough to sit in the card.</summary>
    private const int PlayerWidth = 384;

    private readonly Label _words = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false };
    private WebView2? _web;
    private string _origin = string.Empty;

    public StreamViewersPlayer()
    {
        Visible = false;
        BackColor = Color.Black;
        Margin = Padding.Empty;
        _words.ForeColor = Color.FromArgb(0xE7, 0xE9, 0xF0);
        _words.BackColor = Color.Transparent;
        _words.Dock = DockStyle.Fill;
        Controls.Add(_words);
    }

    /// <summary>True while it is open.</summary>
    public bool Open => Visible;

    /// <summary>
    /// Opens the player on <paramref name="pageUrl"/> (the laptop's viewers
    /// page). False when the engine can't start here - no WebView2 - so the
    /// caller can open the browser instead.
    /// </summary>
    public async Task<bool> OpenAsync(string pageUrl)
    {
        if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out var page))
        {
            return false;
        }

        _origin = page.GetLeftPart(UriPartial.Authority);
        Size = new Size(UiLayout.AtTextSize(PlayerWidth), UiLayout.AtTextSize(PlayerWidth) * 9 / 16);
        Say("Opening the video...");
        Visible = true;

        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeatCaller", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, folder);

            if (IsDisposed || !Visible)
            {
                return true;
            }

            var web = new WebView2 { DefaultBackgroundColor = Color.Black, Dock = DockStyle.Fill, Visible = false };
            _web = web;
            Controls.Add(web);
            web.BringToFront();
            await web.EnsureCoreWebView2Async(env);

            if (IsDisposed || web.IsDisposed || !ReferenceEquals(web, _web))
            {
                return true;
            }

            var core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;

            // The window shows the laptop's page and nothing else; YouTube's
            // player is a frame inside it.
            core.NavigationStarting += (_, e) =>
            {
                if (!e.Uri.StartsWith(_origin + "/", StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                }
            };

            // "Watch on YouTube" and the like go to the browser.
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;

                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps
                    && (link.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase) || link.Host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase)))
                {
                    AppSupport.Open(link.AbsoluteUri);
                }
            };

            core.NavigationCompleted += (_, e) =>
            {
                if (e.IsSuccess)
                {
                    web.Visible = true;
                    _words.Visible = false;
                }
                else
                {
                    Say("The video couldn't open here. Is the Wi-Fi server running?");
                }
            };

            core.Navigate(pageUrl);
            return true;
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Close();
            return false;
        }
        catch (Exception)
        {
            // Anything else from the engine (a missing loader, a cancelled
            // start) is the same answer: no player here, the browser instead.
            // Never an unhandled error on the window in the middle of a night.
            Close();
            return false;
        }
    }

    /// <summary>Closes the player and lets the engine go, so nothing more is fetched or played.</summary>
    public void Close()
    {
        var web = _web;
        _web = null;
        Visible = false;

        if (web is not null)
        {
            Controls.Remove(web);
            web.Dispose();
        }
    }

    private void Say(string words)
    {
        _words.Text = words;
        _words.Visible = true;
        _words.BringToFront();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _web?.Dispose();
            _web = null;
        }

        base.Dispose(disposing);
    }
}
