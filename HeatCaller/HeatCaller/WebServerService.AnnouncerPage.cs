using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// The iPad Announcer's page, /announcer (plans/announcer-tablet-plan.md,
/// sections 2, 3a, 6 and 6a, step 7).
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "explore and plan adding the announcer screen as a
/// web formated for an ipad as a new local screen", "should be able to change
/// the theme from the web app and font size like you can on the relay",
/// "with the high contrast mode", "app needs to be branded like the relay"):
/// the page only draws what the PC's view says and sends presses; every rule
/// is the PC's. Its words come from the PC's own constants, so the two screens
/// can't say different things. The high-contrast colors are the relay's,
/// copied (the relay is frozen), with a test that reads relay/src/pages.ts so
/// the two can't drift apart unseen.
/// </remarks>
public sealed partial class WebServerService
{
    /// <summary>The page's address, and its home-screen icon's.</summary>
    internal const string AnnouncerPath = "/announcer";
    internal const string AnnouncerIconPath = "/announcer/icon.png";

    /// <summary>The PC is called lost after this long with no answer.</summary>
    internal const int AnnouncerLostAfterMs = 2000;

    /// <summary>What the page says when the PC is lost.</summary>
    internal const string AnnouncerLostWords = "Can't reach the race PC";

    /// <summary>The relay's high-contrast colors (relay/src/pages.ts, READABLE OUTDOORS), dark then light. Checked against the relay by a test.</summary>
    internal const string AnnouncerHighContrastCss = """
        html.hc { --bg: #000000; --surface: #000000; --row-alt: #000000; --text: #FFFFFF; --muted: #E6E6E6; --border: #FFFFFF;
          --primary: #FF66C4; --on-primary: #000000; --accent: #5CF0FF; --good: #5CFF9E; --bad: #FF8095; --warn: #FFD15C;
          --tonal: #000000; --on-tonal: #FFFFFF; --ring: #FFFFFF; --raised: #000000; --hair: #FFFFFF; }
        html.hc.hcl { --bg: #FFFFFF; --surface: #FFFFFF; --row-alt: #FFFFFF; --text: #000000; --muted: #222222; --border: #000000;
          --primary: #A3005A; --on-primary: #FFFFFF; --accent: #005F6B; --good: #006B2E; --bad: #A0001A; --warn: #7A5200;
          --tonal: #FFFFFF; --on-tonal: #000000; --ring: #000000; --raised: #FFFFFF; --hair: #000000; }
        html.hc .card, html.hc .banner, html.hc .rail button, html.hc .foot button, html.hc .strip button { border: 2px solid var(--border); }
        """;

    /// <summary>The words the page shows, from the PC's own constants where the PC has them.</summary>
    internal static IReadOnlyDictionary<string, string> AnnouncerWords { get; } = new Dictionary<string, string>
    {
        ["title"] = "Announcer",
        ["sayIt"] = AnnouncerControl.SayItCaption,
        ["notNow"] = AnnouncerControl.NotNowCaption,
        ["quiet"] = BoothHands.QuietCaption,
        ["talkAgain"] = BoothHands.TalkAgainCaption,
        ["takeIt"] = BoothHands.YouTakeItCaption,
        ["imBack"] = BoothHands.ImBackCaption,
        ["hold"] = AnnouncerControl.HoldToAskCaption,
        ["room"] = AnnouncerControl.RoomCaption,
        ["ask"] = AnnouncerControl.AskCaption,
        ["bringBack"] = AnnouncerPressRules.BringBackCaption,
        ["askBetween"] = "between races",
        ["correction"] = AnnouncerControl.CorrectionCaption,
        ["moveLeft"] = AnnouncerControl.MoveLeftCaption,
        ["moveRight"] = AnnouncerControl.MoveRightCaption,
        ["moveUp"] = AnnouncerControl.MoveUpCaption,
        ["moveDown"] = AnnouncerControl.MoveDownCaption,
        ["hide"] = AnnouncerControl.HideCardCaption,
        ["showHidden"] = AnnouncerControl.ShowHiddenCaption,
        ["putBack"] = AnnouncerControl.PutCardsBackCaption,
        ["order"] = AnnouncerControl.CardName(AnnouncerCard.RunningOrder),
        ["talk"] = AnnouncerControl.CardName(AnnouncerCard.TalkingPoints),
        ["spotlight"] = AnnouncerControl.CardName(AnnouncerCard.Spotlight),
        ["summary"] = AnnouncerControl.CardName(AnnouncerCard.LastRaceSummary),
        ["nothing"] = BoothCard.NothingNow,
        ["talkEmpty"] = "Talking points come up here as a race goes on.",
        ["tapDriver"] = "Tap a driver to see their story.",
        ["lost"] = AnnouncerLostWords,
        ["sending"] = "sending",
        ["noAnswer"] = "The PC didn't answer. Try again, or use the PC.",
        ["more"] = "More",
        ["textLook"] = "Text size and look",
        ["arrange"] = "Arrange",
        ["raceControl"] = "Race Control",
        ["address"] = "This PC:",
        ["done"] = "Done",
        ["contrast"] = "Contrast",
        ["contrastDark"] = "Contrast: dark",
        ["contrastLight"] = "Contrast: light",
        ["look"] = "Look",
        ["clubLook"] = "The club's look",
        ["next"] = "Next:",
        ["marshals"] = "Marshals:",
        ["held"] = "Held while you touch it",
        ["pin"] = "Announcer PIN",
        ["open"] = "Open",
        ["asleep"] = "This iPad was asleep for",
    };

    /// <summary>The first screen's tips (section 6).</summary>
    internal static readonly string[] AnnouncerTips =
    {
        "Best on a stand, sideways.",
        "Set Auto-Lock to Never in Settings, or use Guided Access, so the screen stays on.",
        "To open it full screen, add it to the Home Screen from Safari's Share button.",
        "Quiet and You Take It are always down the right edge. The PC's pedal still works.",
    };

    /// <summary>The looks the page offers: the club's first, then every built-in look, each with its colors.</summary>
    private IReadOnlyList<object> AnnouncerLooks()
    {
        var club = CurrentPageLook();
        var clubLook = _settings is null ? AppTheme.Active : Looks.ForDisplays(_settings);
        var list = new List<object>
        {
            new { key = string.Empty, name = AnnouncerWords["clubLook"], scheme = club.Scheme, root = club.Root, swatch = Swatch(clubLook) },
        };

        foreach (var look in Looks.BuiltIn)
        {
            var resolved = Looks.Resolve(look);
            var page = PageLookFor(resolved);
            list.Add(new { key = look.Key, name = look.Name, scheme = page.Scheme, root = page.Root, swatch = Swatch(resolved) });
        }

        return list;

        static string[] Swatch(ResolvedLook look) => new[] { look.Hex.Bg, look.Hex.Primary, look.Hex.Text };
    }

    /// <summary>The look the iPad picked, or the club's.</summary>
    private PageLook AnnouncerPageLook()
    {
        var key = AnnouncerTabletRules.LookOf(_settings?.AnnouncerTabletLook);
        return key.Length > 0 && Looks.Find(key) is { } look ? PageLookFor(Looks.Resolve(look)) : CurrentPageLook();
    }

    /// <summary>GET /announcer/icon.png: the club's logo, or HeatCaller's sun on the look's color, 180 pixels square.</summary>
    private void HandleAnnouncerIcon(HttpListenerContext context)
    {
        byte[] png;

        try
        {
            png = AnnouncerIconPng();
        }
        catch
        {
            context.Response.StatusCode = 404;
            WriteText(context, "Not found");
            return;
        }

        context.Response.ContentType = "image/png";
        context.Response.ContentLength64 = png.Length;
        context.Response.OutputStream.Write(png, 0, png.Length);
        context.Response.OutputStream.Close();
    }

    /// <summary>The home-screen icon, as the relay draws its own: the logo on its plate, or the sun.</summary>
    internal byte[] AnnouncerIconPng()
    {
        const int Size = 180;
        var look = _settings is null ? AppTheme.Active : Looks.ForDisplays(_settings);
        var file = _settings?.RelayLogoFile;
        var logo = _settings is not null ? ClubLogo.PngBytes(file) : null;

        using var bitmap = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            if (logo is not null)
            {
                g.Clear(ClubLogo.PlateFor(file, look.Background) ?? look.Background);
                using var stream = new MemoryStream(logo);
                using var image = Image.FromStream(stream);
                g.DrawImage(image, new Rectangle(12, 12, Size - 24, Size - 24));
            }
            else
            {
                g.Clear(look.Background);
                HeatCallerMark.DrawSun(g, new RectangleF(30, 30, Size - 60, Size - 60), look.Primary);
            }
        }

        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        return output.ToArray();
    }

    /// <summary>The iPad Announcer page.</summary>
    internal string BuildAnnouncerPage()
    {
        var look = AnnouncerPageLook();
        var club = _settings is null ? string.Empty : PinMailer.ClubName(_settings);
        var clubHtml = WebUtility.HtmlEncode(club);
        var words = JsonSerializer.Serialize(AnnouncerWords);
        var looks = JsonSerializer.Serialize(AnnouncerLooks());
        var tips = string.Concat(AnnouncerTips.Select(t => "<li>" + WebUtility.HtmlEncode(t) + "</li>"));
        var homeTitle = WebUtility.HtmlEncode(club.Length > 0 ? club : AnnouncerWords["title"]);
        static string H(string key) => WebUtility.HtmlEncode(AnnouncerWords[key]);

        return $$"""
        <!DOCTYPE html><html class="{{look.Scheme}}" lang="en"><head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
        <meta name="color-scheme" content="{{look.Scheme}}"><meta name="theme-color" content="{{look.ThemeColor}}">
        <meta name="apple-mobile-web-app-capable" content="yes"><meta name="mobile-web-app-capable" content="yes">
        <meta name="apple-mobile-web-app-title" content="{{homeTitle}}">
        <meta name="apple-mobile-web-app-status-bar-style" content="{{(look.Scheme == "light" ? "default" : "black-translucent")}}">
        <link rel="apple-touch-icon" href="{{AnnouncerIconPath}}">
        <title>{{homeTitle}} - Announcer</title>
        <style id="lk">{{look.Root}}</style>
        <style>{{SharedStyle}}
        :root { --warn:#E0A030; --ts:1; --safe-t:env(safe-area-inset-top,0px); --safe-r:env(safe-area-inset-right,0px);
                --safe-b:env(safe-area-inset-bottom,0px); --safe-l:env(safe-area-inset-left,0px); }
        {{AnnouncerHighContrastCss}}
        [hidden] { display:none !important; }
        html, body { height:100%; overflow:hidden; overscroll-behavior:none; }
        html[data-ts="115"] { --ts:1.15; } html[data-ts="130"] { --ts:1.3; }
        body { font-size:calc(17px * var(--ts)); -webkit-user-select:none; user-select:none; -webkit-text-size-adjust:100%;
               padding:var(--safe-t) var(--safe-r) var(--safe-b) var(--safe-l); }
        button { font:inherit; color:var(--text); background:var(--raised); border:1px solid var(--border); border-radius:12px;
                 min-height:44px; min-width:44px; padding:0 14px; font-weight:700; cursor:pointer; touch-action:manipulation; }
        button:disabled { opacity:.45; cursor:default; }
        button.sending { opacity:.6; }
        a { color:var(--primary); }
        .cond { font-family:var(--cond); font-stretch:condensed; }
        #app { height:100%; display:grid; grid-template-columns:minmax(0,1fr) auto;
               grid-template-rows:auto auto minmax(0,1fr) auto; }
        #app.norail { grid-template-columns:minmax(0,1fr); }
        /* The now strip */
        .strip { grid-column:1 / -1; display:flex; align-items:center; gap:14px; padding:8px 14px; border-bottom:1px solid var(--border); min-height:64px; }
        .brand { display:flex; align-items:center; gap:10px; min-width:0; flex:0 1 auto; }
        .brand .logo { width:44px; height:44px; }
        .brand .club { font-weight:700; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; max-width:22vw; }
        .brand .what { font-family:var(--cond); font-stretch:condensed; letter-spacing:.12em; color:var(--muted); font-weight:700; text-transform:uppercase; }
        .st { font-family:var(--cond); font-stretch:condensed; font-weight:700; letter-spacing:.08em; font-size:calc(22px * var(--ts)); white-space:nowrap; }
        .st.good { color:var(--good); } .st.bad { color:var(--bad); } .st.warm { color:var(--warn); } .st.accent { color:var(--primary); } .st.muted { color:var(--muted); }
        .clock { display:flex; align-items:baseline; gap:10px; white-space:nowrap; }
        .clock .big { font-family:var(--cond); font-stretch:condensed; font-weight:700; font-size:calc(34px * var(--ts)); line-height:1; }
        .clock .small { color:var(--muted); font-size:calc(15px * var(--ts)); }
        .deck { flex:1 1 auto; min-width:0; color:var(--muted); white-space:nowrap; overflow:hidden; text-overflow:ellipsis; font-size:calc(15px * var(--ts)); }
        .dot { display:none; align-items:center; gap:6px; color:var(--warn); font-weight:700; white-space:nowrap; }
        .dot::before { content:""; width:12px; height:12px; border-radius:50%; background:var(--warn); }
        body.lost .dot { display:inline-flex; }
        /* The banner */
        .banner { grid-column:1; margin:10px 0 0 14px; padding:12px 16px; border-radius:16px; background:var(--surface);
                  border:2px solid var(--border); display:grid; grid-template-columns:minmax(0,1fr) auto; gap:6px 16px; position:relative; overflow:hidden; }
        .banner .head { grid-column:1; font-size:calc(14px * var(--ts)); color:var(--muted); font-weight:700; text-transform:uppercase; letter-spacing:.08em; min-height:1.3em; }
        .banner .bigl { grid-column:1; font-family:var(--cond); font-stretch:condensed; font-weight:700; line-height:1.1;
                        font-size:calc(38px * var(--ts)); min-height:2.2em; display:flex; align-items:center; }
        .banner .smalll { grid-column:1; color:var(--soft); min-height:2.6em; font-size:calc(17px * var(--ts)); }
        .banner .acts { grid-column:2; grid-row:1 / span 3; display:flex; flex-direction:column; gap:10px; justify-content:center; }
        .banner .acts button { min-width:150px; min-height:64px; font-size:calc(20px * var(--ts)); }
        .banner .acts .say { background:var(--primary); color:var(--on-primary); border-color:transparent; }
        .banner .fresh { position:absolute; left:0; bottom:0; height:5px; background:var(--primary); width:0; }
        .banner.flash { animation:flash .6s ease-out 1; }
        @keyframes flash { from { box-shadow:0 0 0 4px var(--primary) inset; } to { box-shadow:0 0 0 0 transparent inset; } }
        body.lost .banner { border-color:var(--warn); }
        /* The rail */
        .rail { grid-column:2; grid-row:2 / span 3; display:flex; flex-direction:column; gap:12px; padding:10px 14px 14px 14px; }
        .rail button { min-width:180px; min-height:88px; font-size:calc(22px * var(--ts)); border-radius:16px; }
        .rail .quiet { background:var(--bad); color:#FFFFFF; border-color:transparent; font-size:calc(26px * var(--ts)); flex:0 0 auto; }
        .rail .quiet.on { background:var(--good); color:#000000; }
        .rail .take.on { background:var(--primary); color:var(--on-primary); }
        .rail .gap { flex:1 1 auto; }
        .rail .hold { touch-action:none; -webkit-touch-callout:none; min-height:120px; }
        .rail .hold.down { background:var(--primary); color:var(--on-primary); }
        /* The columns */
        .cols { grid-column:1; min-height:0; display:grid; gap:12px; padding:12px 0 0 14px;
                grid-template-columns:minmax(0, var(--lw, 1fr)) auto minmax(0, var(--rw, 1fr)); grid-template-rows:minmax(0,1fr); }
        .cols.one { grid-template-columns:minmax(0,1fr); }
        .col { min-height:0; display:flex; flex-direction:column; gap:12px; }
        .split { width:0; }
        body.arranging .split { width:28px; border-radius:14px; background:var(--raised); cursor:col-resize; touch-action:none; }
        .cols.one .split { display:none; }
        .card { background:var(--surface); border:1px solid var(--border); border-radius:16px; display:flex; flex-direction:column; min-height:0; }
        .card.fills { flex:1 1 0; }
        /* Upright, the order gets twice the talking points' share, so a full heat
           shows whole rather than scrolling beside empty talking points (U5). */
        .cols.one .card.fills[data-card="order"] { flex-grow:2; }
        .card .cap { display:flex; align-items:center; gap:8px; padding:8px 12px; border-bottom:1px solid var(--hair);
                     font-size:calc(13px * var(--ts)); font-weight:700; letter-spacing:.1em; text-transform:uppercase; color:var(--muted); }
        .card .cap .t { flex:1 1 auto; }
        .card .cap button { min-height:40px; font-size:calc(14px * var(--ts)); letter-spacing:0; text-transform:none; }
        .card .body { overflow-y:auto; -webkit-overflow-scrolling:touch; overscroll-behavior:contain; min-height:0; flex:1 1 auto; padding:4px 0; }
        .card .arr { display:none; flex-wrap:wrap; gap:8px; padding:8px 12px; border-bottom:1px solid var(--hair); }
        body.arranging .card .arr { display:flex; }
        .card .arr button { min-height:52px; }
        body.lost .cols { opacity:.55; }
        .age { display:none; color:var(--warn); font-weight:700; padding:0 12px; }
        body.lost .age { display:block; }
        /* Running order */
        .row { display:grid; grid-template-columns:3.2em 22px minmax(0,1fr) auto; align-items:center; gap:10px; padding:0 12px;
               min-height:44px; border-bottom:1px solid var(--hair); position:relative; }
        .card.tight .row { min-height:36px; }
        .row .pl { font-family:var(--cond); font-stretch:condensed; font-weight:700; font-size:calc(26px * var(--ts)); color:var(--muted); }
        .row.p1 .pl { color:var(--primary); }
        .row .sw { width:22px; height:22px; border-radius:6px; overflow:hidden; display:flex; flex-direction:column; }
        .row .sw i { flex:1 1 0; }
        .row .nm { font-size:calc(24px * var(--ts)); font-weight:700; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }
        .card.tight .row .nm { font-size:calc(22px * var(--ts)); }
        .row .nm .fl { color:var(--primary); margin-left:6px; font-size:.75em; }
        .row .nm .up { color:var(--good); margin-left:6px; font-size:.75em; }
        .row .gp { font-family:var(--cond); font-stretch:condensed; font-size:calc(22px * var(--ts)); white-space:nowrap; text-align:right; }
        .row.battle .gp { font-weight:800; }
        .row.battle::before { content:""; position:absolute; left:4px; top:-50%; height:100%; border-left:3px solid var(--primary);
                              border-top:3px solid var(--primary); border-bottom:3px solid var(--primary); width:5px; }
        .row.open { background:var(--p1-tint); }
        .story { padding:6px 16px 10px 4.6em; color:var(--soft); border-bottom:1px solid var(--hair); }
        .story div { padding:2px 0; }
        .held-bar { height:3px; background:var(--primary); width:0; }
        .card.held .held-bar { width:100%; }
        .marsh { padding:8px 12px; color:var(--muted); }
        /* Talking points */
        .pt { padding:8px 12px; border-bottom:1px solid var(--hair); font-size:calc(17px * var(--ts)); }
        .pt.new { font-size:calc(20px * var(--ts)); }
        .pt .tm { color:var(--muted); margin-right:8px; font-size:.8em; }
        .pt.said { color:var(--accent); }
        .pt.picked { outline:2px solid var(--primary); outline-offset:-2px; }
        .empty { padding:18px 12px; color:var(--muted); text-align:left; }
        .lines div { padding:4px 12px; }
        /* The foot bar */
        .foot { grid-column:1; display:flex; align-items:center; gap:10px; padding:10px 0 12px 14px; flex-wrap:wrap; }
        .foot .room.on { background:var(--primary); color:var(--on-primary); border-color:transparent; }
        .foot .chip { padding:6px 10px; border-radius:10px; border:1px solid var(--warn); color:var(--warn); font-weight:700; }
        .foot .chip.off { border-color:var(--bad); color:var(--bad); }
        .foot .said { flex:1 1 auto; min-width:0; color:var(--muted); white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }
        .foot .answer { flex:1 1 100%; color:var(--text); }
        /* Sheets */
        .sheet { position:fixed; inset:0; z-index:20; background:rgba(0,0,0,.55); display:flex; align-items:flex-start; justify-content:center;
                 padding:calc(20px + var(--safe-t)) 14px 14px; }
        .sheet[hidden] { display:none; }
        .sheet .in { background:var(--surface); border:1px solid var(--border); border-radius:18px; padding:16px; width:min(640px,100%);
                     max-height:100%; overflow-y:auto; }
        .sheet .row2 { display:flex; flex-wrap:wrap; gap:10px; align-items:center; margin:10px 0; }
        .sheet .row2 button { min-height:52px; }
        .sheet button[aria-pressed="true"] { background:var(--primary); color:var(--on-primary); border-color:transparent; }
        /* WHY (6 Dec 2026, Asher): while arranging, the sheet sits over the rail's
           empty middle, not across the bottom card, so every card's Move buttons stay
           in reach. It covers Hold to ask, which nobody needs while moving cards. */
        #arrSheet { inset:auto 14px 14px auto; padding:0; background:transparent; pointer-events:none; }
        #arrSheet .in { width:208px; pointer-events:auto; box-shadow:0 8px 30px rgba(0,0,0,.5); }
        #arrSheet .row2 { flex-direction:column; align-items:stretch; }
        .looks { display:grid; grid-template-columns:repeat(auto-fill,minmax(170px,1fr)); gap:8px; }
        .looks button { display:flex; align-items:center; gap:8px; text-align:left; min-height:52px; font-weight:600; }
        .looks .sw { display:flex; width:42px; height:24px; border-radius:6px; overflow:hidden; border:1px solid var(--border); flex:none; }
        .looks .sw i { flex:1 1 0; }
        .ask input, .pinbox input { width:100%; font:inherit; font-size:calc(20px * var(--ts)); padding:12px; border-radius:12px;
                     border:1px solid var(--border); background:var(--bg); color:var(--text); -webkit-user-select:text; user-select:text; }
        .ask .ans { min-height:2.6em; margin:8px 0; }
        .pinbox { max-width:520px; margin:8vh auto 0; padding:20px; }
        .pinbox h1 { margin-bottom:16px; }
        .pinbox .err { color:var(--bad); font-weight:700; min-height:1.4em; margin:8px 0; }
        .pinbox ul { color:var(--muted); padding-left:1.2em; }
        .pinbox li { margin:6px 0; }
        .toast { position:fixed; left:50%; top:calc(12px + var(--safe-t)); transform:translateX(-50%); z-index:30; background:var(--surface);
                 border:2px solid var(--border); border-radius:12px; padding:10px 16px; font-weight:700; max-width:90vw; }
        .toast[hidden] { display:none; }
        /* Under 600 points the rail is one row along the bottom (U7). */
        @media (max-width:599px) {
          #app { grid-template-columns:minmax(0,1fr); grid-template-rows:auto auto minmax(0,1fr) auto auto; }
          .rail { grid-column:1; grid-row:5; flex-direction:row; padding:8px 14px 10px; }
          .rail button { min-width:0; flex:1 1 0; min-height:72px; }
          .rail .gap { display:none; }
          .banner, .cols, .foot { margin-right:14px; padding-right:0; }
          .banner .acts button { min-width:110px; }
          #arrSheet { inset:auto 14px 10px 14px; }
          #arrSheet .in { width:auto; }
          #arrSheet .row2 { flex-direction:row; }
        }
        @media (prefers-reduced-motion: reduce) { .banner.flash { animation:none; } }
        </style></head><body data-look="{{look.Fingerprint}}">
        <div id="pinScreen" class="pinbox" hidden>
          <h1>{{look.Logo}}<span>{{clubHtml}}</span> <span class="cond">ANNOUNCER</span></h1>
          <form id="pinForm"><input id="pinIn" type="password" inputmode="numeric" autocomplete="off" placeholder="{{H("pin")}}">
          <div class="err" id="pinErr" role="alert"></div>
          <button type="submit" style="width:100%;min-height:56px">{{H("open")}}</button></form>
          <ul>{{tips}}</ul>
          {{HeatCallerMark.PageFooterHtml}}
        </div>
        <div id="app" hidden>
          <div class="strip">
            <div class="brand">{{look.Logo}}<span class="club">{{clubHtml}}</span><span class="what">{{H("title")}}</span></div>
            <span class="st" id="st">-</span>
            <span class="clock"><span class="big" id="cbig"></span><span class="small" id="csmall"></span></span>
            <span class="deck" id="deck"></span>
            <span class="dot" role="status">{{AnnouncerLostWords}}</span>
            <button id="moreBtn" aria-haspopup="dialog">{{H("more")}}</button>
          </div>
          <div class="banner" id="banner" hidden>
            <div class="head" id="bhead"></div>
            <div class="bigl" id="bbig"></div>
            <div class="smalll" id="bsmall"></div>
            <div class="acts"><button class="say" id="sayBtn">{{H("sayIt")}}</button><button id="notBtn">{{H("notNow")}}</button><button id="backBtn" hidden>{{H("bringBack")}}</button></div>
            <div class="fresh" id="bfresh"></div>
          </div>
          <div class="rail" id="rail" hidden>
            <button class="quiet" id="quietBtn">{{H("quiet")}}</button>
            <button class="take" id="takeBtn">{{H("takeIt")}}</button>
            <div class="gap"></div>
            <button class="hold" id="holdBtn">{{H("hold")}}</button>
          </div>
          <div class="cols" id="cols"><div class="col" id="colL"></div><div class="split" id="split"></div><div class="col" id="colR"></div></div>
          <div class="foot" id="foot">
            <button class="room" id="roomBtn" aria-pressed="false">{{H("room")}}</button>
            <button id="askBtn">{{H("ask")}}</button>
            <span id="chips"></span>
            <span class="said" id="said" role="status" aria-live="polite"></span>
          </div>
        </div>
        <div class="sheet" id="moreSheet" role="dialog" aria-modal="true" hidden><div class="in">
          <div class="row2"><button id="readBtn">{{H("textLook")}}</button><button id="arrBtn">{{H("arrange")}}</button>
          <a href="/remote" target="_blank" rel="noopener"><button tabindex="-1">{{H("raceControl")}}</button></a></div>
          <p>{{H("address")}} <b id="addr"></b></p>
          <div class="row2"><button class="shut">{{H("done")}}</button></div>
        </div></div>
        <div class="sheet" id="readSheet" role="dialog" aria-modal="true" hidden><div class="in">
          <div class="row2" id="tsRow"><button data-ts="100">A</button><button data-ts="115">A+</button><button data-ts="130">A++</button>
          <button id="hcBtn">{{H("contrast")}}</button></div>
          <h2>{{H("look")}}</h2><div class="looks" id="lookList"></div>
          <div class="row2"><button class="shut">{{H("done")}}</button></div>
          {{HeatCallerMark.PageFooterHtml}}
        </div></div>
        <div class="sheet" id="arrSheet" role="dialog" aria-modal="true" hidden><div class="in">
          <div class="row2" id="hiddenRow"></div>
          <div class="row2"><button id="putBackBtn">{{H("putBack")}}</button><button class="shut" id="arrDone">{{H("done")}}</button></div>
          <p id="arrSaid" class="said"></p>
          {{HeatCallerMark.PageFooterHtml}}
        </div></div>
        <div class="sheet ask" id="askSheet" role="dialog" aria-modal="true" hidden><div class="in">
          <div class="ans" id="askAns" role="status" aria-live="polite"></div>
          <form id="askForm"><input id="askIn" type="text" enterkeyhint="send" autocomplete="off" placeholder="Ask HeatCaller: gap to second, where's Mia..."></form>
          <div class="row2"><button class="shut">{{H("done")}}</button></div>
        </div></div>
        <div class="toast" id="toast" role="status" hidden></div>
        <script>
        'use strict';
        const W = {{words}};
        const LOOKS = {{looks}};
        const LOST_MS = {{AnnouncerLostAfterMs}};
        const PIN_KEY = 'hc_announcer_pin';
        const $ = (id) => document.getElementById(id);
        const reduced = (() => { try { return matchMedia('(prefers-reduced-motion: reduce)').matches; } catch (e) { return false; } })();
        let pin = ''; try { pin = localStorage.getItem(PIN_KEY) || ''; } catch (e) {}
        let V = null, ver = null, live = null, lastOk = 0, lastAsk = 0, running = false;
        let stopPolling = false;
        let cardKey = '', cardAt = 0, pick = null, pickedPoint = null, holdUntil = 0, pendingDraw = false;
        let arranging = false, places = {}, upUntil = {}, lastRace = null;
        let capPress = 0;
        ['pointerup', 'pointercancel'].forEach((n) => document.addEventListener(n, () => clearTimeout(capPress)));
        function el(tag, cls, text) { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
        function toast(text, ms) { const t = $('toast'); t.textContent = text; t.hidden = !text; clearTimeout(toast.t); if (text) toast.t = setTimeout(() => { t.hidden = true; }, ms || 3000); }
        function id() { return Date.now().toString(36) + Math.random().toString(36).slice(2, 10); }

        // ---- Reading from the PC ----
        async function poll() {
          if (running) return; running = true;
          try {
            const r = await fetch('/api/announcer' + (ver == null ? '' : '?v=' + ver), { cache:'no-store', headers:{ 'X-Pin': pin } });
            const d = await r.json().catch(() => null);
            if (r.status === 403 && d && d.pin) { askPin(d.needPin ? '' : d.error); return; }
            if (!r.ok || !d) { if (d && d.error) toast(d.error); return; }
            const gap = lastOk ? Date.now() - lastOk : 0;
            if (gap > 60000) toast(W.asleep + ' ' + Math.round(gap / 60000) + ' min.', 5000);
            lastOk = Date.now();
            showApp();
            live = d.live;
            if (d.view) { V = d.view; ver = d.v; draw(); }
            drawLive();
          } catch (e) { /* the lost check below says so */ }
          finally { running = false; lost(); }
        }
        function lost() { document.body.classList.toggle('lost', !!lastOk && Date.now() - lastOk > LOST_MS); drawLost(); }
        function loop() { if (!stopPolling) poll(); }
        setInterval(loop, 500);
        document.addEventListener('visibilitychange', () => { if (!document.hidden && !stopPolling) poll(); });

        // ---- The PIN ----
        function askPin(err) {
          $('app').hidden = true; $('pinScreen').hidden = false; $('pinErr').textContent = err || '';
          stopPolling = true;
        }
        function showApp() { $('pinScreen').hidden = true; $('app').hidden = false; }
        $('pinForm').addEventListener('submit', (e) => {
          e.preventDefault(); pin = $('pinIn').value.trim();
          try { localStorage.setItem(PIN_KEY, pin); } catch (x) {}
          stopPolling = false; ver = null; poll();
        });
        if (!pin) askPin(''); else poll();

        // ---- Drawing ----
        function draw() {
          if (!V) return;
          $('st').textContent = V.state; $('st').className = 'st ' + (V.tone || '');
          $('deck').textContent = V.onDeck || '';
          if (lastRace !== V.race) { lastRace = V.race; pick = null; pickedPoint = null; places = {}; }
          drawBanner(); drawRail(); drawFoot(); drawCards();
        }
        function drawLive() {
          if (!live) return;
          $('cbig').textContent = live.big || ''; $('csmall').textContent = live.small || '';
          $('bfresh').style.width = Math.max(0, Math.min(1, live.fresh || 0)) * 100 + '%';
        }
        function drawLost() {
          const off = document.body.classList.contains('lost');
          const b = V && V.banner;
          $('sayBtn').disabled = off || !(b && b.sayIt); $('notBtn').disabled = off || !(b && b.notNow);
          document.querySelectorAll('.age').forEach((a) => { a.textContent = off ? Math.round((Date.now() - lastOk) / 1000) + ' s old' : ''; });
        }
        function fitBig(node) {
          let size = 38; node.style.fontSize = 'calc(' + size + 'px * var(--ts))';
          while (size > 28 && node.scrollHeight > node.clientHeight + 2) { size -= 2; node.style.fontSize = 'calc(' + size + 'px * var(--ts))'; }
        }
        function drawBanner() {
          const b = V.banner, box = $('banner');
          box.hidden = !b;
          if (!b) return;
          if (b.key !== cardKey) {
            cardKey = b.key; cardAt = Date.now();
            if (!reduced) { box.classList.remove('flash'); void box.offsetWidth; box.classList.add('flash'); }
          }
          $('bhead').textContent = b.heading || '';
          $('bbig').textContent = b.big || W.nothing;
          $('bsmall').textContent = b.small || '';
          fitBig($('bbig'));
          $('sayBtn').disabled = !b.sayIt; $('notBtn').disabled = !b.notNow;
          $('sayBtn').hidden = !b.sayIt && !b.notNow; $('notBtn').hidden = $('sayBtn').hidden;
          // Bring back stands where Not Now was for 5 seconds after it (U3).
          $('backBtn').hidden = !V.bringBack; if (V.bringBack) $('notBtn').hidden = true;
        }
        function drawRail() {
          const b = V.banner;
          $('rail').hidden = !b; $('app').classList.toggle('norail', !b);
          if (!b) return;
          const q = $('quietBtn'), t = $('takeBtn');
          if (!q.classList.contains('sending')) { q.textContent = b.quietText; q.classList.toggle('on', !!b.quiet); }
          if (!t.classList.contains('sending')) { t.textContent = b.takeText; t.classList.toggle('on', !!b.takenOver); }
        }
        function drawFoot() {
          const room = $('roomBtn');
          room.classList.toggle('on', !!V.room); room.setAttribute('aria-pressed', String(!!V.room));
          const ask = $('askBtn'); ask.disabled = !V.askOpen; ask.textContent = V.askOpen ? W.ask : W.ask + ' (' + W.askBetween + ')';
          const chips = $('chips'); chips.textContent = '';
          (V.chips || []).forEach((c) => chips.appendChild(el('span', 'chip' + (c.off ? ' off' : ''), c.text)));
          if (V.answer) $('askAns').textContent = V.answer;
        }

        // ---- The cards ----
        function tablet() { return V.tablet || { left:['order','spotlight'], right:['talk','summary'], hidden:[], share:0.5, followsPc:true, textSize:100, contrast:'auto', look:'' }; }
        function oneColumn() { const ts = tablet().textSize; return innerWidth < 1000 || (ts >= 130 && innerWidth < 1300); }
        function drawCards() {
          if (Date.now() < holdUntil) { pendingDraw = true; return; }
          const T = tablet(), one = oneColumn();
          applyReading(T);
          const cols = $('cols'); cols.classList.toggle('one', one);
          cols.style.setProperty('--lw', T.share + 'fr'); cols.style.setProperty('--rw', (1 - T.share) + 'fr');
          const L = $('colL'), R = $('colR'); L.textContent = ''; R.textContent = '';
          const list = one ? T.left.concat(T.right) : T.left;
          list.forEach((k, i) => L.appendChild(card(k, one ? 'any' : 'left', i, list.length)));
          if (!one) T.right.forEach((k, i) => R.appendChild(card(k, 'right', i, T.right.length)));
          R.hidden = one;
          drawHidden(T);
        }
        function card(key, column, index, count) {
          const c = el('section', 'card' + (key === 'order' || key === 'talk' ? ' fills' : ''));
          c.dataset.card = key;
          const cap = el('div', 'cap'); const t = el('span', 't', W[key]); cap.appendChild(t); c.appendChild(cap);
          const arr = el('div', 'arr');
          if (column === 'left') arr.appendChild(arrBtn(W.moveRight, 'moveto-right', key));
          if (column === 'right') arr.appendChild(arrBtn(W.moveLeft, 'moveto-left', key));
          // WHY (6 Dec 2026, Asher): stacked in one column, the left column's cards
          // sit above the right's, but the PC moves a card up or down its own
          // column only, so the first right card's Move Up did nothing and the
          // last left card's couldn't go down. Across the join both buttons mean
          // the same swap: the first right card goes to the end of the left
          // column (the stacked order doesn't change), then up one. If the second
          // press is lost, the screen looks as it did.
          const T = tablet(), seam = T.left.length;
          const across = column === 'any' && T.right.length > 0 && seam > 0;
          const up = across && index === seam ? swapBtn(W.moveUp, T.right[0]) : arrBtn(W.moveUp, 'up', key);
          up.disabled = index === 0; arr.appendChild(up);
          const dn = across && index === seam - 1 ? swapBtn(W.moveDown, T.right[0]) : arrBtn(W.moveDown, 'down', key);
          dn.disabled = index === count - 1; arr.appendChild(dn);
          arr.appendChild(arrBtn(W.hide, 'hide', key));
          c.appendChild(arr);
          c.appendChild(el('div', 'age'));
          const body = el('div', 'body'); c.appendChild(body);
          if (key === 'order') orderCard(c, cap, t, body);
          else if (key === 'talk') talkCard(cap, body);
          else if (key === 'spotlight') spotCard(body);
          else summaryCard(t, body);
          // WHY (6 Dec 2026, Asher): the timer is the page's, not the title's. The
          // cards are drawn again whenever the view moves on, mid-touch too, and a
          // lift on the new title never cleared the old title's timer, so a plain
          // tap mid-race could open Arrange.
          cap.addEventListener('pointerdown', () => { clearTimeout(capPress); capPress = setTimeout(() => { arranging = true; document.body.classList.add('arranging'); open('arrSheet'); }, 700); });
          cap.addEventListener('pointerleave', () => clearTimeout(capPress));
          return c;
        }
        function swapBtn(text, key) { const b = el('button', null, text); b.addEventListener('click', () => send(b, { press:'arrange', want:'moveto-left', card:key }, () => send(null, { press:'arrange', want:'up', card:key }))); return b; }
        function arrBtn(text, want, key) { const b = el('button', null, text); b.addEventListener('click', () => send(b, { press:'arrange', want:want, card:key })); return b; }
        function swatch(colors) {
          const s = el('span', 'sw');
          (colors || []).forEach((c) => { const i = el('i'); i.style.background = c; s.appendChild(i); });
          if (!colors || !colors.length) s.style.visibility = 'hidden';
          return s;
        }
        function orderCard(c, cap, t, body) {
          c.insertBefore(el('div', 'held-bar'), body);
          c.classList.toggle('tight', !!V.tight);
          if (V.between && V.grid && V.grid.length) {
            t.textContent = W.next + ' ' + (V.next || '');
            V.grid.forEach((g) => {
              const r = el('div', 'row'); r.appendChild(el('span', 'pl', String(g.slot))); r.appendChild(swatch(g.colors));
              r.appendChild(el('span', 'nm', g.name)); r.appendChild(el('span', 'gp', '')); body.appendChild(r);
            });
            if (V.marshals && V.marshals.length) body.appendChild(el('div', 'marsh', W.marshals + ' ' + V.marshals.join(', ')));
            return;
          }
          const rows = V.order || [];
          rows.forEach((o, i) => {
            const was = places[o.id];
            if (was && o.place < was) upUntil[o.id] = Date.now() + 3000;
            places[o.id] = o.place;
            const r = el('div', 'row' + (o.place === 1 ? ' p1' : '') + (o.battle ? ' battle' : '') + (pick === o.id ? ' open' : ''));
            r.dataset.id = o.id;
            r.appendChild(el('span', 'pl', String(o.place))); r.appendChild(swatch(o.colors));
            const nm = el('span', 'nm', o.name);
            if (o.fastest) nm.appendChild(el('span', 'fl', '⏱'));
            if ((upUntil[o.id] || 0) > Date.now()) nm.appendChild(el('span', 'up', '▲'));
            r.appendChild(nm); r.appendChild(el('span', 'gp', o.gap || ''));
            body.appendChild(r);
            if (pick === o.id) {
              const s = el('div', 'story');
              (V.spotlights[o.id] || []).forEach((line) => s.appendChild(el('div', null, line)));
              body.appendChild(s);
            }
          });
          if (!rows.length) body.appendChild(el('div', 'empty', W.tapDriver));
          // Rows slide to their new place (U10), off under Reduce Motion.
          if (!reduced) body.querySelectorAll('.row').forEach((r) => {
            const from = prevTop[r.dataset.id]; if (from == null) return;
            const dy = from - r.getBoundingClientRect().top; if (!dy) return;
            r.style.transform = 'translateY(' + dy + 'px)'; r.style.transition = 'none';
            requestAnimationFrame(() => { r.style.transition = 'transform 150ms ease-out'; r.style.transform = ''; });
          });
          prevTop = {}; body.querySelectorAll('.row').forEach((r) => { prevTop[r.dataset.id] = r.getBoundingClientRect().top; });
          // Held still under a finger (A3): 1.5 s from the touch, and a tap opens the row the finger went down on.
          let downRow = null, downY = 0;
          body.addEventListener('pointerdown', (e) => {
            holdUntil = Date.now() + 1500; c.classList.add('held');
            const r = e.target.closest('.row'); downRow = r ? r.dataset.id : null; downY = e.clientY;
            setTimeout(release, 1550);
          });
          body.addEventListener('pointerup', (e) => {
            if (downRow && Math.abs(e.clientY - downY) < 12) { pick = pick === downRow ? null : downRow; holdUntil = 0; drawCards(); }
            downRow = null;
          });
        }
        let prevTop = {};
        function release() { if (Date.now() >= holdUntil) { document.querySelectorAll('.card.held').forEach((c) => c.classList.remove('held')); if (pendingDraw) { pendingDraw = false; drawCards(); } } }
        function talkCard(cap, body) {
          const fix = el('button', null, W.correction); fix.disabled = true; cap.appendChild(fix);
          const pts = (V.points || []).slice().reverse();
          if (!pts.length) body.appendChild(el('div', 'empty', W.talkEmpty));
          pts.forEach((p, i) => {
            const r = el('div', 'pt' + (i < 3 ? ' new' : '') + (p.kind === 'said' ? ' said' : '') + (pickedPoint === p.text ? ' picked' : ''));
            r.appendChild(el('span', 'tm', p.time || '')); r.appendChild(document.createTextNode(p.text));
            if (p.heatCaller) r.addEventListener('click', () => { pickedPoint = pickedPoint === p.text ? null : p.text; drawCards(); });
            body.appendChild(r);
          });
          const can = pts.some((p) => p.heatCaller && p.text === pickedPoint);
          fix.disabled = !can;
          fix.addEventListener('click', () => send(fix, { press:'correction', card:pickedPoint }, () => { pickedPoint = null; }));
        }
        function spotCard(body) {
          const lines = pick && V.spotlights ? V.spotlights[pick] : null;
          if (!lines) { body.appendChild(el('div', 'empty', W.tapDriver)); return; }
          const box = el('div', 'lines'); lines.forEach((l) => box.appendChild(el('div', null, l))); body.appendChild(box);
        }
        function summaryCard(t, body) {
          if (V.summaryCaption) t.textContent = V.summaryCaption;
          // The view always carries words here: the summary, or the PC's NoSummaryText.
          const box = el('div', 'lines'); box.appendChild(el('div', null, V.summary || '')); body.appendChild(box);
        }
        function drawHidden(T) {
          const row = $('hiddenRow'); row.textContent = '';
          (T.hidden || []).forEach((k) => { const b = el('button', null, W.showHidden + ': ' + W[k]); b.addEventListener('click', () => send(b, { press:'arrange', want:'show', card:k })); row.appendChild(b); });
        }

        // ---- Text size, contrast and look ----
        function applyReading(T) {
          const d = document.documentElement;
          if (T.textSize === 100) d.removeAttribute('data-ts'); else d.setAttribute('data-ts', String(T.textSize));
          let hc = T.contrast;
          if (hc === 'auto') { try { hc = matchMedia('(prefers-contrast: more)').matches ? (currentScheme() === 'light' ? 'light' : 'dark') : ''; } catch (e) { hc = ''; } }
          d.classList.toggle('hc', hc === 'dark' || hc === 'light'); d.classList.toggle('hcl', hc === 'light');
          const L = LOOKS.find((l) => l.key === (T.look || '')) || LOOKS[0];
          if ($('lk').textContent !== L.root) { $('lk').textContent = L.root; d.classList.remove('light', 'dark'); d.classList.add(L.scheme); }
          document.querySelectorAll('#tsRow [data-ts]').forEach((b) => b.setAttribute('aria-pressed', String(Number(b.dataset.ts) === T.textSize)));
          const hb = $('hcBtn'); hb.textContent = T.contrast === 'dark' ? W.contrastDark : T.contrast === 'light' ? W.contrastLight : W.contrast;
          hb.setAttribute('aria-pressed', String(T.contrast !== 'auto'));
          document.querySelectorAll('#lookList button').forEach((b) => b.setAttribute('aria-pressed', String(b.dataset.key === (T.look || ''))));
        }
        function currentScheme() { return document.documentElement.classList.contains('light') ? 'light' : 'dark'; }
        LOOKS.forEach((l) => {
          const b = el('button'); b.dataset.key = l.key;
          const s = el('span', 'sw'); l.swatch.forEach((c) => { const i = el('i'); i.style.background = c; s.appendChild(i); });
          b.appendChild(s); b.appendChild(document.createTextNode(l.name));
          b.addEventListener('click', () => send(b, { press:'look', want:l.key }));
          $('lookList').appendChild(b);
        });
        document.querySelectorAll('#tsRow [data-ts]').forEach((b) => b.addEventListener('click', () => send(b, { press:'text', want:b.dataset.ts })));
        // One tap: the look's own dark or light; another: the other one; a third: back to the look (as on the relay).
        $('hcBtn').addEventListener('click', () => {
          const now = tablet().contrast, mine = currentScheme() === 'light' ? 'light' : 'dark', other = mine === 'light' ? 'dark' : 'light';
          send($('hcBtn'), { press:'contrast', want: now === 'auto' ? mine : now === mine ? other : 'auto' });
        });

        // ---- Pressing ----
        async function send(button, body, after) {
          if (button) { button.classList.add('sending'); button.dataset.was = button.textContent; button.textContent = button.dataset.was + ' · ' + W.sending; }
          body.id = id();
          const ctl = new AbortController(); const timer = setTimeout(() => ctl.abort(), 2500);
          let said = '';
          try {
            const r = await fetch('/api/announcer/press', { method:'POST', signal:ctl.signal,
              headers:{ 'X-HeatCaller':'1', 'X-Pin':pin, 'Content-Type':'application/json' }, body:JSON.stringify(body) });
            const d = await r.json().catch(() => null);
            if (r.status === 403 && d && d.pin) { askPin(d.error); return; }
            said = d ? (d.message || d.error || '') : '';
            if (d && d.ok && after) after();
            ver = null; poll();
          } catch (e) { said = W.noAnswer; }
          finally {
            clearTimeout(timer);
            if (button) { button.classList.remove('sending'); button.textContent = button.dataset.was; }
            if (said) { $('said').textContent = said; $('arrSaid').textContent = said; }
          }
        }
        // Say It and Not Now ignore taps for 0.6 s after the card changes (U2), and send the card the iPad saw.
        $('sayBtn').addEventListener('click', () => { if (Date.now() - cardAt < 600) return; send($('sayBtn'), { press:'sayit', card:cardKey }); });
        $('notBtn').addEventListener('click', () => { if (Date.now() - cardAt < 600) return; send($('notBtn'), { press:'notnow', card:cardKey }); });
        $('backBtn').addEventListener('click', () => send($('backBtn'), { press:'bringback' }));
        // A press says what it wants, never "toggle": a retry can't undo it.
        $('quietBtn').addEventListener('click', () => send($('quietBtn'), { press:'quiet', want: V && V.banner && V.banner.quiet ? 'off' : 'on' }));
        $('takeBtn').addEventListener('click', () => send($('takeBtn'), { press:'takeit', want: V && V.banner && V.banner.takenOver ? 'off' : 'on' }));
        $('roomBtn').addEventListener('click', () => send($('roomBtn'), { press:'room', want: V && V.room ? 'off' : 'on' }));

        // Hold to ask: a beat every 300 ms; the PC lets go a second after the last one.
        let beat = 0;
        const hold = $('holdBtn');
        function holdEnd() { if (!beat) return; clearInterval(beat); beat = 0; hold.classList.remove('down'); quick({ press:'holdend' }); }
        function quick(body) { body.id = id(); fetch('/api/announcer/press', { method:'POST', headers:{ 'X-HeatCaller':'1', 'X-Pin':pin, 'Content-Type':'application/json' }, body:JSON.stringify(body) })
          .then((r) => r.json()).then((d) => { if (d && d.message) $('said').textContent = d.message; }).catch(() => {}); }
        hold.addEventListener('pointerdown', (e) => {
          e.preventDefault(); try { hold.setPointerCapture(e.pointerId); } catch (x) {}
          if (beat) return; hold.classList.add('down'); quick({ press:'holdstart' });
          beat = setInterval(() => quick({ press:'hold' }), 300);
        });
        ['pointerup', 'pointercancel', 'lostpointercapture'].forEach((n) => hold.addEventListener(n, holdEnd));
        hold.addEventListener('contextmenu', (e) => e.preventDefault());

        // ---- Sheets ----
        function open(id) { $(id).hidden = false; }
        document.querySelectorAll('.sheet').forEach((s) => {
          s.addEventListener('click', (e) => { if (e.target === s || e.target.classList.contains('shut')) close(s); });
        });
        function close(s) { s.hidden = true; if (s.id === 'arrSheet') { arranging = false; document.body.classList.remove('arranging'); } }
        $('moreBtn').addEventListener('click', () => { $('addr').textContent = location.host; open('moreSheet'); });
        $('readBtn').addEventListener('click', () => { $('moreSheet').hidden = true; open('readSheet'); });
        $('arrBtn').addEventListener('click', () => { $('moreSheet').hidden = true; arranging = true; document.body.classList.add('arranging'); open('arrSheet'); });
        $('putBackBtn').addEventListener('click', () => send($('putBackBtn'), { press:'arrange', want:'putback' }));
        $('askBtn').addEventListener('click', () => { if (!V || !V.askOpen) return; open('askSheet'); setTimeout(() => $('askIn').focus(), 50); });
        $('askForm').addEventListener('submit', (e) => {
          e.preventDefault(); const q = $('askIn').value.trim(); if (!q) return;
          send(null, { press:'ask', want:q }, () => { $('askIn').value = ''; });
        });

        // The line between the columns, dragged while arranging: sent once, when the finger lifts.
        (function () {
          const split = $('split'); let dragging = false, share = 0.5;
          split.addEventListener('pointerdown', (e) => { if (!arranging) return; dragging = true; try { split.setPointerCapture(e.pointerId); } catch (x) {} });
          split.addEventListener('pointermove', (e) => {
            if (!dragging) return; const box = $('cols').getBoundingClientRect();
            share = Math.max(0.25, Math.min(0.75, (e.clientX - box.left) / box.width));
            $('cols').style.setProperty('--lw', share + 'fr'); $('cols').style.setProperty('--rw', (1 - share) + 'fr');
          });
          split.addEventListener('pointerup', () => { if (!dragging) return; dragging = false; send(null, { press:'arrange', want:'share:' + share.toFixed(3) }); });
        })();
        addEventListener('resize', () => { if (V) drawCards(); });
        </script></body></html>
        """;
    }
}
