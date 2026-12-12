using System.Reflection;

namespace AtlasMediaStudio.Core;

public static class AppInfo
{
    public const string ProductName = "Atlas Media Studio";
    public const string Site = "netsecatlas.com";

    public static string Version { get; } = ReadVersion();

    public static string VersionLine => ProductName + " " + Version;

    private static string ReadVersion()
    {
        var assembly = typeof(AppInfo).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var raw = string.IsNullOrWhiteSpace(informational)
            ? assembly.GetName().Version?.ToString(3) ?? "1.0.0"
            : informational;
        var plus = raw.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? raw[..plus] : raw;
    }
}
