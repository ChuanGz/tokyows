namespace TokyoWS.Api.Projects;

internal sealed class ProjectSession(BootState boot, IHostApplicationLifetime lifetime)
{
    private static readonly TimeSpan ReloadDelay = TimeSpan.FromMilliseconds(300);

    public BootState Boot { get; } = boot;

    public ProjectSnapshot? Project => Boot.Project;

    public bool ReloadRequested { get; private set; }

    public bool ChangesPending { get; private set; }

    public void MarkChanged() => ChangesPending = true;

    public void RequestReload()
    {
        ReloadRequested = true;
        _ = Task.Run(async () =>
        {
            await Task.Delay(ReloadDelay);
            lifetime.StopApplication();
        });
    }
}
