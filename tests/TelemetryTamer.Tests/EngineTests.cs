using TelemetryTamer.Core;

namespace TelemetryTamer.Tests;

public class RegistryProbeTests
{
    private static readonly RegPath PolicyPath = new(RegHive.LocalMachine, @"SOFTWARE\Policies\Test", "Disable");
    private static readonly RegPath TogglePath = new(RegHive.CurrentUser, @"Software\Test", "Enabled");

    private static RegistryProbe Probe(WhenUnset whenUnset = WhenUnset.Exposed) => new(whenUnset,
        new Source(PolicyPath, Match.Number(1), SourceKind.Policy, OnMismatch.Continue, RegData.Dword(1)),
        new Source(TogglePath, Match.Number(0), SourceKind.Setting, OnMismatch.Exposed, RegData.Dword(0)).AsFix());

    [Fact]
    public void Toggle_off_is_private()
    {
        ProbeResult r = Probe().Evaluate(new FakeSystem().Set(TogglePath, 0));
        Assert.Equal(Verdict.Private, r.Verdict);
        Assert.False(r.Enforced);
        Assert.False(r.FromDefault);
    }

    [Fact]
    public void Toggle_on_is_exposed()
    {
        Assert.Equal(Verdict.Exposed, Probe().Evaluate(new FakeSystem().Set(TogglePath, 1)).Verdict);
    }

    [Fact]
    public void Policy_overrides_a_toggle_that_is_on()
    {
        ProbeResult r = Probe().Evaluate(new FakeSystem().Set(PolicyPath, 1).Set(TogglePath, 1));
        Assert.Equal(Verdict.Private, r.Verdict);
        Assert.True(r.Enforced);
    }

    [Fact]
    public void Policy_with_no_opinion_falls_through_to_the_toggle()
    {
        Assert.Equal(Verdict.Exposed, Probe().Evaluate(new FakeSystem().Set(PolicyPath, 0).Set(TogglePath, 1)).Verdict);
        Assert.Equal(Verdict.Private, Probe().Evaluate(new FakeSystem().Set(PolicyPath, 0).Set(TogglePath, 0)).Verdict);
    }

    [Theory]
    [InlineData(WhenUnset.Private, Verdict.Private)]
    [InlineData(WhenUnset.Exposed, Verdict.Exposed)]
    [InlineData(WhenUnset.NotSet, Verdict.Unknown)]
    [InlineData(WhenUnset.NotApplicable, Verdict.NotApplicable)]
    public void Nothing_configured_uses_the_declared_default(WhenUnset whenUnset, Verdict expected)
    {
        ProbeResult r = Probe(whenUnset).Evaluate(new FakeSystem());
        Assert.Equal(expected, r.Verdict);
        Assert.True(r.FromDefault);
    }

    [Fact]
    public void Unexpected_value_type_is_unknown_not_a_guess()
    {
        var sys = new FakeSystem().Set(TogglePath, "0");
        Assert.Equal(Verdict.Unknown, Probe().Evaluate(sys).Verdict);
    }

    [Fact]
    public void Unreadable_policy_makes_the_result_unknown_even_if_the_toggle_is_off()
    {
        var sys = new FakeSystem().Set(TogglePath, 0);
        sys.Denied.Add(PolicyPath);
        Assert.Equal(Verdict.Unknown, Probe().Evaluate(sys).Verdict);
        Assert.Null(Probe().PlanFix(sys));
    }

    [Fact]
    public void Undecided_store_value_has_no_opinion()
    {
        var store = new RegPath(RegHive.CurrentUser, @"Software\Store", "Value");
        var probe = new RegistryProbe(WhenUnset.NotApplicable,
            new Source(store, Match.Number(0), SourceKind.Setting, OnMismatch.Continue, RegData.Dword(0)) { ExposedWhen = Match.Number(1) });

        Assert.Equal(Verdict.Private, probe.Evaluate(new FakeSystem().Set(store, 0)).Verdict);
        Assert.Equal(Verdict.Exposed, probe.Evaluate(new FakeSystem().Set(store, 1)).Verdict);
        Assert.Equal(Verdict.NotApplicable, probe.Evaluate(new FakeSystem().Set(store, 2)).Verdict);
    }

    [Fact]
    public void Fix_writes_the_preferred_source()
    {
        var plan = Probe().PlanFix(new FakeSystem().Set(TogglePath, 1));
        Assert.Equal([new SetRegistryValue(TogglePath, RegData.Dword(0))], plan);
    }

    [Fact]
    public void Fix_for_an_unset_value_still_writes_the_preferred_source()
    {
        var plan = Probe(WhenUnset.NotSet).PlanFix(new FakeSystem());
        Assert.Equal([new SetRegistryValue(TogglePath, RegData.Dword(0))], plan);
    }

    [Fact]
    public void Fix_changes_the_policy_when_the_policy_is_what_forces_it_on()
    {
        var forcing = new RegistryProbe(WhenUnset.Exposed,
            new Source(PolicyPath, Match.Number(1), SourceKind.Policy, OnMismatch.Exposed, RegData.Dword(1)),
            new Source(TogglePath, Match.Number(0), SourceKind.Setting, OnMismatch.Exposed, RegData.Dword(0)).AsFix());

        var plan = forcing.PlanFix(new FakeSystem().Set(PolicyPath, 0).Set(TogglePath, 0));
        Assert.Equal([new SetRegistryValue(PolicyPath, RegData.Dword(1))], plan);
    }

    [Fact]
    public void Nothing_to_fix_when_already_private()
    {
        Assert.Empty(Probe().PlanFix(new FakeSystem().Set(TogglePath, 0))!);
    }

    [Fact]
    public void Text_match_ignores_case_and_whitespace()
    {
        var path = new RegPath(RegHive.CurrentUser, "Environment", "OPTOUT");
        var probe = new RegistryProbe(WhenUnset.Exposed,
            new Source(path, Match.Text("1", "true"), SourceKind.Setting, OnMismatch.Exposed, RegData.Sz("1")));
        Assert.Equal(Verdict.Private, probe.Evaluate(new FakeSystem().Set(path, " TRUE ")).Verdict);
        Assert.Equal(Verdict.Exposed, probe.Evaluate(new FakeSystem().Set(path, "0")).Verdict);
    }
}

public class ServiceAndTaskProbeTests
{
    [Fact]
    public void Service_must_be_disabled_to_be_private()
    {
        var probe = new ServiceProbe("DiagTrack", "Telemetry");
        var sys = new FakeSystem();
        Assert.Equal(Verdict.NotApplicable, probe.Evaluate(sys).Verdict);

        sys.Services["DiagTrack"] = new ServiceInfo(ReadState.Found, ServiceStart.Automatic, true);
        Assert.Equal(Verdict.Exposed, probe.Evaluate(sys).Verdict);

        sys.Services["DiagTrack"] = new ServiceInfo(ReadState.Found, ServiceStart.Manual, false);
        Assert.Equal(Verdict.Exposed, probe.Evaluate(sys).Verdict);

        sys.Services["DiagTrack"] = new ServiceInfo(ReadState.Found, ServiceStart.Disabled, false);
        Assert.Equal(Verdict.Private, probe.Evaluate(sys).Verdict);
    }

    [Fact]
    public void Missing_task_is_not_a_finding()
    {
        var probe = new TaskProbe(@"\Microsoft\Windows\X\Task");
        var sys = new FakeSystem();
        Assert.Equal(Verdict.NotApplicable, probe.Evaluate(sys).Verdict);
        Assert.Empty(probe.PlanFix(sys)!);

        sys.Tasks[@"\Microsoft\Windows\X\Task"] = new TaskInfo(ReadState.Found, true);
        Assert.Equal(Verdict.Exposed, probe.Evaluate(sys).Verdict);
        Assert.Equal([new SetTaskEnabled(@"\Microsoft\Windows\X\Task", false)], probe.PlanFix(sys));
    }
}

public class DiagnosticLevelTests
{
    private static readonly RegPath Policy = new(RegHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
    private static readonly RegPath Setting = new(RegHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry");
    private static readonly RegPath Lock = new(RegHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DisableTelemetryOptInSettingsUx");

    private static CheckResult Evaluate(FakeSystem sys) =>
        Scanner.Evaluate(Catalog.Find("diag.level")!, sys, Tier.Max, new HashSet<string>());

    [Fact]
    public void Nothing_configured_means_required_data_only()
    {
        CheckResult r = Evaluate(new FakeSystem());
        Assert.Equal(Verdict.Private, r.Verdict);
        Assert.Equal("Required only (default)", r.State);
    }

    [Fact]
    public void Policy_zero_on_Pro_is_reported_as_required_not_off()
    {
        CheckResult r = Evaluate(new FakeSystem().Set(Policy, 0));
        Assert.Equal(Verdict.Private, r.Verdict);
        Assert.Equal("Required only (policy)", r.State);
    }

    [Fact]
    public void Policy_zero_on_Enterprise_is_off()
    {
        var sys = new FakeSystem { Os = new OsInfo(26200, 1, "25H2", "Enterprise", "Windows 10 Enterprise") }.Set(Policy, 0);
        Assert.Equal("Off (policy)", Evaluate(sys).State);
    }

    [Fact]
    public void Optional_data_chosen_in_Settings_is_exposed_and_fixable()
    {
        var sys = new FakeSystem().Set(Setting, 3);
        CheckResult r = Evaluate(sys);
        Assert.Equal(Verdict.Exposed, r.Verdict);

        FixPlan plan = FixPlanner.Plan(Catalog.Find("diag.level")!, sys);
        Assert.Equal([new SetRegistryValue(Policy, RegData.Dword(1))], plan.Ops);
        Assert.True(plan.NeedsAdmin);
    }

    [Fact]
    public void A_policy_is_a_ceiling_the_user_can_go_below()
    {
        Assert.Equal(Verdict.Private, Evaluate(new FakeSystem().Set(Policy, 3).Set(Setting, 1)).Verdict);
        Assert.Equal(Verdict.Exposed, Evaluate(new FakeSystem().Set(Policy, 3)).Verdict);
        // ...unless the opt-in control is locked.
        Assert.Equal(Verdict.Exposed, Evaluate(new FakeSystem().Set(Policy, 3).Set(Setting, 1).Set(Lock, 1)).Verdict);
    }

    [Fact]
    public void A_policy_of_required_wins_over_a_setting_of_optional()
    {
        CheckResult r = Evaluate(new FakeSystem().Set(Policy, 1).Set(Setting, 3));
        Assert.Equal(Verdict.Private, r.Verdict);
        Assert.True(r.Enforced);
    }

    [Fact]
    public void Enhanced_no_longer_exists_on_Windows_11()
    {
        Assert.Equal(Verdict.Private, Evaluate(new FakeSystem().Set(Setting, 2)).Verdict);
        var windows10 = new FakeSystem { Os = new OsInfo(19045, 1, "22H2", "Professional", "Windows 10 Pro") }.Set(Setting, 2);
        Assert.Equal(Verdict.Exposed, Evaluate(windows10).Verdict);
    }
}

public class ScannerTests
{
    private static readonly RegPath Toggle = new(RegHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs");

    [Fact]
    public void A_check_outside_the_profile_does_not_need_attention()
    {
        var sys = new FakeSystem().Set(Toggle, 1);
        ScanResult balanced = Scanner.Scan(Catalog.All, sys, Tier.Balanced, new HashSet<string>(), DateTime.UtcNow);
        ScanResult essential = Scanner.Scan(Catalog.All, sys, Tier.Essential, new HashSet<string>(), DateTime.UtcNow);

        Assert.True(balanced.Results.Single(r => r.Check.Id == "ads.app-launch-tracking").NeedsAttention);
        CheckResult underEssential = essential.Results.Single(r => r.Check.Id == "ads.app-launch-tracking");
        Assert.Equal(Verdict.Exposed, underEssential.Verdict);
        Assert.False(underEssential.NeedsAttention);
    }

    [Fact]
    public void An_ignored_check_does_not_need_attention()
    {
        var sys = new FakeSystem().Set(Toggle, 1);
        ScanResult scan = Scanner.Scan(Catalog.All, sys, Tier.Max, new HashSet<string> { "ads.app-launch-tracking" }, DateTime.UtcNow);
        CheckResult r = scan.Results.Single(x => x.Check.Id == "ads.app-launch-tracking");
        Assert.True(r.Ignored);
        Assert.False(r.NeedsAttention);
    }

    [Fact]
    public void A_setting_switched_back_on_is_a_regression()
    {
        var sys = new FakeSystem().Set(Toggle, 0);
        ScanResult before = Scanner.Scan(Catalog.All, sys, Tier.Max, new HashSet<string>(), DateTime.UtcNow);

        sys.Set(Toggle, 1);
        ScanResult after = Scanner.Scan(Catalog.All, sys, Tier.Max, new HashSet<string>(), DateTime.UtcNow);
        ScanDiff diff = ScanDiff.Compute(before.ToSnapshot(), after);

        Assert.Equal(["ads.app-launch-tracking"], diff.Regressed.Select(r => r.Check.Id));
        Assert.Empty(diff.Appeared);
        Assert.True(diff.HasNewProblems);

        ScanDiff back = ScanDiff.Compute(after.ToSnapshot(), before);
        Assert.Equal(["ads.app-launch-tracking"], back.Resolved.Select(r => r.Check.Id));
        Assert.False(back.HasNewProblems);
    }

    [Fact]
    public void The_first_scan_reports_no_changes()
    {
        ScanResult scan = Scanner.Scan(Catalog.All, new FakeSystem().Set(Toggle, 1), Tier.Max, new HashSet<string>(), DateTime.UtcNow);
        Assert.False(ScanDiff.Compute(null, scan).HasNewProblems);
    }

    [Fact]
    public void A_feature_that_appears_after_an_update_is_reported()
    {
        // The Copilot app is not installed, then an update installs it.
        var sys = new FakeSystem();
        ScanResult before = Scanner.Scan(Catalog.All, sys, Tier.Max, new HashSet<string>(), DateTime.UtcNow);
        Assert.Equal(Verdict.Private, before.Results.Single(r => r.Check.Id == "ai.copilot-app").Verdict);

        sys.Paths.Add(@"%LOCALAPPDATA%\Packages\Microsoft.Copilot_8wekyb3d8bbwe");
        ScanResult after = Scanner.Scan(Catalog.All, sys, Tier.Max, new HashSet<string>(), DateTime.UtcNow);
        Assert.Contains("ai.copilot-app", ScanDiff.Compute(before.ToSnapshot(), after).Regressed.Select(r => r.Check.Id));
    }

    [Fact]
    public void A_check_new_to_the_catalog_is_not_reported_as_a_change()
    {
        var sys = new FakeSystem().Set(Toggle, 1);
        ScanResult scan = Scanner.Scan(Catalog.All, sys, Tier.Max, new HashSet<string>(), DateTime.UtcNow);
        Dictionary<string, Verdict> older = scan.ToSnapshot();
        older.Remove("ads.app-launch-tracking");
        Assert.DoesNotContain("ads.app-launch-tracking", ScanDiff.Compute(older, scan).Appeared.Select(r => r.Check.Id));
    }

    [Fact]
    public void Snapshot_survives_a_round_trip()
    {
        ScanResult scan = Scanner.Scan(Catalog.All, new FakeSystem().Set(Toggle, 1), Tier.Max, new HashSet<string>(), DateTime.UtcNow);
        Dictionary<string, Verdict> snapshot = scan.ToSnapshot();
        Dictionary<string, Verdict>? decoded = SnapshotCodec.Decode(SnapshotCodec.Encode(snapshot));
        Assert.Equal(snapshot.OrderBy(p => p.Key), decoded!.OrderBy(p => p.Key));
        Assert.Null(SnapshotCodec.Decode(""));
        Assert.Null(SnapshotCodec.Decode("garbage"));
    }

    [Fact]
    public void Software_that_is_not_installed_is_not_applicable()
    {
        ScanResult scan = Scanner.Scan(Catalog.All, new FakeSystem(), Tier.Max, new HashSet<string>(), DateTime.UtcNow);
        Assert.All(scan.Results.Where(r => r.Check.Category is Category.Edge or Category.Office or Category.Apps),
            r => Assert.Equal(Verdict.NotApplicable, r.Verdict));
    }
}

public class UpdateEventFilterTests
{
    private static string Event(string title, string service = "{7971f918-a847-4430-9279-4a52d1efe18d}") =>
        "<Event><System><EventID>19</EventID></System><EventData><Data Name='updateTitle'>" + title + "</Data>" +
        "<Data Name='updateGuid'>{00000000-0000-0000-0000-000000000001}</Data><Data Name='serviceGuid'>" + service + "</Data></EventData></Event>";

    [Theory]
    [InlineData("Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.400.0.0) - Current Channel (Broad)")]
    [InlineData("9ZZZZZZZZZZ1-Contoso.SampleApp")]
    [InlineData("Definition Update for Windows Defender")]
    public void Definition_and_Store_updates_are_ignored(string title)
    {
        Assert.Null(UpdateEventFilter.Classify(Event(title)));
    }

    [Fact]
    public void Store_service_is_ignored_whatever_the_title()
    {
        Assert.Null(UpdateEventFilter.Classify(Event("Something", "{855E8A7C-ECB4-4CA3-B045-1DFA50104289}")));
    }

    [Theory]
    [InlineData("2026-01 Cumulative Update for Windows 11 Version 25H2 for x64-based Systems (KB5000001)")]
    [InlineData("Windows 11, version 25H2")]
    [InlineData("2026-01 .NET 8.0.30 Security Update for x64 Client (KB5000002)")]
    public void Real_updates_trigger_a_rescan(string title)
    {
        Assert.Equal(title, UpdateEventFilter.Classify(Event(title)));
    }

    [Fact]
    public void Entities_in_titles_are_decoded()
    {
        Assert.Equal("Feature & Quality <update>", UpdateEventFilter.Classify(Event("Feature &amp; Quality &lt;update&gt;")));
    }

    [Fact]
    public void Empty_input_is_ignored()
    {
        Assert.Null(UpdateEventFilter.Classify(""));
    }
}
