using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Flows.Domain;

internal static class FlowLoader
{
    public static FlowDefinition Load(string path)
    {
        var document = JsonSerializer.Deserialize<FlowDocument>(File.ReadAllText(path), EngineJson.Options)
            ?? throw new InvalidOperationException($"Flow file '{path}' is empty.");

        var stages = (document.Stages ?? []).Select(stage => new StageDefinition(
            stage.Number,
            stage.Key ?? string.Empty,
            stage.Name ?? stage.Key ?? string.Empty,
            stage.OwnerRole,
            stage.Assignments ?? new Dictionary<string, string>(StringComparer.Ordinal),
            stage.OutputKind,
            stage.Goal ?? string.Empty,
            stage.Purpose ?? string.Empty,
            stage.ExpectedOutput ?? string.Empty,
            stage.NeedsWorkspace,
            stage.GateAfter,
            stage.ReworkTargets ?? [])).ToList();

        var limits = document.Limits ?? new LimitsDocument(3, 1, 4, 2);
        return Versioned(new FlowDefinition(
            document.Key ?? "flow",
            document.Name ?? "Flow",
            document.Description ?? string.Empty,
            string.Empty,
            stages,
            new FlowLimits(
                limits.FailuresBeforeGuidance,
                limits.AttemptsAfterGuidance,
                limits.MaxReworksPerRun,
                limits.UpstreamAlertThreshold,
                limits.MaxTokensPerStage,
                limits.MaxTokensPerRun,
                limits.MaxCostUsdPerRun,
                limits.StuckFailureThreshold)));
    }

    public static FlowDefinition Versioned(FlowDefinition flow)
    {
        var clean = flow with
        {
            Key = (flow.Key ?? string.Empty).Trim(),
            Name = (flow.Name ?? string.Empty).Trim(),
            Description = flow.Description ?? string.Empty,
            Version = string.Empty,
            Stages = (flow.Stages ?? []).Select(stage => stage with
            {
                Key = (stage.Key ?? string.Empty).Trim(),
                Name = string.IsNullOrWhiteSpace(stage.Name) ? (stage.Key ?? string.Empty).Trim() : stage.Name.Trim(),
                OwnerRole = string.IsNullOrWhiteSpace(stage.OwnerRole) ? null : stage.OwnerRole.Trim(),
                Assignments = stage.Assignments ?? new Dictionary<string, string>(StringComparer.Ordinal),
                GateAfter = string.IsNullOrWhiteSpace(stage.GateAfter) ? null : stage.GateAfter.Trim(),
                ReworkTargets = stage.ReworkTargets ?? [],
                Goal = stage.Goal ?? string.Empty,
                Purpose = stage.Purpose ?? string.Empty,
                ExpectedOutput = stage.ExpectedOutput ?? string.Empty,
            }).ToList(),
        };

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(EngineJson.Serialize(clean))))[..12];
        return clean with { Version = hash };
    }

    private sealed record FlowDocument(string? Key, string? Name, string? Description, List<StageDocument>? Stages, LimitsDocument? Limits);

    private sealed record StageDocument(
        int Number,
        string? Key,
        string? Name,
        string? OwnerRole,
        Dictionary<string, string>? Assignments,
        OutputKind OutputKind,
        string? Goal,
        string? Purpose,
        string? ExpectedOutput,
        bool NeedsWorkspace,
        string? GateAfter,
        List<string>? ReworkTargets);

    private sealed record LimitsDocument(
        int FailuresBeforeGuidance,
        int AttemptsAfterGuidance,
        int MaxReworksPerRun,
        int UpstreamAlertThreshold,
        long? MaxTokensPerStage = null,
        long? MaxTokensPerRun = null,
        decimal? MaxCostUsdPerRun = null,
        int? StuckFailureThreshold = null);
}
