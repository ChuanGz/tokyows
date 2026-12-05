using System.Collections.Concurrent;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Adapters.Scripted;

public sealed class ScriptedResponses
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> queues = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> last = new(StringComparer.OrdinalIgnoreCase);

    public void Enqueue(string key, string json) => queues.GetOrAdd(key, _ => new ConcurrentQueue<string>()).Enqueue(json);

    public void Load(IReadOnlyDictionary<string, IReadOnlyList<string>> script)
    {
        foreach (var (key, responses) in script)
        {
            foreach (var response in responses)
            {
                Enqueue(key, response);
            }
        }
    }

    internal string? Next(string key)
    {
        if (queues.TryGetValue(key, out var queue) && queue.TryDequeue(out var json))
        {
            last[key] = json;
            return json;
        }

        return last.TryGetValue(key, out var repeat) ? repeat : null;
    }
}

internal sealed class ScriptedProvider(ScriptedResponses responses) : IModelProvider
{
    public string Name => "scripted";

    public Task<ModelResponse> InvokeAsync(ModelCall modelCall, CancellationToken cancellationToken)
    {
        var json = responses.Next(modelCall.ScriptKey);
        var usage = new UsageRecord(modelCall.CallRef, Name, modelCall.Model, modelCall.Effort, 0, 0, null, null, 0, 0m, UsageProvenance.Reported);
        return Task.FromResult(json is null
            ? new ModelResponse(false, null, $"No scripted response for '{modelCall.ScriptKey}'.", usage)
            : new ModelResponse(true, json, null, usage));
    }

    public Task<string?> CheckAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}
