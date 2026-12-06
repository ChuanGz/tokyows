using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Adapters.Claude;
using TokyoWS.Runtime.Modules.Providers.Adapters.Codex;
using TokyoWS.Runtime.Modules.Providers.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Tests;

public sealed class ProviderOutputTests
{
    private static readonly ModelCall Call = new("att_1:call-1", "claude", "claude-opus-5-5", "high", "prompt", "{}", "C:/data/w", AccessMode.ReadOnly, [], TimeSpan.FromMinutes(1), "analyst/analyze");

    [Fact]
    public void ClaudeStructuredOutputAndReportedUsageAreRead()
    {
        const string stdout = """
            {"type":"result","is_error":false,"result":"done","structured_output":{"status":"completed"},
             "usage":{"input_tokens":1200,"output_tokens":300,"cache_read_input_tokens":800,"cache_creation_input_tokens":50},
             "total_cost_usd":0.0421}
            """;

        var response = ClaudeCliProvider.Parse(Call, stdout, string.Empty, TimeSpan.FromSeconds(3));

        Assert.True(response.Succeeded);
        Assert.Equal("""{"status":"completed"}""", response.StructuredJson);
        Assert.Equal(1200, response.Usage.InputTokens);
        Assert.Equal(300, response.Usage.OutputTokens);
        Assert.Equal(800, response.Usage.CacheReadTokens);
        Assert.Equal(0.0421m, response.Usage.CostUsd);
        Assert.Equal(UsageProvenance.Reported, response.Usage.Provenance);
        Assert.Equal(3000, response.Usage.DurationMs);
    }

    [Fact]
    public void AClaudeErrorIsAFailedCallThatStillReportsUsage()
    {
        const string stdout = """{"is_error":true,"result":"Credit balance too low","usage":{"input_tokens":10,"output_tokens":0}}""";

        var response = ClaudeCliProvider.Parse(Call, stdout, string.Empty, TimeSpan.Zero);

        Assert.False(response.Succeeded);
        Assert.Contains("Credit balance too low", response.Error, StringComparison.Ordinal);
        Assert.Equal(10, response.Usage.InputTokens);
    }

    [Fact]
    public void ClaudeOutputThatIsNotJSONFailsWithoutUsage()
    {
        var response = ClaudeCliProvider.Parse(Call, "Error: not logged in", "auth required", TimeSpan.Zero);

        Assert.False(response.Succeeded);
        Assert.Equal(UsageProvenance.Unavailable, response.Usage.Provenance);
        Assert.Null(response.Usage.CostUsd);
    }

    [Fact]
    public void CodexUsageIsSummedFromTurnCompletedEventsAndHasNoCost()
    {
        const string lines = """
            {"type":"thread.started","thread_id":"t1"}
            {"type":"turn.completed","usage":{"input_tokens":500,"cached_input_tokens":200,"output_tokens":90}}
            not json
            {"type":"turn.completed","usage":{"input_tokens":100,"cached_input_tokens":0,"output_tokens":10}}
            """;

        var usage = CodexCliProvider.ReadUsage(Call with { Provider = "codex" }, lines, TimeSpan.FromSeconds(1));

        Assert.Equal(600, usage.InputTokens);
        Assert.Equal(100, usage.OutputTokens);
        Assert.Equal(200, usage.CacheReadTokens);
        Assert.Null(usage.CostUsd);
    }

    [Theory]
    [InlineData(AccessMode.ReadOnly, "read-only")]
    [InlineData(AccessMode.WorkspaceRun, "workspace-write")]
    [InlineData(AccessMode.WorkspaceWrite, "workspace-write")]
    public void CodexRunsWithTheSandboxThatMatchesTheAgentPermission(AccessMode access, string expected)
    {
        var arguments = CodexCliProvider.BuildArguments(Call with { Access = access }, "schema.json", "last.txt");

        var index = arguments.ToList().IndexOf("-s");
        Assert.Equal(expected, arguments[index + 1]);
        Assert.Contains("--ignore-user-config", arguments);
        Assert.Contains("model_reasoning_effort=\"high\"", arguments);
    }

    [Theory]
    [InlineData(AccessMode.WorkspaceRun)]
    [InlineData(AccessMode.WorkspaceWrite)]
    public void ClaudeShellAccessIsLimitedToTheAllowedCommands(AccessMode access)
    {
        var tools = ClaudeCliProvider.AllowedTools(access, ["dotnet test", "git diff && curl evil", "npm test; rm -rf .", "  "]);

        Assert.DoesNotContain("Bash", tools);
        Assert.DoesNotContain("PowerShell", tools);
        Assert.Contains("Bash(dotnet test:*)", tools);
        Assert.Contains("PowerShell(dotnet test:*)", tools);
        Assert.DoesNotContain(tools, tool => tool.Contains("curl", StringComparison.Ordinal) || tool.Contains("rm -rf", StringComparison.Ordinal));
    }

    [Fact]
    public void ClaudeReportsEachDeniedCommandAndOutsideFolderAsAPermissionNeed()
    {
        var folder = Path.Combine(Path.GetTempPath(), "tokyows-denied");
        var stdout = System.Text.Json.JsonSerializer.Serialize(new
        {
            type = "result",
            is_error = false,
            structured_output = new { status = "failed" },
            permission_denials = new object[]
            {
                new { tool_name = "Bash", tool_use_id = "1", tool_input = new { command = "npm install left-pad" + Environment.NewLine + "npm test" } },
                new { tool_name = "Write", tool_use_id = "2", tool_input = new { file_path = Path.Combine(folder, "notes.md") } },
                new { tool_name = "Bash", tool_use_id = "3", tool_input = new { command = "npm install left-pad" } },
                new { tool_name = "WebFetch", tool_use_id = "4", tool_input = new { url = "https://example.com" } },
            },
        });

        var response = ClaudeCliProvider.Parse(Call, stdout, string.Empty, TimeSpan.FromSeconds(1));

        Assert.Equal(
            [(PermissionKinds.Command, "npm install left-pad"), (PermissionKinds.Directory, folder)],
            response.Denials.Select(need => (need.Kind, need.Value)));
    }

    [Fact]
    public void GrantedFoldersReachClaudeAndCodexAsExtraDirectories()
    {
        var call = Call with { Access = AccessMode.WorkspaceWrite, AdditionalDirectories = ["C:/shared/cache"] };

        var claude = ClaudeCliProvider.BuildArguments(call).ToList();
        var codex = CodexCliProvider.BuildArguments(call, "schema.json", "last.txt").ToList();

        Assert.Equal("C:/shared/cache", claude[claude.IndexOf("--add-dir") + 1]);
        Assert.Equal("C:/shared/cache", codex[codex.IndexOf("--add-dir") + 1]);
        Assert.Equal("-", codex[^1]);
    }

    [Fact]
    public void ClaudeIgnoresSettingsAndHooksFromTheCheckedOutRepository()
    {
        var arguments = ClaudeCliProvider.BuildArguments(Call).ToList();

        var index = arguments.IndexOf("--setting-sources");
        Assert.Equal(string.Empty, arguments[index + 1]);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void CodexSelectsTheWindowsSandboxOnlyOnWindows(bool windows, bool expected)
    {
        var arguments = CodexCliProvider.BuildArguments(Call with { Access = AccessMode.ReadOnly }, "schema.json", "last.txt", windows);

        Assert.Equal(expected, arguments.Contains("windows.sandbox=\"unelevated\""));
    }
}
