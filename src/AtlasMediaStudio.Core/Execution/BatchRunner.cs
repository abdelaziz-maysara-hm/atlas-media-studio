using AtlasMediaStudio.Core.Media;

namespace AtlasMediaStudio.Core.Execution;

public static class BatchRunner
{
    public static async Task<BatchResult> RunAsync(
        IReadOnlyList<string> inputs,
        Func<string, IProgress<double>, CancellationToken, Task<OperationResult>> process,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken)
    {
        if (inputs.Count == 0)
        {
            return new BatchResult([OperationResult.Fail("", "Add at least one file.")]);
        }

        var results = new List<OperationResult>(inputs.Count);
        for (var index = 0; index < inputs.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = inputs[index];
            var fileName = Path.GetFileName(input);
            onFile?.Invoke(input, "Running", null);
            var fileBase = index * 100d / inputs.Count;
            var span = 100d / inputs.Count;
            progress?.Report(new JobUpdate(fileBase, $"{fileName} ({index + 1} of {inputs.Count})"));
            var fileProgress = new SyncProgress<double>(fraction =>
            {
                var percent = fileBase + (Math.Clamp(fraction, 0, 1) * span);
                progress?.Report(new JobUpdate(percent, $"{fileName} — {fraction * 100:0}%"));
            });

            OperationResult result;
            try
            {
                result = await process(input, fileProgress, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                onFile?.Invoke(input, "Cancelled", "Cancelled.");
                throw;
            }
            catch (Exception ex)
            {
                result = OperationResult.Fail(input, ex.Message);
            }

            results.Add(result);
            onFile?.Invoke(input, result.Success ? "Done" : "Failed", result.Message);
        }

        progress?.Report(new JobUpdate(100, results.Count == 1 ? results[0].Message : $"Finished {results.Count} files."));
        return new BatchResult(results);
    }
}

public sealed class SyncProgress<T> : IProgress<T>
{
    private readonly Action<T> _report;

    public SyncProgress(Action<T> report) => _report = report;

    public void Report(T value) => _report(value);
}
