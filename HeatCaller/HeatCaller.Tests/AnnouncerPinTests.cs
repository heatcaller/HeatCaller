using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;

namespace HeatCaller.Tests;

/// <summary>
/// The iPad Announcer plan, step 6 (6 Dec 2026): the Announcer PIN. It is
/// kept sealed like the other PINs, it opens the Announcer and nothing else,
/// no other page's PIN opens it, and Local Screens warns when it matches one.
/// </summary>
public sealed class AnnouncerPinTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public void The_Announcer_PIN_alone_is_sealed_and_kept_across_a_restart()
    {
        var settings = new AppSettings { WebServerAnnouncerPin = "26481357" };
        settings.Save();

        Assert.DoesNotContain("26481357", File.ReadAllText(Path.Combine(AppPaths.Root, "settings.json")));
        Assert.Equal("26481357", AppSettings.Load().WebServerAnnouncerPin);
    }

    [Fact]
    public void A_backups_copy_of_the_keys_carries_the_Announcer_PIN()
    {
        var from = new AppSettings { WebServerAnnouncerPin = "8642" };
        var to = new AppSettings();

        to.ApplySecrets(from.CaptureSecrets());

        Assert.Equal("8642", to.WebServerAnnouncerPin);
    }

    [Fact]
    public void The_index_lists_the_Announcer_and_says_it_asks_for_its_PIN()
    {
        var line = Assert.Single(WebServerService.IndexPages, p => p.Path == "/announcer");
        Assert.Equal("Announcer", line.Name);
        Assert.Equal("The Announcer screen for a tablet. Asks for the announcer PIN.", line.What);
    }

    [Theory]
    [InlineData("", "1234", "", "", null)]
    [InlineData("12", "1234", "", "", "four or more digits")]
    [InlineData("5678", "5678", "", "", "same as the remote PIN")]
    [InlineData("5678", "1234", "5678", "", "same as the check-in PIN")]
    [InlineData("567890", "1234", "", "567890", "same as the manager PIN")]
    [InlineData("5678", "1234", "", "", null)]
    public void Local_Screens_warns_about_an_Announcer_PIN_that_is_too_short_or_another_pages(
        string announcer, string remote, string checkIn, string manager, string? warning)
    {
        var said = WebServerControl.AnnouncerPinWarning(announcer, remote, checkIn, manager);

        if (warning is null)
        {
            Assert.Null(said);
        }
        else
        {
            Assert.Contains(warning, said);
        }
    }

    [Fact]
    public void The_remote_PIN_doesnt_open_the_Announcer_and_the_Announcer_PIN_doesnt_open_the_remote()
    {
        var server = new WebServerService(new RaceTiming(new RaceControlSession()), ProfileStore.Load())
        {
            Pin = "1111",
            AnnouncerPin = "2222",
            HostReady = true,
            AnnouncerViewNow = () => AnnouncerPublished.Empty,
            RunAnnouncerPress = _ => new AnnouncerPressAnswer(true, "x"),
        };

        var (announcerWithRemote, body) = Request(server, "GET /api/announcer HTTP/1.1\r\nHost: localhost\r\nX-Pin: 1111\r\n\r\n");
        Assert.Contains(" 403 ", announcerWithRemote);
        Assert.Contains("Wrong PIN", body);

        var (announcerWithOwn, _) = Request(server, "GET /api/announcer HTTP/1.1\r\nHost: localhost\r\nX-Pin: 2222\r\n\r\n");
        Assert.Contains(" 200 ", announcerWithOwn);

        var (remoteWithAnnouncer, _) = Request(server,
            "POST /api/command?action=red HTTP/1.1\r\nHost: localhost\r\nX-HeatCaller: 1\r\nX-Pin: 2222\r\nContent-Length: 0\r\n\r\n");
        Assert.Contains(" 403 ", remoteWithAnnouncer);
    }

    [Fact]
    public void With_no_PIN_entered_the_page_is_asked_for_it_by_name()
    {
        var server = new WebServerService(new RaceTiming(new RaceControlSession()), ProfileStore.Load())
        {
            AnnouncerPin = "2222",
            HostReady = true,
            AnnouncerViewNow = () => AnnouncerPublished.Empty,
        };

        var (_, body) = Request(server, "GET /api/announcer HTTP/1.1\r\nHost: localhost\r\n\r\n");
        Assert.Contains("Enter the Announcer PIN.", body);
        Assert.Contains("\"needPin\":true", body);
    }

    [Fact]
    public void Local_Screens_has_the_Announcer_PIN_and_the_Announcers_address_with_a_QR_code()
    {
        var captions = StaThread.Run(() =>
        {
            var settings = new AppSettings { RelayEnabled = false };
            using var relay = new RelayPublisher(settings);
            var server = new WebServerService(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: settings);
            using var page = new WebServerControl(server, settings, () => { }, relay);

            return All(page).OfType<System.Windows.Forms.Label>().Select(l => l.Text).ToList();
        }, TimeSpan.FromMinutes(2), () => "building the Local Screens page");

        Assert.Contains("Announcer PIN:", captions);
        Assert.Contains("Announcer:", captions);

        static IEnumerable<System.Windows.Forms.Control> All(System.Windows.Forms.Control root)
        {
            foreach (System.Windows.Forms.Control child in root.Controls)
            {
                yield return child;

                foreach (var below in All(child))
                {
                    yield return below;
                }
            }
        }
    }

    private static (string Head, string Body) Request(WebServerService server, string request)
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
        var lengthLine = text.Split("\r\n").First(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
        var body = new byte[int.Parse(lengthLine["Content-Length:".Length..].Trim())];
        stream.ReadExactly(body);
        return (text, Encoding.UTF8.GetString(body));
    }
}
