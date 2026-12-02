using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using TelemetryTamer.Core;

namespace TelemetryTamer.Tests;

/// <summary>
/// Keeps what the repository says about itself true:
/// - the README's list of checks is generated from the catalog and matches it;
/// - the app contains no networking code, and every place that asks Windows to open or start
///   something is one the README lists;
/// - no file holds a path inside a user folder or an email address.
///
/// After changing the catalog, run the tests once with TELEMETRYTAMER_UPDATE_README=1 to rewrite
/// the generated part of README.md.
/// </summary>
public class RepositoryTests
{
    private const string Begin = "<!-- BEGIN GENERATED CHECK LIST -->";
    private const string End = "<!-- END GENERATED CHECK LIST -->";

    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));

    private static string Relative(string path) => Path.GetRelativePath(RepoRoot(), path).Replace('\\', '/');

    private static bool IsBuildOutput(string path) =>
        Regex.IsMatch(Relative(path), @"(^|/)(bin|obj|publish|artifacts|TestResults|\.git|\.vs)(/|$)", RegexOptions.IgnoreCase);

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories).Where(f => !IsBuildOutput(f));

    // ---- README: the list of checks -------------------------------------------------------------

    [Fact]
    public void Readme_lists_every_check_as_the_catalog_defines_it()
    {
        string path = Path.Combine(RepoRoot(), "README.md");
        string readme = File.ReadAllText(path);
        int start = readme.IndexOf(Begin, StringComparison.Ordinal);
        int end = readme.IndexOf(End, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "README.md has lost the markers around the generated check list.");

        string newline = readme.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string wanted = newline + CheckList().Replace("\n", newline) + newline;
        string current = readme.Substring(start + Begin.Length, end - start - Begin.Length);
        if (current == wanted) return;

        if (Environment.GetEnvironmentVariable("TELEMETRYTAMER_UPDATE_README") == "1")
        {
            File.WriteAllText(path, readme[..(start + Begin.Length)] + wanted + readme[end..], new UTF8Encoding(false));
            return;
        }
        Assert.Fail("The check list in README.md does not match the catalog. Run the tests with TELEMETRYTAMER_UPDATE_README=1 to regenerate it.");
    }

    /// <summary>Every check: what it reads (in the order the app reads it) and what Fix can change.</summary>
    internal static string CheckList()
    {
        IReadOnlyList<Check> all = Catalog.All;
        var sb = new StringBuilder();
        sb.Append(all.Count).Append(" checks: ")
          .Append(all.Count(c => c.Tier == Tier.Essential)).Append(" in the Essential profile, ")
          .Append(all.Count(c => c.Tier == Tier.Balanced)).Append(" more in Balanced and ")
          .Append(all.Count(c => c.Tier == Tier.Max)).Append(" more in Max.\n");

        foreach (Category category in CategoryInfo.Ordered)
        {
            List<Check> checks = all.Where(c => c.Category == category).ToList();
            sb.Append("\n<details>\n<summary><strong>").Append(CategoryInfo.Name(category).Replace("&", "&amp;"))
              .Append("</strong> (").Append(checks.Count).Append(")</summary>\n\n");
            foreach (Check check in checks) AppendCheck(sb, check);
            sb.Append("\n</details>\n");
        }
        return sb.ToString().TrimEnd('\n');
    }

    private static void AppendCheck(StringBuilder sb, Check check)
    {
        sb.Append("- **").Append(check.Title).Append("** (").Append(TierInfo.Name(check.Tier))
          .Append(", `").Append(check.Id).Append("`): ").Append(check.Summary).Append('\n');

        if (Applicability(check) is { } applies) sb.Append("  - Applies ").Append(applies).Append(".\n");
        sb.Append("  - Reads: ").Append(string.Join("; ", Reads(check))).Append(".\n");

        List<string> changes = DescribeFixes(check.PossibleFixes());
        if (changes.Count == 0) sb.Append("  - Fix: none automatic.\n");
        else if (changes.Count == 1) sb.Append("  - Fix: ").Append(changes[0]).Append(".\n");
        else sb.Append("  - Fix, only what is needed: ").Append(string.Join("; ", changes)).Append(".\n");

        if ((check.ManualFix ?? check.SettingsPath) is { } byHand) sb.Append("  - By hand: ").Append(ByHand(byHand)).Append('\n');
        if (check.DocUrl is { } url) sb.Append("  - Learn more opens: ").Append(url).Append('\n');
    }

    /// <summary>When the check applies, or null when it always does.</summary>
    private static string? Applicability(Check check)
    {
        if (check.AppliesWhen is not { } applies) return null;

        var parts = new List<string>();
        int lowest = LowestBuild(applies);
        if (lowest > 0) parts.Add("on Windows build " + lowest + Release(lowest) + " and later");

        var recorder = new RecordingSystem { Exists = false, Applicability = true };
        applies(recorder);
        if (recorder.Reads.Count == 1) parts.Add("only if " + recorder.Reads[0] + " exists");
        else if (recorder.Reads.Count > 1) parts.Add("only if one of these exists: " + string.Join("; ", recorder.Reads));
        return parts.Count == 0 ? null : string.Join(", and ", parts);
    }

    private static int LowestBuild(Func<ISystemReader, bool> applies)
    {
        if (applies(new RecordingSystem { Exists = true, Build = 0 })) return 0;
        int low = 0, high = 100_000;
        while (high - low > 1)
        {
            int mid = (low + high) / 2;
            if (applies(new RecordingSystem { Exists = true, Build = mid })) high = mid;
            else low = mid;
        }
        return high;
    }

    private static string Release(int build) => build switch
    {
        22000 => " (Windows 11 21H2)",
        22621 => " (Windows 11 22H2)",
        22631 => " (Windows 11 23H2)",
        26100 => " (Windows 11 24H2)",
        26200 => " (Windows 11 25H2)",
        _ => "",
    };

    /// <summary>Everything the check's probes read on a machine where none of it is set.</summary>
    private static List<string> Reads(Check check)
    {
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Probe p in check.Probes.SelectMany(Flatten))
        {
            if (p is JsonFileProbe { Setting.Length: > 0 } json) settings[json.FilePath] = json.Setting;
            if (p is TextFileProbe { Setting.Length: > 0 } text) settings[text.FilePath] = text.Setting;
        }

        var recorder = new RecordingSystem { Exists = false, FileSettings = settings };
        foreach (Probe p in check.Probes) p.Evaluate(recorder);
        Assert.NotEmpty(recorder.Reads);
        return recorder.Reads;
    }

    private static IEnumerable<Probe> Flatten(Probe p) => p is FirstConfiguredProbe first ? first.Inner.SelectMany(Flatten) : [p];

    /// <summary>One entry per thing changed. A value that is set differently depending on the PC is one entry.</summary>
    private static List<string> DescribeFixes(IReadOnlyList<FixOp> fixes)
    {
        var result = new List<string>();
        foreach (IGrouping<string, FixOp> group in fixes.GroupBy(f => f.TargetId, StringComparer.OrdinalIgnoreCase))
        {
            List<FixOp> ops = group.ToList();
            if (ops.Count > 1 && ops.All(o => o is SetRegistryValue))
            {
                var first = (SetRegistryValue)ops[0];
                result.Add("set " + Registry(first.Path) + " to " + string.Join(" or ", ops.Cast<SetRegistryValue>().Select(o => o.Data.Display)) +
                    ", depending on the PC" + (first.NeedsAdmin ? " (administrator)" : ""));
            }
            else
            {
                result.AddRange(ops.Select(Describe));
            }
        }
        return result;
    }

    private static string Describe(FixOp op)
    {
        string text = op switch
        {
            SetRegistryValue { Path: { Hive: RegHive.CurrentUser, Key: "Environment" } } env =>
                "set your environment variable `" + env.Path.Name + "` to " + env.Data.Display + " (in `HKCU\\Environment`)",
            SetRegistryValue reg => "set " + Registry(reg.Path) + " to " + reg.Data.Display,
            SetServiceStartup { Start: ServiceStart.Disabled } svc => "set service `" + svc.Service + "` to Disabled and stop it",
            SetServiceStartup svc => "set service `" + svc.Service + "` to start " + svc.Start,
            SetTaskEnabled task => (task.Enabled ? "enable" : "disable") + " scheduled task `" + task.TaskPath + "`",
            SetJsonProperty json => "set `" + json.Property.Replace("/", " > ") + "` to `" + json.Literal + "` in file `" + json.File +
                "`, leaving the rest of the file as it was",
            _ => op.Describe(),
        };
        return text + (op.NeedsAdmin ? " (administrator)" : "");
    }

    private static string ByHand(string text)
    {
        foreach (string prefix in new[] { "Or by hand: ", "Or " })
        {
            if (text.StartsWith(prefix, StringComparison.Ordinal))
            {
                text = text[prefix.Length..];
                return char.ToUpperInvariant(text[0]) + text[1..];
            }
        }
        return text;
    }

    private static string Registry(RegPath path) => "`" + path + "`" + View(path.View);

    private static string View(RegView view) => view == RegView.Wow32 ? " (32-bit view)" : "";

    /// <summary>A machine where nothing is set. It notes every read, in order, once.</summary>
    private sealed class RecordingSystem : ISystemReader
    {
        public List<string> Reads { get; } = [];
        public bool Exists { get; init; }

        /// <summary>True while asking whether a check applies: presence tests are then the point, not a side note.</summary>
        public bool Applicability { get; init; }
        public int Build { get; init; } = 26200;
        public IReadOnlyDictionary<string, string> FileSettings { get; init; } = new Dictionary<string, string>();

        public OsInfo Os => new(Build, 1000, "25H2", "Professional", "Windows 10 Pro");

        private void Add(string read)
        {
            if (!Reads.Contains(read)) Reads.Add(read);
        }

        public RegRead ReadValue(in RegPath path)
        {
            Add(Registry(path));
            return RegRead.Missing;
        }

        public bool KeyExists(RegHive hive, string key, RegView view = RegView.Native)
        {
            string name = "key `" + (hive == RegHive.LocalMachine ? "HKLM" : "HKCU") + "\\" + key + "`" + View(view);
            Add(Applicability ? name : "whether " + name + " exists");
            return Exists;
        }

        public ServiceInfo QueryService(string name)
        {
            Add("service `" + name + "`");
            return ServiceInfo.Missing;
        }

        public TaskInfo QueryTask(string path)
        {
            Add("scheduled task `" + path + "`");
            return TaskInfo.Missing;
        }

        public bool PathExists(string path)
        {
            Add(Applicability ? "`" + path + "`" : "whether `" + path + "` exists");
            return Exists;
        }

        public FileRead ReadFile(string path, int maxBytes)
        {
            Add("file `" + path + "`" + (FileSettings.TryGetValue(path, out string? setting) ? ", setting `" + setting + "`" : ""));
            return FileRead.Missing;
        }
    }

    // ---- Network ---------------------------------------------------------------------------------

    [Fact]
    public void The_app_contains_no_networking_code()
    {
        // Backs the "Network" section of the README. If this fails, that section is no longer true.
        string[] forbidden =
        [
            "System.Net", "HttpClient", "HttpListener", "WebRequest", "WebClient", "WebSocket", "Socket", "Dns.",
            "WinHttp", "WinINet", "ws2_32", "urlmon", "URLDownloadToFile", "InternetOpen", "WebView",
            "OpenRemoteBaseKey", "RegConnectRegistry", "WNetAddConnection",
        ];
        foreach (string file in SourceFiles())
        {
            string text = File.ReadAllText(file);
            foreach (string word in forbidden)
            {
                Assert.False(text.Contains(word, StringComparison.OrdinalIgnoreCase), Relative(file) + " contains \"" + word + "\".");
            }
        }

        // Every Windows library the app calls is named in its interop declarations, and none of them
        // is a networking library. Adding one has to be a deliberate change here and in the README.
        string[] libraries = SourceFiles()
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"LibraryImport\(""([^""]+)""").Select(m => m.Groups[1].Value.ToLowerInvariant()))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { "advapi32.dll", "comctl32.dll", "comdlg32.dll", "dwmapi.dll", "gdi32.dll", "kernel32.dll", "ole32.dll", "shell32.dll", "user32.dll", "uxtheme.dll", "wevtapi.dll" },
            libraries);

        // No third-party code either: the app and the engine reference no packages.
        foreach (string project in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.csproj", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain("PackageReference", File.ReadAllText(project), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Only_the_places_listed_in_the_README_ask_Windows_to_open_or_start_something()
    {
        // Each call site below is listed in the README's "Network" section. Add a new one there,
        // with what it can open, before changing this test.
        AssertCallSites(@"\bDialogs\.Open\(",
            "src/TelemetryTamer/App.cs", "src/TelemetryTamer/App.cs",                     // Open log; the exported report
            "src/TelemetryTamer/UI/Dashboard.cs", "src/TelemetryTamer/UI/Dashboard.cs");  // Open Settings; Learn more
        AssertCallSites(@"\bNative\.ShellExecuteExW\(",
            "src/TelemetryTamer/Platform/ElevatedHelper.cs",                              // itself, through UAC
            "src/TelemetryTamer/UI/TrayIcon.cs");                                         // Dialogs.Open
        AssertCallSites(@"\bNative\.CreateProcessW\(", "src/TelemetryTamer/Guard.cs");  // itself, after a crash
        AssertCallSites(@"\bNative\.GetSaveFileNameW\(", "src/TelemetryTamer/UI/TrayIcon.cs"); // Export report

        // The Windows calls that could reach another computer are all made for this one.
        AssertCallSites(@"\bNative\.OpenSCManagerW\(", "src/TelemetryTamer/Platform/WindowsSystem.cs", "src/TelemetryTamer/Platform/WindowsSystem.cs");
        AssertCallSites(@"\bNative\.OpenSCManagerW\(null, null,", "src/TelemetryTamer/Platform/WindowsSystem.cs", "src/TelemetryTamer/Platform/WindowsSystem.cs");
        AssertCallSites(@"\bNative\.EvtSubscribe\(", "src/TelemetryTamer/Platform/Watchers.cs");
        AssertCallSites(@"\bNative\.EvtSubscribe\(0,", "src/TelemetryTamer/Platform/Watchers.cs");
        AssertCallSites(@"\bconnect\(", "src/TelemetryTamer/Platform/TaskScheduler.cs");
        AssertCallSites(@"\bconnect\(service, default, default, default, default\)", "src/TelemetryTamer/Platform/TaskScheduler.cs");
        AssertCallSites(@"\bNative\.CoCreateInstance\(", "src/TelemetryTamer/Platform/TaskScheduler.cs");
        AssertCallSites(@"\bNative\.CoCreateInstance\(&clsid, 0, Native\.CLSCTX_INPROC_SERVER,", "src/TelemetryTamer/Platform/TaskScheduler.cs");
        AssertCallSites(@"\bNative\.LoadLibraryExW\(", "src/TelemetryTamer/UI/Dashboard.cs", "src/TelemetryTamer/UI/Theme.cs");
        AssertCallSites(@"\bNative\.LoadLibraryExW\(""(Msftedit|uxtheme)\.dll"", 0, 0x800", "src/TelemetryTamer/UI/Dashboard.cs", "src/TelemetryTamer/UI/Theme.cs");
    }

    [Fact]
    public void Open_Settings_only_opens_Windows_pages()
    {
        foreach (Check check in Catalog.All)
        {
            if (check.SettingsUri is not { } uri) continue;
            Assert.True(uri.StartsWith("ms-settings:", StringComparison.Ordinal) || uri.StartsWith("windowsdefender:", StringComparison.Ordinal),
                check.Id + " opens " + uri);
        }
    }

    private static void AssertCallSites(string pattern, params string[] expected)
    {
        var rx = new Regex(pattern);
        var found = new List<string>();
        foreach (string file in SourceFiles())
        {
            int count = rx.Matches(File.ReadAllText(file)).Count;
            for (int i = 0; i < count; i++) found.Add(Relative(file));
        }
        Assert.Equal(expected.OrderBy(f => f, StringComparer.Ordinal), found.OrderBy(f => f, StringComparer.Ordinal));
    }

    // ---- Build and release -----------------------------------------------------------------------

    [Fact]
    public void The_build_workflow_pins_every_action_and_grants_least_permissions()
    {
        string text = File.ReadAllText(Path.Combine(RepoRoot(), ".github", "workflows", "build.yml"));

        // Each action is pinned to a full commit, never to a tag or branch that can be moved.
        var uses = Regex.Matches(text, @"(?m)^\s*-?\s*uses:\s*(\S+)");
        Assert.NotEmpty(uses);
        foreach (System.Text.RegularExpressions.Match use in uses)
        {
            Assert.Matches(@"^[\w.-]+/[\w.-]+@[0-9a-f]{40}$", use.Groups[1].Value);
        }

        // Nothing by default, write access to repository contents in the release job only, and no
        // stored secrets.
        Assert.Matches(@"(?m)^permissions:\s*\{\}\s*$", text);
        var writes = Regex.Matches(text, @"(?m)^\s+contents:\s*write\s*$");
        Assert.Single(writes);
        int releaseJob = text.IndexOf("\n  release:", StringComparison.Ordinal);
        Assert.True(releaseJob > 0 && writes[0].Index > releaseJob, "contents: write belongs in the release job only.");
        Assert.DoesNotMatch(@"(?m)^\s+[\w-]+:\s*write\s*$", text.Remove(writes[0].Index, writes[0].Length));
        Assert.DoesNotContain("secrets.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_installer_uses_only_the_zlib_licensed_parts_of_NSIS_and_no_administrator_rights()
    {
        string script = File.ReadAllText(Path.Combine(RepoRoot(), "installer", "TelemetryTamer.nsi"));

        // NSIS's LZMA and bzip2 modules are under other licenses; zlib keeps the installer free of them.
        var compressors = Regex.Matches(script, @"(?im)^\s*SetCompressor\b(.*)$");
        Assert.Single(compressors);
        Assert.Equal("zlib", compressors[0].Groups[1].Value.Trim());

        Assert.Matches(@"(?m)^RequestExecutionLevel\s+user\s*$", script);
    }

    // ---- Every text file in the repository ------------------------------------------------------

    private static readonly string[] TextTypes =
        [".cs", ".csproj", ".props", ".targets", ".sln", ".manifest", ".md", ".ps1", ".json", ".xml", ".txt", ".gitignore", ".gitattributes", ".yml", ".yaml", ".nsi", ".svg", ""];

    private static List<string> RepositoryTextFiles()
    {
        List<string> files = Directory.EnumerateFiles(RepoRoot(), "*", SearchOption.AllDirectories)
            .Where(f => !IsBuildOutput(f) && TextTypes.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .ToList();
        Assert.True(files.Count > 30, "Found too few files; is the repository root right?");
        return files;
    }

    [Fact]
    public void No_file_contains_a_user_folder_path_or_an_email_address()
    {
        var userFolder = new Regex(@"(?i)\b[a-z]:\\users\\|/users/[a-z0-9]|/home/[a-z0-9]");
        var email = new Regex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}");
        foreach (string file in RepositoryTextFiles())
        {
            string text = File.ReadAllText(file);
            Assert.False(userFolder.IsMatch(text), Relative(file) + " contains a path inside a user folder.");
            Assert.False(email.IsMatch(text), Relative(file) + " contains an email address.");
        }
    }

    [Fact]
    public void Every_link_uses_https()
    {
        // The "Learn more" button opens these in the browser.
        foreach (Check check in Catalog.All)
        {
            if (check.DocUrl is { } url) Assert.StartsWith("https://", url, StringComparison.Ordinal);
        }

        // Any other link in the repository too. XML namespace names in the manifest look like web
        // addresses but are fixed identifiers that are never fetched; Windows requires them as they are.
        var plainLink = new Regex(@"(?i)\bhttp:/{2}[^\s""'<>)]*");
        var xmlNamespace = new Regex(@"(?i)\bxmlns(:\w+)?=""http:/{2}[^""]*""");
        foreach (string file in RepositoryTextFiles())
        {
            var found = plainLink.Match(xmlNamespace.Replace(File.ReadAllText(file), ""));
            Assert.False(found.Success, Relative(file) + " links to " + found.Value + "; use https.");
        }
    }
}
