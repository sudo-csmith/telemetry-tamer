using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;
using TelemetryTamer.Core;
using TelemetryTamer.Interop;

namespace TelemetryTamer.Platform;

/// <summary>
/// The part that runs with administrator rights. The tray process starts a second copy of the
/// program through a UAC prompt and tells it which checks to fix or undo.
///
/// It deliberately accepts very little: check ids from the built-in catalog and positions in each
/// check's own list of possible operations. It cannot be told to write an arbitrary registry
/// value, so nothing running unelevated can use it to do more than apply or undo these fixes.
/// </summary>
internal static unsafe class ElevatedHelper
{
    private const string AdminRoot = @"SOFTWARE\TelemetryTamer";
    private const string ResultsKey = AdminRoot + @"\LastRun\";

    public const int ExitOk = 0;
    public const int ExitPartial = 1;
    public const int ExitNotElevated = 5;
    public const int ExitBadArguments = 87;

    // ---- Elevated side -----------------------------------------------------------------------

    public static int Apply(CommandLine options)
    {
        if (!Identity.IsElevated) return ExitNotElevated;
        if (!Identity.IsValidSid(options.Sid)) return ExitBadArguments;

        var errors = new List<string>();
        int applied = 0;
        try
        {
            using var system = new WindowsSystem(options.Sid);
            var executor = new FixExecutor(system, system, RegistryBackupStore.ForAdmin(options.Sid, writable: true), adminScope: true);

            foreach (string part in options.Spec.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0 || Catalog.Find(part[..colon]) is not { } check)
                {
                    errors.Add("Unknown check in request.");
                    continue;
                }

                IReadOnlyList<FixOp> possible = check.PossibleFixes();
                var ops = new List<FixOp>();
                foreach (string indexText in part[(colon + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < possible.Count)
                    {
                        ops.Add(possible[index]);
                    }
                    else
                    {
                        errors.Add(check.Title + ": invalid operation in request.");
                    }
                }

                FixOutcome outcome = executor.Apply(check, ops);
                applied += outcome.Applied;
                errors.AddRange(outcome.Errors);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or SecurityException or UnauthorizedAccessException or IOException)
        {
            errors.Add(ex.Message);
        }

        WriteResults(options.Sid, options.Token, applied, errors);
        return errors.Count == 0 ? ExitOk : ExitPartial;
    }

    public static int Revert(CommandLine options)
    {
        if (!Identity.IsElevated) return ExitNotElevated;
        if (!Identity.IsValidSid(options.Sid)) return ExitBadArguments;

        var errors = new List<string>();
        int applied = 0;
        try
        {
            using var system = new WindowsSystem(options.Sid);
            var executor = new FixExecutor(system, system, RegistryBackupStore.ForAdmin(options.Sid, writable: true), adminScope: true);

            foreach (string id in options.Spec.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                if (Catalog.Find(id) is not { } check)
                {
                    errors.Add("Unknown check in request.");
                    continue;
                }

                FixOutcome outcome = executor.Revert(check);
                applied += outcome.Applied;
                errors.AddRange(outcome.Errors);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or SecurityException or UnauthorizedAccessException or IOException)
        {
            errors.Add(ex.Message);
        }

        WriteResults(options.Sid, options.Token, applied, errors);
        return errors.Count == 0 ? ExitOk : ExitPartial;
    }

    /// <summary>
    /// Removes this account's undo data and results from HKLM, for uninstalling. It takes only a
    /// SID and touches nothing outside Telemetry Tamer's own key.
    /// </summary>
    public static int Purge(CommandLine options)
    {
        if (!Identity.IsElevated) return ExitNotElevated;
        if (!Identity.IsValidSid(options.Sid)) return ExitBadArguments;
        return PurgeAdminData(options.Sid) ? ExitOk : ExitPartial;
    }

    /// <summary>True when undo data or results of administrator changes exist for this account.</summary>
    public static bool HasAdminData(string sid)
    {
        try
        {
            using RegistryKey? undo = Registry.LocalMachine.OpenSubKey(AdminRoot + @"\Undo\" + sid);
            using RegistryKey? results = Registry.LocalMachine.OpenSubKey(ResultsKey + sid);
            return undo is not null || results is not null;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>Deletes this account's keys, then the parent keys if nothing else is left in them.</summary>
    public static bool PurgeAdminData(string sid)
    {
        if (!Identity.IsValidSid(sid)) return false;
        try
        {
            using (RegistryKey? root = Registry.LocalMachine.OpenSubKey(AdminRoot, writable: true))
            {
                if (root is null) return true;
                foreach (string part in new[] { "Undo", "LastRun" })
                {
                    bool empty;
                    using (RegistryKey? key = root.OpenSubKey(part, writable: true))
                    {
                        if (key is null) continue;
                        key.DeleteSubKeyTree(sid, throwOnMissingSubKey: false);
                        empty = key.SubKeyCount == 0 && key.ValueCount == 0;
                    }
                    if (empty) root.DeleteSubKey(part, throwOnMissingSubKey: false);
                }
                if (root.SubKeyCount > 0 || root.ValueCount > 0) return true;
            }
            Registry.LocalMachine.DeleteSubKey(AdminRoot, throwOnMissingSubKey: false);
            return true;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static void WriteResults(string sid, string token, int applied, List<string> errors)
    {
        try
        {
            using RegistryKey key = Registry.LocalMachine.CreateSubKey(ResultsKey + sid, writable: true);
            key.SetValue("Token", token, RegistryValueKind.String);
            key.SetValue("Applied", applied, RegistryValueKind.DWord);
            key.SetValue("Errors", errors.ToArray(), RegistryValueKind.MultiString);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // The caller rescans anyway and sees what actually changed.
        }
    }

    // ---- Tray side ---------------------------------------------------------------------------

    public sealed record HelperResult(bool Started, bool Cancelled, int Applied, IReadOnlyList<string> Errors);

    /// <summary>Builds the request for the operations that need administrator rights.</summary>
    public static string BuildApplySpec(IEnumerable<FixPlan> plans)
    {
        var sb = new StringBuilder();
        foreach (FixPlan plan in plans)
        {
            IReadOnlyList<FixOp> possible = plan.Check.PossibleFixes();
            var indexes = new List<int>();
            foreach (FixOp op in plan.Ops)
            {
                if (!op.NeedsAdmin) continue;
                for (int i = 0; i < possible.Count; i++)
                {
                    if (possible[i].Equals(op))
                    {
                        indexes.Add(i);
                        break;
                    }
                }
            }

            if (indexes.Count == 0) continue;
            if (sb.Length > 0) sb.Append(';');
            sb.Append(plan.Check.Id).Append(':').AppendJoin(',', indexes);
        }
        return sb.ToString();
    }

    public static HelperResult RunApply(nint owner, string spec) => RunElevated(owner, "--apply", spec);

    public static HelperResult RunRevert(nint owner, IEnumerable<string> checkIds) =>
        RunElevated(owner, "--revert", string.Join(';', checkIds));

    /// <summary>Removes this account's undo data for administrator changes; asks for approval.</summary>
    public static HelperResult RunPurge(nint owner) => RunElevated(owner, "--purge", "data", readResults: false);

    /// <summary>
    /// Starts this program again through the UAC prompt and waits for it. The window stays
    /// responsive while waiting because the wait pumps messages.
    /// </summary>
    private static HelperResult RunElevated(nint owner, string verbArgument, string spec, bool readResults = true)
    {
        string? exe = Environment.ProcessPath;
        if (exe is null || spec.Length == 0) return new HelperResult(false, false, 0, ["Nothing to do."]);

        string sid = Identity.UserSid;
        // A fresh token per request tells this run's results apart from an earlier run's.
        string token = Guid.NewGuid().ToString("N");
        string parameters = verbArgument + " \"" + spec + "\" --sid " + sid + " --token " + token;

        nint process;
        fixed (char* verb = "runas")
        fixed (char* file = exe)
        fixed (char* args = parameters)
        {
            var info = new Native.SHELLEXECUTEINFOW
            {
                Size = (uint)sizeof(Native.SHELLEXECUTEINFOW),
                Mask = Native.SEE_MASK_NOCLOSEPROCESS | Native.SEE_MASK_NOASYNC | Native.SEE_MASK_FLAG_NO_UI,
                Hwnd = owner,
                Verb = verb,
                File = file,
                Parameters = args,
                Show = Native.SW_HIDE,
            };

            if (!Native.ShellExecuteExW(&info))
            {
                int error = Marshal.GetLastPInvokeError();
                bool cancelled = error == Native.ERROR_CANCELLED;
                return new HelperResult(false, cancelled, 0, cancelled ? [] : ["Windows could not start the administrator step (error " + error.ToString(CultureInfo.InvariantCulture) + ")."]);
            }
            process = info.Process;
        }

        if (process == 0) return new HelperResult(false, false, 0, ["The administrator step did not start."]);

        try
        {
            WaitPumping(process, timeoutMs: 120_000);
            Native.GetExitCodeProcess(process, out uint exitCode);
            if (!readResults)
            {
                return new HelperResult(true, false, exitCode == ExitOk ? 1 : 0,
                    exitCode == ExitOk ? [] : ["The administrator step did not finish (code " + exitCode.ToString(CultureInfo.InvariantCulture) + ")."]);
            }
            (int applied, IReadOnlyList<string> errors) = ReadResults(sid, token);
            if (exitCode == ExitNotElevated) errors = ["The administrator step did not get administrator rights."];
            else if (exitCode == ExitBadArguments) errors = ["The administrator step rejected the request."];
            return new HelperResult(true, false, applied, errors);
        }
        finally
        {
            Native.CloseHandle(process);
        }
    }

    private static void WaitPumping(nint handle, uint timeoutMs)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            long remaining = deadline - Environment.TickCount64;
            if (remaining <= 0) return;

            uint r = Native.MsgWaitForMultipleObjectsEx(1, &handle, (uint)remaining, Native.QS_ALLINPUT, Native.MWMO_INPUTAVAILABLE);
            if (r == Native.WAIT_OBJECT_0 || r == Native.WAIT_FAILED) return;

            Native.MSG msg;
            while (Native.PeekMessageW(&msg, 0, 0, 0, Native.PM_REMOVE))
            {
                if (msg.Message == Native.WM_QUIT)
                {
                    Native.PostQuitMessage((int)msg.WParam);
                    return;
                }
                Native.TranslateMessage(&msg);
                Native.DispatchMessageW(&msg);
            }
        }
    }

    private static (int Applied, IReadOnlyList<string> Errors) ReadResults(string sid, string token)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(ResultsKey + sid);
            if (key is null || key.GetValue("Token") as string != token)
            {
                return (0, ["The administrator step did not report back. Scan again to see what changed."]);
            }
            int applied = key.GetValue("Applied") is int n ? n : 0;
            string[] errors = key.GetValue("Errors") as string[] ?? [];
            return (applied, errors.Where(e => e.Length > 0).ToArray());
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return (0, []);
        }
    }
}
