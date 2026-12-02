# Telemetry Tamer

A small notification-area app for Windows 10 and 11. It checks whether Windows and some common apps
are set to share as little data as possible, tells you when one of those settings changes (after a
Windows update, for example), and can fix a setting with one click and undo the fix later.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/banner/banner-dark.svg">
    <source media="(prefers-color-scheme: light)" srcset="assets/banner/banner-light.svg">
    <img alt="Telemetry Tamer: checks your Windows privacy settings, especially after updates and restarts." src="assets/banner/banner-light.png" width="1280">
  </picture>
</p>

- **Covers** Windows diagnostic data, ads and suggestions, search, speech and typing, cross-device
  features, AI features, app permissions, telemetry services and scheduled tasks, Microsoft Edge,
  Microsoft 365 and common developer tools. [What it checks](#what-it-checks) lists every check
  with the exact registry values, services, tasks and files it reads.
- **Changes nothing unless you ask.** [What it changes](#what-it-changes) lists everything it can
  change and where it keeps its own data.
- **Never connects to the network.** [Network](#network) lists every place in the code that could
  lead to a connection.
- **Keeps watching** from sign-in to sign-out and rescans after Windows updates. See
  [How it runs](#how-it-runs-including-after-a-restart).
- **An installer or a portable zip.** One native program of about 2.3 MB; no service or driver.

## Download

Download the latest version from the [Releases page](https://github.com/sudo-csmith/telemetry-tamer/releases):

| File | What it is |
|---|---|
| `TelemetryTamer-<version>-setup-win-x64.exe` | **Installer.** Installs for your account only, without administrator rights, into `%LOCALAPPDATA%\Programs\TelemetryTamer`. Adds a Start menu shortcut and an entry in Settings > Apps, and asks whether Telemetry Tamer should start when you sign in. |
| `TelemetryTamer-<version>-portable-win-x64.zip` | **Portable.** Unzip it anywhere and run `TelemetryTamer.exe`. Nothing is installed; on its first start it asks whether it should start with Windows. |
| `SHA256SUMS.txt` | SHA-256 checksums of both files. |

Both contain the same program, with its license and the third-party notices. They are built from
this repository by the [Build workflow](.github/workflows/build.yml) on GitHub's machines; releases are
never built anywhere else.

**Not code-signed.** The files are not signed with a code-signing certificate, so Windows SmartScreen
may show "Windows protected your PC" the first time you run one. Choose **More info**, check that the
file name is right, then **Run anyway**. To check a download first, compare its checksum with
`SHA256SUMS.txt`:

```powershell
Get-FileHash .\TelemetryTamer-1.0.0-setup-win-x64.exe -Algorithm SHA256
```

### Administrator rights

| When | Needed? |
|---|---|
| Installing, uninstalling, or running the portable version | No |
| Scanning, and fixing or undoing settings that belong to your account | No |
| Fixing or undoing machine-wide settings, services or scheduled tasks | Yes: Windows asks through the normal UAC prompt, once for each Fix or Undo |
| Removing the undo data of administrator changes when you uninstall | Yes: one UAC prompt, and only if there is such data |

### Uninstall

- **Installed:** Settings > Apps > Installed apps > Telemetry Tamer > Uninstall. It closes the app and
  removes the program, the Start menu shortcut, the startup entry and the Settings > Apps entry. It
  then asks whether to remove the app's own data as well (see
  [Where it keeps its data](#where-it-keeps-its-data)); the default is to keep it, so that fixes can
  still be undone after a reinstall. Settings the app fixed stay as they are either way; to put the
  original values back, use *Undo fixes...* in the menu before uninstalling. For scripts:
  `Uninstall.exe /S` keeps the data and `Uninstall.exe /S /REMOVEDATA` removes it; the installer takes
  `/S` and `/NOSTARTUP`.
- **Portable:** run `TelemetryTamer.exe --remove-data` (add `--dry-run` to see first what it would
  remove), then delete the folder.

## Build from source

1. Install the latest [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), and Visual
   Studio 2022 or later (or its Build Tools) with the "Desktop development with C++" workload. The
   native compiler needs the MSVC linker and a Windows SDK. The .NET runtime is compiled into the
   executable, so a newer SDK also means newer runtime security fixes.
2. In PowerShell, in the repository folder:

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\build-release.ps1   # tests, then the installer and the portable zip in dist\
   ```

   or, to build and install just the program:

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\publish.ps1   # runs the tests, builds publish\TelemetryTamer.exe
   powershell -ExecutionPolicy Bypass -File tools\install.ps1   # copies it to %LOCALAPPDATA%\Programs\TelemetryTamer and starts it
   ```

`build-release.ps1` downloads NSIS, which builds the installer, from its official project page and
checks it against a pinned SHA-256 before using it. `install.ps1` needs no administrator rights; on
the first start the app asks whether it should start with Windows. `install.ps1 -Uninstall` removes
the program, its shortcut and its startup entry and keeps its data; add `-RemoveData` to remove that
too.

Building downloads the compiler and test packages from NuGet. The app itself never connects to
anything.

## Using it

The shield in the notification area shows the state at a glance:

| Icon | Meaning |
|---|---|
| Green, check mark | Everything in your profile is private |
| Amber, exclamation mark | Some settings need attention |
| Red, exclamation mark | Something changed since you last looked |
| Grey, dots | The first scan has not run yet |

Click the shield to open the window; right-click it for the menu. In the window, pick a category on
the left and a setting in the middle. The right side says what the setting does, what was found (the
exact values), what **Fix** would change and what you give up.

- **Profile** (menu) decides which checks count: *Essential*, *Balanced* (the default) or *Max*.
  Settings outside your profile are still listed, marked "not in profile".
- **Fix** and **Fix all...** show exactly what will be written before doing anything. **Undo fix**,
  or *Undo fixes...* in the menu, puts the previous values back.
- **Ignore** accepts one setting as it is, so that it no longer counts.
- **Scan now** (or F5) scans immediately. *Export report...* in the menu saves the results as
  Markdown, text or JSON.
- A notification appears only when something got worse: a setting that was private is not any more,
  or a feature appeared that was not there before.

## What it checks

Each check reads a few registry values, a Windows service, scheduled tasks or an app's settings file,
and compares them with the most private value. Where both a Group Policy value and a Settings switch
exist, the policy wins, as it does in Windows. The list below shows the places in the order the app
reads them, which is the order of precedence.

Profiles decide which checks count:

- **Essential**: data sharing with no benefit to you; nothing is lost by turning it off.
- **Balanced** (default): adds settings that cost a small convenience.
- **Max**: everything, including settings with a functional or security trade-off (location, the
  telemetry service, Defender sample submission and so on).

App checks apply only when the app is installed, and a few Windows checks only on newer builds; the
list says when. `HKLM` and `HKCU` stand for `HKEY_LOCAL_MACHINE` and `HKEY_CURRENT_USER`, `%NAME%` is
an environment variable such as `%LOCALAPPDATA%`, and "(administrator)" marks a change that needs
administrator approval.

<!-- BEGIN GENERATED CHECK LIST -->
84 checks: 22 in the Essential profile, 33 more in Balanced and 29 more in Max.

<details>
<summary><strong>Diagnostics &amp; feedback</strong> (12)</summary>

- **Diagnostic data level** (Essential, `diag.level`): How much diagnostic data Windows sends to Microsoft. "Optional" adds the websites you browse in Edge, how you use apps and features, enhanced error reports and, with the inking option, what you type and write. "Required" is the minimum on Home and Pro; a policy value of 0 (off) is only honoured on Enterprise, Education and Server and behaves as Required elsewhere.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowTelemetry`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowTelemetry_PolicyManager`; `HKCU\Software\Policies\Microsoft\Windows\DataCollection\AllowTelemetry`; `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection\AllowTelemetry`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\DisableTelemetryOptInSettingsUx`.
  - Fix: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowTelemetry` to 0 (DWORD) or 1 (DWORD), depending on the PC (administrator).
  - By hand: Settings > Privacy & security > Diagnostics & feedback > Send optional diagnostic data
  - Learn more opens: https://learn.microsoft.com/windows/privacy/configure-windows-diagnostic-data-in-your-organization
- **Personalized offers (tailored experiences)** (Essential, `diag.tailored`): Lets Microsoft use your diagnostic data to personalize tips, ads and recommendations. Newer builds call this "Personalized offers"; older ones "Tailored experiences".
  - Reads: `HKCU\Software\Policies\Microsoft\Windows\CloudContent\DisableTailoredExperiencesWithDiagnosticData`; `HKCU\Software\Microsoft\Windows\CurrentVersion\Privacy\TailoredExperiencesWithDiagnosticDataEnabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\Privacy\PersonalizedOffersEnabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\TailoredExperiencesWithDiagnosticDataEnabled\Value`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\PersonalizedOffersEnabled\Value`.
  - Fix, only what is needed: set `HKCU\Software\Policies\Microsoft\Windows\CloudContent\DisableTailoredExperiencesWithDiagnosticData` to 1 (DWORD) (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\Privacy\TailoredExperiencesWithDiagnosticDataEnabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\Privacy\PersonalizedOffersEnabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\TailoredExperiencesWithDiagnosticDataEnabled\Value` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\PersonalizedOffersEnabled\Value` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Diagnostics & feedback > Personalized offers
  - Learn more opens: https://support.microsoft.com/windows/diagnostics-feedback-and-privacy-in-windows-28808a2b-a31b-dd73-dcd3-4559a5199319
- **Improve inking and typing** (Essential, `diag.inking-typing`): Sends samples of what you type and handwrite to Microsoft to improve language recognition and suggestions.
  - Reads: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput\AllowLinguisticDataCollection`; `HKCU\Software\Microsoft\Input\TIPC\Enabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\ImproveInkingAndTyping\Value`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput\AllowLinguisticDataCollection` to 0 (DWORD) (administrator); set `HKCU\Software\Microsoft\Input\TIPC\Enabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\ImproveInkingAndTyping\Value` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Diagnostics & feedback > Improve inking and typing
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-textinput#allowlinguisticdatacollection
- **Feedback requests** (Balanced, `diag.feedback`): Windows periodically asks you to rate features and send feedback through Feedback Hub. This is prompting only; it does not change how much diagnostic data is sent.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\DoNotShowFeedbackNotifications`; `HKCU\Software\Microsoft\Siuf\Rules\NumberOfSIUFInPeriod`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\DoNotShowFeedbackNotifications` to 1 (DWORD) (administrator); set `HKCU\Software\Microsoft\Siuf\Rules\NumberOfSIUFInPeriod` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Diagnostics & feedback > Feedback frequency
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
- **Device name in diagnostic data** (Essential, `diag.device-name`): Whether this PC's name is included in the diagnostic data sent to Microsoft. It is left out unless a policy turns it on.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowDeviceNameInTelemetry`.
  - Fix: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowDeviceNameInTelemetry` to 0 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy#allowdevicenameindiagnosticdata
- **Limit diagnostic logs and crash dumps** (Max, `diag.limit-logs-dumps`): Two policies that stop Windows uploading extra diagnostic logs and full memory dumps. They only matter while optional diagnostic data is on, so with "Required only" they are a safeguard against the level being raised later.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\LimitDiagnosticLogCollection`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\LimitDumpCollection`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\LimitDiagnosticLogCollection` to 1 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\LimitDumpCollection` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-system#limitdiagnosticlogcollection
- **Windows Error Reporting** (Max, `diag.error-reporting`): Sends crash and hang reports to Microsoft. At the Required level these contain crash metadata but not memory dumps.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting\Disabled`; `HKCU\Software\Policies\Microsoft\Windows\Windows Error Reporting\Disabled`; `HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\Disabled`; `HKCU\Software\Microsoft\Windows\Windows Error Reporting\Disabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting\Disabled` to 1 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Windows\Windows Error Reporting\Disabled` to 1 (DWORD) (administrator); set `HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\Disabled` to 1 (DWORD) (administrator); set `HKCU\Software\Microsoft\Windows\Windows Error Reporting\Disabled` to 1 (DWORD).
  - Learn more opens: https://learn.microsoft.com/windows/win32/wer/wer-settings
- **Customer Experience Improvement Program** (Balanced, `diag.ceip`): A legacy usage-data program. Windows 11 still ships its policy and scheduled tasks, and the application compatibility telemetry settings are documented as depending on it.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\SQMClient\Windows\CEIPEnable`.
  - Fix: set `HKLM\SOFTWARE\Policies\Microsoft\SQMClient\Windows\CEIPEnable` to 0 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-icm
- **Application compatibility telemetry** (Balanced, `diag.app-telemetry`): The Application Telemetry engine and Inventory Collector record which programs you run and install, and report them to Microsoft for compatibility analysis.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\AITEnable`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\DisableInventory`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\AITEnable` to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\DisableInventory` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-appcompat
- **App and device inventory** (Balanced, `diag.app-inventory`): Added in Windows 11 24H2: traces app installs, samples which system APIs apps call, and records each app's footprint, for upload as compatibility data.
  - Applies on Windows build 26100 (Windows 11 24H2) and later.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\DisableInstallTracing`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\DisableAPISampling`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\DisableApplicationFootprint`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\DisableInstallTracing` to 1 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\DisableAPISampling` to 1 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat\DisableApplicationFootprint` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-appdeviceinventory
- **Malicious Software Removal Tool reports** (Max, `diag.msrt`): After its monthly scan, the Malicious Software Removal Tool reports what it found and removed to Microsoft.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\MRT\DontReportInfectionInformation`.
  - Fix: set `HKLM\SOFTWARE\Policies\Microsoft\MRT\DontReportInfectionInformation` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
- **Automatic sample submission (Defender)** (Max, `diag.defender-samples`): Microsoft Defender uploads suspicious files from this PC to Microsoft for analysis without asking first.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows Defender\Spynet\SubmitSamplesConsent`; `HKLM\SOFTWARE\Microsoft\Windows Defender\Spynet\SubmitSamplesConsent`.
  - Fix: none automatic.
  - By hand: Open Windows Security > Virus & threat protection > Manage settings, and turn off "Automatic sample submission".
  - Learn more opens: https://learn.microsoft.com/defender-endpoint/enable-cloud-protection-microsoft-defender-antivirus

</details>

<details>
<summary><strong>Ads &amp; suggestions</strong> (16)</summary>

- **Advertising ID** (Essential, `ads.advertising-id`): A per-user identifier that apps and ad networks use to build a profile of you across apps and show personalized ads.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo\DisabledByGroupPolicy`; `HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo\Enabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\AdvertisingInfo\Value`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo\DisabledByGroupPolicy` to 1 (DWORD) (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo\Enabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\AdvertisingInfo\Value` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Recommendations & offers (General on older builds) > Advertising ID
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy#disableadvertisingid
- **Suggested content in Settings** (Essential, `ads.settings-suggestions`): Shows Microsoft's suggestions and promotions for apps, services and features inside the Settings app.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-353696Enabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-338393Enabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-353694Enabled`.
  - Fix, only what is needed: set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-353696Enabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-338393Enabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-353694Enabled` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Recommendations & offers (General on older builds) > Show me suggested content in the Settings app
- **Account notifications in Settings** (Essential, `ads.settings-notifications`): Shows Microsoft account prompts in Settings, such as reminders to back up to OneDrive or subscribe to Microsoft 365.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\SystemSettings\AccountNotifications\EnableAccountNotifications`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\SystemSettings\AccountNotifications\EnableAccountNotifications` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Recommendations & offers (General on older builds) > Show me notifications in the Settings app
- **Start menu recommendations** (Essential, `ads.start-recommendations`): Shows tips, app promotions and other recommended content from Microsoft in the Start menu.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_IrisRecommendations`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_IrisRecommendations` to 0 (DWORD).
  - By hand: Settings > Personalization > Start > Show recommendations for tips, app promotions, and more
- **Account notifications in Start** (Essential, `ads.start-account-notifications`): Shows Microsoft account prompts on your profile picture in the Start menu, such as OneDrive backup and Microsoft 365 offers.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_AccountNotifications`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_AccountNotifications` to 0 (DWORD).
  - By hand: Settings > Personalization > Start > Show account-related notifications
- **Lock screen tips and promotions** (Essential, `ads.lock-screen-tips`): Shows "fun facts, tips, tricks" and promotions from Microsoft on the lock screen when it uses a picture or slideshow.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\RotatingLockScreenOverlayEnabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-338387Enabled`.
  - Fix, only what is needed: set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\RotatingLockScreenOverlayEnabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-338387Enabled` to 0 (DWORD).
  - By hand: Settings > Personalization > Lock screen > Get fun facts, tips, tricks, and more on your lock screen
- **Welcome experience after updates** (Essential, `ads.welcome-experience`): After updates, opens a full-screen page that highlights new and suggested Microsoft features and services.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-310093Enabled`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-310093Enabled` to 0 (DWORD).
  - By hand: Settings > System > Notifications > Additional settings > Show the Windows welcome experience
- **"Finish setting up your device" prompts** (Essential, `ads.finish-setup`): Periodically shows a full-screen prompt to sign up for Microsoft services such as OneDrive, Microsoft 365 and Phone Link.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement\ScoobeSystemSettingEnabled`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement\ScoobeSystemSettingEnabled` to 0 (DWORD).
  - By hand: Settings > System > Notifications > Additional settings > Suggest ways to get the most out of Windows
- **Tips and suggestions notifications** (Essential, `ads.tips`): Sends notifications with tips and suggestions about Windows and Microsoft products.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-338389Enabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SoftLandingEnabled`.
  - Fix, only what is needed: set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SubscribedContent-338389Enabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SoftLandingEnabled` to 0 (DWORD).
  - By hand: Settings > System > Notifications > Additional settings > Get tips and suggestions when using Windows
- **Promotions in File Explorer** (Essential, `ads.sync-provider`): Lets sync providers, in practice OneDrive, show promotional banners inside File Explorer.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowSyncProviderNotifications`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowSyncProviderNotifications` to 0 (DWORD).
  - By hand: File Explorer > ... > Options > View > Show sync provider notifications
- **Automatic install of suggested apps** (Balanced, `ads.silent-apps`): Allows Windows to download and install apps that Microsoft promotes without asking. Microsoft does not document this value; it is reported only when it is present and on.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SilentInstalledAppsEnabled`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SilentInstalledAppsEnabled` to 0 (DWORD).
- **Device usage personalization** (Balanced, `ads.device-usage`): You told Windows how you use this PC (gaming, school, business and so on) so that Microsoft can personalize tips, ads and recommendations.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\gaming\Intent`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\family\Intent`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\creative\Intent`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\schoolwork\Intent`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\entertainment\Intent`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\business\Intent`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\developer\Intent`.
  - Fix, only what is needed: set `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\gaming\Intent` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\family\Intent` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\creative\Intent` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\schoolwork\Intent` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\entertainment\Intent` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\business\Intent` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CloudExperienceHost\Intent\developer\Intent` to 0 (DWORD).
  - By hand: Settings > Personalization > Device usage
- **App launch tracking** (Balanced, `ads.app-launch-tracking`): Windows records which apps you start to personalize Start and search results.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_TrackProgs`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_TrackProgs` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Recommendations & offers (General on older builds) > Let Windows improve Start and search results by tracking app launches
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
- **Websites can read your language list** (Balanced, `ads.language-list`): Shares the list of languages installed on this PC with websites, which adds to your browser fingerprint.
  - Reads: `HKCU\Control Panel\International\User Profile\HttpAcceptLanguageOptOut`.
  - Fix: set `HKCU\Control Panel\International\User Profile\HttpAcceptLanguageOptOut` to 1 (DWORD).
  - By hand: Settings > Privacy & security > Recommendations & offers (General on older builds) > Let websites show me locally relevant content by accessing my language list
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
- **Online tips in Settings** (Balanced, `ads.online-tips`): The Settings app downloads tips, help text and videos from Microsoft as you move between pages.
  - Reads: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer\AllowOnlineTips`.
  - Fix: set `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer\AllowOnlineTips` to 0 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-settings#allowonlinetips
- **Widgets and news feed** (Max, `ads.widgets`): The Widgets board loads a personalized news and advertising feed from Microsoft, and shows live content on the taskbar.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Dsh\AllowNewsAndInterests`.
  - Fix: none automatic.
  - By hand: Windows does not let other programs change this policy. On Pro and higher, run gpedit.msc and set Computer Configuration > Administrative Templates > Windows Components > Widgets > Allow widgets to Disabled. On Home, turn Widgets off under Settings > Personalization > Taskbar, which hides the button only.
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-newsandinterests

</details>

<details>
<summary><strong>Search</strong> (4)</summary>

- **Web results in Start search** (Balanced, `search.web`): Everything you type into Start or the taskbar search box is sent to Bing to show web results and suggestions.
  - Reads: `HKCU\Software\Policies\Microsoft\Windows\Explorer\DisableSearchBoxSuggestions`; `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsWebSuggestionsEnabled`.
  - Fix, only what is needed: set `HKCU\Software\Policies\Microsoft\Windows\Explorer\DisableSearchBoxSuggestions` to 1 (DWORD) (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsWebSuggestionsEnabled` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Search > Show suggested search results > Web searches (recent builds)
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-windowsexplorer
- **Cloud content search** (Balanced, `search.cloud`): Start search also looks through your Microsoft account and work or school account content, such as OneDrive, Outlook and Bing history.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Search\AllowCloudSearch`; `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsMSACloudSearchEnabled`; `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsAADCloudSearchEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Search\AllowCloudSearch` to 0 (DWORD) (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsMSACloudSearchEnabled` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsAADCloudSearchEnabled` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Search > Cloud content search
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-search#allowcloudsearch
- **Search highlights** (Balanced, `search.highlights`): The search box downloads daily content from Bing, such as holidays, trending searches and promotions.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Search\EnableDynamicContentInWSB`; `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsDynamicSearchBoxEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Search\EnableDynamicContentInWSB` to 0 (DWORD) (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsDynamicSearchBoxEnabled` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Search > Show search highlights
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-search#enabledynamiccontentinwsb
- **Search history on this device** (Max, `search.history`): Windows keeps a history of what you searched for on this PC to improve suggestions. It stays on the device.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsDeviceSearchHistoryEnabled`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsDeviceSearchHistoryEnabled` to 0 (DWORD).
  - By hand: Windows protects its search settings against changes by other programs on some builds. If the fix is rejected, change the toggle in Settings instead.

</details>

<details>
<summary><strong>Speech, inking &amp; typing</strong> (3)</summary>

- **Online speech recognition** (Balanced, `input.online-speech`): Sends your voice recordings to Microsoft's cloud speech service for dictation and voice features in apps.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\InputPersonalization\AllowInputPersonalization`; `HKCU\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy\HasAccepted`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\InputPersonalization\AllowInputPersonalization` to 0 (DWORD) (administrator); set `HKCU\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy\HasAccepted` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Speech
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy#allowinputpersonalization
- **Custom inking and typing dictionary** (Balanced, `input.personalization`): Windows collects what you type and handwrite, and your contacts' names, to build a personal dictionary for suggestions.
  - Reads: `HKCU\Software\Microsoft\InputPersonalization\RestrictImplicitTextCollection`; `HKCU\Software\Microsoft\InputPersonalization\RestrictImplicitInkCollection`; `HKCU\Software\Microsoft\InputPersonalization\TrainedDataStore\HarvestContacts`; `HKCU\Software\Microsoft\Personalization\Settings\AcceptedPrivacyPolicy`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\InkingAndTypingPersonalization\Value`.
  - Fix, only what is needed: set `HKCU\Software\Microsoft\InputPersonalization\RestrictImplicitTextCollection` to 1 (DWORD); set `HKCU\Software\Microsoft\InputPersonalization\RestrictImplicitInkCollection` to 1 (DWORD); set `HKCU\Software\Microsoft\InputPersonalization\TrainedDataStore\HarvestContacts` to 0 (DWORD); set `HKCU\Software\Microsoft\Personalization\Settings\AcceptedPrivacyPolicy` to 0 (DWORD); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\InkingAndTypingPersonalization\Value` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Inking & typing personalization
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
- **Voice activation for apps** (Max, `input.voice-activation`): Lets apps keep listening through the microphone for their wake word, including while the device is locked.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsActivateWithVoice`; `HKCU\Software\Microsoft\Speech_OneCore\Settings\VoiceActivation\UserPreferenceForAllApps\AgentActivationEnabled`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsActivateWithVoiceAboveLock`; `HKCU\Software\Microsoft\Speech_OneCore\Settings\VoiceActivation\UserPreferenceForAllApps\AgentActivationOnLockScreenEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsActivateWithVoice` to 2 (DWORD) (administrator); set `HKCU\Software\Microsoft\Speech_OneCore\Settings\VoiceActivation\UserPreferenceForAllApps\AgentActivationEnabled` to 0 (DWORD); set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsActivateWithVoiceAboveLock` to 2 (DWORD) (administrator); set `HKCU\Software\Microsoft\Speech_OneCore\Settings\VoiceActivation\UserPreferenceForAllApps\AgentActivationOnLockScreenEnabled` to 0 (DWORD).
  - By hand: Settings > Privacy & security > Voice activation
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services

</details>

<details>
<summary><strong>Activity &amp; cross-device</strong> (4)</summary>

- **Activity history** (Max, `activity.history`): Windows records the apps, files and sites you use. Since January 2024 this history is no longer uploaded to Microsoft and stays on the device. The Settings toggle is not stored anywhere this app can read, so only the policy is checked.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\EnableActivityFeed`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\PublishUserActivities`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\EnableActivityFeed` to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\PublishUserActivities` to 0 (DWORD) (administrator).
  - By hand: Settings > Privacy & security > Activity history
  - Learn more opens: https://support.microsoft.com/windows/windows-activity-history-and-your-privacy-2b279964-44ec-8c2f-e0c2-6779b07d2cbd
- **Clipboard sync across devices** (Balanced, `activity.clipboard-sync`): Uploads what you copy to Microsoft's cloud so it can be pasted on your other devices. Clipboard history on this PC is a separate, local feature.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\AllowCrossDeviceClipboard`; `HKCU\Software\Microsoft\Clipboard\EnableCloudClipboard`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\AllowCrossDeviceClipboard` to 0 (DWORD) (administrator); set `HKCU\Software\Microsoft\Clipboard\EnableCloudClipboard` to 0 (DWORD).
  - By hand: Settings > System > Clipboard > Clipboard history across your devices
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy#allowcrossdeviceclipboard
- **Share across devices** (Max, `activity.share-across-devices`): Lets apps on your other devices signed in with the same Microsoft account open apps and continue experiences on this PC, through Microsoft's device graph.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\EnableCdp`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CDP\RomeSdkChannelUserAuthzPolicy`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\EnableCdp` to 0 (DWORD) (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CDP\RomeSdkChannelUserAuthzPolicy` to 0 (DWORD).
  - By hand: Settings > Apps > Advanced app settings > Share across devices
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-grouppolicy
- **Resume from other devices** (Max, `activity.resume`): Windows offers to continue on this PC what you were doing in an app on your phone, which means your phone's app activity is shared with it.
  - Applies on Windows build 26100 (Windows 11 24H2) and later.
  - Reads: `HKCU\Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration\IsResumeAllowed`.
  - Fix: set `HKCU\Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration\IsResumeAllowed` to 0 (DWORD).
  - By hand: Settings > Apps > Resume

</details>

<details>
<summary><strong>AI features</strong> (7)</summary>

- **Recall snapshots** (Balanced, `ai.recall`): Recall takes a snapshot of your screen every few seconds and indexes it so you can search everything you have seen. It only runs on Copilot+ PCs and only after you opt in; the policy guarantees it stays off, including after updates, and deletes existing snapshots.
  - Applies on Windows build 26100 (Windows 11 24H2) and later.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI\AllowRecallEnablement`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI\DisableAIDataAnalysis`; `HKCU\Software\Policies\Microsoft\Windows\WindowsAI\DisableAIDataAnalysis`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI\AllowRecallEnablement` to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI\DisableAIDataAnalysis` to 1 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Windows\WindowsAI\DisableAIDataAnalysis` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/manage-recall
- **Experimental agentic features** (Balanced, `ai.agentic`): Lets AI agents run in their own workspace on this PC and act on your apps and files. It is off unless someone turned it on.
  - Applies on Windows build 26100 (Windows 11 24H2) and later.
  - Reads: `HKLM\SYSTEM\CurrentControlSet\Services\IsoEnvBroker\Enabled`.
  - Fix: none automatic.
  - By hand: Open Settings > System > AI components and turn off "Experimental agentic features".
- **Click to Do** (Max, `ai.click-to-do`): Analyses what is on your screen to offer AI actions on text and images. It runs on Copilot+ PCs; some actions send the selected content to online services.
  - Applies on Windows build 26100 (Windows 11 24H2) and later.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI\DisableClickToDo`; `HKCU\Software\Policies\Microsoft\Windows\WindowsAI\DisableClickToDo`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI\DisableClickToDo` to 1 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Windows\WindowsAI\DisableClickToDo` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/manage-click-to-do
- **Apps can use Windows AI models** (Max, `ai.system-models`): The "Text and image generation" permission lets apps use the generative AI models built into Windows. The models run on this PC.
  - Applies on Windows build 26100 (Windows 11 24H2) and later.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsAccessSystemAIModels`; `HKLM\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\systemAIModels\Value`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\systemAIModels\Value`.
  - Fix: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsAccessSystemAIModels` to 2 (DWORD) (administrator).
  - By hand: Settings > Privacy & security > Text and image generation
- **Microsoft Copilot app** (Max, `ai.copilot-app`): The Copilot app is installed for your account. What you type or say to it is processed by Microsoft's online service. The old "Turn off Windows Copilot" policy does not apply to this app, so the only reliable control is to uninstall it.
  - Applies on Windows build 22621 (Windows 11 22H2) and later.
  - Reads: whether `%LOCALAPPDATA%\Packages\Microsoft.Copilot_8wekyb3d8bbwe` exists.
  - Fix: none automatic.
  - By hand: Open Settings > Apps > Installed apps, find Copilot, and choose Uninstall.
  - Learn more opens: https://learn.microsoft.com/windows/client-management/manage-windows-copilot
- **AI features in Paint** (Max, `ai.paint`): Cocreator, Image Creator and Generative Fill in Paint send your prompts, and for some features your image, to Microsoft's online service.
  - Applies on Windows build 22621 (Windows 11 22H2) and later.
  - Reads: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableCocreator`; `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableImageCreator`; `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableGenerativeFill`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableCocreator` to 1 (DWORD) (administrator); set `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableImageCreator` to 1 (DWORD) (administrator); set `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableGenerativeFill` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-windowsai
- **AI features in Notepad** (Max, `ai.notepad`): Rewrite, Summarize and Write in Notepad send the text you select to Microsoft's online service when you use them.
  - Applies on Windows build 22621 (Windows 11 22H2) and later.
  - Reads: `HKLM\SOFTWARE\Policies\WindowsNotepad\DisableAIFeatures`.
  - Fix: set `HKLM\SOFTWARE\Policies\WindowsNotepad\DisableAIFeatures` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/windows/client-management/manage-notepad

</details>

<details>
<summary><strong>Location &amp; permissions</strong> (4)</summary>

- **Location services** (Max, `perm.location`): Windows and apps can determine where this PC is, using Wi-Fi networks, IP address and GPS, with help from Microsoft's location service.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors\DisableLocation`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsAccessLocation`; `HKLM\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location\Value`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location\Value`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors\DisableLocation` to 1 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsAccessLocation` to 2 (DWORD) (administrator); set `HKLM\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location\Value` to "Deny" (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location\Value` to "Deny".
  - By hand: Settings > Privacy & security > Location
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
- **Find my device** (Max, `perm.find-my-device`): Periodically saves this PC's location to your Microsoft account so you can locate it if it is lost.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\FindMyDevice\AllowFindMyDevice`; `HKLM\SOFTWARE\Microsoft\MdmCommon\SettingValues\LocationSyncEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\FindMyDevice\AllowFindMyDevice` to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Microsoft\MdmCommon\SettingValues\LocationSyncEnabled` to 0 (DWORD) (administrator).
  - By hand: Settings > Privacy & security > Find my device
  - Learn more opens: https://learn.microsoft.com/windows/client-management/mdm/policy-csp-experience#allowfindmydevice
- **Apps can read your account info** (Balanced, `perm.account-info`): Lets apps read your name, picture and other account details.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsAccessAccountInfo`; `HKLM\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\userAccountInformation\Value`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\userAccountInformation\Value`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsAccessAccountInfo` to 2 (DWORD) (administrator); set `HKLM\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\userAccountInformation\Value` to "Deny" (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\userAccountInformation\Value` to "Deny".
  - By hand: Settings > Privacy & security > Account info
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
- **Apps can read diagnostics about other apps** (Balanced, `perm.app-diagnostics`): Lets apps see which other apps are running and details about them, such as names and resource use.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsGetDiagnosticInfo`; `HKLM\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics\Value`; `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics\Value`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy\LetAppsGetDiagnosticInfo` to 2 (DWORD) (administrator); set `HKLM\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics\Value` to "Deny" (administrator); set `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics\Value` to "Deny".
  - By hand: Settings > Privacy & security > App diagnostics
  - Learn more opens: https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services

</details>

<details>
<summary><strong>Services &amp; tasks</strong> (7)</summary>

- **Update sharing with PCs on the internet** (Balanced, `bg.delivery-optimization`): Delivery Optimization can upload parts of Windows and Store updates from this PC to strangers' PCs, which reveals your IP address to them and uses your connection. The Settings choice is stored where only administrators can read it, so without a policy this cannot be verified; Windows' documented default is local network only.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization\DODownloadMode`.
  - Fix: set `HKLM\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization\DODownloadMode` to 0 (DWORD) (administrator).
  - By hand: Settings > Windows Update > Advanced options > Delivery Optimization
  - Learn more opens: https://learn.microsoft.com/windows/deployment/do/waas-delivery-optimization-reference
- **Connected User Experiences and Telemetry service** (Max, `bg.diagtrack`): The DiagTrack service collects diagnostic and usage events and transmits them to Microsoft.
  - Reads: service `DiagTrack`.
  - Fix: set service `DiagTrack` to Disabled and stop it (administrator).
  - Learn more opens: https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server
- **Customer Experience Improvement tasks** (Balanced, `bg.tasks-ceip`): Scheduled tasks that collect usage data for the Customer Experience Improvement Program, including USB device statistics, and upload it.
  - Reads: scheduled task `\Microsoft\Windows\Customer Experience Improvement Program\Consolidator`; scheduled task `\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip`.
  - Fix, only what is needed: disable scheduled task `\Microsoft\Windows\Customer Experience Improvement Program\Consolidator` (administrator); disable scheduled task `\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip` (administrator).
  - Learn more opens: https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration
- **Compatibility Appraiser tasks** (Max, `bg.tasks-compat`): Scheduled tasks that run the compatibility telemetry runner (compattelrunner.exe) to inventory your programs and hardware and report them to Microsoft.
  - Reads: scheduled task `\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser`; scheduled task `\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp`; scheduled task `\Microsoft\Windows\Application Experience\ProgramDataUpdater`.
  - Fix, only what is needed: disable scheduled task `\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser` (administrator); disable scheduled task `\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp` (administrator); disable scheduled task `\Microsoft\Windows\Application Experience\ProgramDataUpdater` (administrator).
  - Learn more opens: https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration
- **Disk diagnostic data collector task** (Balanced, `bg.tasks-disk`): A scheduled task that collects general disk and system information and sends it to Microsoft for users in the Customer Experience Improvement Program.
  - Reads: scheduled task `\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector`.
  - Fix: disable scheduled task `\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector` (administrator).
  - Learn more opens: https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration
- **Autochk data proxy task** (Balanced, `bg.tasks-autochk`): A scheduled task that collects and uploads disk-check (autochk) data for users in the Customer Experience Improvement Program.
  - Reads: scheduled task `\Microsoft\Windows\Autochk\Proxy`.
  - Fix: disable scheduled task `\Microsoft\Windows\Autochk\Proxy` (administrator).
  - Learn more opens: https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration
- **Error report upload task** (Max, `bg.tasks-wer`): A scheduled task that uploads queued Windows Error Reporting reports (wermgr.exe -upload).
  - Reads: scheduled task `\Microsoft\Windows\Windows Error Reporting\QueueReporting`.
  - Fix: disable scheduled task `\Microsoft\Windows\Windows Error Reporting\QueueReporting` (administrator).
  - Learn more opens: https://learn.microsoft.com/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration

</details>

<details>
<summary><strong>Microsoft Edge</strong> (13)</summary>

- **Edge diagnostic data** (Essential, `edge.diagnostic-data`): How much usage and browsing data Edge sends to Microsoft. Optional data includes the sites you visit. Without an Edge policy, Edge follows the Windows diagnostic data level; in the European Economic Area it uses its own setting instead, which this app cannot read.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\DiagnosticData`; `HKCU\Software\Policies\Microsoft\Edge\DiagnosticData`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowTelemetry`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowTelemetry_PolicyManager`; `HKCU\Software\Policies\Microsoft\Windows\DataCollection\AllowTelemetry`; `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection\AllowTelemetry`; `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\DisableTelemetryOptInSettingsUx`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\DiagnosticData` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\DiagnosticData` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy > Optional diagnostic data
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-browser-policies/diagnosticdata
- **Personalization from browsing data** (Balanced, `edge.personalization`): Lets Microsoft save your browsing history, favorites and usage to personalize Edge, ads, search, shopping and news.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\PersonalizationReportingEnabled`; `HKCU\Software\Policies\Microsoft\Edge\PersonalizationReportingEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\PersonalizationReportingEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\PersonalizationReportingEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Shopping assistant** (Balanced, `edge.shopping`): Sends the shopping pages you visit to Microsoft to look up price comparisons, coupons and rebates.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\EdgeShoppingAssistantEnabled`; `HKCU\Software\Policies\Microsoft\Edge\EdgeShoppingAssistantEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\EdgeShoppingAssistantEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\EdgeShoppingAssistantEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Recommendations and promotions** (Balanced, `edge.recommendations`): Edge shows recommendations, feature promotions and "spotlight" suggestions from Microsoft, in the browser and as notifications.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\ShowRecommendationsEnabled`; `HKCU\Software\Policies\Microsoft\Edge\ShowRecommendationsEnabled`; `HKLM\SOFTWARE\Policies\Microsoft\Edge\SpotlightExperiencesAndRecommendationsEnabled`; `HKCU\Software\Policies\Microsoft\Edge\SpotlightExperiencesAndRecommendationsEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\ShowRecommendationsEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\ShowRecommendationsEnabled` to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Edge\SpotlightExperiencesAndRecommendationsEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\SpotlightExperiencesAndRecommendationsEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Search results telemetry** (Balanced, `edge.search-telemetry`): Reports the searches you make on other search engines, and the results you click, to Microsoft to improve Bing.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\Edge3PSerpTelemetryEnabled`; `HKCU\Software\Policies\Microsoft\Edge\Edge3PSerpTelemetryEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\Edge3PSerpTelemetryEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\Edge3PSerpTelemetryEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Address bar suggestions** (Max, `edge.search-suggestions`): Sends what you type in the address bar to your search provider as you type, and includes typed text and visited URLs in telemetry.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\SearchSuggestEnabled`; `HKCU\Software\Policies\Microsoft\Edge\SearchSuggestEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\SearchSuggestEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\SearchSuggestEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Navigation error web services** (Max, `edge.error-services`): When a page fails to load, Edge contacts Microsoft services to check connectivity and suggest similar addresses, which sends them the address you tried.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\ResolveNavigationErrorsUseWebService`; `HKCU\Software\Policies\Microsoft\Edge\ResolveNavigationErrorsUseWebService`; `HKLM\SOFTWARE\Policies\Microsoft\Edge\AlternateErrorPagesEnabled`; `HKCU\Software\Policies\Microsoft\Edge\AlternateErrorPagesEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\ResolveNavigationErrorsUseWebService` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\ResolveNavigationErrorsUseWebService` to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Edge\AlternateErrorPagesEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\AlternateErrorPagesEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Tab organization service** (Max, `edge.tab-services`): Sends the addresses and titles of your open tabs to a Microsoft service that suggests tab groups.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\TabServicesEnabled`; `HKCU\Software\Policies\Microsoft\Edge\TabServicesEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\TabServicesEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\TabServicesEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Text prediction and online proofing** (Max, `edge.typing-services`): Sends text you type into web pages to Microsoft for writing predictions and for Microsoft Editor's spelling and grammar checks.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\TextPredictionEnabled`; `HKCU\Software\Policies\Microsoft\Edge\TextPredictionEnabled`; `HKLM\SOFTWARE\Policies\Microsoft\Edge\MicrosoftEditorProofingEnabled`; `HKCU\Software\Policies\Microsoft\Edge\MicrosoftEditorProofingEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\TextPredictionEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\TextPredictionEnabled` to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Policies\Microsoft\Edge\MicrosoftEditorProofingEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\MicrosoftEditorProofingEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Visual search** (Max, `edge.visual-search`): Offers to search for images on web pages with Bing, which uploads the image you pick.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\VisualSearchEnabled`; `HKCU\Software\Policies\Microsoft\Edge\VisualSearchEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\VisualSearchEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\VisualSearchEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **AI-powered history search** (Max, `edge.history-ai`): Indexes the content of pages you visit so you can search your history in natural language.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\EdgeHistoryAISearchEnabled`; `HKCU\Software\Policies\Microsoft\Edge\EdgeHistoryAISearchEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\EdgeHistoryAISearchEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\EdgeHistoryAISearchEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **New tab page feed** (Max, `edge.new-tab-content`): Loads Microsoft's personalized news and advertising feed on every new tab.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\NewTabPageContentEnabled`; `HKCU\Software\Policies\Microsoft\Edge\NewTabPageContentEnabled`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\NewTabPageContentEnabled` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\NewTabPageContentEnabled` to 0 (DWORD) (administrator).
  - By hand: edge://settings/privacy (or edge://policy to see what is enforced)
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies
- **Experimentation service** (Max, `edge.experimentation`): Edge regularly contacts Microsoft to enrol the browser in experiments that change features on your PC. On unmanaged PCs it receives experiments and configurations.
  - Applies only if one of these exists: `%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe`; `%ProgramFiles%\Microsoft\Edge\Application\msedge.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\Edge\ExperimentationAndConfigurationServiceControl`; `HKCU\Software\Policies\Microsoft\Edge\ExperimentationAndConfigurationServiceControl`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\Edge\ExperimentationAndConfigurationServiceControl` to 1 (DWORD) (administrator); set `HKCU\Software\Policies\Microsoft\Edge\ExperimentationAndConfigurationServiceControl` to 1 (DWORD) (administrator).
  - Learn more opens: https://learn.microsoft.com/deployedge/microsoft-edge-policies

</details>

<details>
<summary><strong>Microsoft 365</strong> (3)</summary>

- **Office diagnostic data** (Balanced, `office.diagnostic-data`): Without a policy, Office apps send both required and optional diagnostic data. The fix selects "Neither"; Office still sends the service data it needs to run. Microsoft documents this policy for Microsoft 365 Apps for enterprise and does not say whether consumer subscriptions honour it.
  - Applies only if key `HKLM\SOFTWARE\Microsoft\Office\ClickToRun\Configuration` exists.
  - Reads: `HKCU\Software\Policies\Microsoft\office\common\clienttelemetry\sendtelemetry`.
  - Fix: set `HKCU\Software\Policies\Microsoft\office\common\clienttelemetry\sendtelemetry` to 3 (DWORD) (administrator).
  - By hand: Any Office app > File > Account > Account Privacy > Manage Settings
  - Learn more opens: https://learn.microsoft.com/microsoft-365-apps/privacy/manage-privacy-controls
- **Optional connected experiences in Office** (Balanced, `office.optional-experiences`): Optional cloud features in Office, such as web-based add-ins and Bing-powered lookups, that are covered by Microsoft's consumer privacy terms rather than your Office licence.
  - Applies only if key `HKLM\SOFTWARE\Microsoft\Office\ClickToRun\Configuration` exists.
  - Reads: `HKCU\Software\Policies\Microsoft\office\16.0\common\privacy\controllerconnectedservicesenabled`.
  - Fix: set `HKCU\Software\Policies\Microsoft\office\16.0\common\privacy\controllerconnectedservicesenabled` to 2 (DWORD) (administrator).
  - By hand: Any Office app > File > Account > Account Privacy > Manage Settings
  - Learn more opens: https://learn.microsoft.com/microsoft-365-apps/privacy/manage-privacy-controls
- **Office experiences that analyze your content** (Max, `office.content-analysis`): Features that send the content of your documents, mail and presentations to Microsoft for analysis, such as Designer, Editor, Dictate, Translator and Copilot.
  - Applies only if key `HKLM\SOFTWARE\Microsoft\Office\ClickToRun\Configuration` exists.
  - Reads: `HKCU\Software\Policies\Microsoft\office\16.0\common\privacy\usercontentdisabled`.
  - Fix: set `HKCU\Software\Policies\Microsoft\office\16.0\common\privacy\usercontentdisabled` to 2 (DWORD) (administrator).
  - By hand: Any Office app > File > Account > Account Privacy > Manage Settings
  - Learn more opens: https://learn.microsoft.com/microsoft-365-apps/privacy/manage-privacy-controls

</details>

<details>
<summary><strong>Apps &amp; developer tools</strong> (11)</summary>

- **.NET SDK telemetry** (Essential, `apps.dotnet`): The dotnet command-line tools report which commands you run, and environment details, to Microsoft unless DOTNET_CLI_TELEMETRY_OPTOUT is set.
  - Applies only if `%ProgramFiles%\dotnet\sdk` exists.
  - Reads: `HKCU\Environment\DOTNET_CLI_TELEMETRY_OPTOUT`; `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\DOTNET_CLI_TELEMETRY_OPTOUT`.
  - Fix, only what is needed: set your environment variable `DOTNET_CLI_TELEMETRY_OPTOUT` to "1" (in `HKCU\Environment`); set `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\DOTNET_CLI_TELEMETRY_OPTOUT` to "1" (administrator).
  - Learn more opens: https://learn.microsoft.com/dotnet/core/tools/telemetry
- **PowerShell 7 telemetry** (Essential, `apps.powershell`): PowerShell 7 reports usage data to Microsoft unless POWERSHELL_TELEMETRY_OPTOUT is set. Releases from 7.4.16, 7.5.7 and 7.6.2 also stay quiet when Windows optional diagnostic data is off.
  - Applies only if `%ProgramFiles%\PowerShell\7\pwsh.exe` exists.
  - Reads: `HKCU\Environment\POWERSHELL_TELEMETRY_OPTOUT`; `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\POWERSHELL_TELEMETRY_OPTOUT`.
  - Fix, only what is needed: set your environment variable `POWERSHELL_TELEMETRY_OPTOUT` to "1" (in `HKCU\Environment`); set `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\POWERSHELL_TELEMETRY_OPTOUT` to "1" (administrator).
  - Learn more opens: https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_telemetry
- **Visual Studio Code telemetry** (Essential, `apps.vscode`): VS Code sends usage data, errors and crash reports to Microsoft unless the telemetry level is "off". Extensions have their own telemetry and may not honour this setting.
  - Applies only if one of these exists: `%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe`; `%ProgramFiles%\Microsoft VS Code\Code.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\VSCode\TelemetryLevel`; `HKCU\Software\Policies\Microsoft\VSCode\TelemetryLevel`; file `%APPDATA%\Code\User\settings.json`, setting `telemetry.telemetryLevel (or the older telemetry.enableTelemetry)`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\VSCode\TelemetryLevel` to "off" (administrator); set `HKCU\Software\Policies\Microsoft\VSCode\TelemetryLevel` to "off" (administrator).
  - By hand: In VS Code open Settings, search for "telemetry level", and choose "off".
  - Learn more opens: https://code.visualstudio.com/docs/configure/telemetry
- **Visual Studio Experience Improvement Program** (Essential, `apps.visual-studio`): Visual Studio sends optional usage and performance data to Microsoft unless you opt out. Required diagnostic data is still sent.
  - Applies only if `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe` exists.
  - Reads: `HKLM\SOFTWARE\Policies\Microsoft\VisualStudio\SQM\OptIn`; `HKLM\SOFTWARE\Microsoft\VSCommon\17.0\SQM\OptIn` (32-bit view); `HKLM\SOFTWARE\Microsoft\VSCommon\18.0\SQM\OptIn` (32-bit view).
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Microsoft\VisualStudio\SQM\OptIn` to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Microsoft\VSCommon\17.0\SQM\OptIn` (32-bit view) to 0 (DWORD) (administrator); set `HKLM\SOFTWARE\Microsoft\VSCommon\18.0\SQM\OptIn` (32-bit view) to 0 (DWORD) (administrator).
  - By hand: Visual Studio > Help > Privacy > Privacy Settings
  - Learn more opens: https://learn.microsoft.com/visualstudio/ide/visual-studio-experience-improvement-program
- **GitHub CLI telemetry** (Essential, `apps.github-cli`): GitHub CLI 2.91 and later sends pseudonymous usage telemetry to GitHub unless it is turned off. Older versions send none.
  - Applies only if one of these exists: `%ProgramFiles%\GitHub CLI\gh.exe`; `%ProgramFiles(x86)%\GitHub CLI\gh.exe`.
  - Reads: `HKCU\Environment\GH_TELEMETRY`; `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\GH_TELEMETRY`; `HKCU\Environment\DO_NOT_TRACK`; `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\DO_NOT_TRACK`; file `%APPDATA%\GitHub CLI\config.yml`, setting `telemetry`.
  - Fix, only what is needed: set your environment variable `GH_TELEMETRY` to "false" (in `HKCU\Environment`); set `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\GH_TELEMETRY` to "false" (administrator); set your environment variable `DO_NOT_TRACK` to "1" (in `HKCU\Environment`); set `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\DO_NOT_TRACK` to "1" (administrator).
  - By hand: Run: gh config set telemetry disabled
  - Learn more opens: https://docs.github.com/en/github-cli/github-cli/github-cli-telemetry
- **Azure CLI telemetry** (Essential, `apps.azure-cli`): The az command-line tool reports the commands you run to Microsoft unless data collection is turned off.
  - Applies only if one of these exists: `%ProgramFiles%\Microsoft SDKs\Azure\CLI2\wbin\az.cmd`; `%ProgramFiles(x86)%\Microsoft SDKs\Azure\CLI2\wbin\az.cmd`.
  - Reads: `HKCU\Environment\AZURE_CORE_COLLECT_TELEMETRY`; `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\AZURE_CORE_COLLECT_TELEMETRY`; file `%USERPROFILE%\.azure\config`, setting `[core] collect_telemetry`.
  - Fix, only what is needed: set your environment variable `AZURE_CORE_COLLECT_TELEMETRY` to "false" (in `HKCU\Environment`); set `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment\AZURE_CORE_COLLECT_TELEMETRY` to "false" (administrator).
  - By hand: Run: az config set core.collect_telemetry=false
  - Learn more opens: https://learn.microsoft.com/cli/azure/azure-cli-configuration
- **WinGet telemetry** (Balanced, `apps.winget`): Windows Package Manager records usage events that Windows may send to Microsoft, subject to the Windows diagnostic data level, unless telemetry is disabled in its settings file.
  - Applies only if `%LOCALAPPDATA%\Microsoft\WindowsApps\winget.exe` exists.
  - Reads: file `%LOCALAPPDATA%\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\settings.json`, setting `telemetry > disable`.
  - Fix: set `telemetry > disable` to `true` in file `%LOCALAPPDATA%\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\settings.json`, leaving the rest of the file as it was.
  - By hand: Open %LOCALAPPDATA%\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\settings.json in Notepad and add this line inside the outer braces:  "telemetry": { "disable": true }
  - Learn more opens: https://learn.microsoft.com/windows/package-manager/winget/settings
- **Firefox telemetry** (Balanced, `apps.firefox`): Firefox sends technical and interaction data to Mozilla by default. Your choice inside Firefox lives in the browser profile, which this app does not read, so only the policy is checked.
  - Applies only if one of these exists: key `HKLM\SOFTWARE\Mozilla\Mozilla Firefox`; key `HKLM\SOFTWARE\Mozilla\Mozilla Firefox` (32-bit view); `%ProgramFiles%\Mozilla Firefox\firefox.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\Mozilla\Firefox\DisableTelemetry`; `HKCU\Software\Policies\Mozilla\Firefox\DisableTelemetry`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\Mozilla\Firefox\DisableTelemetry` to 1 (DWORD) (administrator); set `HKCU\Software\Policies\Mozilla\Firefox\DisableTelemetry` to 1 (DWORD) (administrator).
  - By hand: Firefox > Settings > Privacy & Security > Firefox Data Collection and Use
  - Learn more opens: https://firefox-admin-docs.mozilla.org/reference/policies/disabletelemetry/
- **Chrome usage statistics** (Balanced, `apps.chrome`): Chrome can send usage statistics and crash reports to Google. Chrome only reliably honours its policy for this on managed PCs, so this reads the choice Chrome saved.
  - Applies only if one of these exists: `%ProgramFiles%\Google\Chrome\Application\chrome.exe`; `%ProgramFiles(x86)%\Google\Chrome\Application\chrome.exe`; `%LOCALAPPDATA%\Google\Chrome\Application\chrome.exe`.
  - Reads: file `%LOCALAPPDATA%\Google\Chrome\User Data\Local State`, setting `user_experience_metrics > reporting_enabled`.
  - Fix: none automatic.
  - By hand: In Chrome open chrome://settings/syncSetup and turn off "Help improve Chrome's features and performance".
- **PowerToys diagnostic data** (Essential, `apps.powertoys`): PowerToys sends usage data to Microsoft only if you opted in. It has been off by default since version 0.86.
  - Applies only if one of these exists: `%LOCALAPPDATA%\PowerToys\PowerToys.exe`; `%ProgramFiles%\PowerToys\PowerToys.exe`.
  - Reads: `HKLM\SOFTWARE\Policies\PowerToys\AllowDataDiagnostics`; `HKCU\Software\Policies\PowerToys\AllowDataDiagnostics`; `HKCU\Software\Classes\PowerToys\AllowDataDiagnostics`.
  - Fix, only what is needed: set `HKLM\SOFTWARE\Policies\PowerToys\AllowDataDiagnostics` to 0 (DWORD) (administrator); set `HKCU\Software\Policies\PowerToys\AllowDataDiagnostics` to 0 (DWORD) (administrator); set `HKCU\Software\Classes\PowerToys\AllowDataDiagnostics` to 0 (DWORD).
  - By hand: PowerToys Settings > General > Diagnostics & feedback
  - Learn more opens: https://github.com/microsoft/PowerToys/blob/main/DATA_AND_PRIVACY.md
- **JetBrains usage statistics** (Balanced, `apps.jetbrains`): JetBrains IDEs send anonymous usage statistics if you agreed to it. The choice is shared by all JetBrains IDEs for your account.
  - Applies only if `%APPDATA%\JetBrains\consentOptions\accepted` exists.
  - Reads: file `%APPDATA%\JetBrains\consentOptions\accepted`, setting `rsch.send.usage.stat`.
  - Fix: none automatic.
  - By hand: In any JetBrains IDE open Settings > Appearance & Behavior > System Settings > Data Sharing and clear "Send usage statistics".
  - Learn more opens: https://www.jetbrains.com/help/idea/settings-usage-statistics.html

</details>
<!-- END GENERATED CHECK LIST -->

This list is generated from the app's built-in catalog (`src/TelemetryTamer.Core/Catalog`) by a
test, which fails when the two disagree.

## What it changes

### On its own

Only its own data, listed under [Where it keeps its data](#where-it-keeps-its-data), and its startup
entry if you agreed to one. It does not change any privacy setting by itself.

The one exception is an option you have to switch on: *Restore my fixes automatically* (off by
default) re-applies a fix you made with the app when something turns that setting back on. It does
this only for settings that need no administrator rights.

### When you press Fix or Fix all

Fix shows what it will write, saves the current values, and then changes only what the list above
gives for that check:

- **Registry values**: a policy under `HKLM\SOFTWARE\Policies`, `HKCU\Software\Policies` or
  `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies`, or a setting under `HKCU` or `HKLM`.
- **Environment variables** for your account (`HKCU\Environment`), which some developer tools read as
  their opt-out. Programs started afterwards see them.
- **Windows services**: the startup type. A service that the fix disables is also stopped.
- **Scheduled tasks**: disabled.
- **WinGet's settings file**: one value is added or changed. The rest of the file, comments included,
  stays exactly as it was. If the file is not laid out as expected, it is left alone.

Machine-wide settings, services, scheduled tasks and per-user policies need administrator rights.
The app asks once, through the normal Windows UAC prompt, and runs a second copy of itself for that
step only. That copy accepts nothing but check names and positions in each check's own list of
changes, so it cannot be told to write anything else.

Checks without an automatic fix say so in the list, with how to change the setting by hand. That is
on purpose: some settings are guarded by Windows (Tamper Protection, or policies Windows blocks other
programs from writing), and some live in files that another program rewrites while it runs.

### Undo

**Undo fix** puts back exactly what was there before, including removing values that did not exist.
For a service it also restores the startup type, and starts the service again if it was running. If
you edited WinGet's settings file after the fix, undo keeps your edits and puts back only that one
value. The undo data for changes made with administrator rights is kept where only administrators
can change it.

### Where it keeps its data

| What | Where | Removed when you uninstall |
|---|---|---|
| The program, its license and the third-party notices | `%LOCALAPPDATA%\Programs\TelemetryTamer` (installer), or wherever you unzipped it | Yes |
| Start menu shortcut and Settings > Apps entry (installer only) | your Start menu; `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\TelemetryTamer` | Yes |
| Start with Windows, if you agreed | value `TelemetryTamer` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | Yes |
| Its settings, your ignore list, the last results, and undo data for your own settings | `HKCU\Software\TelemetryTamer` | Only if you say so |
| A log of scans, changes it noticed and fixes, kept under 256 KB | `%LOCALAPPDATA%\TelemetryTamer\TelemetryTamer.log` | Only if you say so |
| Undo data for changes made with administrator rights, and the result of the last such change | `HKLM\SOFTWARE\TelemetryTamer\Undo\<your account SID>` and `...\LastRun\<your account SID>` | Only if you say so; one UAC prompt |

`TelemetryTamer.exe --remove-data` removes everything in the last four rows, which is also what the
uninstaller runs when you ask it to remove the data.

## Network

Telemetry Tamer never opens a network connection. It has no telemetry, no update check and no account,
and it downloads nothing.

What backs that up:

- **The code has no networking.** It uses no networking API (no `System.Net`, sockets, WinHTTP,
  WinINet or URL monikers) and references no packages. A test,
  [`RepositoryTests`](tests/TelemetryTamer.Tests/RepositoryTests.cs), fails if any of that appears.
- **No networking library is used.** Every Windows library the app calls is named in its interop
  declarations in `src/TelemetryTamer/Interop`: `kernel32`, `user32`, `gdi32`, `advapi32`,
  `shell32`, `ole32`, `comctl32`, `comdlg32`, `uxtheme`, `dwmapi` and `wevtapi`. It also loads the
  rich edit control (`Msftedit.dll`) and creates the Task Scheduler's in-process COM object. The
  .NET runtime compiled into the .exe adds `oleaut32`, `bcrypt` and the C runtime, which is all that
  `dumpbin /dependents TelemetryTamer.exe` lists; the others are loaded by name when first used.
  None of these is a networking library such as `ws2_32`, `wininet` or `winhttp`, and the test fails
  if the list changes.
- **Every place that hands something to Windows to open is listed below.** The same test fails if
  one is added or removed without updating it.

| You click | What opens | Network | Code |
|---|---|---|---|
| **Learn more** (window) | The check's documentation page, in your default browser. The address for each check is in the list above. | Your browser connects to that website, only when you click. | `src/TelemetryTamer/UI/Dashboard.cs`, through `Dialogs.Open` in `src/TelemetryTamer/UI/TrayIcon.cs` |
| **Open Settings** (window) | A page of Windows Settings (`ms-settings:`) or Windows Security (`windowsdefender:`). A test checks that no check opens anything else. | None from Telemetry Tamer | the same |
| *Open log* (menu) | The log file, in your default text editor | None | `src/TelemetryTamer/App.cs` |
| *Export report...* (menu) | The standard Windows Save dialog, then the saved report in its default app | Only if you save to a network location | `src/TelemetryTamer/App.cs`, `src/TelemetryTamer/UI/TrayIcon.cs` |

Everything else stays on the PC:

- Settings are read and written in the local registry.
- Services are queried and changed through this PC's Service Control Manager (`OpenSCManagerW`
  without a computer name).
- Scheduled tasks go through this PC's Task Scheduler (`ITaskService::Connect` without a server
  name).
- Windows updates are noticed through this PC's System event log (`EvtSubscribe` without a remote
  session).
- The restart guard starts the app itself (`CreateProcessW`), and the administrator step starts the
  app itself through UAC (`ShellExecuteExW` with the `runas` verb).
- The settings files in the list are read from your user profile. If an organization redirects
  profile folders to a network share, Windows reads them from there.

## How it runs, including after a restart

- **As you.** It runs without administrator rights, as a notification-area icon, from the moment you
  sign in until you sign out. Locking the PC does not stop it, and it carries on after sleep.
- **Start with Windows, if you agree.** The installer asks during setup; the portable version and
  copies built from source ask the first time they start. If you agree, it adds the value
  `TelemetryTamer` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, with the data
  `"<folder>\TelemetryTamer.exe" --tray`: a startup entry for your account, not a scheduled task or
  a service. Turn it off with *Start with Windows* in the menu or in Settings > Apps > Startup;
  uninstalling removes it. Without it, the app runs only when you start it.
- **After a restart**, Windows starts it when you sign in. It waits 15 seconds, scans, and compares
  the result with the last scan it saved, so a change made while it was not running (by an update,
  or from another account) is still reported. A new Windows build number is reported as "after
  Windows update".
- **While it runs**, it scans:
  - about 3 seconds after any registry value it reads is written (Windows notifies it; it does not
    poll);
  - 90 seconds after Windows Update installs something, using the Windows Update client's
    "installation successful" event (Defender definition and Store app updates are ignored);
  - on a schedule, daily by default (every 6 or 12 hours, or weekly, in the menu), and when the PC
    wakes from sleep if a scan is due;
  - when you press **Scan now** or F5.
- **If it stops unexpectedly**, it is started again two seconds later. The copy that Windows starts
  runs a second copy that shows the icon, and waits for it; that is why Task Manager shows two
  Telemetry Tamer processes. After three failed starts in a row it gives up and tells you. *Exit* in
  the menu, `TelemetryTamer.exe --exit` or signing out stops both.
- **No service, scheduled task or driver.** None of it runs while you are signed out, and other
  accounts on the PC are not watched.

## What it does not do

- It does not send anything anywhere. See [Network](#network).
- It does not change any setting unless you press Fix or Undo, or switch on *Restore my fixes
  automatically*, and it does not add itself to startup without asking.
- It does not run as administrator, install a service or driver, or leave an elevated process
  running.
- It does not get around Windows protections such as Tamper Protection or the settings Windows guards
  against other programs. It tells you where to change those yourself.
- It does not edit the hosts file or the firewall, block Microsoft's servers, or remove apps or
  Windows components.
- It cannot turn Windows diagnostic data off completely on Home and Pro; "Required" is the minimum
  those editions allow.
- It does not open your documents, browsing data or other files. Apart from its own log, the only
  files it reads are the settings files in the list, and it only checks whether the listed program
  files exist.
- It does not watch other user accounts, or anything while you are signed out.
- It is not a guarantee of privacy. It covers the settings listed here and nothing else.

## How accurate is it

Every registry location was checked against Microsoft's policy definitions (the ADMX files that ship
with Windows 11 25H2 and the Policy CSP reference) or the vendor's own documentation or source code,
and then on a real Windows 11 PC. A few principles keep it honest:

- **Policy beats toggle.** A Group Policy value overrides the Settings switch, so both are read and
  the result says which one decided: "Off (policy)", "On", "On (default)".
- **"Not set" instead of a guess.** Where Microsoft does not document what an unconfigured setting
  does, or sources disagree, the check says *Not set* and offers to set it explicitly.
- **"Not enforced" for what cannot be seen.** Edge, Firefox and Microsoft 365 keep your own choices
  in places that are undocumented or roam with your account. Those checks read the policy only and
  say *Not enforced* when there is none; that does not mean the feature is on.
- **Edition rules.** On Home and Pro a diagnostic-data policy of 0 behaves as "Required", and the app
  reports it as such. Policies that only work on Enterprise and Education are not used.
- **Deprecated switches are not trusted.** The old "Turn off Windows Copilot" policy does not affect
  the current Copilot app, so it is not counted; the app checks whether Copilot is installed.

### Known limits

- Recall and Click to Do exist only on Copilot+ PCs. Whether a PC is one cannot be detected without
  administrator rights, so the Recall check reports whether the *policy* blocks it.
- Delivery Optimization's Settings choice is readable by administrators only. Without a policy the
  check says "Not enforced" (Windows' documented default is local network only).
- Activity history's Settings toggle is not stored in the registry; only the policy is checked.
- Windows protects its search settings (and a few others) against changes by other programs on some
  builds. If a fix is rejected, the app says so and points you to the Settings page.
- Not covered, because the vendor documents no reliable switch: NVIDIA, Intel and AMD driver
  telemetry, Docker Desktop, GitHub Desktop.
- GitHub CLI telemetry exists from version 2.91; older versions are reported the same way.
- It checks the signed-in user only. Other accounts on the PC have their own per-user settings.

## What it costs to run

Measured on a Windows 11 PC:

| | |
|---|---|
| Executable | about 2.3 MB, no dependencies |
| Idle in the notification area | about 2 MB working set, 5.6 MB private memory |
| The restart guard (second process) | about 1 MB working set, 3.3 MB private memory |
| CPU while idle, both processes | 0 ms over 30 seconds (they wait on kernel events; there is no polling) |
| A full scan of all checks | under 10 ms, including writing the log |
| Window open | about 12 MB working set |

The window is created when you open it and destroyed when you close it. A long-run test of 3,000
scans in a row, 500 setting-change events, 30 simulated Explorer restarts, 200 resume-from-sleep
events and repeated opening and closing of the window left the handle, GDI and USER object counts
unchanged and memory flat.

## Command line

```
TelemetryTamer.exe                    start in the notification area and open the window
TelemetryTamer.exe --tray             start in the notification area only
TelemetryTamer.exe --exit             close the running copy (the same as Exit in the menu)
TelemetryTamer.exe --report [file]    scan once and write a report (.txt, .md or .json by extension)
    --profile essential|balanced|max
    --format text|md|json            when writing to the console
    --all                            include settings that are already private
TelemetryTamer.exe --remove-data      remove its settings, undo data, log and startup entry
    --dry-run                        only list what would be removed
TelemetryTamer.exe --help             show this list
```

`--report` exits with 0 when nothing needs attention and 2 otherwise, so it can be used in scripts. A
report describes the PC it ran on, including which apps are installed and how they are set, so check
it before sharing it. `--remove-data` exits with 0 when everything was removed and 3 when something
was left, for example because administrator approval was not given; settings the app fixed are never
changed by it.

## Building and testing

```
src/TelemetryTamer.Core     the engine: check catalog, evaluation, fix planning and undo (no Windows calls)
src/TelemetryTamer          the app: Win32 window and tray icon, registry, services, Task Scheduler, event log
tests/TelemetryTamer.Tests  unit tests against an in-memory machine, and checks on the repository itself
installer/                  the NSIS installer script and the third-party notices shipped with the program
tools/                      build, release, install, icon and banner scripts
.github/workflows/          the Build workflow that builds and tests releases on GitHub's machines
```

- C# compiled with .NET Native AOT into one native executable. The UI is plain Win32 (owner-drawn
  list boxes, a rich edit control, task dialogs), so there is no UI framework to load.
- One thread. The message loop also waits on two kernel events: registry change notifications and
  the Windows Update event subscription.
- `dotnet test tests\TelemetryTamer.Tests` runs the tests. One of them applies every check's fix to
  a simulated PC, checks that the setting is then private, undoes the fix, and checks that the PC is
  exactly as it was.
- After changing the catalog, regenerate the list in this README with
  `$env:TELEMETRYTAMER_UPDATE_README = '1'; dotnet test tests\TelemetryTamer.Tests`.
- `dotnet publish -p:CrashTest=true` builds a copy that crashes when sent the window message
  `TelemetryTamer.CrashTest`, for testing the restart guard. That code is not in a normal build.
- **Releases.** The [Build workflow](.github/workflows/build.yml) runs on every push to `main`: it
  runs the tests, builds the installer and the portable zip with `tools\build-release.ps1`, and then
  installs, uses and uninstalls the result on the build machine with `tools\test-installer.ps1`,
  checking every file and registry entry it leaves. Pushing a tag such as `v1.0.0` does the same and
  then attaches the files to a draft release, which is published by hand. The workflow pins every
  action to a full commit, grants write access only to the release job, and needs no secrets.

## Disclaimer

Telemetry Tamer changes Windows and app settings, services and scheduled tasks when you ask it to,
and adds itself to startup if you agree. It shows each change before making it and can undo it, but
you use it at your own risk:

- It is provided "as is", without warranty of any kind, as set out in the [license](LICENSE). The
  authors are not liable for any damage or loss arising from its use.
- Some fixes switch features off, and a few trade some security for privacy (with Find my device
  off, you cannot locate a lost or stolen PC, for example). The app shows the trade-off before you
  apply a fix. Creating a system restore point first is a good idea.
- Undo puts settings back. It cannot bring back data that Windows deletes when a setting is turned
  off; the app warns, for example, that turning off the custom typing dictionary clears it.
- If you switch on *Restore my fixes automatically* (off by default), it re-applies your fixes
  without asking again when something turns those settings back on, for settings that need no
  administrator rights.
- Uninstalling does not undo fixes, and if you also remove its data, they can no longer be undone
  with Telemetry Tamer. Use *Undo fixes...* first if you want the original values back.
- On a PC managed by an employer or school, the organization may not allow these settings to be
  changed, and may change them back. Ask its IT department first.
- It covers only the settings listed in this README. It does not guarantee privacy, and nothing here
  is legal or compliance advice.
- Telemetry Tamer is not affiliated with or endorsed by Microsoft, Google, Mozilla, JetBrains,
  GitHub or any other company named in this README. Product names are trademarks of their owners and
  are used only to refer to those products.

## Security

Please report security problems privately, as described in [SECURITY.md](SECURITY.md), not in
public issues.

## License

[MIT](LICENSE). This repository contains no third-party code. Building it downloads the .NET
compiler and runtime (MIT), which are compiled into the executable, and the test tools xUnit
(Apache-2.0) and the Microsoft test SDK (MIT), which are used only to run the tests. The Microsoft
Visual C++ build tools also link parts of Microsoft's C runtime into the executable; that code stays
under Microsoft's terms, which allow passing it on under a few conditions. The installer is built
with [NSIS](https://nsis.sourceforge.io) (zlib/libpng license), using only its zlib-licensed parts.

Releases include the .NET license, its third-party notices and the conditions for Microsoft's C
runtime code next to the program, as listed in
[installer/THIRD-PARTY-NOTICES.txt](installer/THIRD-PARTY-NOTICES.txt), and the installer shows them
on its license page. If you distribute a build of your own, include them too.

The banner at the top is drawn by `tools\make-banner.ps1`. Its lettering is set in Selawik (SIL Open
Font License 1.1) and converted to outlines; the font itself is not included. The check list in it is
invented.
