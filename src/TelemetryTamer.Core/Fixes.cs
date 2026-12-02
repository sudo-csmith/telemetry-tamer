using System.Globalization;

namespace TelemetryTamer.Core;

/// <summary>One concrete change to the machine. Declarative so it can be shown before it is applied.</summary>
public abstract record FixOp
{
    /// <summary>Identifies what is changed. Doubles as the backup key.</summary>
    public abstract string TargetId { get; }

    public abstract bool NeedsAdmin { get; }

    public abstract string Describe();
}

public sealed record SetRegistryValue(RegPath Path, RegData Data) : FixOp
{
    public override string TargetId => Path.ToTargetId();
    public override bool NeedsAdmin => Path.NeedsAdminToWrite;
    public override string Describe() => "Set " + Path + " to " + Data.Display;
}

public sealed record SetServiceStartup(string Service, ServiceStart Start) : FixOp
{
    public static string MakeTargetId(string service) => "svc|" + service;

    public override string TargetId => MakeTargetId(Service);
    public override bool NeedsAdmin => true;
    public override string Describe() =>
        Start == ServiceStart.Disabled
            ? "Disable the " + Service + " service and stop it"
            : "Set the " + Service + " service to start " + Start;
}

public sealed record SetTaskEnabled(string TaskPath, bool Enabled) : FixOp
{
    public static string MakeTargetId(string taskPath) => "task|" + taskPath;

    public override string TargetId => MakeTargetId(TaskPath);
    public override bool NeedsAdmin => true;
    public override string Describe() => (Enabled ? "Enable" : "Disable") + " scheduled task " + TaskPath;
}

/// <summary>
/// Sets one property in a JSON settings file that belongs to the user, leaving the rest of the
/// file exactly as it is (see <see cref="JsonEdit"/>).
/// </summary>
/// <param name="File">Path of the file; may contain %ENVIRONMENT% variables.</param>
/// <param name="Property">Path to the property inside the file, parts separated by '/'.</param>
/// <param name="Literal">The private value as JSON text, for example <c>true</c>.</param>
/// <param name="UndoLiteral">
/// The value that means "as if never set". Undo writes it only when the file has been edited since
/// the fix and the property was not there before; otherwise undo restores the earlier content.
/// </param>
public sealed record SetJsonProperty(string File, string Property, string Literal, string UndoLiteral) : FixOp
{
    public const string Prefix = "json|";

    public override string TargetId => Prefix + File + "|" + Property;
    public override bool NeedsAdmin => false;
    public IReadOnlyList<string> Path => Property.Split('/');
    public override string Describe() => "Set " + Property.Replace("/", " > ") + " to " + Literal + " in " + File;
}

/// <summary>What applying a check's fix would do right now.</summary>
public sealed class FixPlan
{
    public required Check Check { get; init; }

    public required IReadOnlyList<FixOp> Ops { get; init; }

    /// <summary>True when at least one part of the check has no automatic fix.</summary>
    public bool HasManualPart { get; init; }

    public bool NeedsAdmin => Ops.Any(o => o.NeedsAdmin);
    public bool IsEmpty => Ops.Count == 0;
}

public static class FixPlanner
{
    public static FixPlan Plan(Check check, ISystemReader sys)
    {
        var ops = new List<FixOp>();
        bool manual = false;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Probe probe in check.Probes)
        {
            IReadOnlyList<FixOp>? planned = probe.PlanFix(sys);
            if (planned is null)
            {
                // Only counts as "manual work left" when this probe is actually not private.
                if (probe.Evaluate(sys).Verdict is Verdict.Exposed or Verdict.Unknown) manual = true;
                continue;
            }

            foreach (FixOp op in planned)
            {
                if (seen.Add(op.TargetId)) ops.Add(op);
            }
        }

        return new FixPlan { Check = check, Ops = ops, HasManualPart = manual };
    }
}

public sealed class FixOutcome
{
    public int Applied { get; set; }
    public List<string> Errors { get; } = [];
    public bool Success => Errors.Count == 0;
}

/// <summary>
/// Applies and reverts fixes for one privilege level. The elevated helper runs it with
/// <c>adminScope: true</c> and touches only admin-only targets; the tray process runs it with
/// <c>adminScope: false</c> and touches only what the user may write. Neither accepts arbitrary
/// operations: everything is derived from the built-in catalog.
/// </summary>
public sealed class FixExecutor(ISystemReader reader, ISystemWriter writer, IBackupStore backups, bool adminScope)
{
    private const string MissingMarker = "missing";

    /// <summary>
    /// Applies the given operations. Each must be one the check is able to perform and must belong
    /// to this executor's privilege level; anything else is refused, not skipped silently.
    /// </summary>
    public FixOutcome Apply(Check check, IEnumerable<FixOp> ops)
    {
        var outcome = new FixOutcome();
        IReadOnlyList<FixOp> allowed = check.PossibleFixes();

        foreach (FixOp op in ops)
        {
            if (!allowed.Contains(op))
            {
                outcome.Errors.Add("Refused an operation that is not part of \"" + check.Title + "\".");
                continue;
            }

            if (op.NeedsAdmin != adminScope)
            {
                outcome.Errors.Add(op.Describe() + ": wrong privilege level for this step.");
                continue;
            }

            try
            {
                if (op is SetJsonProperty json)
                {
                    ApplyJson(check, json);
                }
                else
                {
                    string prior = CapturePriorState(op);
                    backups.SaveIfAbsent(check.Id, op.TargetId, prior);
                    Execute(op);
                }
                outcome.Applied++;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                outcome.Errors.Add(op.Describe() + ": " + Friendly(ex));
            }
        }

        return outcome;
    }

    /// <summary>Operations of a plan that belong to this executor's privilege level.</summary>
    public IEnumerable<FixOp> InScope(FixPlan plan) => plan.Ops.Where(o => o.NeedsAdmin == adminScope);

    public FixOutcome Revert(Check check)
    {
        var outcome = new FixOutcome();
        var allowed = new HashSet<string>(check.Probes.SelectMany(p => p.FixTargets), StringComparer.OrdinalIgnoreCase);

        foreach ((string targetId, string prior) in backups.Load(check.Id))
        {
            // Undo data is only honoured for targets this check is able to change. Anything else
            // in the store did not come from us and is left alone.
            if (!allowed.Contains(targetId))
            {
                outcome.Errors.Add("Ignored unrecognised undo entry: " + targetId);
                continue;
            }

            if (TargetNeedsAdmin(targetId) != adminScope) continue;

            try
            {
                Restore(check, targetId, prior);
                backups.Remove(check.Id, targetId);
                outcome.Applied++;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                outcome.Errors.Add("Undo " + targetId + ": " + Friendly(ex));
            }
        }

        return outcome;
    }

    private static bool IsExpected(Exception ex) =>
        ex is UnauthorizedAccessException or System.Security.SecurityException or IOException
            or InvalidOperationException or FormatException or System.ComponentModel.Win32Exception
            or System.Runtime.InteropServices.COMException;

    /// <summary>
    /// A message fit for showing. Framework exception texts are stripped from the trimmed build,
    /// so the common cases are worded here.
    /// </summary>
    private static string Friendly(Exception ex) => ex switch
    {
        UnauthorizedAccessException or System.Security.SecurityException => "Windows refused the change (access denied).",
        System.ComponentModel.Win32Exception win32 => win32.Message,
        InvalidOperationException or FormatException => ex.Message,
        IOException => "The change could not be written.",
        _ => "Unexpected error (" + ex.GetType().Name + ").",
    };

    private string CapturePriorState(FixOp op)
    {
        switch (op)
        {
            case SetRegistryValue set:
            {
                RegRead read = reader.ReadValue(set.Path);
                return read.State switch
                {
                    ReadState.Missing => MissingMarker,
                    ReadState.Found => read.Data.Encode(),
                    _ => throw new UnauthorizedAccessException("The current value could not be read, so it would not be possible to undo."),
                };
            }
            case SetServiceStartup svc:
            {
                ServiceInfo info = reader.QueryService(svc.Service);
                if (info.State != ReadState.Found) throw new InvalidOperationException("The service could not be queried.");
                return "start:" + ((int)info.Start).ToString(CultureInfo.InvariantCulture) + ";running:" + (info.Running ? "1" : "0");
            }
            case SetTaskEnabled task:
            {
                TaskInfo info = reader.QueryTask(task.TaskPath);
                if (info.State != ReadState.Found) throw new InvalidOperationException("The task could not be queried.");
                return "enabled:" + (info.Enabled ? "1" : "0");
            }
            default:
                throw new InvalidOperationException("Unknown operation.");
        }
    }

    private void Execute(FixOp op)
    {
        switch (op)
        {
            case SetRegistryValue set:
                writer.SetValue(set.Path, set.Data);
                break;
            case SetServiceStartup svc:
                writer.SetServiceStart(svc.Service, svc.Start);
                if (svc.Start == ServiceStart.Disabled) writer.StopService(svc.Service);
                break;
            case SetTaskEnabled task:
                writer.SetTaskEnabled(task.TaskPath, task.Enabled);
                break;
            default:
                throw new InvalidOperationException("Unknown operation.");
        }
    }

    // ---- Settings files -------------------------------------------------------------------------

    private const string NoFileMarker = "nofile:";
    private const string FileMarker = "file:";

    private static string Hash(byte[] content) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content));

    /// <summary>
    /// The undo record holds the file as it was and a fingerprint of the file as we left it, so
    /// that undo can tell whether anyone has edited it in the meantime.
    /// </summary>
    private void ApplyJson(Check check, SetJsonProperty op)
    {
        FileRead file = reader.ReadFile(op.File, JsonEdit.MaxBytes);
        byte[] after;
        string prior;
        if (file.State == ReadState.Missing)
        {
            after = JsonEdit.NewFile(op.Path, op.Literal);
            prior = NoFileMarker + Hash(after);
        }
        else if (file.State == ReadState.Found && file.Content is { } before)
        {
            after = JsonEdit.SetProperty(before, op.Path, op.Literal)
                ?? throw new InvalidOperationException("The file is not laid out as expected, so it was left alone.");
            prior = FileMarker + Hash(after) + ":" + Convert.ToBase64String(before);
        }
        else
        {
            throw new InvalidOperationException("The file could not be read, so it was left alone.");
        }

        backups.SaveIfAbsent(check.Id, op.TargetId, prior);
        writer.WriteFile(op.File, after);
    }

    private void RestoreJson(SetJsonProperty op, string prior)
    {
        byte[]? before;
        string fingerprint;
        if (prior.StartsWith(NoFileMarker, StringComparison.Ordinal))
        {
            before = null;
            fingerprint = prior[NoFileMarker.Length..];
        }
        else if (prior.StartsWith(FileMarker, StringComparison.Ordinal) && prior.IndexOf(':', FileMarker.Length) is > 0 and int colon)
        {
            fingerprint = prior[FileMarker.Length..colon];
            before = Convert.FromBase64String(prior[(colon + 1)..]);
        }
        else
        {
            throw new FormatException("Undo data is not readable.");
        }

        FileRead current = reader.ReadFile(op.File, JsonEdit.MaxBytes);
        if (current.State == ReadState.Missing) return; // the file is gone; nothing is left to put back
        if (current.State != ReadState.Found || current.Content is not { } now)
        {
            throw new InvalidOperationException("The file could not be read, so it was left alone.");
        }

        if (string.Equals(Hash(now), fingerprint, StringComparison.OrdinalIgnoreCase))
        {
            // Untouched since the fix: put back exactly what was there.
            if (before is null) writer.DeleteFile(op.File);
            else writer.WriteFile(op.File, before);
            return;
        }

        // Someone has edited the file since. Keep their edits and put back only this one value.
        string? was = before is null ? null : JsonEdit.GetLiteral(before, op.Path);
        if (was is null && JsonEdit.GetLiteral(now, op.Path) is null) return; // already as it was

        byte[] reverted = JsonEdit.SetProperty(now, op.Path, was ?? op.UndoLiteral)
            ?? throw new InvalidOperationException("The file has changed and is not laid out as expected, so it was left alone.");
        writer.WriteFile(op.File, reverted);
    }

    private static bool TargetNeedsAdmin(string targetId) =>
        !targetId.StartsWith(SetJsonProperty.Prefix, StringComparison.Ordinal)
        && (!TryParseRegistryTarget(targetId, out RegPath path) || path.NeedsAdminToWrite);

    private void Restore(Check check, string targetId, string prior)
    {
        if (targetId.StartsWith(SetJsonProperty.Prefix, StringComparison.Ordinal))
        {
            // The file and property come from the catalog, never from the undo record.
            SetJsonProperty op = check.PossibleFixes().OfType<SetJsonProperty>()
                .FirstOrDefault(o => string.Equals(o.TargetId, targetId, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException("Unknown undo target.");
            RestoreJson(op, prior);
            return;
        }

        if (TryParseRegistryTarget(targetId, out RegPath path))
        {
            if (prior == MissingMarker)
            {
                writer.DeleteValue(path);
            }
            else if (RegData.TryDecode(prior, out RegData data))
            {
                writer.SetValue(path, data);
            }
            else
            {
                throw new FormatException("Undo data is not readable.");
            }
            return;
        }

        if (targetId.StartsWith("svc|", StringComparison.Ordinal))
        {
            string name = targetId[4..];
            (int start, bool running) = ParseServiceState(prior);
            if (start is < (int)ServiceStart.Automatic or > (int)ServiceStart.Disabled)
            {
                throw new FormatException("Undo data holds an unsupported start type.");
            }
            writer.SetServiceStart(name, (ServiceStart)start);
            if (running && start != (int)ServiceStart.Disabled)
            {
                try { writer.StartService(name); }
                catch (Exception ex) when (IsExpected(ex)) { /* start type is restored; it will start on its own */ }
            }
            return;
        }

        if (targetId.StartsWith("task|", StringComparison.Ordinal))
        {
            writer.SetTaskEnabled(targetId[5..], prior == "enabled:1");
            return;
        }

        throw new FormatException("Unknown undo target.");
    }

    private static (int Start, bool Running) ParseServiceState(string prior)
    {
        int start = -1;
        bool running = false;
        foreach (string part in prior.Split(';'))
        {
            if (part.StartsWith("start:", StringComparison.Ordinal))
            {
                _ = int.TryParse(part.AsSpan(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out start);
            }
            else if (part == "running:1")
            {
                running = true;
            }
        }
        return (start, running);
    }

    /// <summary>Parses "reg|HKLM|N|key|name". The value name is the last field and may be empty.</summary>
    public static bool TryParseRegistryTarget(string targetId, out RegPath path)
    {
        path = default;
        if (!targetId.StartsWith("reg|", StringComparison.Ordinal)) return false;
        string[] parts = targetId.Split('|');
        if (parts.Length != 5) return false;

        RegHive hive;
        if (parts[1] == "HKLM") hive = RegHive.LocalMachine;
        else if (parts[1] == "HKCU") hive = RegHive.CurrentUser;
        else return false;

        RegView view;
        if (parts[2] == "N") view = RegView.Native;
        else if (parts[2] == "W") view = RegView.Wow32;
        else return false;

        if (parts[3].Length == 0) return false;
        path = new RegPath(hive, parts[3], parts[4], view);
        return true;
    }
}
