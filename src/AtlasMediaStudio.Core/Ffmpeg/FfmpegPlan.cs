namespace AtlasMediaStudio.Core.Ffmpeg;

public sealed record FfmpegCommand(IReadOnlyList<string> Arguments, double Weight);

public sealed record FfmpegPlan(
    IReadOnlyList<FfmpegCommand> Commands,
    string? WorkingDirectory,
    string PrimaryOutput);

public sealed record PlanOutcome(FfmpegPlan? Plan, string? Error)
{
    public bool Ok => Plan is not null && string.IsNullOrEmpty(Error);

    public static PlanOutcome Success(FfmpegPlan plan) => new(plan, null);

    public static PlanOutcome Fail(string error) => new(null, error);
}

public sealed record CommandRun(bool Success, string Message);

public static class FfmpegArgs
{
    public static void AddPrefix(List<string> args)
    {
        args.Add("-hide_banner");
        args.Add("-y");
        args.Add("-loglevel");
        args.Add("error");
        args.Add("-nostats");
        args.Add("-progress");
        args.Add("pipe:1");
    }
}
