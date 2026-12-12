using System.Globalization;

namespace AtlasMediaStudio.Core.Media;

public static class TimeCodes
{
    public static bool TryParse(string? text, out TimeSpan time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var source = text.Trim().Replace(',', '.');
        if (!source.Contains(':', StringComparison.Ordinal))
        {
            if (!double.TryParse(source, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds))
            {
                return false;
            }

            time = TimeSpan.FromSeconds(seconds);
            return true;
        }

        var parts = source.Split(':');
        if (parts.Length is < 2 or > 3)
        {
            return false;
        }

        var hour = 0;
        int minute;
        double second;
        if (parts.Length == 3)
        {
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hour) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minute) ||
                !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out second))
            {
                return false;
            }
        }
        else if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out minute) ||
                 !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out second))
        {
            return false;
        }

        if (hour < 0 || minute is < 0 or > 59 || second is < 0 or >= 60)
        {
            return false;
        }

        time = new TimeSpan(hour, minute, 0) + TimeSpan.FromSeconds(second);
        return true;
    }

    public static string Format(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
        {
            time = TimeSpan.Zero;
        }

        var hours = (int)time.TotalHours;
        return string.Create(CultureInfo.InvariantCulture, $"{hours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}");
    }
}

public readonly record struct SeekWindow(TimeSpan? FastSeek, TimeSpan FineSeek, TimeSpan? Duration)
{
    public static bool TryFromRange(TimeSpan? start, TimeSpan? end, out SeekWindow window, out string? error)
    {
        window = default;
        error = null;
        var begin = start ?? TimeSpan.Zero;
        if (begin < TimeSpan.Zero)
        {
            error = "Start time cannot be negative.";
            return false;
        }

        TimeSpan? duration = null;
        if (end is { } finish)
        {
            if (finish <= begin)
            {
                error = "End time must be after the start time.";
                return false;
            }

            duration = finish - begin;
        }

        var lead = TimeSpan.FromSeconds(2);
        if (begin > lead)
        {
            window = new SeekWindow(begin - lead, lead, duration);
        }
        else if (begin > TimeSpan.Zero)
        {
            window = new SeekWindow(null, begin, duration);
        }
        else
        {
            window = new SeekWindow(null, TimeSpan.Zero, duration);
        }

        return true;
    }
}

public static class NumberText
{
    public static bool TryParseDouble(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var source = text.Trim();
        return (double.TryParse(source, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
                double.TryParse(source, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) &&
               !double.IsNaN(value) && !double.IsInfinity(value);
    }

    public static bool TryParseInt(string? text, out int value)
    {
        value = 0;
        if (!TryParseDouble(text, out var number))
        {
            return false;
        }

        if (number < int.MinValue || number > int.MaxValue)
        {
            return false;
        }

        value = (int)Math.Round(number);
        return true;
    }
}
