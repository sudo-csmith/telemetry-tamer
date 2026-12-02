namespace TelemetryTamer.Core;

/// <summary>
/// Decides whether a Windows Update "installation successful" event (System log, event 19) is
/// worth a rescan. The same event is logged several times a day for Defender definition updates
/// and for Store apps, neither of which changes privacy settings.
/// </summary>
public static class UpdateEventFilter
{
    private const string StoreServiceGuid = "{855e8a7c-ecb4-4ca3-b045-1dfa50104289}";

    /// <summary>Returns the update title when it could have changed settings, otherwise null.</summary>
    /// <param name="eventXml">The event rendered as XML.</param>
    public static string? Classify(string eventXml)
    {
        if (eventXml.Length == 0) return null;
        string title = Extract(eventXml, "updateTitle");
        string service = Extract(eventXml, "serviceGuid");

        if (service.Equals(StoreServiceGuid, StringComparison.OrdinalIgnoreCase)) return null;
        if (title.Contains("KB2267602", StringComparison.OrdinalIgnoreCase)) return null;
        if (title.Contains("Security Intelligence Update", StringComparison.OrdinalIgnoreCase)) return null;
        if (title.Contains("Definition Update", StringComparison.OrdinalIgnoreCase)) return null;
        if (LooksLikeStorePackage(title)) return null;

        return title.Length == 0 ? "Windows Update" : title;
    }

    /// <summary>Store packages delivered through Windows Update are titled "PRODUCTID123-Package.Name".</summary>
    private static bool LooksLikeStorePackage(string title)
    {
        if (title.Length < 14 || title[12] != '-') return false;
        for (int i = 0; i < 12; i++)
        {
            char c = title[i];
            if (!(char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c))) return false;
        }
        return true;
    }

    private static string Extract(string xml, string name)
    {
        string open = "<Data Name='" + name + "'>";
        int start = xml.IndexOf(open, StringComparison.Ordinal);
        if (start < 0) return "";
        start += open.Length;
        int end = xml.IndexOf("</Data>", start, StringComparison.Ordinal);
        if (end < 0) return "";
        return xml[start..end]
            .Replace("&lt;", "<").Replace("&gt;", ">").Replace("&apos;", "'").Replace("&quot;", "\"").Replace("&amp;", "&");
    }
}
