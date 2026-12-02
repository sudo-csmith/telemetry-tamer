namespace TelemetryTamer.Core;

public static partial class Catalog
{
    private const string GeneralUri = "ms-settings:privacy-general";
    private const string GeneralPath = "Settings > Privacy & security > Recommendations & offers (General on older builds)";
    private const string SearchPolicy = PolWin + "Windows Search";
    private const string SearchUri = "ms-settings:search-permissions";
    private const string SearchPath = "Settings > Privacy & security > Search";
    private const string SystemPolicy = PolWin + "System";

    private const string SearchWriteNote =
        "Windows protects its search settings against changes by other programs on some builds. " +
        "If the fix is rejected, change the toggle in Settings instead.";

    // ------------------------------------------------------------------------------------------
    // Ads & suggestions
    // ------------------------------------------------------------------------------------------

    private static IEnumerable<Check> Advertising()
    {
        yield return new Check
        {
            Id = "ads.advertising-id",
            Title = "Advertising ID",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "A per-user identifier that apps and ad networks use to build a profile of you across apps and show personalized ads.",
            Probes =
            [
                Reg(WhenUnset.NotSet,
                    Policy(Hklm(PolWin + "AdvertisingInfo", "DisabledByGroupPolicy"), 1),
                    Toggle(Hkcu(Cv + "AdvertisingInfo", "Enabled"), 0).AsFix()),
                Reg(WhenUnset.NotApplicable,
                    Policy(Hklm(PolWin + "AdvertisingInfo", "DisabledByGroupPolicy"), 1),
                    Cpss("AdvertisingInfo")),
            ],
            SettingsUri = GeneralUri,
            SettingsPath = GeneralPath + " > Advertising ID",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy#disableadvertisingid",
        };

        yield return new Check
        {
            Id = "ads.settings-suggestions",
            Title = "Suggested content in Settings",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "Shows Microsoft's suggestions and promotions for apps, services and features inside the Settings app.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Cdm, "SubscribedContent-353696Enabled"), 0).AsFix()),
                // Older builds read these two as well; they only count when present.
                Reg(WhenUnset.NotApplicable, Toggle(Hkcu(Cdm, "SubscribedContent-338393Enabled"), 0)),
                Reg(WhenUnset.NotApplicable, Toggle(Hkcu(Cdm, "SubscribedContent-353694Enabled"), 0)),
            ],
            SettingsUri = GeneralUri,
            SettingsPath = GeneralPath + " > Show me suggested content in the Settings app",
        };

        yield return new Check
        {
            Id = "ads.settings-notifications",
            Title = "Account notifications in Settings",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "Shows Microsoft account prompts in Settings, such as reminders to back up to OneDrive or subscribe to Microsoft 365.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Cv + @"SystemSettings\AccountNotifications", "EnableAccountNotifications"), 0).AsFix()),
            ],
            SettingsUri = GeneralUri,
            SettingsPath = GeneralPath + " > Show me notifications in the Settings app",
        };

        yield return new Check
        {
            Id = "ads.start-recommendations",
            Title = "Start menu recommendations",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "Shows tips, app promotions and other recommended content from Microsoft in the Start menu.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Adv, "Start_IrisRecommendations"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:personalization-start",
            SettingsPath = "Settings > Personalization > Start > Show recommendations for tips, app promotions, and more",
        };

        yield return new Check
        {
            Id = "ads.start-account-notifications",
            Title = "Account notifications in Start",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "Shows Microsoft account prompts on your profile picture in the Start menu, such as OneDrive backup and Microsoft 365 offers.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Adv, "Start_AccountNotifications"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:personalization-start",
            SettingsPath = "Settings > Personalization > Start > Show account-related notifications",
        };

        yield return new Check
        {
            Id = "ads.lock-screen-tips",
            Title = "Lock screen tips and promotions",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "Shows \"fun facts, tips, tricks\" and promotions from Microsoft on the lock screen when it uses a picture or slideshow.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Cdm, "RotatingLockScreenOverlayEnabled"), 0).AsFix()),
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Cdm, "SubscribedContent-338387Enabled"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:lockscreen",
            SettingsPath = "Settings > Personalization > Lock screen > Get fun facts, tips, tricks, and more on your lock screen",
        };

        yield return new Check
        {
            Id = "ads.welcome-experience",
            Title = "Welcome experience after updates",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "After updates, opens a full-screen page that highlights new and suggested Microsoft features and services.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Cdm, "SubscribedContent-310093Enabled"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:notifications",
            SettingsPath = "Settings > System > Notifications > Additional settings > Show the Windows welcome experience",
        };

        yield return new Check
        {
            Id = "ads.finish-setup",
            Title = "\"Finish setting up your device\" prompts",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "Periodically shows a full-screen prompt to sign up for Microsoft services such as OneDrive, Microsoft 365 and Phone Link.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Cv + "UserProfileEngagement", "ScoobeSystemSettingEnabled"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:notifications",
            SettingsPath = "Settings > System > Notifications > Additional settings > Suggest ways to get the most out of Windows",
        };

        yield return new Check
        {
            Id = "ads.tips",
            Title = "Tips and suggestions notifications",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "Sends notifications with tips and suggestions about Windows and Microsoft products.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Cdm, "SubscribedContent-338389Enabled"), 0).AsFix()),
                Reg(WhenUnset.NotApplicable, Toggle(Hkcu(Cdm, "SoftLandingEnabled"), 0)),
            ],
            SettingsUri = "ms-settings:notifications",
            SettingsPath = "Settings > System > Notifications > Additional settings > Get tips and suggestions when using Windows",
        };

        yield return new Check
        {
            Id = "ads.sync-provider",
            Title = "Promotions in File Explorer",
            Category = Category.Advertising,
            Tier = Tier.Essential,
            Summary = "Lets sync providers, in practice OneDrive, show promotional banners inside File Explorer.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Adv, "ShowSyncProviderNotifications"), 0).AsFix()),
            ],
            SettingsPath = "File Explorer > ... > Options > View > Show sync provider notifications",
        };

        yield return new Check
        {
            Id = "ads.silent-apps",
            Title = "Automatic install of suggested apps",
            Category = Category.Advertising,
            Tier = Tier.Balanced,
            Summary = "Allows Windows to download and install apps that Microsoft promotes without asking. Microsoft does not document this value; it is reported only when it is present and on.",
            Probes =
            [
                Reg(WhenUnset.NotApplicable, Toggle(Hkcu(Cdm, "SilentInstalledAppsEnabled"), 0)),
            ],
        };

        yield return new Check
        {
            Id = "ads.device-usage",
            Title = "Device usage personalization",
            Category = Category.Advertising,
            Tier = Tier.Balanced,
            Summary = "You told Windows how you use this PC (gaming, school, business and so on) so that Microsoft can personalize tips, ads and recommendations.",
            PrivateLabel = "Nothing selected",
            ExposedLabel = "Selected",
            Probes =
            [
                DeviceUsage("gaming"), DeviceUsage("family"), DeviceUsage("creative"), DeviceUsage("schoolwork"),
                DeviceUsage("entertainment"), DeviceUsage("business"), DeviceUsage("developer"),
            ],
            SettingsUri = "ms-settings:deviceusage",
            SettingsPath = "Settings > Personalization > Device usage",
        };

        yield return new Check
        {
            Id = "ads.app-launch-tracking",
            Title = "App launch tracking",
            Category = Category.Advertising,
            Tier = Tier.Balanced,
            Summary = "Windows records which apps you start to personalize Start and search results.",
            Tradeoff = "The \"Most used\" list in Start stops updating, and search no longer ranks results by what you open most.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(Adv, "Start_TrackProgs"), 0).AsFix()),
            ],
            SettingsUri = GeneralUri,
            SettingsPath = GeneralPath + " > Let Windows improve Start and search results by tracking app launches",
            DocUrl = DocManageConnections,
        };

        yield return new Check
        {
            Id = "ads.language-list",
            Title = "Websites can read your language list",
            Category = Category.Advertising,
            Tier = Tier.Balanced,
            Summary = "Shares the list of languages installed on this PC with websites, which adds to your browser fingerprint.",
            Tradeoff = "Some websites may no longer pick your preferred language automatically.",
            PrivateLabel = "Blocked",
            ExposedLabel = "Allowed",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(@"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut"), 1).AsFix()),
            ],
            SettingsUri = GeneralUri,
            SettingsPath = GeneralPath + " > Let websites show me locally relevant content by accessing my language list",
            DocUrl = DocManageConnections,
        };

        yield return new Check
        {
            Id = "ads.online-tips",
            Title = "Online tips in Settings",
            Category = Category.Advertising,
            Tier = Tier.Balanced,
            Summary = "The Settings app downloads tips, help text and videos from Microsoft as you move between pages.",
            Tradeoff = "Settings pages no longer show online help and tips.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Policy(Hklm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "AllowOnlineTips"), 0).AsFix()),
            ],
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-settings#allowonlinetips",
        };

        yield return new Check
        {
            Id = "ads.widgets",
            Title = "Widgets and news feed",
            Category = Category.Advertising,
            Tier = Tier.Max,
            Summary = "The Widgets board loads a personalized news and advertising feed from Microsoft, and shows live content on the taskbar.",
            Tradeoff = "Widgets, including weather on the taskbar, are removed.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Available",
            UnsetLabel = "Available",
            Probes =
            [
                // Windows blocks other programs from writing this policy value, so it is read but never written.
                Reg(WhenUnset.Exposed, new Source(Hklm(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests"), Match.Number(0), SourceKind.Policy, OnMismatch.Exposed, null)),
            ],
            ManualFix =
                "Windows does not let other programs change this policy. On Pro and higher, run gpedit.msc and set " +
                "Computer Configuration > Administrative Templates > Windows Components > Widgets > Allow widgets to Disabled. " +
                "On Home, turn Widgets off under Settings > Personalization > Taskbar, which hides the button only.",
            SettingsUri = "ms-settings:taskbar",
            SettingsPath = "Settings > Personalization > Taskbar > Widgets",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-newsandinterests",
        };
    }

    /// <summary>One "how do you plan to use this device" choice. Nothing is selected unless the user picked it.</summary>
    private static Probe DeviceUsage(string intent) =>
        Reg(WhenUnset.Private, Toggle(Hkcu(Cv + @"CloudExperienceHost\Intent\" + intent, "Intent"), 0).AsFix());

    // ------------------------------------------------------------------------------------------
    // Search
    // ------------------------------------------------------------------------------------------

    private static IEnumerable<Check> Search()
    {
        yield return new Check
        {
            Id = "search.web",
            Title = "Web results in Start search",
            Category = Category.Search,
            Tier = Tier.Balanced,
            Summary = "Everything you type into Start or the taskbar search box is sent to Bing to show web results and suggestions.",
            Tradeoff = "Start search shows results from this PC only. The fix uses a policy that also hides recent searches in File Explorer's search box.",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hkcu(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions"), 1).AsFix(),
                    Toggle(Hkcu(SearchSettings, "IsWebSuggestionsEnabled"), 0)),
            ],
            SettingsUri = SearchUri,
            SettingsPath = SearchPath + " > Show suggested search results > Web searches (recent builds)",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-windowsexplorer",
            AfterFixNote = "Sign out and back in, or restart Explorer, for Start search to pick this up.",
        };

        yield return new Check
        {
            Id = "search.cloud",
            Title = "Cloud content search",
            Category = Category.Search,
            Tier = Tier.Balanced,
            Summary = "Start search also looks through your Microsoft account and work or school account content, such as OneDrive, Outlook and Bing history.",
            Tradeoff = "Search no longer finds files and mail that only exist in your online accounts.",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(SearchPolicy, "AllowCloudSearch"), 0).AsFix(),
                    Toggle(Hkcu(SearchSettings, "IsMSACloudSearchEnabled"), 0)),
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(SearchPolicy, "AllowCloudSearch"), 0).AsFix(),
                    Toggle(Hkcu(SearchSettings, "IsAADCloudSearchEnabled"), 0)),
            ],
            SettingsUri = SearchUri,
            SettingsPath = SearchPath + " > Cloud content search",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-search#allowcloudsearch",
        };

        yield return new Check
        {
            Id = "search.highlights",
            Title = "Search highlights",
            Category = Category.Search,
            Tier = Tier.Balanced,
            Summary = "The search box downloads daily content from Bing, such as holidays, trending searches and promotions.",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(SearchPolicy, "EnableDynamicContentInWSB"), 0).AsFix(),
                    Toggle(Hkcu(SearchSettings, "IsDynamicSearchBoxEnabled"), 0)),
            ],
            SettingsUri = SearchUri,
            SettingsPath = SearchPath + " > Show search highlights",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-search#enabledynamiccontentinwsb",
        };

        yield return new Check
        {
            Id = "search.history",
            Title = "Search history on this device",
            Category = Category.Search,
            Tier = Tier.Max,
            Summary = "Windows keeps a history of what you searched for on this PC to improve suggestions. It stays on the device.",
            Tradeoff = "Recent searches are no longer suggested.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(SearchSettings, "IsDeviceSearchHistoryEnabled"), 0).AsFix()),
            ],
            ManualFix = SearchWriteNote,
            SettingsUri = SearchUri,
            SettingsPath = SearchPath + " > Search history on this device",
        };
    }

    // ------------------------------------------------------------------------------------------
    // Speech, inking & typing
    // ------------------------------------------------------------------------------------------

    private static IEnumerable<Check> Input()
    {
        yield return new Check
        {
            Id = "input.online-speech",
            Title = "Online speech recognition",
            Category = Category.Input,
            Tier = Tier.Balanced,
            Summary = "Sends your voice recordings to Microsoft's cloud speech service for dictation and voice features in apps.",
            Tradeoff = "Voice typing and other features that rely on Microsoft's online speech recognition stop working. Windows Speech Recognition, which runs on the device, is not affected.",
            Probes =
            [
                Reg(WhenUnset.NotSet,
                    Policy(Hklm(@"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization"), 0),
                    Toggle(Hkcu(@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:privacy-speech",
            SettingsPath = "Settings > Privacy & security > Speech",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy#allowinputpersonalization",
        };

        yield return new Check
        {
            Id = "input.personalization",
            Title = "Custom inking and typing dictionary",
            Category = Category.Input,
            Tier = Tier.Balanced,
            Summary = "Windows collects what you type and handwrite, and your contacts' names, to build a personal dictionary for suggestions.",
            Tradeoff = "Typing suggestions and handwriting recognition stop adapting to your vocabulary. Turning this off also clears the existing dictionary.",
            Probes =
            [
                Reg(WhenUnset.Exposed, Toggle(Hkcu(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection"), 1).AsFix()),
                Reg(WhenUnset.Exposed, Toggle(Hkcu(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection"), 1).AsFix()),
                Reg(WhenUnset.Exposed, Toggle(Hkcu(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts"), 0).AsFix()),
                Reg(WhenUnset.Exposed, Toggle(Hkcu(@"Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy"), 0).AsFix()),
                Reg(WhenUnset.NotApplicable, Cpss("InkingAndTypingPersonalization")),
            ],
            SettingsUri = "ms-settings:privacy-speechtyping",
            SettingsPath = "Settings > Privacy & security > Inking & typing personalization",
            DocUrl = DocManageConnections,
        };

        yield return new Check
        {
            Id = "input.voice-activation",
            Title = "Voice activation for apps",
            Category = Category.Input,
            Tier = Tier.Max,
            Summary = "Lets apps keep listening through the microphone for their wake word, including while the device is locked.",
            Tradeoff = "Voice assistants can no longer be started by speaking; you have to open them yourself.",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    AppPrivacyPolicy("LetAppsActivateWithVoice"),
                    Toggle(Hkcu(@"Software\Microsoft\Speech_OneCore\Settings\VoiceActivation\UserPreferenceForAllApps", "AgentActivationEnabled"), 0).AsFix()),
                Reg(WhenUnset.NotApplicable,
                    AppPrivacyPolicy("LetAppsActivateWithVoiceAboveLock"),
                    Toggle(Hkcu(@"Software\Microsoft\Speech_OneCore\Settings\VoiceActivation\UserPreferenceForAllApps", "AgentActivationOnLockScreenEnabled"), 0)),
            ],
            SettingsUri = "ms-settings:privacy-voiceactivation",
            SettingsPath = "Settings > Privacy & security > Voice activation",
            DocUrl = DocManageConnections,
        };
    }

    // ------------------------------------------------------------------------------------------
    // Activity & cross-device
    // ------------------------------------------------------------------------------------------

    private static IEnumerable<Check> Activity()
    {
        yield return new Check
        {
            Id = "activity.history",
            Title = "Activity history",
            Category = Category.Activity,
            Tier = Tier.Max,
            Summary =
                "Windows records the apps, files and sites you use. Since January 2024 this history is no longer uploaded to " +
                "Microsoft and stays on the device. The Settings toggle is not stored anywhere this app can read, so only the policy is checked.",
            Tradeoff = "Features that rely on your recent activity on this PC lose that history.",
            PrivateLabel = "Blocked",
            ExposedLabel = "Allowed",
            UnsetLabel = "Not blocked",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(SystemPolicy, "EnableActivityFeed"), 0),
                    Policy(Hklm(SystemPolicy, "PublishUserActivities"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:privacy-activityhistory",
            SettingsPath = "Settings > Privacy & security > Activity history",
            DocUrl = "https://support.microsoft.com/windows/windows-activity-history-and-your-privacy-2b279964-44ec-8c2f-e0c2-6779b07d2cbd",
        };

        yield return new Check
        {
            Id = "activity.clipboard-sync",
            Title = "Clipboard sync across devices",
            Category = Category.Activity,
            Tier = Tier.Balanced,
            Summary = "Uploads what you copy to Microsoft's cloud so it can be pasted on your other devices. Clipboard history on this PC is a separate, local feature.",
            Tradeoff = "You can no longer copy on one device and paste on another.",
            Probes =
            [
                Reg(WhenUnset.Private,
                    Policy(Hklm(SystemPolicy, "AllowCrossDeviceClipboard"), 0),
                    Toggle(Hkcu(@"Software\Microsoft\Clipboard", "EnableCloudClipboard"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:clipboard",
            SettingsPath = "Settings > System > Clipboard > Clipboard history across your devices",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy#allowcrossdeviceclipboard",
        };

        yield return new Check
        {
            Id = "activity.share-across-devices",
            Title = "Share across devices",
            Category = Category.Activity,
            Tier = Tier.Max,
            Summary = "Lets apps on your other devices signed in with the same Microsoft account open apps and continue experiences on this PC, through Microsoft's device graph.",
            Tradeoff = "Apps can no longer hand work over between your devices. Phone Link features may be affected.",
            Probes =
            [
                Reg(WhenUnset.Exposed,
                    Policy(Hklm(SystemPolicy, "EnableCdp"), 0),
                    Toggle(Hkcu(Cv + "CDP", "RomeSdkChannelUserAuthzPolicy"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:crossdevice",
            SettingsPath = "Settings > Apps > Advanced app settings > Share across devices",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-grouppolicy",
        };

        yield return new Check
        {
            Id = "activity.resume",
            Title = "Resume from other devices",
            Category = Category.Activity,
            Tier = Tier.Max,
            Summary = "Windows offers to continue on this PC what you were doing in an app on your phone, which means your phone's app activity is shared with it.",
            Tradeoff = "The \"Resume\" prompt on the taskbar no longer appears.",
            AppliesWhen = MinBuild(26100),
            Probes =
            [
                Reg(WhenUnset.NotSet, Toggle(Hkcu(Cv + @"CrossDeviceResume\Configuration", "IsResumeAllowed"), 0).AsFix()),
            ],
            SettingsUri = "ms-settings:crossdevice",
            SettingsPath = "Settings > Apps > Resume",
        };
    }

    // ------------------------------------------------------------------------------------------
    // Location & permissions
    // ------------------------------------------------------------------------------------------

    private static IEnumerable<Check> Permissions()
    {
        yield return new Check
        {
            Id = "perm.location",
            Title = "Location services",
            Category = Category.Permissions,
            Tier = Tier.Max,
            Summary = "Windows and apps can determine where this PC is, using Wi-Fi networks, IP address and GPS, with help from Microsoft's location service.",
            Tradeoff = "Weather, maps, automatic time zone and Find my device no longer know where you are.",
            Probes =
            [
                new RegistryProbe(WhenUnset.NotSet,
                    Policy(Hklm(PolWin + "LocationAndSensors", "DisableLocation"), 1),
                    AppPrivacyPolicy("LetAppsAccessLocation"),
                    new Source(Hklm(ConsentStore + "location", "Value"), Match.Text("Deny"), SourceKind.Setting, OnMismatch.Continue, RegData.Sz("Deny")).AsFix(),
                    new Source(Hkcu(ConsentStore + "location", "Value"), Match.Text("Deny"), SourceKind.Setting, OnMismatch.Exposed, RegData.Sz("Deny"))),
            ],
            SettingsUri = "ms-settings:privacy-location",
            SettingsPath = "Settings > Privacy & security > Location",
            DocUrl = DocManageConnections,
        };

        yield return new Check
        {
            Id = "perm.find-my-device",
            Title = "Find my device",
            Category = Category.Permissions,
            Tier = Tier.Max,
            Summary = "Periodically saves this PC's location to your Microsoft account so you can locate it if it is lost.",
            Tradeoff = "You cannot locate or lock this PC from account.microsoft.com if it is lost or stolen.",
            Probes =
            [
                Reg(WhenUnset.NotSet,
                    Policy(Hklm(@"SOFTWARE\Policies\Microsoft\FindMyDevice", "AllowFindMyDevice"), 0).AsFix(),
                    Toggle(Hklm(@"SOFTWARE\Microsoft\MdmCommon\SettingValues", "LocationSyncEnabled"), 0)),
            ],
            SettingsUri = "ms-settings:findmydevice",
            SettingsPath = "Settings > Privacy & security > Find my device",
            DocUrl = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-experience#allowfindmydevice",
        };

        yield return new Check
        {
            Id = "perm.account-info",
            Title = "Apps can read your account info",
            Category = Category.Permissions,
            Tier = Tier.Balanced,
            Summary = "Lets apps read your name, picture and other account details.",
            Tradeoff = "Apps that sign you in or greet you by name may ask for these details instead.",
            PrivateLabel = "Denied",
            ExposedLabel = "Allowed",
            Probes = [Capability("userAccountInformation", "LetAppsAccessAccountInfo", WhenUnset.Exposed, fixDeviceWide: false)],
            SettingsUri = "ms-settings:privacy-accountinfo",
            SettingsPath = "Settings > Privacy & security > Account info",
            DocUrl = DocManageConnections,
        };

        yield return new Check
        {
            Id = "perm.app-diagnostics",
            Title = "Apps can read diagnostics about other apps",
            Category = Category.Permissions,
            Tier = Tier.Balanced,
            Summary = "Lets apps see which other apps are running and details about them, such as names and resource use.",
            PrivateLabel = "Denied",
            ExposedLabel = "Allowed",
            Probes = [Capability("appDiagnostics", "LetAppsGetDiagnosticInfo", WhenUnset.Exposed, fixDeviceWide: false)],
            SettingsUri = "ms-settings:privacy-appdiagnostics",
            SettingsPath = "Settings > Privacy & security > App diagnostics",
            DocUrl = DocManageConnections,
        };
    }

    // ------------------------------------------------------------------------------------------
    // Services & tasks
    // ------------------------------------------------------------------------------------------

    private static readonly RegPath DeliveryOptimizationPolicy = Hklm(PolWin + "DeliveryOptimization", "DODownloadMode");

    private static IEnumerable<Check> Background()
    {
        yield return new Check
        {
            Id = "bg.delivery-optimization",
            Title = "Update sharing with PCs on the internet",
            Category = Category.Background,
            Tier = Tier.Balanced,
            Summary =
                "Delivery Optimization can upload parts of Windows and Store updates from this PC to strangers' PCs, which reveals your IP address to them and uses your connection. " +
                "The Settings choice is stored where only administrators can read it, so without a policy this cannot be verified; Windows' documented default is local network only.",
            Tradeoff = "The fix turns peer-to-peer sharing off completely, including between your own PCs. Updates still download from Microsoft.",
            PrivateLabel = "No internet sharing",
            ExposedLabel = "Shares with internet PCs",
            Probes =
            [
                new CustomProbe(EvaluateDeliveryOptimization)
                {
                    Planner = sys => EvaluateDeliveryOptimization(sys).Verdict == Verdict.Private
                        ? []
                        : [new SetRegistryValue(DeliveryOptimizationPolicy, RegData.Dword(0))],
                    Fixes = [new SetRegistryValue(DeliveryOptimizationPolicy, RegData.Dword(0))],
                    Watched = [DeliveryOptimizationPolicy],
                },
            ],
            SettingsUri = "ms-settings:delivery-optimization",
            SettingsPath = "Settings > Windows Update > Advanced options > Delivery Optimization",
            DocUrl = "https://learn.microsoft.com/windows/deployment/do/waas-delivery-optimization-reference",
        };

        yield return new Check
        {
            Id = "bg.diagtrack",
            Title = "Connected User Experiences and Telemetry service",
            Category = Category.Background,
            Tier = Tier.Max,
            Summary = "The DiagTrack service collects diagnostic and usage events and transmits them to Microsoft.",
            Tradeoff =
                "No diagnostic data is sent at all, below what the Settings level allows. Microsoft documents that Windows Update for Business reports and " +
                "Defender for Endpoint reporting can stop working; some troubleshooters and Insider builds also depend on it. Feature updates may turn it back on.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Enabled",
            Probes = [new ServiceProbe("DiagTrack", "Connected User Experiences and Telemetry")],
            DocUrl = "https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server",
        };

        yield return new Check
        {
            Id = "bg.tasks-ceip",
            Title = "Customer Experience Improvement tasks",
            Category = Category.Background,
            Tier = Tier.Balanced,
            Summary = "Scheduled tasks that collect usage data for the Customer Experience Improvement Program, including USB device statistics, and upload it.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Enabled",
            Probes =
            [
                new TaskProbe(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator"),
                new TaskProbe(@"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip"),
            ],
            DocUrl = "https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration",
        };

        yield return new Check
        {
            Id = "bg.tasks-compat",
            Title = "Compatibility Appraiser tasks",
            Category = Category.Background,
            Tier = Tier.Max,
            Summary = "Scheduled tasks that run the compatibility telemetry runner (compattelrunner.exe) to inventory your programs and hardware and report them to Microsoft.",
            Tradeoff = "Windows Update uses this data to judge whether the PC is ready for a feature update, so upgrade offers may be delayed. Windows may re-enable the tasks.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Enabled",
            Probes =
            [
                new TaskProbe(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser"),
                new TaskProbe(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp"),
                new TaskProbe(@"\Microsoft\Windows\Application Experience\ProgramDataUpdater"),
            ],
            DocUrl = "https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration",
        };

        yield return new Check
        {
            Id = "bg.tasks-disk",
            Title = "Disk diagnostic data collector task",
            Category = Category.Background,
            Tier = Tier.Balanced,
            Summary = "A scheduled task that collects general disk and system information and sends it to Microsoft for users in the Customer Experience Improvement Program.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Enabled",
            Probes = [new TaskProbe(@"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector")],
            DocUrl = "https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration",
        };

        yield return new Check
        {
            Id = "bg.tasks-autochk",
            Title = "Autochk data proxy task",
            Category = Category.Background,
            Tier = Tier.Balanced,
            Summary = "A scheduled task that collects and uploads disk-check (autochk) data for users in the Customer Experience Improvement Program.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Enabled",
            Probes = [new TaskProbe(@"\Microsoft\Windows\Autochk\Proxy")],
            DocUrl = "https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration",
        };

        yield return new Check
        {
            Id = "bg.tasks-wer",
            Title = "Error report upload task",
            Category = Category.Background,
            Tier = Tier.Max,
            Summary = "A scheduled task that uploads queued Windows Error Reporting reports (wermgr.exe -upload).",
            Tradeoff = "Queued crash reports stay on this PC and are not sent to Microsoft.",
            PrivateLabel = "Disabled",
            ExposedLabel = "Enabled",
            Probes = [new TaskProbe(@"\Microsoft\Windows\Windows Error Reporting\QueueReporting")],
            DocUrl = "https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration",
        };
    }

    /// <summary>
    /// Delivery Optimization download mode. Only mode 3 shares with internet peers. Without a policy
    /// the user's choice lives in the NetworkService hive, which a standard user cannot read.
    /// </summary>
    private static ProbeResult EvaluateDeliveryOptimization(ISystemReader sys)
    {
        RegRead r = sys.ReadValue(DeliveryOptimizationPolicy);
        string where = DeliveryOptimizationPolicy.ToString();

        if (r.State == ReadState.Missing)
        {
            return new ProbeResult
            {
                Verdict = Verdict.Unknown,
                FromDefault = true,
                StateText = "Not enforced",
                Evidence =
                [
                    new Evidence(where, "not set"),
                    new Evidence("Settings choice", "readable by administrators only; Windows' documented default is local network only"),
                ],
            };
        }

        if (r.State != ReadState.Found || !r.Data.IsNumber)
        {
            return new ProbeResult { Verdict = Verdict.Unknown, StateText = "Could not be read", Evidence = [new Evidence(where, r.State == ReadState.Found ? r.Data.Display : "access denied")] };
        }

        (Verdict verdict, string label) = r.Data.Number switch
        {
            0 => (Verdict.Private, "Off, no peer sharing"),
            1 => (Verdict.Private, "Local network only"),
            2 => (Verdict.Private, "Private group only"),
            3 => (Verdict.Exposed, "Shares with internet PCs"),
            99 => (Verdict.Private, "Off, simple download mode"),
            100 => (Verdict.Private, "Bypassed"),
            _ => (Verdict.Unknown, "Unrecognised mode"),
        };

        return new ProbeResult
        {
            Verdict = verdict,
            Enforced = true,
            StateText = label + " (policy)",
            Evidence = [new Evidence(where, r.Data.Display, Decisive: true)],
        };
    }
}
