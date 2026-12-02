using System.Globalization;
using System.Runtime.InteropServices;
using TelemetryTamer.Interop;
using TelemetryTamer.Platform;
using TelemetryTamer.UI;

namespace TelemetryTamer;

/// <summary>
/// Keeps the tray application running. The copy that Windows or the user starts does not show the
/// icon itself: it starts a second copy that does (<c>--worker</c>) and then sleeps on that
/// process's handle. If the worker ends in any way other than a clean exit, it is started again.
///
/// Windows can do this for a crashed program, but only through Windows Error Reporting, and that
/// is one of the settings this program can switch off. A monitor that silently stops is
/// worse than none, so it does not depend on it.
///
/// The guard does nothing while it waits: no timer, no window, no polling.
/// </summary>
internal static unsafe class Guard
{
    private const string GuardMutex = @"Local\TelemetryTamer.Guard";

    /// <summary>A worker that ends sooner than this after starting counts as a failed start.</summary>
    private const long FailedStartMs = 60_000;

    /// <summary>After this many failed starts in a row something is really wrong; stop trying.</summary>
    private const int MaxFailedStarts = 3;

    private const uint RestartDelayMs = 2000;

    public static int Run(CommandLine options)
    {
        if (Exists(App.MutexName))
        {
            if (!options.Background) ShowRunningInstance(waitMs: 0);
            return 0;
        }

        nint guard = Native.CreateMutexW(0, false, GuardMutex);
        bool alreadyGuarded = guard != 0 && Marshal.GetLastPInvokeError() == Native.ERROR_ALREADY_EXISTS;
        if (alreadyGuarded)
        {
            // Another copy is starting (or restarting) the worker at this moment.
            Native.CloseHandle(guard);
            if (!options.Background) ShowRunningInstance(waitMs: 5000);
            return 0;
        }

        try
        {
            return Supervise(options.Background);
        }
        finally
        {
            if (guard != 0) Native.CloseHandle(guard);
        }
    }

    /// <summary>For <c>--exit</c>: asks the running instance to close and waits until it has.</summary>
    public static int Stop()
    {
        nint host = Native.FindWindowW(App.HostClass, null);
        if (host != 0) Native.PostMessageW(host, Native.WM_CLOSE, 0, 0);

        long deadline = Environment.TickCount64 + 5000;
        while (Exists(App.MutexName) || Exists(GuardMutex))
        {
            if (Environment.TickCount64 > deadline) return 1;
            Native.Sleep(50);
        }
        return 0;
    }

    private static int Supervise(bool background)
    {
        if (Environment.ProcessPath is not { } exe) return 1;

        int failedStarts = 0;
        while (true)
        {
            long started = Environment.TickCount64;
            nint worker = StartWorker(exe, background);
            if (worker == 0)
            {
                Log.Write("Could not start (error " + Marshal.GetLastPInvokeError().ToString(CultureInfo.InvariantCulture) + ").");
                return 1;
            }

            // Nothing to do until it ends; hand the memory back while waiting.
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), -1, -1);

            WaitFor(worker);
            if (!Native.GetExitCodeProcess(worker, out uint exitCode)) exitCode = 0;
            Native.CloseHandle(worker);

            // A clean exit is the user's Exit command, or Windows signing out.
            if (exitCode == 0 || SessionEnding()) return 0;

            string code = "0x" + exitCode.ToString("X8", CultureInfo.InvariantCulture);
            failedStarts = Environment.TickCount64 - started < FailedStartMs ? failedStarts + 1 : 0;
            if (failedStarts >= MaxFailedStarts)
            {
                Log.Write("Stopped unexpectedly " + MaxFailedStarts.ToString(CultureInfo.InvariantCulture) + " times in a row (last code " + code + "). Not restarting again.");
                Dialogs.Warning(0, Program.AppName + " has stopped",
                    "It stopped unexpectedly " + MaxFailedStarts.ToString(CultureInfo.InvariantCulture) + " times in a row and was not started again, so your settings are not being watched.\n\n" +
                    "Start it from the Start menu to try again. The log has the details:\n" + Log.FilePath);
                return 1;
            }

            Log.Write("Stopped unexpectedly (code " + code + "). Restarting.");
            Native.Sleep(RestartDelayMs);
            if (SessionEnding()) return 0;

            // Come back quietly: the icon returns, the window does not pop up.
            background = true;
        }
    }

    private static nint StartWorker(string exe, bool background)
    {
        string commandLine = "\"" + exe + "\" --worker" + (background ? " --tray" : "");
        char[] buffer = (commandLine + '\0').ToCharArray();

        var startup = new Native.STARTUPINFOW { Cb = (uint)sizeof(Native.STARTUPINFOW) };
        Native.PROCESS_INFORMATION info;
        fixed (char* application = exe)
        fixed (char* arguments = buffer)
        {
            if (!Native.CreateProcessW(application, arguments, 0, 0, false, 0, 0, null, &startup, &info)) return 0;
        }

        Native.CloseHandle(info.Thread);
        return info.Process;
    }

    /// <summary>
    /// Waits for the process to end. Messages are drained as they arrive so that nothing that was
    /// created on this thread behind our back can make the process look hung.
    /// </summary>
    private static void WaitFor(nint process)
    {
        while (true)
        {
            uint r = Native.MsgWaitForMultipleObjectsEx(1, &process, Native.INFINITE, Native.QS_ALLINPUT, Native.MWMO_INPUTAVAILABLE);
            if (r != Native.WAIT_OBJECT_0 + 1) return;

            Native.MSG msg;
            while (Native.PeekMessageW(&msg, 0, 0, 0, Native.PM_REMOVE))
            {
                if (msg.Message == Native.WM_QUIT) continue;
                Native.TranslateMessage(&msg);
                Native.DispatchMessageW(&msg);
            }
        }
    }

    private static bool SessionEnding() => Native.GetSystemMetrics(Native.SM_SHUTTINGDOWN) != 0;

    private static bool Exists(string mutexName)
    {
        nint handle = Native.OpenMutexW(Native.SYNCHRONIZE, false, mutexName);
        if (handle == 0) return false;
        Native.CloseHandle(handle);
        return true;
    }

    private static void ShowRunningInstance(uint waitMs)
    {
        uint show = Native.RegisterWindowMessageW(App.ShowMessageName);
        long deadline = Environment.TickCount64 + waitMs;
        while (true)
        {
            nint host = Native.FindWindowW(App.HostClass, null);
            if (host != 0)
            {
                Native.AllowSetForegroundWindow(Native.ASFW_ANY);
                Native.PostMessageW(host, show, 0, 0);
                return;
            }
            if (Environment.TickCount64 >= deadline) return;
            Native.Sleep(100);
        }
    }
}
