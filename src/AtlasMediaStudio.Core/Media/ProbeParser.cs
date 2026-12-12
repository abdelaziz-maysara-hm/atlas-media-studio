using System.Globalization;
using System.Text.Json;

namespace AtlasMediaStudio.Core.Media;

public static class ProbeParser
{
    public static bool TryParseFrameRate(string? text, out double fps)
    {
        fps = 0;
        if (string.IsNullOrWhiteSpace(text) || text == "0/0" || text == "N/A")
        {
            return false;
        }

        var parts = text.Split('/');
        if (parts.Length == 2 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var numerator) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var denominator) &&
            denominator != 0)
        {
            fps = numerator / denominator;
            return fps > 0 && !double.IsInfinity(fps);
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out fps) && fps > 0 && !double.IsInfinity(fps);
    }

    public static MediaInfo Parse(string path, string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return MediaInfo.Failed(path, "FFprobe did not return any information for this file.");
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var info = new MediaInfo { Path = path, Kind = "Unknown" };
            string? container = null;
            double? duration = null;
            long? size = null;
            long? bitrate = null;
            var tags = new List<MetadataTag>();
            var hasGps = false;

            if (root.TryGetProperty("format", out var format))
            {
                container = ReadString(format, "format_name");
                duration = ReadDouble(format, "duration");
                size = ReadLong(format, "size");
                bitrate = ReadLong(format, "bit_rate");
                if (format.TryGetProperty("tags", out var formatTags))
                {
                    ReadTags(formatTags, tags, ref hasGps);
                }
            }

            string? videoCodec = null;
            string? audioCodec = null;
            int? width = null;
            int? height = null;
            double? frameRate = null;
            int? channels = null;
            int? sampleRate = null;
            var subtitles = new List<SubtitleTrack>();
            var subtitleOrdinal = 0;
            var kind = "Unknown";

            if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
            {
                var streamIndex = 0;
                foreach (var stream in streams.EnumerateArray())
                {
                    var type = ReadString(stream, "codec_type") ?? "";
                    var codec = ReadString(stream, "codec_name") ?? "";
                    if (stream.TryGetProperty("tags", out var streamTags))
                    {
                        ReadTags(streamTags, tags, ref hasGps);
                    }

                    if (type == "video" && videoCodec is null && !IsAttachedPicture(stream))
                    {
                        kind = "Video";
                        videoCodec = codec;
                        width = ReadInt(stream, "width");
                        height = ReadInt(stream, "height");
                        if (!TryParseFrameRate(ReadString(stream, "avg_frame_rate"), out var fps))
                        {
                            TryParseFrameRate(ReadString(stream, "r_frame_rate"), out fps);
                        }

                        frameRate = fps > 0 ? fps : null;
                    }
                    else if (type == "audio" && audioCodec is null)
                    {
                        if (kind == "Unknown")
                        {
                            kind = "Audio";
                        }

                        audioCodec = codec;
                        channels = ReadInt(stream, "channels");
                        sampleRate = ReadInt(stream, "sample_rate");
                    }
                    else if (type == "subtitle")
                    {
                        string? language = null;
                        if (stream.TryGetProperty("tags", out var subTags) && subTags.TryGetProperty("language", out var languageElement))
                        {
                            language = languageElement.GetString();
                        }

                        subtitles.Add(new SubtitleTrack(subtitleOrdinal, streamIndex, codec, language));
                        subtitleOrdinal++;
                    }

                    streamIndex++;
                }
            }

            if (kind == "Unknown" && audioCodec is not null)
            {
                kind = "Audio";
            }

            return new MediaInfo
            {
                Path = path,
                Kind = kind,
                Container = container,
                DurationSeconds = duration,
                SizeBytes = size,
                Bitrate = bitrate,
                Width = width,
                Height = height,
                FrameRate = frameRate,
                VideoCodec = videoCodec,
                AudioCodec = audioCodec,
                AudioChannels = channels,
                SampleRate = sampleRate,
                Subtitles = subtitles,
                Tags = tags,
                HasGps = hasGps,
                Error = null,
            };
        }
        catch (JsonException)
        {
            return MediaInfo.Failed(path, "FFprobe returned data that could not be read.");
        }
    }

    public static bool IsTextSubtitle(string? codec)
    {
        if (string.IsNullOrWhiteSpace(codec))
        {
            return false;
        }

        return codec.ToLowerInvariant() is "subrip" or "srt" or "ass" or "ssa" or "mov_text" or "text" or "webvtt" or "subrip";
    }

    private static bool IsAttachedPicture(JsonElement stream)
    {
        var disposition = ReadString(stream, "disposition");
        if (stream.TryGetProperty("disposition", out var dispositionObject) && dispositionObject.ValueKind == JsonValueKind.Object)
        {
            if (dispositionObject.TryGetProperty("attached_pic", out var attached) && attached.ValueKind == JsonValueKind.Number && attached.GetInt32() == 1)
            {
                return true;
            }
        }

        return string.Equals(disposition, "attached_pic", StringComparison.OrdinalIgnoreCase);
    }

    private static void ReadTags(JsonElement tags, List<MetadataTag> target, ref bool hasGps)
    {
        if (tags.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var property in tags.EnumerateObject())
        {
            var value = property.Value.ValueKind == JsonValueKind.String
                ? property.Value.GetString() ?? ""
                : property.Value.ToString();
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            target.Add(new MetadataTag(property.Name, value));
            if (LooksLikeGps(property.Name) || LooksLikeGps(value))
            {
                hasGps = true;
            }
        }
    }

    private static bool LooksLikeGps(string text) =>
        text.Contains("gps", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("location", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("ISO6709", StringComparison.OrdinalIgnoreCase);

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? ReadDouble(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String &&
            double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static long? ReadLong(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String &&
            long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static int? ReadInt(JsonElement element, string name)
    {
        var number = ReadLong(element, name);
        if (number is null or < int.MinValue or > int.MaxValue)
        {
            return null;
        }

        return (int)number.Value;
    }
}
