using System.Globalization;
using System.Text;
using AtlasMediaStudio.Core.Media;

namespace AtlasMediaStudio.Core.Ffmpeg;

public static class AudioCommandBuilder
{
    public static PlanOutcome Build(AudioSettings settings, string input, string output)
    {
        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose an input file and an output file.");
        }

        if (MediaFormatNames.IsLossyAudio(settings.Format) && settings.BitrateKbps is < 32 or > 320)
        {
            return PlanOutcome.Fail("Bitrate must be between 32 and 320 kbps for this format.");
        }

        var args = new List<string>();
        FfmpegArgs.AddPrefix(args);
        args.Add("-i");
        args.Add(input);
        args.Add("-vn");
        args.Add("-map");
        args.Add("0:a:0");
        switch (settings.Format)
        {
            case AudioFormatKind.Mp3:
                args.Add("-c:a");
                args.Add("libmp3lame");
                args.Add("-b:a");
                args.Add(settings.BitrateKbps.ToString(CultureInfo.InvariantCulture) + "k");
                break;
            case AudioFormatKind.Wav:
                args.Add("-c:a");
                args.Add("pcm_s16le");
                break;
            case AudioFormatKind.Flac:
                args.Add("-c:a");
                args.Add("flac");
                break;
            case AudioFormatKind.M4a:
            case AudioFormatKind.Aac:
                args.Add("-c:a");
                args.Add("aac");
                args.Add("-b:a");
                args.Add(settings.BitrateKbps.ToString(CultureInfo.InvariantCulture) + "k");
                break;
            case AudioFormatKind.Ogg:
                args.Add("-c:a");
                args.Add("libvorbis");
                args.Add("-q:a");
                args.Add(VorbisQuality(settings.BitrateKbps).ToString(CultureInfo.InvariantCulture));
                break;
        }

        args.Add(output);
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
    }

    public static int VorbisQuality(int bitrateKbps) => bitrateKbps switch
    {
        >= 256 => 8,
        >= 192 => 6,
        >= 160 => 5,
        >= 128 => 4,
        >= 96 => 3,
        _ => 2,
    };
}

public static class GifCommandBuilder
{
    public static PlanOutcome Build(GifSettings settings, string input, string output)
    {
        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose a video and an output file.");
        }

        if (settings.Fps is < 1 or > 30)
        {
            return PlanOutcome.Fail("FPS must be between 1 and 30.");
        }

        if (settings.Width is < 16 or > 1920)
        {
            return PlanOutcome.Fail("Width must be between 16 and 1920 pixels.");
        }

        if (!SeekWindow.TryFromRange(settings.Start, settings.End, out var window, out var error))
        {
            return PlanOutcome.Fail(error ?? "The clip range is not valid.");
        }

        var args = new List<string>();
        FfmpegArgs.AddPrefix(args);
        TrimMergeBuilder.AppendSeek(args, window, input);
        var fps = settings.Fps.ToString(CultureInfo.InvariantCulture);
        var width = settings.Width.ToString(CultureInfo.InvariantCulture);
        args.Add("-filter_complex");
        args.Add($"[0:v]fps={fps},scale={width}:-1:flags=lanczos,split[s0][s1];[s0]palettegen=stats_mode=diff[p];[s1][p]paletteuse=dither=bayer:bayer_scale=5");
        args.Add("-loop");
        args.Add(settings.LoopForever ? "0" : "-1");
        args.Add(output);
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
    }
}

public static class SubtitleCommandBuilder
{
    public static string EscapeFilterPath(string path)
    {
        var normalized = path.Replace('\\', '/');
        var builder = new StringBuilder(normalized.Length * 2);
        foreach (var character in normalized)
        {
            if (character is '\\' or '\'' or ':' or ',' or ';' or '[' or ']' or '=')
            {
                builder.Append('\\');
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    public static bool IsSafeFontName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 64)
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsLetterOrDigit(character) && character is not (' ' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    public static PlanOutcome BuildBurn(SubtitleBurnSettings settings, string video, string subtitleFile, string output)
    {
        if (string.IsNullOrWhiteSpace(video) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose a video.");
        }

        if (string.IsNullOrWhiteSpace(subtitleFile))
        {
            return PlanOutcome.Fail("Choose a subtitle file (.srt, .ass, .ssa, or .vtt).");
        }

        if (settings.FontSize is < 8 or > 96)
        {
            return PlanOutcome.Fail("Font size must be between 8 and 96.");
        }

        if (!IsSafeFontName(settings.FontName))
        {
            return PlanOutcome.Fail("Font name can only contain letters, numbers, spaces, and hyphens.");
        }

        var filter =
            "subtitles='" + EscapeFilterPath(subtitleFile) +
            "':charenc=UTF-8:force_style='FontName=" + settings.FontName +
            ",FontSize=" + settings.FontSize.ToString(CultureInfo.InvariantCulture) +
            ",PrimaryColour=&H00FFFFFF,OutlineColour=&H00000000,Outline=1'";
        var args = new List<string>();
        FfmpegArgs.AddPrefix(args);
        args.Add("-i");
        args.Add(video);
        args.Add("-map");
        args.Add("0:v:0");
        args.Add("-map");
        args.Add("0:a?");
        args.Add("-vf");
        args.Add(filter);
        VideoConvertBuilder.AddVp9(args, 32, bitrateKbps: null, pass: null, passLog: null);
        args.Add("-c:a");
        args.Add("libopus");
        args.Add("-b:a");
        args.Add("128k");
        args.Add(output);
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
    }

    public static PlanOutcome BuildExtract(string video, string output, int subtitleOrdinal)
    {
        if (string.IsNullOrWhiteSpace(video) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose a video.");
        }

        if (subtitleOrdinal < 0)
        {
            return PlanOutcome.Fail("Subtitle track numbers start at 1.");
        }

        var args = new List<string>();
        FfmpegArgs.AddPrefix(args);
        args.Add("-i");
        args.Add(video);
        args.Add("-map");
        args.Add("0:s:" + subtitleOrdinal.ToString(CultureInfo.InvariantCulture));
        args.Add("-c:s");
        args.Add("srt");
        args.Add(output);
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
    }
}

public static class MetadataCommandBuilder
{
    public static IReadOnlyList<string> ProbeArguments(string input) =>
    [
        "-hide_banner",
        "-loglevel",
        "error",
        "-print_format",
        "json",
        "-show_format",
        "-show_streams",
        input,
    ];

    public static PlanOutcome BuildStrip(string input, string output)
    {
        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose a media file.");
        }

        var args = new List<string>
        {
            "-hide_banner",
            "-y",
            "-loglevel",
            "error",
            "-nostats",
            "-progress",
            "pipe:1",
            "-i",
            input,
            "-map",
            "0",
            "-map_metadata",
            "-1",
            "-map_chapters",
            "-1",
            "-c",
            "copy",
            "-fflags",
            "+bitexact",
            "-flags:v",
            "+bitexact",
            "-flags:a",
            "+bitexact",
            output,
        };
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
    }
}
