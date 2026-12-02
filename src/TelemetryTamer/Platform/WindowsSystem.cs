using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using TelemetryTamer.Core;
using TelemetryTamer.Interop;

namespace TelemetryTamer.Platform;

/// <summary>
/// The real machine. Reading never changes anything; writing is only ever driven by the
/// catalog through <see cref="FixExecutor"/>.
///
/// When constructed with a user SID (the elevated helper), "current user" means that user's
/// hive under HKEY_USERS, so that approving the UAC prompt with a different administrator
/// account still changes the settings of the person who asked.
/// </summary>
internal sealed unsafe class WindowsSystem : ISystemReader, ISystemWriter, IDisposable
{
    private readonly RegistryKey _machine64;
    private RegistryKey? _machine32;
    private readonly RegistryKey _user;
    private readonly bool _ownsUser;
    private readonly bool _mappedUser;
    private TaskScheduler? _tasks;
    private OsInfo? _os;

    public WindowsSystem(string? userSid = null)
    {
        _mappedUser = userSid is not null;
        _machine64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        if (userSid is null)
        {
            _user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            _ownsUser = true;
        }
        else
        {
            using RegistryKey users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
            _user = users.OpenSubKey(userSid, writable: true)
                ?? throw new InvalidOperationException("The registry hive of the requesting user is not loaded.");
            _ownsUser = true;
        }
    }

    // ---- ISystemReader -----------------------------------------------------------------------

    public OsInfo Os => _os ??= ReadOsInfo();

    private OsInfo ReadOsInfo()
    {
        try
        {
            using RegistryKey? key = _machine64.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is null) return OsInfo.Unknown;

            _ = int.TryParse(key.GetValue("CurrentBuildNumber") as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out int build);
            int revision = key.GetValue("UBR") is int ubr ? ubr : 0;
            string display = key.GetValue("DisplayVersion") as string ?? "";
            string edition = key.GetValue("EditionID") as string ?? "";
            string product = key.GetValue("ProductName") as string ?? "Windows";
            return new OsInfo(build, revision, display, edition, product);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return OsInfo.Unknown;
        }
    }

    private RegistryKey BaseKey(RegHive hive, RegView view)
    {
        if (hive == RegHive.CurrentUser) return _user;
        if (view == RegView.Native) return _machine64;
        return _machine32 ??= RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
    }

    public RegRead ReadValue(in RegPath path)
    {
        try
        {
            using RegistryKey? key = BaseKey(path.Hive, path.View).OpenSubKey(path.Key, writable: false);
            if (key is null) return RegRead.Missing;

            object? value = key.GetValue(path.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value is null) return RegRead.Missing;

            return RegRead.Found(Convert(value, key.GetValueKind(path.Name)));
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
        {
            return RegRead.Denied;
        }
        catch (IOException)
        {
            return RegRead.Failed;
        }
    }

    private static RegData Convert(object value, RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.DWord => RegData.Dword(unchecked((uint)(int)value)),
        RegistryValueKind.QWord => RegData.Qword((long)value),
        RegistryValueKind.String => new RegData(RegKind.String, 0, (string)value),
        RegistryValueKind.ExpandString => new RegData(RegKind.ExpandString, 0, (string)value),
        RegistryValueKind.MultiString => new RegData(RegKind.MultiString, 0, string.Join('\0', (string[])value)),
        RegistryValueKind.Binary => new RegData(RegKind.Binary, 0, System.Convert.ToHexString((byte[])value)),
        _ => new RegData(RegKind.Other, 0, ""),
    };

    public bool KeyExists(RegHive hive, string key, RegView view = RegView.Native)
    {
        try
        {
            using RegistryKey? opened = BaseKey(hive, view).OpenSubKey(key, writable: false);
            return opened is not null;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
        {
            return true; // it exists; we just may not look inside
        }
        catch (IOException)
        {
            return false;
        }
    }

    public ServiceInfo QueryService(string name)
    {
        nint manager = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT);
        if (manager == 0) return ServiceInfo.Denied;
        try
        {
            nint service = Native.OpenServiceW(manager, name, Native.SERVICE_QUERY_CONFIG | Native.SERVICE_QUERY_STATUS);
            if (service == 0)
            {
                return Marshal.GetLastPInvokeError() == Native.ERROR_SERVICE_DOES_NOT_EXIST ? ServiceInfo.Missing : ServiceInfo.Denied;
            }

            try
            {
                // QUERY_SERVICE_CONFIGW is at most 8 KB; dwStartType is the second DWORD.
                byte* buffer = stackalloc byte[8192];
                if (!Native.QueryServiceConfigW(service, buffer, 8192, out _))
                {
                    return new ServiceInfo(ReadState.Error, ServiceStart.Unknown, false);
                }
                int start = *(int*)(buffer + 4);
                bool running = Native.QueryServiceStatus(service, out Native.SERVICE_STATUS status)
                               && status.CurrentState != Native.SERVICE_STOPPED;
                ServiceStart startType = start is >= 0 and <= 4 ? (ServiceStart)start : ServiceStart.Unknown;
                return new ServiceInfo(ReadState.Found, startType, running);
            }
            finally
            {
                Native.CloseServiceHandle(service);
            }
        }
        finally
        {
            Native.CloseServiceHandle(manager);
        }
    }

    public TaskInfo QueryTask(string path) => (_tasks ??= new TaskScheduler()).Query(path);

    public bool PathExists(string path)
    {
        string full = Environment.ExpandEnvironmentVariables(path);
        if (full.Contains('%')) return false; // an unknown variable; nothing to find
        try
        {
            return File.Exists(full) || Directory.Exists(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    public FileRead ReadFile(string path, int maxBytes)
    {
        string full = Environment.ExpandEnvironmentVariables(path);
        if (full.Contains('%')) return FileRead.Missing;
        try
        {
            // Other programs keep these files open and rewrite them; share everything.
            using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
            if (stream.Length > maxBytes) return new FileRead(ReadState.Error, null);
            byte[] content = new byte[(int)stream.Length];
            stream.ReadExactly(content);
            return new FileRead(ReadState.Found, content);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return FileRead.Missing;
        }
        catch (UnauthorizedAccessException)
        {
            return new FileRead(ReadState.AccessDenied, null);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
        {
            return new FileRead(ReadState.Error, null);
        }
    }

    // ---- ISystemWriter -----------------------------------------------------------------------

    public void SetValue(in RegPath path, in RegData data)
    {
        using RegistryKey key = BaseKey(path.Hive, path.View).CreateSubKey(path.Key, writable: true)
            ?? throw new UnauthorizedAccessException("The registry key could not be opened for writing.");

        switch (data.Kind)
        {
            case RegKind.Dword:
                key.SetValue(path.Name, unchecked((int)(uint)data.Number), RegistryValueKind.DWord);
                break;
            case RegKind.Qword:
                key.SetValue(path.Name, data.Number, RegistryValueKind.QWord);
                break;
            case RegKind.String:
                key.SetValue(path.Name, data.Text, RegistryValueKind.String);
                break;
            case RegKind.ExpandString:
                key.SetValue(path.Name, data.Text, RegistryValueKind.ExpandString);
                break;
            case RegKind.MultiString:
                key.SetValue(path.Name, data.Text.Length == 0 ? [] : data.Text.Split('\0'), RegistryValueKind.MultiString);
                break;
            case RegKind.Binary:
                key.SetValue(path.Name, System.Convert.FromHexString(data.Text), RegistryValueKind.Binary);
                break;
            default:
                throw new InvalidOperationException("Unsupported registry value type.");
        }

        NotifyIfEnvironment(path);
    }

    public void DeleteValue(in RegPath path)
    {
        using RegistryKey? key = BaseKey(path.Hive, path.View).OpenSubKey(path.Key, writable: true);
        key?.DeleteValue(path.Name, throwOnMissingValue: false);
        NotifyIfEnvironment(path);
    }

    /// <summary>Environment variables only reach newly started programs after this broadcast.</summary>
    private static void NotifyIfEnvironment(in RegPath path)
    {
        bool isEnvironment =
            (path.Hive == RegHive.CurrentUser && path.Key.Equals("Environment", StringComparison.OrdinalIgnoreCase)) ||
            (path.Hive == RegHive.LocalMachine && path.Key.Equals(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", StringComparison.OrdinalIgnoreCase));
        if (!isEnvironment) return;

        fixed (char* text = "Environment")
        {
            Native.SendMessageTimeoutW(Native.HWND_BROADCAST, Native.WM_SETTINGCHANGE, 0, (nint)text, Native.SMTO_ABORTIFHUNG, 1000, out _);
        }
    }

    public void SetServiceStart(string name, ServiceStart start)
    {
        WithService(name, Native.SERVICE_CHANGE_CONFIG, service =>
        {
            if (!Native.ChangeServiceConfigW(service, Native.SERVICE_NO_CHANGE, (uint)start, Native.SERVICE_NO_CHANGE, null, null, 0, null, null, null, null))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        });
    }

    public void StopService(string name)
    {
        WithService(name, Native.SERVICE_STOP, service =>
        {
            if (!Native.ControlService(service, Native.SERVICE_CONTROL_STOP, out _))
            {
                int error = Marshal.GetLastPInvokeError();
                if (error != Native.ERROR_SERVICE_NOT_ACTIVE) throw new Win32Exception(error);
            }
        });
    }

    public void StartService(string name)
    {
        WithService(name, Native.SERVICE_START, service =>
        {
            if (!Native.StartServiceW(service, 0, 0))
            {
                int error = Marshal.GetLastPInvokeError();
                if (error != Native.ERROR_SERVICE_ALREADY_RUNNING) throw new Win32Exception(error);
            }
        });
    }

    private static void WithService(string name, uint access, Action<nint> action)
    {
        nint manager = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT);
        if (manager == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            nint service = Native.OpenServiceW(manager, name, access);
            if (service == 0)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error == Native.ERROR_ACCESS_DENIED) throw new UnauthorizedAccessException("Access to the service was denied.");
                throw new Win32Exception(error);
            }

            try
            {
                action(service);
            }
            finally
            {
                Native.CloseServiceHandle(service);
            }
        }
        finally
        {
            Native.CloseServiceHandle(manager);
        }
    }

    public void SetTaskEnabled(string path, bool enabled) => (_tasks ??= new TaskScheduler()).SetEnabled(path, enabled);

    public void WriteFile(string path, byte[] content)
    {
        string full = UserFilePath(path);

        // Written beside the target and then swapped in, so that the program that owns the file
        // can never read half of it.
        string temp = full + ".pw" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".tmp";
        try
        {
            File.WriteAllBytes(temp, content);
            File.Move(temp, full, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* nothing more to do */ }
            throw;
        }
    }

    public void DeleteFile(string path)
    {
        try
        {
            File.Delete(UserFilePath(path));
        }
        catch (DirectoryNotFoundException)
        {
            // Already gone.
        }
    }

    private string UserFilePath(string path)
    {
        // Files are per-user settings. The elevated helper runs with the administrator's
        // environment, where %LOCALAPPDATA% would point at the wrong person's folder.
        if (_mappedUser) throw new UnauthorizedAccessException("Settings files are not changed from the administrator step.");

        string full = Environment.ExpandEnvironmentVariables(path);
        if (full.Contains('%')) throw new IOException("The path contains an unknown variable.");
        return full;
    }

    public void Dispose()
    {
        _tasks?.Dispose();
        _tasks = null;
        _machine32?.Dispose();
        _machine64.Dispose();
        if (_ownsUser) _user.Dispose();
    }
}
