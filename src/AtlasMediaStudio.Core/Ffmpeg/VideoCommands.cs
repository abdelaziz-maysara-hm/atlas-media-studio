using System.Globalization;
using System.Text;
using AtlasMediaStudio.Core.Media;

namespace AtlasMediaStudio.Core.Ffmpeg;

public static class VideoConvertBuilder
{
    public static PlanOutcome Build(VideoConvertSettings settings, string input, string output, bool includeAudio)
    {
        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose an input file and an output file.");
        }

        var compatibility = ValidateContainer(settings.Container, settings.Codec);
        if (compatibility is not null)
        {
            return PlanOutcome.Fail(compatibility);
        }

        if (settings.Codec == VideoCodecChoice.H264)
        {
            if (settings.VideoBitrateKbps is null or < 100 or > 50_000)
            {
                return PlanOutcome.Fail("H.264 uses OpenH264 in the LGPL FFmpeg build and needs a video bitrate between 100 and 50000 kbps.");
            }
        }
        else if (settings.Crf is < 0 or > 63)
        {
            return PlanOutcome.Fail("CRF must be between 0 and 63.");
        }

        if (includeAudio && settings.AudioBitrateKbps is < 32 or > 320)
        {
            return PlanOutcome.Fail("Audio bitrate must be between 32 and 320 kbps.");
        }

        var args = new List<string>();
        FfmpegArgs.AddPrefix(args);
        args.Add("-i");
        args.Add(input);
        args.Add("-map");
        args.Add("0:v:0");
        if (includeAudio)
        {
            args.Add("-map");
            args.Add("0:a?");
        }

        args.Add("-sn");
        args.Add("-dn");
        AddVideoEncoder(args, settings);
        var scale = BuildScaleFilter(settings.MaxWidth, settings.MaxHeight);
        if (scale is not null)
        {
            args.Add("-vf");
            args.Add(scale);
        }

        if (includeAudio)
        {
            AddAudioEncoder(args, settings.Container, settings.AudioBitrateKbps, settings.Stereo);
        }

        if (settings.FastStart && settings.Container is VideoContainer.Mp4 or VideoContainer.Mov)
        {
            args.Add("-movflags");
            args.Add("+faststart");
        }

        args.Add(output);
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
    }

    public static string? ValidateContainer(VideoContainer container, VideoCodecChoice codec) => (container, codec) switch
    {
        (VideoContainer.WebM, not (VideoCodecChoice.Vp9 or VideoCodecChoice.Av1)) =>
            "WebM uses VP9 or AV1. Choose one of those, or switch to MP4 for H.264.",
        (VideoContainer.Avi, not VideoCodecChoice.Mpeg4) =>
            "AVI uses MPEG-4 video and MP3 audio. Choose MPEG-4, or use MP4 for H.264 and WebM for VP9.",
        (VideoContainer.Mp4 or VideoContainer.Mov, VideoCodecChoice.Vp9) =>
            "VP9 is saved as WebM or MKV. Switch the container, or choose H.264, AV1, or MPEG-4 for MP4/MOV.",
        _ => null,
    };

    public static string? BuildScaleFilter(int? maxWidth, int? maxHeight)
    {
        var width = maxWidth is > 0 ? maxWidth.Value : 0;
        var height = maxHeight is > 0 ? maxHeight.Value : 0;
        if (width == 0 && height == 0)
        {
            return null;
        }

        if (width > 0 && height > 0)
        {
            return $"scale='min({width.ToString(CultureInfo.InvariantCulture)},iw)':'min({height.ToString(CultureInfo.InvariantCulture)},ih)':force_original_aspect_ratio=decrease:force_divisible_by=2";
        }

        if (height > 0)
        {
            return $"scale=-2:'max(2,trunc(min({height.ToString(CultureInfo.InvariantCulture)},ih)/2)*2)'";
        }

        return $"scale='max(2,trunc(min({width.ToString(CultureInfo.InvariantCulture)},iw)/2)*2)':-2";
    }

    private static void AddVideoEncoder(List<string> args, VideoConvertSettings settings)
    {
        switch (settings.Codec)
        {
            case VideoCodecChoice.H264:
                AddOpenH264(args, settings.VideoBitrateKbps ?? 2500);
                break;
            case VideoCodecChoice.Av1:
                AddAv1(args, settings.Crf);
                break;
            case VideoCodecChoice.Vp9:
                AddVp9(args, settings.Crf, bitrateKbps: null, pass: null, passLog: null);
                break;
            case VideoCodecChoice.Mpeg4:
                AddMpeg4(args, Math.Clamp((int)Math.Round(settings.Crf / 4d), 2, 15));
                break;
        }
    }

    internal static void AddOpenH264(List<string> args, int bitrateKbps)
    {
        var rate = bitrateKbps.ToString(CultureInfo.InvariantCulture) + "k";
        var buffer = (bitrateKbps * 2).ToString(CultureInfo.InvariantCulture) + "k";
        args.Add("-c:v");
        args.Add("libopenh264");
        args.Add("-b:v");
        args.Add(rate);
        args.Add("-maxrate");
        args.Add(rate);
        args.Add("-bufsize");
        args.Add(buffer);
        args.Add("-profile:v");
        args.Add("main");
        args.Add("-pix_fmt");
        args.Add("yuv420p");
    }

    internal static void AddVp9(List<string> args, int crf, int? bitrateKbps, int? pass, string? passLog)
    {
        args.Add("-c:v");
        args.Add("libvpx-vp9");
        if (bitrateKbps is int rate)
        {
            args.Add("-b:v");
            args.Add(rate.ToString(CultureInfo.InvariantCulture) + "k");
        }
        else
        {
            args.Add("-crf");
            args.Add(crf.ToString(CultureInfo.InvariantCulture));
            args.Add("-b:v");
            args.Add("0");
        }

        args.Add("-deadline");
        args.Add("good");
        args.Add("-cpu-used");
        args.Add("2");
        args.Add("-row-mt");
        args.Add("1");
        args.Add("-pix_fmt");
        args.Add("yuv420p");
        if (pass is int passNumber)
        {
            args.Add("-pass");
            args.Add(passNumber.ToString(CultureInfo.InvariantCulture));
            args.Add("-passlogfile");
            args.Add(passLog ?? "vp9pass");
        }
    }

    internal static void AddAv1(List<string> args, int crf)
    {
        args.Add("-c:v");
        args.Add("libsvtav1");
        args.Add("-crf");
        args.Add(crf.ToString(CultureInfo.InvariantCulture));
        args.Add("-preset");
        args.Add("8");
        args.Add("-pix_fmt");
        args.Add("yuv420p");
    }

    internal static void AddMpeg4(List<string> args, int quantizer)
    {
        args.Add("-c:v");
        args.Add("mpeg4");
        args.Add("-q:v");
        args.Add(Math.Clamp(quantizer, 2, 15).ToString(CultureInfo.InvariantCulture));
        args.Add("-pix_fmt");
        args.Add("yuv420p");
    }

    internal static void AddAudioEncoder(List<string> args, VideoContainer container, int bitrateKbps, bool stereo)
    {
        args.Add("-c:a");
        args.Add(container switch
        {
            VideoContainer.WebM => "libopus",
            VideoContainer.Avi => "libmp3lame",
            _ => "aac",
        });
        args.Add("-b:a");
        args.Add(bitrateKbps.ToString(CultureInfo.InvariantCulture) + "k");
        if (stereo)
        {
            args.Add("-ac");
            args.Add("2");
        }
    }
}

public static class VideoCompressBuilder
{
    public static PlanOutcome Build(
        VideoCompressSettings settings,
        string input,
        string output,
        double durationSeconds,
        bool includeAudio,
        string nullDevice,
        string passLogPrefix,
        string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose an input file and an output file.");
        }

        if (settings.AudioBitrateKbps is < 32 or > 320 && includeAudio)
        {
            return PlanOutcome.Fail("Audio bitrate must be between 32 and 320 kbps.");
        }

        var scale = VideoConvertBuilder.BuildScaleFilter(settings.MaxWidth, settings.MaxHeight);
        var container = MediaFormatNames.CompressContainer(settings.Codec);
        if (!settings.UseTargetSize)
        {
            if (settings.Codec == VideoCodecChoice.H264)
            {
                return PlanOutcome.Fail("H.264 (OpenH264) has no CRF mode. Use a target size, or pick a VP9 quality preset.");
            }

            if (settings.Crf is < 0 or > 63)
            {
                return PlanOutcome.Fail("CRF must be between 0 and 63.");
            }

            var args = new List<string>();
            FfmpegArgs.AddPrefix(args);
            args.Add("-i");
            args.Add(input);
            AddMaps(args, includeAudio);
            AddScale(args, scale);
            AddQualityEncoder(args, settings);
            if (includeAudio)
            {
                VideoConvertBuilder.AddAudioEncoder(args, container, settings.AudioBitrateKbps, stereo: true);
            }

            if (container is VideoContainer.Mp4 or VideoContainer.Mov)
            {
                args.Add("-movflags");
                args.Add("+faststart");
            }

            args.Add(output);
            return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], workingDirectory, output));
        }

        var bitrate = BitrateCalculator.Plan(settings.TargetMegabytes, durationSeconds, includeAudio ? settings.AudioBitrateKbps : 0);
        if (!bitrate.Ok)
        {
            return PlanOutcome.Fail(bitrate.Error ?? "Could not calculate a video bitrate.");
        }

        if (settings.Codec == VideoCodecChoice.Vp9)
        {
            if (string.IsNullOrWhiteSpace(passLogPrefix) || string.IsNullOrWhiteSpace(nullDevice))
            {
                return PlanOutcome.Fail("Two-pass VP9 compression needs a working folder.");
            }

            var pass1 = new List<string>();
            FfmpegArgs.AddPrefix(pass1);
            pass1.Add("-i");
            pass1.Add(input);
            pass1.Add("-map");
            pass1.Add("0:v:0");
            AddScale(pass1, scale);
            VideoConvertBuilder.AddVp9(pass1, settings.Crf, bitrate.VideoKilobitsPerSecond, 1, passLogPrefix);
            pass1.Add("-an");
            pass1.Add("-f");
            pass1.Add("null");
            pass1.Add(nullDevice);

            var pass2 = new List<string>();
            FfmpegArgs.AddPrefix(pass2);
            pass2.Add("-i");
            pass2.Add(input);
            AddMaps(pass2, includeAudio);
            AddScale(pass2, scale);
            VideoConvertBuilder.AddVp9(pass2, settings.Crf, bitrate.VideoKilobitsPerSecond, 2, passLogPrefix);
            if (includeAudio)
            {
                VideoConvertBuilder.AddAudioEncoder(pass2, container, settings.AudioBitrateKbps, stereo: true);
            }

            pass2.Add(output);
            return PlanOutcome.Success(new FfmpegPlan(
                [new FfmpegCommand(pass1, 0.35), new FfmpegCommand(pass2, 0.65)],
                workingDirectory,
                output));
        }

        var single = new List<string>();
        FfmpegArgs.AddPrefix(single);
        single.Add("-i");
        single.Add(input);
        AddMaps(single, includeAudio);
        AddScale(single, scale);
        if (settings.Codec == VideoCodecChoice.H264)
        {
            VideoConvertBuilder.AddOpenH264(single, bitrate.VideoKilobitsPerSecond);
        }
        else if (settings.Codec == VideoCodecChoice.Av1)
        {
            single.Add("-c:v");
            single.Add("libsvtav1");
            single.Add("-b:v");
            single.Add(bitrate.VideoKilobitsPerSecond.ToString(CultureInfo.InvariantCulture) + "k");
            single.Add("-preset");
            single.Add("8");
            single.Add("-pix_fmt");
            single.Add("yuv420p");
        }
        else
        {
            single.Add("-c:v");
            single.Add("mpeg4");
            single.Add("-b:v");
            single.Add(bitrate.VideoKilobitsPerSecond.ToString(CultureInfo.InvariantCulture) + "k");
            single.Add("-pix_fmt");
            single.Add("yuv420p");
        }

        if (includeAudio)
        {
            VideoConvertBuilder.AddAudioEncoder(single, container, settings.AudioBitrateKbps, stereo: true);
        }

        if (container is VideoContainer.Mp4 or VideoContainer.Mov)
        {
            single.Add("-movflags");
            single.Add("+faststart");
        }

        single.Add(output);
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(single, 1)], workingDirectory, output));
    }

    private static void AddQualityEncoder(List<string> args, VideoCompressSettings settings)
    {
        switch (settings.Codec)
        {
            case VideoCodecChoice.Vp9:
                VideoConvertBuilder.AddVp9(args, settings.Crf, bitrateKbps: null, pass: null, passLog: null);
                break;
            case VideoCodecChoice.Av1:
                VideoConvertBuilder.AddAv1(args, settings.Crf);
                break;
            case VideoCodecChoice.Mpeg4:
                VideoConvertBuilder.AddMpeg4(args, Math.Clamp((int)Math.Round(settings.Crf / 4d), 2, 15));
                break;
            default:
                VideoConvertBuilder.AddOpenH264(args, 2500);
                break;
        }
    }

    private static void AddMaps(List<string> args, bool includeAudio)
    {
        args.Add("-map");
        args.Add("0:v:0");
        if (includeAudio)
        {
            args.Add("-map");
            args.Add("0:a?");
        }

        args.Add("-sn");
        args.Add("-dn");
    }

    private static void AddScale(List<string> args, string? scale)
    {
        if (scale is null)
        {
            return;
        }

        args.Add("-vf");
        args.Add(scale);
    }
}

public static class TrimMergeBuilder
{
    public static PlanOutcome BuildTrim(TrimSettings settings, string input, string output)
    {
        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose an input file and an output file.");
        }

        if (settings.End <= settings.Start)
        {
            return PlanOutcome.Fail("End time must be after the start time.");
        }

        if (settings.Start < TimeSpan.Zero)
        {
            return PlanOutcome.Fail("Start time cannot be negative.");
        }

        var args = new List<string>();
        FfmpegArgs.AddPrefix(args);
        if (settings.Mode == TrimMode.Lossless)
        {
            args.Add("-ss");
            args.Add(TimeCodes.Format(settings.Start));
            args.Add("-to");
            args.Add(TimeCodes.Format(settings.End));
            args.Add("-i");
            args.Add(input);
            args.Add("-map");
            args.Add("0");
            args.Add("-c");
            args.Add("copy");
            args.Add("-avoid_negative_ts");
            args.Add("make_zero");
            args.Add(output);
            return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
        }

        if (!SeekWindow.TryFromRange(settings.Start, settings.End, out var window, out var error))
        {
            return PlanOutcome.Fail(error ?? "The trim range is not valid.");
        }

        AppendSeek(args, window, input);
        args.Add("-map");
        args.Add("0:v:0");
        args.Add("-map");
        args.Add("0:a?");
        VideoConvertBuilder.AddVp9(args, 32, bitrateKbps: null, pass: null, passLog: null);
        args.Add("-c:a");
        args.Add("aac");
        args.Add("-b:a");
        args.Add("192k");
        args.Add(output);
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
    }

    public static string BuildConcatList(IReadOnlyList<string> paths)
    {
        var builder = new StringBuilder();
        foreach (var path in paths)
        {
            builder.Append("file '");
            builder.Append(EscapeConcatPath(path));
            builder.Append('\'');
            builder.Append('\n');
        }

        return builder.ToString();
    }

    public static string EscapeConcatPath(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.Replace("'", @"'\''", StringComparison.Ordinal);
    }

    public static PlanOutcome BuildMerge(MergeSettings settings, string listFile, string output)
    {
        if (string.IsNullOrWhiteSpace(listFile) || string.IsNullOrWhiteSpace(output))
        {
            return PlanOutcome.Fail("Choose at least two clips to merge.");
        }

        var args = new List<string>();
        FfmpegArgs.AddPrefix(args);
        args.Add("-f");
        args.Add("concat");
        args.Add("-safe");
        args.Add("0");
        args.Add("-i");
        args.Add(listFile);
        if (settings.Mode == MergeMode.Lossless)
        {
            args.Add("-c");
            args.Add("copy");
        }
        else
        {
            VideoConvertBuilder.AddMpeg4(args, 4);
            args.Add("-c:a");
            args.Add("aac");
            args.Add("-b:a");
            args.Add("160k");
            args.Add("-movflags");
            args.Add("+faststart");
        }

        args.Add(output);
        return PlanOutcome.Success(new FfmpegPlan([new FfmpegCommand(args, 1)], null, output));
    }

    internal static void AppendSeek(List<string> args, SeekWindow window, string input)
    {
        if (window.FastSeek is TimeSpan fast && fast > TimeSpan.Zero)
        {
            args.Add("-ss");
            args.Add(TimeCodes.Format(fast));
        }

        args.Add("-i");
        args.Add(input);
        if (window.FineSeek > TimeSpan.Zero)
        {
            args.Add("-ss");
            args.Add(TimeCodes.Format(window.FineSeek));
        }

        if (window.Duration is TimeSpan duration && duration > TimeSpan.Zero)
        {
            args.Add("-t");
            args.Add(TimeCodes.Format(duration));
        }
    }
}
