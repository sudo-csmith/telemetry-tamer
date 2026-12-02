using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using TelemetryTamer.Core;
using TelemetryTamer.Interop;
using TelemetryTamer.Platform;
using TelemetryTamer.UI;

namespace TelemetryTamer;

internal enum ScanReason { Startup, Scheduled, Manual, SettingChanged, AfterUpdate, AfterFix }

/// <summary>
/// The tray application. One thread, one hidden window, and a message loop that also waits on two
/// kernel events (registry changes, Windows Update installs). Nothing runs between events, which is
/// what keeps it at zero CPU while idle.
/// </summary>
internal sealed unsafe class App
{
    internal const string HostClass = "TelemetryTamer.Host";
    internal const string MutexName = @"Local\TelemetryTamer.SingleInstance";
    internal const string ShowMessageName = "TelemetryTamer.Show";
    private const uint WM_TRAY = Native.WM_APP + 1;

    private const nuint TimerPeriodic = 1, TimerRegistry = 2, TimerUpdate = 3, TimerStartup = 4, TimerTrayRetry = 5;

    private const int CmdOpen = 1, CmdScan = 2,
        CmdProfileEssential = 10, CmdProfileBalanced = 11, CmdProfileMax = 12,
        CmdInterval6 = 20, CmdInterval12 = 21, CmdInterval24 = 22, CmdInterval168 = 23,
        CmdNotify = 30, CmdAutoRestore = 31, CmdAutostart = 32,
        CmdUndo = 40, CmdExport = 41, CmdLog = 42, CmdAbout = 50, CmdExit = 99;

    private static App? s_instance;
    private static uint s_showMessage, s_taskbarCreated;
#if CRASHTEST
    // Test builds only (dotnet publish -p:CrashTest=true): lets a script make the process die the
    // hard way, to prove that the guard brings it back. Never compiled into a normal build.
    private static uint s_crashMessage;
#endif

    private readonly CommandLine _options;
    private readonly AppSettings _settings;
    private readonly HashSet<string> _unseen = new(StringComparer.Ordinal);
    private nint _hwnd;
    private TrayIcon? _tray;
    private Dashboard? _dashboard;
    private RegistryWatcher? _registry;
    private UpdateWatcher? _updates;
    private bool _registryPending;
    private int _quietRegistryScans;
    private string? _pendingUpdateTitle;
    private int _trayRetries;
    private bool _showAttentionOnOpen;

    public ScanResult? LastScan { get; private set; }

    /// <summary>Why the last scan ran, in words, for the window header. Empty for routine scans.</summary>
    public string LastReason { get; private set; } = "";

    private App(CommandLine options)
    {
        _options = options;
        _settings = AppSettings.Load();
    }

    // ---- Start-up ----------------------------------------------------------------------------

    public static int Start(CommandLine options)
    {
        s_showMessage = Native.RegisterWindowMessageW(ShowMessageName);
        s_taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");
#if CRASHTEST
        s_crashMessage = Native.RegisterWindowMessageW("TelemetryTamer.CrashTest");
#endif

        nint mutex = Native.CreateMutexW(0, false, MutexName);
        if (mutex != 0 && Marshal.GetLastPInvokeError() == Native.ERROR_ALREADY_EXISTS)
        {
            // Already running: ask that instance to show its window, then leave.
            if (!options.Background)
            {
                nint other = Native.FindWindowW(HostClass, null);
                if (other != 0)
                {
                    Native.AllowSetForegroundWindow(Native.ASFW_ANY);
                    Native.PostMessageW(other, s_showMessage, 0, 0);
                }
            }
            Native.CloseHandle(mutex);
            return 0;
        }

        var icc = new Native.INITCOMMONCONTROLSEX { Size = (uint)sizeof(Native.INITCOMMONCONTROLSEX), Icc = Native.ICC_STANDARD_CLASSES };
        Native.InitCommonControlsEx(&icc);
        Native.BufferedPaintInit();
        Theme.InitializeDarkModeSupport();

        var app = new App(options);
        s_instance = app;
        try
        {
            return app.Run();
        }
        finally
        {
            if (mutex != 0) Native.CloseHandle(mutex);
        }
    }

    private int Run()
    {
        nint instance = Native.GetModuleHandleW(null);
        fixed (char* name = HostClass)
        {
            var wc = new Native.WNDCLASSEXW
            {
                Size = (uint)sizeof(Native.WNDCLASSEXW),
                WndProc = &StaticWndProc,
                Instance = instance,
                ClassName = name,
            };
            if (Native.RegisterClassExW(&wc) == 0) return 1;
        }

        // A hidden top-level window (not message-only): it has to receive broadcasts such as
        // TaskbarCreated and theme changes.
        _hwnd = Native.CreateWindowExW(Native.WS_EX_TOOLWINDOW, HostClass, Program.AppName, 0, 0, 0, 0, 0, 0, 0, instance, 0);
        if (_hwnd == 0) return 1;

        _tray = new TrayIcon(_hwnd, WM_TRAY);
        if (!_tray.Add()) Native.SetTimer(_hwnd, TimerTrayRetry, 2000, 0);

        _registry = new RegistryWatcher(Catalog.WatchedValues());
        _registry.Arm();
        _updates = new UpdateWatcher();

        // Wakes at most every 15 minutes, and Windows may batch it with other timers.
        Native.SetCoalescableTimer(_hwnd, TimerPeriodic, 15 * 60 * 1000, 0, 60 * 1000);

        if (!_settings.FirstRunDone)
        {
            // Starting with Windows is what lets it check after every restart and update, but that is
            // the user's choice: the installer asks during setup, and any other copy asks here, once.
            if (!_settings.StartupAsked) AskAboutStartup();
            _settings.StartupAsked = true;
            _settings.FirstRunDone = true;
            _settings.Save();
        }

        Log.Write("Started. Watching " + _registry.WatchCount + " registry keys; Windows Update events " + (_updates.Active ? "subscribed" : "unavailable") + ".");

        if (_options.Background)
        {
            // Stay out of the way while Windows is still signing in.
            Native.SetTimer(_hwnd, TimerStartup, 15000, 0);
        }
        else
        {
            Scan(ScanReason.Startup);
            ShowDashboard();
        }

        bool clean;
        try
        {
            clean = MessageLoop();
        }
        finally
        {
            // Whatever happens, do not leave a dead icon behind.
            _tray.Dispose();
        }

        _dashboard?.Close();
        _registry.Dispose();
        _updates.Dispose();
        Log.Write(clean ? "Exited." : "Stopped: waiting for events failed.");

        // Anything but zero tells the guard that this was not the user's choice.
        return clean ? 0 : 1;
    }

    /// <summary>
    /// Asked once, on the first start of a copy that the installer did not set up (the portable
    /// version, or a copy built from source).
    /// </summary>
    private static void AskAboutStartup()
    {
        int choice = Dialogs.Show(0, "Start Telemetry Tamer when you sign in?",
            "Its main job is to check your settings after restarts and Windows updates, so it works best when it starts with Windows.\n\n" +
            "This adds a startup entry for your account, listed in Settings > Apps > Startup. It is not a service or a scheduled task. " +
            "You can change it at any time with Start with Windows in the menu.",
            Native.TD_INFORMATION_ICON, primaryButton: "Start with Windows", commonButtons: 0, secondaryButton: "Not now");
        bool yes = choice == Dialogs.ButtonPrimary;
        Autostart.Set(yes);
        Log.Write(yes ? "Start with Windows: turned on at first start." : "Start with Windows: left off at first start.");
    }

    /// <summary>Returns true when the user asked to exit, false when the loop could not go on.</summary>
    private bool MessageLoop()
    {
        nint* handles = stackalloc nint[2];
        handles[0] = _registry!.Event;
        handles[1] = _updates!.Event;

        while (true)
        {
            uint r = Native.MsgWaitForMultipleObjectsEx(2, handles, Native.INFINITE, Native.QS_ALLINPUT, Native.MWMO_INPUTAVAILABLE);
            if (r == Native.WAIT_OBJECT_0 || r == Native.WAIT_OBJECT_0 + 1)
            {
                // A fault in one watcher must not end the loop that everything else depends on.
                try
                {
                    if (r == Native.WAIT_OBJECT_0) OnRegistrySignal();
                    else OnUpdateSignal();
                }
                catch (Exception ex)
                {
                    Log.Error("Watcher", ex);
                }
            }
            else if (r == Native.WAIT_OBJECT_0 + 2)
            {
                Native.MSG msg;
                while (Native.PeekMessageW(&msg, 0, 0, 0, Native.PM_REMOVE))
                {
                    if (msg.Message == Native.WM_QUIT) return true;

                    if (_dashboard is { Handle: not 0 } dashboard)
                    {
                        if (msg.Message == Native.WM_KEYDOWN && (int)msg.WParam == Native.VK_F5 && Native.GetForegroundWindow() == dashboard.Handle)
                        {
                            ScanNow();
                            continue;
                        }
                        if (Native.IsDialogMessageW(dashboard.Handle, &msg)) continue;
                    }

                    Native.TranslateMessage(&msg);
                    Native.DispatchMessageW(&msg);
                }
            }
            else
            {
                // The wait itself failed; do not spin. The guard starts a fresh copy.
                Log.Write("Wait failed (" + Marshal.GetLastPInvokeError() + ").");
                return false;
            }
        }
    }

    // ---- Triggers ----------------------------------------------------------------------------

    private void OnRegistrySignal()
    {
        if (_registryPending) return;
        _registryPending = true;
        // Changes come in bursts; wait for the burst to finish. If a key turns out to be written
        // constantly without affecting any verdict, back off so it cannot keep us busy.
        uint delay = (uint)Math.Min(3000L << Math.Min(_quietRegistryScans, 7), 5 * 60 * 1000);
        Native.SetTimer(_hwnd, TimerRegistry, delay, 0);
    }

    private void OnUpdateSignal()
    {
        if (_updates!.Drain() is { } title)
        {
            _pendingUpdateTitle = title;
            // Installers keep working for a while after the event is logged.
            Native.SetTimer(_hwnd, TimerUpdate, 90 * 1000, 0);
        }
    }

    private void OnTimer(nuint id)
    {
        switch (id)
        {
            case TimerRegistry:
                Native.KillTimer(_hwnd, TimerRegistry);
                _registryPending = false;
                _registry!.Arm();
                Scan(ScanReason.SettingChanged);
                break;

            case TimerUpdate:
                Native.KillTimer(_hwnd, TimerUpdate);
                Scan(ScanReason.AfterUpdate, _pendingUpdateTitle);
                _pendingUpdateTitle = null;
                break;

            case TimerStartup:
                Native.KillTimer(_hwnd, TimerStartup);
                Scan(ScanReason.Startup);
                break;

            case TimerPeriodic:
                ScanIfDue();
                break;

            case TimerTrayRetry:
                if (_tray!.Add() || ++_trayRetries > 60)
                {
                    Native.KillTimer(_hwnd, TimerTrayRetry);
                    UpdateTray();
                }
                break;
        }
    }

    private void ScanIfDue()
    {
        if (DateTime.UtcNow - _settings.LastScanUtc >= TimeSpan.FromHours(_settings.IntervalHours)) Scan(ScanReason.Scheduled);
    }

    public void ScanNow() => Scan(ScanReason.Manual);

    // ---- Scanning ----------------------------------------------------------------------------

    private void Scan(ScanReason reason, string? updateTitle = null)
    {
        try
        {
            ScanResult scan;
            ScanDiff diff;
            var restored = new List<string>();
            bool firstEver = _settings.Snapshot is null;

            using (var system = new WindowsSystem())
            {
                scan = Scanner.Scan(Catalog.All, system, _settings.Profile, _settings.Ignored, DateTime.UtcNow);
                diff = ScanDiff.Compute(_settings.Snapshot, scan);

                if (_settings.AutoRestore && diff.Regressed.Count > 0 && RestoreOwnFixes(system, diff.Regressed, restored) > 0)
                {
                    scan = Scanner.Scan(Catalog.All, system, _settings.Profile, _settings.Ignored, DateTime.UtcNow);
                    diff = ScanDiff.Compute(_settings.Snapshot, scan);
                }
            }

            // A different build number at start-up means an update was installed while we were not looking.
            string build = scan.Os.BuildString;
            string reasonText = "";
            if (reason is ScanReason.Startup or ScanReason.Scheduled && _settings.LastBuild.Length > 0 && _settings.LastBuild != build)
            {
                reason = ScanReason.AfterUpdate;
                reasonText = "after Windows update " + _settings.LastBuild + " → " + build;
            }
            else if (reason == ScanReason.AfterUpdate)
            {
                reasonText = "after " + Shorten(updateTitle ?? "Windows Update", 60);
            }
            else if (reason == ScanReason.SettingChanged)
            {
                reasonText = "a setting changed";
            }

            bool changed = diff.HasNewProblems || diff.Resolved.Count > 0;
            if (reason == ScanReason.SettingChanged) _quietRegistryScans = changed ? 0 : _quietRegistryScans + 1;

            _settings.Snapshot = scan.ToSnapshot();
            _settings.LastBuild = build;
            _settings.LastScanUtc = scan.TimeUtc;
            _settings.Save();

            LastScan = scan;
            // "After Windows update" stays in the header through the follow-up scans that fixing
            // things causes; any other scan replaces it.
            bool followUp = reason is ScanReason.AfterFix or ScanReason.SettingChanged;
            if (!(followUp && LastReason.StartsWith("after ", StringComparison.Ordinal))) LastReason = reason == ScanReason.AfterFix ? "" : reasonText;

            foreach (CheckResult r in diff.Regressed) _unseen.Add(r.Check.Id);
            foreach (CheckResult r in diff.Appeared) _unseen.Add(r.Check.Id);
            _unseen.RemoveWhere(id => !scan.Results.Any(r => r.Check.Id == id && r.NeedsAttention));
            if (_dashboard is { Handle: not 0 } open && Native.GetForegroundWindow() == open.Handle) _unseen.Clear();

            UpdateTray();
            _dashboard?.SetScan(scan);

            if (changed || reason is not ScanReason.SettingChanged)
            {
                Log.Write("Scan (" + reason + (reasonText.Length > 0 ? ", " + reasonText : "") + "): " + ReportWriter.Headline(scan)
                          + Describe(" Turned on: ", diff.Regressed) + Describe(" New: ", diff.Appeared) + Describe(" Now private: ", diff.Resolved)
                          + (restored.Count > 0 ? " Restored: " + string.Join("; ", restored) + "." : ""));
            }

            Notify(reason, scan, diff, restored, firstEver);
        }
        catch (Exception ex)
        {
            Log.Error("Scan", ex);
        }

        if (_dashboard is null) TrimMemory();
    }

    private static string Describe(string label, List<CheckResult> items) =>
        items.Count == 0 ? "" : label + string.Join("; ", items.Select(i => i.Check.Title)) + ".";

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    /// <summary>
    /// Puts back settings that were fixed here and have been switched on again, when the user asked
    /// for that. Only changes this user may make on their own are restored without asking.
    /// </summary>
    private static int RestoreOwnFixes(WindowsSystem system, List<CheckResult> regressed, List<string> restored)
    {
        RegistryBackupStore store = RegistryBackupStore.ForUser();
        var executor = new FixExecutor(system, system, store, adminScope: false);
        int count = 0;
        foreach (CheckResult r in regressed)
        {
            if (store.Load(r.Check.Id).Count == 0) continue; // never fixed here: not ours to change
            FixPlan plan = FixPlanner.Plan(r.Check, system);
            if (plan.Ops.Count == 0 || plan.NeedsAdmin) continue;
            FixOutcome outcome = executor.Apply(r.Check, plan.Ops);
            if (outcome.Success && outcome.Applied > 0)
            {
                restored.Add(r.Check.Title);
                count++;
            }
        }
        return count;
    }

    private void Notify(ScanReason reason, ScanResult scan, ScanDiff diff, List<string> restored, bool firstEver)
    {
        if (!_settings.Notify || _tray is null) return;
        if (reason is ScanReason.Manual or ScanReason.AfterFix) return;
        if (_dashboard is { Handle: not 0 } open && Native.GetForegroundWindow() == open.Handle) return;

        if (restored.Count > 0)
        {
            _tray.ShowNotification(
                restored.Count == 1 ? "A privacy setting was restored" : restored.Count + " privacy settings were restored",
                ListTitles(restored) + (reason == ScanReason.AfterUpdate ? " had been switched back on after an update." : " had been switched back on."));
        }

        var problems = diff.Regressed.Concat(diff.Appeared).Select(r => r.Check.Title).ToList();
        if (problems.Count > 0)
        {
            _showAttentionOnOpen = true;
            string title = reason == ScanReason.AfterUpdate
                ? "Windows Update changed privacy settings"
                : problems.Count == 1 ? "A privacy setting changed" : problems.Count + " privacy settings changed";
            _tray.ShowNotification(title, ListTitles(problems) + (problems.Count == 1 ? " is no longer private." : " are no longer private.") + " Click to review.");
        }
        else if (firstEver && scan.AttentionCount > 0)
        {
            _showAttentionOnOpen = true;
            _tray.ShowNotification(Program.AppName + " is watching your privacy settings",
                ReportWriter.Headline(scan) + ". Click to review them.");
        }
    }

    private static string ListTitles(List<string> titles)
    {
        if (titles.Count <= 3) return string.Join(", ", titles);
        return string.Join(", ", titles.Take(2)) + " and " + (titles.Count - 2).ToString(CultureInfo.InvariantCulture) + " more";
    }

    private void UpdateTray()
    {
        if (_tray is null) return;
        ScanResult? scan = LastScan;
        if (scan is null)
        {
            _tray.Update(TrayState.Idle, Program.AppName);
            return;
        }

        TrayState state = _unseen.Count > 0 ? TrayState.Alert : scan.AttentionCount > 0 ? TrayState.Attention : TrayState.Ok;
        string tip = Program.AppName + "\n" + ReportWriter.Headline(scan) + "\nLast scan " + LocalFormat.Friendly(scan.TimeUtc);
        _tray.Update(state, tip.Length > 127 ? tip[..127] : tip);
    }

    /// <summary>
    /// After a scan the managed heap is garbage and most of the process is not needed until the
    /// next event, so hand the memory back.
    /// </summary>
    private static void TrimMemory()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), -1, -1);
    }

    // ---- Dashboard ---------------------------------------------------------------------------

    private void ShowDashboard()
    {
        _dashboard ??= Dashboard.Create(this);
        if (_dashboard is null) return;
        if (_showAttentionOnOpen) _dashboard.SetScan(LastScan);
        _showAttentionOnOpen = false;
        _dashboard.Show();
    }

    public void DashboardActivated()
    {
        if (_unseen.Count == 0) return;
        _unseen.Clear();
        UpdateTray();
    }

    public void DashboardClosed()
    {
        _dashboard = null;
        // Posted so the trim runs after the window is fully gone.
        Native.PostMessageW(_hwnd, Native.WM_NULL, 0, 0);
        TrimMemory();
    }

    // ---- Fixing and undoing ------------------------------------------------------------------

    public bool HasUndo(string checkId) =>
        RegistryBackupStore.ForUser().Load(checkId).Count > 0 || UndoNeedsAdmin(checkId);

    public bool UndoNeedsAdmin(string checkId) =>
        RegistryBackupStore.ForAdmin(Identity.UserSid, writable: false).Load(checkId).Count > 0;

    private static List<string> UndoableIds()
    {
        var ids = new HashSet<string>(RegistryBackupStore.ForUser().CheckIds(), StringComparer.Ordinal);
        ids.UnionWith(RegistryBackupStore.ForAdmin(Identity.UserSid, writable: false).CheckIds());
        return ids.Where(id => Catalog.Find(id) is not null).OrderBy(id => id, StringComparer.Ordinal).ToList();
    }

    public void Fix(IReadOnlyList<Check> checks, nint owner)
    {
        var errors = new List<string>();
        var notes = new List<string>();
        int applied = 0;
        string fixedIds;

        using (var system = new WindowsSystem())
        {
            var plans = checks.Select(c => FixPlanner.Plan(c, system)).ToList();
            var actionable = plans.Where(p => p.Ops.Count > 0).ToList();
            // The log names only what was really attempted, not what was left for the user.
            fixedIds = string.Join("; ", actionable.Select(p => p.Check.Id));
            var manual = plans.Where(p => p.Ops.Count == 0 || p.HasManualPart).ToList();

            if (actionable.Count == 0)
            {
                var text = new StringBuilder();
                foreach (FixPlan p in manual)
                {
                    text.Append(p.Check.Title).Append(": ").AppendLine(p.Check.ManualFix ?? "Change it where shown under \"Where to find it\".").AppendLine();
                }
                Dialogs.Info(owner, "No automatic fix available",
                    manual.Count == 1 ? manual[0].Check.ManualFix ?? "This setting has to be changed by hand; see \"Where to find it\"." : "These settings have to be changed by hand.",
                    manual.Count > 1 ? text.ToString().TrimEnd() : null);
                return;
            }

            bool admin = actionable.Any(p => p.NeedsAdmin);
            bool elevate = admin && !Identity.IsElevated;

            var details = new StringBuilder();
            foreach (FixPlan p in actionable)
            {
                details.AppendLine(p.Check.Title);
                foreach (FixOp op in p.Ops) details.Append("    • ").AppendLine(op.Describe());
                if (p.Check.Tradeoff is { } t) details.Append("    Trade-off: ").AppendLine(t);
                details.AppendLine();
            }

            string instruction, content;
            if (actionable.Count == 1)
            {
                Check only = actionable[0].Check;
                instruction = "Fix \"" + only.Title + "\"?";
                content = (only.Tradeoff ?? "This sets it to its private value.") + "\n\nThe current values are saved first, so you can undo this.";
            }
            else
            {
                int withTradeoff = actionable.Count(p => p.Check.Tradeoff is not null);
                instruction = "Apply " + actionable.Count + " privacy fixes?";
                content = ReportWriter.Plural(actionable.Count, "setting") + " will be set to the private value."
                    + (withTradeoff > 0 ? " " + withTradeoff + " of them have a trade-off, listed in the details." : "")
                    + (manual.Count > 0 ? "\n" + ReportWriter.Plural(manual.Count, "setting") + " cannot be fixed automatically and will be left for you." : "")
                    + "\n\nThe current values are saved first, so you can undo this.";
            }
            if (elevate) content += "\nWindows will ask for administrator approval.";

            int choice = Dialogs.Show(owner, instruction, content, elevate ? Native.TD_SHIELD_ICON : Native.TD_INFORMATION_ICON,
                primaryButton: actionable.Count == 1 ? "Fix" : "Apply fixes", commonButtons: Native.TDCBF_CANCEL_BUTTON,
                details: details.ToString().TrimEnd(), primaryNeedsAdmin: elevate);
            if (choice != Dialogs.ButtonPrimary) return;

            var userExecutor = new FixExecutor(system, system, RegistryBackupStore.ForUser(), adminScope: false);
            foreach (FixPlan p in actionable)
            {
                FixOutcome outcome = userExecutor.Apply(p.Check, userExecutor.InScope(p));
                applied += outcome.Applied;
                errors.AddRange(outcome.Errors);
            }

            if (admin)
            {
                if (Identity.IsElevated)
                {
                    var adminExecutor = new FixExecutor(system, system, RegistryBackupStore.ForAdmin(Identity.UserSid, writable: true), adminScope: true);
                    foreach (FixPlan p in actionable)
                    {
                        FixOutcome outcome = adminExecutor.Apply(p.Check, adminExecutor.InScope(p));
                        applied += outcome.Applied;
                        errors.AddRange(outcome.Errors);
                    }
                }
                else
                {
                    ElevatedHelper.HelperResult result = ElevatedHelper.RunApply(owner, ElevatedHelper.BuildApplySpec(actionable));
                    applied += result.Applied;
                    errors.AddRange(result.Errors);
                    if (result.Cancelled) errors.Add("Administrator approval was declined, so the changes that need it were not made.");
                }
            }

            foreach (FixPlan p in actionable)
            {
                if (p.Check.AfterFixNote is { } note && !notes.Contains(note)) notes.Add(note);
            }
            if (manual.Count > 0 && actionable.Count > 1)
            {
                notes.Add("Left for you: " + string.Join(", ", manual.Select(m => m.Check.Title)) + ".");
            }
        }

        Log.Write("Fix: " + applied + " change(s) applied to " + fixedIds + (errors.Count > 0 ? ". Errors: " + string.Join(" | ", errors) : "."));
        Scan(ScanReason.AfterFix);

        if (errors.Count > 0)
        {
            Dialogs.Warning(owner, "Some changes could not be made",
                applied + " change(s) were applied. " + errors.Count + " could not be; the settings concerned are still listed.",
                string.Join("\n", errors) + (notes.Count > 0 ? "\n\n" + string.Join("\n", notes) : ""));
        }
        else if (notes.Count > 0)
        {
            Dialogs.Info(owner, applied == 1 ? "Setting fixed" : applied + " changes applied", string.Join("\n", notes));
        }
    }

    public void Undo(IReadOnlyList<Check> checks, nint owner)
    {
        if (checks.Count == 0) return;
        bool admin = checks.Any(c => UndoNeedsAdmin(c.Id));
        bool elevate = admin && !Identity.IsElevated;

        string instruction = checks.Count == 1 ? "Undo the fix for \"" + checks[0].Title + "\"?" : "Undo " + checks.Count + " fixes?";
        string content = "The values these settings had before " + Program.AppName + " changed them will be put back."
                         + (elevate ? "\nWindows will ask for administrator approval." : "");
        int choice = Dialogs.Show(owner, instruction, content, elevate ? Native.TD_SHIELD_ICON : Native.TD_INFORMATION_ICON,
            primaryButton: "Undo", commonButtons: Native.TDCBF_CANCEL_BUTTON,
            details: checks.Count > 1 ? string.Join("\n", checks.Select(c => c.Title)) : null, primaryNeedsAdmin: elevate);
        if (choice != Dialogs.ButtonPrimary) return;

        var errors = new List<string>();
        int reverted = 0;
        using (var system = new WindowsSystem())
        {
            var userExecutor = new FixExecutor(system, system, RegistryBackupStore.ForUser(), adminScope: false);
            foreach (Check c in checks)
            {
                FixOutcome outcome = userExecutor.Revert(c);
                reverted += outcome.Applied;
                errors.AddRange(outcome.Errors.Where(e => !e.StartsWith("Ignored", StringComparison.Ordinal)));
            }

            if (admin)
            {
                if (Identity.IsElevated)
                {
                    var adminExecutor = new FixExecutor(system, system, RegistryBackupStore.ForAdmin(Identity.UserSid, writable: true), adminScope: true);
                    foreach (Check c in checks)
                    {
                        FixOutcome outcome = adminExecutor.Revert(c);
                        reverted += outcome.Applied;
                        errors.AddRange(outcome.Errors);
                    }
                }
                else
                {
                    ElevatedHelper.HelperResult result = ElevatedHelper.RunRevert(owner, checks.Where(c => UndoNeedsAdmin(c.Id)).Select(c => c.Id));
                    reverted += result.Applied;
                    errors.AddRange(result.Errors);
                    if (result.Cancelled) errors.Add("Administrator approval was declined, so the changes that need it were not undone.");
                }
            }
        }

        Log.Write("Undo: " + reverted + " value(s) restored for " + string.Join("; ", checks.Select(c => c.Id)) + (errors.Count > 0 ? ". Errors: " + string.Join(" | ", errors) : "."));
        Scan(ScanReason.AfterFix);
        if (errors.Count > 0) Dialogs.Warning(owner, "Some changes could not be undone", reverted + " value(s) were restored.", string.Join("\n", errors));
    }

    public void ToggleIgnore(string checkId)
    {
        if (!_settings.Ignored.Remove(checkId)) _settings.Ignored.Add(checkId);
        _settings.Save();
        Scan(ScanReason.Manual);
    }

    // ---- Menu --------------------------------------------------------------------------------

    public void ShowMenu(nint owner, int x, int y, bool fromTray)
    {
        nint menu = Native.CreatePopupMenu();
        nint profile = Native.CreatePopupMenu();
        nint interval = Native.CreatePopupMenu();

        static uint Radio(bool on) => Native.MF_STRING | (on ? Native.MF_CHECKED | Native.MFT_RADIOCHECK : 0);
        static uint Check(bool on) => Native.MF_STRING | (on ? Native.MF_CHECKED : 0);

        Native.AppendMenuW(profile, Radio(_settings.Profile == Tier.Essential), CmdProfileEssential, "Essential\tno-downside settings only");
        Native.AppendMenuW(profile, Radio(_settings.Profile == Tier.Balanced), CmdProfileBalanced, "Balanced\tadds small trade-offs");
        Native.AppendMenuW(profile, Radio(_settings.Profile == Tier.Max), CmdProfileMax, "Max\teverything, including trade-offs");

        Native.AppendMenuW(interval, Radio(_settings.IntervalHours == 6), CmdInterval6, "Every 6 hours");
        Native.AppendMenuW(interval, Radio(_settings.IntervalHours == 12), CmdInterval12, "Every 12 hours");
        Native.AppendMenuW(interval, Radio(_settings.IntervalHours == 24), CmdInterval24, "Every day");
        Native.AppendMenuW(interval, Radio(_settings.IntervalHours == 168), CmdInterval168, "Every week");

        if (fromTray)
        {
            Native.AppendMenuW(menu, Native.MF_STRING, CmdOpen, "Open " + Program.AppName);
            Native.SetMenuDefaultItem(menu, CmdOpen, 0);
        }
        Native.AppendMenuW(menu, Native.MF_STRING, CmdScan, "Scan now\tF5");
        Native.AppendMenuW(menu, Native.MF_SEPARATOR, 0, null);
        Native.AppendMenuW(menu, Native.MF_POPUP, (nuint)profile, "Profile");
        Native.AppendMenuW(menu, Native.MF_POPUP, (nuint)interval, "Scheduled scan");
        Native.AppendMenuW(menu, Check(_settings.Notify), CmdNotify, "Notify me when a setting changes");
        Native.AppendMenuW(menu, Check(_settings.AutoRestore), CmdAutoRestore, "Restore my fixes automatically");
        Native.AppendMenuW(menu, Check(Autostart.IsEnabled()), CmdAutostart, "Start with Windows");
        Native.AppendMenuW(menu, Native.MF_SEPARATOR, 0, null);
        Native.AppendMenuW(menu, Native.MF_STRING | (UndoableIds().Count == 0 ? Native.MF_GRAYED : 0), CmdUndo, "Undo fixes…");
        Native.AppendMenuW(menu, Native.MF_STRING | (LastScan is null ? Native.MF_GRAYED : 0), CmdExport, "Export report…");
        Native.AppendMenuW(menu, Native.MF_STRING, CmdLog, "Open log");
        Native.AppendMenuW(menu, Native.MF_SEPARATOR, 0, null);
        Native.AppendMenuW(menu, Native.MF_STRING, CmdAbout, "About");
        Native.AppendMenuW(menu, Native.MF_STRING, CmdExit, "Exit");

        // A popup menu from the notification area only closes properly when its owner is foreground.
        nint menuOwner = fromTray ? _hwnd : owner;
        if (fromTray) Native.SetForegroundWindow(_hwnd);
        int command = Native.TrackPopupMenuEx(menu, Native.TPM_RETURNCMD | Native.TPM_NONOTIFY | Native.TPM_RIGHTBUTTON | (fromTray ? Native.TPM_BOTTOMALIGN : Native.TPM_RIGHTALIGN),
            x, y, menuOwner, 0);
        if (fromTray) Native.PostMessageW(_hwnd, Native.WM_NULL, 0, 0);
        Native.DestroyMenu(menu); // destroys the submenus too

        if (command != 0) OnMenuCommand(command, fromTray ? 0 : owner);
    }

    private void OnMenuCommand(int command, nint owner)
    {
        switch (command)
        {
            case CmdOpen:
                ShowDashboard();
                break;
            case CmdScan:
                ScanNow();
                break;
            case CmdProfileEssential or CmdProfileBalanced or CmdProfileMax:
                _settings.Profile = command == CmdProfileEssential ? Tier.Essential : command == CmdProfileBalanced ? Tier.Balanced : Tier.Max;
                _settings.Save();
                Scan(ScanReason.Manual);
                break;
            case CmdInterval6 or CmdInterval12 or CmdInterval24 or CmdInterval168:
                _settings.IntervalHours = command switch { CmdInterval6 => 6, CmdInterval12 => 12, CmdInterval168 => 168, _ => 24 };
                _settings.Save();
                break;
            case CmdNotify:
                _settings.Notify = !_settings.Notify;
                _settings.Save();
                break;
            case CmdAutoRestore:
                if (!_settings.AutoRestore)
                {
                    int ok = Dialogs.Show(owner, "Restore your fixes automatically?",
                        "When a setting you fixed here is switched back on, by an update or by anything else, " + Program.AppName + " will set it to private again and tell you.\n\n" +
                        "This only covers settings it can change without administrator rights. For the others you still get a notification and decide yourself.",
                        Native.TD_INFORMATION_ICON, primaryButton: "Turn on", commonButtons: Native.TDCBF_CANCEL_BUTTON);
                    if (ok != Dialogs.ButtonPrimary) break;
                }
                _settings.AutoRestore = !_settings.AutoRestore;
                _settings.Save();
                break;
            case CmdAutostart:
                Autostart.Set(!Autostart.IsEnabled());
                break;
            case CmdUndo:
                Undo(UndoableIds().Select(id => Catalog.Find(id)!).ToList(), owner);
                break;
            case CmdExport:
                Export(owner);
                break;
            case CmdLog:
                Log.Write("Log opened.");
                Dialogs.Open(owner, Log.FilePath);
                break;
            case CmdAbout:
                About(owner);
                break;
            case CmdExit:
                Native.DestroyWindow(_hwnd);
                break;
        }
    }

    private void Export(nint owner)
    {
        if (LastScan is not { } scan) return;
        string suggested = "TelemetryTamer-report-" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".md";
        if (Dialogs.SaveReport(owner, suggested) is not { } path) return;

        string content = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".json" => ReportWriter.ToJson(scan),
            ".txt" => ReportWriter.ToText(scan, all: true),
            _ => ReportWriter.ToMarkdown(scan),
        };
        try
        {
            File.WriteAllText(path, content, new UTF8Encoding(false));
            Dialogs.Open(owner, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.Warning(owner, "The report could not be saved", path);
        }
    }

    private void About(nint owner)
    {
        Version? v = typeof(App).Assembly.GetName().Version;
        string version = v is null ? "" : v.Major + "." + v.Minor + "." + v.Build;
        Dialogs.Info(owner, Program.AppName + " " + version,
            Catalog.All.Count + " checks for Windows, Microsoft Edge, Microsoft 365 and common developer tools.\n\n" +
            "It reads settings and changes nothing unless you choose Fix. It never connects to the network. " +
            "It runs as you and asks for administrator approval only when a fix needs it.\n\n" +
            "Settings and undo data are kept in the registry under HKCU\\Software\\TelemetryTamer; the log is in " + Log.Folder + ".");
    }

    // ---- Host window -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint StaticWndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        App? self = s_instance;
        if (self is null) return Native.DefWindowProcW(hwnd, msg, wParam, lParam);
        try
        {
            return self.WndProc(hwnd, msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            Log.Error("Host window", ex);
            return Native.DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }

    private nint WndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        if (msg == s_showMessage && msg != 0)
        {
            ShowDashboard();
            return 0;
        }

#if CRASHTEST
        if (msg == s_crashMessage && msg != 0)
        {
            // An access violation outside the null page is not a catchable exception.
            *(int*)unchecked((nint)0xFFFF800000000000) = 1;
        }
#endif

        if (msg == s_taskbarCreated && msg != 0)
        {
            // Explorer restarted and forgot every notification icon.
            _tray?.Dispose();
            _tray = new TrayIcon(hwnd, WM_TRAY);
            _tray.Add();
            UpdateTray();
            return 0;
        }

        switch (msg)
        {
            case WM_TRAY:
                switch ((uint)Native.LoWordU((nuint)lParam))
                {
                    case Native.NIN_SELECT or Native.NIN_KEYSELECT:
                        if (_dashboard is { Handle: not 0 } open && Native.GetForegroundWindow() == open.Handle) open.Close();
                        else ShowDashboard();
                        break;
                    case Native.NIN_BALLOONUSERCLICK:
                        ShowDashboard();
                        break;
                    case Native.WM_CONTEXTMENU:
                        ShowMenu(hwnd, Native.LoWord((nint)wParam), Native.HiWord((nint)wParam), fromTray: true);
                        break;
                }
                return 0;

            case Native.WM_TIMER:
                OnTimer(wParam);
                return 0;

            case Native.WM_SETTINGCHANGE or Native.WM_DPICHANGED:
                _tray?.Reload();
                break;

            case Native.WM_POWERBROADCAST:
                if (wParam == Native.PBT_APMRESUMEAUTOMATIC) ScanIfDue();
                return 1;

            case Native.WM_QUERYENDSESSION:
                return 1;

            case Native.WM_ENDSESSION:
                // Signing out or shutting down. Leave with a clean exit code so that the guard
                // does not take this for a crash.
                if (wParam != 0)
                {
                    _tray?.Dispose();
                    Environment.Exit(0);
                }
                return 0;

            case Native.WM_DESTROY:
                Native.PostQuitMessage(0);
                return 0;
        }

        return Native.DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
