using TokyoWS.Runtime.Contract;

namespace TokyoWS.Runtime.Modules.Skills.Contract;

public sealed record Skill(string Id, string Instructions);

public interface ISkillLibrary
{
    IReadOnlyList<Skill> Load(IEnumerable<string> skillIds);

    IReadOnlyList<string> Missing(IEnumerable<string> skillIds);

    IReadOnlyList<Skill> Resolve(IReadOnlyList<SkillSnapshot>? snapshots, IEnumerable<string> skillIds);
}
