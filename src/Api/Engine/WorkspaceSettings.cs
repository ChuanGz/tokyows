using System.Text.Json;
using TokyoWS.Api.Engine.Defaults;
using TokyoWS.Api.Projects;
using TokyoWS.Connectors.Host;
using TokyoWS.Engine.Infra;
using TokyoWS.Runtime.Host;

namespace TokyoWS.Api.Engine;

internal sealed record IntegrationsSection(PlatformOptions Jira, PlatformOptions Confluence, PlatformOptions Bitbucket, PlatformOptions Webex);

internal sealed record WorkspaceSettings(
    string Root,
    string WorkspaceId,
    bool Demo,
    bool EngineEnabled,
    string RuntimeRoot,
    IntegrationsSection Integrations,
    EngineOptions Engine,
    RuntimeOptions Runtime,
    ConnectorsOptions Connectors)
{
    public static readonly IReadOnlyList<string> EngineFeatures = ["Home", "Runs", "Flow", "Knowledge", "Team", "Skills", "Work", "Connect", "Growth", "Pool", "Office", "Settings"];

    public string TeamLeadDirectory => Path.Combine(RuntimeRoot, TeamLeadMemory.Folder);

    public static WorkspaceSettings Load(IConfiguration configuration, BootState boot)
    {
        var project = boot.Project;
        var key = project?.Project.Key ?? "SETUP";
        var root = project?.Project.Root ?? boot.DataDirectory;
        var runtimeRoot = boot.Demo ? Path.Combine(root, "runtime") : ProjectLayout.RuntimeRoot(key);
        var engineEnabled = project is not null && EngineFeatures.Any(feature => WorkbenchFeatures.Enabled(configuration, feature, projectOpen: true));
        var (provider, model) = boot.Demo ? ("scripted", "goal-tracker-demo") : WorkspaceDefaults.Detect();
        var repositories = (project?.Repositories ?? [])
            .Select(repository => new RepositoryOptions { Key = repository.Key, LocalPath = repository.Path, DirectCheckout = repository.Direct, DefaultBranch = repository.DefaultBranch })
            .ToList();
        var integrations = new IntegrationsSection(
            Platform(project, WorkItemSettings.Jira),
            Platform(project, "confluence"),
            Platform(project, "bitbucket"),
            Platform(project, "webex"));
        var workspace = configuration.GetSection("Workspace");
        var standIn = configuration.GetSection("StandIn");
        var workItems = project?.WorkItems;
        var teamLead = Path.Combine(runtimeRoot, TeamLeadMemory.Folder);

        var engine = new EngineOptions
        {
            DatabasePath = project?.Layout.Database ?? Path.Combine(runtimeRoot, "setup.db"),
            FlowJson = DefaultFlow.Json,
            OperatorName = workspace["Operator:Name"] ?? string.Empty,
            OperatorRole = workspace["Operator:Role"] ?? "Operator",
            RepositoryBySource = workItems?.Repository is { } repository
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [workItems.Provider] = repository }
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            Workers = engineEnabled ? workspace.GetValue("Workers", 2) : 0,
            NotificationChannel = integrations.Webex.Enabled && !string.IsNullOrWhiteSpace(integrations.Webex.RoomId) ? integrations.Webex.RoomId : null,
            OperatorToken = workspace["Operator:Token"],
            StandIn = standIn.GetValue("Enabled", false)
                ? new StandInOptions
                {
                    Provider = standIn["Provider"] ?? provider,
                    Model = standIn["Model"] ?? model,
                    Effort = standIn["Effort"] ?? "medium",
                    KnowledgeDirectory = teamLead,
                    Apply = standIn.GetValue("Apply", true),
                    AllowDecisionAutoApply = standIn.GetValue("AllowDecisionAutoApply", false),
                }
                : null,
        };

        var runtime = new RuntimeOptions
        {
            RootDirectory = runtimeRoot,
            TeamJson = WorkspaceDefaults.Team(provider, model),
            Skills = DefaultSkills.All,
            ScratchDirectory = Path.Combine(runtimeRoot, "scratch"),
            SandboxRoot = runtimeRoot,
            DirectCheckoutPaths = repositories.Where(item => item.DirectCheckout).Select(item => Path.TrimEndingDirectorySeparator(Path.GetFullPath(item.LocalPath))).ToArray(),
            UseScriptedProfiles = boot.Demo,
            CommandTimeout = TimeSpan.FromSeconds(configuration.GetValue("Sandbox:CommandTimeoutSeconds", 900)),
            AttemptTimeout = TimeSpan.FromMinutes(configuration.GetValue("Runtime:AttemptTimeoutMinutes", 40)),
            QuotaCommands = configuration.GetSection("Runtime:QuotaCommands").GetChildren()
                .ToDictionary(child => child.Key, child => (IReadOnlyList<string>)child.GetChildren().Select(part => part.Value ?? string.Empty).ToArray(), StringComparer.OrdinalIgnoreCase),
        };

        var connectors = new ConnectorsOptions
        {
            RootDirectory = root,
            WorkspacesDirectory = Path.Combine(runtimeRoot, "workspaces"),
            Repositories = repositories,
            LocalWorkItemsDirectory = workItems is { Provider: WorkItemSettings.Files } ? workItems.Directory : null,
            Jira = integrations.Jira,
            Confluence = integrations.Confluence,
            Bitbucket = integrations.Bitbucket,
            Webex = integrations.Webex,
            GitHub = GitHub(project),
        };

        return new WorkspaceSettings(root, key, boot.Demo, engineEnabled, runtimeRoot, integrations, engine, runtime, connectors);
    }

    private static PlatformOptions Platform(ProjectSnapshot? project, string name)
    {
        if (project?.Integrations.GetValueOrDefault(name) is not { } integration)
        {
            return new PlatformOptions();
        }

        var settings = integration.Settings;
        return new PlatformOptions
        {
            Enabled = integration.Enabled,
            BaseUrl = Text(settings, "baseUrl") ?? string.Empty,
            TokenEnv = Text(settings, "tokenEnv") ?? string.Empty,
            PermittedOperations = Values(settings, "permittedOperations"),
            Spaces = Values(settings, "spaces"),
            RoomId = Text(settings, "roomId"),
        };
    }

    private static GitHubOptions GitHub(ProjectSnapshot? project)
    {
        if (project?.Integrations.GetValueOrDefault(WorkItemSettings.GitHub) is not { } integration)
        {
            return new GitHubOptions();
        }

        var settings = integration.Settings;
        return new GitHubOptions
        {
            Enabled = integration.Enabled,
            Owner = Text(settings, "owner") ?? string.Empty,
            Repository = Text(settings, "repository") ?? string.Empty,
            TokenEnv = Text(settings, "tokenEnv") ?? string.Empty,
            UseGhCli = !(settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("useGhCli", out var gh) && gh.ValueKind == JsonValueKind.False),
            ApiBaseUrl = Text(settings, "apiBaseUrl") ?? "https://api.github.com",
            Labels = Values(settings, "labels"),
        };
    }

    internal static string? Text(JsonElement settings, string name) =>
        settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;

    internal static string[] Values(JsonElement settings, string name) =>
        settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!.Trim()).Where(item => item.Length > 0).ToArray()
            : [];
}
