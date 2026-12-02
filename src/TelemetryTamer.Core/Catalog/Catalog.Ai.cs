namespace TelemetryTamer.Core;

public static partial class Catalog
{
    private const string WindowsAi = PolWin + "WindowsAI";
    private const string WindowsAiUser = @"Software\Policies\Microsoft\Windows\WindowsAI";
    private const string DocWindowsAi = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-windowsai";

    private static IEnumerable<Check> Ai()
    {
        yield return new Check
        {
            Id = "ai.recall",
            Title = "Recall snapshots",
            Category = Category.Ai,
            Tier = Tier.Balanced,
            Summary =
                "Recall takes a snapshot of your screen every few seconds and indexes it so you can search everything you have seen. " +
                "It only runs on Copilot+ PCs and only after you opt in; the policy guarantees it stays off, including after updates, and deletes existing snapshots.",
            PrivateLabel = "Blocked",
            ExposedLabel = "Allowed",
            UnsetLabel = "Not blocked",
            AppliesWhen = MinBuild(26100),
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(WindowsAi, "AllowRecallEnablement"), 0),
                    Policy(Hklm(WindowsAi, "DisableAIDataAnalysis"), 1).AsFix(),
                    Policy(Hkcu(WindowsAiUser, "DisableAIDataAnalysis"), 1)),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/manage-recall",
        };

        yield return new Check
        {
            Id = "ai.agentic",
            Title = "Experimental agentic features",
            Category = Category.Ai,
            Tier = Tier.Balanced,
            Summary = "Lets AI agents run in their own workspace on this PC and act on your apps and files. It is off unless someone turned it on.",
            PrivateLabel = "Off",
            ExposedLabel = "On",
            AppliesWhen = MinBuild(26100),
            Probes =
            [
                // Machine-wide switch behind Settings > System > AI components. Read only.
                Reg(WhenUnset.Private,
                    new Source(Hklm(@"SYSTEM\CurrentControlSet\Services\IsoEnvBroker", "Enabled"), Match.Number(0), SourceKind.Setting, OnMismatch.Exposed, null)),
            ],
            ManualFix = "Open Settings > System > AI components and turn off \"Experimental agentic features\".",
            SettingsPath = "Settings > System > AI components > Experimental agentic features",
        };

        yield return new Check
        {
            Id = "ai.click-to-do",
            Title = "Click to Do",
            Category = Category.Ai,
            Tier = Tier.Max,
            Summary = "Analyses what is on your screen to offer AI actions on text and images. It runs on Copilot+ PCs; some actions send the selected content to online services.",
            Tradeoff = "The Click to Do overlay and its actions are unavailable.",
            PrivateLabel = "Blocked",
            ExposedLabel = "Allowed",
            UnsetLabel = "Not blocked",
            AppliesWhen = MinBuild(26100),
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(WindowsAi, "DisableClickToDo"), 1).AsFix(),
                    Policy(Hkcu(WindowsAiUser, "DisableClickToDo"), 1)),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/manage-click-to-do",
        };

        yield return new Check
        {
            Id = "ai.system-models",
            Title = "Apps can use Windows AI models",
            Category = Category.Ai,
            Tier = Tier.Max,
            Summary = "The \"Text and image generation\" permission lets apps use the generative AI models built into Windows. The models run on this PC.",
            Tradeoff = "AI features in apps that rely on Windows' built-in models, such as some Paint and Photos tools, stop working.",
            PrivateLabel = "Denied",
            ExposedLabel = "Allowed",
            AppliesWhen = MinBuild(26100),
            Probes =
            [
                new RegistryProbe(WhenUnset.Exposed,
                    new Source(Hklm(PolWin + "AppPrivacy", "LetAppsAccessSystemAIModels"), Match.Number(2), SourceKind.Policy, OnMismatch.Continue, RegData.Dword(2))
                    {
                        ExposedWhen = Match.Number(1),
                    }.AsFix(),
                    new Source(Hklm(ConsentStore + "systemAIModels", "Value"), Match.Text("Deny"), SourceKind.Setting, OnMismatch.Continue, null),
                    new Source(Hkcu(ConsentStore + "systemAIModels", "Value"), Match.Text("Deny"), SourceKind.Setting, OnMismatch.Exposed, null)),
            ],
            SettingsPath = "Settings > Privacy & security > Text and image generation",
        };

        yield return new Check
        {
            Id = "ai.copilot-app",
            Title = "Microsoft Copilot app",
            Category = Category.Ai,
            Tier = Tier.Max,
            Summary =
                "The Copilot app is installed for your account. What you type or say to it is processed by Microsoft's online service. " +
                "The old \"Turn off Windows Copilot\" policy does not apply to this app, so the only reliable control is to uninstall it.",
            Tradeoff = "Copilot is removed. It can be reinstalled from the Microsoft Store, and a Windows update may bring it back.",
            PrivateLabel = "Not installed",
            ExposedLabel = "Installed",
            AppliesWhen = MinBuild(22621),
            Probes =
            [
                new CustomProbe(sys =>
                {
                    const string folder = @"%LOCALAPPDATA%\Packages\Microsoft.Copilot_8wekyb3d8bbwe";
                    bool installed = sys.PathExists(folder);
                    return new ProbeResult
                    {
                        Verdict = installed ? Verdict.Exposed : Verdict.Private,
                        Evidence = [new Evidence(folder, installed ? "exists" : "does not exist", Decisive: true)],
                    };
                }),
            ],
            ManualFix = "Open Settings > Apps > Installed apps, find Copilot, and choose Uninstall.",
            SettingsUri = "ms-settings:appsfeatures",
            SettingsPath = "Settings > Apps > Installed apps",
            DocUrl = "https://learn.microsoft.com/windows/client-management/manage-windows-copilot",
        };

        yield return new Check
        {
            Id = "ai.paint",
            Title = "AI features in Paint",
            Category = Category.Ai,
            Tier = Tier.Max,
            Summary = "Cocreator, Image Creator and Generative Fill in Paint send your prompts, and for some features your image, to Microsoft's online service.",
            Tradeoff = "Those three Paint features are hidden.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Available",
            UnsetLabel = "Available",
            AppliesWhen = MinBuild(22621),
            Probes =
            [
                Reg(WhenUnset.Exposed, Policy(Hklm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableCocreator"), 1).AsFix()),
                Reg(WhenUnset.Exposed, Policy(Hklm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableImageCreator"), 1).AsFix()),
                Reg(WhenUnset.Exposed, Policy(Hklm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableGenerativeFill"), 1).AsFix()),
            ],
            DocUrl = DocWindowsAi,
        };

        yield return new Check
        {
            Id = "ai.notepad",
            Title = "AI features in Notepad",
            Category = Category.Ai,
            Tier = Tier.Max,
            Summary = "Rewrite, Summarize and Write in Notepad send the text you select to Microsoft's online service when you use them.",
            Tradeoff = "The Copilot menu in Notepad is removed.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Available",
            UnsetLabel = "Available",
            AppliesWhen = MinBuild(22621),
            Probes =
            [
                Reg(WhenUnset.Exposed, Policy(Hklm(@"SOFTWARE\Policies\WindowsNotepad", "DisableAIFeatures"), 1).AsFix()),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/manage-notepad",
        };
    }
}
