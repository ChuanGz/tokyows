using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Runs.Contract;

namespace TokyoWS.Engine.Modules.Runs.Domain;

internal sealed class RunCommitter(IRuns runs, IWorkspace workspace) : IEventListener<RunStateChanged>
{
    public async Task HandleAsync(DbSession session, RunStateChanged engineEvent)
    {
        if (engineEvent.To != RunState.Done)
        {
            return;
        }

        var run = await runs.GetAsync(session, engineEvent.RunId);
        if (run?.WorkspacePath is null)
        {
            return;
        }

        var lease = new WorkspaceLease(run.Id, run.RepositoryKey, run.WorkspacePath, run.WorkspaceBase ?? string.Empty);
        var message = $"{run.WorkItem.Reference.Key}: {run.WorkItem.Title}";
        session.AfterCommit.Add(() => _ = workspace.CommitAsync(lease, message, CancellationToken.None));
    }
}
