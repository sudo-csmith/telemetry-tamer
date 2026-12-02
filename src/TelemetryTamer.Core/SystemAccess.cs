namespace TelemetryTamer.Core;

public enum ServiceStart { Unknown = -1, Boot = 0, System = 1, Automatic = 2, Manual = 3, Disabled = 4 }

public readonly record struct ServiceInfo(ReadState State, ServiceStart Start, bool Running)
{
    public static readonly ServiceInfo Missing = new(ReadState.Missing, ServiceStart.Unknown, false);
    public static readonly ServiceInfo Denied = new(ReadState.AccessDenied, ServiceStart.Unknown, false);
}

public readonly record struct TaskInfo(ReadState State, bool Enabled)
{
    public static readonly TaskInfo Missing = new(ReadState.Missing, false);
    public static readonly TaskInfo Denied = new(ReadState.AccessDenied, false);
}

public readonly record struct FileRead(ReadState State, byte[]? Content)
{
    public static readonly FileRead Missing = new(ReadState.Missing, null);
}

/// <summary>Facts about the running Windows installation that decide which checks apply.</summary>
public sealed record OsInfo(int Build, int Revision, string DisplayVersion, string EditionId, string ProductName)
{
    public static readonly OsInfo Unknown = new(0, 0, "", "", "Windows");

    public bool IsWindows11 => Build >= 22000;

    /// <summary>Build.Revision, e.g. "26200.1000". Changes with every cumulative update.</summary>
    public string BuildString => Build + "." + Revision;

    public string FriendlyName =>
        (IsWindows11 ? "Windows 11" : "Windows 10") +
        (DisplayVersion.Length > 0 ? " " + DisplayVersion : "") +
        " (" + BuildString + ")";

    /// <summary>
    /// Editions on which diagnostic data can be turned off completely (policy value 0).
    /// Microsoft documents this for Enterprise, Education, IoT Enterprise and Server only;
    /// on Home and Pro a value of 0 behaves as 1 (required data).
    /// </summary>
    public bool SupportsDiagnosticDataOff
    {
        get
        {
            string e = EditionId;
            if (e.StartsWith("Server", StringComparison.OrdinalIgnoreCase)) return true;
            if (e.StartsWith("Professional", StringComparison.OrdinalIgnoreCase)) return false;
            if (e.StartsWith("Core", StringComparison.OrdinalIgnoreCase)) return false;
            return e.Contains("Enterprise", StringComparison.OrdinalIgnoreCase)
                || e.Contains("Education", StringComparison.OrdinalIgnoreCase);
        }
    }
}

/// <summary>
/// Read-only view of the machine. The engine only talks to this, so it can be tested
/// against a fake machine and so the scanner can never change anything.
/// </summary>
public interface ISystemReader
{
    OsInfo Os { get; }

    RegRead ReadValue(in RegPath path);

    bool KeyExists(RegHive hive, string key, RegView view = RegView.Native);

    ServiceInfo QueryService(string name);

    TaskInfo QueryTask(string path);

    /// <summary>True for an existing file or directory. Path may contain %ENVIRONMENT% variables.</summary>
    bool PathExists(string path);

    /// <summary>Reads at most <paramref name="maxBytes"/>; larger files report <see cref="ReadState.Error"/>.</summary>
    FileRead ReadFile(string path, int maxBytes);
}

/// <summary>
/// The only way the application changes the machine. Every method throws on failure;
/// the executor records the error against the operation.
/// </summary>
public interface ISystemWriter
{
    void SetValue(in RegPath path, in RegData data);

    /// <summary>Deleting a value that does not exist is not an error.</summary>
    void DeleteValue(in RegPath path);

    void SetServiceStart(string name, ServiceStart start);

    void StopService(string name);

    void StartService(string name);

    void SetTaskEnabled(string path, bool enabled);

    /// <summary>
    /// Replaces a file's content, or creates the file; its folder must exist. A reader must never
    /// see half a file. Path may contain %ENVIRONMENT% variables.
    /// </summary>
    void WriteFile(string path, byte[] content);

    /// <summary>Deleting a file that does not exist is not an error.</summary>
    void DeleteFile(string path);
}

/// <summary>Stores the state a fix replaced so it can be put back.</summary>
public interface IBackupStore
{
    /// <summary>Records the prior state for a target unless one is already recorded (the original wins).</summary>
    void SaveIfAbsent(string checkId, string targetId, string priorState);

    IReadOnlyList<KeyValuePair<string, string>> Load(string checkId);

    void Remove(string checkId, string targetId);

    /// <summary>Ids of checks that currently have something to undo.</summary>
    IReadOnlyList<string> CheckIds();
}
