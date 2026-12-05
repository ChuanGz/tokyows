using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Skills.Contract;

public sealed record SkillVersion(string SkillId, long Version, DateTimeOffset CreatedAt, string Actor, string? Notes, string Instructions, long? RolledBackFrom);

public sealed record SaveSkillCommand(string RequestId, string SkillId, long ExpectedVersion, string Instructions, string? Notes);

public sealed record RollbackSkillCommand(string RequestId, string SkillId, long ExpectedVersion, long ToVersion, string? Notes);

public interface ISkills
{
    Task<IReadOnlyList<SkillVersion>> CurrentAsync(DbSession session);

    Task<IReadOnlyList<SkillVersion>> HistoryAsync(DbSession session, string skillId);

    Task<VersionResult<SkillVersion>> SaveAsync(SaveSkillCommand command, CancellationToken cancellationToken);

    Task<VersionResult<SkillVersion>> RollbackAsync(RollbackSkillCommand command, CancellationToken cancellationToken);

    Task<IReadOnlyList<SkillSnapshot>> ForRunAsync(DbSession session, string runId, IReadOnlyList<string> skillIds);
}
