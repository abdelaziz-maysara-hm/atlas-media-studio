namespace AtlasMediaStudio.Core.Ffmpeg;

public sealed record BitratePlan(bool Ok, int VideoKilobitsPerSecond, string? Error)
{
    public static BitratePlan Success(int videoKilobits) => new(true, videoKilobits, null);

    public static BitratePlan Fail(string error) => new(false, 0, error);
}

public static class BitrateCalculator
{
    public const double OverheadFactor = 0.96;
    public const int MinimumVideoKilobits = 45;

    public static BitratePlan Plan(double targetMegabytes, double durationSeconds, int audioBitrateKbps)
    {
        if (targetMegabytes <= 0 || double.IsNaN(targetMegabytes) || double.IsInfinity(targetMegabytes))
        {
            return BitratePlan.Fail("Target size must be greater than 0 MB.");
        }

        if (durationSeconds <= 0 || double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds))
        {
            return BitratePlan.Fail("Could not read the video duration, so a target size cannot be calculated. Try a CRF preset instead.");
        }

        if (audioBitrateKbps < 0)
        {
            return BitratePlan.Fail("Audio bitrate cannot be negative.");
        }

        var totalKilobitsPerSecond = targetMegabytes * 1024d * 1024d * 8d / durationSeconds / 1000d * OverheadFactor;
        var video = (int)Math.Floor(totalKilobitsPerSecond - audioBitrateKbps);
        if (video < MinimumVideoKilobits)
        {
            return BitratePlan.Fail(
                $"Target of {targetMegabytes:0.##} MB is too small for a {durationSeconds:0.#}s video with {audioBitrateKbps} kbps audio. Raise the target size or lower the audio bitrate.");
        }

        return BitratePlan.Success(video);
    }
}
