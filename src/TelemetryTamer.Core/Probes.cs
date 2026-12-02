using System.Globalization;
using System.Text.Json;

namespace TelemetryTamer.Core;

public enum Verdict : byte
{
    /// <summary>The setting is at its private value.</summary>
    Private,
    /// <summary>The setting shares more than it needs to.</summary>
    Exposed,
    /// <summary>The state could not be determined (access denied, unexpected data, nothing configured).</summary>
    Unknown,
    /// <summary>The feature does not exist on this machine.</summary>
    NotApplicable,
}

/// <summary>What a probe reports when nothing at all is configured.</summary>
public enum WhenUnset : byte
{
    /// <summary>The documented default is private.</summary>
    Private,
    /// <summary>The documented default is not private.</summary>
    Exposed,
    /// <summary>The default is undocumented or sources disagree; say "not set" instead of guessing.</summary>
    NotSet,
    /// <summary>This probe only has an opinion when its value exists.</summary>
    NotApplicable,
}

/// <summary>One observed fact that led to a verdict. Shown to the user verbatim.</summary>
public sealed record Evidence(string Location, string Value, bool Decisive = false);

public sealed class ProbeResult
{
    public required Verdict Verdict { get; init; }

    /// <summary>The verdict was decided by a policy value, so the Settings toggle cannot change it.</summary>
    public bool Enforced { get; init; }

    /// <summary>Nothing was configured; the verdict is the default.</summary>
    public bool FromDefault { get; init; }

    /// <summary>Replaces the check's generic state label when set.</summary>
    public string? StateText { get; init; }

    public List<Evidence> Evidence { get; init; } = [];

    internal static ProbeResult Unset(WhenUnset whenUnset, List<Evidence> evidence) => whenUnset switch
    {
        WhenUnset.Private => new ProbeResult { Verdict = Verdict.Private, FromDefault = true, Evidence = evidence },
        WhenUnset.Exposed => new ProbeResult { Verdict = Verdict.Exposed, FromDefault = true, Evidence = evidence },
        WhenUnset.NotSet => new ProbeResult { Verdict = Verdict.Unknown, FromDefault = true, StateText = "Not set", Evidence = evidence },
        _ => new ProbeResult { Verdict = Verdict.NotApplicable, FromDefault = true, Evidence = evidence },
    };
}

public enum MatchResult : byte { Yes, No, WrongType }

/// <summary>A predicate over registry data that can also describe itself.</summary>
public sealed class Match
{
    private enum Op : byte { NumberIn, AtMost, AtLeast, TextIn }

    private readonly Op _op;
    private readonly long[] _numbers;
    private readonly string[] _texts;

    private Match(Op op, long[] numbers, string[] texts)
    {
        _op = op;
        _numbers = numbers;
        _texts = texts;
    }

    public static Match Number(params long[] values) => new(Op.NumberIn, values, []);
    public static Match AtMost(long max) => new(Op.AtMost, [max], []);
    public static Match AtLeast(long min) => new(Op.AtLeast, [min], []);

    /// <summary>Case-insensitive match on a string value, ignoring surrounding whitespace.</summary>
    public static Match Text(params string[] values) => new(Op.TextIn, [], values);

    public MatchResult Test(in RegData data)
    {
        if (_op == Op.TextIn)
        {
            if (!data.IsText) return MatchResult.WrongType;
            ReadOnlySpan<char> actual = data.Text.AsSpan().Trim();
            foreach (string t in _texts)
            {
                if (actual.Equals(t, StringComparison.OrdinalIgnoreCase)) return MatchResult.Yes;
            }
            return MatchResult.No;
        }

        if (!data.IsNumber) return MatchResult.WrongType;
        long n = data.Number;
        bool hit = _op switch
        {
            Op.AtMost => n <= _numbers[0],
            Op.AtLeast => n >= _numbers[0],
            _ => Array.IndexOf(_numbers, n) >= 0,
        };
        return hit ? MatchResult.Yes : MatchResult.No;
    }

    public string Describe() => _op switch
    {
        Op.TextIn => string.Join(" or ", _texts.Select(t => "\"" + t + "\"")),
        Op.AtMost => _numbers[0].ToString(CultureInfo.InvariantCulture) + " or lower",
        Op.AtLeast => _numbers[0].ToString(CultureInfo.InvariantCulture) + " or higher",
        _ => string.Join(" or ", _numbers.Select(n => n.ToString(CultureInfo.InvariantCulture))),
    };
}

public enum SourceKind : byte
{
    /// <summary>A Group Policy / MDM value. Overrides the Settings toggle.</summary>
    Policy,
    /// <summary>The value the Settings app (or the application itself) writes.</summary>
    Setting,
}

public enum OnMismatch : byte
{
    /// <summary>Present with any other data means the feature is on.</summary>
    Exposed,
    /// <summary>Present with other data means "no opinion here"; look at the next source.</summary>
    Continue,
}

/// <summary>One registry value that can decide a setting, in precedence order within a probe.</summary>
public sealed class Source
{
    public Source(RegPath path, Match privateWhen, SourceKind kind, OnMismatch mismatch, RegData? privateData)
    {
        Path = path;
        PrivateWhen = privateWhen;
        Kind = kind;
        Mismatch = mismatch;
        PrivateData = privateData;
    }

    public RegPath Path { get; }
    public Match PrivateWhen { get; }
    public SourceKind Kind { get; }
    public OnMismatch Mismatch { get; }

    /// <summary>
    /// When set, only data matching this is "exposed"; anything else that is not private is
    /// treated as no opinion. For values with an "undecided" state.
    /// </summary>
    public Match? ExposedWhen { get; init; }

    /// <summary>Data that makes this source report private. Null means it cannot be written automatically.</summary>
    public RegData? PrivateData { get; }

    /// <summary>The source a fix writes when nothing else forces the choice.</summary>
    public bool Preferred { get; private set; }

    public Source AsFix()
    {
        Preferred = true;
        return this;
    }
}

/// <summary>Something that can be evaluated against the machine and, optionally, fixed.</summary>
public abstract class Probe
{
    public abstract ProbeResult Evaluate(ISystemReader sys);

    /// <summary>
    /// Operations that would make this probe private given the current state.
    /// Empty means nothing to do; null means it cannot be automated.
    /// </summary>
    public virtual IReadOnlyList<FixOp>? PlanFix(ISystemReader sys) => null;

    /// <summary>
    /// Every operation a fix for this probe could ever perform. The elevated helper and the undo
    /// path accept nothing outside this list.
    /// </summary>
    public virtual IReadOnlyList<FixOp> PossibleFixes => [];

    /// <summary>Targets of <see cref="PossibleFixes"/>. Undo data is validated against it.</summary>
    public IEnumerable<string> FixTargets => PossibleFixes.Select(f => f.TargetId);

    /// <summary>Registry values whose change should trigger a rescan.</summary>
    public virtual IEnumerable<RegPath> WatchedValues => [];
}

/// <summary>
/// A setting decided by a chain of registry values. The first source that has an opinion wins;
/// if none does, <see cref="WhenUnset"/> applies.
/// </summary>
public sealed class RegistryProbe : Probe
{
    private readonly Source[] _sources;
    private readonly WhenUnset _whenUnset;

    public RegistryProbe(WhenUnset whenUnset, params Source[] sources)
    {
        if (sources.Length == 0) throw new ArgumentException("At least one source is required.", nameof(sources));
        if (sources.Count(s => s.Preferred) > 1) throw new ArgumentException("Only one source may be the fix target.", nameof(sources));
        _whenUnset = whenUnset;
        _sources = sources;
    }

    public IReadOnlyList<Source> Sources => _sources;

    public override IEnumerable<RegPath> WatchedValues => _sources.Select(s => s.Path);

    public override IReadOnlyList<FixOp> PossibleFixes =>
        _sources.Where(s => s.PrivateData is not null).Select(s => (FixOp)new SetRegistryValue(s.Path, s.PrivateData!.Value)).ToList();

    public override ProbeResult Evaluate(ISystemReader sys) => Evaluate(sys, out _);

    private ProbeResult Evaluate(ISystemReader sys, out int decisiveIndex)
    {
        decisiveIndex = -1;
        var evidence = new List<Evidence>(_sources.Length);
        Verdict? verdict = null;
        bool enforced = false;
        bool unreadable = false;
        string? stateText = null;

        for (int i = 0; i < _sources.Length; i++)
        {
            Source s = _sources[i];
            RegRead read = sys.ReadValue(s.Path);
            string where = s.Path.ToString();

            if (read.State == ReadState.Missing)
            {
                evidence.Add(new Evidence(where, "not set"));
                continue;
            }

            if (read.State != ReadState.Found)
            {
                evidence.Add(new Evidence(where, read.State == ReadState.AccessDenied ? "access denied" : "could not be read"));
                // An unreadable source ahead of the deciding one could have overridden it.
                if (verdict is null) unreadable = true;
                continue;
            }

            if (verdict is not null)
            {
                // Already decided by a higher-precedence source; recorded for context only.
                evidence.Add(new Evidence(where, read.Data.Display));
                continue;
            }

            MatchResult m = s.PrivateWhen.Test(read.Data);
            if (m == MatchResult.Yes)
            {
                verdict = Verdict.Private;
            }
            else if (m == MatchResult.WrongType)
            {
                verdict = Verdict.Unknown;
                stateText = "Unexpected value";
            }
            else if (s.ExposedWhen is { } exposedWhen
                         ? exposedWhen.Test(read.Data) == MatchResult.Yes
                         : s.Mismatch == OnMismatch.Exposed)
            {
                verdict = Verdict.Exposed;
            }
            else
            {
                evidence.Add(new Evidence(where, read.Data.Display + " (no effect)"));
                continue;
            }

            decisiveIndex = i;
            enforced = s.Kind == SourceKind.Policy;
            evidence.Add(new Evidence(where, read.Data.Display, Decisive: true));
        }

        if (unreadable)
        {
            // A source that outranks the deciding one could not be read, so we cannot tell
            // which value is actually in charge. Say so rather than guess.
            decisiveIndex = -1;
            return new ProbeResult { Verdict = Verdict.Unknown, StateText = "Could not be read", Evidence = evidence };
        }

        if (verdict is null) return ProbeResult.Unset(_whenUnset, evidence);

        return new ProbeResult { Verdict = verdict.Value, Enforced = enforced, StateText = stateText, Evidence = evidence };
    }

    public override IReadOnlyList<FixOp>? PlanFix(ISystemReader sys)
    {
        ProbeResult result = Evaluate(sys, out int decisive);
        if (result.Verdict is Verdict.Private or Verdict.NotApplicable) return [];

        // Unknown because something was unreadable: we would be writing blind.
        if (result.Verdict == Verdict.Unknown && decisive < 0 && !result.FromDefault) return null;

        int preferred = Array.FindIndex(_sources, s => s.Preferred);

        // A value that is present and decides "exposed" must itself change when it outranks the
        // preferred target; otherwise writing the preferred (higher or equal precedence) source is enough.
        int target = preferred;
        if (target < 0 || (decisive >= 0 && decisive < preferred)) target = decisive;
        if (target < 0) return null;

        Source s = _sources[target];
        if (s.PrivateData is not { } data) return null;
        return [new SetRegistryValue(s.Path, data)];
    }
}

/// <summary>A Windows service, private when disabled.</summary>
public sealed class ServiceProbe(string serviceName, string displayName) : Probe
{
    public string ServiceName { get; } = serviceName;

    public override IReadOnlyList<FixOp> PossibleFixes => [new SetServiceStartup(ServiceName, ServiceStart.Disabled)];

    public override IEnumerable<RegPath> WatchedValues =>
        [new RegPath(RegHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\" + ServiceName, "Start")];

    public override ProbeResult Evaluate(ISystemReader sys)
    {
        ServiceInfo info = sys.QueryService(ServiceName);
        string where = "Service \"" + displayName + "\" (" + ServiceName + ")";
        switch (info.State)
        {
            case ReadState.Missing:
                return new ProbeResult { Verdict = Verdict.NotApplicable, Evidence = [new Evidence(where, "not installed")] };
            case ReadState.Found:
                break;
            default:
                return new ProbeResult { Verdict = Verdict.Unknown, StateText = "Could not be read", Evidence = [new Evidence(where, "access denied")] };
        }

        string start = info.Start switch
        {
            ServiceStart.Disabled => "Disabled",
            ServiceStart.Manual => "Manual",
            ServiceStart.Automatic => "Automatic",
            ServiceStart.Boot => "Boot",
            ServiceStart.System => "System",
            _ => "Unknown",
        };
        string value = start + (info.Running ? ", running" : ", stopped");
        bool isPrivate = info.Start == ServiceStart.Disabled;
        return new ProbeResult
        {
            Verdict = isPrivate ? Verdict.Private : Verdict.Exposed,
            // A disabled service that is still running keeps collecting until the next restart.
            StateText = isPrivate && info.Running ? "Disabled (still running until restart)" : null,
            Evidence = [new Evidence(where, value, Decisive: true)],
        };
    }

    public override IReadOnlyList<FixOp>? PlanFix(ISystemReader sys)
    {
        ServiceInfo info = sys.QueryService(ServiceName);
        if (info.State == ReadState.Missing) return [];
        if (info.State != ReadState.Found) return null;
        return info.Start == ServiceStart.Disabled ? [] : [new SetServiceStartup(ServiceName, ServiceStart.Disabled)];
    }
}

/// <summary>A scheduled task, private when disabled. A task that does not exist is not a finding.</summary>
public sealed class TaskProbe(string taskPath) : Probe
{
    public string TaskPath { get; } = taskPath;

    public override IReadOnlyList<FixOp> PossibleFixes => [new SetTaskEnabled(TaskPath, false)];

    public override ProbeResult Evaluate(ISystemReader sys)
    {
        TaskInfo info = sys.QueryTask(TaskPath);
        string where = "Task " + TaskPath;
        return info.State switch
        {
            ReadState.Missing => new ProbeResult { Verdict = Verdict.NotApplicable, Evidence = [new Evidence(where, "does not exist")] },
            ReadState.Found => new ProbeResult
            {
                Verdict = info.Enabled ? Verdict.Exposed : Verdict.Private,
                Evidence = [new Evidence(where, info.Enabled ? "enabled" : "disabled", Decisive: true)],
            },
            _ => new ProbeResult { Verdict = Verdict.Unknown, StateText = "Could not be read", Evidence = [new Evidence(where, "access denied")] },
        };
    }

    public override IReadOnlyList<FixOp>? PlanFix(ISystemReader sys)
    {
        TaskInfo info = sys.QueryTask(TaskPath);
        if (info.State == ReadState.Missing) return [];
        if (info.State != ReadState.Found) return null;
        return info.Enabled ? [new SetTaskEnabled(TaskPath, false)] : [];
    }
}

/// <summary>What an inspector found in a settings file.</summary>
/// <param name="IsPrivate">True/false for a recognised value; null when the value is not understood.</param>
/// <param name="Name">The setting's name inside the file, for display.</param>
/// <param name="Shown">The value as written in the file.</param>
public readonly record struct FileFinding(bool? IsPrivate, string Name, string Shown);

/// <summary>The private value of a JSON setting and the value that means "as if never set", as JSON text.</summary>
public sealed record JsonFix(string PrivateLiteral, string UndoLiteral);

/// <summary>
/// A setting stored in an application's JSON file (comments and trailing commas tolerated).
/// Most are reported only. Where the catalog names a <see cref="JsonFix"/> the one property can be
/// set, with everything else in the file left byte for byte as it was; that is reserved for files
/// the application itself documents as hand-edited and does not rewrite while running.
/// </summary>
public sealed class JsonFileProbe : Probe
{
    private const int MaxBytes = 16 * 1024 * 1024;

    private readonly string _path;
    private readonly Func<JsonElement, FileFinding?> _inspect;
    private readonly WhenUnset _whenUnset;
    private readonly SetJsonProperty? _fix;

    /// <param name="path">File path; may contain %ENVIRONMENT% variables.</param>
    /// <param name="inspect">Looks at the root element; returns null when the setting is not present.</param>
    /// <param name="whenUnset">Verdict when the file or the setting does not exist.</param>
    /// <param name="fix">The edit that makes it private, when there is a safe one.</param>
    public JsonFileProbe(string path, Func<JsonElement, FileFinding?> inspect, WhenUnset whenUnset, SetJsonProperty? fix = null)
    {
        _path = path;
        _inspect = inspect;
        _whenUnset = whenUnset;
        _fix = fix;
    }

    /// <summary>The file this probe reads, as written in the catalog.</summary>
    public string FilePath => _path;

    /// <summary>Name of the setting inside the file, for documentation.</summary>
    public string Setting { get; init; } = "";

    public override IReadOnlyList<FixOp> PossibleFixes => _fix is null ? [] : [_fix];

    public override IReadOnlyList<FixOp>? PlanFix(ISystemReader sys)
    {
        if (_fix is null) return null;
        if (Evaluate(sys).Verdict is Verdict.Private or Verdict.NotApplicable) return [];

        // Only offer the fix when the edit is known to work on the file as it is now.
        FileRead file = sys.ReadFile(_path, JsonEdit.MaxBytes);
        if (file.State == ReadState.Missing) return [_fix];
        if (file.State == ReadState.Found && file.Content is { } content && JsonEdit.SetProperty(content, _fix.Path, _fix.Literal) is not null) return [_fix];
        return null;
    }

    /// <summary>Probe for a single boolean-like property reached by a path of property names.</summary>
    public static JsonFileProbe ForProperty(string path, string[] propertyPath, Func<JsonElement, bool?> isPrivate, WhenUnset whenUnset, JsonFix? fix = null)
    {
        if (fix is not null && propertyPath.Any(p => p.Contains('/') || p.Contains('|')))
        {
            throw new ArgumentException("Property names with '/' or '|' cannot be fixed automatically.", nameof(propertyPath));
        }
        SetJsonProperty? op = fix is null ? null : new SetJsonProperty(path, string.Join('/', propertyPath), fix.PrivateLiteral, fix.UndoLiteral);

        string name = string.Join(" > ", propertyPath);
        return new JsonFileProbe(path, root =>
        {
            JsonElement node = root;
            foreach (string part in propertyPath)
            {
                if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(part, out JsonElement next)) return null;
                node = next;
            }
            string shown = node.ValueKind is JsonValueKind.Object or JsonValueKind.Array ? "(" + node.ValueKind + ")" : node.GetRawText();
            return new FileFinding(isPrivate(node), name, shown);
        }, whenUnset, op) { Setting = name };
    }

    public override ProbeResult Evaluate(ISystemReader sys)
    {
        FileRead file = sys.ReadFile(_path, MaxBytes);
        if (file.State == ReadState.Missing) return ProbeResult.Unset(_whenUnset, [new Evidence(_path, "file does not exist")]);
        if (file.State != ReadState.Found || file.Content is null) return FileProbeResults.Unreadable(_path, "file could not be read");

        try
        {
            ReadOnlySpan<byte> bytes = FileProbeResults.SkipBom(file.Content);
            if (FileProbeResults.IsBlank(bytes)) return ProbeResult.Unset(_whenUnset, [new Evidence(_path, "file is empty")]);

            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            using JsonDocument doc = JsonDocument.ParseValue(ref reader);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return FileProbeResults.Unreadable(_path, "unexpected file layout");

            return FileProbeResults.FromFinding(_path, _inspect(doc.RootElement), _whenUnset);
        }
        catch (JsonException)
        {
            return FileProbeResults.Unreadable(_path, "file is not valid JSON");
        }
    }
}

/// <summary>
/// A setting stored in a plain-text configuration file (INI, YAML, vendor formats).
/// Reported, never edited.
/// </summary>
public sealed class TextFileProbe : Probe
{
    private const int MaxBytes = 4 * 1024 * 1024;

    private readonly string _path;
    private readonly Func<string, FileFinding?> _inspect;
    private readonly WhenUnset _whenUnset;

    /// <param name="path">File path; may contain %ENVIRONMENT% variables.</param>
    /// <param name="inspect">Looks at the file text; returns null when the setting is not present.</param>
    /// <param name="whenUnset">Verdict when the file or the setting does not exist.</param>
    public TextFileProbe(string path, Func<string, FileFinding?> inspect, WhenUnset whenUnset)
    {
        _path = path;
        _inspect = inspect;
        _whenUnset = whenUnset;
    }

    /// <summary>The file this probe reads, as written in the catalog.</summary>
    public string FilePath => _path;

    /// <summary>Name of the setting inside the file, for documentation.</summary>
    public string Setting { get; init; } = "";

    public override ProbeResult Evaluate(ISystemReader sys)
    {
        FileRead file = sys.ReadFile(_path, MaxBytes);
        if (file.State == ReadState.Missing) return ProbeResult.Unset(_whenUnset, [new Evidence(_path, "file does not exist")]);
        if (file.State != ReadState.Found || file.Content is null) return FileProbeResults.Unreadable(_path, "file could not be read");

        string text = System.Text.Encoding.UTF8.GetString(FileProbeResults.SkipBom(file.Content));
        return FileProbeResults.FromFinding(_path, _inspect(text), _whenUnset);
    }
}

internal static class FileProbeResults
{
    public static ProbeResult Unreadable(string path, string why) => new()
    {
        Verdict = Verdict.Unknown,
        StateText = "Could not be read",
        Evidence = [new Evidence(path, why)],
    };

    public static ProbeResult FromFinding(string path, FileFinding? finding, WhenUnset whenUnset)
    {
        if (finding is not { } f) return ProbeResult.Unset(whenUnset, [new Evidence(path, "not set")]);

        string where = path + " : " + f.Name;
        if (f.IsPrivate is not { } isPrivate)
        {
            return new ProbeResult { Verdict = Verdict.Unknown, StateText = "Unexpected value", Evidence = [new Evidence(where, f.Shown, Decisive: true)] };
        }

        return new ProbeResult
        {
            Verdict = isPrivate ? Verdict.Private : Verdict.Exposed,
            Evidence = [new Evidence(where, f.Shown, Decisive: true)],
        };
    }

    /// <summary>Drops a UTF-8 byte-order mark, which the JSON reader rejects.</summary>
    public static ReadOnlySpan<byte> SkipBom(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? bytes[3..] : bytes;

    public static bool IsBlank(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')) return false;
        }
        return true;
    }
}

/// <summary>
/// Several places that can hold the same setting, in precedence order. The first probe with an
/// explicit configuration decides; if none has one, the last probe's default applies.
/// Used when a policy (registry) outranks an application's own settings file.
/// </summary>
public sealed class FirstConfiguredProbe(params Probe[] probes) : Probe
{
    /// <summary>The places it looks, in precedence order.</summary>
    public IReadOnlyList<Probe> Inner => probes;

    public override IReadOnlyList<FixOp> PossibleFixes => probes.SelectMany(p => p.PossibleFixes).ToList();

    public override IEnumerable<RegPath> WatchedValues => probes.SelectMany(p => p.WatchedValues);

    public override ProbeResult Evaluate(ISystemReader sys)
    {
        var evidence = new List<Evidence>();
        ProbeResult? last = null;
        foreach (Probe p in probes)
        {
            ProbeResult r = p.Evaluate(sys);
            evidence.AddRange(r.Evidence);
            last = r;
            if (!r.FromDefault) break;
        }

        ProbeResult chosen = last!;
        return new ProbeResult
        {
            Verdict = chosen.Verdict,
            Enforced = chosen.Enforced,
            FromDefault = chosen.FromDefault,
            StateText = chosen.StateText,
            Evidence = evidence,
        };
    }

    public override IReadOnlyList<FixOp>? PlanFix(ISystemReader sys)
    {
        if (Evaluate(sys).Verdict is Verdict.Private or Verdict.NotApplicable) return [];
        foreach (Probe p in probes)
        {
            if (p.PlanFix(sys) is { Count: > 0 } ops) return ops;
        }
        return null;
    }
}

/// <summary>Escape hatch for the few settings whose logic does not fit a value chain.</summary>
public sealed class CustomProbe(Func<ISystemReader, ProbeResult> evaluate) : Probe
{
    public Func<ISystemReader, IReadOnlyList<FixOp>?>? Planner { get; init; }
    /// <summary>Everything <see cref="Planner"/> may return.</summary>
    public IReadOnlyList<FixOp> Fixes { get; init; } = [];
    public IReadOnlyList<RegPath> Watched { get; init; } = [];

    public override ProbeResult Evaluate(ISystemReader sys) => evaluate(sys);
    public override IReadOnlyList<FixOp>? PlanFix(ISystemReader sys) => Planner?.Invoke(sys);
    public override IReadOnlyList<FixOp> PossibleFixes => Fixes;
    public override IEnumerable<RegPath> WatchedValues => Watched;
}
