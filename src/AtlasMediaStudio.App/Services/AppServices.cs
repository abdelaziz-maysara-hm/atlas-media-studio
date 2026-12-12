using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using AtlasMediaStudio.Core.Ffmpeg;
using AtlasMediaStudio.Core.Media;
using Microsoft.Win32;

namespace AtlasMediaStudio.Services;

public interface IUserDialogs
{
    string[]? PickOpenFiles(string title, string filter);
    string? PickFile(string title, string filter);
    string? PickFolder(string title);
    void OpenFolder(string path);
}

public sealed class WindowsDialogs : IUserDialogs
{
    public string[]? PickOpenFiles(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = true, CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileNames : null;
    }

    public string? PickFile(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = false, CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public void OpenFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            throw new DirectoryNotFoundException("The output folder is not available yet.");
        }

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "\"" + path + "\"",
            UseShellExecute = true,
        });
    }
}

public static class ThemeSettings
{
    public static bool LoadDark()
    {
        try
        {
            var path = Path.Combine(FfmpegLocator.AppDataRoot(), "settings.json");
            if (!File.Exists(path))
            {
                return true;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("theme", out var theme)
                ? !string.Equals(theme.GetString(), "light", StringComparison.OrdinalIgnoreCase)
                : true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    public static void Save(bool dark)
    {
        var root = FfmpegLocator.AppDataRoot();
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "settings.json"), dark ? "{\"theme\":\"dark\"}\n" : "{\"theme\":\"light\"}\n");
    }
}

public static class ThemeManager
{
    public static void Apply(bool dark)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        ResourceDictionary? existing = null;
        foreach (var dictionary in merged)
        {
            if (dictionary.Source?.OriginalString.Contains("Colors.", StringComparison.Ordinal) == true)
            {
                existing = dictionary;
            }
        }

        if (existing is not null)
        {
            merged.Remove(existing);
        }

        var source = dark ? "Themes/Colors.Dark.xaml" : "Themes/Colors.Light.xaml";
        merged.Insert(0, new ResourceDictionary { Source = new Uri(source, UriKind.Relative) });
    }
}

public sealed class FfmpegDownloadService
{
    private static readonly HttpClient Http = CreateClient();

    public async Task<FfmpegLocation> DownloadAsync(IProgress<JobUpdate>? progress, CancellationToken cancellationToken)
    {
        Exception? last = null;
        foreach (var url in FfmpegReleaseSources.WindowsZipUrls)
        {
            var zip = Path.Combine(Path.GetTempPath(), "atlas-ffmpeg-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                progress?.Report(new JobUpdate(0, "Downloading the LGPL FFmpeg build from " + url.Host + "…"));
                await DownloadFileAsync(url, zip, progress, cancellationToken).ConfigureAwait(false);
                if (new FileInfo(zip).Length < 1_000_000)
                {
                    throw new InvalidDataException("The download was too small to be an FFmpeg build.");
                }

                progress?.Report(new JobUpdate(92, "Extracting ffmpeg.exe and ffprobe.exe…"));
                var location = FfmpegInstaller.InstallFromZip(zip, FfmpegLocator.DefaultInstallDirectory());
                progress?.Report(new JobUpdate(100, "FFmpeg is ready."));
                return location;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                last = ex;
            }
            finally
            {
                OutputPaths.DeleteQuiet(zip);
            }
        }

        throw new InvalidOperationException(
            "Could not download FFmpeg. Check the connection and try again, or install FFmpeg and add it to PATH.",
            last);
    }

    private static async Task DownloadFileAsync(Uri url, string destination, IProgress<JobUpdate>? progress, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var output = File.Create(destination);
        var buffer = new byte[81920];
        long readTotal = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            readTotal += read;
            if (total is > 0)
            {
                progress?.Report(new JobUpdate(Math.Clamp(readTotal * 90d / total.Value, 0, 90), "Downloading FFmpeg… " + (readTotal * 100 / total.Value) + "%"));
            }
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AtlasMediaStudio/1.0 (+https://netsecatlas.com)");
        return client;
    }
}
