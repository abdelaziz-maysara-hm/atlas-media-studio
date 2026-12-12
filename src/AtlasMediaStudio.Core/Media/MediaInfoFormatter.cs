using System.Globalization;
using System.Text;

namespace AtlasMediaStudio.Core.Media;

public static class MediaInfoFormatter
{
    public static string Format(MediaInfo info)
    {
        if (!string.IsNullOrWhiteSpace(info.Error))
        {
            return Path.GetFileName(info.Path) + Environment.NewLine + info.Error;
        }

        var builder = new StringBuilder();
        builder.AppendLine("File: " + Path.GetFileName(info.Path));
        builder.AppendLine("Kind: " + info.Kind);
        if (!string.IsNullOrWhiteSpace(info.Container))
        {
            builder.AppendLine("Container: " + info.Container);
        }

        if (info.SizeBytes is long size)
        {
            builder.AppendLine("Size: " + OutputPaths.FormatBytes(size));
        }

        if (info.DurationSeconds is double duration)
        {
            builder.AppendLine("Duration: " + TimeCodes.Format(TimeSpan.FromSeconds(duration)));
        }

        if (info.Bitrate is long bitrate && bitrate > 0)
        {
            builder.AppendLine("Bitrate: " + string.Create(CultureInfo.InvariantCulture, $"{bitrate / 1000d:0.#} kbps"));
        }

        if (info.HasVideo || info.Width is not null)
        {
            var video = info.VideoCodec ?? "video";
            var sizeText = info.Width is int width && info.Height is int height ? $" {width}×{height}" : "";
            var fps = info.FrameRate is double rate ? string.Create(CultureInfo.InvariantCulture, $" @ {rate:0.##} fps") : "";
            builder.AppendLine("Video: " + video + sizeText + fps);
        }

        if (info.HasAudio)
        {
            var audio = info.AudioCodec ?? "audio";
            var channels = info.AudioChannels is int count ? $" {count} ch" : "";
            var rate = info.SampleRate is int sampleRate ? string.Create(CultureInfo.InvariantCulture, $" {sampleRate} Hz") : "";
            builder.AppendLine("Audio: " + audio + channels + rate);
        }

        if (info.Subtitles.Count > 0)
        {
            builder.AppendLine("Subtitles:");
            foreach (var track in info.Subtitles)
            {
                var language = string.IsNullOrWhiteSpace(track.Language) ? "" : " " + track.Language;
                builder.AppendLine($"  #{track.Ordinal + 1}{language} {track.Codec}");
            }
        }
        else if (info.Kind == "Video")
        {
            builder.AppendLine("Subtitles: none");
        }

        if (info.Kind == "Image")
        {
            builder.AppendLine("EXIF: " + (info.HasExif ? "present" : "none"));
            builder.AppendLine("GPS: " + (info.HasGps ? "present" : "none"));
            if (!string.IsNullOrWhiteSpace(info.CameraMake))
            {
                builder.AppendLine("Camera: " + info.CameraMake);
            }
        }
        else
        {
            builder.AppendLine("GPS / location tag: " + (info.HasGps ? "present" : "none"));
        }

        if (info.Tags.Count > 0)
        {
            builder.AppendLine("Tags:");
            foreach (var tag in info.Tags.Take(40))
            {
                builder.AppendLine("  " + tag.Key + ": " + tag.Value);
            }
        }
        else
        {
            builder.AppendLine("Tags: none");
        }

        return builder.ToString().TrimEnd();
    }

    public static string FormatMany(IReadOnlyList<MediaInfo> items) =>
        string.Join(Environment.NewLine + Environment.NewLine, items.Select(Format));
}
