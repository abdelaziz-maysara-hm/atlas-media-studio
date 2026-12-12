using System.Diagnostics;
using System.Text;
using AtlasMediaStudio.Core.Execution;
using AtlasMediaStudio.Core.Ffmpeg;
using AtlasMediaStudio.Core.Media;
using Xunit;

namespace AtlasMediaStudio.Tests;

public sealed class FfmpegIntegrationTests : IClassFixture<SampleMediaFixture>
{
    private readonly SampleMediaFixture _media;

    public FfmpegIntegrationTests(SampleMediaFixture media) => _media = media;

    [FfmpegFact]
    public async Task Tools_run_end_to_end_against_real_ffmpeg()
    {
        var engine = new StudioEngine(_media.Ffmpeg, _media.Ffprobe);
        var root = Directory.CreateTempSubdirectory("atlas-e2e-").FullName;
        try
        {
            var webm = await engine.ConvertVideosAsync(
                [_media.VideoA],
                new VideoConvertSettings
                {
                    Container = VideoContainer.WebM,
                    Codec = VideoCodecChoice.Vp9,
                    Crf = 36,
                    MaxWidth = 160,
                    MaxHeight = 120,
                    AudioBitrateKbps = 64,
                },
                root, null, null, CancellationToken.None);
            Assert.True(webm.AllSucceeded(), webm.Summary);
            var webmInfo = await engine.InspectAsync([webm.Items[0].OutputPath], CancellationToken.None);
            Assert.Equal("vp9", webmInfo[0].VideoCodec);

            var compressed = await engine.CompressVideosAsync(
                [_media.VideoA],
                VideoCompressPresets.Balanced with { Crf = 40 },
                root, null, null, CancellationToken.None);
            Assert.True(compressed.AllSucceeded(), compressed.Summary);
            Assert.EndsWith(".webm", compressed.Items[0].OutputPath, StringComparison.OrdinalIgnoreCase);

            var sized = await engine.CompressVideosAsync(
                [_media.VideoA],
                VideoCompressPresets.Email10 with { TargetMegabytes = 0.2 },
                root, null, null, CancellationToken.None);
            Assert.True(sized.AllSucceeded(), sized.Summary);
            Assert.True(new FileInfo(sized.Items[0].OutputPath).Length < 400_000);

            var trimmed = await engine.TrimAsync(
                [_media.VideoA],
                new TrimSettings { Mode = TrimMode.FrameAccurate, Start = TimeSpan.FromSeconds(1), End = TimeSpan.FromSeconds(2) },
                root, null, null, CancellationToken.None);
            Assert.True(trimmed.AllSucceeded(), trimmed.Summary);
            var trimInfo = await engine.InspectAsync([trimmed.Items[0].OutputPath], CancellationToken.None);
            Assert.InRange(trimInfo[0].DurationSeconds ?? 0, 0.6, 1.6);

            var merged = await engine.MergeAsync(
                [_media.VideoA, _media.VideoB],
                new MergeSettings { Mode = MergeMode.Lossless },
                root, null, CancellationToken.None);
            Assert.True(merged.Success, merged.Message);
            var mergeInfo = await engine.InspectAsync([merged.OutputPath], CancellationToken.None);
            Assert.InRange(mergeInfo[0].DurationSeconds ?? 0, 4.5, 7.5);

            var mp3 = await engine.ExtractAudioAsync([_media.VideoA], AudioPresets.Podcast128, root, null, null, CancellationToken.None);
            Assert.True(mp3.AllSucceeded(), mp3.Summary);
            Assert.EndsWith(".mp3", mp3.Items[0].OutputPath, StringComparison.OrdinalIgnoreCase);

            var flac = await engine.ConvertAudioAsync([_media.AudioWav], AudioPresets.Flac, root, null, null, CancellationToken.None);
            Assert.True(flac.AllSucceeded(), flac.Summary);

            var gif = await engine.CreateGifsAsync(
                [_media.VideoA],
                GifPresets.Small with { Start = TimeSpan.Zero, End = TimeSpan.FromSeconds(1) },
                root, null, null, CancellationToken.None);
            Assert.True(gif.AllSucceeded(), gif.Summary);
            Assert.True(new FileInfo(gif.Items[0].OutputPath).Length > 100);

            var burned = await engine.BurnSubtitlesAsync(
                [_media.VideoA],
                _media.Srt,
                SubtitlePresets.BurnDefault with { FontName = _media.FontName },
                root, null, null, CancellationToken.None);
            Assert.True(burned.AllSucceeded(), burned.Summary);

            var extracted = await engine.ExtractSubtitlesAsync(
                [_media.Subtitled],
                SubtitlePresets.ExtractFirst,
                root, null, null, CancellationToken.None);
            Assert.True(extracted.AllSucceeded(), extracted.Summary);
            Assert.Contains("Hello Atlas", await File.ReadAllTextAsync(extracted.Items[0].OutputPath), StringComparison.Ordinal);

            var tagged = await engine.InspectAsync([_media.Tagged], CancellationToken.None);
            Assert.Contains(tagged[0].Tags, tag => tag.Value.Contains("SecretTitle", StringComparison.Ordinal));
            var stripped = await engine.StripMetadataAsync([_media.Tagged], root, null, null, CancellationToken.None);
            Assert.True(stripped.AllSucceeded(), stripped.Summary);
            var clean = await engine.InspectAsync([stripped.Items[0].OutputPath], CancellationToken.None);
            Assert.DoesNotContain(clean[0].Tags, tag => tag.Key.Equals("title", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    [FfmpegFact]
    public async Task Cancel_stops_a_running_encode()
    {
        var runner = new ProcessRunner();
        var output = Path.Combine(Path.GetTempPath(), "atlas-cancel-" + Guid.NewGuid().ToString("N") + ".webm");
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(700));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(
            new ProcessRequest(_media.Ffmpeg,
            [
                "-hide_banner", "-y", "-f", "lavfi", "-i", "testsrc=size=1280x720:rate=30:duration=60",
                "-c:v", "libvpx-vp9", "-deadline", "good", "-cpu-used", "1", "-crf", "30", "-b:v", "0",
                output,
            ], null),
            null,
            cancel.Token));
        OutputPaths.DeleteQuiet(output);
    }
}

public sealed class SampleMediaFixture : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("atlas-samples-").FullName;
    public string Ffmpeg { get; }
    public string Ffprobe { get; }
    public string VideoA { get; }
    public string VideoB { get; }
    public string AudioWav { get; }
    public string Srt { get; }
    public string Subtitled { get; }
    public string Tagged { get; }
    public string FontName { get; } = OperatingSystem.IsWindows() ? "Arial" : "DejaVu Sans";
    public bool Available { get; }

    public SampleMediaFixture()
    {
        var located = FfmpegLocator.LocateDefault();
        Available = located is not null;
        Ffmpeg = located?.FfmpegPath ?? "";
        Ffprobe = located?.FfprobePath ?? "";
        VideoA = Path.Combine(Root, "a.mp4");
        VideoB = Path.Combine(Root, "b.mp4");
        AudioWav = Path.Combine(Root, "tone.wav");
        Srt = Path.Combine(Root, "captions.srt");
        Subtitled = Path.Combine(Root, "subtitled.mkv");
        Tagged = Path.Combine(Root, "tagged.mp4");
        if (!Available)
        {
            return;
        }

        File.WriteAllText(Srt, "1\n00:00:00,000 --> 00:00:01,000\nHello Atlas\n", new UTF8Encoding(false));
        Run($"-f lavfi -i testsrc=size=160x120:rate=25:duration=4 -f lavfi -i sine=frequency=880:duration=4 -shortest -c:v mpeg4 -q:v 3 -pix_fmt yuv420p -g 10 -c:a aac -b:a 96k \"{VideoA}\"");
        Run($"-f lavfi -i testsrc=size=160x120:rate=25:duration=2 -f lavfi -i sine=frequency=440:duration=2 -shortest -c:v mpeg4 -q:v 3 -pix_fmt yuv420p -g 10 -c:a aac -b:a 96k \"{VideoB}\"");
        Run($"-f lavfi -i sine=frequency=440:duration=1 -c:a pcm_s16le \"{AudioWav}\"");
        Run($"-i \"{VideoA}\" -i \"{Srt}\" -c copy -c:s srt \"{Subtitled}\"");
        Run($"-i \"{VideoB}\" -c copy -metadata title=SecretTitle \"{Tagged}\"");
    }

    public void Dispose() => OutputPaths.DeleteQuiet(Root);

    private void Run(string arguments)
    {
        var start = new ProcessStartInfo
        {
            FileName = Ffmpeg,
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("-hide_banner");
        start.ArgumentList.Add("-y");
        foreach (var part in Split(arguments))
        {
            start.ArgumentList.Add(part);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start ffmpeg.");
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException("Sample media failed: " + error);
        }
    }

    private static IEnumerable<string> Split(string arguments)
    {
        var current = new StringBuilder();
        var quote = false;
        foreach (var character in arguments)
        {
            if (character == '"')
            {
                quote = !quote;
                continue;
            }

            if (character == ' ' && !quote)
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }

                continue;
            }

            current.Append(character);
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }
}

public sealed class FfmpegFactAttribute : FactAttribute
{
    public FfmpegFactAttribute()
    {
        if (FfmpegLocator.LocateDefault() is null)
        {
            Skip = "FFmpeg and FFprobe were not found on PATH.";
        }
    }
}

internal static class BatchAssert
{
    public static bool AllSucceeded(this BatchResult result) => result.Failed == 0 && result.Succeeded > 0;
}
