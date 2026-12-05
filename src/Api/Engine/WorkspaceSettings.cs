using TokyoWS.Api.Engine.Defaults;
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
    DefaultFiles Defaults,
    IntegrationsSection Integrations,
    EngineOptions Engine,
    RuntimeOptions Runtime,
    ConnectorsOptions Connectors)
{
    private static readonly string[] EngineFeatures = ["Home", "Runs", "Flow", "Knowledge", "Team", "Skills", "Work", "Connect", "Growth", "Pool", "Office", "Settings"];

    public static WorkspaceSettings Load(IConfiguration configuration)
    {
        var data = Path.GetFullPath(configuration["Data:Directory"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TokyoWS"));
        var workspace = configuration.GetSection("Workspace");
        var demo = workspace.GetValue("Demo", false);
        var root = Path.GetFullPath(workspace["Root"] ?? Path.Combine(data, "workspace"));
        var defaults = WorkspaceDefaults.Resolve(root, workspace, demo);
        var engineEnabled = demo || EngineFeatures.Any(feature => WorkbenchFeatures.Enabled(configuration, feature));

        var repositories = workspace.GetSection("Repositories").GetChildren()
            .Select(section => Repository(section, root))
            .Concat(defaults.Repositories)
            .ToList();
        var integrations = new IntegrationsSection(
            Platform(configuration, "Jira"),
            Platform(configuration, "Confluence"),
            Platform(configuration, "Bitbucket"),
            Platform(configuration, "Webex"));
        var workItems = workspace.GetSection("WorkItems");
        var workItemRepository = workItems["Repository"] ?? defaults.WorkItemRepository;
        var standIn = configuration.GetSection("StandIn");

        var engine = new EngineOptions
        {
            DatabasePath = Path.Combine(data, "tokyows.db"),
            FlowFile = Full(root, workspace["Flow"]) ?? defaults.FlowFile,
            DomainRulesFile = Full(root, workspace["DomainRules"]),
            OperatorName = workspace["Operator:Name"] ?? string.Empty,
            OperatorRole = workspace["Operator:Role"] ?? "Operator",
            RepositoryBySource = workItemRepository is null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["local"] = workItemRepository },
            RepositoryByItem = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["local"] = workItems.GetSection("RepositoryByItem").GetChildren()
                    .Where(child => child.Value is not null)
                    .ToDictionary(child => child.Key, child => child.Value!, StringComparer.OrdinalIgnoreCase),
            },
            Workers = engineEnabled ? workspace.GetValue("Workers", 2) : 0,
            NotificationChannel = integrations.Webex.Enabled && !string.IsNullOrWhiteSpace(integrations.Webex.RoomId) ? integrations.Webex.RoomId : null,
            ReportsDirectory = Path.Combine(root, "reports"),
            OperatorToken = workspace["Operator:Token"],
            StandIn = standIn.GetValue("Enabled", false)
                ? new StandInOptions
                {
                    Provider = standIn["Provider"] ?? defaults.Provider,
                    Model = standIn["Model"] ?? defaults.Model,
                    Effort = standIn["Effort"] ?? "medium",
                    KnowledgeDirectory = Full(root, standIn["KnowledgeDirectory"]) ?? Path.Combine(root, "team-lead"),
                    Apply = standIn.GetValue("Apply", true),
                    AllowDecisionAutoApply = standIn.GetValue("AllowDecisionAutoApply", false),
                }
                : null,
        };

        var runtime = new RuntimeOptions
        {
            RootDirectory = root,
            TeamFile = Full(root, workspace["Team"]) ?? defaults.TeamFile,
            SkillsDirectory = Full(root, workspace["Skills"]) ?? defaults.SkillsDirectory,
            ScratchDirectory = Path.Combine(data, "scratch"),
            SandboxRoot = data,
            DirectCheckoutPaths = repositories.Where(repository => repository.DirectCheckout).Select(repository => Path.TrimEndingDirectorySeparator(repository.LocalPath)).ToArray(),
            UseScriptedProfiles = demo,
            CommandTimeout = TimeSpan.FromSeconds(configuration.GetValue("Sandbox:CommandTimeoutSeconds", 900)),
            AttemptTimeout = TimeSpan.FromMinutes(configuration.GetValue("Runtime:AttemptTimeoutMinutes", 40)),
            QuotaCommands = configuration.GetSection("Runtime:QuotaCommands").GetChildren()
                .ToDictionary(child => child.Key, child => (IReadOnlyList<string>)child.GetChildren().Select(part => part.Value ?? string.Empty).ToArray(), StringComparer.OrdinalIgnoreCase),
        };

        var connectors = new ConnectorsOptions
        {
            RootDirectory = root,
            WorkspacesDirectory = Path.Combine(data, "workspaces"),
            Repositories = repositories,
            LocalWorkItemsDirectory = Full(root, workItems["Directory"]) ?? defaults.WorkItemsDirectory,
            Jira = integrations.Jira,
            Confluence = integrations.Confluence,
            Bitbucket = integrations.Bitbucket,
            Webex = integrations.Webex,
        };

        return new WorkspaceSettings(root, workspace["Id"] ?? "tokyows", demo, engineEnabled, defaults, integrations, engine, runtime, connectors);
    }

    private static RepositoryOptions Repository(IConfigurationSection section, string root) => new()
    {
        Key = section["Key"] ?? throw new InvalidOperationException($"Workspace repository {section.Key} needs a Key."),
        LocalPath = Full(root, section["LocalPath"]) ?? throw new InvalidOperationException($"Workspace repository {section.Key} needs a LocalPath."),
        DirectCheckout = section.GetValue("DirectCheckout", false),
        Members = section.GetSection("Members").GetChildren().Select(child => child.Value ?? string.Empty).Where(value => value.Length > 0).ToArray(),
        BitbucketProject = section["BitbucketProject"],
        BitbucketSlug = section["BitbucketSlug"],
    };

    private static PlatformOptions Platform(IConfiguration configuration, string name)
    {
        var section = configuration.GetSection("Integrations:" + name);
        return new PlatformOptions
        {
            Enabled = section.GetValue("Enabled", false),
            BaseUrl = section["BaseUrl"] ?? string.Empty,
            TokenEnv = section["TokenEnv"] ?? string.Empty,
            PermittedOperations = Values(section.GetSection("PermittedOperations")),
            Spaces = Values(section.GetSection("Spaces")),
            RoomId = section["RoomId"],
        };
    }

    private static string[] Values(IConfigurationSection section) =>
        section.GetChildren().Select(child => child.Value ?? string.Empty).Where(value => value.Length > 0).ToArray();

    private static string? Full(string root, string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(Path.Combine(root, path));
}
