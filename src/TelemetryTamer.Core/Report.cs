using System.Globalization;
using System.Text;
using System.Text.Json;

namespace TelemetryTamer.Core;

/// <summary>Renders a scan as Markdown, JSON or console text.</summary>
public static class ReportWriter
{
    public static string StatusWord(CheckResult r)
    {
        if (r.Verdict == Verdict.NotApplicable) return "Not applicable";
        if (r.Ignored) return "Ignored";
        if (!r.InProfile) return r.Verdict == Verdict.Private ? "Private" : "Optional";
        return r.Verdict switch
        {
            Verdict.Private => "Private",
            Verdict.Exposed => "Needs attention",
            _ => "Review",
        };
    }

    public static string Headline(ScanResult scan)
    {
        int attention = scan.AttentionCount;
        int review = scan.ReviewCount;
        if (attention == 0 && review == 0) return "All checked settings are private";
        if (attention == 0) return Plural(review, "setting") + " could not be verified";
        string text = Plural(attention, "setting") + (attention == 1 ? " needs attention" : " need attention");
        return review == 0 ? text : text + ", " + review.ToString(CultureInfo.InvariantCulture) + " to review";
    }

    public static string Plural(int n, string noun) =>
        n.ToString(CultureInfo.InvariantCulture) + " " + noun + (n == 1 ? "" : "s");

    public static string ToText(ScanResult scan, bool all)
    {
        var sb = new StringBuilder(4096);
        sb.Append("Telemetry Tamer - ").AppendLine(scan.Os.FriendlyName);
        sb.Append("Profile: ").Append(TierInfo.Name(scan.Profile)).Append("   ").AppendLine(Headline(scan));
        sb.AppendLine();

        foreach (Category category in CategoryInfo.Ordered)
        {
            var rows = scan.Results
                .Where(r => r.Check.Category == category && r.Verdict != Verdict.NotApplicable)
                .Where(r => all || r.NeedsAttention || r.NeedsReview)
                .ToList();
            if (rows.Count == 0) continue;

            sb.AppendLine(CategoryInfo.Name(category));
            foreach (CheckResult r in rows)
            {
                string mark = r.NeedsAttention ? "[!]" : r.NeedsReview ? "[?]" : r.Verdict == Verdict.Private ? "[ok]" : "[ ]";
                sb.Append("  ").Append(mark.PadRight(5)).Append(r.Check.Title.PadRight(48)).Append(' ').AppendLine(r.State);
            }
            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static string ToMarkdown(ScanResult scan)
    {
        var sb = new StringBuilder(16384);
        sb.AppendLine("# Telemetry Tamer report");
        sb.AppendLine();
        sb.Append("- **System:** ").AppendLine(scan.Os.FriendlyName + ", edition " + scan.Os.EditionId);
        sb.Append("- **Scanned:** ").AppendLine(scan.TimeUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC");
        sb.Append("- **Profile:** ").AppendLine(TierInfo.Name(scan.Profile));
        sb.Append("- **Result:** ").AppendLine(Headline(scan) + " (" + scan.PrivateCount.ToString(CultureInfo.InvariantCulture) + " of " + scan.ScoredCount.ToString(CultureInfo.InvariantCulture) + " private)");
        sb.AppendLine();

        foreach (Category category in CategoryInfo.Ordered)
        {
            var rows = scan.Results.Where(r => r.Check.Category == category && r.Verdict != Verdict.NotApplicable).ToList();
            if (rows.Count == 0) continue;

            sb.Append("## ").AppendLine(CategoryInfo.Name(category));
            sb.AppendLine();
            sb.AppendLine("| Setting | Status | State | Profile |");
            sb.AppendLine("|---|---|---|---|");
            foreach (CheckResult r in rows)
            {
                sb.Append("| ").Append(Cell(r.Check.Title))
                  .Append(" | ").Append(StatusWord(r))
                  .Append(" | ").Append(Cell(r.State))
                  .Append(" | ").Append(TierInfo.Name(r.Check.Tier))
                  .AppendLine(" |");
            }
            sb.AppendLine();

            foreach (CheckResult r in rows.Where(r => r.NeedsAttention || r.NeedsReview))
            {
                sb.Append("### ").AppendLine(r.Check.Title);
                sb.AppendLine();
                sb.AppendLine(r.Check.Summary);
                sb.AppendLine();
                if (r.Check.Tradeoff is { } tradeoff)
                {
                    sb.Append("**Trade-off:** ").AppendLine(tradeoff);
                    sb.AppendLine();
                }
                foreach (Evidence e in r.Evidence)
                {
                    sb.Append("- `").Append(e.Location).Append("` = ").AppendLine(e.Value);
                }
                sb.AppendLine();
            }
        }

        return sb.ToString();
    }

    public static string ToJson(ScanResult scan)
    {
        using var stream = new MemoryStream(16384);
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("system", scan.Os.FriendlyName);
            w.WriteString("edition", scan.Os.EditionId);
            w.WriteNumber("build", scan.Os.Build);
            w.WriteNumber("revision", scan.Os.Revision);
            w.WriteString("scannedUtc", scan.TimeUtc.ToString("o", CultureInfo.InvariantCulture));
            w.WriteString("profile", TierInfo.Name(scan.Profile));
            w.WriteNumber("needAttention", scan.AttentionCount);
            w.WriteNumber("needReview", scan.ReviewCount);
            w.WriteNumber("private", scan.PrivateCount);
            w.WriteNumber("scored", scan.ScoredCount);

            w.WriteStartArray("checks");
            foreach (CheckResult r in scan.Results)
            {
                w.WriteStartObject();
                w.WriteString("id", r.Check.Id);
                w.WriteString("title", r.Check.Title);
                w.WriteString("category", CategoryInfo.Name(r.Check.Category));
                w.WriteString("tier", TierInfo.Name(r.Check.Tier));
                w.WriteString("verdict", r.Verdict.ToString());
                w.WriteString("status", StatusWord(r));
                w.WriteString("state", r.State);
                w.WriteBoolean("inProfile", r.InProfile);
                w.WriteBoolean("ignored", r.Ignored);
                w.WriteBoolean("enforcedByPolicy", r.Enforced);
                w.WriteStartArray("evidence");
                foreach (Evidence e in r.Evidence)
                {
                    w.WriteStartObject();
                    w.WriteString("location", e.Location);
                    w.WriteString("value", e.Value);
                    w.WriteBoolean("decisive", e.Decisive);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private static string Cell(string text) => text.Replace("|", "\\|");
}
