namespace HeatCaller;

/// <summary>One stream quality: the picture OBS sends and the bitrate it sends it at.</summary>
public sealed record StreamQualityChoice(int Width, int Height, int Fps, int VideoKbps, int KeyframeSeconds, bool TooSlow)
{
    /// <summary>"1080p60", "720p30"...</summary>
    public string Name => $"{Height}p{Fps}";

    /// <summary>
    /// Roughly how much data an hour of streaming uses (video plus about 160
    /// Kbps of sound), for the "on a phone hotspot?" line (P17).
    /// </summary>
    public double GigabytesPerHour => Math.Round((VideoKbps + 160) * 3600.0 / 8 / 1_000_000, 1);

    /// <summary>What the Stream page says about it.</summary>
    public string Words => TooSlow
        ? $"The upload is too slow for a steady stream. HeatCaller will try {Name} at {VideoKbps} Kbps, but expect it to stall."
        : $"{Name} at {VideoKbps} Kbps (about {GigabytesPerHour:0.#} GB an hour).";
}

/// <summary>
/// THE STREAM'S QUALITY FROM THE UPLOAD SPEED (28 Nov 2026, stream setup
/// plan S3.4, network review N7, production review P17).
///
/// WHY (28 Nov 2026, stream setup plan S3.4 / N7): the bitrate is capped at
/// about 55% of the measured upload, so the relay's posts (race state,
/// Listen Live) still get through. A full uplink makes phones show late
/// timing, which is a trust bug, and takes Watch live away. So 1080p60 at
/// 9000 Kbps needs about 16 Mbps up; otherwise 1080p30 at 6000, then 720p30
/// at 3000. 1080p60 also needs a hardware (GPU) encoder: on the processor
/// alone it competes with the timing on a one-PC night. Keyframes every 2 s,
/// as YouTube asks.
/// </summary>
public static class StreamQuality
{
    /// <summary>The share of the upload the video may use.</summary>
    public const double UploadShare = 0.55;

    /// <summary>The quality for an upload of <paramref name="uploadMbps"/>, with or without a GPU encoder.</summary>
    public static StreamQualityChoice For(double uploadMbps, bool gpuEncoderAvailable)
    {
        var budgetKbps = double.IsFinite(uploadMbps) && uploadMbps > 0 ? uploadMbps * 1000 * UploadShare : 0;

        if (gpuEncoderAvailable && budgetKbps >= 9000)
        {
            return new StreamQualityChoice(1920, 1080, 60, 9000, 2, false);
        }

        if (budgetKbps >= 6000)
        {
            return new StreamQualityChoice(1920, 1080, 30, 6000, 2, false);
        }

        if (budgetKbps >= 3000)
        {
            return new StreamQualityChoice(1280, 720, 30, 3000, 2, false);
        }

        // Under about 5.5 Mbps up: 720p30 at what the budget allows, never
        // under 1500 Kbps (below that YouTube's picture falls apart anyway).
        return new StreamQualityChoice(1280, 720, 30, Math.Max(1500, (int)(budgetKbps / 100) * 100), 2, true);
    }

    /// <summary>The upload, in Mbps, that a quality needs: its bitrate over the 55% share.</summary>
    public static double UploadNeededMbps(StreamQualityChoice quality) =>
        Math.Ceiling(quality.VideoKbps / UploadShare / 100) / 10;
}
