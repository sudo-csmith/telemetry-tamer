namespace TelemetryTamer.Core;

/// <summary>
/// How strict a profile has to be before a check counts. Each profile includes the ones below it.
/// </summary>
public enum Tier : byte
{
    /// <summary>Pure data sharing with no functional downside to turning it off.</summary>
    Essential = 0,
    /// <summary>Costs a convenience most people will not miss. The default profile.</summary>
    Balanced = 1,
    /// <summary>Has a real functional or security trade-off; for people who want the most privacy.</summary>
    Max = 2,
}

public enum Category : byte
{
    Diagnostics,
    Advertising,
    Search,
    Input,
    Activity,
    Ai,
    Permissions,
    Background,
    Edge,
    Office,
    Apps,
}

public static class CategoryInfo
{
    public static readonly Category[] Ordered =
    [
        Category.Diagnostics, Category.Advertising, Category.Search, Category.Input, Category.Activity,
        Category.Ai, Category.Permissions, Category.Background, Category.Edge, Category.Office, Category.Apps,
    ];

    public static string Name(Category c) => c switch
    {
        Category.Diagnostics => "Diagnostics & feedback",
        Category.Advertising => "Ads & suggestions",
        Category.Search => "Search",
        Category.Input => "Speech, inking & typing",
        Category.Activity => "Activity & cross-device",
        Category.Ai => "AI features",
        Category.Permissions => "Location & permissions",
        Category.Background => "Services & tasks",
        Category.Edge => "Microsoft Edge",
        Category.Office => "Microsoft 365",
        Category.Apps => "Apps & developer tools",
        _ => c.ToString(),
    };
}

public static class TierInfo
{
    public static string Name(Tier t) => t switch
    {
        Tier.Essential => "Essential",
        Tier.Balanced => "Balanced",
        _ => "Max",
    };

    public static string Describe(Tier t) => t switch
    {
        Tier.Essential => "Only settings that share data with no benefit to you.",
        Tier.Balanced => "Adds settings that cost a small convenience.",
        _ => "Everything, including settings with a functional or security trade-off.",
    };

    public static bool TryParse(string? text, out Tier tier)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "essential": tier = Tier.Essential; return true;
            case "balanced": tier = Tier.Balanced; return true;
            case "max": tier = Tier.Max; return true;
            default: tier = Tier.Balanced; return false;
        }
    }
}

/// <summary>One privacy setting: how to read it, what it means, and how to fix it.</summary>
public sealed class Check
{
    /// <summary>Stable identifier. Persisted (ignore list, undo data, snapshots), so never rename one.</summary>
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required Category Category { get; init; }

    public required Tier Tier { get; init; }

    /// <summary>What the feature does and what leaves the PC when it is on.</summary>
    public required string Summary { get; init; }

    /// <summary>What you give up by turning it off. Null when there is nothing to give up.</summary>
    public string? Tradeoff { get; init; }

    /// <summary>State label when private, e.g. "Off".</summary>
    public string PrivateLabel { get; init; } = "Off";

    /// <summary>State label when not private, e.g. "On".</summary>
    public string ExposedLabel { get; init; } = "On";

    /// <summary>
    /// State label when nothing is configured and the default is not private, e.g. "Not enforced"
    /// for settings whose real state lives inside an application we cannot read.
    /// When null the label is the exposed label followed by "(default)".
    /// </summary>
    public string? UnsetLabel { get; init; }

    /// <summary>All probes must be private for the check to pass.</summary>
    public required Probe[] Probes { get; init; }

    /// <summary>When set and false, the check is not applicable (software or feature absent).</summary>
    public Func<ISystemReader, bool>? AppliesWhen { get; init; }

    /// <summary>Steps for the user when there is no automatic fix, or in addition to it.</summary>
    public string? ManualFix { get; init; }

    /// <summary>An ms-settings: URI (or other shell target) that opens the relevant page.</summary>
    public string? SettingsUri { get; init; }

    /// <summary>Human-readable location of the toggle, e.g. "Settings > Privacy &amp; security > General".</summary>
    public string? SettingsPath { get; init; }

    /// <summary>Vendor documentation for the setting.</summary>
    public string? DocUrl { get; init; }

    /// <summary>Shown after a fix when the change only takes effect later.</summary>
    public string? AfterFixNote { get; init; }

    /// <summary>
    /// Every operation any fix for this check could perform, in a stable order. The position in
    /// this list is how the tray process tells the elevated helper which operations to run.
    /// </summary>
    public IReadOnlyList<FixOp> PossibleFixes()
    {
        var list = new List<FixOp>();
        foreach (Probe probe in Probes)
        {
            foreach (FixOp op in probe.PossibleFixes)
            {
                if (!list.Contains(op)) list.Add(op);
            }
        }
        return list;
    }
}
