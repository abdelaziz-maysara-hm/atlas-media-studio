using System.IO;
using System.Runtime.InteropServices;
using AtlasMediaStudio.Core;
using AtlasMediaStudio.Core.SelfTest;

namespace AtlasMediaStudio;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (!Cli.IsHeadless(args))
        {
            var app = new App();
            app.InitializeComponent();
            app.Run();
            return 0;
        }

        ConsoleAttach.TryAttach();
        return Cli.Run(args);
    }
}

internal static class Cli
{
    public static bool IsHeadless(string[] args) =>
        args.Any(arg => Is(arg, "--version", "-v", "-V", "--self-test", "--help", "-h", "/?"));

    public static int Run(string[] args)
    {
        if (args.Any(arg => Is(arg, "--version", "-v", "-V")))
        {
            Console.WriteLine(AppInfo.VersionLine);
            return 0;
        }

        if (args.Any(arg => Is(arg, "--help", "-h", "/?")))
        {
            Console.WriteLine(AppInfo.VersionLine);
            Console.WriteLine("Usage:");
            Console.WriteLine("  AtlasMediaStudio.exe            Open the studio");
            Console.WriteLine("  AtlasMediaStudio.exe --version  Print the version and exit");
            Console.WriteLine("  AtlasMediaStudio.exe --self-test  Run the headless logic check and exit");
            return 0;
        }

        return ProductSelfTest.Run(Console.Out);
    }

    private static bool Is(string value, params string[] names) =>
        names.Any(name => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
}

internal static class ConsoleAttach
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    public static void TryAttach()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            if (!AttachConsole(AttachParentProcess))
            {
                return;
            }

            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
        }
        catch (IOException)
        {
        }
    }
}
