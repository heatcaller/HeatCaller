using System.Windows.Forms;

namespace HeatCaller.Tests;

/// <summary>
/// The OBS overlay row comes off Local Screens (29 Nov 2026, Asher).
///
/// The Streaming in OBS card offered "OBS overlay:" (the results table on
/// the laptop's Wi-Fi address) next to "Broadcast graphics:" (localhost),
/// which read as two ways to do the same job, and the Wi-Fi address broke a
/// saved OBS source whenever the venue's Wi-Fi gave the laptop a new
/// address. Broadcast graphics stays. /overlay itself still answers, so a
/// source already pointed at it keeps working.
/// </summary>
public sealed class ObsOverlayRowRemovedTests
{
    private static WebServerService Server() =>
        new(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: new AppSettings { DisplayLook = Looks.MidnightKey });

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

    [Fact]
    public void Local_Screens_has_Broadcast_graphics_and_no_OBS_overlay_row()
    {
        var captions = StaThread.Run(() =>
        {
            var settings = new AppSettings { RelayEnabled = false };
            using var relay = new RelayPublisher(settings);
            using var page = new WebServerControl(Server(), settings, () => { }, relay, () => { });

            return All(page).OfType<Label>().Select(l => l.Text).ToList();
        }, TimeSpan.FromMinutes(2), () => "building the Local Screens page");

        Assert.Contains("Broadcast graphics:", captions);
        Assert.DoesNotContain("OBS overlay:", captions);
        Assert.DoesNotContain(captions, c => c.Contains("OBS overlay", StringComparison.Ordinal));
    }

    [Fact]
    public void The_page_list_at_the_root_offers_Broadcast_graphics_and_not_the_overlay()
    {
        var index = Server().BuildIndexPage();

        Assert.Contains("href=\"/broadcast\"", index);
        Assert.DoesNotContain("href=\"/overlay\"", index);
        Assert.DoesNotContain("OBS overlay", index);
    }

    [Fact]
    public void A_saved_OBS_source_on_the_overlay_address_still_gets_its_page()
    {
        // The page is still built and still framed like the other stream
        // pictures, so an OBS scene set up before the row went keeps working.
        Assert.Contains("<title>OBS Overlay</title>", Server().BuildOverlayPage());
        Assert.Equal("SAMEORIGIN", WebServerService.FramePolicyFor(WebServerService.OverlayPath).XFrameOptions);
    }
}
