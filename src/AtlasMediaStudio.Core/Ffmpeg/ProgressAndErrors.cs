using System.Globalization;

namespace AtlasMediaStudio.Core.Ffmpeg;

public static class FfmpegProgressParser
{
    public static bool TryGetFraction(string? line, double durationSeconds, out double fraction)
    {
        fraction = 0;
        if (string.IsNullOrWhiteSpace(line) || durationSeconds <= 0)
        {
            return false;
        }

        var text = line.Trim();
        if (text.StartsWith("out_time_ms=", StringComparison.Ordinal) ||
            text.StartsWith("out_time_us=", StringComparison.Ordinal))
        {
            var raw = text[(text.IndexOf('=') + 1)..];
            if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks))
            {
                return false;
            }

            // FFmpeg's out_time_ms value is microseconds.
            var seconds = ticks / 1_000_000d;
            fraction = Math.Clamp(seconds / durationSeconds, 0, 1);
            return true;
        }

        if (text.StartsWith("out_time=", StringComparison.Ordinal))
        {
            var raw = text[(text.IndexOf('=') + 1)..];
            if (!TimeSpan.TryParseExact(raw, @"hh\:mm\:ss\.ffffff", CultureInfo.InvariantCulture, out var time) &&
                !TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out time))
            {
                return false;
            }

            fraction = Math.Clamp(time.TotalSeconds / durationSeconds, 0, 1);
            return true;
        }

        return false;
    }

    public static bool IsEnd(string? line) =>
        !string.IsNullOrWhiteSpace(line) &&
        line.Trim().Equals("progress=end", StringComparison.Ordinal);
}

public static class FfmpegErrorFormatter
{
    public static string ToUserMessage(int exitCode, string? stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr))
        {
            return $"FFmpeg exited with code {exitCode}.";
        }

        var lines = stderr
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 0)
            .ToList();
        if (lines.Count == 0)
        {
            return $"FFmpeg exited with code {exitCode}.";
        }

        var interesting = lines.LastOrDefault(line =>
            line.Contains("Error", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Invalid", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("No such", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("matches no streams", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Conversion failed", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("does not contain", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Failed", StringComparison.OrdinalIgnoreCase));
        interesting ??= lines[^1];
        if (interesting.Length > 400)
        {
            interesting = interesting[^400..];
        }

        return "FFmpeg failed: " + interesting;
    }
}
