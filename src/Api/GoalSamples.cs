using System.Text.Json;

namespace TokyoWS.Api;

internal sealed record Milestone(string Title, bool Complete);

internal sealed record Goal(string Id, string Title, string Summary, Milestone[] Milestones);

internal sealed class GoalSamples(Goal[] goals)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Goal[] All { get; } = goals;

    public Goal? Find(string id) => Array.Find(All, goal => goal.Id == id);

    public static GoalSamples Load()
    {
        using var file = typeof(GoalSamples).Assembly.GetManifestResourceStream("GoalTracker.Sample")
            ?? throw new InvalidOperationException("The bundled sample is missing.");
        var goals = JsonSerializer.Deserialize<Goal[]>(file, Json)
            ?? throw new InvalidOperationException("The bundled sample is invalid.");

        return new GoalSamples(goals);
    }
}
