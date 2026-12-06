using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TokyoWS.Connectors.Bitbucket.Client;
using TokyoWS.Connectors.Confluence.Client;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.GitHub.Client;
using TokyoWS.Connectors.Jira.Client;
using TokyoWS.Connectors.Kernel;
using TokyoWS.Connectors.Webex.Client;
using TokyoWS.Connectors.WorkItems.Client;
using TokyoWS.Connectors.Workspace.Client;

namespace TokyoWS.Connectors.Host;

public static class ConnectorRegistration
{
    public static IServiceCollection AddTokyoConnectors(this IServiceCollection services, ConnectorsOptions options)
    {
        services.AddSingleton(options);
        services.AddHttpClient("tokyows-connectors", client => client.Timeout = TimeSpan.FromSeconds(30));

        services.AddSingleton(provider => new JiraConnector(Client(provider, "jira", options.Jira)));
        services.AddSingleton(provider => new ConfluenceConnector(Client(provider, "confluence", options.Confluence)));
        services.AddSingleton(provider => new BitbucketConnector(Client(provider, "bitbucket", options.Bitbucket)));
        services.AddSingleton(provider => new WebexConnector(Client(provider, "webex", options.Webex)));
        services.AddSingleton<LocalWorkItems>();
        services.TryAddSingleton<IGitHubTokenSource>(_ => new GitHubTokenSource(options.GitHub));
        services.AddSingleton(provider => new GitHubClient(
            options.GitHub, provider.GetRequiredService<IGitHubTokenSource>(), provider.GetRequiredService<IHttpClientFactory>().CreateClient("tokyows-connectors")));
        services.AddSingleton(provider => new GitHubConnector(provider.GetRequiredService<GitHubClient>()));
        services.AddSingleton<IGitHubIssueSync>(provider => new GitHubIssueSync(provider.GetRequiredService<GitHubClient>()));

        services.AddSingleton<IWorkItemSource>(provider => provider.GetRequiredService<JiraConnector>());
        services.AddSingleton<IWorkItemSource>(provider => provider.GetRequiredService<LocalWorkItems>());
        services.AddSingleton<IWorkItemSource>(provider => provider.GetRequiredService<GitHubConnector>());
        services.AddSingleton<IKnowledgeSource>(provider => provider.GetRequiredService<ConfluenceConnector>());
        services.AddSingleton<IKnowledgeSource>(provider => provider.GetRequiredService<JiraConnector>());
        services.AddSingleton<IKnowledgeSource>(provider => provider.GetRequiredService<LocalWorkItems>());
        services.AddSingleton<ISprintSource>(provider => provider.GetRequiredService<JiraConnector>());
        services.AddSingleton<ISprintSource>(provider => provider.GetRequiredService<LocalWorkItems>());
        services.AddSingleton<ISprintSource>(provider => provider.GetRequiredService<GitHubConnector>());
        services.AddSingleton<IRepositorySource>(provider => provider.GetRequiredService<BitbucketConnector>());
        services.AddSingleton<INotifier>(provider => provider.GetRequiredService<WebexConnector>());
        services.AddSingleton<IWorkspace, LocalWorkspace>();
        services.AddSingleton<IWorkspaceOpener, WorkspaceOpener>();
        services.AddSingleton<IConnectionProbe, ConnectionProbe>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    private static PlatformClient Client(IServiceProvider provider, string name, PlatformOptions platform) =>
        new(name, platform, provider.GetRequiredService<IHttpClientFactory>().CreateClient("tokyows-connectors"));
}
