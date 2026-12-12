using AtlasMediaStudio.Core.Execution;
using AtlasMediaStudio.Core.Ffmpeg;
using AtlasMediaStudio.Core.Media;
using Xunit;

namespace AtlasMediaStudio.Tests;

public class EngineAndProcessTests
{
    [Fact]
    public async Task Convert_uses_probe_data_and_reports_progress()
    {
        var root = Directory.CreateTempSubdirectory("atlas-engine-").FullName;
        try
        {
            var input = Path.Combine(root, "clip.mp4");
            File.WriteAllBytes(input, [1, 2, 3, 4]);
            var runner = new FakeRunner();
            var engine = new StudioEngine("ffmpeg", "ffprobe", runner);
            var updates = new List<JobUpdate>();
            var result = await engine.ConvertVideosAsync(
                [input],
                VideoConvertPresets.YouTube1080p,
                root,
                new SyncProgress<JobUpdate>(updates.Add),
                null,
                CancellationToken.None);

            Assert.Equal(1, result.Succeeded);
            Assert.Contains(runner.Calls, call => call.FileName == "ffprobe");
            var encode = Assert.Single(runner.Calls, call => call.FileName == "ffmpeg");
            Assert.Contains("libopenh264", encode.Arguments);
            Assert.Contains(input, encode.Arguments);
            Assert.Contains(updates, update => update.Percent > 0);
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    [Fact]
    public async Task Extract_reports_a_clear_error_when_the_file_has_no_audio()
    {
        var root = Directory.CreateTempSubdirectory("atlas-silent-").FullName;
        try
        {
            var input = Path.Combine(root, "silent.mp4");
            File.WriteAllBytes(input, [1, 2, 3]);
            var runner = new FakeRunner { ProbeJson = """{"streams":[{"codec_type":"video","codec_name":"h264","width":16,"height":16}]}""" };
            var engine = new StudioEngine("ffmpeg", "ffprobe", runner);
            var result = await engine.ExtractAudioAsync([input], AudioPresets.Standard192, root, null, null, CancellationToken.None);
            Assert.Equal(0, result.Succeeded);
            Assert.Contains("no audio", result.Items[0].Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(runner.Calls, call => call.FileName == "ffmpeg");
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    [Fact]
    public async Task Batch_cancel_does_not_start_the_next_file()
    {
        var started = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => BatchRunner.RunAsync(
            ["a.mp4", "b.mp4"],
            (_, _, token) =>
            {
                started++;
                token.ThrowIfCancellationRequested();
                return Task.FromResult(OperationResult.Ok("a.mp4", "out.mp4", "ok"));
            },
            null,
            null,
            new CancellationToken(canceled: true)));
        Assert.Equal(0, started);
    }

    [Fact]
    public async Task Batch_continues_after_a_file_error()
    {
        var result = await BatchRunner.RunAsync(
            ["a.png", "b.png"],
            (file, _, _) => Task.FromResult(file.StartsWith('a')
                ? OperationResult.Fail(file, "bad")
                : OperationResult.Ok(file, "b.out.png", "saved")),
            null,
            null,
            CancellationToken.None);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(1, result.Failed);
        Assert.Contains("bad", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Process_runner_captures_stdout_and_can_be_cancelled()
    {
        var runner = new ProcessRunner();
        var echo = OperatingSystem.IsWindows()
            ? new ProcessRequest("cmd.exe", ["/c", "echo hello-atlas"], null)
            : new ProcessRequest("/bin/echo", ["hello-atlas"], null);
        var ok = await runner.RunAsync(echo, null, CancellationToken.None);
        Assert.Equal(0, ok.ExitCode);
        Assert.Contains("hello-atlas", ok.StandardOutput, StringComparison.Ordinal);

        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        var sleep = OperatingSystem.IsWindows()
            ? new ProcessRequest("ping", ["-n", "30", "127.0.0.1"], null)
            : new ProcessRequest("sleep", ["30"], null);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(sleep, null, cancel.Token));
    }

    private sealed class FakeRunner : IProcessRunner
    {
        public List<ProcessRequest> Calls { get; } = [];

        public string ProbeJson { get; init; } = """
        {"format":{"duration":"2.0","size":"100"},"streams":[
          {"codec_type":"video","codec_name":"h264","width":320,"height":180,"avg_frame_rate":"25/1"},
          {"codec_type":"audio","codec_name":"aac","channels":2,"sample_rate":"48000"}
        ]}
        """;

        public Task<ProcessResult> RunAsync(ProcessRequest request, Action<ProcessLine>? onLine, CancellationToken cancellationToken)
        {
            Calls.Add(request);
            cancellationToken.ThrowIfCancellationRequested();
            if (request.FileName.Contains("ffprobe", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new ProcessResult(0, ProbeJson, ""));
            }

            onLine?.Invoke(new ProcessLine(false, "out_time_ms=1000000"));
            onLine?.Invoke(new ProcessLine(false, "progress=end"));
            var output = request.Arguments.Count > 0 ? request.Arguments[^1] : "";
            if (!string.IsNullOrWhiteSpace(output) && output is not ("NUL" or "/dev/null"))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.WriteAllText(output, "encoded");
            }

            return Task.FromResult(new ProcessResult(0, "", ""));
        }
    }
}
