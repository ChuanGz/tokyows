using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Sandbox.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Adapters.Gemini;

internal sealed class GeminiCliProvider(IProcessRunner processes, ISandbox sandbox) : IModelProvider
{
    public const string Executable = "agy";

    private static readonly string[] Efforts = ["low", "medium", "high", "xhigh"];

    public string Name => "gemini";

    public async Task<ModelResponse> InvokeAsync(ModelCall modelCall, CancellationToken cancellationToken)
    {
        var model = ModelId(modelCall.Model, modelCall.Effort);
        var arguments = new List<string>(CliModel.Flag("--model", model))
        {
            "--input-format", "stream-json",
            "--output-format", "stream-json",
            "--json-schema", modelCall.OutputSchemaJson,
            "--disable-slash-commands",
            "--print=",
        };
        if (modelCall.Access != AccessMode.ReadOnly)
        {
            arguments.InsertRange(0, ["--mode", "accept-edits"]);
        }

        var input = JsonSerializer.Serialize(new { @event = "user", message = new { role = "user", content = modelCall.Prompt } }) + "\n";
        var outcome = await processes.RunAsync(
            new ProcessSpec(Executable, arguments, modelCall.WorkingDirectory, modelCall.Timeout, input, sandbox.ScrubbedEnvironment()),
            cancellationToken);

        return Parse(modelCall, model, outcome.StandardOutput, outcome.Succeeded ? null : outcome.StartError ?? (outcome.TimedOut ? "agy timed out." : outcome.StandardError.Trim()), outcome.Duration);
    }

    public Task<string?> CheckAsync(CancellationToken cancellationToken) =>
        Task.FromResult(ExecutableResolver.Resolve(Executable) is null ? "The Antigravity CLI ('agy') is not installed or not on PATH." : null);

    internal static string ModelId(string model, string? effort)
    {
        if (Efforts.Any(level => model.EndsWith("-" + level, StringComparison.OrdinalIgnoreCase)) || string.IsNullOrWhiteSpace(effort) || !model.StartsWith("gemini-4-", StringComparison.OrdinalIgnoreCase))
        {
            return model;
        }

        return $"{model}-{effort.Trim().ToLowerInvariant()}";
    }

    internal static ModelResponse Parse(ModelCall modelCall, string model, string stdout, string? processError, TimeSpan duration)
    {
        JsonElement? result = null;
        foreach (var line in stdout.Split('\n'))
        {
            if (!line.TrimStart().StartsWith('{'))
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(line);
                if (document.RootElement.TryGetProperty("event", out var kind) && kind.GetString() == "result" && document.RootElement.TryGetProperty("result", out var value))
                {
                    result = value.Clone();
                }
            }
            catch (JsonException)
            {
            }
        }

        var usage = Usage(modelCall, model, result, duration);
        if (result is not { } final)
        {
            return new ModelResponse(false, null, processError is { Length: > 0 } ? processError : "agy returned no result.", usage);
        }

        if (!final.TryGetProperty("status", out var status) || status.GetString() != "SUCCESS")
        {
            var error = final.TryGetProperty("error", out var message) ? message.GetString() : null;
            return new ModelResponse(false, null, $"agy failed: {error ?? processError ?? "unknown error"}", usage);
        }

        if (final.TryGetProperty("structured_output", out var structured) && structured.ValueKind == JsonValueKind.Object)
        {
            return new ModelResponse(true, structured.GetRawText(), null, usage);
        }

        var text = final.TryGetProperty("response", out var response) ? response.GetString() ?? string.Empty : string.Empty;
        var start = text.IndexOf('{', StringComparison.Ordinal);
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start
            ? new ModelResponse(true, text[start..(end + 1)], null, usage)
            : new ModelResponse(false, null, "agy did not return a JSON object.", usage);
    }

    private static UsageRecord Usage(ModelCall modelCall, string model, JsonElement? result, TimeSpan duration)
    {
        long? Tokens(string name) =>
            result is { } final && final.TryGetProperty("usage", out var usage) && usage.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : null;

        var input = Tokens("input_tokens");
        var output = Tokens("output_tokens");
        return new UsageRecord(
            modelCall.CallRef, "gemini", model, modelCall.Effort, input, output is null ? null : output + (Tokens("thinking_tokens") ?? 0), Tokens("cache_read_tokens"), null,
            (long)duration.TotalMilliseconds, null, input is null ? UsageProvenance.Unavailable : UsageProvenance.Reported);
    }
}
