using System.Globalization;
using System.Text;
using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;

namespace TokyoWS.Runtime.Modules.Repositories.Domain;

internal sealed class RepositoryAdvisor(RuntimeOptions options, IProfiles profiles, IModelGateway models, IMetering metering) : IRepositoryAdvisor
{
    public const string ScriptKey = $"{RoleKeys.Analyst}/repository";
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    private const string Schema = """
        {"type":"object","additionalProperties":false,
         "required":["repository","reason"],
         "properties":{
           "repository":{"type":["string","null"]},
           "reason":{"type":"string"}}}
        """;

    public async Task<RepositoryChoiceReply> ChooseAsync(RepositoryChoiceRequest request, CancellationToken cancellationToken)
    {
        var profile = profiles.Resolve(request.Agent, RoleKeys.Analyst);
        if (profile is null)
        {
            return new RepositoryChoiceReply(null, string.Empty, "No Analyst Agent is configured to choose a repository.", []);
        }

        var scope = $"repository:{request.WorkKey}";
        var scratch = Path.Combine(options.ScratchDirectory, string.Concat(scope.Select(character => char.IsLetterOrDigit(character) || character is '-' ? character : '_')));
        Directory.CreateDirectory(scratch);
        var response = await models.InvokeAsync(
            new ModelCall(metering.NextCallRef(scope), profile.Provider, profile.Model, profile.Effort, Prompt(request), Schema, scratch, AccessMode.ReadOnly, [], Timeout, ScriptKey),
            cancellationToken);
        if (!response.Succeeded || response.StructuredJson is null)
        {
            return new RepositoryChoiceReply(null, string.Empty, $"The Analyst could not choose a repository: {response.Error}", [response.Usage]);
        }

        try
        {
            var output = JsonSerializer.Deserialize<Output>(response.StructuredJson, RuntimeJson.Options);
            var key = request.Candidates.FirstOrDefault(candidate => string.Equals(candidate.Key, output?.Repository?.Trim(), StringComparison.OrdinalIgnoreCase))?.Key;
            var reason = output?.Reason?.Trim() ?? string.Empty;
            return key is null
                ? new RepositoryChoiceReply(null, reason, $"The Analyst did not pick one of the configured repositories ({output?.Repository ?? "none"}).", [response.Usage])
                : new RepositoryChoiceReply(key, reason, null, [response.Usage]);
        }
        catch (JsonException exception)
        {
            return new RepositoryChoiceReply(null, string.Empty, $"The repository choice did not follow the schema: {exception.Message}", [response.Usage]);
        }
    }

    internal static string Prompt(RepositoryChoiceRequest request)
    {
        var text = new StringBuilder();
        text.AppendLine("You decide in which repository of this project a work item must be implemented.");
        text.AppendLine("Compare the work item with what each repository contains. Pick exactly one repository key: the one where most of the change belongs.");
        text.AppendLine("Return null only when none of the repositories can hold the change. Do not change any file and do not run commands.");
        text.AppendLine();
        text.AppendLine("# Repositories");
        foreach (var candidate in request.Candidates)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"## {candidate.Key}");
            text.AppendLine(RepositoryProfiler.Describe(candidate.Path).Trim());
            text.AppendLine();
        }

        text.AppendLine("# Work item");
        text.AppendLine(request.WorkItem.Trim());
        text.AppendLine();
        text.AppendLine("""Reply with {"repository": "<key>", "reason": "<one or two sentences naming the evidence>"}.""");
        return text.ToString();
    }

    private sealed record Output(string? Repository, string? Reason);
}
