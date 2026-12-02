using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TelemetryTamer.Core;

/// <summary>
/// Sets one property in another program's JSON settings file and changes nothing else: comments,
/// formatting, the order of the other settings and a byte-order mark all stay byte for byte as
/// they were. The edit is a splice into the original bytes, not a rewrite of the document.
///
/// Every method returns null rather than guess. If the file is not valid JSON (comments and
/// trailing commas are tolerated), is not an object, names the property twice, or the result
/// would not read back as intended, the caller gets null and leaves the file alone.
/// </summary>
public static class JsonEdit
{
    /// <summary>Settings files are small. Anything bigger is not something to edit blindly.</summary>
    public const int MaxBytes = 64 * 1024;

    private static readonly JsonReaderOptions s_options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>
    /// Returns the file with the property at <paramref name="path"/> set to <paramref name="literal"/>
    /// (JSON text such as <c>true</c> or <c>"off"</c>). Missing parents are created.
    /// </summary>
    public static byte[]? SetProperty(ReadOnlySpan<byte> file, IReadOnlyList<string> path, string literal)
    {
        if (path.Count == 0 || file.Length > MaxBytes) return null;

        bool bom = HasBom(file);
        ReadOnlySpan<byte> body = bom ? file[3..] : file;

        byte[]? result;
        if (IsBlank(body))
        {
            result = NewFile(path, literal);
        }
        else
        {
            if (!IsEditable(body, path)) return null;
            try
            {
                result = Edit(body, path, Encoding.UTF8.GetBytes(literal));
            }
            catch (JsonException)
            {
                return null;
            }
            // Never hand back something that lost or changed any other setting.
            if (result is null || !OthersPreserved(body, result, path)) return null;
        }

        if (GetLiteral(result, path) != literal) return null;
        return bom ? [0xEF, 0xBB, 0xBF, .. result] : result;
    }

    /// <summary>The content for a file that does not exist yet.</summary>
    public static byte[] NewFile(IReadOnlyList<string> path, string literal) =>
        Encoding.UTF8.GetBytes("{\r\n    " + Member(path, 0, literal) + "\r\n}\r\n");

    /// <summary>The property's value exactly as written in the file, or null when it is not there.</summary>
    public static string? GetLiteral(ReadOnlySpan<byte> file, IReadOnlyList<string> path)
    {
        ReadOnlySpan<byte> body = HasBom(file) ? file[3..] : file;
        if (IsBlank(body)) return null;
        try
        {
            var reader = new Utf8JsonReader(body, s_options);
            using JsonDocument doc = JsonDocument.ParseValue(ref reader);
            JsonElement node = doc.RootElement;
            foreach (string part in path)
            {
                if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(part, out JsonElement next)) return null;
                node = next;
            }
            return node.GetRawText();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Valid, an object at the root, nothing after it, and no ambiguity along the path: every
    /// parent that exists is an object and names the next part at most once.
    /// </summary>
    private static bool IsEditable(ReadOnlySpan<byte> body, IReadOnlyList<string> path)
    {
        try
        {
            var reader = new Utf8JsonReader(body, s_options);
            using JsonDocument doc = JsonDocument.ParseValue(ref reader);
            if (reader.Read()) return false;

            JsonElement node = doc.RootElement;
            foreach (string part in path)
            {
                if (node.ValueKind != JsonValueKind.Object) return false;

                int count = 0;
                JsonElement found = default;
                foreach (JsonProperty property in node.EnumerateObject())
                {
                    if (!property.NameEquals(part)) continue;
                    count++;
                    found = property.Value;
                }

                if (count > 1) return false;
                if (count == 0) return true; // it will be added inside this object
                node = found;
            }
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static byte[]? Edit(ReadOnlySpan<byte> body, IReadOnlyList<string> path, ReadOnlySpan<byte> literal)
    {
        var reader = new Utf8JsonReader(body, s_options);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;

        for (int level = 0; ; level++)
        {
            // The reader is on the opening brace of the object that should hold path[level].
            int members = 0;
            int lastValueEnd = -1;
            bool descend = false;

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                {
                    return Insert(body, (int)reader.TokenStartIndex, members, lastValueEnd, path, level, literal);
                }
                if (reader.TokenType != JsonTokenType.PropertyName) return null;

                bool match = reader.ValueTextEquals(path[level]);
                members++;
                if (!reader.Read()) return null;
                int valueStart = (int)reader.TokenStartIndex;

                if (match)
                {
                    if (level == path.Count - 1)
                    {
                        reader.Skip(); // to the end of an object or array; nothing to do for a plain value
                        return Splice(body, valueStart, (int)reader.BytesConsumed, literal);
                    }
                    if (reader.TokenType != JsonTokenType.StartObject) return null;
                    descend = true;
                    break;
                }

                reader.Skip();
                lastValueEnd = (int)reader.BytesConsumed;
            }

            if (!descend) return null;
        }
    }

    /// <summary>Adds path[level..] as the last member of the object whose closing brace is at <paramref name="close"/>.</summary>
    private static byte[] Insert(ReadOnlySpan<byte> body, int close, int members, int lastValueEnd, IReadOnlyList<string> path, int level, ReadOnlySpan<byte> literal)
    {
        string newline = body.IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
        string member = Member(path, level, Encoding.UTF8.GetString(literal));

        // Where the closing brace stands alone on its line, the new member gets a line of its own
        // above it. Otherwise it goes directly in front of the brace.
        int lineStart = close;
        while (lineStart > 0 && body[lineStart - 1] is (byte)' ' or (byte)'\t') lineStart--;
        bool ownLine = lineStart > 0 && body[lineStart - 1] == (byte)'\n';

        int at;
        string text;
        if (ownLine)
        {
            at = lineStart;
            text = Repeat(IndentUnit(body), level + 1) + member + newline;
        }
        else
        {
            at = close;
            text = (close > 0 && IsSpace(body[close - 1]) ? "" : " ") + member + " ";
        }

        // The member that used to be last needs a comma after it, unless it already has one.
        bool comma = members > 0 && !CommaFollows(body, lastValueEnd, close);

        byte[] inserted = Encoding.UTF8.GetBytes(text);
        byte[] result = new byte[body.Length + inserted.Length + (comma ? 1 : 0)];
        int n = 0;
        if (comma)
        {
            body[..lastValueEnd].CopyTo(result);
            n = lastValueEnd;
            result[n++] = (byte)',';
            body[lastValueEnd..at].CopyTo(result.AsSpan(n));
            n += at - lastValueEnd;
        }
        else
        {
            body[..at].CopyTo(result);
            n = at;
        }
        inserted.CopyTo(result.AsSpan(n));
        n += inserted.Length;
        body[at..].CopyTo(result.AsSpan(n));
        return result;
    }

    private static byte[] Splice(ReadOnlySpan<byte> body, int start, int end, ReadOnlySpan<byte> replacement)
    {
        byte[] result = new byte[body.Length - (end - start) + replacement.Length];
        body[..start].CopyTo(result);
        replacement.CopyTo(result.AsSpan(start));
        body[end..].CopyTo(result.AsSpan(start + replacement.Length));
        return result;
    }

    /// <summary>
    /// Every property that was in the file is still there with exactly the same text, except the
    /// one that was meant to change.
    /// </summary>
    private static bool OthersPreserved(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after, IReadOnlyList<string> path)
    {
        try
        {
            var readerBefore = new Utf8JsonReader(before, s_options);
            using JsonDocument docBefore = JsonDocument.ParseValue(ref readerBefore);
            var readerAfter = new Utf8JsonReader(after, s_options);
            using JsonDocument docAfter = JsonDocument.ParseValue(ref readerAfter);
            if (readerAfter.Read()) return false;
            return Preserved(docBefore.RootElement, docAfter.RootElement, path, 0);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool Preserved(JsonElement before, JsonElement after, IReadOnlyList<string> path, int level)
    {
        if (before.ValueKind != JsonValueKind.Object || after.ValueKind != JsonValueKind.Object) return false;

        int countBefore = 0;
        foreach (JsonProperty property in before.EnumerateObject())
        {
            countBefore++;
            if (!after.TryGetProperty(property.Name, out JsonElement now)) return false;

            if (level < path.Count && property.NameEquals(path[level]))
            {
                if (level == path.Count - 1) continue; // the value that was set
                if (!Preserved(property.Value, now, path, level + 1)) return false;
            }
            else if (property.Value.GetRawText() != now.GetRawText())
            {
                return false;
            }
        }

        int countAfter = 0;
        foreach (JsonProperty _ in after.EnumerateObject()) countAfter++;
        return countAfter == countBefore || countAfter == countBefore + 1;
    }

    /// <summary><c>"a": { "b": true }</c> for the parts of the path from <paramref name="level"/> on.</summary>
    private static string Member(IReadOnlyList<string> path, int level, string literal)
    {
        var sb = new StringBuilder();
        for (int i = level; i < path.Count; i++)
        {
            sb.Append('"').Append(JsonEncodedText.Encode(path[i], JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString()).Append("\": ");
            if (i < path.Count - 1) sb.Append("{ ");
        }
        sb.Append(literal);
        for (int i = level; i < path.Count - 1; i++) sb.Append(" }");
        return sb.ToString();
    }

    /// <summary>One level of indentation as the file itself uses it; four spaces when that cannot be told.</summary>
    private static string IndentUnit(ReadOnlySpan<byte> body)
    {
        for (int i = 0; i < body.Length - 1; i++)
        {
            if (body[i] != (byte)'\n') continue;

            int j = i + 1;
            while (j < body.Length && body[j] is (byte)' ' or (byte)'\t') j++;
            if (j >= body.Length || body[j] != (byte)'"' || j == i + 1) continue;

            if (body[i + 1] == (byte)'\t') return "\t";
            int spaces = j - (i + 1);
            return spaces <= 8 ? new string(' ', spaces) : "    ";
        }
        return "    ";
    }

    /// <summary>True when a comma comes next, looking past white space and comments.</summary>
    private static bool CommaFollows(ReadOnlySpan<byte> body, int from, int to)
    {
        int i = from;
        while (i < to)
        {
            byte b = body[i];
            if (IsSpace(b))
            {
                i++;
            }
            else if (b == (byte)',')
            {
                return true;
            }
            else if (b == (byte)'/' && i + 1 < to && body[i + 1] == (byte)'/')
            {
                i += 2;
                while (i < to && body[i] != (byte)'\n') i++;
            }
            else if (b == (byte)'/' && i + 1 < to && body[i + 1] == (byte)'*')
            {
                int end = body[(i + 2)..to].IndexOf("*/"u8);
                if (end < 0) return false;
                i += 2 + end + 2;
            }
            else
            {
                return false;
            }
        }
        return false;
    }

    private static string Repeat(string unit, int count)
    {
        var sb = new StringBuilder(unit.Length * count);
        for (int i = 0; i < count; i++) sb.Append(unit);
        return sb.ToString();
    }

    private static bool IsSpace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

    private static bool HasBom(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

    private static bool IsBlank(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            if (!IsSpace(b)) return false;
        }
        return true;
    }
}
