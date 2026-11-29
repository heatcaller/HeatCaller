using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HeatCaller;

/// <summary>What the camera's picture is doing.</summary>
public enum CameraPicture
{
    /// <summary>Not enough to say: no frame yet, or two frames of different sizes.</summary>
    Unknown,
    Moving,
    /// <summary>Two near-identical frames 20 s apart.</summary>
    Frozen,
    /// <summary>Nearly every pixel dark.</summary>
    Black,
}

/// <summary>A small screenshot as brightness only, one byte a pixel (0 black to 255 white).</summary>
public sealed record CameraFrame(int Width, int Height, byte[] Luma);

/// <summary>
/// IS THE CAMERA PICTURE MOVING? (28 Nov 2026, stream setup plan S11.1,
/// production review P6.) Mid-show the commonest failure is the camera
/// itself: a USB camera that drops off or hangs gives a frozen or black
/// frame while OBS happily sends 9 Mbps of it, and every light stays green.
///
/// Every 10 s HeatCaller asks OBS for a 320-pixel GetSourceScreenshot of the
/// CAMERA source, not the program: the overlay's clock changes every second,
/// so the program never looks frozen. The comparison is pure, on brightness
/// arrays, so it's tested without pictures; Decode turns OBS's base64 PNG
/// into one. It runs off the timing thread, and the caller decides it only
/// counts while racing (an empty track between races can look still).
/// </summary>
public static class ObsFrameCheck
{
    /// <summary>The screenshot's width; OBS keeps the aspect.</summary>
    public const int ShotWidth = 320;

    /// <summary>How far apart two frames must be to call it frozen.</summary>
    public static readonly TimeSpan FrozenAfter = TimeSpan.FromSeconds(20);

    /// <summary>Brightness at or below this counts as dark.</summary>
    public const int DarkLevel = 24;

    /// <summary>The share of dark pixels that makes a black picture.</summary>
    public const double BlackShare = 0.98;

    /// <summary>A pixel that moved more than this many levels counts as changed. Sensor noise on a live camera moves a few pixels; a hung one moves none.</summary>
    public const int ChangedLevel = 3;

    /// <summary>Frames with fewer changed pixels than this share are near-identical.</summary>
    public const double FrozenShare = 0.002;

    /// <summary>What two frames, <paramref name="earlier"/> then <paramref name="later"/>, say about the picture.</summary>
    public static CameraPicture Judge(CameraFrame? earlier, CameraFrame? later)
    {
        if (later is null || later.Luma.Length == 0 || later.Luma.Length != later.Width * later.Height)
        {
            return CameraPicture.Unknown;
        }

        if (IsBlack(later))
        {
            return CameraPicture.Black;
        }

        if (earlier is null || earlier.Width != later.Width || earlier.Height != later.Height || earlier.Luma.Length != later.Luma.Length)
        {
            return CameraPicture.Unknown;
        }

        var changed = 0;

        for (var i = 0; i < later.Luma.Length; i++)
        {
            if (Math.Abs(later.Luma[i] - earlier.Luma[i]) > ChangedLevel)
            {
                changed++;
            }
        }

        return changed < later.Luma.Length * FrozenShare ? CameraPicture.Frozen : CameraPicture.Moving;
    }

    /// <summary>Nearly every pixel dark.</summary>
    public static bool IsBlack(CameraFrame frame)
    {
        var dark = 0;

        foreach (var b in frame.Luma)
        {
            if (b <= DarkLevel)
            {
                dark++;
            }
        }

        return dark >= frame.Luma.Length * BlackShare;
    }

    /// <summary>
    /// OBS's imageData (a base64 PNG or JPG, with or without its
    /// "data:image/png;base64," start - OBS 33 sends it with) as brightness.
    /// Null when it can't be read.
    /// </summary>
    /// <summary>OBS's imageData as the image file's bytes (the "data:...;base64," start taken off), or null.</summary>
    public static byte[]? ImageBytes(string? imageData)
    {
        if (string.IsNullOrWhiteSpace(imageData))
        {
            return null;
        }

        var text = imageData.Trim();
        var comma = text.IndexOf(',');

        if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0)
        {
            text = text[(comma + 1)..];
        }

        try
        {
            return Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static CameraFrame? Decode(string? imageData)
    {
        if (string.IsNullOrWhiteSpace(imageData))
        {
            return null;
        }

        var text = imageData.Trim();
        var comma = text.IndexOf(',');

        if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0)
        {
            text = text[(comma + 1)..];
        }

        try
        {
            var bytes = Convert.FromBase64String(text);
            using var stream = new MemoryStream(bytes);
            using var image = new Bitmap(stream);
            return FromBitmap(image);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or ExternalException)
        {
            return null;
        }
    }

    /// <summary>A bitmap's brightness (Rec. 601 weights), one byte a pixel.</summary>
    public static CameraFrame FromBitmap(Bitmap image)
    {
        var width = image.Width;
        var height = image.Height;
        using var copy = new Bitmap(width, height, PixelFormat.Format32bppArgb);

        using (var g = Graphics.FromImage(copy))
        {
            g.DrawImage(image, 0, 0, width, height);
        }

        var data = copy.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);

        try
        {
            var row = new byte[data.Stride];
            var luma = new byte[width * height];

            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, data.Stride);

                for (var x = 0; x < width; x++)
                {
                    var b = row[x * 4];
                    var gr = row[x * 4 + 1];
                    var r = row[x * 4 + 2];
                    luma[y * width + x] = (byte)((299 * r + 587 * gr + 114 * b) / 1000);
                }
            }

            return new CameraFrame(width, height, luma);
        }
        finally
        {
            copy.UnlockBits(data);
        }
    }
}

/// <summary>
/// The camera watch over time (S11.1): keeps the last 30 s of frames and
/// judges the newest against one at least 20 s older, so a frame every 10 s
/// gives an answer from the third frame on.
/// </summary>
public sealed class CameraWatch
{
    private readonly List<(DateTime At, CameraFrame Frame)> _frames = [];

    /// <summary>Adds a frame taken at <paramref name="atUtc"/> and says what the picture is doing.</summary>
    public CameraPicture Add(DateTime atUtc, CameraFrame? frame)
    {
        if (frame is null)
        {
            return CameraPicture.Unknown;
        }

        _frames.Add((atUtc, frame));
        _frames.RemoveAll(f => f.At < atUtc - ObsFrameCheck.FrozenAfter - TimeSpan.FromSeconds(15));

        if (ObsFrameCheck.IsBlack(frame))
        {
            return CameraPicture.Black;
        }

        var old = _frames.LastOrDefault(f => f.At <= atUtc - ObsFrameCheck.FrozenAfter);
        return old.Frame is null ? CameraPicture.Unknown : ObsFrameCheck.Judge(old.Frame, frame);
    }

    /// <summary>Forgets every frame (the camera was changed or restarted).</summary>
    public void Clear() => _frames.Clear();
}
