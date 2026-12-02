namespace TelemetryTamer.Core;

/// <summary>
/// The built-in list of privacy checks. It is compiled in on purpose: the elevated helper only
/// ever performs changes that this catalog defines, so nothing user-writable can steer it.
///
/// Every registry location below was checked against Microsoft's policy definitions (the ADMX
/// files shipped with Windows 11 25H2 and the Policy CSP reference) or the vendor's own
/// documentation or source. Where the state of an unconfigured setting is undocumented or
/// sources disagree, the check reports "Not set" instead of guessing.
/// </summary>
public static partial class Catalog
{
    private static readonly Lazy<IReadOnlyList<Check>> s_all = new(Build);

    public static IReadOnlyList<Check> All => s_all.Value;

    public static Check? Find(string id)
    {
        foreach (Check c in All)
        {
            if (string.Equals(c.Id, id, StringComparison.Ordinal)) return c;
        }
        return null;
    }

    /// <summary>Every registry value any check reads, for change notifications.</summary>
    public static IReadOnlyList<RegPath> WatchedValues()
    {
        var seen = new HashSet<RegPath>();
        var list = new List<RegPath>();
        foreach (Check c in All)
        {
            foreach (Probe p in c.Probes)
            {
                foreach (RegPath path in p.WatchedValues)
                {
                    if (seen.Add(path)) list.Add(path);
                }
            }
        }
        return list;
    }

    private static IReadOnlyList<Check> Build()
    {
        var list = new List<Check>(128);
        list.AddRange(Diagnostics());
        list.AddRange(Advertising());
        list.AddRange(Search());
        list.AddRange(Input());
        list.AddRange(Activity());
        list.AddRange(Ai());
        list.AddRange(Permissions());
        list.AddRange(Background());
        list.AddRange(Edge());
        list.AddRange(Office());
        list.AddRange(Apps());

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (Check c in list)
        {
            if (!ids.Add(c.Id)) throw new InvalidOperationException("Duplicate check id: " + c.Id);
        }
        return list;
    }

    // ---- Registry locations used across categories -------------------------------------------

    private const string PolWin = @"SOFTWARE\Policies\Microsoft\Windows\";
    private const string Cv = @"Software\Microsoft\Windows\CurrentVersion\";
    private const string Cdm = Cv + "ContentDeliveryManager";
    private const string Adv = Cv + @"Explorer\Advanced";
    private const string SearchSettings = Cv + "SearchSettings";
    private const string ConsentStore = Cv + @"CapabilityAccessManager\ConsentStore\";
    private const string UserEnv = "Environment";
    private const string MachineEnv = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

    private const string DocManageConnections = "https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services";
    private const string DocDiagnosticData = "https://learn.microsoft.com/windows/privacy/configure-windows-diagnostic-data-in-your-organization";

    // ---- Small DSL so each check reads like its specification --------------------------------

    private static RegPath Hklm(string key, string name, RegView view = RegView.Native) => new(RegHive.LocalMachine, key, name, view);

    private static RegPath Hkcu(string key, string name) => new(RegHive.CurrentUser, key, name);

    /// <summary>A policy with an opinion at one value only; any other data leaves the user in control.</summary>
    private static Source Policy(RegPath path, long privateValue) =>
        new(path, Match.Number(privateValue), SourceKind.Policy, OnMismatch.Continue, RegData.Dword(privateValue));

    /// <summary>A policy where any other data forces the feature on.</summary>
    private static Source PolicyForces(RegPath path, long privateValue) =>
        new(path, Match.Number(privateValue), SourceKind.Policy, OnMismatch.Exposed, RegData.Dword(privateValue));

    /// <summary>An App privacy policy: 2 forces deny, 1 forces allow, 0 leaves the user in control.</summary>
    private static Source AppPrivacyPolicy(string valueName) =>
        new(Hklm(PolWin + "AppPrivacy", valueName), Match.Number(2), SourceKind.Policy, OnMismatch.Continue, RegData.Dword(2))
        {
            ExposedWhen = Match.Number(1),
        };

    /// <summary>The value a Settings toggle writes: one value is private, anything else is on.</summary>
    private static Source Toggle(RegPath path, long privateValue) =>
        new(path, Match.Number(privateValue), SourceKind.Setting, OnMismatch.Exposed, RegData.Dword(privateValue));

    /// <summary>
    /// The Core Privacy Settings Store that Windows 11 25H2 keeps next to the classic values.
    /// 0 is off and 1 is on; other data (2 is the store's "undecided") has no opinion.
    /// </summary>
    private static Source Cpss(string setting) =>
        new(Hkcu(Cv + @"CPSS\Store\" + setting, "Value"), Match.Number(0), SourceKind.Setting, OnMismatch.Continue, RegData.Dword(0))
        {
            ExposedWhen = Match.Number(1),
        };

    private static Probe Reg(WhenUnset whenUnset, params Source[] sources) => new RegistryProbe(whenUnset, sources);

    /// <summary>
    /// An app-permission capability. The device-wide switch (HKLM) outranks the per-user one (HKCU);
    /// "Deny" in either turns the capability off.
    /// </summary>
    private static Probe Capability(string capability, string? policyValueName, WhenUnset whenUnset, bool fixDeviceWide)
    {
        var machine = new Source(Hklm(ConsentStore + capability, "Value"), Match.Text("Deny"), SourceKind.Setting, OnMismatch.Continue, RegData.Sz("Deny"));
        var user = new Source(Hkcu(ConsentStore + capability, "Value"), Match.Text("Deny"), SourceKind.Setting, OnMismatch.Exposed, RegData.Sz("Deny"));
        (fixDeviceWide ? machine : user).AsFix();

        return policyValueName is null
            ? Reg(whenUnset, machine, user)
            : Reg(whenUnset, AppPrivacyPolicy(policyValueName), machine, user);
    }

    /// <summary>
    /// An opt-out environment variable. The user's variable overrides the machine's, as it does
    /// in a real process environment.
    /// </summary>
    private static Source[] EnvOptOut(string name, string fixValue, string[] privateValues, OnMismatch mismatch = OnMismatch.Exposed, bool asFix = true)
    {
        var user = new Source(Hkcu(UserEnv, name), Match.Text(privateValues), SourceKind.Setting, mismatch, RegData.Sz(fixValue));
        var machine = new Source(Hklm(MachineEnv, name), Match.Text(privateValues), SourceKind.Setting, mismatch, RegData.Sz(fixValue));
        if (asFix) user.AsFix();
        return [user, machine];
    }

    private static Func<ISystemReader, bool> AnyPath(params string[] paths) => sys =>
    {
        foreach (string p in paths)
        {
            if (sys.PathExists(p)) return true;
        }
        return false;
    };

    private static Func<ISystemReader, bool> MinBuild(int build) => sys => sys.Os.Build >= build;
}
