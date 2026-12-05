using System.Text.Json;

namespace TokyoWS.Engine.Tests;

internal static class AgentReplies
{
    private static readonly string[] OptionsFixture = ["Exclude promoted items", "Include promoted items"];

    public const string Analyst = "analyst/analyze";
    public const string Architect = "architect/design";
    public const string Backend = "backend-engineer/implement";
    public const string Frontend = "frontend-engineer/implement";
    public const string Verifier = "verifier/verify";
    public const string Reviewer = "reviewer/feedback";
    public const string TeamLead = "team-lead/guidance";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Analysis(params string[] criteria) => Serialize(new
    {
        status = "completed",
        summary = "The problem and criteria are clear.",
        output = "Wholesale customers need a bulk discount.",
        handoff = Handoff("Design the bulk discount."),
        criteria = criteria.Length == 0 ? ["Lines with 10+ units get 5 % off", "Total discount is capped at 100 CHF"] : criteria,
    });

    public static string Design(params string[] areas) => Serialize(new
    {
        status = "completed",
        summary = "Apply the discount per line inside PriceCalculator.",
        output = "Add a discount step before VAT.",
        handoff = Handoff("Implement the discount step."),
        affectedAreas = areas.Length == 0 ? ["backend"] : areas,
        interfaceReference = areas.Length > 1 ? "GET /api/price returns { subtotal, discount, vat, total }" : null,
    });

    public static string Implementation(string summary = "Discount step added with tests.", params (string ToRole, string Question)[] questions) => Serialize(new
    {
        status = "completed",
        summary,
        output = "Changed PriceCalculator.",
        handoff = Handoff("Verify the discount."),
        questions = questions.Select(question => new { toRole = question.ToRole, question = question.Question }).ToArray(),
    });

    public static string Verified() => Serialize(new
    {
        status = "completed",
        summary = "All criteria pass.",
        output = "Ran the tests.",
        handoff = Handoff("Review the change."),
        criterionResults = new[] { new { criterion = "Lines with 10+ units get 5 % off", passed = true, evidence = "Test passes." } },
        findings = Array.Empty<object>(),
    });

    public static string BlockingFinding(string rootStage, string text = "The cap rule contradicts the work item.") => Serialize(new
    {
        status = "completed",
        summary = "A criterion is wrong.",
        output = "Checked the criteria against the work item.",
        criterionResults = new[] { new { criterion = "Total discount is capped at 100 CHF", passed = false, evidence = text } },
        findings = new[] { new { text, severity = "high", blocking = true, rootStage, criterion = "Total discount is capped at 100 CHF" } },
    });

    public static string Reviewed(bool ready = true) => Serialize(new
    {
        status = "completed",
        summary = ready ? "Ready for completion." : "Not ready.",
        output = "Reviewed the change and evidence.",
        readyForCompletion = ready,
        findings = Array.Empty<object>(),
    });

    public static string Failed(bool known = true, string? rootStage = null, string? proposal = null) => Serialize(new
    {
        status = "failed",
        summary = "The build fails after the change.",
        output = string.Empty,
        trace = new[]
    {
            new { step = "Added DiscountRule", approach = "Strategy pattern in PriceCalculator", blocker = "Rounding differs by 0.05", diagnosis = "VAT is rounded before the discount", evidence = "Test output" },
        },
        diagnosis = new { known, cause = known ? "Rounding order" : null, rootStage, confident = known ? "The rounding step" : null, unsure = known ? null : "Why totals differ" },
        requestType = proposal is null ? "ideas" : "proposal_decision",
        proposal,
        unresolvedQuestion = "Where should rounding happen?",
    });

    public static string NeedsDecision(string question = "Does the discount apply to promoted items?") => Serialize(new
    {
        status = "needs_decision",
        summary = "A business rule is open.",
        output = "Analysis waits for one rule.",
        decision = new
        {
            kind = "business",
            question,
            recommendation = "Exclude promoted items",
            reason = "Avoids double discounts",
            consequence = "Implement cannot finish the rule without it",
            options = OptionsFixture,
        },
    });

    public static string Guidance() => Serialize(new
    {
        understandingCheck = "The diagnosis is right: rounding happens too early.",
        options = new[] { new { rank = 1, option = "Round once, after VAT", rationale = "Matches Swiss cash rounding." } },
        verdict = (string?)null,
        recommendedNextStep = "Move rounding to the end of Calculate.",
        rationale = "One rounding point keeps totals stable.",
    });

    public static string Answer(bool resolved, string answer = "Use decimal amounts.", string? blocker = null) =>
        Serialize(new { answer, resolved, blocker });

    private static object Handoff(string goal) => new { goal, context = "See the output.", expectedOutput = "The next stage's output.", openQuestions = Array.Empty<string>() };

    private static string Serialize(object value) => JsonSerializer.Serialize(value, Json);
}
