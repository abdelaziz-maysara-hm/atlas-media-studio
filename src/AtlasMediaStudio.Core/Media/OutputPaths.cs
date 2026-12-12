using System.Globalization;

namespace AtlasMediaStudio.Core.Media;

public static class OutputPaths
{
    public const string DefaultFolderName = "AtlasMediaStudio";

    public static string Create(string inputPath, string? outputDirectory, string suffix, string extension)
    {
        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new ArgumentException("Input path is required.", nameof(inputPath));
        }

        if (string.IsNullOrWhiteSpace(extension))
        {
            throw new ArgumentException("Extension is required.", nameof(extension));
        }

        if (!extension.StartsWith('.'))
        {
            extension = "." + extension;
        }

        var fullInput = Path.GetFullPath(inputPath);
        var directory = string.IsNullOrWhiteSpace(outputDirectory)
            ? Path.Combine(Path.GetDirectoryName(fullInput) ?? Environment.CurrentDirectory, DefaultFolderName)
            : outputDirectory;
        Directory.CreateDirectory(directory);

        var name = Path.GetFileNameWithoutExtension(fullInput);
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "media";
        }

        var stem = string.IsNullOrEmpty(suffix) ? name : name + suffix;
        for (var i = 0; i < 10000; i++)
        {
            var file = i == 0 ? stem + extension : $"{stem}-{i + 1}{extension}";
            var candidate = Path.GetFullPath(Path.Combine(directory, file));
            if (string.Equals(candidate, fullInput, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException("Could not find a free file name in " + directory);
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        double value = bytes;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes} B")
            : string.Create(CultureInfo.InvariantCulture, $"{value:0.##} {units[unit]}");
    }

    public static string SavedMessage(string outputPath)
    {
        var name = Path.GetFileName(outputPath);
        if (!File.Exists(outputPath))
        {
            return "Saved " + name;
        }

        return $"Saved {name} ({FormatBytes(new FileInfo(outputPath).Length)})";
    }

    public static void DeleteQuiet(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            else if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
