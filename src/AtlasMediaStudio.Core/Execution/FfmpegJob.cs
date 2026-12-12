using AtlasMediaStudio.Core.Ffmpeg;
using AtlasMediaStudio.Core.Media;

namespace AtlasMediaStudio.Core.Execution;

public static class FfmpegJob
{
    public static async Task<CommandRun> RunAsync(
        IProcessRunner runner,
        string ffmpegPath,
        FfmpegPlan plan,
        double? durationSeconds,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        if (plan.Commands.Count == 0)
        {
            return new CommandRun(false, "Nothing to run.");
        }

        var totalWeight = plan.Commands.Sum(command => command.Weight <= 0 ? 1 : command.Weight);
        double consumed = 0;
        foreach (var command in plan.Commands)
        {
            var weight = command.Weight <= 0 ? 1 : command.Weight;
            var slice = weight / totalWeight;
            var result = await runner.RunAsync(
                new ProcessRequest(ffmpegPath, command.Arguments, plan.WorkingDirectory),
                line =>
                {
                    if (durationSeconds is > 0 &&
                        FfmpegProgressParser.TryGetFraction(line.Text, durationSeconds.Value, out var fraction))
                    {
                        progress?.Report(Math.Clamp(consumed + (slice * fraction), 0, 0.99));
                    }
                },
                cancellationToken).ConfigureAwait(false);

            if (result.ExitCode != 0)
            {
                return new CommandRun(false, FfmpegErrorFormatter.ToUserMessage(result.ExitCode, result.StandardError));
            }

            consumed += slice;
            progress?.Report(Math.Clamp(consumed, 0, 1));
        }

        if (!File.Exists(plan.PrimaryOutput))
        {
            return new CommandRun(false, "FFmpeg finished but the output file was not created.");
        }

        return new CommandRun(true, OutputPaths.SavedMessage(plan.PrimaryOutput));
    }
}
