using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using TelemetryTamer.Core;
using TelemetryTamer.Interop;

namespace TelemetryTamer.Platform;

/// <summary>
/// Asks Windows to signal one event when any registry key the catalog reads is changed. There is
/// no polling: between changes this costs nothing. Notifications are one-shot, so after a signal
/// everything is closed and registered again, which also picks up keys that have appeared since.
/// </summary>
internal sealed class RegistryWatcher : IDisposable
{
    private readonly nint _event;
    private readonly List<RegistryKey> _keys = [];
    private readonly (RegHive Hive, RegView View, string Key)[] _targets;

    public RegistryWatcher(IEnumerable<RegPath> values)
    {
        _event = Native.CreateEventW(0, manualReset: false, initialState: false, null);
        _targets = values
            .Select(v => (v.Hive, v.View, v.Key))
            .Distinct()
            .ToArray();
    }

    /// <summary>Auto-reset event that is signalled when a watched key changes.</summary>
    public nint Event => _event;

    public int WatchCount => _keys.Count;

    public void Arm()
    {
        Close();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach ((RegHive hive, RegView view, string keyPath) in _targets)
        {
            RegistryKey root = hive == RegHive.CurrentUser
                ? Registry.CurrentUser
                : RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view == RegView.Wow32 ? RegistryView.Registry32 : RegistryView.Registry64);

            // Watch the key itself for value changes; if it does not exist yet, watch the nearest
            // existing ancestor for new subkeys so we notice when it is created.
            string path = keyPath;
            bool exact = true;
            while (true)
            {
                RegistryKey? key = null;
                try
                {
                    key = root.OpenSubKey(path, writable: false);
                }
                catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
                {
                    // Cannot open: nothing to watch at this level.
                }

                if (key is not null)
                {
                    string id = hive + "|" + view + "|" + path + "|" + exact;
                    if (seen.Add(id))
                    {
                        uint filter = exact
                            ? Native.REG_NOTIFY_CHANGE_LAST_SET | Native.REG_NOTIFY_CHANGE_NAME
                            : Native.REG_NOTIFY_CHANGE_NAME;
                        int status = Native.RegNotifyChangeKeyValue(key.Handle, watchSubtree: false,
                            filter | Native.REG_NOTIFY_THREAD_AGNOSTIC, _event, asynchronous: true);
                        if (status == 0) _keys.Add(key);
                        else key.Dispose();
                    }
                    else
                    {
                        key.Dispose();
                    }
                    break;
                }

                int slash = path.LastIndexOf('\\');
                if (slash <= 0) break;
                path = path[..slash];
                exact = false;
            }

            if (hive == RegHive.LocalMachine) root.Dispose();
        }
    }

    private void Close()
    {
        foreach (RegistryKey key in _keys) key.Dispose();
        _keys.Clear();
    }

    public void Dispose()
    {
        Close();
        Native.CloseHandle(_event);
    }
}

/// <summary>
/// Subscribes to "installation successful" events from the Windows Update client. Windows
/// signals an event handle when one is logged; nothing runs in between.
/// </summary>
internal sealed unsafe class UpdateWatcher : IDisposable
{
    private const string Query = "*[System[Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and (EventID=19)]]";

    private readonly nint _event;
    private nint _subscription;

    public UpdateWatcher()
    {
        _event = Native.CreateEventW(0, manualReset: true, initialState: false, null);
        _subscription = Native.EvtSubscribe(0, _event, "System", Query, 0, 0, 0, Native.EvtSubscribeToFutureEvents);
        if (_subscription == 0)
        {
            Log.Write("Could not subscribe to Windows Update events (error " + Marshal.GetLastPInvokeError() + "). Scheduled and start-up scans still run.");
        }
    }

    /// <summary>Manual-reset event; call <see cref="Drain"/> when it is signalled.</summary>
    public nint Event => _event;

    public bool Active => _subscription != 0;

    /// <summary>
    /// Reads the pending events and returns the title of the last update worth rescanning for,
    /// or null when only definition and Store app updates were installed.
    /// </summary>
    public string? Drain()
    {
        string? relevant = null;
        if (_subscription != 0)
        {
            nint* handles = stackalloc nint[8];
            while (Native.EvtNext(_subscription, 8, handles, 0, 0, out uint returned) && returned > 0)
            {
                for (uint i = 0; i < returned; i++)
                {
                    string xml = Render(handles[i]);
                    Native.EvtClose(handles[i]);
                    if (UpdateEventFilter.Classify(xml) is { } title) relevant = title;
                }
            }
        }
        Native.ResetEvent(_event);
        return relevant;
    }

    private static string Render(nint eventHandle)
    {
        Native.EvtRender(0, eventHandle, Native.EvtRenderEventXml, 0, null, out uint needed, out _);
        if (needed == 0 || needed > 1024 * 1024) return "";
        char[] buffer = new char[(needed / 2) + 1];
        fixed (char* p = buffer)
        {
            if (!Native.EvtRender(0, eventHandle, Native.EvtRenderEventXml, (uint)(buffer.Length * 2), p, out uint used, out _)) return "";
            return new string(p, 0, (int)Math.Min(used / 2, (uint)buffer.Length)).TrimEnd('\0');
        }
    }

    public void Dispose()
    {
        if (_subscription != 0) Native.EvtClose(_subscription);
        _subscription = 0;
        Native.CloseHandle(_event);
    }
}

/// <summary>"Start with Windows" through the per-user Run key. No service, no scheduled task.</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "TelemetryTamer";

    private static string Command => "\"" + Environment.ProcessPath + "\" --tray";

    /// <summary>True when registered for this executable and not switched off in Settings > Apps > Startup.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(ValueName) is not string command) return false;
            if (!command.Equals(Command, StringComparison.OrdinalIgnoreCase)) return false;

            // Windows records a user's "off" switch here: the first byte is odd when disabled.
            using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            if (approved?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) != 0) return false;
            return true;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>True when there is an entry of ours, wherever it points, or a record that it was switched off.</summary>
    public static bool HasEntry()
    {
        try
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey);
            using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return run?.GetValue(ValueName) is not null || approved?.GetValue(ValueName) is not null;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>Removes the entry and Windows' record of whether it was switched off, for uninstalling.</summary>
    public static void RemoveEntry()
    {
        using (RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
        {
            run?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    public static void Set(bool enabled)
    {
        try
        {
            using RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                run.SetValue(ValueName, Command, RegistryValueKind.String);
                using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
                approved?.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            else
            {
                run.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Write("Could not change the start-up setting: " + ex.GetType().Name);
        }
    }
}
