using System.Drawing;
using System.Drawing.Imaging;

namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan S11.1 (28 Nov 2026, production review P6): a hung USB
/// camera gives a frozen or black frame while every light stays green, so
/// HeatCaller compares the camera source's small screenshots.
/// </summary>
public class StreamSetupObsFrameTests
{
    private static CameraFrame Frame(int seed, int width = 320, int height = 180, int brightness = 128, int noisePixels = 0)
    {
        var random = new Random(seed);
        var luma = new byte[width * height];

        for (var i = 0; i < luma.Length; i++)
        {
            luma[i] = (byte)Math.Clamp(brightness + (i % width) / 4 - 20, 0, 255);
        }

        for (var n = 0; n < noisePixels; n++)
        {
            luma[random.Next(luma.Length)] = (byte)random.Next(256);
        }

        return new CameraFrame(width, height, luma);
    }

    [Fact]
    public void The_same_picture_twenty_seconds_apart_is_frozen()
    {
        Assert.Equal(CameraPicture.Frozen, ObsFrameCheck.Judge(Frame(1), Frame(1)));

        // A few stray pixels (compression, a flicker) don't make it moving.
        Assert.Equal(CameraPicture.Frozen, ObsFrameCheck.Judge(Frame(1), Frame(2, noisePixels: 20)));
    }

    [Fact]
    public void A_car_crossing_the_picture_is_moving()
    {
        var before = Frame(1);
        var after = Frame(1);

        // A 30 by 20 pixel car somewhere else on the track.
        for (var y = 80; y < 100; y++)
        {
            for (var x = 150; x < 180; x++)
            {
                after.Luma[y * after.Width + x] = 250;
            }
        }

        Assert.Equal(CameraPicture.Moving, ObsFrameCheck.Judge(before, after));
    }

    [Fact]
    public void A_nearly_all_dark_picture_is_black()
    {
        var black = new CameraFrame(320, 180, new byte[320 * 180]);
        black.Luma[10] = 200;

        Assert.Equal(CameraPicture.Black, ObsFrameCheck.Judge(Frame(1), black));
        Assert.Equal(CameraPicture.Black, ObsFrameCheck.Judge(null, black));

        // A dim but lit track is not black.
        Assert.NotEqual(CameraPicture.Black, ObsFrameCheck.Judge(null, Frame(1, brightness: 60)));
    }

    [Fact]
    public void Frames_that_cant_be_compared_say_nothing()
    {
        Assert.Equal(CameraPicture.Unknown, ObsFrameCheck.Judge(null, null));
        Assert.Equal(CameraPicture.Unknown, ObsFrameCheck.Judge(null, Frame(1)));
        Assert.Equal(CameraPicture.Unknown, ObsFrameCheck.Judge(Frame(1, width: 320, height: 240), Frame(1)));
        Assert.Equal(CameraPicture.Unknown, ObsFrameCheck.Judge(Frame(1), new CameraFrame(320, 180, new byte[5])));
    }

    [Fact]
    public void Obss_base64_png_is_decoded_with_or_without_its_data_prefix()
    {
        using var bitmap = new Bitmap(32, 18, PixelFormat.Format32bppArgb);

        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(255, 200, 200, 200));
            g.FillRectangle(Brushes.Black, 0, 0, 16, 18);
        }

        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        var base64 = Convert.ToBase64String(png.ToArray());

        var withPrefix = ObsFrameCheck.Decode("data:image/png;base64," + base64);
        var bare = ObsFrameCheck.Decode(base64);

        Assert.NotNull(withPrefix);
        Assert.Equal(32, withPrefix.Width);
        Assert.Equal(18, withPrefix.Height);
        Assert.Equal(0, withPrefix.Luma[0]);
        Assert.Equal(200, withPrefix.Luma[31]);
        Assert.Equal(withPrefix.Luma, bare!.Luma);
        Assert.Equal(CameraPicture.Frozen, ObsFrameCheck.Judge(withPrefix, bare));

        Assert.Null(ObsFrameCheck.Decode("data:image/png;base64,not-base64!"));
        Assert.Null(ObsFrameCheck.Decode(Convert.ToBase64String([1, 2, 3])));
        Assert.Null(ObsFrameCheck.Decode(""));
    }

    [Fact]
    public void The_watch_compares_frames_at_least_twenty_seconds_apart()
    {
        var watch = new CameraWatch();
        var start = new DateTime(2026, 11, 28, 19, 0, 0, DateTimeKind.Utc);

        Assert.Equal(CameraPicture.Unknown, watch.Add(start, Frame(1)));
        Assert.Equal(CameraPicture.Unknown, watch.Add(start.AddSeconds(10), Frame(1)));
        Assert.Equal(CameraPicture.Frozen, watch.Add(start.AddSeconds(20), Frame(1)));

        var moved = Frame(1);
        Array.Fill(moved.Luma, (byte)90, 0, 5000);
        Assert.Equal(CameraPicture.Moving, watch.Add(start.AddSeconds(30), moved));

        Assert.Equal(CameraPicture.Black, watch.Add(start.AddSeconds(40), new CameraFrame(320, 180, new byte[320 * 180])));

        watch.Clear();
        Assert.Equal(CameraPicture.Unknown, watch.Add(start.AddSeconds(50), Frame(1)));
    }
}
