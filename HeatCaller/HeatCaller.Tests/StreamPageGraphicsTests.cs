namespace HeatCaller.Tests;

/// <summary>
/// The overlay editor moved into the Stream page (29 Nov 2026, Asher: "add
/// to the plan on moving the OBS editor into it"; plan section 9, G1-G7),
/// and the hand buttons only for a club not signed in to YouTube (L2).
/// </summary>
public class StreamPageGraphicsTests
{
    private static string NewPath() => Path.Combine(Path.GetTempPath(), "hc-stream-looks-" + Guid.NewGuid().ToString("N")[..8] + ".json");

    private static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));

    [Fact]
    public void In_the_stream_page_the_studio_has_no_close_of_its_own_and_its_preview_draws_over_the_camera()
    {
        var path = NewPath();

        try
        {
            var store = OverlayStore.Load(path);
            using var owner = new Form();
            using var inPage = new OverlayEditorForm(store, id => "http://localhost:8080/overlay/" + id, OverlayLayouts.AutoId, dialogOwner: owner, cameraBehind: true);

            // G6: the preview asks the page to draw the camera's last picture behind the graphics.
            Assert.EndsWith("&behind=camera&edit=1&sel=tower", inPage.PictureAddress());

            // G3: Back to the stream closes it, so the Studio's own Close isn't there.
            Assert.DoesNotContain(All(inPage.Body), c => c is Button { Text: "Close" });

            // As a window (Local Screens' old way), it still has Close and no camera.
            using var window = new OverlayEditorForm(store, id => "http://localhost:8080/overlay/" + id, OverlayLayouts.AutoId);
            Assert.Contains(All(window.Body), c => c is Button { Text: "Close" });
            Assert.DoesNotContain("behind=camera", window.PictureAddress());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_overlay_page_can_draw_the_cameras_last_picture_behind_its_graphics()
    {
        var server = new WebServerService(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: new AppSettings { DisplayLook = Looks.MidnightKey });
        var page = server.BuildBroadcastPage();

        Assert.Contains("params.get('behind') === 'camera'", page);
        Assert.Contains("url('/stream/camera.png?t=\" + Date.now() + \"')", page);
        Assert.Equal("/stream/camera.png", WebServerService.CameraStillPath);
    }

    [Theory]
    [InlineData(null, false, true)]
    [InlineData(null, true, false)]
    [InlineData("connected", false, false)]
    public void The_hand_buttons_are_for_a_club_that_pastes_a_link_each_night(string? obsState, bool signedIn, bool shown) =>
        Assert.Equal(shown, RelaySettingsControl.ManualPieceButtonsShown(obsState, signedIn));
}
