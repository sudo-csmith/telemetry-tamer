using System.Text;
using TelemetryTamer.Core;

namespace TelemetryTamer.Tests;

/// <summary>An in-memory machine: registry, services, tasks and files that tests can arrange freely.</summary>
internal sealed class FakeSystem : ISystemReader, ISystemWriter
{
    public Dictionary<RegPath, RegData> Registry { get; } = new();
    public HashSet<RegPath> Denied { get; } = new();
    public HashSet<string> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ServiceInfo> Services { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, TaskInfo> Tasks { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Paths { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> WriteDenied { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Journal { get; } = new();

    public OsInfo Os { get; set; } = new(26200, 1000, "25H2", "Professional", "Windows 10 Pro");

    public FakeSystem Set(RegPath path, long dword)
    {
        Registry[path] = RegData.Dword(dword);
        return this;
    }

    public FakeSystem Set(RegPath path, string text)
    {
        Registry[path] = RegData.Sz(text);
        return this;
    }

    public FakeSystem File(string path, string content)
    {
        Files[path] = Encoding.UTF8.GetBytes(content);
        Paths.Add(path);
        return this;
    }

    public RegRead ReadValue(in RegPath path)
    {
        if (Denied.Contains(path)) return RegRead.Denied;
        return Registry.TryGetValue(path, out RegData data) ? RegRead.Found(data) : RegRead.Missing;
    }

    public bool KeyExists(RegHive hive, string key, RegView view = RegView.Native) => Keys.Contains(hive + "|" + view + "|" + key);

    public ServiceInfo QueryService(string name) => Services.TryGetValue(name, out ServiceInfo info) ? info : ServiceInfo.Missing;

    public TaskInfo QueryTask(string path) => Tasks.TryGetValue(path, out TaskInfo info) ? info : TaskInfo.Missing;

    public bool PathExists(string path) => Paths.Contains(path);

    public FileRead ReadFile(string path, int maxBytes) =>
        Files.TryGetValue(path, out byte[]? content) ? new FileRead(ReadState.Found, content) : FileRead.Missing;

    public void SetValue(in RegPath path, in RegData data)
    {
        if (WriteDenied.Contains(path.ToTargetId())) throw new UnauthorizedAccessException("denied");
        Registry[path] = data;
        Journal.Add("set " + path + " = " + data.Display);
    }

    public void DeleteValue(in RegPath path)
    {
        Registry.Remove(path);
        Journal.Add("delete " + path);
    }

    public void SetServiceStart(string name, ServiceStart start)
    {
        Services[name] = Services[name] with { Start = start };
        Journal.Add("service " + name + " start=" + start);
    }

    public void StopService(string name)
    {
        Services[name] = Services[name] with { Running = false };
        Journal.Add("service " + name + " stop");
    }

    public void StartService(string name)
    {
        Services[name] = Services[name] with { Running = true };
        Journal.Add("service " + name + " start");
    }

    public void SetTaskEnabled(string path, bool enabled)
    {
        Tasks[path] = new TaskInfo(ReadState.Found, enabled);
        Journal.Add("task " + path + " enabled=" + enabled);
    }

    public void WriteFile(string path, byte[] content)
    {
        if (WriteDenied.Contains(path)) throw new UnauthorizedAccessException("denied");
        Files[path] = content;
        Paths.Add(path);
        Journal.Add("write " + path);
    }

    public void DeleteFile(string path)
    {
        Files.Remove(path);
        Paths.Remove(path);
        Journal.Add("delete file " + path);
    }

    public string? Text(string path) => Files.TryGetValue(path, out byte[]? content) ? Encoding.UTF8.GetString(content) : null;
}

internal sealed class MemoryBackupStore : IBackupStore
{
    private readonly Dictionary<string, Dictionary<string, string>> _data = new(StringComparer.Ordinal);

    public void SaveIfAbsent(string checkId, string targetId, string priorState)
    {
        if (!_data.TryGetValue(checkId, out var map)) _data[checkId] = map = new Dictionary<string, string>(StringComparer.Ordinal);
        map.TryAdd(targetId, priorState);
    }

    public IReadOnlyList<KeyValuePair<string, string>> Load(string checkId) =>
        _data.TryGetValue(checkId, out var map) ? map.ToList() : [];

    public void Remove(string checkId, string targetId)
    {
        if (_data.TryGetValue(checkId, out var map))
        {
            map.Remove(targetId);
            if (map.Count == 0) _data.Remove(checkId);
        }
    }

    public IReadOnlyList<string> CheckIds() => _data.Keys.ToList();

    /// <summary>Plants an entry the application never wrote, to test that undo refuses it.</summary>
    public void Plant(string checkId, string targetId, string priorState)
    {
        if (!_data.TryGetValue(checkId, out var map)) _data[checkId] = map = new Dictionary<string, string>(StringComparer.Ordinal);
        map[targetId] = priorState;
    }
}
