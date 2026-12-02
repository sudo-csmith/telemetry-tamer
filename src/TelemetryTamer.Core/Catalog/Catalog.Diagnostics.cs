namespace TelemetryTamer.Core;

public static partial class Catalog
{
    private const string DataCollection = PolWin + "DataCollection";
    private const string DiagSettingsUri = "ms-settings:privacy-feedback";
    private const string DiagSettingsPath = "Settings > Privacy & security > Diagnostics & feedback";

    private static readonly RegPath TelemetryPolicy = Hklm(DataCollection, "AllowTelemetry");
    private static readonly RegPath TelemetryPolicyMdm = Hklm(DataCollection, "AllowTelemetry_PolicyManager");
    private static readonly RegPath TelemetryUserPolicy = Hkcu(@"Software\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
    private static readonly RegPath TelemetrySetting = Hklm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry");
    private static readonly RegPath TelemetryOptInLock = Hklm(DataCollection, "DisableTelemetryOptInSettingsUx");

    private static IEnumerable<Check> Diagnostics()
    {
        yield return new Check
        {
            Id = "diag.level",
            Title = "Diagnostic data level",
            Category = Category.Diagnostics,
            Tier = Tier.Essential,
            Summary =
                "How much diagnostic data Windows sends to Microsoft. \"Optional\" adds the websites you browse in Edge, " +
                "how you use apps and features, enhanced error reports and, with the inking option, what you type and write. " +
                "\"Required\" is the minimum on Home and Pro; a policy value of 0 (off) is only honoured on Enterprise, " +
                "Education and Server and behaves as Required elsewhere.",
            PrivateLabel = "Required only",
            ExposedLabel = "Optional data on",
            Probes =
            [
                new CustomProbe(EvaluateDiagnosticLevel)
                {
                    Planner = PlanDiagnosticLevel,
                    Fixes =
                    [
                        new SetRegistryValue(TelemetryPolicy, RegData.Dword(0)),
                        new SetRegistryValue(TelemetryPolicy, RegData.Dword(1)),
                    ],
                    Watched = [TelemetryPolicy, TelemetryPolicyMdm, TelemetryUserPolicy, TelemetrySetting, TelemetryOptInLock],
                },
            ],
            SettingsUri = DiagSettingsUri,
            SettingsPath = DiagSettingsPath + " > Send optional diagnostic data",
            DocUrl = DocDiagnosticData,
            AfterFixNote = "The fix sets the policy, so Settings will show the option as managed.",
        };

        yield return new Check
        {
            Id = "diag.tailored",
            Title = "Personalized offers (tailored experiences)",
            Category = Category.Diagnostics,
            Tier = Tier.Essential,
            Summary =
                "Lets Microsoft use your diagnostic data to personalize tips, ads and recommendations. " +
                "Newer builds call this \"Personalized offers\"; older ones \"Tailored experiences\".",
            Probes =
            [
                Reg(WhenUnset.NotSet,
                    Policy(Hkcu(@"Software\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData"), 1),
                    Toggle(Hkcu(Cv + "Privacy", "TailoredExperiencesWithDiagnosticDataEnabled"), 0).AsFix()),
                // 25H2 defines a second value for the renamed toggle and mirrors both in its privacy store.
                // Any of them saying "on" is reported.
                Reg(WhenUnset.NotApplicable,
                    Policy(Hkcu(@"Software\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData"), 1),
                    Toggle(Hkcu(Cv + "Privacy", "PersonalizedOffersEnabled"), 0)),
                Reg(WhenUnset.NotApplicable,
                    Policy(Hkcu(@"Software\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData"), 1),
                    Cpss("TailoredExperiencesWithDiagnosticDataEnabled")),
                Reg(WhenUnset.NotApplicable,
                    Policy(Hkcu(@"Software\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData"), 1),
                    Cpss("PersonalizedOffersEnabled")),
            ],
            SettingsUri = DiagSettingsUri,
            SettingsPath = DiagSettingsPath + " > Personalized offers",
            DocUrl = "https://support.microsoft.com/windows/diagnostics-feedback-and-privacy-in-windows-28808a2b-a31b-dd73-dcd3-4559a5199319",
        };

        yield return new Check
        {
            Id = "diag.inking-typing",
            Title = "Improve inking and typing",
            Category = Category.Diagnostics,
            Tier = Tier.Essential,
            Summary = "Sends samples of what you type and handwrite to Microsoft to improve language recognition and suggestions.",
            Probes =
            [
                Reg(WhenUnset.NotSet,
                    Policy(Hklm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput", "AllowLinguisticDataCollection"), 0),
                    Toggle(Hkcu(@"Software\Microsoft\Input\TIPC", "Enabled"), 0).AsFix()),
                Reg(WhenUnset.NotApplicable,
                    Policy(Hklm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput", "AllowLinguisticDataCollection"), 0),
                    Cpss("ImproveInkingAndTyping")),
            ],
            SettingsUri = DiagSettingsUri,
            SettingsPath = DiagSettingsPath + " > Improve inking and typing",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-textinput#allowlinguisticdatacollection",
        };

        yield return new Check
        {
            Id = "diag.feedback",
            Title = "Feedback requests",
            Category = Category.Diagnostics,
            Tier = Tier.Balanced,
            Summary = "Windows periodically asks you to rate features and send feedback through Feedback Hub. This is prompting only; it does not change how much diagnostic data is sent.",
            PrivateLabel = "Never",
            ExposedLabel = "Windows decides",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(DataCollection, "DoNotShowFeedbackNotifications"), 1),
                    Toggle(Hkcu(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod"), 0).AsFix()),
            ],
            SettingsUri = DiagSettingsUri,
            SettingsPath = DiagSettingsPath + " > Feedback frequency",
            DocUrl = DocManageConnections,
        };

        yield return new Check
        {
            Id = "diag.device-name",
            Title = "Device name in diagnostic data",
            Category = Category.Diagnostics,
            Tier = Tier.Essential,
            Summary = "Whether this PC's name is included in the diagnostic data sent to Microsoft. It is left out unless a policy turns it on.",
            PrivateLabel = "Not sent",
            ExposedLabel = "Sent",
            Probes =
            [
                Reg(WhenUnset.Private, PolicyForces(Hklm(DataCollection, "AllowDeviceNameInTelemetry"), 0).AsFix()),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy#allowdevicenameindiagnosticdata",
        };

        yield return new Check
        {
            Id = "diag.limit-logs-dumps",
            Title = "Limit diagnostic logs and crash dumps",
            Category = Category.Diagnostics,
            Tier = Tier.Max,
            Summary =
                "Two policies that stop Windows uploading extra diagnostic logs and full memory dumps. They only matter while " +
                "optional diagnostic data is on, so with \"Required only\" they are a safeguard against the level being raised later.",
            PrivateLabel = "Limited",
            ExposedLabel = "Not limited",
            UnsetLabel = "Not limited",
            Probes =
            [
                Reg(WhenUnset.Exposed, Policy(Hklm(DataCollection, "LimitDiagnosticLogCollection"), 1).AsFix()),
                Reg(WhenUnset.Exposed, Policy(Hklm(DataCollection, "LimitDumpCollection"), 1).AsFix()),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-system#limitdiagnosticlogcollection",
        };

        yield return new Check
        {
            Id = "diag.error-reporting",
            Title = "Windows Error Reporting",
            Category = Category.Diagnostics,
            Tier = Tier.Max,
            Summary = "Sends crash and hang reports to Microsoft. At the Required level these contain crash metadata but not memory dumps.",
            Tradeoff = "Microsoft does not receive reports of crashes on this PC, and Windows cannot look up known solutions for them.",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(PolWin + "Windows Error Reporting", "Disabled"), 1).AsFix(),
                    Policy(Hkcu(@"Software\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled"), 1),
                    new Source(Hklm(@"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled"), Match.Number(1), SourceKind.Setting, OnMismatch.Continue, RegData.Dword(1)),
                    new Source(Hkcu(@"Software\Microsoft\Windows\Windows Error Reporting", "Disabled"), Match.Number(1), SourceKind.Setting, OnMismatch.Continue, RegData.Dword(1))),
            ],
            DocUrl = "https://learn.microsoft.com/windows/win32/wer/wer-settings",
        };

        yield return new Check
        {
            Id = "diag.ceip",
            Title = "Customer Experience Improvement Program",
            Category = Category.Diagnostics,
            Tier = Tier.Balanced,
            Summary =
                "A legacy usage-data program. Windows 11 still ships its policy and scheduled tasks, and the application " +
                "compatibility telemetry settings are documented as depending on it.",
            PrivateLabel = "Opted out",
            ExposedLabel = "Opted in",
            UnsetLabel = "Not opted out",
            Probes =
            [
                Reg(WhenUnset.Exposed, PolicyForces(Hklm(@"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable"), 0).AsFix()),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-icm",
        };

        yield return new Check
        {
            Id = "diag.app-telemetry",
            Title = "Application compatibility telemetry",
            Category = Category.Diagnostics,
            Tier = Tier.Balanced,
            Summary = "The Application Telemetry engine and Inventory Collector record which programs you run and install, and report them to Microsoft for compatibility analysis.",
            UnsetLabel = "On (default)",
            Probes =
            [
                Reg(WhenUnset.Exposed, PolicyForces(Hklm(PolWin + "AppCompat", "AITEnable"), 0).AsFix()),
                Reg(WhenUnset.Exposed, Policy(Hklm(PolWin + "AppCompat", "DisableInventory"), 1).AsFix()),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-appcompat",
        };

        yield return new Check
        {
            Id = "diag.app-inventory",
            Title = "App and device inventory",
            Category = Category.Diagnostics,
            Tier = Tier.Balanced,
            Summary = "Added in Windows 11 24H2: traces app installs, samples which system APIs apps call, and records each app's footprint, for upload as compatibility data.",
            AppliesWhen = MinBuild(26100),
            Probes =
            [
                Reg(WhenUnset.Exposed, Policy(Hklm(PolWin + "AppCompat", "DisableInstallTracing"), 1).AsFix()),
                Reg(WhenUnset.Exposed, Policy(Hklm(PolWin + "AppCompat", "DisableAPISampling"), 1).AsFix()),
                Reg(WhenUnset.Exposed, Policy(Hklm(PolWin + "AppCompat", "DisableApplicationFootprint"), 1).AsFix()),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-appdeviceinventory",
        };

        yield return new Check
        {
            Id = "diag.msrt",
            Title = "Malicious Software Removal Tool reports",
            Category = Category.Diagnostics,
            Tier = Tier.Max,
            Summary = "After its monthly scan, the Malicious Software Removal Tool reports what it found and removed to Microsoft.",
            Tradeoff = "Microsoft's malware statistics lose this PC's reports. The scan itself still runs.",
            PrivateLabel = "Not reported",
            ExposedLabel = "Reported",
            Probes =
            [
                Reg(WhenUnset.Exposed, Policy(Hklm(@"SOFTWARE\Policies\Microsoft\MRT", "DontReportInfectionInformation"), 1).AsFix()),
            ],
            DocUrl = DocManageConnections,
        };

        yield return new Check
        {
            Id = "diag.defender-samples",
            Title = "Automatic sample submission (Defender)",
            Category = Category.Diagnostics,
            Tier = Tier.Max,
            Summary = "Microsoft Defender uploads suspicious files from this PC to Microsoft for analysis without asking first.",
            Tradeoff =
                "This is a security feature: turning it off slows Defender's response to new malware. Microsoft recommends leaving it on. " +
                "Tamper Protection blocks changing it outside Windows Security, so there is no automatic fix.",
            PrivateLabel = "Asks first or never",
            ExposedLabel = "Automatic",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    new Source(Hklm(@"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "SubmitSamplesConsent"), Match.Number(0, 2), SourceKind.Policy, OnMismatch.Exposed, null),
                    new Source(Hklm(@"SOFTWARE\Microsoft\Windows Defender\Spynet", "SubmitSamplesConsent"), Match.Number(0, 2), SourceKind.Setting, OnMismatch.Exposed, null)),
            ],
            ManualFix = "Open Windows Security > Virus & threat protection > Manage settings, and turn off \"Automatic sample submission\".",
            SettingsUri = "windowsdefender://threatsettings",
            SettingsPath = "Windows Security > Virus & threat protection > Manage settings",
            DocUrl = "https://learn.microsoft.com/defender-endpoint/enable-cloud-protection-microsoft-defender-antivirus",
        };
    }

    /// <summary>
    /// The effective diagnostic level. A policy is a ceiling: the user's own choice still applies
    /// beneath it unless the opt-in control is locked. With nothing configured Windows sends
    /// required data only.
    /// </summary>
    private static ProbeResult EvaluateDiagnosticLevel(ISystemReader sys)
    {
        var evidence = new List<Evidence>(5);
        bool unreadable = false;

        long? Read(RegPath path)
        {
            RegRead r = sys.ReadValue(path);
            string where = path.ToString();
            switch (r.State)
            {
                case ReadState.Missing:
                    evidence.Add(new Evidence(where, "not set"));
                    return null;
                case ReadState.Found when r.Data.IsNumber:
                    evidence.Add(new Evidence(where, r.Data.Display, Decisive: true));
                    return r.Data.Number;
                case ReadState.Found:
                    evidence.Add(new Evidence(where, r.Data.Display + " (unexpected type, ignored by Windows)"));
                    return null;
                default:
                    evidence.Add(new Evidence(where, "access denied"));
                    unreadable = true;
                    return null;
            }
        }

        static long? Lowest(long? a, long? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);

        long? ceiling = Lowest(Lowest(Read(TelemetryPolicy), Read(TelemetryPolicyMdm)), Read(TelemetryUserPolicy));
        long? chosen = Read(TelemetrySetting);
        bool locked = Read(TelemetryOptInLock) == 1;

        if (unreadable)
        {
            return new ProbeResult { Verdict = Verdict.Unknown, StateText = "Could not be read", Evidence = evidence };
        }

        long level;
        bool enforced = false;
        bool fromDefault = false;
        if (ceiling is { } cap)
        {
            bool userWentLower = !locked && chosen is { } own && own < cap;
            level = userWentLower ? chosen!.Value : cap;
            enforced = !userWentLower;
        }
        else if (chosen is { } own)
        {
            level = own;
        }
        else
        {
            level = 1;
            fromDefault = true;
        }

        // 0 is only honoured on Enterprise, Education and Server. "Enhanced" (2) no longer exists on Windows 11.
        if (level <= 0) level = sys.Os.SupportsDiagnosticDataOff ? 0 : 1;
        if (level == 2 && sys.Os.IsWindows11) level = 1;
        if (level > 3) level = 3;

        string label = level switch
        {
            0 => "Off",
            1 => "Required only",
            2 => "Enhanced",
            _ => "Optional data on",
        };
        if (enforced) label += " (policy)";
        else if (fromDefault) label += " (default)";

        return new ProbeResult
        {
            Verdict = level <= 1 ? Verdict.Private : Verdict.Exposed,
            Enforced = enforced,
            FromDefault = fromDefault,
            StateText = label,
            Evidence = evidence,
        };
    }

    private static IReadOnlyList<FixOp>? PlanDiagnosticLevel(ISystemReader sys)
    {
        ProbeResult r = EvaluateDiagnosticLevel(sys);
        if (r.Verdict == Verdict.Private) return [];
        if (r.Verdict == Verdict.Unknown) return null;
        // The lowest value the edition honours. The machine policy caps everything else.
        long target = sys.Os.SupportsDiagnosticDataOff ? 0 : 1;
        return [new SetRegistryValue(TelemetryPolicy, RegData.Dword(target))];
    }
}
