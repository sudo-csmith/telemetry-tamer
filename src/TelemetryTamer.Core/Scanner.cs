using System.Text;

namespace TelemetryTamer.Core;

public sealed class CheckResult
{
    public required Check Check { get; init; }
    public required Verdict Verdict { get; init; }

    /// <summary>Short state for the list, e.g. "On (default)" or "Off (policy)".</summary>
    public required string State { get; init; }

    public bool Enforced { get; init; }

    /// <summary>The check counts under the selected profile.</summary>
    public bool InProfile { get; init; }

    /// <summary>The user chose to accept this setting as it is.</summary>
    public bool Ignored { get; init; }

    public IReadOnlyList<Evidence> Evidence { get; init; } = [];

    public bool NeedsAttention => Verdict == Verdict.Exposed && InProfile && !Ignored;

    public bool NeedsReview => Verdict == Verdict.Unknown && InProfile && !Ignored;
}

public sealed class ScanResult
{
    public required DateTime TimeUtc { get; init; }
    public required OsInfo Os { get; init; }
    public required Tier Profile { get; init; }

    /// <summary>Every check in catalog order, including ones that do not apply to this PC.</summary>
    public required IReadOnlyList<CheckResult> Results { get; init; }

    public int AttentionCount => Results.Count(r => r.NeedsAttention);
    public int ReviewCount => Results.Count(r => r.NeedsReview);

    /// <summary>Checks that apply to this PC and count under the profile.</summary>
    public int ScoredCount => Results.Count(r => r.InProfile && !r.Ignored && r.Verdict != Verdict.NotApplicable);

    public int PrivateCount => Results.Count(r => r.InProfile && !r.Ignored && r.Verdict == Verdict.Private);

    /// <summary>Verdict per check id, for comparing against the next scan.</summary>
    public Dictionary<string, Verdict> ToSnapshot()
    {
        var map = new Dictionary<string, Verdict>(Results.Count, StringComparer.Ordinal);
        foreach (CheckResult r in Results) map[r.Check.Id] = r.Verdict;
        return map;
    }
}

public static class Scanner
{
    public static ScanResult Scan(
        IReadOnlyList<Check> catalog,
        ISystemReader sys,
        Tier profile,
        IReadOnlySet<string> ignoredIds,
        DateTime nowUtc)
    {
        var results = new List<CheckResult>(catalog.Count);
        foreach (Check check in catalog)
        {
            results.Add(Evaluate(check, sys, profile, ignoredIds));
        }

        return new ScanResult { TimeUtc = nowUtc, Os = sys.Os, Profile = profile, Results = results };
    }

    public static CheckResult Evaluate(Check check, ISystemReader sys, Tier profile, IReadOnlySet<string> ignoredIds)
    {
        bool inProfile = check.Tier <= profile;
        bool ignored = ignoredIds.Contains(check.Id);

        if (check.AppliesWhen is { } applies && !applies(sys))
        {
            return new CheckResult
            {
                Check = check,
                Verdict = Verdict.NotApplicable,
                State = "Not present on this PC",
                InProfile = inProfile,
                Ignored = ignored,
            };
        }

        var evidence = new List<Evidence>();
        ProbeResult? exposed = null, unknown = null, firstPrivate = null, annotatedPrivate = null;

        foreach (Probe probe in check.Probes)
        {
            ProbeResult r = probe.Evaluate(sys);
            evidence.AddRange(r.Evidence);
            switch (r.Verdict)
            {
                case Verdict.Exposed:
                    exposed ??= r;
                    break;
                case Verdict.Unknown:
                    unknown ??= r;
                    break;
                case Verdict.Private:
                    firstPrivate ??= r;
                    if (r.StateText is not null) annotatedPrivate ??= r;
                    break;
            }
        }

        Verdict verdict;
        ProbeResult? lead;
        if (exposed is not null) { verdict = Verdict.Exposed; lead = exposed; }
        else if (unknown is not null) { verdict = Verdict.Unknown; lead = unknown; }
        else if (firstPrivate is not null) { verdict = Verdict.Private; lead = annotatedPrivate ?? firstPrivate; }
        else { verdict = Verdict.NotApplicable; lead = null; }

        return new CheckResult
        {
            Check = check,
            Verdict = verdict,
            State = DescribeState(check, verdict, lead),
            Enforced = lead?.Enforced ?? false,
            InProfile = inProfile,
            Ignored = ignored,
            Evidence = evidence,
        };
    }

    private static string DescribeState(Check check, Verdict verdict, ProbeResult? lead)
    {
        if (lead?.StateText is { } custom) return custom;

        string label = verdict switch
        {
            Verdict.Private => check.PrivateLabel,
            Verdict.Exposed => check.ExposedLabel,
            Verdict.Unknown => "Could not be read",
            _ => "Not present on this PC",
        };

        if (lead is null || verdict is Verdict.Unknown or Verdict.NotApplicable) return label;
        if (lead.Enforced) return label + " (policy)";
        if (lead.FromDefault)
        {
            return verdict == Verdict.Exposed && check.UnsetLabel is { } unset ? unset : label + " (default)";
        }
        return label;
    }
}

/// <summary>What changed between two scans.</summary>
public sealed class ScanDiff
{
    /// <summary>Was private, is now exposed. The case the application exists to catch.</summary>
    public List<CheckResult> Regressed { get; } = [];

    /// <summary>Was absent or unreadable before and is exposed now, e.g. a feature added by an update.</summary>
    public List<CheckResult> Appeared { get; } = [];

    /// <summary>Was exposed, is now private.</summary>
    public List<CheckResult> Resolved { get; } = [];

    public bool HasNewProblems => Regressed.Count > 0 || Appeared.Count > 0;

    /// <param name="previous">Snapshot of the last scan; null when there has never been one.</param>
    public static ScanDiff Compute(IReadOnlyDictionary<string, Verdict>? previous, ScanResult current)
    {
        var diff = new ScanDiff();
        if (previous is null) return diff;

        foreach (CheckResult r in current.Results)
        {
            bool known = previous.TryGetValue(r.Check.Id, out Verdict before);

            if (r.NeedsAttention)
            {
                if (known && before == Verdict.Private) diff.Regressed.Add(r);
                // A check this version of the catalog introduced is not news about the machine.
                else if (known && before != Verdict.Exposed) diff.Appeared.Add(r);
            }
            else if (r.Verdict == Verdict.Private && known && before == Verdict.Exposed && r.InProfile && !r.Ignored)
            {
                diff.Resolved.Add(r);
            }
        }

        return diff;
    }
}

/// <summary>Text form of a snapshot so it can live in the settings file.</summary>
public static class SnapshotCodec
{
    public static string Encode(IReadOnlyDictionary<string, Verdict> snapshot)
    {
        var sb = new StringBuilder(snapshot.Count * 24);
        foreach ((string id, Verdict v) in snapshot.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (sb.Length > 0) sb.Append(';');
            sb.Append(id).Append('=').Append(ToCode(v));
        }
        return sb.ToString();
    }

    public static Dictionary<string, Verdict>? Decode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var map = new Dictionary<string, Verdict>(StringComparer.Ordinal);
        foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.LastIndexOf('=');
            if (eq <= 0 || eq != part.Length - 2) continue;
            if (FromCode(part[^1]) is { } v) map[part[..eq]] = v;
        }
        return map.Count == 0 ? null : map;
    }

    private static char ToCode(Verdict v) => v switch
    {
        Verdict.Private => 'P',
        Verdict.Exposed => 'E',
        Verdict.Unknown => 'U',
        _ => 'N',
    };

    private static Verdict? FromCode(char c) => c switch
    {
        'P' => Verdict.Private,
        'E' => Verdict.Exposed,
        'U' => Verdict.Unknown,
        'N' => Verdict.NotApplicable,
        _ => null,
    };
}
