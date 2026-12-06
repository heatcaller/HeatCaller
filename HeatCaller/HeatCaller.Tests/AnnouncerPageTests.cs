using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace HeatCaller.Tests;

/// <summary>
/// The iPad Announcer plan, step 7 (6 Dec 2026, Asher): the /announcer page.
/// Its words are the PC's, it never names a transponder, its high-contrast
/// colors are the relay's, it offers every built-in look, and it has a
/// home-screen icon.
/// </summary>
public sealed class AnnouncerPageTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    private static WebServerService Server(AppSettings? settings = null) =>
        new(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: settings ?? new AppSettings())
        {
            AnnouncerPin = "2468",
            HostReady = true,
            AnnouncerViewNow = () => AnnouncerPublished.Empty,
        };

    [Theory]
    [InlineData("quiet")]
    [InlineData("talkAgain")]
    [InlineData("takeIt")]
    [InlineData("imBack")]
    [InlineData("correction")]
    [InlineData("moveLeft")]
    [InlineData("moveRight")]
    [InlineData("moveUp")]
    [InlineData("moveDown")]
    [InlineData("hide")]
    [InlineData("showHidden")]
    [InlineData("putBack")]
    [InlineData("order")]
    [InlineData("talk")]
    [InlineData("spotlight")]
    [InlineData("summary")]
    [InlineData("nothing")]
    public void The_pages_words_are_the_PCs_own(string key)
    {
        var pc = key switch
        {
            "quiet" => BoothHands.QuietCaption,
            "talkAgain" => BoothHands.TalkAgainCaption,
            "takeIt" => BoothHands.YouTakeItCaption,
            "imBack" => BoothHands.ImBackCaption,
            "correction" => AnnouncerControl.CorrectionCaption,
            "moveLeft" => AnnouncerControl.MoveLeftCaption,
            "moveRight" => AnnouncerControl.MoveRightCaption,
            "moveUp" => AnnouncerControl.MoveUpCaption,
            "moveDown" => AnnouncerControl.MoveDownCaption,
            "hide" => AnnouncerControl.HideCardCaption,
            "showHidden" => AnnouncerControl.ShowHiddenCaption,
            "putBack" => AnnouncerControl.PutCardsBackCaption,
            "order" => AnnouncerControl.CardName(AnnouncerCard.RunningOrder),
            "talk" => AnnouncerControl.CardName(AnnouncerCard.TalkingPoints),
            "spotlight" => AnnouncerControl.CardName(AnnouncerCard.Spotlight),
            "summary" => AnnouncerControl.CardName(AnnouncerCard.LastRaceSummary),
            _ => BoothCard.NothingNow,
        };

        Assert.Equal(pc, WebServerService.AnnouncerWords[key]);
    }

    [Fact]
    public void The_pages_buttons_are_drawn_from_its_words_not_typed_twice()
    {
        var page = Server().BuildAnnouncerPage();

        foreach (var key in new[] { "sayIt", "notNow", "quiet", "takeIt", "hold", "room", "ask", "more", "textLook", "arrange", "putBack", "contrast" })
        {
            Assert.Contains(">" + WebUtility.HtmlEncode(WebServerService.AnnouncerWords[key]) + "</button>", page);
        }

        // Every word the script uses is in the table it is given.
        var table = WebServerService.AnnouncerWords.Keys.ToHashSet();
        foreach (Match m in Regex.Matches(page, @"\bW\.([A-Za-z]+)\b"))
        {
            Assert.Contains(m.Groups[1].Value, table);
        }
    }

    [Fact]
    public void The_page_never_reads_or_shows_a_transponder()
    {
        var page = Server().BuildAnnouncerPage();

        Assert.DoesNotContain("transponder", page, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_high_contrast_colors_are_the_relays_dark_and_light()
    {
        var relay = File.ReadAllText(Path.Combine(RepoRoot(), "relay", "src", "pages.ts"));
        var dark = Block(relay, @"(?m)^html\.hc \{");
        var light = Block(relay, @"(?m)^html\.hc\.light, html\.hc\.hcl \{");
        var ours = WebServerService.AnnouncerHighContrastCss;
        var ourDark = Block(ours, @"html\.hc \{");
        var ourLight = Block(ours, @"html\.hc\.hcl \{");

        Assert.NotEmpty(dark);
        Assert.NotEmpty(light);
        foreach (var (name, value) in dark)
        {
            Assert.Equal(value, ourDark.GetValueOrDefault(name));
        }

        foreach (var (name, value) in light)
        {
            Assert.Equal(value, ourLight.GetValueOrDefault(name));
        }

        static Dictionary<string, string> Block(string css, string start)
        {
            var at = Regex.Match(css, start);
            Assert.True(at.Success, "Couldn't find " + start);
            var end = css.IndexOf('}', at.Index);
            return Regex.Matches(css[at.Index..end], @"(--[a-z-]+):\s*(#[0-9A-Fa-f]{6})")
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.ToUpperInvariant());
        }
    }

    [Fact]
    public void Every_built_in_look_is_offered_after_the_clubs_own()
    {
        var page = Server().BuildAnnouncerPage();
        var looks = Regex.Match(page, @"const LOOKS = (\[.*?\]);\n").Groups[1].Value;

        Assert.StartsWith("[{\"key\":\"\"", looks);
        foreach (var look in Looks.BuiltIn)
        {
            Assert.Contains("\"key\":\"" + look.Key + "\"", looks);
        }
    }

    [Fact]
    public void Stacked_in_one_column_a_move_across_the_join_is_one_step_not_none()
    {
        // The page sends moveto-left, then up, for the first right card. The
        // first press alone must leave the stacked order as it was (so a lost
        // second press changes nothing on screen); both together swap the two
        // cards either side of the join.
        static List<AnnouncerCard> Stacked(AnnouncerArrangement a) => a.In(CardColumn.Left).Concat(a.In(CardColumn.Right)).ToList();

        var start = AnnouncerColumns.Default;
        var firstRight = start.In(CardColumn.Right)[0];
        var lastLeft = start.In(CardColumn.Left)[^1];
        var half = AnnouncerColumns.MoveTo(start, firstRight, CardColumn.Left);
        var done = AnnouncerColumns.MoveUp(half, firstRight);

        Assert.Equal(Stacked(start), Stacked(half));
        var before = Stacked(start);
        var after = Stacked(done);
        Assert.Equal(before.IndexOf(lastLeft), after.IndexOf(firstRight));
        Assert.Equal(before.IndexOf(firstRight), after.IndexOf(lastLeft));
        Assert.Contains("want:'moveto-left', card:key }, () => send(null, { press:'arrange', want:'up', card:key })", Server().BuildAnnouncerPage());
    }

    [Fact]
    public void A_lift_anywhere_stops_a_title_press_so_a_redraw_mid_touch_cant_open_Arrange()
    {
        var page = Server().BuildAnnouncerPage();

        Assert.Contains("['pointerup', 'pointercancel'].forEach((n) => document.addEventListener(n, () => clearTimeout(capPress)));", page);
        Assert.DoesNotContain("let press = 0;", page);
    }

    [Fact]
    public void The_page_and_its_home_screen_icon_are_served()
    {
        var server = Server(new AppSettings { SmtpFromName = "Thunder Valley RC" });

        var (head, body) = Request(server, "GET /announcer HTTP/1.1\r\nHost: localhost\r\n\r\n");
        Assert.Contains(" 200 ", head);
        Assert.Contains("text/html", head, StringComparison.OrdinalIgnoreCase);
        var html = Encoding.UTF8.GetString(body);
        Assert.Contains("Thunder Valley RC", html);
        Assert.Contains("apple-touch-icon", html);

        var (iconHead, png) = Request(server, "GET /announcer/icon.png HTTP/1.1\r\nHost: localhost\r\n\r\n");
        Assert.Contains("image/png", iconHead);
        using var image = Image.FromStream(new MemoryStream(png));
        Assert.Equal(180, image.Width);
        Assert.Equal(180, image.Height);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root (check.cmd).");
    }

    private static (string Head, byte[] Body) Request(WebServerService server, string request)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        var ask = Encoding.ASCII.GetBytes(request.Replace("Host: localhost\r\n", $"Host: localhost:{port}\r\n"));
        client.GetStream().Write(ask, 0, ask.Length);

        var context = listener.GetContext();
        typeof(WebServerService).GetMethod("HandleRequest", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(server, new object[] { context });

        var stream = client.GetStream();
        stream.ReadTimeout = 15000;
        var head = new List<byte>();
        while (head.Count < 4 || !(head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n'))
        {
            var b = stream.ReadByte();
            Assert.True(b >= 0);
            head.Add((byte)b);
        }

        var text = Encoding.ASCII.GetString(head.ToArray());
        var lengthLine = text.Split("\r\n").FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
        if (lengthLine is null)
        {
            using var rest = new MemoryStream();
            stream.CopyTo(rest);
            return (text, rest.ToArray());
        }

        var body = new byte[int.Parse(lengthLine["Content-Length:".Length..].Trim())];
        stream.ReadExactly(body);
        return (text, body);
    }
}
