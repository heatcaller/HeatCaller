namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #6 (29 Nov 2026), the camera's last picture
/// (/stream/camera.png): it was handed to anybody on the club Wi-Fi who
/// asked, so a phone could watch the camera before Go live, during Be right
/// back and after the stream had stopped. Its only reader is the Studio's
/// preview on the laptop itself, so it now answers this PC and nothing else,
/// like the finish camera.
/// </summary>
public sealed class BugHunt25_WebServerService_CameraTests
{
    [Fact]
    public void The_cameras_picture_is_only_for_this_pc()
    {
        Assert.True(WebServerService.CameraStillAllowed(fromThisPc: true));
        Assert.False(WebServerService.CameraStillAllowed(fromThisPc: false));
    }

    [Fact]
    public void A_request_from_elsewhere_is_turned_away_before_the_picture_is_even_asked_for()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "WebServerService.cs"));
        var handler = source[source.IndexOf("private void HandleCameraStill(HttpListenerContext context)", StringComparison.Ordinal)..];
        handler = handler[..handler.IndexOf("private void HandleLogo(", StringComparison.Ordinal)];

        var check = handler.IndexOf("if (!CameraStillAllowed(FromThisPc(context)))", StringComparison.Ordinal);
        var refused = handler.IndexOf("context.Response.StatusCode = 404;", StringComparison.Ordinal);
        var picture = handler.IndexOf("CameraStill?.Invoke()", StringComparison.Ordinal);

        Assert.True(check > 0, "the this-PC check is there");
        Assert.True(refused > check && picture > refused, "turned away first, with the same answer as no picture");
    }

    [Fact]
    public void This_pc_is_told_by_where_the_request_came_from_not_by_what_it_says()
    {
        // The address a request names (its Host) can be anything; where it
        // came from cannot.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "WebServerService.Camera.cs"));

        Assert.Contains("context.Request.RemoteEndPoint is { } remote && IPAddress.IsLoopback(remote.Address)", source);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root.");
    }
}
