using TokyoWS.Engine.Modules.Flows.Contract;

namespace TokyoWS.Engine.Modules.Assignments.Contract;

public sealed record PlannedAssignment(string Area, string RoleKey);

public sealed record AssignmentPlan(IReadOnlyList<PlannedAssignment> Assignments, IReadOnlyList<string> IgnoredAreas);

public interface IAssignments
{
    AssignmentPlan Plan(StageDefinition stage, IReadOnlyList<string> affectedAreas);
}
