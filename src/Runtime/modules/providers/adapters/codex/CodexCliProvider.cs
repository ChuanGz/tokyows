using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Sandbox.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Adapters.Codex;

internal sealed class CodexCliProvider(IProcessRunner processes, ISandbox sandbox) : IModelProvider
{
    public const string Executable = "codex";

    public string Name => "codex";

    public async Task<ModelResponse> InvokeAsync(ModelCall modelCall, CancellationToken cancellationToken)
    {
        var scratch = Path.Combine(Path.GetTempPath(), "tokyows-codex", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        var schemaFile = Path.Combine(scratch, "schema.json");
        var lastMessageFile = Path.Combine(scratch, "last-message.json");
        await File.WriteAllTextAsync(schemaFile, modelCall.OutputSchemaJson, cancellationToken);

        try
        {
            var outcome = await processes.RunAsync(
                new ProcessSpec(Executable, BuildArguments(modelCall, schemaFile, lastMessageFile), modelCall.WorkingDirectory, modelCall.Timeout, modelCall.Prompt, sandbox.ScrubbedEnvironment()),
                cancellationToken);

            if (outcome.StartError is not null)
            {
                return Failure(modelCall, outcome.StartError, outcome.Duration, null);
            }

            var usage = ReadUsage(modelCall, outcome.StandardOutput, outcome.Duration);
            if (outcome.TimedOut)
            {
                return new ModelResponse(false, null, $"Codex did not finish within {modelCall.Timeout}.", usage);
            }

            var lastMessage = File.Exists(lastMessageFile) ? await File.ReadAllTextAsync(lastMessageFile, cancellationToken) : null;
            if (outcome.ExitCode != 0 || string.IsNullOrWhiteSpace(lastMessage))
            {
                return new ModelResponse(false, null, $"Codex exited with code {outcome.ExitCode}. {LastError(outcome.StandardOutput, outcome.StandardError)}", usage);
            }

            return new ModelResponse(true, lastMessage.Trim(), null, usage);
        }
        finally
        {
            TryDelete(scratch);
        }
    }

    public Task<string?> CheckAsync(CancellationToken cancellationToken) =>
        Task.FromResult(ExecutableResolver.Resolve(Executable) is null ? "The Codex CLI ('codex') is not installed or not on PATH." : null);

    internal static IReadOnlyList<string> BuildArguments(ModelCall modelCall, string schemaFile, string lastMessageFile) =>
        BuildArguments(modelCall, schemaFile, lastMessageFile, OperatingSystem.IsWindows());

    internal static IReadOnlyList<string> BuildArguments(ModelCall modelCall, string schemaFile, string lastMessageFile, bool windows) =>
[
    "exec",
        "--json",
        "--skip-git-repo-check",
        "--ephemeral",
        "--ignore-user-config",
        "-s", modelCall.Access == AccessMode.ReadOnly ? "read-only" : "workspace-write",
        .. windows ? new[] { "-c", "windows.sandbox=\"unelevated\"" } : [],
        .. CliModel.Flag("-m", modelCall.Model),
        "-c", $"model_reasoning_effort=\"{modelCall.Effort}\"",
        "-C", modelCall.WorkingDirectory,
        "--output-schema", schemaFile,
        "-o", lastMessageFile,
        .. (modelCall.AdditionalDirectories ?? []).SelectMany(directory => new[] { "--add-dir", directory }),
        "-",
    ];

    internal static UsageRecord ReadUsage(ModelCall modelCall, string jsonLines, TimeSpan duration)
    {
        long input = 0, output = 0, cached = 0;
        var found = false;
        foreach (var line in jsonLines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!line.StartsWith('{'))
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                if (root.TryGetProperty("type", out var type) && type.GetString() == "turn.completed" && root.TryGetProperty("usage", out var usage))
                {
                    found = true;
                    input += Read(usage, "input_tokens");
                    output += Read(usage, "output_tokens");
                    cached += Read(usage, "cached_input_tokens");
                }
            }
            catch (JsonException)
            {
            }
        }

        return found
            ? new UsageRecord(modelCall.CallRef, "codex", modelCall.Model, modelCall.Effort, input, output, cached, null, (long)duration.TotalMilliseconds, null, UsageProvenance.Reported)
            : new UsageRecord(modelCall.CallRef, "codex", modelCall.Model, modelCall.Effort, null, null, null, null, (long)duration.TotalMilliseconds, null, UsageProvenance.Unavailable);
    }

    private static long Read(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;

    private static string LastError(string stdout, string stderr)
    {
        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            if (line.Contains("\"error\"", StringComparison.Ordinal) || line.Contains("turn.failed", StringComparison.Ordinal))
            {
                return line.Length > 1000 ? line[..1000] : line;
            }
        }

        var trimmed = stderr.Trim();
        return trimmed.Length > 1000 ? trimmed[^1000..] : trimmed;
    }

    private static ModelResponse Failure(ModelCall modelCall, string error, TimeSpan duration, UsageRecord? usage) => new(
        false,
        null,
        error,
        usage ?? new UsageRecord(modelCall.CallRef, "codex", modelCall.Model, modelCall.Effort, null, null, null, null, (long)duration.TotalMilliseconds, null, UsageProvenance.Unavailable));

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
