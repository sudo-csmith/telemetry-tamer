using System.Security;
using System.Text;
using Microsoft.Win32;

namespace TelemetryTamer.Platform;

/// <summary>
/// <c>--remove-data</c>: removes everything Telemetry Tamer itself stores, for uninstalling or for
/// a portable copy. That is its settings, last results and undo data, its log, and its
/// start-with-Windows entry. Undo data for changes made with administrator rights is removed through
/// one UAC prompt, and only when there is some. Settings the app fixed are not touched, so the fixes
/// stay in place. With <c>--dry-run</c> it only lists what it would remove.
/// </summary>
internal static class DataRemoval
{
    public const int ExitOk = 0;
    public const int ExitSomethingLeft = 3;

    public static int Run(CommandLine options)
    {
        bool dryRun = options.DryRun;
        var report = new StringBuilder();
        report.AppendLine(dryRun ? "Telemetry Tamer would remove:" : "Telemetry Tamer removed:");
        bool left = false;

        // A running copy writes its settings back when it exits, so it has to be closed first.
        if (!dryRun && Guard.Stop() != 0)
        {
            ConsoleOutput.Write("Telemetry Tamer is still running and could not be closed. Nothing was removed." + Environment.NewLine);
            return ExitSomethingLeft;
        }

        left |= !Step(report, dryRun, @"its start-with-Windows entry (HKCU\Software\Microsoft\Windows\CurrentVersion\Run)",
            Autostart.HasEntry(), Autostart.RemoveEntry);

        string sid = Identity.UserSid;
        if (!ElevatedHelper.HasAdminData(sid))
        {
            report.AppendLine(@"  (no undo data for administrator changes)");
        }
        else if (dryRun)
        {
            report.AppendLine(@"  undo data for administrator changes (HKLM\SOFTWARE\TelemetryTamer, your account only; asks for administrator approval)");
        }
        else
        {
            if (Identity.IsElevated) ElevatedHelper.PurgeAdminData(sid);
            else ElevatedHelper.RunPurge(0);

            if (ElevatedHelper.HasAdminData(sid))
            {
                left = true;
                report.AppendLine(@"  NOT removed: undo data for administrator changes (HKLM\SOFTWARE\TelemetryTamer), because administrator approval was not given");
            }
            else
            {
                report.AppendLine(@"  undo data for administrator changes (HKLM\SOFTWARE\TelemetryTamer, your account only)");
            }
        }

        left |= !Step(report, dryRun, @"its settings, last results and undo data (HKCU\" + AppSettings.RootKey + ")",
            KeyExists(AppSettings.RootKey), () => Registry.CurrentUser.DeleteSubKeyTree(AppSettings.RootKey, throwOnMissingSubKey: false));

        // Last, because nothing may write to the log after this.
        left |= !Step(report, dryRun, "its log (" + Log.Folder + ")",
            Directory.Exists(Log.Folder), () => Directory.Delete(Log.Folder, recursive: true));

        report.AppendLine("Settings that Telemetry Tamer fixed are not changed; the fixes stay in place.");
        ConsoleOutput.Write(report.ToString());
        return left ? ExitSomethingLeft : ExitOk;
    }

    /// <summary>Removes one thing and notes it. Returns false when it exists and could not be removed.</summary>
    private static bool Step(StringBuilder report, bool dryRun, string what, bool exists, Action remove)
    {
        if (!exists)
        {
            report.Append("  (not present) ").AppendLine(what);
            return true;
        }
        if (!dryRun)
        {
            try
            {
                remove();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                report.Append("  NOT removed (").Append(ex.GetType().Name).Append("): ").AppendLine(what);
                return false;
            }
        }
        report.Append("  ").AppendLine(what);
        return true;
    }

    private static bool KeyExists(string path)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(path);
            return key is not null;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
