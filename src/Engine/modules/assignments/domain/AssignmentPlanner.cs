using TokyoWS.Engine.Modules.Assignments.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;

namespace TokyoWS.Engine.Modules.Assignments.Domain;

internal sealed class AssignmentPlanner : IAssignments
{
    public AssignmentPlan Plan(StageDefinition stage, IReadOnlyList<string> affectedAreas)
    {
        var areas = affectedAreas.Select(area => area.Trim().ToLowerInvariant()).Distinct().ToList();
        var planned = areas
            .Where(stage.Assignments.ContainsKey)
            .Select(area => new PlannedAssignment(area, stage.Assignments[area]))
            .ToList();
        var ignored = areas.Where(area => !stage.Assignments.ContainsKey(area)).ToList();
        return new AssignmentPlan(planned, ignored);
    }
}
