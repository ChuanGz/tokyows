using TokyoWS.Runtime.Contract;

namespace TokyoWS.Runtime.Modules.Tools.Contract;

public interface IAnalysisTools
{
    bool Exists(string toolId);

    Task<EvidenceItem> RunAsync(string toolId, string workingDirectory, CancellationToken cancellationToken);
}

public interface IAnalysisRunner
{
    string ToolId { get; }

    Task<EvidenceItem> RunAsync(string workingDirectory, CancellationToken cancellationToken);
}
