using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;
using TelemetryTamer.Core;
using TelemetryTamer.Interop;

namespace TelemetryTamer.Platform;

/// <summary>Who is running the process.</summary>
internal static unsafe class Identity
{
    private static bool? s_elevated;
    private static string? s_sid;

    public static bool IsElevated => s_elevated ??= QueryElevated();

    /// <summary>String SID of the process user, e.g. "S-1-5-21-...".</summary>
    public static string UserSid => s_sid ??= QuerySid();

    private static bool QueryElevated()
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out nint token)) return false;
        try
        {
            uint elevated = 0;
            return Native.GetTokenInformation(token, Native.TokenElevation, &elevated, sizeof(uint), out _) && elevated != 0;
        }
        finally
        {
            Native.CloseHandle(token);
        }
    }

    private static string QuerySid()
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out nint token)) return "";
        try
        {
            // TOKEN_USER: a pointer to the SID followed by attributes, then the SID itself.
            byte* buffer = stackalloc byte[256];
            if (!Native.GetTokenInformation(token, Native.TokenUser, buffer, 256, out _)) return "";
            nint sid = *(nint*)buffer;
            if (!Native.ConvertSidToStringSidW(sid, out nint text)) return "";
            try
            {
                return Marshal.PtrToStringUni(text) ?? "";
            }
            finally
            {
                Native.LocalFree(text);
            }
        }
        finally
        {
            Native.CloseHandle(token);
        }
    }

    /// <summary>Accepts only a plain account SID, so it is safe to use as a registry key name.</summary>
    public static bool IsValidSid(string? sid)
    {
        if (sid is null || sid.Length is < 9 or > 184 || !sid.StartsWith("S-1-", StringComparison.Ordinal)) return false;
        foreach (char c in sid.AsSpan(4))
        {
            if (!(char.IsAsciiDigit(c) || c == '-')) return false;
        }
        return true;
    }
}

/// <summary>
/// The application's own state under HKCU\Software\TelemetryTamer. Small, atomic and gone when
/// the user deletes the key.
/// </summary>
internal sealed class AppSettings
{
    public const string RootKey = @"Software\TelemetryTamer";

    public Tier Profile { get; set; } = Tier.Balanced;

    /// <summary>Hours between scheduled scans.</summary>
    public int IntervalHours { get; set; } = 24;

    public bool Notify { get; set; } = true;

    /// <summary>Put back, without asking, per-user settings that were fixed here and have drifted.</summary>
    public bool AutoRestore { get; set; }

    public HashSet<string> Ignored { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, Verdict>? Snapshot { get; set; }

    /// <summary>Windows build at the last scan, e.g. "26200.1000".</summary>
    public string LastBuild { get; set; } = "";

    public DateTime LastScanUtc { get; set; }

    public bool FirstRunDone { get; set; }

    /// <summary>
    /// Someone has already asked the user whether to start with Windows: the installer sets this
    /// during setup, so that the app does not ask a second time.
    /// </summary>
    public bool StartupAsked { get; set; }

    public static AppSettings Load()
    {
        var s = new AppSettings();
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RootKey);
            if (key is null) return s;

            if (TierInfo.TryParse(key.GetValue("Profile") as string, out Tier tier)) s.Profile = tier;
            if (key.GetValue("IntervalHours") is int hours && hours is >= 1 and <= 24 * 30) s.IntervalHours = hours;
            if (key.GetValue("Notify") is int notify) s.Notify = notify != 0;
            if (key.GetValue("AutoRestore") is int restore) s.AutoRestore = restore != 0;
            if (key.GetValue("FirstRunDone") is int first) s.FirstRunDone = first != 0;
            if (key.GetValue("StartupAsked") is int asked) s.StartupAsked = asked != 0;
            if (key.GetValue("Ignored") is string[] ignored)
            {
                foreach (string id in ignored)
                {
                    if (id.Length > 0) s.Ignored.Add(id);
                }
            }
            s.Snapshot = SnapshotCodec.Decode(key.GetValue("Snapshot") as string);
            s.LastBuild = key.GetValue("LastBuild") as string ?? "";
            if (key.GetValue("LastScanUtc") is string when
                && DateTime.TryParse(when, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed))
            {
                s.LastScanUtc = parsed.ToUniversalTime();
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Write("Settings could not be read: " + ex.GetType().Name);
        }
        return s;
    }

    public void Save()
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RootKey);
            key.SetValue("Profile", TierInfo.Name(Profile), RegistryValueKind.String);
            key.SetValue("IntervalHours", IntervalHours, RegistryValueKind.DWord);
            key.SetValue("Notify", Notify ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("AutoRestore", AutoRestore ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("FirstRunDone", FirstRunDone ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("StartupAsked", StartupAsked ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("Ignored", Ignored.OrderBy(i => i, StringComparer.Ordinal).ToArray(), RegistryValueKind.MultiString);
            key.SetValue("Snapshot", Snapshot is null ? "" : SnapshotCodec.Encode(Snapshot), RegistryValueKind.String);
            key.SetValue("LastBuild", LastBuild, RegistryValueKind.String);
            key.SetValue("LastScanUtc", LastScanUtc.ToString("o", CultureInfo.InvariantCulture), RegistryValueKind.String);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Write("Settings could not be saved: " + ex.GetType().Name);
        }
    }
}

/// <summary>
/// Undo data in the registry. User-level changes are remembered under HKCU; changes made with
/// administrator rights under HKLM, where only administrators can alter them, keyed by the SID
/// of the user who asked. That way undo data for elevated changes cannot be tampered with from
/// an unelevated process.
/// </summary>
internal sealed class RegistryBackupStore : IBackupStore
{
    private readonly RegistryKey _root;
    private readonly string _path;
    private readonly bool _writable;

    private RegistryBackupStore(RegistryKey root, string path, bool writable)
    {
        _root = root;
        _path = path;
        _writable = writable;
    }

    public static RegistryBackupStore ForUser() =>
        new(Registry.CurrentUser, AppSettings.RootKey + @"\Undo", writable: true);

    /// <param name="writable">Only the elevated helper can write here.</param>
    public static RegistryBackupStore ForAdmin(string userSid, bool writable) =>
        new(Registry.LocalMachine, @"SOFTWARE\TelemetryTamer\Undo\" + userSid, writable);

    public void SaveIfAbsent(string checkId, string targetId, string priorState)
    {
        using RegistryKey key = _root.CreateSubKey(_path + "\\" + checkId, writable: true);
        if (key.GetValue(targetId) is null) key.SetValue(targetId, priorState, RegistryValueKind.String);
    }

    public IReadOnlyList<KeyValuePair<string, string>> Load(string checkId)
    {
        var list = new List<KeyValuePair<string, string>>();
        try
        {
            using RegistryKey? key = _root.OpenSubKey(_path + "\\" + checkId);
            if (key is null) return list;
            foreach (string name in key.GetValueNames())
            {
                if (key.GetValue(name) is string value) list.Add(new KeyValuePair<string, string>(name, value));
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Unreadable undo data is the same as none.
        }
        return list;
    }

    public void Remove(string checkId, string targetId)
    {
        if (!_writable) return;
        using RegistryKey? key = _root.OpenSubKey(_path + "\\" + checkId, writable: true);
        if (key is null) return;
        key.DeleteValue(targetId, throwOnMissingValue: false);
        bool empty = key.ValueCount == 0;
        key.Dispose();
        if (empty)
        {
            using RegistryKey? parent = _root.OpenSubKey(_path, writable: true);
            parent?.DeleteSubKey(checkId, throwOnMissingSubKey: false);
        }
    }

    public IReadOnlyList<string> CheckIds()
    {
        try
        {
            using RegistryKey? key = _root.OpenSubKey(_path);
            if (key is null) return [];
            var ids = new List<string>();
            foreach (string name in key.GetSubKeyNames())
            {
                using RegistryKey? sub = key.OpenSubKey(name);
                if (sub is { ValueCount: > 0 }) ids.Add(name);
            }
            return ids;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }
}

/// <summary>
/// A small plain-text log in %LOCALAPPDATA%\TelemetryTamer: scans, what changed, what was fixed.
/// Kept under 256 KB by dropping the oldest half.
/// </summary>
internal static class Log
{
    private const long MaxBytes = 256 * 1024;
    private static readonly object s_gate = new();

    public static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelemetryTamer");

    public static string FilePath => Path.Combine(Folder, "TelemetryTamer.log");

    public static void Write(string message)
    {
        try
        {
            lock (s_gate)
            {
                Directory.CreateDirectory(Folder);
                string path = FilePath;
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes) Trim(path);
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + message + Environment.NewLine;
                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Logging must never take the application down.
        }
    }

    public static void Error(string context, Exception ex) =>
        Write("ERROR " + context + ": " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace);

    private static void Trim(string path)
    {
        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
        File.WriteAllLines(path, lines.AsSpan(lines.Length / 2).ToArray(), Encoding.UTF8);
    }
}

/// <summary>Dates and times in the user's regional format, without loading globalization data.</summary>
internal static unsafe class LocalFormat
{
    public static string Time(DateTime utc)
    {
        Native.SYSTEMTIME st = ToSystemTime(utc.ToLocalTime());
        char* buffer = stackalloc char[64];
        int n = Native.GetTimeFormatEx(null, Native.TIME_NOSECONDS, &st, null, buffer, 64);
        return n > 1 ? new string(buffer, 0, n - 1) : utc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public static string Date(DateTime utc)
    {
        Native.SYSTEMTIME st = ToSystemTime(utc.ToLocalTime());
        char* buffer = stackalloc char[64];
        int n = Native.GetDateFormatEx(null, Native.DATE_SHORTDATE, &st, null, buffer, 64, null);
        return n > 1 ? new string(buffer, 0, n - 1) : utc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>"today 14:32", "yesterday 09:10" or "3/14/2026 09:10".</summary>
    public static string Friendly(DateTime utc)
    {
        DateTime local = utc.ToLocalTime();
        DateTime today = DateTime.Now.Date;
        if (local.Date == today) return "today " + Time(utc);
        if (local.Date == today.AddDays(-1)) return "yesterday " + Time(utc);
        return Date(utc) + " " + Time(utc);
    }

    private static Native.SYSTEMTIME ToSystemTime(DateTime local) => new()
    {
        Year = (ushort)local.Year,
        Month = (ushort)local.Month,
        DayOfWeek = (ushort)local.DayOfWeek,
        Day = (ushort)local.Day,
        Hour = (ushort)local.Hour,
        Minute = (ushort)local.Minute,
        Second = (ushort)local.Second,
        Milliseconds = (ushort)local.Millisecond,
    };
}
