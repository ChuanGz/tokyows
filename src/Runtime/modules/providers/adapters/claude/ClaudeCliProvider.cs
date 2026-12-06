using System.Buffers;
using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Sandbox.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Adapters.Claude;

internal sealed class ClaudeCliProvider(IProcessRunner processes, ISandbox sandbox) : IModelProvider
{
    public const string Executable = "claude";

    public string Name => "claude";

    public async Task<ModelResponse> InvokeAsync(ModelCall modelCall, CancellationToken cancellationToken)
    {
        var outcome = await processes.RunAsync(
            new ProcessSpec(Executable, BuildArguments(modelCall), modelCall.WorkingDirectory, modelCall.Timeout, modelCall.Prompt, sandbox.ScrubbedEnvironment()),
            cancellationToken);

        if (outcome.StartError is not null)
        {
            return Failure(modelCall, outcome.StartError, outcome.Duration);
        }

        if (outcome.TimedOut)
        {
            return Failure(modelCall, $"Claude did not finish within {modelCall.Timeout}.", outcome.Duration);
        }

        return Parse(modelCall, outcome.StandardOutput, outcome.StandardError, outcome.Duration);
    }

    public async Task<string?> CheckAsync(CancellationToken cancellationToken) =>
        ExecutableResolver.Resolve(Executable) is null ? "The Claude CLI ('claude') is not installed or not on PATH." : await Task.FromResult<string?>(null);

    internal static IReadOnlyList<string> BuildArguments(ModelCall modelCall)
    {
        var arguments = new List<string>
        {
            "-p",
            "--output-format", "json",
            "--effort", modelCall.Effort,
            "--no-session-persistence",
            "--strict-mcp-config",
            "--setting-sources", string.Empty,
            "--permission-mode", "dontAsk",
            "--json-schema", modelCall.OutputSchemaJson,
            "--allowedTools", string.Join(',', AllowedTools(modelCall.Access, modelCall.AllowedCommands)),
        };
        foreach (var directory in modelCall.AdditionalDirectories ?? [])
        {
            arguments.Add("--add-dir");
            arguments.Add(directory);
        }

        arguments.InsertRange(3, CliModel.Flag("--model", modelCall.Model));
        return arguments;
    }

    internal static IReadOnlyList<string> AllowedTools(AccessMode access, IReadOnlyList<string> allowedCommands)
    {
        var tools = new List<string> { "Read", "Glob", "Grep" };
        if (access == AccessMode.WorkspaceWrite)
        {
            tools.Add("Edit");
            tools.Add("Write");
        }

        if (access is AccessMode.WorkspaceWrite or AccessMode.WorkspaceRun)
        {
            foreach (var command in allowedCommands.Select(command => command.Trim()).Where(IsPlainCommand))
            {
                tools.Add($"Bash({command}:*)");
                tools.Add($"PowerShell({command}:*)");
            }
        }

        return tools;
    }

    internal static bool IsPlainCommand(string command) =>
        command.Length > 0 && command.AsSpan().IndexOfAny(ShellOperators) < 0 && !command.Contains("$(", StringComparison.Ordinal);

    private static readonly SearchValues<char> ShellOperators = SearchValues.Create("&|;`<>()\n\r");

    internal static ModelResponse Parse(ModelCall modelCall, string stdout, string stderr, TimeSpan duration)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(stdout);
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Failure(modelCall, $"Claude returned output that is not JSON. {Trim(stderr)}", duration);
        }

        var usage = ReadUsage(modelCall, root, duration);
        var denials = ReadDenials(root);
        if (root.TryGetProperty("is_error", out var isError) && isError.ValueKind == JsonValueKind.True)
        {
            var message = root.TryGetProperty("result", out var result) ? result.ToString() : "Claude reported an error.";
            return new ModelResponse(false, null, Trim(message), usage) { Denials = denials };
        }

        if (root.TryGetProperty("structured_output", out var structured) && structured.ValueKind == JsonValueKind.Object)
        {
            return new ModelResponse(true, structured.GetRawText(), null, usage) { Denials = denials };
        }

        if (root.TryGetProperty("result", out var text) && text.ValueKind == JsonValueKind.String && LooksLikeJson(text.GetString()))
        {
            return new ModelResponse(true, text.GetString(), null, usage) { Denials = denials };
        }

        return new ModelResponse(false, null, "Claude did not return structured output.", usage) { Denials = denials };
    }

    internal static IReadOnlyList<PermissionNeed> ReadDenials(JsonElement root)
    {
        if (!root.TryGetProperty("permission_denials", out var denials) || denials.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var needs = new List<PermissionNeed>();
        foreach (var denial in denials.EnumerateArray())
        {
            var tool = denial.TryGetProperty("tool_name", out var name) ? name.GetString() ?? string.Empty : string.Empty;
            var input = denial.TryGetProperty("tool_input", out var value) && value.ValueKind == JsonValueKind.Object ? value : default;
            var need = tool switch
            {
                "Bash" or "PowerShell" when Text(input, "command") is { } command => new PermissionNeed(PermissionKinds.Command, FirstLine(command), $"Claude was denied {tool}."),
                _ when (Text(input, "file_path") ?? Text(input, "notebook_path") ?? Text(input, "path")) is { } path && Path.IsPathFullyQualified(path) =>
                    new PermissionNeed(PermissionKinds.Directory, Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path, $"Claude was denied {tool} outside its folders."),
                _ => null,
            };
            if (need is not null && !needs.Contains(need))
            {
                needs.Add(need);
            }
        }

        return needs;
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;

    private static string FirstLine(string command)
    {
        var line = command.ReplaceLineEndings("\n").Split('\n', 2)[0].Trim();
        return line.Length > 200 ? line[..200] : line;
    }

    private static UsageRecord ReadUsage(ModelCall modelCall, JsonElement root, TimeSpan duration)
    {
        long? input = null, output = null, cacheRead = null, cacheWrite = null;
        if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
        {
            input = ReadLong(usage, "input_tokens");
            output = ReadLong(usage, "output_tokens");
            cacheRead = ReadLong(usage, "cache_read_input_tokens");
            cacheWrite = ReadLong(usage, "cache_creation_input_tokens");
        }

        decimal? cost = root.TryGetProperty("total_cost_usd", out var costElement) && costElement.TryGetDecimal(out var value) ? value : null;
        var provenance = input is null && output is null ? UsageProvenance.Unavailable : UsageProvenance.Reported;
        return new UsageRecord(modelCall.CallRef, "claude", modelCall.Model, modelCall.Effort, input, output, cacheRead, cacheWrite, (long)duration.TotalMilliseconds, cost, provenance);
    }

    private static long? ReadLong(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : null;

    private static bool LooksLikeJson(string? text) => text is not null && text.TrimStart().StartsWith('{');

    private static ModelResponse Failure(ModelCall modelCall, string error, TimeSpan duration) => new(
        false,
        null,
        error,
        new UsageRecord(modelCall.CallRef, "claude", modelCall.Model, modelCall.Effort, null, null, null, null, (long)duration.TotalMilliseconds, null, UsageProvenance.Unavailable));

    private static string Trim(string text) => text.Length > 2000 ? text[..2000] + "…" : text.Trim();
}
