using System.Collections.Concurrent;
using TokyoWS.Runtime.Modules.Metering.Contract;

namespace TokyoWS.Runtime.Modules.Metering.Domain;

internal sealed class Metering : IMetering
{
    private readonly ConcurrentDictionary<string, int> sequence = new(StringComparer.Ordinal);

    public string NextCallRef(string scopeId)
    {
        var next = sequence.AddOrUpdate(scopeId, 1, (_, current) => current + 1);
        return $"{scopeId}:call-{next}";
    }
}
