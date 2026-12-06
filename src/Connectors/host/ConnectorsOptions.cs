namespace TokyoWS.Connectors.Host;

public sealed class ConnectorsOptions
{
    public required string RootDirectory { get; init; }

    public required string WorkspacesDirectory { get; init; }

    public IReadOnlyList<RepositoryOptions> Repositories { get; init; } = [];

    public string? LocalWorkItemsDirectory { get; init; }

    public PlatformOptions Jira { get; init; } = new();

    public PlatformOptions Confluence { get; init; } = new();

    public PlatformOptions Bitbucket { get; init; } = new();

    public PlatformOptions Webex { get; init; } = new();

    public GitHubOptions GitHub { get; init; } = new();
}

public sealed class RepositoryOptions
{
    public required string Key { get; init; }

    public required string LocalPath { get; init; }

    public bool DirectCheckout { get; init; }

    public string? DefaultBranch { get; init; }

    public IReadOnlyList<string> Members { get; init; } = [];

    public string? BitbucketProject { get; init; }

    public string? BitbucketSlug { get; init; }
}

public sealed class PlatformOptions
{
    public bool Enabled { get; init; }

    public string BaseUrl { get; init; } = string.Empty;

    public string TokenEnv { get; init; } = string.Empty;

    public IReadOnlyList<string> PermittedOperations { get; init; } = [];

    public IReadOnlyList<string> Spaces { get; init; } = [];

    public string? RoomId { get; init; }
}

public sealed class GitHubOptions
{
    public bool Enabled { get; init; }

    public string Owner { get; init; } = string.Empty;

    public string Repository { get; init; } = string.Empty;

    public string TokenEnv { get; init; } = string.Empty;

    public bool UseGhCli { get; init; } = true;

    public string ApiBaseUrl { get; init; } = "https://api.github.com";

    public IReadOnlyList<string> Labels { get; init; } = [];
}
