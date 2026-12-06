using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TokyoWS.Api.Engine.Defaults;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Modules.Providers.Adapters.Scripted;

namespace TokyoWS.Engine.Tests;

internal sealed class EngineHarness : IAsyncDisposable
{
    public const string Source = "test";

    private readonly ServiceProvider services;
    private int requests;

    private EngineHarness(string root, ServiceProvider services)
    {
        Root = root;
        this.services = services;
    }

    public string Root { get; }

    public IServiceProvider Services => services;

    public ScriptedResponses Script => services.GetRequiredService<ScriptedResponses>();

    public FakeNotifier Notifier => (FakeNotifier)services.GetRequiredService<INotifier>();

    public T Get<T>()
        where T : notnull => services.GetRequiredService<T>();

    public static async Task<EngineHarness> CreateAsync(string? notificationChannel = null, bool standIn = false)
    {
        var root = Path.Combine(Path.GetTempPath(), "tokyows-tests", Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "data");
        Directory.CreateDirectory(Path.Combine(data, "scratch"));
        var team = JsonNode.Parse(DefaultTeam.Template.Replace("{{provider}}", "scripted", StringComparison.Ordinal).Replace("{{model}}", "claude-sonnet-5-5", StringComparison.Ordinal))!;
        foreach (var agent in team["agents"]!.AsArray())
        {
            agent!["provider"] = "scripted";
            agent["tools"] = new JsonArray();
            agent["memory"] = new JsonArray();
        }

        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddTokyoRuntime(new RuntimeOptions
        {
            RootDirectory = root,
            TeamJson = team.ToJsonString(),
            Skills = DefaultSkills.All,
            ScratchDirectory = Path.Combine(data, "scratch"),
            SandboxRoot = data,
        });
        collection.AddSingleton<FakeWorkItems>();
        collection.AddSingleton<IWorkItemSource>(provider => provider.GetRequiredService<FakeWorkItems>());
        collection.AddSingleton<ISprintSource>(provider => provider.GetRequiredService<FakeWorkItems>());
        collection.AddSingleton<IWorkspace>(new FakeWorkspace(Path.Combine(data, "workspaces")));
        collection.AddSingleton<INotifier, FakeNotifier>();
        collection.AddSingleton<IConnectionProbe>(new FakeProbe());
        collection.AddTokyoEngine(new EngineOptions
        {
            DatabasePath = Path.Combine(data, "engine.db"),
            FlowJson = DefaultFlow.Json,
            OperatorName = "",
            OperatorRole = "Operator",
            RepositoryBySource = new Dictionary<string, string> { [Source] = "repo" },
            RepositoryByItem = new Dictionary<string, Dictionary<string, string>> { [Source] = new() { ["ROUTED-1"] = "web" } },
            Workers = 0,
            ErrorRetries = 2,
            AnalysisKnowledgeHits = 0,
            NotificationChannel = notificationChannel,
            StandIn = standIn ? new StandInOptions { Provider = "scripted", Model = "stand-in", Effort = "medium", KnowledgeDirectory = root } : null,
        });

        var provider = collection.BuildServiceProvider();
        await provider.MigrateTokyoEngineAsync();
        return new EngineHarness(root, provider);
    }

    public void Answer(string scriptKey, params string[] responses)
    {
        foreach (var response in responses)
        {
            Script.Enqueue(scriptKey, response);
        }
    }

    public async Task<string> StartAsync(string key = "DEMO-1")
    {
        var result = await Get<IControls>().StartRunAsync(new StartRunCommand(Source, key, NextRequestId()), CancellationToken.None);
        Assert.True(result.Succeeded, result.Message);
        return result.RunId!;
    }

    public async Task DrainAsync(int maxJobs = 200)
    {
        var processor = Get<JobProcessor>();
        for (var i = 0; i < maxJobs; i++)
        {
            if (!await processor.ProcessNextAsync(CancellationToken.None))
            {
                return;
            }
        }

        throw new InvalidOperationException($"More than {maxJobs} jobs: the run is probably looping.");
    }

    public async Task<T> ReadAsync<T>(Func<DbSession, Task<T>> read)
    {
        await using var session = await Get<Database>().ReadAsync();
        return await read(session);
    }

    public Task<RunRecord> RunAsync(string runId) => ReadAsync(async session => (await Get<IRuns>().GetAsync(session, runId))!);

    public async Task<ControlResult> ControlAsync(string runId, string action, string? targetId = null, string? choice = null, string? note = null, string? reworkTarget = null)
    {
        var run = await RunAsync(runId);
        return await Get<IControls>().ApplyAsync(runId, new RunControlCommand(action, run.Revision, NextRequestId(), targetId, choice, note, reworkTarget), CancellationToken.None);
    }

    public string NextRequestId() => $"req-{Interlocked.Increment(ref requests)}";

    public async ValueTask DisposeAsync()
    {
        await services.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

internal sealed class FakeWorkItems : IWorkItemSource, ISprintSource
{
    public static readonly Sprint Sprint = new(EngineHarness.Source, "s1", "Sprint 1", "active", new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero));

    public string Source => EngineHarness.Source;

    public Task<ConnectorResult<IReadOnlyList<Sprint>>> SprintsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(ConnectorResult.Ok<IReadOnlyList<Sprint>>([Sprint]));

    public Task<ConnectorResult<IReadOnlyList<SprintIssue>>> IssuesAsync(string sprintId, CancellationToken cancellationToken) =>
    Task.FromResult(sprintId == Sprint.Id
        ? ConnectorResult.Ok<IReadOnlyList<SprintIssue>>([
            new SprintIssue(new WorkReference(Source, "DEMO-1"), "Bulk discount", "To Do", "Mai", "Story", []),
                new SprintIssue(new WorkReference(Source, "DEMO-2"), "Discount report", "To Do", "Mai", "Story", ["DEMO-1"]),
                new SprintIssue(new WorkReference(Source, "DEMO-3"), "Discount audit", "To Do", null, "Task", []),
        ])
        : ConnectorResult.Fail<IReadOnlyList<SprintIssue>>(Source, ConnectorErrorKind.NotFound, "No such sprint."));

    public Task<ConnectorResult<WorkItem>> GetAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult(key == "MISSING"
            ? ConnectorResult.Fail<WorkItem>(Source, ConnectorErrorKind.NotFound, "No such item.")
            : ConnectorResult.Ok<WorkItem>(new WorkItem(new WorkReference(Source, key), "Bulk discount", "Orders of 10+ units get 5 % off.", null, new Dictionary<string, string>(), [])));
}

internal sealed class FakeWorkspace(string root) : IWorkspace
{
    public Task<ConnectorResult<WorkspaceLease>> PrepareAsync(string runId, string repositoryKey, string? workKey, CancellationToken cancellationToken)
    {
        var path = Path.Combine(root, runId, repositoryKey);
        Directory.CreateDirectory(path);
        return Task.FromResult(ConnectorResult.Ok<WorkspaceLease>(new WorkspaceLease(runId, repositoryKey, path, "base")));
    }

    public Task<ConnectorResult<string>> GetChangesAsync(WorkspaceLease lease, CancellationToken cancellationToken) =>
        Task.FromResult(ConnectorResult.Ok<string>("diff --git a/Price.cs b/Price.cs\n+discount"));

    public List<string> Snapshots { get; } = [];

    public string? ChangesSinceSnapshot { get; set; }

    public Task<ConnectorResult<string>> SnapshotAsync(WorkspaceLease lease, string name, CancellationToken cancellationToken)
    {
        Snapshots.Add(name);
        return Task.FromResult(ConnectorResult.Ok<string>($"snap-{Snapshots.Count}"));
    }

    public Task<ConnectorResult<string>> GetChangesSinceAsync(WorkspaceLease lease, string revision, CancellationToken cancellationToken) =>
        Task.FromResult(ConnectorResult.Ok<string>(ChangesSinceSnapshot ?? string.Empty));

    public List<(WorkspaceLease Lease, string Message)> Commits { get; } = [];

    public Task<ConnectorResult<string?>> CommitAsync(WorkspaceLease lease, string message, CancellationToken cancellationToken)
    {
        Commits.Add((lease, message));
        return Task.FromResult(ConnectorResult.Ok<string?>("commit"));
    }
}

internal sealed class FakeNotifier : INotifier
{
    public List<Notification> Sent { get; } = [];

    public Task<ConnectorResult<DeliveryReceipt>> SendAsync(Notification notification, CancellationToken cancellationToken)
    {
        Sent.Add(notification);
        return Task.FromResult(ConnectorResult.Ok<DeliveryReceipt>(new DeliveryReceipt(notification.Channel, $"msg-{Sent.Count}", DateTimeOffset.UtcNow)));
    }
}

internal sealed class FakeProbe : IConnectionProbe
{
    public static readonly string Secret = Guid.NewGuid().ToString("N");

    public IReadOnlyList<ConnectionInfo> Describe() =>
    [
        new("repo", ConnectionKind.Repository, true, "/src/repo", [], null, false, ["read"]),
        new("web", ConnectionKind.Repository, true, "/src/web", [], null, false, ["read"]),
    ];

    public Task<ProbeResult> ProbeAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(new ProbeResult(name, ProbeStatus.Ok, "fake", DateTimeOffset.UnixEpoch));

    public bool ContainsSecret(string text) => text.Contains(Secret, StringComparison.Ordinal);

    public string Redact(string text) => text.Replace(Secret, "[redacted]", StringComparison.Ordinal);
}
