using System.Globalization;
using System.Text;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Repositories.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Repositories.Domain;

internal sealed class RepositoryResolver(
    Database database,
    EngineOptions options,
    IConnectionProbe probe,
    IAgents agents,
    IRepositoryAdvisor advisor,
    TimeProvider clock) : IRepositoryResolver
{
    private const string Columns = "source, work_key, repository_key, origin, reason, updated_at";

    public async Task<RepositoryResolution> ResolveAsync(WorkItem item, string? requested, CancellationToken cancellationToken)
    {
        var source = item.Reference.Source;
        var key = item.Reference.Key;
        var repositories = probe.Describe().Where(connection => connection.Kind == ConnectionKind.Repository).ToList();
        string? Known(string? candidate) =>
            repositories.FirstOrDefault(repository => string.Equals(repository.Name, candidate, StringComparison.OrdinalIgnoreCase))?.Name;

        if (!string.IsNullOrWhiteSpace(requested))
        {
            var chosen = Known(requested.Trim());
            if (chosen is null)
            {
                return new RepositoryResolution(null, AssignmentOrigins.Operator, $"Repository '{requested}' is not configured.");
            }

            await RememberAsync(source, key, chosen, AssignmentOrigins.Operator, "Chosen by the operator.", cancellationToken);
            return new RepositoryResolution(chosen, AssignmentOrigins.Operator, "Chosen by the operator.");
        }

        await using (var session = await database.ReadAsync(cancellationToken))
        {
            var stored = await session.SingleAsync($"SELECT {Columns} FROM work_item_repositories WHERE source = @source AND work_key = @key", Map, new { source, key });
            if (stored is not null && Known(stored.RepositoryKey) is { } remembered)
            {
                return new RepositoryResolution(remembered, AssignmentOrigins.Remembered, stored.Reason);
            }
        }

        if (Known(options.RepositoryFor(source, key)) is { } configured)
        {
            return new RepositoryResolution(configured, AssignmentOrigins.Default, "The project's default repository for this source.");
        }

        if (repositories.Count == 1)
        {
            return new RepositoryResolution(repositories[0].Name, AssignmentOrigins.Only, "The project has one repository.");
        }

        if (repositories.Count == 0)
        {
            return new RepositoryResolution(null, AssignmentOrigins.Only, "The project has no repository. Add one in Settings.");
        }

        return await AskAgentAsync(item, repositories, cancellationToken);
    }

    public Task<IReadOnlyList<RepositoryAssignment>> ListAsync(DbSession session) =>
        session.QueryAsync($"SELECT {Columns} FROM work_item_repositories ORDER BY source, work_key", Map);

    public async Task<bool> ForgetAsync(DbSession session, string source, string workKey) =>
        await session.ExecuteAsync("DELETE FROM work_item_repositories WHERE source = @source AND work_key = @workKey", new { source, workKey }) > 0;

    private async Task<RepositoryResolution> AskAgentAsync(WorkItem item, IReadOnlyList<ConnectionInfo> repositories, CancellationToken cancellationToken)
    {
        AgentProfileSnapshot? analyst;
        await using (var session = await database.ReadAsync(cancellationToken))
        {
            analyst = (await agents.CurrentAsync(session)).FindByRole(RoleKeys.Analyst);
        }

        var request = new RepositoryChoiceRequest(
            item.Reference.Key,
            Describe(item),
            repositories.Select(repository => new RepositoryCandidate(repository.Name, repository.Location)).ToList(),
            analyst);
        var reply = await advisor.ChooseAsync(request, cancellationToken);
        if (reply.RepositoryKey is null)
        {
            return new RepositoryResolution(null, AssignmentOrigins.Agent, $"{reply.Error} Choose the repository when you start the run.");
        }

        var reason = string.IsNullOrWhiteSpace(reply.Reason) ? "Chosen by the Analyst." : reply.Reason;
        await RememberAsync(item.Reference.Source, item.Reference.Key, reply.RepositoryKey, AssignmentOrigins.Agent, reason, cancellationToken);
        return new RepositoryResolution(reply.RepositoryKey, AssignmentOrigins.Agent, reason);
    }

    private async Task RememberAsync(string source, string key, string repository, string origin, string reason, CancellationToken cancellationToken)
    {
        await using var session = await database.BeginAsync(cancellationToken);
        await session.ExecuteAsync(
            $"""
            INSERT INTO work_item_repositories ({Columns}) VALUES (@source, @key, @repository, @origin, @reason, @now)
            ON CONFLICT (source, work_key) DO UPDATE SET repository_key = excluded.repository_key, origin = excluded.origin, reason = excluded.reason, updated_at = excluded.updated_at
            """,
            new { source, key, repository, origin, reason, now = clock.GetUtcNow() });
        await session.CommitAsync();
    }

    private static string Describe(WorkItem item)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"{item.Reference.Key}: {item.Title}");
        foreach (var (name, value) in item.Fields)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{name}: {value}");
        }

        text.AppendLine();
        text.AppendLine(item.Description);
        return text.ToString();
    }

    private static RepositoryAssignment Map(Microsoft.Data.Sqlite.SqliteDataReader reader) =>
        new(reader.Required("source"), reader.Required("work_key"), reader.Required("repository_key"), reader.Required("origin"), reader.Required("reason"), reader.Time("updated_at"));
}
