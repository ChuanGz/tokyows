using TokyoWS.Runtime.Contract;

namespace TokyoWS.Runtime.Modules.Metering.Contract;

public interface IQuotaReader
{
    Task<QuotaReading> ReadAsync(string provider, bool refresh, CancellationToken cancellationToken);
}
