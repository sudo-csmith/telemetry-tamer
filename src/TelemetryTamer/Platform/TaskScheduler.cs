using System.Runtime.InteropServices;
using TelemetryTamer.Core;
using TelemetryTamer.Interop;

namespace TelemetryTamer.Platform;

/// <summary>
/// Minimal Task Scheduler 2.0 client: read whether a task is enabled, and enable or disable it.
/// Calls the COM interfaces through their vtables directly, which keeps this free of runtime
/// COM marshalling and therefore safe under Native AOT.
/// </summary>
internal sealed unsafe class TaskScheduler : IDisposable
{
    // Slots follow IUnknown (3) and IDispatch (4).
    private const int Slot_Release = 2;
    private const int Slot_ITaskService_GetFolder = 7;
    private const int Slot_ITaskService_Connect = 10;
    private const int Slot_ITaskFolder_GetTask = 13;
    private const int Slot_IRegisteredTask_get_Enabled = 10;
    private const int Slot_IRegisteredTask_put_Enabled = 11;

    private static readonly Guid CLSID_TaskScheduler = new("0f87369f-a4e5-4cfc-bd3e-73e6154572dd");
    private static readonly Guid IID_ITaskService = new("2faba4c7-4da9-4013-9697-20cc3fd40f85");

    private const int HR_FILE_NOT_FOUND = unchecked((int)0x80070002);
    private const int HR_PATH_NOT_FOUND = unchecked((int)0x80070003);
    private const int HR_ACCESS_DENIED = unchecked((int)0x80070005);

    /// <summary>A VARIANT of type VT_EMPTY; the layout only has to match in size (24 bytes on x64).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Variant
    {
        public ushort Type, Reserved1, Reserved2, Reserved3;
        public nint Data1, Data2;
    }

    private void* _service;
    private void* _root;
    private bool _failed;

    private bool EnsureConnected()
    {
        if (_root != null) return true;
        if (_failed) return false;

        Guid clsid = CLSID_TaskScheduler;
        Guid iid = IID_ITaskService;
        void* service = null;
        int hr = Native.CoCreateInstance(&clsid, 0, Native.CLSCTX_INPROC_SERVER, &iid, &service);
        if (hr < 0 || service == null)
        {
            _failed = true;
            return false;
        }

        var connect = (delegate* unmanaged[Stdcall]<void*, Variant, Variant, Variant, Variant, int>)VTable(service)[Slot_ITaskService_Connect];
        hr = connect(service, default, default, default, default);
        if (hr < 0)
        {
            Release(service);
            _failed = true;
            return false;
        }

        void* root = null;
        nint path = Marshal.StringToBSTR("\\");
        try
        {
            var getFolder = (delegate* unmanaged[Stdcall]<void*, nint, void**, int>)VTable(service)[Slot_ITaskService_GetFolder];
            hr = getFolder(service, path, &root);
        }
        finally
        {
            Marshal.FreeBSTR(path);
        }

        if (hr < 0 || root == null)
        {
            Release(service);
            _failed = true;
            return false;
        }

        _service = service;
        _root = root;
        return true;
    }

    public TaskInfo Query(string taskPath)
    {
        if (!EnsureConnected()) return new TaskInfo(ReadState.Error, false);

        int hr = GetTask(taskPath, out void* task);
        if (hr is HR_FILE_NOT_FOUND or HR_PATH_NOT_FOUND) return TaskInfo.Missing;
        if (hr == HR_ACCESS_DENIED) return TaskInfo.Denied;
        if (hr < 0 || task == null) return new TaskInfo(ReadState.Error, false);

        try
        {
            short enabled = 0;
            var getEnabled = (delegate* unmanaged[Stdcall]<void*, short*, int>)VTable(task)[Slot_IRegisteredTask_get_Enabled];
            hr = getEnabled(task, &enabled);
            if (hr == HR_ACCESS_DENIED) return TaskInfo.Denied;
            if (hr < 0) return new TaskInfo(ReadState.Error, false);
            return new TaskInfo(ReadState.Found, enabled != 0);
        }
        finally
        {
            Release(task);
        }
    }

    public void SetEnabled(string taskPath, bool enabled)
    {
        if (!EnsureConnected()) throw new InvalidOperationException("The Task Scheduler service is not available.");

        int hr = GetTask(taskPath, out void* task);
        if (hr is HR_FILE_NOT_FOUND or HR_PATH_NOT_FOUND) return; // nothing to change
        if (hr < 0 || task == null) throw MakeException(hr);

        try
        {
            var putEnabled = (delegate* unmanaged[Stdcall]<void*, short, int>)VTable(task)[Slot_IRegisteredTask_put_Enabled];
            hr = putEnabled(task, enabled ? (short)-1 : (short)0);
            if (hr < 0) throw MakeException(hr);
        }
        finally
        {
            Release(task);
        }
    }

    private int GetTask(string taskPath, out void* task)
    {
        void* result = null;
        nint path = Marshal.StringToBSTR(taskPath);
        try
        {
            var getTask = (delegate* unmanaged[Stdcall]<void*, nint, void**, int>)VTable(_root)[Slot_ITaskFolder_GetTask];
            int hr = getTask(_root, path, &result);
            task = result;
            return hr;
        }
        finally
        {
            Marshal.FreeBSTR(path);
        }
    }

    private static Exception MakeException(int hr) =>
        hr == HR_ACCESS_DENIED
            ? new UnauthorizedAccessException("Access to the scheduled task was denied.")
            : new InvalidOperationException("Task Scheduler returned 0x" + hr.ToString("X8") + ".");

    private static void** VTable(void* instance) => *(void***)instance;

    private static void Release(void* instance)
    {
        if (instance == null) return;
        var release = (delegate* unmanaged[Stdcall]<void*, uint>)VTable(instance)[Slot_Release];
        release(instance);
    }

    public void Dispose()
    {
        Release(_root);
        Release(_service);
        _root = null;
        _service = null;
    }
}
