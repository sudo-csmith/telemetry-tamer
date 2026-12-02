using System.Text.Json;

namespace TelemetryTamer.Core;

public static partial class Catalog
{
    // ------------------------------------------------------------------------------------------
    // Microsoft Edge
    //
    // Edge keeps its own settings in a profile file whose layout Microsoft does not document, so
    // these checks look at policies only. Without a policy the real state is whatever the user
    // chose inside Edge, which is reported as "Not enforced". Edge reads machine policy first,
    // then user policy.
    // ------------------------------------------------------------------------------------------

    private const string EdgeKey = @"SOFTWARE\Policies\Microsoft\Edge";
    private const string EdgeUserKey = @"Software\Policies\Microsoft\Edge";
    private const string EdgeDocs = "https://learn.microsoft.com/deployedge/microsoft-edge-policies";
    private const string EdgeManagedNote = "Setting an Edge policy makes Edge show \"Your browser is managed by your organization\".";

    private static readonly Func<ISystemReader, bool> EdgeInstalled = AnyPath(
        @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe",
        @"%ProgramFiles%\Microsoft\Edge\Application\msedge.exe");

    /// <summary>An Edge policy that is private at one value. Other values force the feature on unless stated.</summary>
    private static Probe EdgePolicy(string name, long privateValue = 0, bool otherValuesForceOn = true)
    {
        Source machine = otherValuesForceOn
            ? PolicyForces(Hklm(EdgeKey, name), privateValue)
            : Policy(Hklm(EdgeKey, name), privateValue);
        Source user = otherValuesForceOn
            ? PolicyForces(Hkcu(EdgeUserKey, name), privateValue)
            : Policy(Hkcu(EdgeUserKey, name), privateValue);
        return Reg(WhenUnset.Exposed, machine.AsFix(), user);
    }

    private static Check EdgeCheck(string id, string title, Tier tier, string summary, string? tradeoff, params Probe[] probes) => new()
    {
        Id = id,
        Title = title,
        Category = Category.Edge,
        Tier = tier,
        Summary = summary,
        Tradeoff = tradeoff is null ? EdgeManagedNote : tradeoff + " " + EdgeManagedNote,
        UnsetLabel = "Not enforced",
        AppliesWhen = EdgeInstalled,
        Probes = probes,
        SettingsPath = "edge://settings/privacy (or edge://policy to see what is enforced)",
        DocUrl = EdgeDocs,
    };

    private static IEnumerable<Check> Edge()
    {
        yield return new Check
        {
            Id = "edge.diagnostic-data",
            Title = "Edge diagnostic data",
            Category = Category.Edge,
            Tier = Tier.Essential,
            Summary =
                "How much usage and browsing data Edge sends to Microsoft. Optional data includes the sites you visit. " +
                "Without an Edge policy, Edge follows the Windows diagnostic data level; in the European Economic Area it uses its own setting instead, which this app cannot read.",
            Tradeoff = EdgeManagedNote,
            PrivateLabel = "Required or off",
            ExposedLabel = "Optional data on",
            AppliesWhen = EdgeInstalled,
            Probes =
            [
                new FirstConfiguredProbe(
                    Reg(WhenUnset.Exposed,
                        new Source(Hklm(EdgeKey, "DiagnosticData"), Match.AtMost(1), SourceKind.Policy, OnMismatch.Exposed, RegData.Dword(0)).AsFix(),
                        new Source(Hkcu(EdgeUserKey, "DiagnosticData"), Match.AtMost(1), SourceKind.Policy, OnMismatch.Exposed, RegData.Dword(0))),
                    new CustomProbe(sys =>
                    {
                        ProbeResult windows = EvaluateDiagnosticLevel(sys);
                        return new ProbeResult
                        {
                            Verdict = windows.Verdict,
                            StateText = windows.Verdict switch
                            {
                                Verdict.Private => "Follows Windows: required only",
                                Verdict.Exposed => "Follows Windows: optional data on",
                                _ => "Could not be read",
                            },
                            Evidence = windows.Evidence,
                        };
                    })
                    {
                        Watched = [TelemetryPolicy, TelemetryPolicyMdm, TelemetryUserPolicy, TelemetrySetting, TelemetryOptInLock],
                    }),
            ],
            SettingsPath = "edge://settings/privacy > Optional diagnostic data",
            DocUrl = "https://learn.microsoft.com/deployedge/microsoft-edge-browser-policies/diagnosticdata",
        };

        yield return EdgeCheck("edge.personalization", "Personalization from browsing data", Tier.Balanced,
            "Lets Microsoft save your browsing history, favorites and usage to personalize Edge, ads, search, shopping and news.",
            null,
            EdgePolicy("PersonalizationReportingEnabled", otherValuesForceOn: false));

        yield return EdgeCheck("edge.shopping", "Shopping assistant", Tier.Balanced,
            "Sends the shopping pages you visit to Microsoft to look up price comparisons, coupons and rebates.",
            "Edge stops offering coupons and price history.",
            EdgePolicy("EdgeShoppingAssistantEnabled"));

        yield return EdgeCheck("edge.recommendations", "Recommendations and promotions", Tier.Balanced,
            "Edge shows recommendations, feature promotions and \"spotlight\" suggestions from Microsoft, in the browser and as notifications.",
            null,
            EdgePolicy("ShowRecommendationsEnabled"),
            EdgePolicy("SpotlightExperiencesAndRecommendationsEnabled"));

        yield return EdgeCheck("edge.search-telemetry", "Search results telemetry", Tier.Balanced,
            "Reports the searches you make on other search engines, and the results you click, to Microsoft to improve Bing.",
            null,
            EdgePolicy("Edge3PSerpTelemetryEnabled"));

        yield return EdgeCheck("edge.search-suggestions", "Address bar suggestions", Tier.Max,
            "Sends what you type in the address bar to your search provider as you type, and includes typed text and visited URLs in telemetry.",
            "The address bar suggests only from your history and favorites.",
            EdgePolicy("SearchSuggestEnabled"));

        yield return EdgeCheck("edge.error-services", "Navigation error web services", Tier.Max,
            "When a page fails to load, Edge contacts Microsoft services to check connectivity and suggest similar addresses, which sends them the address you tried.",
            "Error pages no longer suggest alternative sites.",
            EdgePolicy("ResolveNavigationErrorsUseWebService"),
            EdgePolicy("AlternateErrorPagesEnabled"));

        yield return EdgeCheck("edge.tab-services", "Tab organization service", Tier.Max,
            "Sends the addresses and titles of your open tabs to a Microsoft service that suggests tab groups.",
            "Automatic tab group suggestions are unavailable.",
            EdgePolicy("TabServicesEnabled"));

        yield return EdgeCheck("edge.typing-services", "Text prediction and online proofing", Tier.Max,
            "Sends text you type into web pages to Microsoft for writing predictions and for Microsoft Editor's spelling and grammar checks.",
            "Spell checking falls back to the local dictionary and text predictions stop.",
            EdgePolicy("TextPredictionEnabled"),
            EdgePolicy("MicrosoftEditorProofingEnabled"));

        yield return EdgeCheck("edge.visual-search", "Visual search", Tier.Max,
            "Offers to search for images on web pages with Bing, which uploads the image you pick.",
            "The visual search button on images is removed.",
            EdgePolicy("VisualSearchEnabled"));

        yield return EdgeCheck("edge.history-ai", "AI-powered history search", Tier.Max,
            "Indexes the content of pages you visit so you can search your history in natural language.",
            "History search matches titles and addresses only.",
            EdgePolicy("EdgeHistoryAISearchEnabled"));

        yield return EdgeCheck("edge.new-tab-content", "New tab page feed", Tier.Max,
            "Loads Microsoft's personalized news and advertising feed on every new tab.",
            "The new tab page shows no Microsoft content.",
            EdgePolicy("NewTabPageContentEnabled"));

        yield return new Check
        {
            Id = "edge.experimentation",
            Title = "Experimentation service",
            Category = Category.Edge,
            Tier = Tier.Max,
            Summary = "Edge regularly contacts Microsoft to enrol the browser in experiments that change features on your PC. On unmanaged PCs it receives experiments and configurations.",
            Tradeoff = "The fix keeps configuration downloads, which Microsoft uses to deliver compatibility fixes, and stops experiments. " + EdgeManagedNote,
            PrivateLabel = "No experiments",
            ExposedLabel = "Experiments on",
            UnsetLabel = "Not enforced",
            AppliesWhen = EdgeInstalled,
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    new Source(Hklm(EdgeKey, "ExperimentationAndConfigurationServiceControl"), Match.AtMost(1), SourceKind.Policy, OnMismatch.Exposed, RegData.Dword(1)).AsFix(),
                    new Source(Hkcu(EdgeUserKey, "ExperimentationAndConfigurationServiceControl"), Match.AtMost(1), SourceKind.Policy, OnMismatch.Exposed, RegData.Dword(1))),
            ],
            DocUrl = EdgeDocs,
        };
    }

    // ------------------------------------------------------------------------------------------
    // Microsoft 365 Apps (Click-to-Run Office)
    //
    // The user's own choice roams with the account and has no documented local location, so only
    // the per-user policies are checked.
    // ------------------------------------------------------------------------------------------

    private const string OfficePrivacyKey = @"Software\Policies\Microsoft\office\16.0\common\privacy";
    private const string OfficeDocs = "https://learn.microsoft.com/microsoft-365-apps/privacy/manage-privacy-controls";

    private static readonly Func<ISystemReader, bool> OfficeInstalled =
        sys => sys.KeyExists(RegHive.LocalMachine, @"SOFTWARE\Microsoft\Office\ClickToRun\Configuration");

    private static IEnumerable<Check> Office()
    {
        yield return new Check
        {
            Id = "office.diagnostic-data",
            Title = "Office diagnostic data",
            Category = Category.Office,
            Tier = Tier.Balanced,
            Summary =
                "Without a policy, Office apps send both required and optional diagnostic data. The fix selects \"Neither\"; " +
                "Office still sends the service data it needs to run. Microsoft documents this policy for Microsoft 365 Apps for enterprise and does not say whether consumer subscriptions honour it.",
            PrivateLabel = "Required or less",
            ExposedLabel = "Optional data on",
            UnsetLabel = "Not enforced",
            AppliesWhen = OfficeInstalled,
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    new Source(Hkcu(@"Software\Policies\Microsoft\office\common\clienttelemetry", "sendtelemetry"), Match.Number(1, 3), SourceKind.Policy, OnMismatch.Exposed, RegData.Dword(3)).AsFix()),
            ],
            SettingsPath = "Any Office app > File > Account > Account Privacy > Manage Settings",
            DocUrl = OfficeDocs,
        };

        yield return new Check
        {
            Id = "office.optional-experiences",
            Title = "Optional connected experiences in Office",
            Category = Category.Office,
            Tier = Tier.Balanced,
            Summary = "Optional cloud features in Office, such as web-based add-ins and Bing-powered lookups, that are covered by Microsoft's consumer privacy terms rather than your Office licence.",
            Tradeoff = "Features such as inserting online pictures and 3D models, Smart Lookup and the LinkedIn Resume Assistant are unavailable.",
            UnsetLabel = "Not enforced",
            AppliesWhen = OfficeInstalled,
            Probes =
            [
                Reg(WhenUnset.Exposed, PolicyForces(Hkcu(OfficePrivacyKey, "controllerconnectedservicesenabled"), 2).AsFix()),
            ],
            SettingsPath = "Any Office app > File > Account > Account Privacy > Manage Settings",
            DocUrl = OfficeDocs,
        };

        yield return new Check
        {
            Id = "office.content-analysis",
            Title = "Office experiences that analyze your content",
            Category = Category.Office,
            Tier = Tier.Max,
            Summary = "Features that send the content of your documents, mail and presentations to Microsoft for analysis, such as Designer, Editor, Dictate, Translator and Copilot.",
            Tradeoff = "Those features stop working in every Office app.",
            UnsetLabel = "Not enforced",
            AppliesWhen = OfficeInstalled,
            Probes =
            [
                Reg(WhenUnset.Exposed, PolicyForces(Hkcu(OfficePrivacyKey, "usercontentdisabled"), 2).AsFix()),
            ],
            SettingsPath = "Any Office app > File > Account > Account Privacy > Manage Settings",
            DocUrl = OfficeDocs,
        };
    }

    // ------------------------------------------------------------------------------------------
    // Apps & developer tools. Each check only applies when the program is installed.
    // ------------------------------------------------------------------------------------------

    private static readonly string[] TruthyOptOut = ["1", "true", "yes"];

    private static IEnumerable<Check> Apps()
    {
        yield return new Check
        {
            Id = "apps.dotnet",
            Title = ".NET SDK telemetry",
            Category = Category.Apps,
            Tier = Tier.Essential,
            Summary = "The dotnet command-line tools report which commands you run, and environment details, to Microsoft unless DOTNET_CLI_TELEMETRY_OPTOUT is set.",
            AppliesWhen = AnyPath(@"%ProgramFiles%\dotnet\sdk"),
            Probes = [Reg(WhenUnset.Exposed, EnvOptOut("DOTNET_CLI_TELEMETRY_OPTOUT", "1", TruthyOptOut))],
            DocUrl = "https://learn.microsoft.com/dotnet/core/tools/telemetry",
            AfterFixNote = "Applies to terminals and programs started from now on.",
        };

        yield return new Check
        {
            Id = "apps.powershell",
            Title = "PowerShell 7 telemetry",
            Category = Category.Apps,
            Tier = Tier.Essential,
            Summary =
                "PowerShell 7 reports usage data to Microsoft unless POWERSHELL_TELEMETRY_OPTOUT is set. " +
                "Releases from 7.4.16, 7.5.7 and 7.6.2 also stay quiet when Windows optional diagnostic data is off.",
            AppliesWhen = AnyPath(@"%ProgramFiles%\PowerShell\7\pwsh.exe"),
            Probes = [Reg(WhenUnset.Exposed, EnvOptOut("POWERSHELL_TELEMETRY_OPTOUT", "1", TruthyOptOut))],
            DocUrl = "https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_telemetry",
            AfterFixNote = "Applies to PowerShell sessions started from now on.",
        };

        yield return new Check
        {
            Id = "apps.vscode",
            Title = "Visual Studio Code telemetry",
            Category = Category.Apps,
            Tier = Tier.Essential,
            Summary = "VS Code sends usage data, errors and crash reports to Microsoft unless the telemetry level is \"off\". Extensions have their own telemetry and may not honour this setting.",
            Tradeoff = "The fix sets the VS Code policy, which locks the setting in the editor. To keep it editable, add \"telemetry.telemetryLevel\": \"off\" to your settings instead.",
            AppliesWhen = AnyPath(
                @"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe",
                @"%ProgramFiles%\Microsoft VS Code\Code.exe"),
            Probes =
            [
                new FirstConfiguredProbe(
                    Reg(WhenUnset.Exposed,
                        new Source(Hklm(@"SOFTWARE\Policies\Microsoft\VSCode", "TelemetryLevel"), Match.Text("off"), SourceKind.Policy, OnMismatch.Exposed, RegData.Sz("off")).AsFix(),
                        new Source(Hkcu(@"Software\Policies\Microsoft\VSCode", "TelemetryLevel"), Match.Text("off"), SourceKind.Policy, OnMismatch.Exposed, RegData.Sz("off"))),
                    new JsonFileProbe(@"%APPDATA%\Code\User\settings.json", InspectVsCodeSettings, WhenUnset.Exposed)
                    {
                        Setting = "telemetry.telemetryLevel (or the older telemetry.enableTelemetry)",
                    }),
            ],
            ManualFix = "In VS Code open Settings, search for \"telemetry level\", and choose \"off\".",
            SettingsPath = "VS Code > File > Preferences > Settings > Telemetry: Telemetry Level",
            DocUrl = "https://code.visualstudio.com/docs/configure/telemetry",
            AfterFixNote = "Restart VS Code for the policy to apply.",
        };

        yield return new Check
        {
            Id = "apps.visual-studio",
            Title = "Visual Studio Experience Improvement Program",
            Category = Category.Apps,
            Tier = Tier.Essential,
            Summary = "Visual Studio sends optional usage and performance data to Microsoft unless you opt out. Required diagnostic data is still sent.",
            PrivateLabel = "Opted out",
            ExposedLabel = "Opted in",
            AppliesWhen = AnyPath(@"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"),
            Probes =
            [
                VisualStudioOptIn("17.0"),
                // Present on some machines with Visual Studio 2022 only; Microsoft documents 17.0 for both releases.
                VisualStudioOptIn("18.0"),
            ],
            SettingsPath = "Visual Studio > Help > Privacy > Privacy Settings",
            DocUrl = "https://learn.microsoft.com/visualstudio/ide/visual-studio-experience-improvement-program",
        };

        yield return new Check
        {
            Id = "apps.github-cli",
            Title = "GitHub CLI telemetry",
            Category = Category.Apps,
            Tier = Tier.Essential,
            Summary = "GitHub CLI 2.91 and later sends pseudonymous usage telemetry to GitHub unless it is turned off. Older versions send none.",
            AppliesWhen = AnyPath(@"%ProgramFiles%\GitHub CLI\gh.exe", @"%ProgramFiles(x86)%\GitHub CLI\gh.exe"),
            Probes =
            [
                new FirstConfiguredProbe(
                    Reg(WhenUnset.Exposed,
                    [
                        .. EnvOptOut("GH_TELEMETRY", "false", ["0", "false", "no", "off", "disabled", "log", ""]),
                        .. EnvOptOut("DO_NOT_TRACK", "1", ["1", "true"], OnMismatch.Continue, asFix: false),
                    ]),
                    new TextFileProbe(@"%APPDATA%\GitHub CLI\config.yml",
                        text => YamlScalar(text, "telemetry", v => v is "disabled" or "log" ? true : v == "enabled" ? false : null),
                        WhenUnset.Exposed)
                    {
                        Setting = "telemetry",
                    }),
            ],
            ManualFix = "Or run: gh config set telemetry disabled",
            DocUrl = "https://docs.github.com/en/github-cli/github-cli/github-cli-telemetry",
            AfterFixNote = "Applies to terminals started from now on.",
        };

        yield return new Check
        {
            Id = "apps.azure-cli",
            Title = "Azure CLI telemetry",
            Category = Category.Apps,
            Tier = Tier.Essential,
            Summary = "The az command-line tool reports the commands you run to Microsoft unless data collection is turned off.",
            AppliesWhen = AnyPath(
                @"%ProgramFiles%\Microsoft SDKs\Azure\CLI2\wbin\az.cmd",
                @"%ProgramFiles(x86)%\Microsoft SDKs\Azure\CLI2\wbin\az.cmd"),
            Probes =
            [
                new FirstConfiguredProbe(
                    Reg(WhenUnset.Exposed, EnvOptOut("AZURE_CORE_COLLECT_TELEMETRY", "false", ["0", "false", "no", "off"])),
                    new TextFileProbe(@"%USERPROFILE%\.azure\config",
                        text => IniValue(text, "core", "collect_telemetry", v => v is "0" or "false" or "no" or "off" ? true : v is "1" or "true" or "yes" or "on" ? false : null),
                        WhenUnset.Exposed)
                    {
                        Setting = "[core] collect_telemetry",
                    }),
            ],
            ManualFix = "Or run: az config set core.collect_telemetry=false",
            DocUrl = "https://learn.microsoft.com/cli/azure/azure-cli-configuration",
            AfterFixNote = "Applies to terminals started from now on.",
        };

        yield return new Check
        {
            Id = "apps.winget",
            Title = "WinGet telemetry",
            Category = Category.Apps,
            Tier = Tier.Balanced,
            Summary = "Windows Package Manager records usage events that Windows may send to Microsoft, subject to the Windows diagnostic data level, unless telemetry is disabled in its settings file.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Enabled",
            AppliesWhen = AnyPath(@"%LOCALAPPDATA%\Microsoft\WindowsApps\winget.exe"),
            Probes =
            [
                JsonFileProbe.ForProperty(
                    @"%LOCALAPPDATA%\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\settings.json",
                    ["telemetry", "disable"],
                    e => e.ValueKind == JsonValueKind.True ? true : e.ValueKind == JsonValueKind.False ? false : null,
                    WhenUnset.Exposed,
                    // WinGet documents this file as hand-edited and only reads it, so one careful edit is safe.
                    new JsonFix("true", "false")),
            ],
            // Not "winget settings": that only works when some program is registered to open .json files.
            ManualFix =
                "Or by hand: open %LOCALAPPDATA%\\Packages\\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\\LocalState\\settings.json " +
                "in Notepad and add this line inside the outer braces:  \"telemetry\": { \"disable\": true }",
            DocUrl = "https://learn.microsoft.com/windows/package-manager/winget/settings",
        };

        yield return new Check
        {
            Id = "apps.firefox",
            Title = "Firefox telemetry",
            Category = Category.Apps,
            Tier = Tier.Balanced,
            Summary =
                "Firefox sends technical and interaction data to Mozilla by default. Your choice inside Firefox lives in the browser profile, which this app does not read, " +
                "so only the policy is checked.",
            Tradeoff = "Setting the policy makes Firefox show \"Your browser is being managed by your organization\". You can instead clear the boxes under Settings > Privacy & Security > Firefox Data Collection and Use.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Enabled",
            UnsetLabel = "Not enforced",
            AppliesWhen = sys =>
                sys.KeyExists(RegHive.LocalMachine, @"SOFTWARE\Mozilla\Mozilla Firefox")
                || sys.KeyExists(RegHive.LocalMachine, @"SOFTWARE\Mozilla\Mozilla Firefox", RegView.Wow32)
                || sys.PathExists(@"%ProgramFiles%\Mozilla Firefox\firefox.exe"),
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(@"SOFTWARE\Policies\Mozilla\Firefox", "DisableTelemetry"), 1).AsFix(),
                    Policy(Hkcu(@"Software\Policies\Mozilla\Firefox", "DisableTelemetry"), 1)),
            ],
            SettingsPath = "Firefox > Settings > Privacy & Security > Firefox Data Collection and Use",
            DocUrl = "https://firefox-admin-docs.mozilla.org/reference/policies/disabletelemetry/",
            AfterFixNote = "Restart Firefox for the policy to apply.",
        };

        yield return new Check
        {
            Id = "apps.chrome",
            Title = "Chrome usage statistics",
            Category = Category.Apps,
            Tier = Tier.Balanced,
            Summary = "Chrome can send usage statistics and crash reports to Google. Chrome only reliably honours its policy for this on managed PCs, so this reads the choice Chrome saved.",
            PrivateLabel = "Off",
            ExposedLabel = "On",
            AppliesWhen = AnyPath(
                @"%ProgramFiles%\Google\Chrome\Application\chrome.exe",
                @"%ProgramFiles(x86)%\Google\Chrome\Application\chrome.exe",
                @"%LOCALAPPDATA%\Google\Chrome\Application\chrome.exe"),
            Probes =
            [
                JsonFileProbe.ForProperty(
                    @"%LOCALAPPDATA%\Google\Chrome\User Data\Local State",
                    ["user_experience_metrics", "reporting_enabled"],
                    e => e.ValueKind == JsonValueKind.False ? true : e.ValueKind == JsonValueKind.True ? false : null,
                    WhenUnset.NotSet),
            ],
            ManualFix = "In Chrome open chrome://settings/syncSetup and turn off \"Help improve Chrome's features and performance\".",
            SettingsPath = "chrome://settings/syncSetup",
        };

        yield return new Check
        {
            Id = "apps.powertoys",
            Title = "PowerToys diagnostic data",
            Category = Category.Apps,
            Tier = Tier.Essential,
            Summary = "PowerToys sends usage data to Microsoft only if you opted in. It has been off by default since version 0.86.",
            AppliesWhen = AnyPath(@"%LOCALAPPDATA%\PowerToys\PowerToys.exe", @"%ProgramFiles%\PowerToys\PowerToys.exe"),
            Probes =
            [
                Reg(WhenUnset.Private,
                    PolicyForces(Hklm(@"SOFTWARE\Policies\PowerToys", "AllowDataDiagnostics"), 0),
                    PolicyForces(Hkcu(@"Software\Policies\PowerToys", "AllowDataDiagnostics"), 0),
                    Toggle(Hkcu(@"Software\Classes\PowerToys", "AllowDataDiagnostics"), 0).AsFix()),
            ],
            SettingsPath = "PowerToys Settings > General > Diagnostics & feedback",
            DocUrl = "https://github.com/microsoft/PowerToys/blob/main/DATA_AND_PRIVACY.md",
        };

        yield return new Check
        {
            Id = "apps.jetbrains",
            Title = "JetBrains usage statistics",
            Category = Category.Apps,
            Tier = Tier.Balanced,
            Summary = "JetBrains IDEs send anonymous usage statistics if you agreed to it. The choice is shared by all JetBrains IDEs for your account.",
            PrivateLabel = "Declined",
            ExposedLabel = "Accepted",
            AppliesWhen = AnyPath(@"%APPDATA%\JetBrains\consentOptions\accepted"),
            Probes =
            [
                new TextFileProbe(@"%APPDATA%\JetBrains\consentOptions\accepted", InspectJetBrainsConsent, WhenUnset.NotApplicable)
                {
                    Setting = "rsch.send.usage.stat",
                },
            ],
            ManualFix = "In any JetBrains IDE open Settings > Appearance & Behavior > System Settings > Data Sharing and clear \"Send usage statistics\".",
            SettingsPath = "JetBrains IDE > Settings > Appearance & Behavior > System Settings > Data Sharing",
            DocUrl = "https://www.jetbrains.com/help/idea/settings-usage-statistics.html",
        };
    }

    /// <summary>
    /// Visual Studio stores the opt-in per release in the 32-bit registry view. A policy value
    /// overrides it. The probe has no opinion for a release whose value does not exist.
    /// </summary>
    private static Probe VisualStudioOptIn(string release) =>
        Reg(WhenUnset.NotApplicable,
            PolicyForces(Hklm(@"SOFTWARE\Policies\Microsoft\VisualStudio\SQM", "OptIn"), 0),
            Toggle(Hklm(@"SOFTWARE\Microsoft\VSCommon\" + release + @"\SQM", "OptIn", RegView.Wow32), 0).AsFix());

    /// <summary>
    /// VS Code: the deprecated "telemetry.enableTelemetry": false still switches everything off;
    /// otherwise "telemetry.telemetryLevel" decides and only "off" sends nothing.
    /// </summary>
    internal static FileFinding? InspectVsCodeSettings(JsonElement root)
    {
        if (root.TryGetProperty("telemetry.enableTelemetry", out JsonElement legacy) && legacy.ValueKind == JsonValueKind.False)
        {
            return new FileFinding(true, "telemetry.enableTelemetry", "false");
        }

        if (root.TryGetProperty("telemetry.telemetryLevel", out JsonElement level))
        {
            if (level.ValueKind != JsonValueKind.String) return new FileFinding(null, "telemetry.telemetryLevel", level.GetRawText());
            string? value = level.GetString();
            bool? isPrivate = value switch
            {
                "off" => true,
                "all" or "error" or "crash" => false,
                _ => null,
            };
            return new FileFinding(isPrivate, "telemetry.telemetryLevel", level.GetRawText());
        }

        return null;
    }

    /// <summary>
    /// JetBrains consent file: entries separated by ';', each "id:version:0|1:timestamp".
    /// </summary>
    internal static FileFinding? InspectJetBrainsConsent(string text)
    {
        const string id = "rsch.send.usage.stat";
        foreach (string entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = entry.Split(':');
            if (parts.Length < 3 || parts[0] != id) continue;
            bool? isPrivate = parts[2] switch { "0" => true, "1" => false, _ => null };
            return new FileFinding(isPrivate, id, parts[2] == "1" ? "accepted" : parts[2] == "0" ? "declined" : parts[2]);
        }
        return null;
    }

    /// <summary>A top-level "key: value" line in a YAML file. Nested keys are ignored.</summary>
    internal static FileFinding? YamlScalar(string text, string key, Func<string, bool?> isPrivate)
    {
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line[0] == '#') continue;
            if (!line.StartsWith(key, StringComparison.Ordinal)) continue;

            ReadOnlySpan<char> rest = line.AsSpan(key.Length).TrimStart();
            if (rest.IsEmpty || rest[0] != ':') continue;

            string value = StripComment(rest[1..].ToString(), '#').Trim().Trim('"', '\'');
            return new FileFinding(isPrivate(value.ToLowerInvariant()), key, value.Length == 0 ? "(empty)" : value);
        }
        return null;
    }

    /// <summary>A value in an INI file as Python's configparser reads it (key names are case-insensitive).</summary>
    internal static FileFinding? IniValue(string text, string section, string key, Func<string, bool?> isPrivate)
    {
        bool inSection = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or ';') continue;

            if (line[0] == '[' && line[^1] == ']')
            {
                inSection = line.AsSpan(1, line.Length - 2).Trim().Equals(section, StringComparison.Ordinal);
                continue;
            }

            if (!inSection) continue;
            int sep = line.IndexOfAny(['=', ':']);
            if (sep <= 0) continue;
            if (!line.AsSpan(0, sep).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) continue;

            string value = line[(sep + 1)..].Trim();
            return new FileFinding(isPrivate(value.ToLowerInvariant()), "[" + section + "] " + key, value.Length == 0 ? "(empty)" : value);
        }
        return null;
    }

    /// <summary>Removes a trailing comment that starts with the marker preceded by whitespace.</summary>
    private static string StripComment(string value, char marker)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == marker && (i == 0 || char.IsWhiteSpace(value[i - 1]))) return value[..i];
        }
        return value;
    }
}
