using System.Text.Json;
using TelemetryTamer.Core;

namespace TelemetryTamer.Tests;

public class CatalogTests
{
    /// <summary>A machine with nothing configured where every optional program counts as installed.</summary>
    private sealed class EverythingInstalled : ISystemReader
    {
        private readonly FakeSystem _inner;
        public EverythingInstalled(FakeSystem inner) => _inner = inner;
        public OsInfo Os => _inner.Os;
        public RegRead ReadValue(in RegPath path) => _inner.ReadValue(path);
        public bool KeyExists(RegHive hive, string key, RegView view = RegView.Native) => true;
        public ServiceInfo QueryService(string name) => _inner.QueryService(name);
        public TaskInfo QueryTask(string path) => _inner.QueryTask(path);
        public bool PathExists(string path) => !path.Contains("Copilot", StringComparison.Ordinal) && !path.Contains("JetBrains", StringComparison.Ordinal);
        public FileRead ReadFile(string path, int maxBytes) => _inner.ReadFile(path, maxBytes);
    }

    private static FakeSystem FreshMachine()
    {
        var sys = new FakeSystem();
        sys.Services["DiagTrack"] = new ServiceInfo(ReadState.Found, ServiceStart.Automatic, true);
        foreach (Check check in Catalog.All)
        {
            foreach (TaskProbe task in check.Probes.OfType<TaskProbe>())
            {
                sys.Tasks[task.TaskPath] = new TaskInfo(ReadState.Found, true);
            }
        }
        return sys;
    }

    public static IEnumerable<object[]> AllCheckIds() => Catalog.All.Select(c => new object[] { c.Id });

    [Fact]
    public void Catalog_is_well_formed()
    {
        Assert.True(Catalog.All.Count >= 60);
        Assert.Equal(Catalog.All.Count, Catalog.All.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count());

        foreach (Check c in Catalog.All)
        {
            Assert.Matches("^[a-z]+\\.[a-z0-9-]+$", c.Id);
            Assert.False(string.IsNullOrWhiteSpace(c.Title), c.Id);
            Assert.True(c.Summary.Length >= 40, c.Id + ": summary too short to be useful");
            Assert.EndsWith(".", c.Summary);
            Assert.NotEmpty(c.Probes);
            if (c.DocUrl is { } url) Assert.StartsWith("https://", url);
            if (c.SettingsUri is { } uri) Assert.Contains(":", uri);
        }
    }

    [Fact]
    public void Every_category_has_checks()
    {
        foreach (Category category in CategoryInfo.Ordered)
        {
            Assert.Contains(Catalog.All, c => c.Category == category);
        }
    }

    [Theory]
    [MemberData(nameof(AllCheckIds))]
    public void Planned_fixes_are_always_among_the_declared_ones(string id)
    {
        // The elevated helper refuses anything else, so a mismatch would make a fix fail.
        Check check = Catalog.Find(id)!;
        var sys = new EverythingInstalled(FreshMachine());
        IReadOnlyList<FixOp> possible = check.PossibleFixes();
        foreach (FixOp op in FixPlanner.Plan(check, sys).Ops)
        {
            Assert.Contains(op, possible);
        }
    }

    [Theory]
    [MemberData(nameof(AllCheckIds))]
    public void Applying_the_fix_makes_the_check_private_and_undo_restores_the_machine(string id)
    {
        Check check = Catalog.Find(id)!;
        FakeSystem machine = FreshMachine();
        var sys = new EverythingInstalled(machine);
        var ignored = new HashSet<string>();

        CheckResult before = Scanner.Evaluate(check, sys, Tier.Max, ignored);
        FixPlan plan = FixPlanner.Plan(check, sys);
        if (before.Verdict is Verdict.Private or Verdict.NotApplicable)
        {
            Assert.Empty(plan.Ops);
            return;
        }
        if (plan.Ops.Count == 0)
        {
            // No automatic fix: the user must be told what to do instead.
            Assert.True(check.ManualFix is not null || check.SettingsUri is not null || check.SettingsPath is not null, id + " has neither a fix nor instructions");
            return;
        }

        var registryBefore = new Dictionary<RegPath, RegData>(machine.Registry);
        var servicesBefore = new Dictionary<string, ServiceInfo>(machine.Services);
        var tasksBefore = new Dictionary<string, TaskInfo>(machine.Tasks);
        var filesBefore = machine.Files.ToDictionary(f => f.Key, f => Convert.ToHexString(f.Value));

        var userStore = new MemoryBackupStore();
        var adminStore = new MemoryBackupStore();
        var user = new FixExecutor(sys, machine, userStore, adminScope: false);
        var admin = new FixExecutor(sys, machine, adminStore, adminScope: true);

        Assert.True(user.Apply(check, user.InScope(plan)).Success);
        Assert.True(admin.Apply(check, admin.InScope(plan)).Success);

        CheckResult after = Scanner.Evaluate(check, sys, Tier.Max, ignored);
        if (!plan.HasManualPart) Assert.Equal(Verdict.Private, after.Verdict);
        Assert.Empty(FixPlanner.Plan(check, sys).Ops);

        Assert.True(user.Revert(check).Success);
        Assert.True(admin.Revert(check).Success);
        Assert.Equal(registryBefore.OrderBy(p => p.Key.ToString()), machine.Registry.OrderBy(p => p.Key.ToString()));
        Assert.Equal(servicesBefore.OrderBy(p => p.Key), machine.Services.OrderBy(p => p.Key));
        Assert.Equal(tasksBefore.OrderBy(p => p.Key), machine.Tasks.OrderBy(p => p.Key));
        Assert.Equal(filesBefore.OrderBy(p => p.Key), machine.Files.ToDictionary(f => f.Key, f => Convert.ToHexString(f.Value)).OrderBy(p => p.Key));
        Assert.Empty(userStore.CheckIds());
        Assert.Empty(adminStore.CheckIds());
    }

    [Fact]
    public void Watched_values_cover_every_registry_probe()
    {
        var watched = new HashSet<RegPath>(Catalog.WatchedValues());
        foreach (Check check in Catalog.All)
        {
            foreach (RegistryProbe probe in check.Probes.OfType<RegistryProbe>())
            {
                Assert.All(probe.Sources, s => Assert.Contains(s.Path, watched));
            }
        }
    }

    [Fact]
    public void User_level_fixes_never_need_an_administrator()
    {
        // HKCU policy keys are administrator-only even for the user's own hive.
        var userValue = new SetRegistryValue(new RegPath(RegHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"), RegData.Dword(0));
        var userPolicy = new SetRegistryValue(new RegPath(RegHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions"), RegData.Dword(1));
        var machine = new SetRegistryValue(new RegPath(RegHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable"), RegData.Dword(0));
        Assert.False(userValue.NeedsAdmin);
        Assert.True(userPolicy.NeedsAdmin);
        Assert.True(machine.NeedsAdmin);
    }
}

public class FixExecutorTests
{
    private static readonly Check AdvertisingId = Catalog.Find("ads.advertising-id")!;
    private static readonly RegPath Enabled = new(RegHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled");

    [Fact]
    public void Undo_puts_back_the_original_value_even_after_fixing_twice()
    {
        var sys = new FakeSystem().Set(Enabled, 1);
        var store = new MemoryBackupStore();
        var executor = new FixExecutor(sys, sys, store, adminScope: false);

        executor.Apply(AdvertisingId, FixPlanner.Plan(AdvertisingId, sys).Ops);
        Assert.Equal(RegData.Dword(0), sys.Registry[Enabled]);

        // Something turns it back on with a different value; fixing again must not overwrite the original.
        sys.Set(Enabled, 5);
        executor.Apply(AdvertisingId, FixPlanner.Plan(AdvertisingId, sys).Ops);
        executor.Revert(AdvertisingId);
        Assert.Equal(RegData.Dword(1), sys.Registry[Enabled]);
    }

    [Fact]
    public void Undo_deletes_a_value_that_did_not_exist_before()
    {
        var sys = new FakeSystem();
        var executor = new FixExecutor(sys, sys, new MemoryBackupStore(), adminScope: false);
        executor.Apply(AdvertisingId, FixPlanner.Plan(AdvertisingId, sys).Ops);
        Assert.True(sys.Registry.ContainsKey(Enabled));
        executor.Revert(AdvertisingId);
        Assert.False(sys.Registry.ContainsKey(Enabled));
    }

    [Fact]
    public void Operations_that_do_not_belong_to_the_check_are_refused()
    {
        var sys = new FakeSystem();
        var executor = new FixExecutor(sys, sys, new MemoryBackupStore(), adminScope: false);
        var foreign = new SetRegistryValue(new RegPath(RegHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "Evil"), RegData.Sz("calc.exe"));

        FixOutcome outcome = executor.Apply(AdvertisingId, [foreign]);
        Assert.False(outcome.Success);
        Assert.Equal(0, outcome.Applied);
        Assert.Empty(sys.Registry);
    }

    [Fact]
    public void Undo_ignores_entries_for_targets_the_check_cannot_change()
    {
        var sys = new FakeSystem();
        var store = new MemoryBackupStore();
        store.Plant(AdvertisingId.Id, @"reg|HKCU|N|Software\Microsoft\Windows\CurrentVersion\Run|Evil", "sz:calc.exe");
        var executor = new FixExecutor(sys, sys, store, adminScope: false);

        FixOutcome outcome = executor.Revert(AdvertisingId);
        Assert.Equal(0, outcome.Applied);
        Assert.Empty(sys.Registry);
    }

    [Fact]
    public void The_user_level_executor_does_not_touch_administrator_targets()
    {
        Check check = Catalog.Find("diag.app-telemetry")!;
        var sys = new FakeSystem();
        var executor = new FixExecutor(sys, sys, new MemoryBackupStore(), adminScope: false);
        FixOutcome outcome = executor.Apply(check, FixPlanner.Plan(check, sys).Ops);
        Assert.Equal(0, outcome.Applied);
        Assert.Empty(sys.Registry);
    }

    [Fact]
    public void A_refused_write_is_reported_and_leaves_no_undo_behind_that_would_mislead()
    {
        var sys = new FakeSystem().Set(Enabled, 1);
        sys.WriteDenied.Add(Enabled.ToTargetId());
        var executor = new FixExecutor(sys, sys, new MemoryBackupStore(), adminScope: false);
        FixOutcome outcome = executor.Apply(AdvertisingId, FixPlanner.Plan(AdvertisingId, sys).Ops);
        Assert.False(outcome.Success);
        Assert.Equal(RegData.Dword(1), sys.Registry[Enabled]);
    }

    [Fact]
    public void Disabling_a_service_stops_it_and_undo_restores_start_type_and_state()
    {
        Check check = Catalog.Find("bg.diagtrack")!;
        var sys = new FakeSystem();
        sys.Services["DiagTrack"] = new ServiceInfo(ReadState.Found, ServiceStart.Automatic, true);
        var executor = new FixExecutor(sys, sys, new MemoryBackupStore(), adminScope: true);

        executor.Apply(check, FixPlanner.Plan(check, sys).Ops);
        Assert.Equal(new ServiceInfo(ReadState.Found, ServiceStart.Disabled, false), sys.Services["DiagTrack"]);

        executor.Revert(check);
        Assert.Equal(new ServiceInfo(ReadState.Found, ServiceStart.Automatic, true), sys.Services["DiagTrack"]);
    }

    [Theory]
    [InlineData(RegKind.Dword, 42L, "")]
    [InlineData(RegKind.Qword, 864000000000L, "")]
    [InlineData(RegKind.String, 0L, "Deny")]
    [InlineData(RegKind.ExpandString, 0L, "%USERPROFILE%\\x")]
    [InlineData(RegKind.MultiString, 0L, "a\0b")]
    [InlineData(RegKind.Binary, 0L, "00FFA1")]
    public void Registry_data_survives_encoding(RegKind kind, long number, string text)
    {
        var data = new RegData(kind, number, text);
        Assert.True(RegData.TryDecode(data.Encode(), out RegData decoded));
        Assert.Equal(data, decoded);
    }

    [Fact]
    public void Registry_target_ids_round_trip()
    {
        var path = new RegPath(RegHive.LocalMachine, @"SOFTWARE\Microsoft\VSCommon\17.0\SQM", "OptIn", RegView.Wow32);
        Assert.True(FixExecutor.TryParseRegistryTarget(path.ToTargetId(), out RegPath parsed));
        Assert.Equal(path, parsed);
        Assert.False(FixExecutor.TryParseRegistryTarget("svc|DiagTrack", out _));
        Assert.False(FixExecutor.TryParseRegistryTarget("reg|HKXX|N|a|b", out _));
    }
}

public class FileProbeTests
{
    private const string VsCode = @"%APPDATA%\Code\User\settings.json";

    private static Verdict VsCodeVerdict(string? json)
    {
        var sys = new FakeSystem();
        if (json is not null) sys.File(VsCode, json);
        return new JsonFileProbe(VsCode, Catalog.InspectVsCodeSettings, WhenUnset.Exposed).Evaluate(sys).Verdict;
    }

    [Fact]
    public void VsCode_settings_with_comments_and_trailing_commas_are_read()
    {
        const string json = """
            {
                // my settings
                "editor.fontSize": 14,
                "telemetry.telemetryLevel": "off", /* quiet */
            }
            """;
        Assert.Equal(Verdict.Private, VsCodeVerdict(json));
    }

    [Theory]
    [InlineData("{ \"telemetry.telemetryLevel\": \"all\" }", Verdict.Exposed)]
    [InlineData("{ \"telemetry.telemetryLevel\": \"crash\" }", Verdict.Exposed)]
    [InlineData("{ \"telemetry.enableTelemetry\": false }", Verdict.Private)]
    [InlineData("{ \"telemetry.enableTelemetry\": true }", Verdict.Exposed)]
    [InlineData("{ \"telemetry.telemetryLevel\": 3 }", Verdict.Unknown)]
    [InlineData("{ }", Verdict.Exposed)]
    [InlineData("", Verdict.Exposed)]
    [InlineData("{ not json", Verdict.Unknown)]
    public void VsCode_telemetry_states(string json, Verdict expected)
    {
        Assert.Equal(expected, VsCodeVerdict(json));
    }

    [Fact]
    public void Missing_settings_file_means_the_default_applies()
    {
        Assert.Equal(Verdict.Exposed, VsCodeVerdict(null));
    }

    [Fact]
    public void A_byte_order_mark_does_not_break_parsing()
    {
        var sys = new FakeSystem();
        sys.Files[VsCode] = [0xEF, 0xBB, 0xBF, .. "{\"telemetry.telemetryLevel\":\"off\"}"u8];
        Assert.Equal(Verdict.Private, new JsonFileProbe(VsCode, Catalog.InspectVsCodeSettings, WhenUnset.Exposed).Evaluate(sys).Verdict);
    }

    [Theory]
    [InlineData("git_protocol: https\ntelemetry: disabled\n", true)]
    [InlineData("telemetry: enabled # default\n", false)]
    [InlineData("telemetry:   \"disabled\"\r\n", true)]
    [InlineData("hosts:\n  telemetry: disabled\n", null)]
    [InlineData("# telemetry: disabled\n", null)]
    public void Yaml_top_level_scalar(string yaml, bool? expected)
    {
        FileFinding? finding = Catalog.YamlScalar(yaml, "telemetry", v => v == "disabled" ? true : v == "enabled" ? false : null);
        Assert.Equal(expected, finding?.IsPrivate);
    }

    [Theory]
    [InlineData("[core]\ncollect_telemetry = false\n", true)]
    [InlineData("[core]\nCollect_Telemetry=no\n", true)]
    [InlineData("[core]\ncollect_telemetry = true\n", false)]
    [InlineData("[other]\ncollect_telemetry = false\n", null)]
    [InlineData("; comment\n[core]\noutput = json\n", null)]
    public void Ini_value(string ini, bool? expected)
    {
        FileFinding? finding = Catalog.IniValue(ini, "core", "collect_telemetry",
            v => v is "false" or "no" or "0" or "off" ? true : v is "true" or "yes" or "1" or "on" ? false : null);
        Assert.Equal(expected, finding?.IsPrivate);
    }

    [Theory]
    [InlineData("rsch.send.usage.stat:1.1:0:1574939222872", true)]
    [InlineData("eua:1.2:1:1;rsch.send.usage.stat:1.1:1:1574939222872;", false)]
    [InlineData("eua:1.2:1:1", null)]
    public void JetBrains_consent(string content, bool? expected)
    {
        Assert.Equal(expected, Catalog.InspectJetBrainsConsent(content)?.IsPrivate);
    }

    [Fact]
    public void Environment_opt_out_set_for_the_user_wins_over_the_machine()
    {
        Check check = Catalog.Find("apps.dotnet")!;
        var user = new RegPath(RegHive.CurrentUser, "Environment", "DOTNET_CLI_TELEMETRY_OPTOUT");
        var machine = new RegPath(RegHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "DOTNET_CLI_TELEMETRY_OPTOUT");

        Assert.Equal(Verdict.Exposed, check.Probes[0].Evaluate(new FakeSystem()).Verdict);
        Assert.Equal(Verdict.Private, check.Probes[0].Evaluate(new FakeSystem().Set(machine, "1")).Verdict);
        Assert.Equal(Verdict.Private, check.Probes[0].Evaluate(new FakeSystem().Set(user, "true")).Verdict);
        // A user variable of 0 overrides a machine variable of 1, exactly as in a real environment block.
        Assert.Equal(Verdict.Exposed, check.Probes[0].Evaluate(new FakeSystem().Set(user, "0").Set(machine, "1")).Verdict);
    }

    [Fact]
    public void A_policy_outranks_the_settings_file()
    {
        Check check = Catalog.Find("apps.vscode")!;
        var policy = new RegPath(RegHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\VSCode", "TelemetryLevel");

        var sys = new FakeSystem().File(VsCode, "{ \"telemetry.telemetryLevel\": \"all\" }").Set(policy, "off");
        ProbeResult r = check.Probes[0].Evaluate(sys);
        Assert.Equal(Verdict.Private, r.Verdict);
        Assert.True(r.Enforced);

        var forcedOn = new FakeSystem().File(VsCode, "{ \"telemetry.telemetryLevel\": \"off\" }").Set(policy, "all");
        Assert.Equal(Verdict.Exposed, check.Probes[0].Evaluate(forcedOn).Verdict);
    }
}
