using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace AtlasMediaStudio.Core.Ffmpeg;

public readonly record struct ProcessLine(bool IsError, string Text);

public sealed record ProcessRequest(string FileName, IReadOnlyList<string> Arguments, string? WorkingDirectory);

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(ProcessRequest request, Action<ProcessLine>? onLine, CancellationToken cancellationToken);
}

public sealed class ProcessRunner : IProcessRunner
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public async Task<ProcessResult> RunAsync(ProcessRequest request, Action<ProcessLine>? onLine, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FileName))
        {
            throw new ArgumentException("An executable path is required.", nameof(request));
        }

        var start = new ProcessStartInfo
        {
            FileName = request.FileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };
        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
        {
            start.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (var argument in request.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"Could not start '{request.FileName}'.");
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new InvalidOperationException($"Could not start '{request.FileName}'. {ex.Message}", ex);
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var gate = new object();
        process.OutputDataReceived += (_, eventArgs) => Append(eventArgs.Data, stdout, false);
        process.ErrorDataReceived += (_, eventArgs) => Append(eventArgs.Data, stderr, true);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            process.WaitForExit();
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        return new ProcessResult(process.ExitCode, stdout.ToString(), stderr.ToString());

        void Append(string? line, StringBuilder buffer, bool isError)
        {
            if (line is null)
            {
                return;
            }

            lock (gate)
            {
                buffer.AppendLine(line);
                var cap = isError ? 200_000 : 1_000_000;
                if (buffer.Length > cap)
                {
                    buffer.Remove(0, buffer.Length - cap);
                }
            }

            onLine?.Invoke(new ProcessLine(isError, line));
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
        }

        try
        {
            process.WaitForExit(3000);
        }
        catch (Exception ex) when (ex is InvalidOperationException or SystemException)
        {
        }
    }
}
