using TokyoWS.Engine.Modules.Assignments.Domain;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Assignments.Tests;

public sealed class AssignmentPlannerTests
{
    private static readonly StageDefinition Implement = new(
        3,
        "implement",
        "Implement",
        null,
        new Dictionary<string, string> { ["backend"] = RoleKeys.BackendEngineer, ["frontend"] = RoleKeys.FrontendEngineer },
        OutputKind.Implementation,
        "goal",
        "purpose",
        "output",
        true,
        null,
        ["design"]);

    private readonly AssignmentPlanner planner = new();

    [Fact]
    public void EachAffectedAreaGoesToItsEngineerOnce()
    {
        var plan = planner.Plan(Implement, ["Backend", "frontend", "backend "]);

        Assert.Equal([("backend", RoleKeys.BackendEngineer), ("frontend", RoleKeys.FrontendEngineer)], plan.Assignments.Select(assignment => (assignment.Area, assignment.RoleKey)));
        Assert.Empty(plan.IgnoredAreas);
    }

    [Fact]
    public void AreasTheFlowCannotAssignAreReported()
    {
        var plan = planner.Plan(Implement, ["database"]);

        Assert.Empty(plan.Assignments);
        Assert.Equal(["database"], plan.IgnoredAreas);
    }
}
