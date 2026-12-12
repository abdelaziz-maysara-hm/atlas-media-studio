using System.Text;
using AtlasMediaStudio.Core.Ffmpeg;
using AtlasMediaStudio.Core.Imaging;
using AtlasMediaStudio.Core.Media;

namespace AtlasMediaStudio.Core.Execution;

public sealed class StudioEngine
{
    private readonly string _ffmpeg;
    private readonly string _ffprobe;
    private readonly IProcessRunner _runner;

    public StudioEngine(string ffmpegPath, string ffprobePath, IProcessRunner? runner = null)
    {
        if (string.IsNullOrWhiteSpace(ffmpegPath))
        {
            throw new ArgumentException("FFmpeg path is required.", nameof(ffmpegPath));
        }

        if (string.IsNullOrWhiteSpace(ffprobePath))
        {
            throw new ArgumentException("FFprobe path is required.", nameof(ffprobePath));
        }

        _ffmpeg = ffmpegPath;
        _ffprobe = ffprobePath;
        _runner = runner ?? new ProcessRunner();
    }

    public static StudioEngine? TryCreate()
    {
        var found = FfmpegLocator.LocateDefault();
        return found is null ? null : new StudioEngine(found.FfmpegPath, found.FfprobePath);
    }

    public Task<BatchResult> ConvertVideosAsync(
        IReadOnlyList<string> inputs,
        VideoConvertSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(inputs, (file, fileProgress, token) => ConvertOneAsync(file, settings, outputDirectory, fileProgress, token), progress, onFile, cancellationToken);

    public Task<BatchResult> CompressVideosAsync(
        IReadOnlyList<string> inputs,
        VideoCompressSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(inputs, (file, fileProgress, token) => CompressOneAsync(file, settings, outputDirectory, fileProgress, token), progress, onFile, cancellationToken);

    public Task<BatchResult> TrimAsync(
        IReadOnlyList<string> inputs,
        TrimSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(inputs, (file, fileProgress, token) => TrimOneAsync(file, settings, outputDirectory, fileProgress, token), progress, onFile, cancellationToken);

    public async Task<OperationResult> MergeAsync(
        IReadOnlyList<string> inputs,
        MergeSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        CancellationToken cancellationToken)
    {
        if (inputs.Count < 2)
        {
            return OperationResult.Fail("", "Add at least two clips to merge. They need matching codecs for a lossless merge.");
        }

        foreach (var input in inputs)
        {
            var rejected = RejectUnreadable(input);
            if (rejected is not null)
            {
                return rejected;
            }
        }

        var listFile = Path.Combine(Path.GetTempPath(), "atlas-concat-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            var content = TrimMergeBuilder.BuildConcatList(inputs);
            await File.WriteAllTextAsync(listFile, content, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            double duration = 0;
            var haveDuration = true;
            foreach (var input in inputs)
            {
                var info = await ProbeAsync(input, cancellationToken).ConfigureAwait(false);
                if (info.Error is not null || info.DurationSeconds is not > 0)
                {
                    haveDuration = false;
                    break;
                }

                duration += info.DurationSeconds.Value;
            }

            var extension = settings.Mode == MergeMode.Lossless ? ".mkv" : ".mp4";
            var output = OutputPaths.Create(inputs[0], outputDirectory, "_merged", extension);
            var plan = TrimMergeBuilder.BuildMerge(settings, listFile, output);
            if (!plan.Ok || plan.Plan is null)
            {
                return OperationResult.Fail(inputs[0], plan.Error ?? "Could not build the merge command.");
            }

            var run = await FfmpegJob.RunAsync(
                _runner,
                _ffmpeg,
                plan.Plan,
                haveDuration ? duration : null,
                Slice(progress, "Merging"),
                cancellationToken).ConfigureAwait(false);
            return run.Success
                ? OperationResult.Ok(inputs[0], output, run.Message)
                : OperationResult.Fail(inputs[0], run.Message);
        }
        finally
        {
            OutputPaths.DeleteQuiet(listFile);
        }
    }

    public Task<BatchResult> ExtractAudioAsync(
        IReadOnlyList<string> inputs,
        AudioSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(inputs, (file, fileProgress, token) => AudioOneAsync(file, settings, outputDirectory, "_audio", fileProgress, token, requireAudioMessage: "This file has no audio track to extract."), progress, onFile, cancellationToken);

    public Task<BatchResult> ConvertAudioAsync(
        IReadOnlyList<string> inputs,
        AudioSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(inputs, (file, fileProgress, token) => AudioOneAsync(file, settings, outputDirectory, "_converted", fileProgress, token, requireAudioMessage: "This file has no audio track."), progress, onFile, cancellationToken);

    public Task<BatchResult> CreateGifsAsync(
        IReadOnlyList<string> inputs,
        GifSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(inputs, (file, fileProgress, token) => GifOneAsync(file, settings, outputDirectory, fileProgress, token), progress, onFile, cancellationToken);

    public Task<BatchResult> BurnSubtitlesAsync(
        IReadOnlyList<string> inputs,
        string subtitleFile,
        SubtitleBurnSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subtitleFile) || !File.Exists(subtitleFile))
        {
            return Task.FromResult(new BatchResult([OperationResult.Fail("", "Choose a subtitle file that exists.")]));
        }

        if (!MediaExtensions.Subtitle.Contains(Path.GetExtension(subtitleFile)))
        {
            return Task.FromResult(new BatchResult([OperationResult.Fail(subtitleFile, "Subtitle files must be .srt, .ass, .ssa, or .vtt.")]));
        }

        return BatchRunner.RunAsync(inputs, (file, fileProgress, token) => BurnOneAsync(file, subtitleFile, settings, outputDirectory, fileProgress, token), progress, onFile, cancellationToken);
    }

    public Task<BatchResult> ExtractSubtitlesAsync(
        IReadOnlyList<string> inputs,
        SubtitleExtractSettings settings,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(inputs, (file, fileProgress, token) => ExtractOneAsync(file, settings, outputDirectory, fileProgress, token), progress, onFile, cancellationToken);

    public async Task<IReadOnlyList<MediaInfo>> InspectAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken)
    {
        var results = new List<MediaInfo>(inputs.Count);
        foreach (var input in inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (MediaExtensions.IsImage(input))
            {
                results.Add(ImageEngine.Inspect(input));
                continue;
            }

            results.Add(await ProbeAsync(input, cancellationToken).ConfigureAwait(false));
        }

        return results;
    }

    public Task<BatchResult> StripMetadataAsync(
        IReadOnlyList<string> inputs,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(inputs, (file, fileProgress, token) => StripOneAsync(file, outputDirectory, fileProgress, token), progress, onFile, cancellationToken);

    private async Task<OperationResult> ConvertOneAsync(string file, VideoConvertSettings settings, string? outputDirectory, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var rejected = RejectUnreadable(file);
        if (rejected is not null)
        {
            return rejected;
        }

        var info = await ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        if (info.Error is not null)
        {
            return OperationResult.Fail(file, info.Error);
        }

        if (!info.HasVideo)
        {
            return OperationResult.Fail(file, "No video stream was found in this file.");
        }

        var output = OutputPaths.Create(file, outputDirectory, "", MediaFormatNames.VideoExtension(settings.Container));
        var plan = VideoConvertBuilder.Build(settings, file, output, info.HasAudio);
        return await EncodeAsync(file, plan, info.DurationSeconds, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult> CompressOneAsync(string file, VideoCompressSettings settings, string? outputDirectory, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var rejected = RejectUnreadable(file);
        if (rejected is not null)
        {
            return rejected;
        }

        var info = await ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        if (info.Error is not null)
        {
            return OperationResult.Fail(file, info.Error);
        }

        if (!info.HasVideo)
        {
            return OperationResult.Fail(file, "No video stream was found in this file.");
        }

        string? temp = null;
        try
        {
            var passLog = "";
            if (settings.UseTargetSize)
            {
                temp = Directory.CreateTempSubdirectory("atlas-pass-").FullName;
                passLog = Path.Combine(temp, "pass");
            }

            var output = OutputPaths.Create(file, outputDirectory, "_compressed", MediaFormatNames.CompressExtension(settings.Codec));
            var plan = VideoCompressBuilder.Build(
                settings,
                file,
                output,
                info.DurationSeconds ?? 0,
                info.HasAudio,
                FfmpegLocator.NullDevice,
                passLog,
                temp);
            return await EncodeAsync(file, plan, info.DurationSeconds, progress, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            OutputPaths.DeleteQuiet(temp);
        }
    }

    private async Task<OperationResult> TrimOneAsync(string file, TrimSettings settings, string? outputDirectory, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var rejected = RejectUnreadable(file);
        if (rejected is not null)
        {
            return rejected;
        }

        var info = await ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        var duration = info.Error is null ? info.DurationSeconds : null;
        if (duration is > 0 && settings.End > TimeSpan.FromSeconds(duration.Value + 0.05))
        {
            return OperationResult.Fail(file, "End time is past the end of the video (" + TimeCodes.Format(TimeSpan.FromSeconds(duration.Value)) + ").");
        }

        var extension = settings.Mode == TrimMode.Lossless
            ? (string.IsNullOrWhiteSpace(Path.GetExtension(file)) ? ".mkv" : Path.GetExtension(file))
            : ".mkv";
        var output = OutputPaths.Create(file, outputDirectory, "_trim", extension);
        var plan = TrimMergeBuilder.BuildTrim(settings, file, output);
        var span = settings.End - settings.Start;
        return await EncodeAsync(file, plan, span.TotalSeconds, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult> AudioOneAsync(string file, AudioSettings settings, string? outputDirectory, string suffix, IProgress<double> progress, CancellationToken cancellationToken, string requireAudioMessage)
    {
        var rejected = RejectUnreadable(file);
        if (rejected is not null)
        {
            return rejected;
        }

        var info = await ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        if (info.Error is not null)
        {
            return OperationResult.Fail(file, info.Error);
        }

        if (!info.HasAudio)
        {
            return OperationResult.Fail(file, requireAudioMessage);
        }

        var output = OutputPaths.Create(file, outputDirectory, suffix, MediaFormatNames.AudioExtension(settings.Format));
        var plan = AudioCommandBuilder.Build(settings, file, output);
        return await EncodeAsync(file, plan, info.DurationSeconds, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult> GifOneAsync(string file, GifSettings settings, string? outputDirectory, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var rejected = RejectUnreadable(file);
        if (rejected is not null)
        {
            return rejected;
        }

        var info = await ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        if (info.Error is not null)
        {
            return OperationResult.Fail(file, info.Error);
        }

        if (!info.HasVideo)
        {
            return OperationResult.Fail(file, "No video stream was found in this file.");
        }

        var output = OutputPaths.Create(file, outputDirectory, "", ".gif");
        var plan = GifCommandBuilder.Build(settings, file, output);
        double? span = null;
        if (settings.End is TimeSpan end)
        {
            span = (end - (settings.Start ?? TimeSpan.Zero)).TotalSeconds;
        }
        else if (info.DurationSeconds is > 0)
        {
            span = info.DurationSeconds - (settings.Start ?? TimeSpan.Zero).TotalSeconds;
        }

        return await EncodeAsync(file, plan, span, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult> BurnOneAsync(string file, string subtitleFile, SubtitleBurnSettings settings, string? outputDirectory, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var rejected = RejectUnreadable(file);
        if (rejected is not null)
        {
            return rejected;
        }

        var info = await ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        if (info.Error is not null)
        {
            return OperationResult.Fail(file, info.Error);
        }

        if (!info.HasVideo)
        {
            return OperationResult.Fail(file, "No video stream was found in this file.");
        }

        var output = OutputPaths.Create(file, outputDirectory, "_burned", ".webm");
        var plan = SubtitleCommandBuilder.BuildBurn(settings, file, subtitleFile, output);
        return await EncodeAsync(file, plan, info.DurationSeconds, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult> ExtractOneAsync(string file, SubtitleExtractSettings settings, string? outputDirectory, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var rejected = RejectUnreadable(file);
        if (rejected is not null)
        {
            return rejected;
        }

        var info = await ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        if (info.Error is not null)
        {
            return OperationResult.Fail(file, info.Error);
        }

        if (info.Subtitles.Count == 0)
        {
            return OperationResult.Fail(file, "No subtitle tracks are embedded in this file.");
        }

        var tracks = settings.AllTracks
            ? info.Subtitles
            : info.Subtitles.Where(track => track.Ordinal == settings.TrackIndex).ToList();
        if (!settings.AllTracks && tracks.Count == 0)
        {
            return OperationResult.Fail(file, $"This file has {info.Subtitles.Count} subtitle track(s). Track {settings.TrackIndex + 1} does not exist.");
        }

        var written = new List<string>();
        var index = 0;
        foreach (var track in tracks)
        {
            if (!ProbeParser.IsTextSubtitle(track.Codec))
            {
                return OperationResult.Fail(file, $"Track {track.Ordinal + 1} is a picture subtitle ({track.Codec}) and cannot be exported to SRT.");
            }

            var language = string.IsNullOrWhiteSpace(track.Language) ? "" : "." + track.Language;
            var suffix = tracks.Count == 1 ? language : language + "." + (track.Ordinal + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var output = OutputPaths.Create(file, outputDirectory, suffix, ".srt");
            var plan = SubtitleCommandBuilder.BuildExtract(file, output, track.Ordinal);
            var slice = new SyncProgress<double>(fraction => progress.Report((index + fraction) / tracks.Count));
            var encoded = await EncodeAsync(file, plan, info.DurationSeconds, slice, cancellationToken).ConfigureAwait(false);
            if (!encoded.Success)
            {
                return encoded;
            }

            written.Add(encoded.OutputPath);
            index++;
        }

        var message = written.Count == 1
            ? OutputPaths.SavedMessage(written[0])
            : $"Saved {written.Count} subtitle files.";
        return OperationResult.Ok(file, written[0], message);
    }

    private async Task<OperationResult> StripOneAsync(string file, string? outputDirectory, IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (MediaExtensions.IsImage(file))
        {
            progress.Report(0.1);
            var image = ImageEngine.Strip(file, outputDirectory, cancellationToken);
            progress.Report(1);
            return image;
        }

        var rejected = RejectUnreadable(file);
        if (rejected is not null)
        {
            return rejected;
        }

        var extension = Path.GetExtension(file);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".mp4";
        }

        var info = await ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        var output = OutputPaths.Create(file, outputDirectory, "_clean", extension);
        var plan = MetadataCommandBuilder.BuildStrip(file, output);
        return await EncodeAsync(file, plan, info.DurationSeconds, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<MediaInfo> ProbeAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return MediaInfo.Failed(path, "File not found.");
        }

        var result = await _runner.RunAsync(
            new ProcessRequest(_ffprobe, MetadataCommandBuilder.ProbeArguments(path), null),
            null,
            cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            var message = string.IsNullOrWhiteSpace(result.StandardError)
                ? "FFprobe could not read this file."
                : FfmpegErrorFormatter.ToUserMessage(result.ExitCode, result.StandardError);
            return MediaInfo.Failed(path, message);
        }

        var info = ProbeParser.Parse(path, result.StandardOutput);
        if (info.SizeBytes is null && File.Exists(path))
        {
            info = info with { SizeBytes = new FileInfo(path).Length };
        }

        return info;
    }

    private async Task<OperationResult> EncodeAsync(string source, PlanOutcome outcome, double? durationSeconds, IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (!outcome.Ok || outcome.Plan is null)
        {
            return OperationResult.Fail(source, outcome.Error ?? "Could not build the FFmpeg command.");
        }

        var run = await FfmpegJob.RunAsync(_runner, _ffmpeg, outcome.Plan, durationSeconds, progress, cancellationToken).ConfigureAwait(false);
        return run.Success
            ? OperationResult.Ok(source, outcome.Plan.PrimaryOutput, run.Message)
            : OperationResult.Fail(source, run.Message);
    }

    private static OperationResult? RejectUnreadable(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return OperationResult.Fail(path ?? "", "File not found.");
        }

        try
        {
            if (new FileInfo(path).Length == 0)
            {
                return OperationResult.Fail(path, "The file is empty.");
            }
        }
        catch (IOException ex)
        {
            return OperationResult.Fail(path, "Could not read the file. " + ex.Message);
        }

        return null;
    }

    private static IProgress<double> Slice(IProgress<JobUpdate>? progress, string label) =>
        new SyncProgress<double>(fraction =>
            progress?.Report(new JobUpdate(Math.Clamp(fraction, 0, 1) * 100, $"{label} — {fraction * 100:0}%")));
}
