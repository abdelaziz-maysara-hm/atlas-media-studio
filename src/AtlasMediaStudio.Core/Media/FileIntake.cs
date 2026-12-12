namespace AtlasMediaStudio.Core.Media;

public static class FileIntake
{
    public static IReadOnlyList<IntakeItem> Collect(IEnumerable<string> paths, IReadOnlySet<string> extensions)
    {
        var results = new List<IntakeItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var path = raw.Trim().Trim('"');
            if (Directory.Exists(path))
            {
                IEnumerable<string> files;
                try
                {
                    files = Directory.EnumerateFiles(path).OrderBy(file => file, StringComparer.OrdinalIgnoreCase);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    results.Add(new IntakeItem(path, false, ex.Message));
                    continue;
                }

                foreach (var file in files)
                {
                    AddFile(file);
                }

                continue;
            }

            AddFile(path);
        }

        return results;

        void AddFile(string file)
        {
            string full;
            try
            {
                full = Path.GetFullPath(file);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                results.Add(new IntakeItem(file, false, "The path is not valid."));
                return;
            }

            if (!seen.Add(full))
            {
                return;
            }

            if (!File.Exists(full))
            {
                results.Add(new IntakeItem(full, false, "File not found."));
                return;
            }

            if (!extensions.Contains(Path.GetExtension(full)))
            {
                results.Add(new IntakeItem(full, false, "Unsupported file type."));
                return;
            }

            results.Add(new IntakeItem(full, true, null));
        }
    }
}
