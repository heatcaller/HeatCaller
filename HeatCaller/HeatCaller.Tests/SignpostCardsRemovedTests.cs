using System.Windows.Forms;

namespace HeatCaller.Tests;

/// <summary>
/// Two signpost cards come off (1 Dec 2026, Asher): Club Website's "Race
/// video (YouTube)" card, which only said race video had moved to the Stream
/// page, and Local Screens' "Off this Wi-Fi" card, a smaller copy of the
/// Club Website page's relay line with a button to go there. Both pages are
/// in the sidebar, so the cards were only something to scroll past.
/// </summary>
public sealed class SignpostCardsRemovedTests
{
    private static IEnumerable<Control> All(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;

            foreach (var below in All(child))
            {
                yield return below;
            }
        }
    }

    private static List<string> Words(Control page) =>
        All(page).Where(c => c is Label or Button).Select(c => c.Text).ToList();

    // Card captions are drawn spaced out in capitals ("S E R V E R"), with
    // thin spaces, so each is read back with every space taken out.
    private static List<string> Captions(List<string> words) =>
        words.Select(w => new string(w.Where(ch => !char.IsWhiteSpace(ch) && ch != ' ' && ch != '​').ToArray()).ToUpperInvariant()).ToList();

    [Fact]
    public void Local_Screens_has_no_Off_this_WiFi_card()
    {
        var words = StaThread.Run(() =>
        {
            var settings = new AppSettings { RelayEnabled = false };
            using var relay = new RelayPublisher(settings);
            var server = new WebServerService(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: settings);
            using var page = new WebServerControl(server, settings, () => { }, relay);

            return Words(page);
        }, TimeSpan.FromMinutes(2), () => "building the Local Screens page");

        Assert.Contains("BIGSCREEN", Captions(words));
        Assert.DoesNotContain("OFFTHISWI-FI", Captions(words));
        Assert.DoesNotContain("Club Website Settings...", words);
        Assert.DoesNotContain(words, w => w.StartsWith("Online publishing is off.", StringComparison.Ordinal));
    }

    [Fact]
    public void Club_Website_has_no_Race_video_pointer_card()
    {
        var words = StaThread.Run(() =>
        {
            var settings = new AppSettings { RelayEnabled = false };
            using var relay = new RelayPublisher(settings);
            using var page = new RelaySettingsControl(relay, settings, ProfileStore.Load());

            return Words(page);
        }, TimeSpan.FromMinutes(2), () => "building the Club Website page");

        Assert.Contains("RACE-DAYMANAGER", Captions(words));
        Assert.DoesNotContain("RACEVIDEO(YOUTUBE)", Captions(words));
        Assert.DoesNotContain("Open the Stream page", words);
        Assert.DoesNotContain(words, w => w.StartsWith("Race video is on the Stream page now", StringComparison.Ordinal));
    }
}
