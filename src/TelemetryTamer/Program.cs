using System.Text;
using TelemetryTamer.Core;
using TelemetryTamer.Interop;
using TelemetryTamer.Platform;

namespace TelemetryTamer;

internal static class Program
{
    public const string AppName = "Telemetry Tamer";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Log.Error("Unhandled", ex);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        var options = CommandLine.Parse(args);

        // These need nothing from the rest of the program.
        switch (options.Mode)
        {
            case Mode.Help: return Commands.Help();
            case Mode.Exit: return Guard.Stop();
            case Mode.Tray when !options.Worker: return Guard.Run(options);
        }

        // Task Scheduler and the shell are COM. The UI thread is single-threaded apartment.
        int hr = Native.CoInitializeEx(0, Native.COINIT_APARTMENTTHREADED | Native.COINIT_DISABLE_OLE1DDE);
        bool comInitialized = hr >= 0;
        try
        {
            return options.Mode switch
            {
                Mode.Report => Commands.Report(options),
                Mode.Apply => ElevatedHelper.Apply(options),
                Mode.Revert => ElevatedHelper.Revert(options),
                Mode.Purge => ElevatedHelper.Purge(options),
                Mode.RemoveData => DataRemoval.Run(options),
                _ => App.Start(options),
            };
        }
        finally
        {
            if (comInitialized) Native.CoUninitialize();
        }
    }
}

internal enum Mode { Tray, Report, Apply, Revert, Purge, RemoveData, Exit, Help }

internal sealed class CommandLine
{
    public Mode Mode { get; private set; } = Mode.Tray;

    /// <summary>Started by Windows at sign-in: stay in the tray, do not open the window.</summary>
    public bool Background { get; private set; }

    /// <summary>Started by the guard: this copy is the one that shows the icon and does the work.</summary>
    public bool Worker { get; private set; }

    public string? OutputPath { get; private set; }
    public string Format { get; private set; } = "";
    public Tier? Profile { get; private set; }
    public bool All { get; private set; }

    /// <summary>For --remove-data: only list what would be removed.</summary>
    public bool DryRun { get; private set; }

    /// <summary>For the elevated helper: what to do, and for which user.</summary>
    public string Spec { get; private set; } = "";
    public string Sid { get; private set; } = "";
    public string Token { get; private set; } = "";

    public static CommandLine Parse(string[] args)
    {
        var o = new CommandLine();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].ToLowerInvariant();
            string? Next() => i + 1 < args.Length ? args[++i] : null;

            switch (a)
            {
                case "--tray" or "--background" or "/tray":
                    o.Background = true;
                    break;
                case "--worker":
                    o.Worker = true;
                    break;
                case "--exit" or "--quit":
                    o.Mode = Mode.Exit;
                    break;
                case "--report" or "--scan":
                    o.Mode = Mode.Report;
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) o.OutputPath = args[++i];
                    break;
                case "--format":
                    o.Format = (Next() ?? "").ToLowerInvariant();
                    break;
                case "--profile":
                    if (TierInfo.TryParse(Next(), out Tier tier)) o.Profile = tier;
                    break;
                case "--all":
                    o.All = true;
                    break;
                case "--apply":
                    o.Mode = Mode.Apply;
                    o.Spec = Next() ?? "";
                    break;
                case "--revert":
                    o.Mode = Mode.Revert;
                    o.Spec = Next() ?? "";
                    break;
                case "--purge":
                    o.Mode = Mode.Purge;
                    break;
                case "--remove-data":
                    o.Mode = Mode.RemoveData;
                    break;
                case "--dry-run":
                    o.DryRun = true;
                    break;
                case "--sid":
                    o.Sid = Next() ?? "";
                    break;
                case "--token":
                    // Echoed back with the results; hex only so it is safe to store.
                    string token = Next() ?? "";
                    if (token.Length <= 64 && token.All(char.IsAsciiHexDigit)) o.Token = token;
                    break;
                case "--help" or "-h" or "/?" or "-?":
                    o.Mode = Mode.Help;
                    break;
            }
        }
        return o;
    }
}

/// <summary>Command-line modes that do not show the tray icon.</summary>
internal static class Commands
{
    public static int Report(CommandLine options)
    {
        AppSettings settings = AppSettings.Load();
        Tier profile = options.Profile ?? settings.Profile;

        ScanResult scan;
        using (var system = new WindowsSystem())
        {
            scan = Scanner.Scan(Catalog.All, system, profile, settings.Ignored, DateTime.UtcNow);
        }

        string format = options.Format;
        if (format.Length == 0 && options.OutputPath is { } p)
        {
            format = Path.GetExtension(p).ToLowerInvariant() switch
            {
                ".json" => "json",
                ".md" => "md",
                _ => "text",
            };
        }

        string content = format switch
        {
            "json" => ReportWriter.ToJson(scan),
            "md" or "markdown" => ReportWriter.ToMarkdown(scan),
            _ => ReportWriter.ToText(scan, options.All),
        };

        if (options.OutputPath is { } path)
        {
            File.WriteAllText(Path.GetFullPath(path), content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        else
        {
            ConsoleOutput.Write(content);
        }

        // Exit code lets scripts act on the result: 0 clean, 2 something needs attention.
        return scan.AttentionCount > 0 ? 2 : 0;
    }

    public static int Help()
    {
        ConsoleOutput.Write(
            Program.AppName + Environment.NewLine +
            Environment.NewLine +
            "  TelemetryTamer.exe                 Start in the notification area and open the window" + Environment.NewLine +
            "  TelemetryTamer.exe --tray          Start in the notification area only" + Environment.NewLine +
            "  TelemetryTamer.exe --exit          Close the running instance" + Environment.NewLine +
            "  TelemetryTamer.exe --report [file] Scan once and write a report (.txt, .md or .json)" + Environment.NewLine +
            "      --profile essential|balanced|max      Profile to score against" + Environment.NewLine +
            "      --format text|md|json                 Report format when writing to the console" + Environment.NewLine +
            "      --all                                 Include settings that are already private" + Environment.NewLine +
            "  TelemetryTamer.exe --remove-data   Remove its settings, undo data, log and startup entry" + Environment.NewLine +
            "      --dry-run                             Only list what would be removed" + Environment.NewLine +
            Environment.NewLine +
            "Exit code of --report: 0 when nothing needs attention, 2 otherwise." + Environment.NewLine +
            "Exit code of --remove-data: 0 when everything was removed, 3 when something was left." + Environment.NewLine);
        return 0;
    }
}

/// <summary>
/// This is a GUI program, so it has no console of its own. Output goes to redirected standard
/// output when there is one, otherwise to the console of the process that started us.
/// </summary>
internal static class ConsoleOutput
{
    public static void Write(string text)
    {
        try
        {
            Stream stdout = Console.OpenStandardOutput();
            if (stdout != Stream.Null)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                stdout.Write(bytes, 0, bytes.Length);
                stdout.Flush();
                return;
            }

            if (Native.AttachConsole(Native.ATTACH_PARENT_PROCESS))
            {
                using var console = new StreamWriter(new FileStream("CONOUT$", FileMode.Open, FileAccess.Write, FileShare.ReadWrite));
                console.WriteLine();
                console.Write(text);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Nowhere to write; the exit code still tells the story.
        }
    }
}
