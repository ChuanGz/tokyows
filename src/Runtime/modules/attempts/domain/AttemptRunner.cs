using System.Text.Json;
using Microsoft.Extensions.Logging;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Prompts.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Sandbox.Contract;
using TokyoWS.Runtime.Modules.Skills.Contract;
using TokyoWS.Runtime.Modules.Tools.Contract;

namespace TokyoWS.Runtime.Modules.Attempts.Domain;

internal sealed partial class AttemptRunner(
    RuntimeOptions options,
    IProfiles profiles,
    ISkillLibrary skills,
    IPromptBuilder prompts,
    IModelGateway models,
    IAnalysisTools tools,
    ISandbox sandbox,
    IMetering metering,
    ILogger<AttemptRunner> logger) : IAttemptRunner
{
    public async Task<AttemptResult> RunAsync(AttemptRequest request, CancellationToken cancellationToken)
    {
        var profile = profiles.Resolve(request.Agent, request.RoleKey);
        if (profile is null)
        {
            return AttemptResult.Error($"No Agent is configured for the role '{request.RoleKey}'.");
        }

        var workingDirectory = ResolveWorkingDirectory(request.WorkspacePath, request.AttemptId);
        if (workingDirectory is null)
        {
            return AttemptResult.Error($"The working copy '{request.WorkspacePath}' is outside the sandbox root.");
        }

        var prompt = prompts.ForAttempt(profile, skills.Resolve(profile.RoleKey, request.Skills, profile.Skills), request);
        var access = request.WorkspacePath is null ? AccessMode.ReadOnly : profile.Permissions.Mode;
        var call = new ModelCall(
            metering.NextCallRef(request.AttemptId),
            profile.Provider,
            profile.Model,
            profile.Effort,
            prompt.Prompt,
            prompt.OutputSchemaJson,
            workingDirectory,
            access,
            profile.Permissions.AllowedCommands,
            options.AttemptTimeout,
            $"{profile.RoleKey}/{request.StageKey}",
            request.WorkspacePath is null ? null : request.GrantedDirectories);

        LogAttempt(logger, request.AttemptId, profile.Label, request.StageKey, profile.Provider, profile.Model);
        var response = await models.InvokeAsync(call, cancellationToken);
        if (!response.Succeeded || response.StructuredJson is null)
        {
            return AttemptResult.Error($"{profile.Label}: the model call failed. {response.Error}", [response.Usage]) with { PermissionNeeds = response.Denials };
        }

        var (result, error) = AttemptOutputParser.Parse(response.StructuredJson, profile.Label);
        if (result is null)
        {
            return AttemptResult.Error($"{profile.Label}: the response did not follow the output schema. {error}", [response.Usage]) with { PermissionNeeds = response.Denials };
        }

        var evidence = result.Evidence.ToList();
        if (request.OutputKind == OutputKind.Implementation && result.Status == AttemptStatus.Completed && request.WorkspacePath is not null)
        {
            foreach (var tool in profile.Tools)
            {
                evidence.Add(await tools.RunAsync(tool, workingDirectory, cancellationToken));
            }
        }

        return result with { Evidence = evidence, Usage = [response.Usage], PermissionNeeds = [.. response.Denials, .. result.PermissionNeeds.Where(need => !response.Denials.Contains(need))] };
    }

    public async Task<QuestionAnswer> AnswerAsync(QuestionRequest request, CancellationToken cancellationToken)
    {
        var profile = profiles.Resolve(request.Agent, request.ToRoleKey);
        if (profile is null)
        {
            return new QuestionAnswer(string.Empty, false, $"No Agent is configured for the role '{request.ToRoleKey}'.", []);
        }

        var scope = $"{request.RunId}:answer:{Guid.NewGuid():N}";
        var workingDirectory = ResolveWorkingDirectory(request.WorkspacePath, scope);
        if (workingDirectory is null)
        {
            return new QuestionAnswer(string.Empty, false, "The working copy is outside the sandbox root.", []);
        }

        var prompt = prompts.ForAnswer(profile, skills.Resolve(profile.RoleKey, request.Skills, profile.Skills), request);
        var response = await models.InvokeAsync(
            new ModelCall(metering.NextCallRef(scope), profile.Provider, profile.Model, profile.Effort, prompt.Prompt, prompt.OutputSchemaJson, workingDirectory, AccessMode.ReadOnly, [], options.AttemptTimeout, $"{profile.RoleKey}/answer"),
            cancellationToken);

        if (!response.Succeeded || response.StructuredJson is null)
        {
            return new QuestionAnswer(string.Empty, false, $"{profile.Label} could not answer: {response.Error}", [response.Usage]);
        }

        try
        {
            var answer = JsonSerializer.Deserialize<AnswerOutput>(response.StructuredJson, RuntimeJson.Options);
            return answer is null
                ? new QuestionAnswer(string.Empty, false, "The answer was empty.", [response.Usage])
                : new QuestionAnswer(answer.Answer ?? string.Empty, answer.Resolved, string.IsNullOrWhiteSpace(answer.Blocker) ? null : answer.Blocker, [response.Usage]);
        }
        catch (JsonException exception)
        {
            return new QuestionAnswer(string.Empty, false, $"The answer did not follow the schema: {exception.Message}", [response.Usage]);
        }
    }

    private string? ResolveWorkingDirectory(string? workspacePath, string scope)
    {
        if (workspacePath is not null)
        {
            return sandbox.IsInside(workspacePath) && Directory.Exists(workspacePath) ? Path.GetFullPath(workspacePath) : null;
        }

        var scratch = Path.Combine(options.ScratchDirectory, Sanitize(scope));
        Directory.CreateDirectory(scratch);
        return scratch;
    }

    private static string Sanitize(string value) =>
        new(value.Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_').ToArray());

    private sealed record AnswerOutput(string? Answer, bool Resolved, string? Blocker);

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt {AttemptId}: {Agent} on stage {Stage} via {Provider}/{Model}")]
    private static partial void LogAttempt(ILogger logger, string attemptId, string agent, string stage, string provider, string model);
}
