using System.Text;
using System.Text.Json;
using TelemetryTamer.Core;

namespace TelemetryTamer.Tests;

public class JsonEditTests
{
    private static readonly string[] Telemetry = ["telemetry", "disable"];

    private static string? Set(string text, string[]? path = null, string literal = "true") =>
        JsonEdit.SetProperty(Encoding.UTF8.GetBytes(text), path ?? Telemetry, literal) is { } result ? Encoding.UTF8.GetString(result) : null;

    /// <summary>The default file exactly as WinGet creates it: line feeds only, no final newline.</summary>
    internal const string WinGetDefault =
        "{\n" +
        "    \"$schema\": \"https://aka.ms/winget-settings.schema.json\",\n" +
        "\n" +
        "    // For documentation on these settings, see: https://aka.ms/winget-settings\n" +
        "    // \"source\": {\n" +
        "    //    \"autoUpdateIntervalInMinutes\": 5\n" +
        "    // },\n" +
        "}";

    [Fact]
    public void WinGet_default_file_gets_one_new_line_and_nothing_else_changes()
    {
        string expected = WinGetDefault[..^1] + "    \"telemetry\": { \"disable\": true }\n}";
        Assert.Equal(expected, Set(WinGetDefault));
    }

    [Theory]
    // No comma after the last member yet: one is added right after its value.
    [InlineData("{\n  \"a\": 1\n}\n", "{\n  \"a\": 1,\n  \"telemetry\": { \"disable\": true }\n}\n")]
    // Windows line endings are kept.
    [InlineData("{\r\n    \"a\": 1\r\n}\r\n", "{\r\n    \"a\": 1,\r\n    \"telemetry\": { \"disable\": true }\r\n}\r\n")]
    // The comma goes before a trailing comment, not after it.
    [InlineData("{\n\t\"a\": 1 // one\n}", "{\n\t\"a\": 1, // one\n\t\"telemetry\": { \"disable\": true }\n}")]
    // A comma inside a comment is not a comma.
    [InlineData("{ \"a\": 1 /* , */ }", "{ \"a\": 1, /* , */ \"telemetry\": { \"disable\": true } }")]
    // An existing trailing comma is reused.
    [InlineData("{\n \"a\": 1, /* c */\n}", "{\n \"a\": 1, /* c */\n \"telemetry\": { \"disable\": true }\n}")]
    // Everything on one line.
    [InlineData("{ \"a\": 1 }", "{ \"a\": 1, \"telemetry\": { \"disable\": true } }")]
    [InlineData("{\"a\":1}", "{\"a\":1, \"telemetry\": { \"disable\": true } }")]
    [InlineData("{}", "{ \"telemetry\": { \"disable\": true } }")]
    [InlineData("{\n}", "{\n    \"telemetry\": { \"disable\": true }\n}")]
    // The parent exists: only the property is added, at the parent's depth.
    [InlineData("{ \"telemetry\": {} }", "{ \"telemetry\": { \"disable\": true } }")]
    [InlineData("{\n    \"telemetry\": {\n        \"x\": 1\n    }\n}", "{\n    \"telemetry\": {\n        \"x\": 1,\n        \"disable\": true\n    }\n}")]
    // The property exists: only its value changes, whatever it was.
    [InlineData("{ \"telemetry\": { \"disable\": false, \"x\": 1 } }", "{ \"telemetry\": { \"disable\": true, \"x\": 1 } }")]
    [InlineData("{ \"telemetry\": { \"disable\": \"no\" } } // end", "{ \"telemetry\": { \"disable\": true } } // end")]
    [InlineData("{ \"telemetry\": { \"disable\": [1, {\"a\": \"}\"}], \"x\": 1 } }", "{ \"telemetry\": { \"disable\": true, \"x\": 1 } }")]
    // A name written with an escape is still the same name.
    [InlineData("{ \"telemetr\\u0079\": { \"disable\": false } }", "{ \"telemetr\\u0079\": { \"disable\": true } }")]
    // Braces and slashes inside strings are not structure.
    [InlineData("{\n    \"url\": \"https://x/y\", // c\n    \"s\": \"}{\"\n}", "{\n    \"url\": \"https://x/y\", // c\n    \"s\": \"}{\",\n    \"telemetry\": { \"disable\": true }\n}")]
    public void Edits_are_surgical(string before, string expected)
    {
        Assert.Equal(expected, Set(before));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \r\n")]
    public void An_empty_file_becomes_a_minimal_one(string before)
    {
        Assert.Equal("{\r\n    \"telemetry\": { \"disable\": true }\r\n}\r\n", Set(before));
    }

    [Fact]
    public void A_byte_order_mark_is_kept()
    {
        byte[] file = [0xEF, 0xBB, 0xBF, .. "{}"u8];
        byte[] result = JsonEdit.SetProperty(file, Telemetry, "true")!;
        Assert.Equal<byte>([0xEF, 0xBB, 0xBF], result[..3]);
        Assert.Equal("{ \"telemetry\": { \"disable\": true } }", Encoding.UTF8.GetString(result[3..]));
        Assert.Equal("true", JsonEdit.GetLiteral(result, Telemetry));
    }

    [Theory]
    [InlineData("{ \"telemetry\": 5 }")]                                        // the parent is not an object
    [InlineData("{ \"telemetry\": [] }")]
    [InlineData("[1]")]                                                         // not an object at the root
    [InlineData("true")]
    [InlineData("{ \"a\": }")]                                                  // not valid JSON
    [InlineData("{ \"a\": 1 ")]
    [InlineData("{} x")]                                                        // something after the document
    [InlineData("{ \"telemetry\": {}, \"telemetry\": {} }")]                    // named twice: which one counts?
    [InlineData("{ \"telemetry\": { \"disable\": false, \"disable\": true } }")]
    [InlineData("{ \"a\": 1, \"a\": 2 }")]                                      // ambiguous elsewhere: leave it alone
    public void Files_that_are_not_as_expected_are_refused(string before)
    {
        Assert.Null(Set(before));
    }

    [Fact]
    public void Large_files_are_refused()
    {
        string big = "{ \"a\": \"" + new string('x', JsonEdit.MaxBytes) + "\" }";
        Assert.Null(Set(big));
    }

    [Fact]
    public void Setting_the_same_value_again_changes_nothing()
    {
        string once = Set(WinGetDefault)!;
        Assert.Equal(once, Set(once));
    }

    [Fact]
    public void Other_literals_and_single_level_paths_work()
    {
        Assert.Equal("{ \"telemetry.telemetryLevel\": \"off\" }", Set("{ \"telemetry.telemetryLevel\": \"all\" }", ["telemetry.telemetryLevel"], "\"off\""));
        Assert.Equal("{ \"a\": 1, \"b\": { \"c\": { \"d\": 0 } } }", Set("{ \"a\": 1 }", ["b", "c", "d"], "0"));
    }

    [Fact]
    public void Every_other_setting_survives_in_a_realistic_file()
    {
        const string before = """
            // user settings
            {
                "$schema": "https://aka.ms/winget-settings.schema.json",
                "source": { "autoUpdateIntervalInMinutes": 5 }, // refresh
                "visual": {
                    "progressBar": "rainbow", /* pretty */
                    "anonymizeDisplayedPaths": true
                },
                "installBehavior": { "preferences": { "scope": "user", "locale": [ "en-US", "fr-FR" ] } },
                "network": { "downloader": "wininet" }
            }
            """;
        string after = Set(before)!;

        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        using JsonDocument a = JsonDocument.Parse(before, options);
        using JsonDocument b = JsonDocument.Parse(after, options);
        foreach (JsonProperty p in a.RootElement.EnumerateObject())
        {
            Assert.Equal(p.Value.GetRawText(), b.RootElement.GetProperty(p.Name).GetRawText());
        }
        Assert.True(b.RootElement.GetProperty("telemetry").GetProperty("disable").GetBoolean());

        // Removing the one line we added gives back the original, apart from the comma it needed.
        string[] added = after.Split('\n').Except(before.Split('\n')).ToArray();
        Assert.Equal(2, added.Length);
        Assert.Contains(added, l => l.Contains("\"telemetry\": { \"disable\": true }"));
        Assert.Contains(added, l => l.Contains("\"network\": { \"downloader\": \"wininet\" },"));
    }

    [Fact]
    public void GetLiteral_returns_the_text_as_written()
    {
        Assert.Equal("false", JsonEdit.GetLiteral("{ \"telemetry\": { \"disable\": false } }"u8, Telemetry));
        Assert.Equal("\"no\"", JsonEdit.GetLiteral("{ \"telemetry\": { \"disable\": \"no\" } }"u8, Telemetry));
        Assert.Null(JsonEdit.GetLiteral("{ \"telemetry\": {} }"u8, Telemetry));
        Assert.Null(JsonEdit.GetLiteral("not json"u8, Telemetry));
        Assert.Null(JsonEdit.GetLiteral(""u8, Telemetry));
    }
}

/// <summary>The WinGet check end to end: plan, fix, undo, against an in-memory machine.</summary>
public class SettingsFileFixTests
{
    private const string File = @"%LOCALAPPDATA%\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\settings.json";
    private static readonly Check WinGet = Catalog.Find("apps.winget")!;

    private static (FakeSystem Sys, MemoryBackupStore Store, FixExecutor Executor) Machine(string? content)
    {
        var sys = new FakeSystem();
        sys.Paths.Add(@"%LOCALAPPDATA%\Microsoft\WindowsApps\winget.exe");
        if (content is not null) sys.File(File, content);
        var store = new MemoryBackupStore();
        return (sys, store, new FixExecutor(sys, sys, store, adminScope: false));
    }

    private static Verdict Verdict(FakeSystem sys) => Scanner.Evaluate(WinGet, sys, Tier.Max, new HashSet<string>()).Verdict;

    [Fact]
    public void Fix_edits_the_file_and_undo_restores_it_byte_for_byte()
    {
        var (sys, store, executor) = Machine(JsonEditTests.WinGetDefault);
        Assert.Equal(Core.Verdict.Exposed, Verdict(sys));

        FixPlan plan = FixPlanner.Plan(WinGet, sys);
        FixOp op = Assert.Single(plan.Ops);
        Assert.False(op.NeedsAdmin);
        Assert.False(plan.HasManualPart);

        Assert.True(executor.Apply(WinGet, plan.Ops).Success);
        Assert.Equal(Core.Verdict.Private, Verdict(sys));
        Assert.Contains("\"telemetry\": { \"disable\": true }", sys.Text(File));
        Assert.Empty(FixPlanner.Plan(WinGet, sys).Ops);
        Assert.Equal(["apps.winget"], store.CheckIds());

        FixOutcome undo = executor.Revert(WinGet);
        Assert.True(undo.Success);
        Assert.Equal(1, undo.Applied);
        Assert.Equal(JsonEditTests.WinGetDefault, sys.Text(File));
        Assert.Empty(store.CheckIds());
    }

    [Fact]
    public void A_missing_file_is_created_and_undo_removes_it_again()
    {
        var (sys, _, executor) = Machine(null);
        Assert.True(executor.Apply(WinGet, FixPlanner.Plan(WinGet, sys).Ops).Success);
        Assert.Equal(Core.Verdict.Private, Verdict(sys));

        Assert.True(executor.Revert(WinGet).Success);
        Assert.Null(sys.Text(File));
    }

    [Fact]
    public void Undo_keeps_edits_made_after_the_fix()
    {
        var (sys, _, executor) = Machine(JsonEditTests.WinGetDefault);
        executor.Apply(WinGet, FixPlanner.Plan(WinGet, sys).Ops);

        // The user adds a setting of their own afterwards.
        string edited = sys.Text(File)!.Replace("\"telemetry\"", "\"visual\": { \"progressBar\": \"rainbow\" },\n    \"telemetry\"");
        sys.File(File, edited);

        Assert.True(executor.Revert(WinGet).Success);
        string now = sys.Text(File)!;
        Assert.Contains("\"visual\": { \"progressBar\": \"rainbow\" }", now);
        Assert.Contains("\"telemetry\": { \"disable\": false }", now);
        Assert.Equal(Core.Verdict.Exposed, Verdict(sys));
    }

    [Fact]
    public void Undo_puts_back_the_earlier_value_when_there_was_one()
    {
        var (sys, _, executor) = Machine("{ \"telemetry\": { \"disable\": false } }");
        executor.Apply(WinGet, FixPlanner.Plan(WinGet, sys).Ops);
        sys.File(File, sys.Text(File) + "\n");   // touched since

        Assert.True(executor.Revert(WinGet).Success);
        Assert.Equal("{ \"telemetry\": { \"disable\": false } }\n", sys.Text(File));
    }

    [Fact]
    public void Undo_does_nothing_when_the_line_was_already_removed_or_the_file_is_gone()
    {
        var (sys, store, executor) = Machine(JsonEditTests.WinGetDefault);
        executor.Apply(WinGet, FixPlanner.Plan(WinGet, sys).Ops);
        sys.File(File, "{ \"other\": 1 }");
        Assert.True(executor.Revert(WinGet).Success);
        Assert.Equal("{ \"other\": 1 }", sys.Text(File));
        Assert.Empty(store.CheckIds());

        executor.Apply(WinGet, FixPlanner.Plan(WinGet, sys).Ops);
        sys.DeleteFile(File);
        Assert.True(executor.Revert(WinGet).Success);
        Assert.Null(sys.Text(File));
    }

    [Fact]
    public void A_file_that_cannot_be_edited_safely_gets_no_automatic_fix()
    {
        var (sys, _, executor) = Machine("{ \"telemetry\": 5 }");
        FixPlan plan = FixPlanner.Plan(WinGet, sys);
        Assert.Empty(plan.Ops);
        Assert.True(plan.HasManualPart);

        // Even if asked directly, the executor refuses and leaves the file alone.
        FixOutcome outcome = executor.Apply(WinGet, WinGet.PossibleFixes());
        Assert.False(outcome.Success);
        Assert.Equal("{ \"telemetry\": 5 }", sys.Text(File));
    }

    [Fact]
    public void A_private_file_needs_no_fix()
    {
        var (sys, _, _) = Machine("{ \"telemetry\": { \"disable\": true } }");
        Assert.Equal(Core.Verdict.Private, Verdict(sys));
        FixPlan plan = FixPlanner.Plan(WinGet, sys);
        Assert.Empty(plan.Ops);
        Assert.False(plan.HasManualPart);
    }

    [Fact]
    public void Unreadable_undo_data_is_reported_and_changes_nothing()
    {
        var (sys, store, executor) = Machine(JsonEditTests.WinGetDefault);
        string target = Assert.Single(WinGet.PossibleFixes()).TargetId;
        store.Plant("apps.winget", target, "garbage");

        FixOutcome outcome = executor.Revert(WinGet);
        Assert.False(outcome.Success);
        Assert.Equal(JsonEditTests.WinGetDefault, sys.Text(File));
    }

    [Fact]
    public void The_administrator_step_never_touches_settings_files()
    {
        var (sys, store, _) = Machine(JsonEditTests.WinGetDefault);
        var admin = new FixExecutor(sys, sys, store, adminScope: true);

        Assert.False(admin.Apply(WinGet, WinGet.PossibleFixes()).Success);
        Assert.Equal(JsonEditTests.WinGetDefault, sys.Text(File));
        Assert.Empty(admin.InScope(FixPlanner.Plan(WinGet, sys)));
    }
}
